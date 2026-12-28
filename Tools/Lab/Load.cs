using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Overcrest.Core;

namespace Overcrest.Lab
{
    /// <summary>load [track…] : how long a track takes to build and how much memory it needs, on one thread as on a phone.</summary>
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

        /// <summary>Loads tracks and measures it. "live" among the arguments: memory in use and allocated after every step instead of times.</summary>
        public static int Run(string[] a)
        {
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
