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
    /// A playtest without people: drivers with slow reactions, unsteady hands and wrong guesses about speed race a track, use
    /// the checkpoints like anybody would, and leave a list of the places where they got into trouble.
    /// </summary>
    public static class Crowd
    {
        sealed class Trouble { public double At, Kmh, X; public string Why, Place; public double Margin; public bool Lane; }
        sealed class Outcome { public double Margin, Time; public bool Finished; public int Respawns; public List<Trouble> List = new List<Trouble>(); }

        static double Bell(Random r) => Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble());

        /// <summary>Where the car will be after the reaction time; people steer for that moment, not for what they see.</summary>
        static VehicleState Ahead(VehicleState s, double t)
        {
            if (s.Airborne) return s; double w = s.W.Length; if (w < 1e-6) { s.P += s.V * t; return s; } V3 axis = s.W / w; s.P += (Qd.AxisAngle(axis, w * t * 0.5) * s.V) * t; var turn = Qd.AxisAngle(axis, w * t); s.V = turn * s.V; s.Q = (turn * s.Q).Normalized; return s;
        }

        static double Side(Line l, int i, in V3 p) => l.R[i].At(l.S[i], 0).InverseTransformPoint(p).x;
        static double Above(Line l, int i, in V3 p) => l.R[i].At(l.S[i], 0).InverseTransformPoint(p).y;

        /// <summary>
        /// The reflex near an edge or a hole: how much to steer away from it, judged by where the car will be in a moment. People watch
        /// the edge, not only the line they had in mind. An edge with lawn or paving behind it frightens nobody.
        /// </summary>
        static double Shy(RaceSim race, Line l, int from, in VehicleState s, double skill)
        {
            const double Look = 0.34; if (s.Airborne) return 0; V3 p = s.P + s.V * Look; int j = from; double best = 1e18; for (int i = from; i < Math.Min(l.N, from + 30); i++) { double q = (l.P[i] - p).LengthSq; if (q < best) { best = q; j = i; } }
            if (l.Gap[j] || l.U[j].y < 0.7) return 0; var n = l.R[j].Sample(l.S[j]); var sp = l.R[j].SpanAt(l.S[j], out _); double x = Side(l, j, p), room = DM.Lerp(1.7, 1.25, skill) + s.Speed * 0.006, gain = DM.Lerp(0.22, 0.38, skill), turn = 0;
            bool Open(in EdgeDef e) => e.Kind == EdgeKind.Open || e.Kind == EdgeKind.None || e.Kind == EdgeKind.Curb;
            bool Falls(double side) => !n.Open || !race.Car.World.Raycast(n.Point(side, 1.0), -V3.Up, 2.0, out RayHit h) || h.Surface == Surf.Deep || h.Surface == Surf.Water || h.Surface == Surf.Wild;
            if (Open(sp.Right) && x > n.WR - room && Falls(n.WR + 1.5)) turn -= x - (n.WR - room); if (Open(sp.Left) && x < room - n.WL && Falls(-n.WL - 1.5)) turn += -(n.WL - room) - x;
            for (int k = 0; k < l.Blocks.Count; k++) { var b = l.Blocks[k]; if (b.z == null || j < b.i0 - 2 || j > b.i1) continue; if (l.Sides[k] > 0) turn += Math.Max(0, b.z.X1 + room - x); else turn -= Math.Max(0, x - (b.z.X0 - room)); }
            return DM.Clamp(turn * gain, -0.8, 0.8);
        }

        /// <summary>Everybody can see where the road goes: people follow the known way, on the wall where the floor is missing. How well they do it is another matter.</summary>
        static Line[] Paths(TrackData t, TrackInfo info) => t.Routes.Select((r, i) => Best.Load(t, info.Id, i, out _) ?? Line.Create(t, r)).ToArray();

        /// <summary>
        /// What a beginner, an average and a good player know of a way: the plain course of the road, half of the expert's corrections, all of them.
        /// Whoever could not even finish calmly on the line of their class takes the one above.
        /// </summary>
        static Line[] Known(TrackData t, Line best)
        {
            var all = new Line[3]; all[2] = best; Parallel.For(0, 2, new ParallelOptions { MaxDegreeOfParallelism = 2 }, k =>
            {
                var l = best.Clone(); for (int i = 0; i < l.Bias.Length; i++) l.Bias[i] *= k * 0.5; l.Place(); l.FindCorners();
                foreach (double pace in new[] { 0.78, 0.70 }) { var c = l.Clone(); foreach (var q in c.Corners) { q.Scale = Math.Min(q.Scale, 1.05); if (!c.Surf[(int)c.Sf[q.Apex]].Loose) q.Drift = false; } c.Speeds(pace); if (Driver.Run(new RaceSim(t, new VehicleTuning(), SurfaceTable.Default()), c, new Driver(c), 150, false).Finished) { all[k] = l; break; } }
            });
            if (all[1] == null) all[1] = best; if (all[0] == null) all[0] = all[1]; return all;
        }

        static Line For(Line[][] known, int i, int n) => known[known.Length > 1 && i % 3 == 2 ? 1 : 0][Math.Min(2, i * 3 / n)];

        static Outcome Drive(TrackData t, Line geometry, double margin, double skill, int seed, Action<string> log = null, Func<RaceSim, VehicleInput, bool> tick = null)
        {
            // Two ways of steering, since nobody knows how people do it: half of them follow the lane, the others aim at a point ahead.
            bool lane = seed % 2 == 0;
            // skill 1: a practised player, 0: somebody who holds the phone for the first time
            var rnd = new Random(seed); double wrong = DM.Lerp(0.14, 0.03, skill), aim = DM.Lerp(1.3, 0.3, skill), shake = DM.Lerp(0.16, 0.04, skill); int delay = (int)Math.Round(DM.Lerp(13, 5, skill));

            // Where it went wrong so far (stations of the line).
            var scars = new List<int>();

            // What this person means to do. After every mistake they mean to do something else, and are more careful at that place.
            Line Plan()
            {
                var l = geometry.Clone();
                // Only the better half throws the car into slides on purpose on ground that grips, and only the best do it at full speed. On clay it slides by itself.
                foreach (var c in l.Corners) { var on = l.Surf[(int)l.Sf[c.Apex]]; if (!on.Loose && (skill < 0.55 || l.U[c.Apex].y < 0.7 || skill < 0.88 && on.SlipFrom > 0 && l.V[c.Apex] > on.SlipFrom * 0.9)) c.Drift = false; }
                l.Calm(DM.Lerp(0.3, 0.45, skill)); l.Respect(DM.Lerp(1.8, 0.3, skill), DM.Lerp(18, 4, skill), DM.Lerp(1.5, 0.35, skill));
                foreach (var c in l.Corners) c.Scale *= DM.Clamp(1 + Bell(rnd) * wrong, 0.6, 1.4);
                double p1 = rnd.NextDouble() * 6.28, p2 = rnd.NextDouble() * 6.28;
                for (int i = 0; i < l.Bias.Length; i++) { double m = i * Line.Ctl * Line.Step; l.Bias[i] += aim * (0.8 * Math.Sin(m / 38 + p1) + 0.5 * Math.Sin(m / 21 + p2)); }
                l.Place();
                // Nobody stops on a straight road because the line they had in mind has a kink there: half the pace of the whole stretch is the least.
                double[] Least() { l.Speeds(1); var sum = new double[l.N + 1]; for (int i = 0; i < l.N; i++) sum[i + 1] = sum[i] + l.V[i]; var low = new double[l.N]; for (int i = 0; i < l.N; i++) { int a = Math.Max(0, i - 14), b = Math.Min(l.N, i + 15); low[i] = (sum[b] - sum[a]) / (b - a) * DM.Lerp(0.5, 0.7, skill); } return low; }
                var least = Least();
                // Nobody brakes on a wall or in a loop, nor on the last metres before one; nor do they throw the car into a slide there.
                l.Speeds(1); var flat = (double[])l.V.Clone(); l.Speeds(margin); for (int i = 0; i < l.N; i++) l.V[i] = Math.Max(l.V[i], least[i]);
                for (int i = 0, near = 0; i < l.N; i++) { if (l.U[Math.Min(l.N - 1, i + 30)].y < 0.6) near = 34; if (near-- > 0) l.V[i] = Math.Max(l.V[i], flat[i]); if (l.U[i].y < 0.8 && Math.Min(l.U[Math.Max(0, i - 12)].y, l.U[Math.Min(l.N - 1, i + 12)].y) < 0.6) l.V[i] = 130; }
                // After a mistake the way there is taken more slowly, after the next one more slowly still.
                foreach (int at in scars) for (int i = Math.Max(0, at - 90); i < Math.Min(l.N, at + 12); i++) l.V[i] *= DM.Lerp(1, 0.92, DM.Clamp01((i - at + 90) / 25.0));
                // Nobody brakes on a ramp: commit to the jump, sort the rest out after landing.
                for (int i = 0; i < l.N; i++) foreach (var j in l.R[i].Jumps) if (l.S[i] > j.S0 - 70 && l.S[i] <= j.S1) l.V[i] = Math.Max(l.V[i], j.MinKmh * 1.15 / 3.6);
                return l;
            }

            var line = Plan();
            var race = new RaceSim(t, new VehicleTuning(), SurfaceTable.Default()); Driver Hands() => new Driver(line) { Look = 0.34, LookSlide = 0.33, LookBase = 6.5, BySight = true, Always = lane }; var d = Hands(); race.Restart(true); d.Reset(); var o = new Outcome { Margin = margin }; var queue = new Queue<VehicleInput>(); for (int i = 0; i < delay; i++) queue.Enqueue(new VehicleInput(0, true, false));
            int lastI = 0; double noise = 0, lastS = 0, lastV = 0, lastX = 0; string lastPlace = ""; int slow = 0, wild = 0, respawns = 0; bool counting = false;
            for (int i = 0; i < 24000; i++)
            {
                ref var s = ref race.Car.S; noise += (-noise * 2.5 + Bell(rnd) * shake * 14) * 0.01; var later = Ahead(s, delay * 0.01); var want = d.Drive(later); double shy = Shy(race, line, d.Station, later, skill); queue.Enqueue(new VehicleInput(DM.Clamp(want.SteerF + shy + noise, -1, 1), want.Gas, want.Brake)); var now = queue.Dequeue(); race.Step(now); if (tick != null && !tick(race, now)) return o;
                if (log != null && i % 10 == 0) log($"{i * 0.01,6:0.00} d{race.Tracker.Position.Distance,5:0} v{s.Kmh,4:0} target{line.V[d.Station] * 3.6,4:0} x{Side(line, d.Station, s.P),6:0.0} of {line.Off(d.Station),5:0.0} ({line.R[d.Station].Sample(line.S[d.Station]).WL:0.0}/{line.R[d.Station].Sample(line.S[d.Station]).WR:0.0}) y{Above(line, d.Station, s.P),5:0.0} up{s.Q.Up.y,5:0.00} want {want.SteerF,5:0.00} {(want.Gas ? "G" : " ")}{(want.Brake ? "B" : " ")} shy {shy,5:0.00} steer {s.Steer,5:0.00} slip{s.Slip * 57.3,4:0} slide{s.Slide:0.0} gnd{s.Ground:0.0} cut{s.EngineCut:0.0} hold{race.Hold} resp{race.Respawns} off{race.Tracker.Position.Off:0}{(race.Tracker.Position.Open ? "o" : "")} station {line.S[d.Station]:0} lat{race.Tracker.Position.Lateral:0}");
                if (race.Phase == RacePhase.Finished) { o.Finished = true; o.Time = race.FinishTime; for (int k = 0; k < 40 && tick != null; k++) { now = d.Drive(race.Car.S); race.Step(now); tick(race, now); } break; }
                bool sent = race.Phase == RacePhase.Countdown && !counting; counting = race.Phase == RacePhase.Countdown; if (counting && !sent) continue;
                int st = d.Station; bool onRoad = !sent && !s.Airborne && !Driver.OnLand(s) && s.Q.Up.y > -2 && race.Tracker.Position.Off < 0.5; if (onRoad) { lastI = st; lastS = race.Tracker.Position.Distance; lastV = s.Kmh; var road = line.R[st]; lastX = road.At(line.S[st], 0).InverseTransformPoint(s.P).x; double here = line.S[st]; lastPlace = road.Name + "@" + here.ToString("0") + " " + road.Marks.Where(m => m.Value <= here).OrderByDescending(m => m.Value).Select(m => m.Key).FirstOrDefault(); }
                slow = s.Speed < 5 ? slow + 1 : 0; wild = Driver.OnLand(s) ? wild + 1 : 0;
                bool fell = race.Respawns > respawns || sent, give = !fell && (slow > 150 || wild > 260); if (!fell && !give) continue;
                log?.Invoke($"---- {i * 0.01:0.00} trouble: fell {fell} slow {slow} wild {wild}, d {race.Tracker.Position.Distance:0} last {lastPlace} v{s.Kmh:0} cps {race.CheckpointsHit} respawns {race.Respawns} hold {race.Hold}");
                o.List.Add(new Trouble { At = lastS, Kmh = lastV, X = lastX, Place = lastPlace, Margin = margin, Lane = lane, Why = fell ? "lost" : slow > 150 ? "stuck" : "off the road" }); if (give) { if (race.CheckpointsHit == 0) race.Restart(true); else race.Respawn(false); }
                respawns = race.Respawns; o.Respawns++; slow = wild = 0; if (o.Respawns > 40) break; scars.Add(lastI); line = Plan(); d = Hands(); int lo = 0, hi = line.N - 1; foreach (var g in line.Checks) if (race.Hit[g.group]) lo = Math.Max(lo, Math.Min(hi, g.at - 25)); else hi = Math.Min(hi, Math.Max(lo, g.at + 5)); // between the last checkpoint and the next one: another part of the way may lie closer
                int best = lo; double bd = 1e18; for (int k = lo; k <= hi; k++) { double q = (line.P[k] - race.Car.S.P).LengthSq; if (q < bd) { bd = q; best = k; } } d.Reset(best); int hold = queue.Count; queue.Clear(); for (int k = 0; k < hold; k++) queue.Enqueue(new VehicleInput(0, true, false));
            }
            return o;
        }

        /// <summary>Clean runs of many different people (nobody who fell or got stuck), as ghosts.</summary>
        public static List<(Ghost g, double skill)> Clean(TrackData t, TrackInfo info, int n)
        {
            var known = Known(t, Paths(t, info)[0]); var all = new (Ghost, double)[n];
            Parallel.For(0, n, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
            {
                double skill = 0.35 + 0.65 * ((i * 7) % n) / n, margin = DM.Lerp(0.42, 0.97, i / (double)n); var rec = new GhostRecorder(); RaceSim last = null;
                var o = Drive(t, known[skill < 0.55 ? 0 : skill < 0.8 ? 1 : 2], margin, skill, 5000 + i, null, (r, inp) => { rec.Step(r, inp); last = r; return r.Respawns == 0; }); if (o.Finished && o.Respawns == 0) all[i] = (rec.Finish(last, info.Id, "", 0), skill);
            });
            return all.Where(x => x.Item1 != null).ToList();
        }

        /// <summary>crowd [track...] [n=48] [seed=1] : how a crowd of imperfect drivers gets on.</summary>
        public static int Run(string[] a)
        {
            int N(string key, int v) { var q = a.FirstOrDefault(x => x.StartsWith(key + "=")); return q != null ? int.Parse(q.Substring(key.Length + 1), CultureInfo.InvariantCulture) : v; } int n = N("n", 48), seed = N("seed", 1); var ids = a.Where(x => !x.Contains('=')).ToArray();
            int one = N("one", -1); if (one >= 0) { var t1 = Report.Dress(Report.Find(ids[0])); double sk = (one + 0.5) / n; int left = N("lines", 60); Drive(t1, For(new[] { Known(t1, Paths(t1, t1.Info)[0]) }, one, n), DM.Lerp(0.5, 0.93, sk), sk, seed * 1000 + one, m => { if (left-- > 0) Console.WriteLine(m); }); return 0; }
            // crowd TRACK lane=S0-S1: how far the lines of the three classes may go to the sides, and where they run.
            string lane = a.Where(x => x.StartsWith("lane=")).Select(x => x.Substring(5)).FirstOrDefault(); if (lane != null)
            {
                var t1 = Report.Dress(Report.Find(ids[0])); Line.Tell = true; var first = Paths(t1, t1.Info)[0]; Line.Tell = false; var known = Known(t1, first); double s0 = double.Parse(lane.Split('-')[0]), s1 = double.Parse(lane.Split('-')[1]); var calm = known.Select((l, k) => { var c = l.Clone(); c.Calm(0.3 + k * 0.07); var r = c.Clone(); r.Respect(1.8 - k * 0.7, 18 - k * 7, 1.5 - k * 0.5); return (c, r); }).ToArray();
                for (int i = 0; i < known[2].N; i += 3) { double s = known[2].S[i]; if (s < s0 || s > s1) continue; Console.WriteLine($"s {s,7:0.0} gap {(known[2].Gap[i] ? 1 : 0)}  " + string.Join("   ", known.Select((l, k) => $"{l.Lo[i],6:0.0} {l.Hi[i],6:0.0} x {l.X[i],6:0.0} off {l.Off(i),6:0.0} calm {calm[k].c.Off(i),6:0.0} respect {calm[k].r.Off(i),6:0.0}"))); }
                return 0;
            }
            string show = a.Where(x => x.StartsWith("show=")).Select(x => x.Substring(5)).FirstOrDefault(); int skip = N("skip", 0), rows = N("rows", 40);
            foreach (var info in Campaign.Tracks.Where(t => ids.Length == 0 || ids.Contains(t.Id)))
            {
                var t = Report.Dress(info); var known = Paths(t, info).Select(l => Known(t, l)).ToArray(); var all = new Outcome[n];
                Parallel.For(0, n, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i => { double skill = (i + 0.5) / n, margin = DM.Lerp(0.5, 0.93, skill); all[i] = Drive(t, For(known, i, n), margin, skill, seed * 1000 + i); });
                double Median(IEnumerable<double> v) { var l = v.OrderBy(x => x).ToArray(); return l.Length == 0 ? 0 : l[l.Length / 2]; } string Third(int k) { var g = all.Skip(n * k / 3).Take(n / 3).ToArray(); return $"{Median(g.Where(o => o.Finished).Select(o => o.Time)),6:0.0} s with {g.Average(o => o.Respawns):0.0} respawns (half of them {Median(g.Select(o => (double)o.Respawns)):0} or fewer) ({g.Count(o => o.Finished)}/{g.Length} finish)"; }
                if (show != null)
                {
                    int who = Enumerable.Range(0, n).Where(i => all[i].List.Any(x => x.Place.Contains(show))).Skip(skip).DefaultIfEmpty(-1).First(); if (who < 0) { Console.WriteLine("nobody"); continue; }
                    double sk = (who + 0.5) / n; var last = new Queue<string>(); bool done = false; Console.WriteLine($"driver {who}, pace {DM.Lerp(0.5, 0.93, sk):0.00}");
                    Drive(t, For(known, who, n), DM.Lerp(0.5, 0.93, sk), sk, seed * 1000 + who, m => { if (done) return; last.Enqueue(m); if (last.Count > rows) last.Dequeue(); if (m.StartsWith("----") && m.Contains(show)) { done = true; foreach (var q in last) Console.WriteLine(q); } }); continue;
                }
                string file = System.IO.Path.Combine(Shots.Root(), "Assets/Overcrest/Resources/Ghosts", info.Id + ".bytes"); double crest = System.IO.File.Exists(file) ? Ghost.ReadAll(System.IO.File.ReadAllBytes(file))[0].Time : 0;
                Console.WriteLine($"{info.Id}: beginners {Third(0)}, average {Third(1)}, good {Third(2)}   [bronze {Medal.Time(crest, 1):0.0} silver {Medal.Time(crest, 2):0.0} gold {Medal.Time(crest, 3):0.0} crest {crest:0.0}]");
                var spots = new List<List<Trouble>>(); foreach (var x in all.SelectMany(o => o.List).OrderBy(x => x.At)) { if (spots.Count > 0 && x.At - spots[spots.Count - 1][spots[spots.Count - 1].Count - 1].At < 14) spots[spots.Count - 1].Add(x); else spots.Add(new List<Trouble> { x }); }
                // A place where both kinds of drivers get into trouble is to blame for it. Where only one kind does, it is the driving.
                int Both(List<Trouble> g) => Math.Min(g.Count(x => x.Lane), g.Count(x => !x.Lane));
                foreach (var g in spots.Where(g => g.Count >= Math.Max(2, n / 24)).OrderByDescending(g => Both(g) * 100 + g.Count).Take(12)) { var m = g[g.Count / 2]; Console.WriteLine($"   {g.Count(x => x.Lane),3} + {g.Count(x => !x.Lane),-3} at {g[0].At:0}-{g[g.Count - 1].At:0} m  {m.Place,-22} {Median(g.Select(x => x.Kmh)),4:0} km/h  x {Median(g.Select(x => x.X)),5:0.0}  pace {g.Min(x => x.Margin):0.00}-{g.Max(x => x.Margin):0.00}  {string.Join(", ", g.GroupBy(x => x.Why).OrderByDescending(q => q.Count()).Select(q => q.Count() + " " + q.Key))}"); }
            }
            return 0;
        }
    }
}
