using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Overcrest.Core;

namespace Overcrest.Lab
{
    /// <summary>
    /// Judges a track by the rules of Docs/TrackStudy.md. It is driven as fast as the searching driver can, cautiously, and
    /// with unsteady hands; then every stretch is asked what it demands from the player.
    /// </summary>
    public static class Grade
    {
        /// <summary>What a stretch of road is made of. When several fit, the most special one counts, which is the first here.</summary>
        enum Part { Loop, WallRide, Jump, Obstacle, Platform, Pool, Uneven, Trough, Surface, Gate, Strip, Banked, Crest, Bend, Slope, Pad, Brake, Idle }
        static readonly string[] Names = { "loop/roll", "wall ride", "jump", "obstacle", "platform", "water", "uneven", "trough", "surface change", "narrow", "strip", "banked bend", "crest/dip", "bend", "climb/drop", "pad", "braking", "idle" };

        public sealed class Result { public string Id; public double Best, Safe; public int Bad; public string Text; }

        /// <summary>grade track|new|all [seconds of search]</summary>
        public static int Run(string[] a)
        {
            if (a.Length > 2 && a[1] == "falls") return Falls(a[0], double.Parse(a[2], CultureInfo.InvariantCulture), a.Length > 3 ? int.Parse(a[3]) : 70);
            if (a.Length > 3 && a[1] == "slow") return Slow(a[0], double.Parse(a[2], CultureInfo.InvariantCulture), double.Parse(a[3], CultureInfo.InvariantCulture), a.Length > 4 ? double.Parse(a[4], CultureInfo.InvariantCulture) : 25);
            if (a.Length > 2 && a[1] == "wall") return OnWall(a[0], double.Parse(a[2], CultureInfo.InvariantCulture));
            double secs = a.Length > 1 ? double.Parse(a[1], CultureInfo.InvariantCulture) : 0; bool brief = a.Length > 2;
            var ids = a[0] == "all" ? Campaign.Tracks.Select(t => t.Id).ToArray() : a[0] == "new" ? Campaign.Tracks.Where(t => t.Theme >= Theme.ArenaFirst).Select(t => t.Id).ToArray() : a[0].Split(','); int bad = 0;
            foreach (string id in ids) { var r = One(id, secs, !brief); Console.Write(r.Text); bad += r.Bad; }
            return bad;
        }

        internal static RaceSim Fresh(TrackData t) => new RaceSim(t, new VehicleTuning(), SurfaceTable.Default());

        /// <summary>Distance along the route of a place on one of its roads, or NaN.</summary>
        static double Along(Route route, Road r, double s) { foreach (var l in route.Legs) if (l.Road == r && s >= l.S0 - 0.01 && s <= l.S1 + 0.01) return l.D0 + (s - l.S0) / Math.Max(1e-6, l.S1 - l.S0) * (l.D1 - l.D0); return double.NaN; }

        /// <summary>Seconds at which a run passes each metre of the route.</summary>
        static double[] Clock(RunResult r, double length)
        {
            var c = new double[(int)length + 2]; for (int i = 0; i < c.Length; i++) c[i] = double.NaN; int at = 0; for (int i = 0; i < r.TraceDist.Count; i++) { int d = (int)r.TraceDist[i]; while (at <= d && at < c.Length) c[at++] = i * 0.01; } return c;
        }

        /// <summary>A person on a good day: late by some hundredths, a bit off with every corner's speed, hands never quite still.</summary>
        static RunResult Shaky(TrackData t, Line best, int seed, double hands, double nerve, double calm)
        {
            var g = new Random(seed); var l = best.Clone(); foreach (var c in l.Corners) c.Scale *= calm * (1 + (g.NextDouble() * 2 - 1) * nerve); for (int i = 0; i < l.Bias.Length; i++) l.Bias[i] += (g.NextDouble() * 2 - 1) * 0.35; l.Place(); l.Speeds(1);
            var race = Fresh(t); var d = new Driver(l); race.Restart(true); d.Reset(); var r = new RunResult { Trace = new List<VehicleState>(), TraceDist = new List<double>() }; double f1 = 0.5 + g.NextDouble() * 0.7, f2 = 1.4 + g.NextDouble() * 1.3, p1 = g.NextDouble() * 6, p2 = g.NextDouble() * 6; var late = new Queue<VehicleInput>(); int lag = 2 + g.Next(4), stuck = 0; double far = 0;
            for (int i = 0; i < 15000; i++)
            {
                double s = i * 0.01; var inp = d.Drive(race.Car.S); if (!race.Car.S.Airborne) inp = new VehicleInput(inp.SteerF + hands * (Math.Sin(s * f1 * DM.TAU + p1) * 0.6 + Math.Sin(s * f2 * DM.TAU + p2) * 0.4), inp.Gas, inp.Brake);
                late.Enqueue(inp); var now = late.Count > lag ? late.Dequeue() : new VehicleInput(0, true, false); now.Steer = inp.Steer; race.Step(now); double dd = race.Tracker.Position.Distance; r.Trace.Add(race.Car.S); r.TraceDist.Add(dd);
                if (race.Phase == RacePhase.Finished) { r.Finished = true; r.Time = race.FinishTime; break; } if (race.Respawns > 0 || race.Events.OutOfBounds) { r.Why = "fell"; break; } if (dd > far + 0.5) { far = dd; stuck = 0; } else if (++stuck > 300) { r.Why = "stuck"; break; }
            }
            r.Dist = far; return r;
        }

