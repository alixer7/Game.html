using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Overcrest.Core;
using UnityEngine;

namespace Overcrest
{
    /// <summary>
    /// Files and vibration for the core. Player data is written on another thread, so that storing a new record never costs
    /// a frame, and replaces the old file only when it is complete.
    /// </summary>
    internal sealed class DeviceHost : IHost
    {
        private readonly string _folder;
        private readonly Haptics _haptics = new Haptics();

        /// <summary>What was written in this session. A null entry stands for a deleted file.</summary>
        private readonly Dictionary<string, byte[]> _written = new Dictionary<string, byte[]>();
        private Task _writer = Task.CompletedTask;

        public DeviceHost()
        {
            _folder = Path.Combine(Application.persistentDataPath, "Profile");
        }

        public long Today
        {
            get { return (long)(DateTime.Now.Date - new DateTime(1970, 1, 1)).TotalDays; }
        }

        public byte[] Asset(string path)
        {
            var file = Resources.Load<TextAsset>(path);
            if (file == null) return null;
            byte[] data = file.bytes;
            Resources.UnloadAsset(file);
            return data;
        }

        public string AssetText(string path)
        {
            var file = Resources.Load<TextAsset>(path);
            if (file == null) throw new FileNotFoundException("Overcrest: '" + path + "' is missing from the Resources folder.");
            return file.text;
        }

        public byte[] ReadFile(string name)
        {
            if (_written.TryGetValue(name, out byte[] data)) return data;
            string path = Path.Combine(_folder, name);
            return File.Exists(path) ? File.ReadAllBytes(path) : null;
        }

        public void WriteFile(string name, byte[] data)
        {
            _written[name] = data;
            string folder = _folder;
            _writer = _writer.ContinueWith(_ => Store(folder, name, data), TaskScheduler.Default);
        }

        public void Haptic(double strength, int milliseconds)
        {
            _haptics.Play((float)strength, milliseconds);
        }

        /// <summary>Waits until everything is on disk, because the system may end the process at any time from now on.</summary>
        public void Finish()
        {
            _writer.Wait(2000);
        }

        private static void Store(string folder, string name, byte[] data)
        {
            try
            {
                Directory.CreateDirectory(folder);
                string path = Path.Combine(folder, name), fresh = path + ".new";
                if (data != null) File.WriteAllBytes(fresh, data);
                if (File.Exists(path)) File.Delete(path);
                if (data != null) File.Move(fresh, path);
            }
            catch (Exception problem)
            {
                Debug.LogWarning("Overcrest: '" + name + "' could not be stored: " + problem.Message);
            }
        }
    }
}
