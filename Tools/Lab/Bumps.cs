using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Overcrest.Core;

namespace Overcrest.Lab
{
    /// <summary>
    /// How the car takes uneven road: every shape at several speeds, compared with the same distance on flat road.
    /// Each cell reads: speed won or lost (km/h), share of the time in the air, longest flight (s), worst lean (degrees)
    /// and hits of the body on the ground. These numbers decide which wave belongs to which speed.
    /// </summary>
    public static class Bumps
    {
        private struct Cell { public double Kept, Air, Flight, Lean, Off, Rate; public int Hits; public bool Lost; }

        private static Cell Drive(TrackData t, double from, double length, double kmh, double x, bool gas = true)
        {
            var r = t.Roads[0]; var sim = new VehicleSim(t.NewWorld(), new VehicleTuning(), SurfaceTable.Default()); Pose p = r.At(from - 8, x, sim.T.RideHeight); sim.Reset(p, 0); sim.S.V = p.q.Forward * (kmh / 3.6);
            var c = new Cell(); int air = 0, run = 0, ticks = 0, n = 0; double t0 = DM.Atan2(p.q.Forward.x, p.q.Forward.z);
            for (; ticks < 1500; ticks++)
            {
                double s = (sim.S.P - r.Nodes[0].P).z, off = sim.S.P.x - x; if (s > from + length + 12) break;
                // keep to a straight line the way a careful driver does
                double yaw = DM.Atan2(sim.S.Q.Forward.x, sim.S.Q.Forward.z), steer = DM.Clamp(-(off + (yaw - t0) * 14 + sim.S.V.x * 0.25) * 0.10, -1, 1);
                sim.Step(new VehicleInput(steer, gas, false)); n++;
                if (sim.S.AirTicks > 0) { air++; run++; c.Flight = Math.Max(c.Flight, run * 0.01); } else run = 0;
                c.Lean = Math.Max(c.Lean, DM.Acos(DM.Clamp(sim.S.Q.Up.y, -1, 1)) * DM.RAD2DEG); c.Off = Math.Max(c.Off, Math.Abs(off)); c.Rate = Math.Max(c.Rate, sim.S.W.Length);
                foreach (var im in sim.Events.Impacts) if (im.Speed > 1.5) c.Hits++;
                if (sim.S.P.y < r.Nodes[0].P.y - 15 || sim.S.Q.Up.y < 0.1) { c.Lost = true; break; }
            }
            c.Lost |= ticks >= 1500; c.Kept = sim.S.V.Length * 3.6; c.Air = air / (double)Math.Max(1, n); return c;
        }

        private static TrackData Build(Action<Road> shape, Surf surf)
        {
            var info = new TrackInfo { Id = "bumps", Name = "Bumps", Theme = 0, Design = b => { var r = b.Road("main", new V3(0, 40, 0), 0); r.Edges(EdgeDef.Open).Surface(surf).Width(18).Now().Straight(20).Start().Straight(100); shape(r); r.Straight(420).Finish().Straight(40); b.Route("main", (r, 20, r.Length)); } };
            return new TrackBuilder(info).Build();
        }

        /// <summary>
        /// Up a slope beside the road and down again: the car meets it at an angle and holds a steady lock against the climb.
        /// Shows how high it gets, how much speed is left after a second and a half, and whether it comes down on its wheels.
        /// </summary>
        public static int Walls(string[] a)
        {
            double[] speeds = { 120, 160, 200, 250, 300 }; var kinds = new List<(string name, EdgeDef e)> { ("bank 30, 3.4 m", EdgeDef.Bank()), ("bank 45, 5 m", EdgeDef.Bank(45, 5)), ("quarter r6 90+5", EdgeDef.Quarter(6, 90, 5, Surf.Asphalt)), ("quarter r9 90+6", EdgeDef.Quarter(9, 90, 6, Surf.Asphalt)), ("half pipe r7 150", EdgeDef.Quarter(7, 150, 0, Surf.Asphalt)), ("bowl r14 60+4", EdgeDef.Quarter(14, 60, 4, Surf.Asphalt)) };
            foreach (var (name, e) in kinds)
            {
                var info = new TrackInfo { Id = "walls", Name = "Walls", Theme = 0, Design = b => { var r = b.Road("main", new V3(0, 40, 0), 0); r.Edges(e).Width(16).Now().Straight(20).Start().Straight(700).Finish().Straight(40); b.Route("main", (r, 20, r.Length)); } };
                var t = new TrackBuilder(info).Build(); var w = t.NewWorld(); Console.WriteLine($"{name}: length up the slope {e.Slope:0.0} m, height {Top(e):0.0} m");
                if (a.Contains("rays")) { var rr = t.Roads[0]; var n = rr.Sample(200); Console.WriteLine($"  WL {n.WL} WR {n.WR} QL {n.QL} QR {n.QR} P {n.P} span right {rr.SpanAt(200, out _).Right.Kind}"); foreach (double x in new[] { 0.0, 7, 8.5, 9, 10, 12, 14 }) Console.WriteLine($"  x {x}: " + (w.Raycast(new V3(x, 60, 200), new V3(0, -1, 0), 40, out RayHit h) ? $"{60 - h.T:0.00} {h.Surface}" : "nothing")); continue; }
                foreach (double ang in new[] { 6.0, 12.0, 20.0, 32.0 }) foreach (double steer in new[] { 0.0, -0.45 })
                {
                    string line = $"  {ang,3:0} deg, steer {steer,5:0.00} ";
                    foreach (double v in speeds)
                    {
                        var sim = new VehicleSim(w, new VehicleTuning(), SurfaceTable.Default()); var r = t.Roads[0]; Pose p = r.At(100, 2, sim.T.RideHeight); p.q = p.q * Qd.AxisAngle(V3.Up, ang * DM.DEG); sim.Reset(p, 0); sim.S.V = p.q.Forward * (v / 3.6); double top = 0, y0 = 40, lean = 0; int air = 0, i = 0; bool on = false; double kept = 0; string how = "";
                        for (; i < 330; i++)
                        {
                            bool up = sim.S.P.x > 8.2; on |= up; sim.Step(new VehicleInput(on ? steer : 0, true, false)); top = Math.Max(top, sim.S.P.y - y0 - sim.T.RideHeight); if (sim.S.AirTicks > 0) air++; lean = Math.Max(lean, DM.Acos(DM.Clamp(sim.S.Q.Up.y, -1, 1)) * DM.RAD2DEG);
                            if (i == 180) kept = sim.S.V.Length * 3.6; if (sim.S.P.y < 25) { how = "over"; break; } if (on && sim.S.P.x < -4) { how = "down"; break; }
                        }
                        if (how == "") how = sim.S.P.x > 7.8 ? "on wall" : "road"; if (sim.S.Q.Up.y < 0.3 && sim.S.AirTicks == 0 && sim.S.P.y < 41.5) how = "roof"; line += $"| {top,4:0.0} m {kept,3:0} {lean,3:0}o {air * 0.01,4:0.0}s {how,-7}";
                    }
                    Console.WriteLine(line);
                }
            }
            Console.WriteLine("for 120, 160, 200, 250 and 300 km/h: height reached, speed after 1.8 s, worst lean, time in the air, where it ends"); return 0;
            double Top(EdgeDef e) { e.OnSlope(e.Slope, 1, out _, out double y, out _, out _); return y; }
        }