        const int Runs = 40;
        static RunResult Shaky(TrackData t, Line line, int i) => Shaky(t, line, 100 + i, 0.07 + 0.05 * (i % 4) / 3.0, 0.04, 0.985 - 0.015 * (i % 3));

        /// <summary>grade TRACK falls DIST [ticks]: tick by tick, the last moments of the first unsteady run that fails near a distance.</summary>
        static int Falls(string id, double at, int ticks)
        {
            var info = Report.Find(id); var t = Report.Dress(info); var line = Best.Load(t, info.Id, 0, out _); if (line == null) return 1; var runs = new RunResult[Runs]; Parallel.For(0, Runs, i => runs[i] = Shaky(t, line, i));
            var r = runs.Where(x => !x.Finished && Math.Abs(x.Dist - at) < 25).OrderBy(x => Math.Abs(x.Dist - at)).FirstOrDefault(); if (r == null) { Console.WriteLine("nobody fails there"); return 0; } if (ticks < 0) { int far0 = r.TraceDist.FindIndex(d => d > at + ticks); ticks = r.Trace.Count - Math.Max(0, far0); }
            int k = r.Trace.Count - 1; while (k > 0 && (r.Trace[k].Ground <= 0 || Driver.OnLand(r.Trace[k]))) k--; V3 was = V3.Zero;
            for (int i = Math.Max(0, k - ticks); i < Math.Min(r.Trace.Count, k + 25); i++)
            {
                var s = r.Trace[i]; int st = 0; double bd = 1e18; for (int j = 0; j < line.N; j++) { double d = (line.P[j] - s.P).LengthSq; if (d < bd) { bd = d; st = j; } }
                var rd = line.R[st]; double sr = line.S[st]; var n = rd.Sample(sr); sr += V3.Dot(s.P - n.P, n.T); n = rd.Sample(sr); V3 q = s.P - n.P; double x = V3.Dot(q, n.R), y = V3.Dot(q, n.U); bool right = x > 0; double lane = right ? n.WR : n.WL, dep = right ? n.QR : n.QL; var sp = rd.SpanAt(sr, out _); var e = right ? sp.Right : sp.Left; double rx = lane, ry = 0; if (e.Kind == EdgeKind.Quarter) { e.OnSlope(e.Slope * (right ? n.KR : n.KL), dep, out rx, out ry, out _, out _); rx += lane; } double fence = e.FenceSize * (right ? n.HR : n.HL);
                Console.WriteLine($"{i * 0.01:0.00} s {sr,7:0.0} x {x,6:0.00} y {y,5:0.00} v {s.Kmh,4:0} side {V3.Dot(s.V, n.R),6:0.0} up {V3.Dot(s.V, n.U),6:0.0} ground {s.Ground:0.0} air {s.AirTicks,3} wall {s.WallTicks,2} slide {s.Slide:0.0} tilt {s.Q.Up.y:0.00} nose {DM.Atan2(V3.Dot(s.Q.Forward, n.R), V3.Dot(s.Q.Forward, n.T)) * DM.RAD2DEG,5:0} | {e.Kind} rim x {rx:0.00} y {ry:0.00} fence {fence:0.00}{((s.V - was).Length > 3 ? "  HIT " + (s.V - was).Length.ToString("0") : "")}"); was = s.V;
            }
            return 0;
        }

