using System;
using System.Runtime.InteropServices;
using System.Threading;
using Android.Content;
using Android.Media;
using Java.Nio;

namespace Overcrest.Phone
{
    /// <summary>Keeps the phone's sound output filled. The buffer is short, so a crash is heard when it is seen.</summary>
    internal sealed class SoundThread
    {
        private readonly int _burst;
        private readonly int _rate;
        private Mixer _mixer;
        private Thread _thread;
        private volatile bool _run;

        public SoundThread(Context context)
        {
            var manager = (AudioManager)context.GetSystemService(Context.AudioService);
            if (!int.TryParse(manager.GetProperty(AudioManager.PropertyOutputSampleRate), out _rate) || _rate < 8000 || _rate > 96000) _rate = 48000;
            if (!int.TryParse(manager.GetProperty(AudioManager.PropertyOutputFramesPerBuffer), out int burst) || burst < 32 || burst > 4096) burst = 256;
            while (burst < 192) burst *= 2;
            _burst = burst;
        }

        public int Rate { get { return _rate; } }

        public void Start(Mixer mixer)
        {
            Stop();
            _mixer = mixer;
            _run = true;
            _thread = new Thread(Run) { IsBackground = true, Name = "Sound" };
            _thread.Start();
        }

        public void Stop()
        {
            _run = false;
            if (_thread != null) _thread.Join(500);
            _thread = null;
        }

        private void Run()
        {
            try
            {
                Android.OS.Process.SetThreadPriority(Android.OS.ThreadPriority.UrgentAudio);
                int least = AudioTrack.GetMinBufferSize(_rate, ChannelOut.Stereo, Encoding.Pcm16bit);
                int size = Math.Max(least, _burst * 4 * 3);
                using (var attributes = new AudioAttributes.Builder().SetUsage(AudioUsageKind.Game).SetContentType(AudioContentType.Sonification).Build())
                using (var format = new AudioFormat.Builder().SetEncoding(Encoding.Pcm16bit).SetSampleRate(_rate).SetChannelMask(ChannelOut.Stereo).Build())
                using (var track = new AudioTrack.Builder().SetAudioAttributes(attributes).SetAudioFormat(format).SetTransferMode(AudioTrackMode.Stream).SetPerformanceMode(AudioTrackPerformanceMode.LowLatency).SetBufferSizeInBytes(size).Build())
                using (ByteBuffer buffer = ByteBuffer.AllocateDirect(_burst * 4))
                {
                    var samples = new short[_burst * 2];
                    IntPtr memory = buffer.GetDirectBufferAddress();
                    track.Play();
                    while (_run)
                    {
                        _mixer.Fill(samples, _burst);
                        Marshal.Copy(samples, 0, memory, samples.Length);
                        buffer.Position(0);
                        if (track.Write(buffer, _burst * 4, WriteMode.Blocking) < 0) break;
                    }
                    track.Pause();
                    track.Flush();
                    track.Release();
                }
            }
            catch (Exception problem) { Android.Util.Log.Warn("Overcrest", "sound stopped: " + problem); }
        }
    }
}
