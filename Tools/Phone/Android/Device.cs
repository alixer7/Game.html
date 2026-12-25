using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Android.Content;
using Android.OS;
using Android.Runtime;
using Overcrest.Core;

namespace Overcrest.Phone
{
    /// <summary>Files, vibration and the calendar of the phone.</summary>
    internal sealed unsafe class Device : IHost, IFiles
    {
        [DllImport("libandroid.so")] private static extern IntPtr AAssetManager_fromJava(IntPtr env, IntPtr manager);
        [DllImport("libandroid.so")] private static extern IntPtr AAssetManager_open(IntPtr manager, [MarshalAs(UnmanagedType.LPStr)] string name, int mode);
        [DllImport("libandroid.so")] private static extern long AAsset_getLength64(IntPtr asset);
        [DllImport("libandroid.so")] private static extern IntPtr AAsset_getBuffer(IntPtr asset);
        [DllImport("libandroid.so")] private static extern void AAsset_close(IntPtr asset);

        private readonly Android.Content.Res.AssetManager _javaAssets;
        private readonly IntPtr _assets;
        private readonly string _folder;
        private readonly Vibrator _vibrator;
        private readonly bool _graded;
        private readonly Dictionary<string, byte[]> _written = new Dictionary<string, byte[]>();
        private Task _writer = Task.CompletedTask;
        private long _nextBuzz;

        public Device(Context context)
        {
            _javaAssets = context.Assets; // the native pointer lives only as long as this object
            _assets = AAssetManager_fromJava(JNIEnv.Handle, _javaAssets.Handle);
            _folder = Path.Combine(context.FilesDir.AbsolutePath, "Profile");
            CacheFolder = context.CacheDir.AbsolutePath;
            _vibrator = context.GetSystemService(Context.VibratorService) as Vibrator;
            if (_vibrator != null && !_vibrator.HasVibrator) _vibrator = null;
            _graded = _vibrator != null && _vibrator.HasAmplitudeControl;
        }

        public string CacheFolder { get; }

        public long Today { get { return (long)(DateTime.Now.Date - new DateTime(1970, 1, 1)).TotalDays; } }

        /// <summary>A file of the package, or null.</summary>
        public byte[] Read(string path)
        {
            IntPtr asset = AAssetManager_open(_assets, path, 3);
            if (asset == IntPtr.Zero) return null;
            try
            {
                var data = new byte[AAsset_getLength64(asset)];
                IntPtr from = AAsset_getBuffer(asset);
                if (from == IntPtr.Zero) throw new IOException("cannot read " + path);
                Marshal.Copy(from, data, 0, data.Length);
                return data;
            }
            finally { AAsset_close(asset); }
        }

        public byte[] Asset(string path) { return Read(path + ".bytes"); }

        public string AssetText(string path)
        {
            byte[] data = Read(path + ".txt");
            if (data == null) throw new FileNotFoundException(path);
            return System.Text.Encoding.UTF8.GetString(data);
        }

        public byte[] ReadFile(string name)
        {
            lock (_written) if (_written.TryGetValue(name, out byte[] data)) return data;
            string path = Path.Combine(_folder, name);
            return File.Exists(path) ? File.ReadAllBytes(path) : null;
        }

        /// <summary>Writes on another thread, and replaces the old file only when the new one is complete.</summary>
        public void WriteFile(string name, byte[] data)
        {
            lock (_written) _written[name] = data;
            _writer = _writer.ContinueWith(_ => Store(name, data), TaskScheduler.Default);
        }

        private void Store(string name, byte[] data)
        {
            try
            {
                Directory.CreateDirectory(_folder);
                string path = Path.Combine(_folder, name), fresh = path + ".new";
                if (data == null) { File.Delete(path); return; }
                File.WriteAllBytes(fresh, data);
                File.Move(fresh, path, true);
            }
            catch (IOException problem) { Android.Util.Log.Warn("Overcrest", "could not store " + name + ": " + problem.Message); }
        }

        public void Finish() { _writer.Wait(2000); }

        public void Haptic(double strength, int milliseconds)
        {
            long now = SystemClock.UptimeMillis();
            if (_vibrator == null || now < _nextBuzz) return;
            _nextBuzz = now + 45;
            strength = Math.Max(0, Math.Min(1, strength));
            int amplitude = Math.Max(1, Math.Min(255, (int)(40 + strength * 215)));
            long duration = Math.Max(1, _graded ? milliseconds : (long)(milliseconds * (0.5 + 0.5 * strength)));
            Task.Run(() =>
            {
                using (VibrationEffect effect = VibrationEffect.CreateOneShot(duration, _graded ? amplitude : VibrationEffect.DefaultAmplitude)) _vibrator.Vibrate(effect);
            });
        }
    }
}