        /// <summary>grade TRACK slow D0 D1 [step]: speed, place in the cross-section and slide angle of the best, the cautious and the three slowest finishing unsteady runs.</summary>
        static int Slow(string id, double d0, double d1, double step)
        {
            var info = Report.Find(id); var t = Report.Dress(info); var line = Best.Load(t, info.Id, 0, out _); if (line == null) return 1; var runs = new RunResult[Runs]; Parallel.For(0, Runs, i => runs[i] = Shaky(t, line, i));
            var safe = line.Clone(); foreach (var c in safe.Corners) { c.Scale = Math.Min(c.Scale, 1.05); if (!safe.Surf[(int)safe.Sf[c.Apex]].Loose) c.Drift = false; } safe.Speeds(0.86);
            var list = new List<(string, RunResult)> { ("best", Driver.Run(Fresh(t), line, new Driver(line), 150, true)), ("careful", Driver.Run(Fresh(t), safe, new Driver(safe), 150, true)) };
            double Took(RunResult r) { int i = r.TraceDist.FindIndex(d => d >= d0), j = r.TraceDist.FindIndex(d => d >= d1); return i < 0 || j < 0 ? -1 : (j - i) * 0.01; }
            foreach (var r in runs.Where(r => Took(r) > 0).OrderByDescending(Took).Take(3)) list.Add(("unsteady", r)); double all = runs.Count(r => Took(r) > 0);
            Console.WriteLine($"seconds from {d0:0} to {d1:0} m: best {Took(list[0].Item2):0.00}, careful {Took(list[1].Item2):0.00}, unsteady " + string.Join(" ", runs.Select(Took).Where(x => x > 0).OrderBy(x => x).Select(x => x.ToString("0.0"))));
            foreach (var (name, r) in list)
            {
                Console.WriteLine($"  {name}: at | km/h | x, y in the cross-section | slide angle | touches"); double next = d0;
                for (int i = 0; i < r.Trace.Count; i++)
                {
                    double d = r.TraceDist[i]; if (d < next || d > d1) continue; next = d + step; var q = r.Trace[i]; int st = 0; double bd = 1e18; for (int j = 0; j < line.N; j++) { double e = (line.P[j] - q.P).LengthSq; if (e < bd) { bd = e; st = j; } }
                    var n = line.R[st].Sample(line.S[st]); V3 o = q.P - n.P; Console.Write($"  {d:0}|{q.Kmh:0}|{V3.Dot(o, n.R):0.0},{V3.Dot(o, n.U):0.0}|{q.Slip * DM.RAD2DEG:0}{(q.Airborne ? " air" : "")}{(q.WallTicks > 0 ? " WALL" : "")}");
                }
                Console.WriteLine();
            }
            return 0;
        }

