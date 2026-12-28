using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Overcrest.Core;

namespace Overcrest.Lab
{
    /// <summary>
    /// legs TRACK [from checkpoint] [to checkpoint] [km/h: this speed only, and every step of the drive] [plain: not along the stored line]: starts at every checkpoint, once with the speed of a respawn and once with the speed the
    /// builder expects there, and drives to the one after the next. Shows at once which part of a track can be driven and which cannot.
    /// </summary>
    public static class Legs
    {
        public static int Run(string[] a)
        {
            var info = Report.Find(a[0]); var t = Report.Dress(info); bool plain = a[a.Length - 1] == "plain"; if (plain) a = a.Take(a.Length - 1).ToArray(); var line = (plain ? null : Best.Load(t, info.Id, 0, out _)) ?? Line.Create(t, t.Routes[0]); string F(double v, string f = "0.0") => v.ToString(f, CultureInfo.InvariantCulture);
            var gates = t.Gates.Where(g => g.Kind == GateKind.Checkpoint).GroupBy(g => g.Group).Select(g => g.OrderBy(q => q.Progress).First()).OrderBy(g => g.Progress).ToList(); int from = a.Length > 1 ? int.Parse(a[1]) : 1, to = a.Length > 2 ? int.Parse(a[2]) : gates.Count; double own = a.Length > 3 ? double.Parse(a[3], CultureInfo.InvariantCulture) : 0, first = a.Length > 4 ? double.Parse(a[4], CultureInfo.InvariantCulture) : 1;
            if (plain) foreach (var (i0, i1) in line.WallBends()) { int m = (i0 + i1) / 2; var sp = line.R[m].SpanAt(line.S[m], out _); if (sp != null && sp.Lanes.Length > 0 && sp.Lanes[0].Surface == Surf.Ice) line.RideWall(i0, i1, 76); } var end = t.Gates.First(g => g.Kind == GateKind.Finish); Console.WriteLine($"{info.Id}: {gates.Count} checkpoints");
            System.Threading.Tasks.Parallel.For(from - 1, Math.Min(to, gates.Count), new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 3 }, i =>
            {
                var g = gates[i]; int at = 0; while (at < line.N - 1 && line.D[at] < g.Progress) at++; var text = new System.Text.StringBuilder(); double launch = g.Launch > 0 ? g.Launch : 0;
                foreach (var (name, kmh) in own > 0 ? new[] { ("asked", own) } : new[] { ("respawn", launch), ("full", launch / 0.6) })
                {
                    text.Append($"  {i + 1,2} at {g.Progress,5:0} m {name,-7} {kmh,4:0} km/h:"); bool ok = false;
                    foreach (double share in own > 0 ? new[] { first } : new[] { 1.0, 0.92, 0.84, 0.75, 0.65 })
                    {
                        var l = line.Clone(); foreach (var c in l.Corners) c.Scale *= share; l.Speeds(1); var race = Grade.Fresh(t); race.StartAt(g, kmh); var d = new Driver(l); d.Reset(at); int slow = 0; double low = 999, reach = 0; string why = "time", split = ""; int stop = Math.Min(gates.Count, i + 2);
                        for (int k = 0; k < 3500; k++)
                        {
                            var inp = d.Drive(race.Car.S); race.Step(inp); ref var c = ref race.Car.S;
                            slow = c.Kmh < 12 ? slow + 1 : 0; if (slow > 120) { why = "stuck"; break; }
                            if (own > 0 && k % (int)(a.Length > 5 ? double.Parse(a[5], CultureInfo.InvariantCulture) : 30) == 0) { double land = t.Ground != null ? t.Ground.At(c.P.x, c.P.z) : 0; V3 f = c.Q.Forward, r = c.Q.Right; text.Append($"\n    {F(k * 0.01, "0.00"),5} s {race.Tracker.Position.Distance,5:0} m  x {F(c.P.x),6} z {F(c.P.z),6} y {F(c.P.y),5} land {F(land),5}  {c.Kmh,4:0} km/h (plan {l.V[d.Station] * 3.6:0}) vy {F(c.V.y),5} wheels {F(c.Ground)} heading {DM.Atan2(f.x, f.z) * DM.RAD2DEG,4:0} pitch {DM.Asin(DM.Clamp(f.y, -1, 1)) * DM.RAD2DEG,3:0} roll {-DM.Asin(DM.Clamp(r.y, -1, 1)) * DM.RAD2DEG,4:0} steer {F(inp.Steer / 32767.0),4}{(inp.Brake ? " brake" : inp.Gas ? "" : " coast")}{(c.WallTicks > 0 ? " WALL" : "")}{(c.Slide > 0.5 ? " slides" : "")}"); }
                            reach = Math.Max(reach, race.Tracker.Position.Distance); low = Math.Min(low, race.Car.S.Kmh);
                            if (split == "" && i + 1 < gates.Count && race.Hit[gates[i + 1].Group]) split = $" {F(race.Tick * 0.01)} s with {race.Car.S.Kmh:0} km/h,";
                            if (race.Phase == RacePhase.Finished) { why = "finish"; break; } if (race.Respawns > 0 || race.Events.OutOfBounds) { why = "lost"; break; } if (stop < gates.Count && race.Hit[gates[stop].Group]) { why = ""; break; }
                        }
                        ok = why == "" || why == "finish"; var p = race.Car.S.P; text.Append(ok ? $" [{share:0.00}] next{split} next but one {F(race.Tick * 0.01)} s, slowest {low:0}" : $" [{share:0.00}] {why} at {reach:0} m{split} x {p.x:0} z {p.z:0}"); if (ok) break;
                    }
                    text.AppendLine(); if (!ok) text.AppendLine("      ^^^ not possible for the simple driver");
                }
                lock (gates) Console.Write(text);
            });
            return 0;
        }
    }
}
