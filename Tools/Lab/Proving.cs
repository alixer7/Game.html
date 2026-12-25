using System;
using System.Diagnostics;
using Overcrest.Core;

namespace Overcrest.Lab
{
    /// <summary>Synthetic track with one of everything, used to check the kernel and the car against each other.</summary>
    public static class Proving
    {
        public static TrackInfo Ground() => new TrackInfo
        {
            Id = "proving", Name = "Proving Ground",
            Design = b =>
            {
                var r = b.Road("main", new V3(0, 40, 0), 0);
                r.Width(18).Now().Straight(20).Start().Straight(120).Boost(-40);
                r.Turn(90, 60, 15).Straight(60).CP();
                r.Turn(-180, 45, 22).Straight(40);
                r.Slope(12, 90).Straight(24);
                r.Jump(225, 205, 0.95).Straight(70).Slope(0, 140).CP().Straight(50);
                r.Width(12).Straight(40).Loop(13, 40, 17).Straight(40).Width(18).Straight(30).CP();
                r.Edges(EdgeDef.Wall(), EdgeDef.Wall()).Surface(Surf.Dirt).Straight(30).Turn(120, 60, 12).Straight(40);
                r.Surface(Surf.Asphalt).Edges(EdgeDef.Curb).Straight(30).Turn(-90, 55, 65).Straight(50).CP();
                r.Barrel(170, 9, 1).Straight(60);
                r.Edges(EdgeDef.Glass).Tunnel(6.5).Straight(80).Tunnel(0).Hill(5, 120).Straight(60);
                r.Finish().Straight(120);
                b.Route("main", (r, 20, r.Length));
            }
        };

        public static void Dump(RunResult res, Line line, int every, double d0, double d1)
        {
            int at = 0;
            for (int i = 0; i < res.Trace.Count; i++)
            {
                var s = res.Trace[i]; at = line.Nearest(s.P, at); if (i % every != 0 || res.TraceDist[i] < d0 || res.TraceDist[i] > d1) continue; var q = res.Inputs[i];
                Console.WriteLine($"{i * 0.01,6:0.00} d{res.TraceDist[i],6:0} v{s.Kmh,4:0} target{line.V[at] * 3.6,4:0} (g{line.VG[at] * 3.6,4:0} d{line.VD[at] * 3.6,4:0}) R{(Math.Abs(line.K[at]) > 1e-4 ? 1 / line.K[at] : 9999),5:0} off{(s.P - line.P[at]).Length,5:0.0} in {q.SteerF,5:0.00}{(q.Gas ? " G" : "  ")}{(q.Brake ? "B" : " ")} slip{s.Slip * 57.3,4:0} slide{s.Slide:0.0} gnd{s.Ground:0.0} load{(s.W0.Load + s.W1.Load + s.W2.Load + s.W3.Load) / 4:0.0} up{s.Q.Up.y:0.00} wall{s.WallTicks}");
            }
        }

        public static int Run(string[] a)
        {
            var sw = Stopwatch.StartNew();
            var t = new TrackBuilder(Ground()).Build();
            Console.WriteLine($"build {sw.ElapsedMilliseconds} ms: roads {t.Roads.Count} nodes {t.Roads[0].Nodes.Count} tris {t.Collision.TriCount} render tris {t.Mesh.TriangleCount} verts {t.Mesh.VertexTotal} length {t.Routes[0].Length:0} m, bvh {t.Collision.NodeCount}");
            foreach (var j in t.Roads[0].Jumps) Console.WriteLine($"jump nominal {j.Kmh} min {j.MinKmh:0} air {j.Air:0.00} land pitch {j.LandPitch:0.0} touch {j.Touch} = {j.Early:0} m after ramp start, {j.TouchSpeed:0.0} m/s into the surface");
            sw.Restart();
            var line = Line.Create(t, t.Routes[0]); 
            Console.WriteLine($"line {sw.ElapsedMilliseconds} ms, stations {line.N}");
            var race = new RaceSim(t, new VehicleTuning(), SurfaceTable.Default());
            if (a.Length > 3) line = Optimiser.Improve(t, line, double.Parse(a[3]), 1, Console.WriteLine);
            sw.Restart();
            var res = Driver.Run(race, line, new Driver(line), 120, true);
            Console.WriteLine($"run {sw.ElapsedMilliseconds} ms: finished {res.Finished} {res.Time:0.000} {res.Why} wall {res.WallTicks} top {res.TopSpeed:0}");
            Console.WriteLine($"checkpoints {race.CheckpointsHit}/{t.CheckpointCount}: " + string.Join(" ", System.Linq.Enumerable.Select(t.Gates, g => g.Kind == GateKind.Checkpoint ? $"[{g.Group} s{g.S:0} hit {race.Hit[g.Group]} hw {g.HalfWidth:0.0} h {g.Height}]" : $"[{g.Kind} s{g.S:0}]")));
            Dump(res, line, a.Length > 0 ? int.Parse(a[0]) : 25, a.Length > 1 ? double.Parse(a[1]) : 0, a.Length > 2 ? double.Parse(a[2]) : 1e9);
            return 0;
        }
    }
}