                /// <summary>grade TRACK wall D: the saved line, but up on the slope in the corner at D, at several heights and speeds. Shows whether the search misses something.</summary>
        static int OnWall(string id, double at)
        {
            var info = Report.Find(id); var t = Report.Dress(info); var line = Best.Load(t, info.Id, 0, out _); if (line == null) return 1; double len = t.Routes[0].Length; int c = 0; double bd = 1e9;
            for (int i = 0; i < line.Corners.Count; i++) { double d = Math.Abs(line.Corners[i].Apex / (double)(line.N - 1) * len - at); if (d < bd) { bd = d; c = i; } }
            c = Enumerable.Range(0, c + 1).First(k => line.SameBend(k) >= c); int e = line.SameBend(c); var q = line.Corners[c]; double From(int i) => i / (double)(line.N - 1) * len; var b = Driver.Run(Fresh(t), line, new Driver(line), 150, true); Console.WriteLine($"corners {c} to {e} of {line.Corners.Count}: {From(q.I0):0} to {From(line.Corners[e].I1):0} m, apex {From(q.Apex):0}, scale {q.Scale:0.00}, drift {q.Drift}, sign {q.Sign}; best run {b.Time:0.000} s");
            double T(RunResult r, double d) { int i = r.TraceDist.FindIndex(x => x >= d); return i < 0 ? double.NaN : i * 0.01; } double d0 = From(q.I0) - 60, d1 = Math.Min(len - 5, From(line.Corners[e].I1) + 60); Console.WriteLine($"  best {d0:0} to {d1:0} m: {T(b, d1) - T(b, d0):0.00} s");
            foreach (var (i0, i1) in line.WallBends()) if (From(i1) > at - 30 && From(i0) < at + 30) foreach (double v in new[] { 40.0, 46, 56, 66, 78 }) foreach (double scale in new[] { 1.5, 2.4 })
            {
                var l = line.Clone(); l.RideWall(i0, i1, v); foreach (var k in l.Corners) if (k.I1 >= i0 - 8 && k.I0 <= i1) { k.Drift = false; k.Scale = scale; } l.Speeds(1); var r = Driver.Run(Fresh(t), l, new Driver(l), 150, true);
                Console.WriteLine($"  wall of {From(i0):0} to {From(i1):0} m for {v * 3.6:0} km/h, scale {scale:0.0}: {(r.Finished ? r.Time.ToString("0.000") : r.Why + " at " + r.Dist.ToString("0")),-16} section {T(r, d1) - T(r, d0):0.00} s, x " + string.Join(" ", Enumerable.Range(0, 14).Select(j => l.Off(Math.Min(l.N - 1, i0 - 30 + j * 14)).ToString("0"))) + "  km/h " + string.Join(" ", Enumerable.Range(0, 9).Select(k => { int i = r.TraceDist.FindIndex(x => x >= d0 + (d1 - d0) * k / 8); return i < 0 ? "-" : r.Trace[i].Kmh.ToString("0"); })));
            }
            // The other sides of the obstacles and holes near D, with everything else kept.
            for (int m = 0; m < line.Blocks.Count; m++)
            {
                var u = line.Blocks[m]; if (From(u.i1) < at - 30 || From(u.i0) > at + 30) continue;
                foreach (int side in new[] { -1, 1 }) foreach (double scale in new[] { 1.0, 0.85 })
                {
                    var sd = (int[])line.Sides.Clone(); sd[m] = side; var l = Line.Create(t, line.Route, line.Pick, sd, line.Shoulder, line.Take); for (int k = 0; k < l.Bias.Length; k++) if (k * Line.Ctl < u.i0 - 50 || k * Line.Ctl > u.i1 + 50) l.Bias[k] = line.Bias[k]; foreach (var k in l.Corners) if (k.I1 >= u.i0 - 40 && k.I0 <= u.i1 + 20) k.Scale = scale; l.Speeds(1); var r = Driver.Run(Fresh(t), l, new Driver(l), 150, true); int i0 = Math.Max(0, u.i0 - 20);
                    double e0 = From(u.i0) - 60, e1 = Math.Min(len - 5, From(u.i1) + 120);
                    Console.WriteLine($"  block {m} from {From(u.i0):0} to {From(u.i1):0} m, side {side,2}{(side == line.Sides[m] ? "*" : " ")} scale {scale:0.00}: {(r.Finished ? r.Time.ToString("0.000") : r.Why + " at " + r.Dist.ToString("0")),-16} from {e0:0} to {e1:0}: {T(r, e1) - T(r, e0):0.00} s (best {T(b, e1) - T(b, e0):0.00}), x " + string.Join(" ", Enumerable.Range(0, 10).Select(j => l.Off(Math.Min(l.N - 1, i0 + j * 8)).ToString("0"))) + "  km/h " + string.Join(" ", Enumerable.Range(0, 9).Select(k => { int i = r.TraceDist.FindIndex(x => x >= e0 + (e1 - e0) * k / 8); return i < 0 ? "-" : r.Trace[i].Kmh.ToString("0"); })));
                }
            }
            for (int m = 0; m < line.Multi.Count; m++)
            {
                var u = line.Multi[m]; if (From(u.i1) < at - 40 || From(u.i0) > at + 40) continue;
                for (int p = -1; p < u.lanes; p++) foreach (double scale in new[] { 1.0, 1.4, 2.0 })
                {
                    var pk = (int[])line.Pick.Clone(); pk[m] = p; var l = Line.Create(t, line.Route, pk, line.Sides, line.Shoulder, line.Take); foreach (var k in l.Corners) if (k.I1 >= u.i0 - 30 && k.I0 <= u.i1) { k.Scale = scale; k.Drift = false; } l.Speeds(1); var r = Driver.Run(Fresh(t), l, new Driver(l), 150, true); int i0 = Math.Max(0, u.i0 - 40);
                    Console.WriteLine($"  strip {m} from {From(u.i0):0} to {From(u.i1):0} m, side {p,2} scale {scale:0.0}: {(r.Finished ? r.Time.ToString("0.000") : r.Why + " at " + r.Dist.ToString("0")),-16} section {T(r, d1) - T(r, d0):0.00} s, x " + string.Join(" ", Enumerable.Range(0, 14).Select(j => l.Off(Math.Min(l.N - 1, i0 + j * 12)).ToString("0"))) + "  km/h " + string.Join(" ", Enumerable.Range(0, 9).Select(k => { int i = r.TraceDist.FindIndex(x => x >= d0 + (d1 - d0) * k / 8); return i < 0 ? "-" : r.Trace[i].Kmh.ToString("0"); })));
                }
            }
            foreach (double share in new[] { 0.2, 0.4, 0.6, 0.8, 1.0 }) foreach (double scale in new[] { 1.0, 1.5, 2.5 })
            {
                var l = line.Clone(); l.RideSlope(c, share, e); for (int k = c; k <= e && k < l.Corners.Count; k++) { l.Corners[k].Drift = false; l.Corners[k].Scale = scale; } l.Speeds(1); var r = Driver.Run(Fresh(t), l, new Driver(l), 150, true);
                Console.WriteLine($"  share {share:0.0} scale {scale:0.0}: {(r.Finished ? r.Time.ToString("0.000") : r.Why + " at " + r.Dist.ToString("0")),-16} section {T(r, d1) - T(r, d0):0.00} s, km/h " + string.Join(" ", Enumerable.Range(0, 9).Select(k => { int i = r.TraceDist.FindIndex(x => x >= d0 + (d1 - d0) * k / 8); return i < 0 ? "-" : r.Trace[i].Kmh.ToString("0"); })));
            }
            return 0;
        }

        static string Head(double v, double lo, double hi) => v >= lo && v <= hi ? "ok " : "-- ";

