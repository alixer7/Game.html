using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Overcrest.Core;

namespace Overcrest.Lab
{
    /// <summary>
    /// load [track…] : how long a track takes to build and how much memory it needs.
    /// load switch [times] : chooses other tracks while one is being built, as an impatient thumb does. What is on screen in the end must be the track asked for last, whole.
    /// </summary>
    public static class Load
    {
        /// <summary>One number for the complete world: every vertex, every index, every collision triangle.</summary>
        private static ulong Sum(byte[] bytes) { ulong h = 14695981039346656037UL; foreach (byte b in bytes) { h ^= b; h *= 1099511628211UL; } return h; }

        public static ulong Checksum(LoadedTrack l)
        {
            ulong h = 14695981039346656037UL;
            void Add(ReadOnlySpan<byte> bytes) { foreach (byte b in bytes) { h ^= b; h *= 1099511628211UL; } }
            foreach (var m in l.Meshes) { Add(System.Runtime.InteropServices.MemoryMarshal.AsBytes<PackedVertex>(m.Vertices)); Add(System.Runtime.InteropServices.MemoryMarshal.AsBytes<ushort>(m.Indices)); }
            foreach (var part in l.Moving) foreach (var m in part.Meshes) Add(System.Runtime.InteropServices.MemoryMarshal.AsBytes<PackedVertex>(m.Vertices));
            foreach (var field in typeof(CollisionMesh).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance))
            {
                object v = field.GetValue(l.Data.Collision);
                if (v is float[] f) Add(System.Runtime.InteropServices.MemoryMarshal.AsBytes<float>(f)); else if (v is double[] d) Add(System.Runtime.InteropServices.MemoryMarshal.AsBytes<double>(d)); else if (v is int[] i) Add(System.Runtime.InteropServices.MemoryMarshal.AsBytes<int>(i)); else if (v is byte[] b) Add(b); else if (v is V3[] w) Add(System.Runtime.InteropServices.MemoryMarshal.AsBytes<V3>(w));
            }
            return h;
        }

        private static int Switch(int times)
        {
            string data = Path.Combine(Path.GetTempPath(), "overcrest-switch-" + Environment.ProcessId); var rng = new Random(7); var all = Campaign.Tracks; var whole = new System.Collections.Generic.Dictionary<string, ulong>(); int bad = 0; double worst = 0, sum = 0;
            try
            {
                var app = new App(new LabHost(data)); var input = new InputFrame { PixelW = 1200, PixelH = 540, Safe = new Box(0, 0, 1200, 540) };
                void Frames(double seconds) { var sw = Stopwatch.StartNew(); do { app.Frame(1 / 60.0, input); System.Threading.Thread.Sleep(4); } while (sw.Elapsed.TotalSeconds < seconds); }
                for (int n = 0; n < times; n++)
                {
                    int changes = 1 + rng.Next(4); string path = ""; for (int i = 0; i < changes; i++) { var t = all[rng.Next(all.Length)]; app.Select(t.Id); double wait = rng.NextDouble() * rng.NextDouble() * 2.5; path += $"{t.Id} {wait:0.00} s, "; Frames(wait); if (app.Pending != null) app.Adopt(); }
                    var last = all[rng.Next(all.Length)]; app.Select(last.Id); var clock = Stopwatch.StartNew(); while (app.Loading) { Frames(0); if (app.Pending != null) app.Adopt(); if (clock.Elapsed.TotalSeconds > 40) break; }
                    double took = clock.Elapsed.TotalSeconds, alone; bool ok = app.Track.Info.Id == last.Id; ulong got = ok ? Checksum(app.Track) : 0; var again = Stopwatch.StartNew(); var l = LoadedTrack.Build(last, null); alone = again.Elapsed.TotalSeconds; if (!whole.TryGetValue(last.Id, out ulong want)) whole[last.Id] = want = Checksum(l);
                    if (!ok || got != want) { bad++; ok = false; } worst = Math.Max(worst, took - alone); sum += took - alone; Console.WriteLine($"{(ok ? "ok   " : "WRONG")} {last.Id,-15} on screen after {took:0.00} s, alone {alone:0.00} s   ({path}then this one)");
                }
            }
            finally { Directory.Delete(data, true); }
            Console.WriteLine($"{times} rounds, {bad} wrong; the last track came {sum / times:0.00} s later than alone on average, {worst:0.00} s at most"); return bad == 0 ? 0 : 1;
        }

        /// <summary>Loads tracks and measures it. "live" among the arguments: memory in use and allocated after every step instead of times.</summary>
        public static int Run(string[] a)
        {
            if (a.Length > 0 && a[0] == "switch") return Switch(a.Length > 1 ? int.Parse(a[1]) : 12);
            bool live = a.Contains("live"); a = a.Where(q => q != "live").ToArray();
            Console.WriteLine("track            wall s   cpu s  allocated MB   peak MB  kept MB   triangles");
            foreach (var info in Campaign.Tracks.Where(t => a.Length == 0 || a.Contains(t.Id)))
            {
                var file = Path.Combine(Shots.Root(), "Assets/Overcrest/Resources/Ghosts", info.Id + ".bytes"); byte[] medals = File.Exists(file) ? File.ReadAllBytes(file) : null;
                GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); long before = GC.GetTotalMemory(true), alloc = GC.GetTotalAllocatedBytes(true), peak = 0; bool done = false;
                var watch = new System.Threading.Thread(() => { while (!done) { peak = Math.Max(peak, GC.GetTotalMemory(false)); System.Threading.Thread.Sleep(5); } }) { IsBackground = true }; watch.Start();
                var steps = new System.Text.StringBuilder(); double at = 0; var step = Stopwatch.StartNew(); long had = GC.GetTotalAllocatedBytes(true); TrackBuilder.Step = name =>
                {
                    if (live) { long all = GC.GetTotalAllocatedBytes(true), left = GC.GetTotalMemory(true) - before; steps.Append($"  {name} {left / 1048576} (+{(all - had) / 1048576})"); had = GC.GetTotalAllocatedBytes(true); return; }
                    double now = step.Elapsed.TotalSeconds; steps.Append($"  {name} {now - at:0.00}"); at = now;
                };
                var cpu = Process.GetCurrentProcess().TotalProcessorTime; var sw = Stopwatch.StartNew(); var l = LoadedTrack.Build(info, medals); sw.Stop(); var used = Process.GetCurrentProcess().TotalProcessorTime - cpu; done = true; watch.Join();
                alloc = GC.GetTotalAllocatedBytes(true) - alloc; long tris = l.Meshes.Sum(m => (long)m.Indices.Length / 3); GC.Collect(); long kept = GC.GetTotalMemory(true) - before;
                Console.WriteLine($"{info.Id,-14} {sw.Elapsed.TotalSeconds,8:0.00} {used.TotalSeconds,7:0.00} {alloc / 1048576.0,13:0} {(peak - before) / 1048576.0,9:0} {kept / 1048576.0,8:0} {tris,11}"); GC.KeepAlive(l); TrackBuilder.Step = null; Console.WriteLine("              " + steps + $"  checksum {Checksum(l):x16}" + (l.Data.Glow != null ? $"  glow {Sum(l.Data.Glow.Pixels):x16}" : ""));
            }
            return 0;
        }
    }
}