        public static int Run(string[] a)
        {
            if (a.Length > 0 && a[0] == "walls") return Walls(a);
            double[] speeds = { 80, 120, 160, 200, 250, 300, 380 }; var rows = new List<(string name, double len, double x, Action<Road> shape)>();
            void Add(string name, double len, double x, Action<Road> shape) { if (a.Length == 0 || a.Any(q => name.Contains(q))) rows.Add((name, len, x, shape)); }
            foreach (var (h, w) in new[] { (0.35, 9.0), (0.5, 14.0), (0.6, 20.0), (0.9, 28.0), (1.2, 40.0), (1.8, 60.0) }) Add($"rollers {h:0.0}x{w:0}", w * 5, 0, r => r.Rollers(0, 5, h, w));
            foreach (var (h, w) in new[] { (1.0, 24.0), (1.8, 36.0), (3.0, 60.0) }) Add($"hump {h:0.0}x{w:0}", w, 0, r => r.Hump(0, h, w));
            foreach (var (h, w) in new[] { (-1.0, 24.0), (-2.0, 40.0) }) Add($"dip {h:0.0}x{w:0}", w, 0, r => r.Hump(0, h, w));
            foreach (var (h, w, p, x) in new[] { (0.7, 24.0, 4.0, 0.0), (0.7, 24.0, 4.0, 2.0), (0.8, 40.0, 4.0, 0.0), (0.8, 40.0, 4.0, 2.0), (1.0, 50.0, 5.0, 2.5) }) Add($"moguls {h:0.0}x{w:0} x{x:0.0}", w * 3, x, r => r.Moguls(0, 3, h, w, p));
            foreach (var (h, w, x) in new[] { (0.9, 40.0, 0.0), (0.9, 40.0, 4.0), (1.4, 60.0, 4.0) }) Add($"twist {h:0.0}x{w:0} x{x:0}", w * 3, x, r => r.Twist(0, 3, h, w));
            foreach (var (h, w) in new[] { (0.45, 14.0), (0.8, 20.0), (1.2, 30.0) }) Add($"teeth {h:0.00}x{w:0}", w * 4, 0, r => r.Teeth(0, 4, h, w));
            foreach (double x in new[] { 1.0, 2.5, 4.0 }) Add($"ridge 1.1 at {x:0.0}", 70, x, r => r.Ridge(0, 70, 0, 7, 1.1));
            var flat = Build(r => { }, Surf.Asphalt); var got = new string[rows.Count];
            Parallel.For(0, rows.Count, new ParallelOptions { MaxDegreeOfParallelism = 3 }, i =>
            {
                var q = rows[i]; var t = Build(q.shape, Surf.Asphalt); string line = $"{q.name,-20}";
                foreach (double v in speeds)
                {
                    var c = Drive(t, 120, q.len, v, q.x); var f = Drive(flat, 120, q.len, v, q.x);
                    line += c.Lost ? $"|{"lost",-23}" : $"|{c.Kept - f.Kept,4:+0;-0;0} {c.Air * 100,3:0}% {c.Flight,4:0.00} {c.Lean,3:0}o {(c.Hits > 0 ? "h" + Math.Min(9, c.Hits) : "  ")}   ";
                }
                got[i] = line;
            });
            Console.WriteLine($"{"shape, m",-20}" + string.Concat(speeds.Select(v => $"|{v + " km/h",-23}"))); foreach (var l in got) Console.WriteLine(l);
            Console.WriteLine("speed against flat road, share of time airborne, longest flight in s, worst lean, body hits"); return 0;
        }
    }
}