        public static Result One(string id, double secs, bool detail)
        {
            int way = 0, colon = id.IndexOf(':'); if (colon > 0) { way = int.Parse(id.Substring(colon + 1)); id = id.Substring(0, colon); }
            var info = Report.Find(id); var t = Report.Dress(info); var route = t.Routes[way]; var o = new StringBuilder(); int bad = 0; var line = Best.Load(t, info.Id, way, out _);
            bool drives = line != null && Driver.Run(Fresh(t), line, new Driver(line)).Finished;
            if (!drives || secs > 0) { double was = drives ? Driver.Run(Fresh(t), line, new Driver(line)).Time : 1e9; line = Optimiser.Evolve(t, line, Math.Max(secs, 8), Environment.TickCount & 0xffff, x => { if (detail) o.AppendLine("  " + x); }, route: route); var q = Driver.Run(Fresh(t), line, new Driver(line)); if (q.Finished && q.Time < was) Best.Save(info.Id, way, line, q.Time); }
            var best = Driver.Run(Fresh(t), line, new Driver(line), 150, true); o.Insert(0, $"=== {info.Name} ({info.Id}), {Theme.Names[info.Theme]}, difficulty {info.Difficulty}, {(t.Routes.Count > 1 ? route.Name + ", " : "")}{route.Length:0} m\n"); if (!best.Finished) { o.AppendLine("  THE DRIVER DOES NOT FINISH: " + best.Why); return new Result { Id = id, Bad = 1, Text = o.ToString() }; }

            // cautious: slower paces on the fast line, on the plain racing line and halfway between, never sliding on purpose; the fastest that arrives counts
            RunResult safe = null; double pace = 0; var paces = new[] { 0.86, 0.82, 0.78, 0.74, 0.70 }; var own = new[] { 1, 0.5, 0 }; var tries = new RunResult[paces.Length * own.Length];
            Parallel.For(0, tries.Length, i =>
            {
                var l = line.Clone(); double mix = own[i % own.Length]; if (mix < 1) { for (int k = 0; k < l.Bias.Length; k++) l.Bias[k] *= mix; l.Place(); l.FindCorners(); }
                foreach (var c in l.Corners) { c.Scale = Math.Min(c.Scale, 1.05); if (!l.Surf[(int)l.Sf[c.Apex]].Loose) c.Drift = false; } l.Speeds(paces[i / own.Length]); tries[i] = Driver.Run(Fresh(t), l, new Driver(l), 150, true);
            });
            for (int i = 0; i < tries.Length; i++) if (tries[i].Finished && (safe == null || tries[i].Time < safe.Time)) { safe = tries[i]; pace = paces[i / own.Length]; }
            var shaky = new RunResult[Runs]; Parallel.For(0, Runs, i => shaky[i] = Shaky(t, line, i));

            // what every metre of the route is made of
            int n = line.N; double end = t.Gates.Where(g => g.Kind == GateKind.Finish).Select(g => Along(route, g.Road, g.S)).Where(d => !double.IsNaN(d)).DefaultIfEmpty(route.Length).Max(); n = Math.Min(n, (int)(end / route.Length * line.N) + 1); var part = new Part[n]; var all = new HashSet<Part>[n]; for (int i = 0; i < n; i++) all[i] = new HashSet<Part>(); void Tag(int i, int back, int fwd, Part p) { for (int j = Math.Max(0, i - back); j <= Math.Min(n - 1, i + fwd); j++) all[j].Add(p); }
            var speed = new double[n]; { int at = 0; Array.Fill(speed, -1); for (int k = 0; k < best.Trace.Count; k++) { at = line.Nearest(best.Trace[k].P, at); if (at < n) speed[at] = best.Trace[k].Speed; } double last = 0; for (int i = 0; i < n; i++) if (speed[i] < 0) speed[i] = last; else last = speed[i]; }
            for (int i = 0; i < n; i++)
            {
                var r = line.R[i]; double s = line.S[i]; var q = r.Sample(s); var sp = r.SpanAt(s, out bool gap); if (gap) { Tag(i, 5, 7, Part.Jump); continue; }
                bool turned = q.U.y < 0.35, toRight = V3.Dot(r.Sample(Math.Min(s + 2, r.Length)).T, q.R) > 0; var outside = toRight ? sp.Left : sp.Right; bool slopes = outside.Kind == EdgeKind.Quarter && outside.Angle >= 34 && (toRight ? q.QL * q.KL : q.QR * q.KR) > 0.3; if (turned) Tag(i, 6, 6, Part.Loop); if (!turned && line.U[i].y < 0.60) Tag(i, 6, 6, Part.WallRide);
                foreach (var e in r.Reliefs) { bool aside = e.Kind != ReliefKind.Basin && (e.X0 > -q.WL + 1 || e.X1 < q.WR - 1); if (s >= e.S0 - (aside ? 28 : 0) && s <= e.S1) all[i].Add(e.Kind == ReliefKind.Basin ? Part.Pool : Part.Uneven); } if (q.Dish > 1) all[i].Add(Part.Trough); if (sp.Body == BodyKind.Deck && (sp.Left.Kind == EdgeKind.Open || sp.Right.Kind == EdgeKind.Open)) all[i].Add(Part.Platform);
                double kh = Math.Abs(q.Kh), roll = Math.Abs(DM.Asin(DM.Clamp(q.R.y, -1, 1))) * DM.RAD2DEG; if (sp.Left.Angle >= 34 && q.QL > 0.04 && (q.QL < 0.96 || q.KL < 0.96) || sp.Right.Angle >= 34 && q.QR > 0.04 && (q.QR < 0.96 || q.KR < 0.96)) all[i].Add(Part.Banked); if (sp.Lanes.Select(z => z.Surface).Distinct().Count() > 1 || r.Zones.Any(z => !z.Hole && s >= z.S0 && s <= z.S1 && z.Surface != sp.Lanes[0].Surface)) all[i].Add(Part.Strip); // What counts as a bend or a crest depends on the speed: more than 60 % of the lock, or a load change of 0.4 g.
                double fast = speed[i]; if (kh > 1 / Math.Max(260.0, 1.6 * line.Tune.TurnRadius.Eval(fast))) Tag(i, 4, 1, roll > 7 || slopes ? Part.Banked : Part.Bend); else if (roll > 15 && !turned) all[i].Add(Part.Loop); if (Math.Abs(q.Kv) > Math.Min(1 / 260.0, 10 / Math.Max(1, fast * fast))) Tag(i, 3, 3, Part.Crest); if (Math.Abs(q.T.y) > 0.10) all[i].Add(Part.Slope);
                if (i > 0 && line.Sf[i] != line.Sf[i - 1]) Tag(i, 6, 8, Part.Surface); if (q.WL + q.WR < 7 || q.WL + q.WR < 10 && sp.Left.Kind == EdgeKind.Open && sp.Right.Kind == EdgeKind.Open) all[i].Add(Part.Gate);
            }
            foreach (var b in line.Blocks) Tag(b.i0, 14, b.i1 - b.i0 + 2, b.z != null ? Part.Platform : Part.Obstacle);
            foreach (var pad in t.Pads) { int bi = 0; double bd = 1e9; for (int i = 0; i < n; i++) { double d = (line.P[i] - pad.Pose.p).LengthSq; if (d < bd) { bd = d; bi = i; } } if (bd < 60) Tag(bi, 8, 6, Part.Pad); }
            { int at = 0; for (int k = 0; k + 1 < best.Trace.Count && k < best.Inputs.Count; k++) if (best.Inputs[k].Brake && best.Trace[k].Speed > 15 && best.Trace[k].Speed > best.Trace[k + 1].Speed) { at = line.Nearest(best.Trace[k].P, at); if (at < n) all[at].Add(Part.Brake); } }
            var share = new double[Names.Length]; for (int i = 0; i < n; i++) { part[i] = Part.Idle; foreach (Part p in Enum.GetValues<Part>()) if (all[i].Contains(p)) { part[i] = p; break; } share[(int)part[i]] += 1.0 / n; } double road = end;
            int StationAt(double d) { int lo = 0, hi = n - 1; while (lo < hi) { int m = (lo + hi) / 2; if (m / (double)(line.N - 1) * route.Length < d) lo = m + 1; else hi = m; } return lo; }
            var clock = Clock(best, route.Length); var slow = safe == null ? null : Clock(safe, route.Length); double T(double[] c, double d) { int i = (int)DM.Clamp(d, 0, c.Length - 1); while (i > 0 && double.IsNaN(c[i])) i--; return double.IsNaN(c[i]) ? 0 : c[i]; }
            double idle = 0, idleAt = 0; { double from = -1; for (int i = 0; i <= n; i++) { bool e = i < n && part[i] == Part.Idle; double d = i / (double)line.N * route.Length; if (e && from < 0) from = d; if (!e && from >= 0) { double sec = T(clock, d) - T(clock, from); if (sec > idle) { idle = sec; idleAt = from; } from = -1; } } }

            void Rule(string name, string value, bool ok, string want) { if (!ok) bad++; o.AppendLine($"  {(ok ? "ok" : "--")} {name,-34} {value,-52} {want}"); }
            double record = best.Time; string by = ""; for (int k = 0; k < t.Routes.Count; k++) if (k != way) { var other = Best.Load(t, info.Id, k, out _); if (other == null) continue; var q = Driver.Run(Fresh(t), other, new Driver(other)); if (!q.Finished) continue; o.AppendLine($"  {t.Routes[k].Name}: {q.Time:0.000} s"); if (q.Time < record) { record = q.Time; by = " on the " + t.Routes[k].Name; } }
            double loss = safe == null ? double.NaN : safe.Time / record; o.AppendLine($"  best {best.Time:0.000} s, average {best.Dist / best.Time * 3.6:0} km/h, top {best.TopSpeed:0}; cautious ({pace:0.00}) {(safe == null ? "DOES NOT FINISH: " + string.Join(", ", tries.Select(x => x.Why)) : safe.Time.ToString("0.000") + " s")}");
            Rule("R2 idle road", $"{share[(int)Part.Idle] * 100:0} %, longest {idle:0.0} s at {idleAt:0} m", share[(int)Part.Idle] <= 0.15 && idle <= 2, "<= 15 %, <= 2 s");
            var surf = line.Sf.Take(n).Where((x, i) => !line.Gap[i]).GroupBy(x => x).Select(g => (g.Key, k: g.Count() * Line.Step)).Where(x => x.k >= 20).OrderByDescending(x => x.k).ToArray(); Rule("R3 surfaces driven", string.Join(" ", surf.Select(x => $"{x.Key} {x.k / road * 100:0}%")), surf.Length >= (info.Difficulty <= 1 ? 2 : 3), ">= 3 (first track 2)");
            var kinds = Enumerable.Range(0, (int)Part.Pad).Where(k => share[k] * road >= 15).OrderByDescending(k => share[k]).ToArray(); Rule("R4 components", $"{kinds.Length} kinds, most {Names[kinds[0]]} {share[kinds[0]] * 100:0} %", kinds.Length >= 6 && share[kinds[0]] <= 0.40, ">= 6, none above 40 %"); o.AppendLine("       " + string.Join(", ", kinds.Select(k => $"{Names[k]} {share[k] * 100:0}%")));
            int cross = Crossings(line, out double below); double top = line.P.Max(p => p.y), low = line.P.Min(p => p.y); bool arena = info.Theme >= Theme.ArenaFirst; Rule("R5 levels", $"{cross} crossings, {top - low:0} m height difference", !arena || cross >= (info.Difficulty <= 1 ? 2 : 4) && top - low >= (info.Difficulty <= 1 ? 14 : 25), "arena: >= 4 crossings, >= 25 m (first: 2, 14)");
            var fin = shaky.Where(x => x.Finished).Select(x => x.Time).OrderBy(x => x).ToArray(); 
            // Two ways to be slower than the best: a careful pace, and hands that are only human. One of them has to cost a tenth.
            double human = fin.Length > 4 ? fin[fin.Length / 2] / record : 1; Rule("R6 depth", safe == null ? "a careful driver does not arrive" : $"careful +{(loss - 1) * 100:0.0} %, unsteady hands +{(human - 1) * 100:0.0} %{by}", safe != null && Math.Max(loss, human) >= 1.10 && loss <= 1.36, "one of them +10 % or more");
            double share1 = fin.Length / (double)Runs, need = 0.9 - 0.1 * info.Difficulty; Rule("R7 unsteady runs", $"{share1 * 100:0} % finish without a fall" + (fin.Length > 4 ? $", +{(fin[fin.Length / 2] / best.Time - 1) * 100:0.0} % ({fin[fin.Length / 10]:0.00} to {fin[fin.Length * 9 / 10]:0.00} s)" : ""), share1 >= need, $">= {need * 100:0} %");
            var fl = new List<(double at, double sec, double hit, double kmh)>(); for (int i = 1; i < best.Trace.Count; i++) if (best.Trace[i].AirTicks == 0 && best.Trace[i - 1].AirTicks > 30) { var s = best.Trace[i - 1]; int k = Math.Max(0, i - 1 - s.AirTicks); V3 up = best.Trace[Math.Min(best.Trace.Count - 1, i + 2)].Q.Up; fl.Add((best.TraceDist[k], s.AirTicks * 0.01, -V3.Dot(s.V, up), s.Kmh)); }
            Rule("R8 flights", fl.Count == 0 ? "none" : string.Join(" ", fl.Select(x => $"{x.sec:0.00}s/{x.hit:0}")), fl.All(x => x.sec <= 1.85 && x.hit < 17), "<= 1.8 s, impact < 17 m/s"); var cps = new List<double> { 0 }; cps.AddRange(best.Splits.Take(t.CheckpointCount)); cps.Add(best.Time); double far = 0; for (int i = 1; i < cps.Count; i++) far = Math.Max(far, cps[i] - cps[i - 1]); Rule("   checkpoints", $"{t.CheckpointCount}, longest stretch {far:0.0} s", far <= 11, "<= 11 s");
            if (detail)
            {
                // section by section: where the time is won, where people fall
                var marks = new List<(double d, string name)> { (0, "start") }; foreach (var l in route.Legs) foreach (var m in l.Road.Marks) { double d = Along(route, l.Road, m.Value); if (!double.IsNaN(d)) marks.Add((d, m.Key)); } marks.Sort((x, y) => x.d.CompareTo(y.d)); marks.RemoveAll(x => x.d > end - 4); marks.Add((end, "end"));
                o.AppendLine("       section          from  length  seconds  in > slowest > out km/h   cautious  unsteady  falls   made of");
                for (int i = 0; i + 1 < marks.Count; i++)
                {
                    double d0 = marks[i].d, d1 = marks[i + 1].d; if (d1 - d0 < 4) continue; double t0 = T(clock, d0), t1 = T(clock, d1); int k0 = (int)(t0 * 100), k1 = Math.Min(best.Trace.Count - 1, (int)(t1 * 100)); double vmin = 1e9; for (int k = k0; k <= k1; k++) vmin = Math.Min(vmin, best.Trace[k].Kmh); double extra = slow == null ? 0 : T(slow, d1) - T(slow, d0) - (t1 - t0);
                    int falls = shaky.Count(x => !x.Finished && x.Dist >= d0 && x.Dist < d1), a0 = StationAt(d0), a1 = Math.Max(a0 + 1, StationAt(d1)); var ok = shaky.Where(x => x.Finished).Select(x => { var c = Clock(x, route.Length); return T(c, d1) - T(c, d0) - (t1 - t0); }).ToArray(); var made = part.Skip(a0).Take(a1 - a0).GroupBy(x => x).OrderByDescending(g => g.Count()).Take(4).Select(g => $"{Names[(int)g.Key]} {g.Count() * 100 / (a1 - a0)}%");
                    o.AppendLine($"       {marks[i].name,-14} {d0,6:0} {d1 - d0,6:0} m {t1 - t0,6:0.00}   {best.Trace[k0].Kmh,4:0} > {vmin,4:0} > {best.Trace[k1].Kmh,4:0}         +{extra,4:0.00}     +{(ok.Length > 0 ? ok.Average() : 0),4:0.00}  {(falls > 0 ? falls.ToString() : "."),4}    {string.Join(", ", made)}");
                }
                if (fl.Count > 0) o.AppendLine("       flights: " + string.Join("; ", fl.Select(x => $"{x.at:0} m: {x.sec:0.00} s, lands at {x.kmh:0} km/h with {x.hit:0.0} m/s")));
                {
                    // One line for every place where cars get lost, with the one in the middle as the example.
                    var lost = shaky.Where(x => !x.Finished).OrderBy(x => x.Dist).ToList(); for (int i = 0; i < lost.Count;) { int j = i + 1; while (j < lost.Count && lost[j].Dist - lost[j - 1].Dist < 30) j++; o.AppendLine($"       {j - i} x " + How(t, line, lost[(i + j) / 2])); i = j; }
                }
            }
            return new Result { Id = id, Best = best.Time, Safe = safe?.Time ?? 0, Bad = bad, Text = o.ToString() };
        }

