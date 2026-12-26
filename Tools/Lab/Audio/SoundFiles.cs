using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Overcrest.Core;

namespace Overcrest.Lab.Audio
{
    /// <summary>Writes the game's sounds into the Unity project.</summary>
    public static class SoundFiles
    {
        /// <summary>16 bit file. A little noise takes the grain out of fades.</summary>
        public static void Wav(string path, int rate, params double[][] ch)
        {
            var r = new Rng(9); int n = ch[0].Length; using var w = new BinaryWriter(File.Create(path)); w.Write(0x46464952); w.Write(36 + n * ch.Length * 2); w.Write(0x45564157); w.Write(0x20746d66); w.Write(16); w.Write((short)1); w.Write((short)ch.Length); w.Write(rate); w.Write(rate * ch.Length * 2); w.Write((short)(ch.Length * 2)); w.Write((short)16); w.Write(0x61746164); w.Write(n * ch.Length * 2);
            for (int i = 0; i < n; i++) foreach (var c in ch) w.Write((short)Math.Clamp(Math.Round(c[i] * 32767 + r.Next() - r.Next()), -32768, 32767));
        }

        public static short[] ReadWav(byte[] f, out int channels, out int rate) { channels = BitConverter.ToInt16(f, 22); rate = BitConverter.ToInt32(f, 24); int at = 12; while (BitConverter.ToInt32(f, at) != 0x61746164) at += 8 + BitConverter.ToInt32(f, at + 4); int len = Math.Min(BitConverter.ToInt32(f, at + 4), f.Length - at - 8); var s = new short[len / 2]; Buffer.BlockCopy(f, at + 8, s, 0, len / 2 * 2); return s; }

        static double[] Master(double[] x, double db) { Dsp.Level(x, Dsp.Db(db)); double p = Dsp.Peak(x); if (p > 0.97) for (int i = 0; i < x.Length; i++) { double a = Math.Abs(x[i]); if (a > 0.7) x[i] = Math.Sign(x[i]) * (0.7 + 0.27 * Math.Tanh((a - 0.7) / 0.27)); } return x; }

        /// <summary>audio [all|loops|hits|places|music]</summary>
        public static int Run(string[] a)
        {
            string what = a.Length > 0 ? a[0] : "all", dir = Path.Combine(Shots.Root(), "Assets/Overcrest/Resources/Audio"), tmp = Path.Combine(Path.GetTempPath(), "overcrest-audio-" + Environment.ProcessId); Directory.CreateDirectory(dir); Directory.CreateDirectory(tmp); var clock = Stopwatch.StartNew(); bool All(string s) => what == "all" || what == s;
            void Ogg(string name, double[][] ch, double quality) { string w = Path.Combine(tmp, name + ".wav"); Wav(w, Dsp.Rate, ch); Images.Shell("ffmpeg", $"-y -v error -i \"{w}\" -c:a libvorbis -q:a {quality.ToString(System.Globalization.CultureInfo.InvariantCulture)} -map_metadata -1 \"{Path.Combine(dir, name + ".ogg")}\""); }
            var jobs = new List<Action>();
            if (All("loops")) jobs.Add(() => { foreach (var (name, x, level) in Effects.Loops()) Wav(Path.Combine(dir, name + ".wav"), Dsp.Rate, Master(x, level)); });
            if (All("hits")) jobs.Add(() => { for (int i = 0; i < (int)Hit.Count; i++) Wav(Path.Combine(dir, (Hit)i + ".wav"), Dsp.Rate, Effects.Hit((Hit)i)); });
            if (All("places")) for (int i = 0; i < Theme.Names.Length; i++) { int k = i; jobs.Add(() => { var x = Effects.Ambience(k); double g = Dsp.Db(-20) / Math.Max(Dsp.Rms(x[0]), Dsp.Rms(x[1])); foreach (var c in x) Dsp.Scale(c, g); Ogg("Ambience" + k, x, 3); }); }
            if (All("music")) { jobs.Add(() => Song("MusicRace", Music.Race(), Ogg)); jobs.Add(() => Song("MusicMenu", Music.Menu(), Ogg)); }
            Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = 3 }, j => j()); Directory.Delete(tmp, true);
            long total = Directory.GetFiles(dir).Sum(f => new FileInfo(f).Length); Console.WriteLine($"{Directory.GetFiles(dir).Length} sounds, {total / 1048576.0:0.0} MB, {clock.Elapsed.TotalSeconds:0.0} s"); return 0;
        }

        static void Song(string name, double[][] x, Action<string, double[][], double> write) { double g = Dsp.Db(-15.5) / Math.Sqrt((Dsp.Rms(x[0]) * Dsp.Rms(x[0]) + Dsp.Rms(x[1]) * Dsp.Rms(x[1])) / 2), p = Math.Max(Dsp.Peak(x[0]), Dsp.Peak(x[1])); g = Math.Min(g, 0.93 / p); foreach (var c in x) Dsp.Scale(c, g); write(name, x, 5); Console.WriteLine($"{name}: {x[0].Length / (double)Dsp.Rate:0.0} s"); }
    }
}
