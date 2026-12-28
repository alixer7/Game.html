using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Overcrest.Core;

namespace Overcrest.Lab
{
    /// <summary>Asks one bend whether its outer slope pays: the stored line, moved up the slope by several shares and driven at several paces.</summary>
    public static class Ride
    {
        /// <summary>ride track distance : time from 60 m before the bend to 150 m behind it, and speed there.</summary>
        public static int Run(string[] a)
        {
            var info = Report.Find(a[0]); double at = double.Parse(a[1], CultureInfo.InvariantCulture); var t = Report.Dress(info); var line = Best.Load(t, info.Id, 0, out _) ?? Line.Create(t, t.Routes[0]); double k = t.Routes[0].Length / line.N;
            int c = Enumerable.Range(0, line.Corners.Count).OrderBy(i => Math.Abs(line.Corners[i].Apex * k - at)).First(); var q = line.Corners[c]; double d0 = q.I0 * k - 60, d1 = q.I1 * k + 150; Console.WriteLine($"bend from {q.I0 * k:0} to {q.I1 * k:0} m, {(q.Sign > 0 ? "right" : "left")}");
            // ride track distance wall [km/h pace]: the same question for a wall ride, at the height that belongs to a speed
            bool wall = a.Length > 2 && a[2] == "wall"; var bend = line.WallBends().OrderBy(z => Math.Abs((z.i0 + z.i1) * 0.5 * k - at)).FirstOrDefault(); if (wall) { d0 = bend.i0 * k - 120; d1 = bend.i1 * k + 200; Console.WriteLine($"wall from {bend.i0 * k:0} to {bend.i1 * k:0} m"); }
            Line Take(double x, double pace) { Line l; if (wall) { l = line.ForWall(bend.i0, bend.i1, x / 3.6); l.RideWall(bend.i0, bend.i1, x / 3.6); foreach (var z in l.Corners) if (z.I1 >= bend.i0 - 8 && z.I0 <= bend.i1) { z.Drift = false; z.Scale = pace; } } else { l = line.Clone(); if (x >= 0) { l.RideSlope(c, x); l.Corners[c].Drift = false; } l.Corners[c].Scale = pace; } l.Speeds(1); return l; }
            if (a.Length > (wall ? 4 : 3))
            {
                var l = Take(double.Parse(a[wall ? 3 : 2], CultureInfo.InvariantCulture), double.Parse(a[wall ? 4 : 3], CultureInfo.InvariantCulture)); var d = new Driver(l); var race = new RaceSim(t, new VehicleTuning(), SurfaceTable.Default()); race.Restart(true); d.Reset();
                for (int i = 0; i < 6000; i++)
                {
                    var inp = d.Drive(race.Car.S); race.Step(inp); ref var s = ref race.Car.S; double dd = race.Tracker.Position.Distance; if (dd > d1 || race.Respawns > 0) break; if (dd < d0 || i % 6 != 0) continue; int g = d.Station; var road = l.R[g]; var n = road.At(l.S[g], 0); V3 z = n.InverseTransformPoint(s.P); V3 lz = n.InverseTransformPoint(l.P[g]);
                    Console.WriteLine($"{i * 0.01,6:0.00} d{dd,5:0} v{s.Kmh,4:0} want{l.V[g] * 3.6,4:0} car x{z.x,6:0.0} y{z.y,5:0.0} line x{lz.x,6:0.0} y{lz.y,5:0.0} R{(Math.Abs(l.K[g]) > 1e-5 ? 1 / l.K[g] : 9999),6:0} steer{inp.SteerF,6:0.00} {(inp.Gas ? "G" : " ")}{(inp.Brake ? "B" : " ")} slide{s.Slide,5:0.00} slip{s.Slip * 57.3,5:0} ground{s.Ground,4:0.0} up{s.Q.Up.y,5:0.00} wall{s.WallTicks,3}");
                }
                return 0;
            }
            var shares = wall ? new[] { 240.0, 280, 320, 360, 400, 440 } : new[] { -1, 0.0, 0.2, 0.4, 0.6, 0.8, 1.0 }; var scales = wall ? new[] { 1.2, 1.5, 1.8, 2.2, 2.8, 4 } : new[] { 0.85, 1.0, 1.15, 1.3, 1.5, 2.0 }; var cell = new string[shares.Length, scales.Length];
            Parallel.For(0, cell.Length, z =>
            {
                int i = z / scales.Length, j = z % scales.Length; var l = Take(shares[i], scales[j]); var r = Driver.Run(new RaceSim(t, new VehicleTuning(), SurfaceTable.Default()), l, new Driver(l), 150, true);
                int A = r.TraceDist.FindIndex(d => d >= d0), B = r.TraceDist.FindIndex(d => d >= d1); double lo = 1e9; if (B > 0) for (int g = A; g < B; g++) lo = Math.Min(lo, r.Trace[g].Kmh); cell[i, j] = B < 0 ? $"{r.Why.Replace("fell at ", "off "),16}" : $"{(B - A) * 0.01,6:0.00}s {lo,3:0}>{r.Trace[B].Kmh,3:0}";
            });
            Console.WriteLine("line                " + string.Join("  ", scales.Select(x => $"   pace {x:0.00}   "))); for (int i = 0; i < shares.Length; i++) Console.WriteLine($"{(wall ? $"wall {shares[i]:0} km/h" : shares[i] < 0 ? "as stored" : $"slope {shares[i] * 100:0} %"),-14}" + string.Join("  ", Enumerable.Range(0, scales.Length).Select(j => cell[i, j].PadLeft(16)))); return 0;
        }
    }
}