        /// <summary>The last moment on the road before a run failed, and how the car got there.</summary>
        static string How(TrackData t, Line l, RunResult r)
        {
            int k = r.Trace.Count - 1; while (k > 0 && (r.Trace[k].Ground <= 0 || Driver.OnLand(r.Trace[k]))) k--; string Place(int i)
            {
                var s = r.Trace[i]; int st = 0; double bd = 1e18; for (int j = 0; j < l.N; j++) { double d = (l.P[j] - s.P).LengthSq; if (d < bd) { bd = d; st = j; } } var n = l.R[st].Sample(l.S[st]); V3 q = s.P - n.P; double x = V3.Dot(q, n.R); return $"x {x,5:0.0} (lane {-n.WL:0.0}..{n.WR:0.0}, line {l.Off(st):0.0}) y {V3.Dot(q, n.U):0.0}, {s.Kmh:0} km/h, sideways {V3.Dot(s.V, n.R):0}, up {V3.Dot(s.V, n.U):0} m/s, tilt {s.Q.Up.y:0.00}, slide {s.Slide:0.0}";
            }
            int walls = 0; for (int i = Math.Max(0, k - 40); i <= k; i++) if (r.Trace[i].WallTicks > 0) walls++; return $"{r.Why} at {r.Dist,5:0} m, last contact {r.TraceDist[k],5:0} m: {Place(k)}{(walls > 0 ? ", wall " + walls : "")} | 0.4 s before: {Place(Math.Max(0, k - 40))}";
        }

        /// <summary>Places where the route passes above or below itself, counted once each.</summary>
        static int Crossings(Line l, out double least)
        {
            var found = new List<(int i, int j)>(); least = 1e9; const int Q = 3;
            for (int i = 0; i < l.N; i += Q) for (int j = i + 40; j < l.N; j += Q)
            {
                double dx = l.P[i].x - l.P[j].x, dz = l.P[i].z - l.P[j].z; if (dx * dx + dz * dz > 49) continue; double dy = Math.Abs(l.P[i].y - l.P[j].y); if (dy < 4) continue; if (found.Any(f => Math.Abs(f.i - i) + Math.Abs(f.j - j) < 40)) continue; found.Add((i, j)); least = Math.Min(least, dy);
            }
            return found.Count;
        }
    }
}
