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
        sealed class Trouble { public double At, Kmh, X; public string Why, Place; public double Margin; }
        sealed class Outcome { public double Margin, Time; public bool Finished; public int Respawns; public List<Trouble> List = new List<Trouble>(); }

        static double Bell(Random r) => Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble());

        /// <summary>Where the car will be after the reaction time; people steer for that moment, not for what they see.</summary>
        static VehicleState Ahead(VehicleState s, double t)
        {
            if (s.Airborne) return s; double w = V3.Dot(s.W, s.Q.Up); var half = Qd.AxisAngle(s.Q.Up, w * t * 0.5); s.P += (half * s.V) * t; s.V = Qd.AxisAngle(s.Q.Up, w * t) * s.V; s.Q = (Qd.AxisAngle(s.Q.Up, w * t) * s.Q).Normalized; return s;
        }

        static double Side(Line l, int i, in V3 p) => l.R[i].At(l.S[i], 0).InverseTransformPoint(p).x;
        static double Above(Line l, int i, in V3 p) => l.R[i].At(l.S[i], 0).InverseTransformPoint(p).y;

        static Outcome Drive(TrackData t, Line geometry, double margin, double skill, int seed, Action<string> log = null)
        {
            // skill 1: a practised player, 0: somebody who holds the phone for the first time
            var rnd = new Random(seed); var line = geometry.Clone(); double wrong = DM.Lerp(0.14, 0.03, skill), aim = DM.Lerp(1.3, 0.3, skill), shake = DM.Lerp(0.16, 0.04, skill); int delay = (int)Math.Round(DM.Lerp(13, 5, skill));
            foreach (var c in line.Corners) c.Scale *= DM.Clamp(1 + Bell(rnd) * wrong, 0.6, 1.4); double p1 = rnd.NextDouble() * 6.28, p2 = rnd.NextDouble() * 6.28; for (int i = 0; i < line.Bias.Length; i++) { double m = i * Line.Ctl * Line.Step; line.Bias[i] += aim * (0.8 * Math.Sin(m / 38 + p1) + 0.5 * Math.Sin(m / 21 + p2)); } line.Place(); line.Speeds(margin);
            // Nobody brakes on a ramp: commit to the jump, sort the rest out after landing.
            for (int i = 0; i < line.N; i++) foreach (var j in line.R[i].Jumps) if (line.S[i] > j.S0 - 70 && line.S[i] <= j.S1) line.V[i] = Math.Max(line.V[i], j.MinKmh * 1.15 / 3.6);
            var race = new RaceSim(t, new VehicleTuning(), SurfaceTable.Default()); var d = new Driver(line) { Look = 0.34, LookSlide = 0.33, LookBase = 6.5 }; race.Restart(true); d.Reset(); var o = new Outcome { Margin = margin }; var queue = new Queue<VehicleInput>(); for (int i = 0; i < delay; i++) queue.Enqueue(new VehicleInput(0, true, false));
            double noise = 0, lastS = 0, lastV = 0, lastX = 0; string lastPlace = ""; int slow = 0, wild = 0, respawns = 0; bool counting = false;
            for (int i = 0; i < 24000; i++)
            {
                ref var s = ref race.Car.S; noise += (-noise * 2.5 + Bell(rnd) * shake * 14) * 0.01; var want = d.Drive(Ahead(s, delay * 0.01)); queue.Enqueue(new VehicleInput(DM.Clamp(want.SteerF + noise, -1, 1), want.Gas, want.Brake)); race.Step(queue.Dequeue());
                if (log != null && i % 10 == 0) log($"{i * 0.01,6:0.00} d{race.Tracker.Position.Distance,5:0} v{s.Kmh,4:0} target{line.V[d.Station] * 3.6,4:0} x{Side(line, d.Station, s.P),6:0.0} y{Above(line, d.Station, s.P),5:0.0} up{s.Q.Up.y,5:0.00} want {want.SteerF,5:0.00} {(want.Gas ? "G" : " ")}{(want.Brake ? "B" : " ")} steer {s.Steer,5:0.00} slip{s.Slip * 57.3,4:0} slide{s.Slide:0.0} gnd{s.Ground:0.0} cut{s.EngineCut:0.0} hold{race.Hold} resp{race.Respawns}");
                if (race.Phase == RacePhase.Finished) { o.Finished = true; o.Time = race.FinishTime; break; }
                bool sent = race.Phase == RacePhase.Countdown && !counting; counting = race.Phase == RacePhase.Countdown; if (counting && !sent) continue;
                int st = d.Station; bool onRoad = !sent && !s.Airborne && !Driver.OnLand(s) && s.Q.Up.y > -2 && race.Tracker.Position.Off < 0.5; if (onRoad) { lastS = race.Tracker.Position.Distance; lastV = s.Kmh; var road = line.R[st]; lastX = road.At(line.S[st], 0).InverseTransformPoint(s.P).x; double here = line.S[st]; lastPlace = road.Name + "@" + here.ToString("0") + " " + road.Marks.Where(m => m.Value <= here).OrderByDescending(m => m.Value).Select(m => m.Key).FirstOrDefault(); }
                slow = s.Speed < 5 ? slow + 1 : 0; wild = Driver.OnLand(s) ? wild + 1 : 0;
                bool fell = race.Respawns > respawns || sent, give = !fell && (slow > 150 || wild > 260); if (!fell && !give) continue;
                log?.Invoke($"---- {i * 0.01:0.00} trouble: fell {fell} slow {slow} wild {wild}, d {race.Tracker.Position.Distance:0} last {lastPlace} v{s.Kmh:0} cps {race.CheckpointsHit} respawns {race.Respawns} hold {race.Hold}");
                o.List.Add(new Trouble { At = lastS, Kmh = lastV, X = lastX, Place = lastPlace, Margin = margin, Why = fell ? "lost" : slow > 150 ? "stuck" : "off the road" }); if (give) { if (race.CheckpointsHit == 0) race.Restart(true); else race.Respawn(false); }
                respawns = race.Respawns; o.Respawns++; slow = wild = 0; if (o.Respawns > 40) break; int best = 0; double bd = 1e18; for (int k = 0; k < line.N; k++) { double q = (line.P[k] - race.Car.S.P).LengthSq; if (q < bd) { bd = q; best = k; } } d.Reset(best); int hold = queue.Count; queue.Clear(); for (int k = 0; k < hold; k++) queue.Enqueue(new VehicleInput(0, true, false));
            }
            return o;
        }

        /// <summary>crowd [track...] [n=48] [seed=1] : how a crowd of imperfect drivers gets on.</summary>
        public static int Run(string[] a)
        {
            int N(string key, int v) { var q = a.FirstOrDefault(x => x.StartsWith(key + "=")); return q != null ? int.Parse(q.Substring(key.Length + 1), CultureInfo.InvariantCulture) : v; } int n = N("n", 48), seed = N("seed", 1); var ids = a.Where(x => !x.Contains('=')).ToArray();
            int one = N("one", -1); if (one >= 0) { var t1 = Report.Dress(Report.Find(ids[0])); double sk = (one + 0.5) / n; int left = N("lines", 60); Drive(t1, Line.Create(t1, t1.Routes[0]), DM.Lerp(0.5, 0.93, sk), sk, seed * 1000 + one, m => { if (left-- > 0) Console.WriteLine(m); }); return 0; }
            string show = a.Where(x => x.StartsWith("show=")).Select(x => x.Substring(5)).FirstOrDefault(); int skip = N("skip", 0), rows = N("rows", 40);
            foreach (var info in Campaign.Tracks.Where(t => ids.Length == 0 || ids.Contains(t.Id)))
            {
                var t = Report.Dress(info); var lines = t.Routes.Select(r => Line.Create(t, r)).ToArray(); var all = new Outcome[n];
                Parallel.For(0, n, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i => { double skill = (i + 0.5) / n, margin = DM.Lerp(0.5, 0.93, skill); all[i] = Drive(t, lines[lines.Length > 1 && i % 3 == 2 ? 1 : 0], margin, skill, seed * 1000 + i); });
                double Median(IEnumerable<double> v) { var l = v.OrderBy(x => x).ToArray(); return l.Length == 0 ? 0 : l[l.Length / 2]; } string Third(int k) { var g = all.Skip(n * k / 3).Take(n / 3).ToArray(); return $"{Median(g.Where(o => o.Finished).Select(o => o.Time)),6:0.0} s with {g.Average(o => o.Respawns):0.0} respawns ({g.Count(o => o.Finished)}/{g.Length} finish)"; }
                if (show != null)
                {
                    int who = Enumerable.Range(0, n).Where(i => all[i].List.Any(x => x.Place.Contains(show))).Skip(skip).DefaultIfEmpty(-1).First(); if (who < 0) { Console.WriteLine("nobody"); continue; }
                    double sk = (who + 0.5) / n; var last = new Queue<string>(); bool done = false; Console.WriteLine($"driver {who}, pace {DM.Lerp(0.5, 0.93, sk):0.00}");
                    Drive(t, lines[lines.Length > 1 && who % 3 == 2 ? 1 : 0], DM.Lerp(0.5, 0.93, sk), sk, seed * 1000 + who, m => { if (done) return; last.Enqueue(m); if (last.Count > rows) last.Dequeue(); if (m.StartsWith("----") && m.Contains(show)) { done = true; foreach (var q in last) Console.WriteLine(q); } }); continue;
                }
                string file = System.IO.Path.Combine(Shots.Root(), "Assets/Overcrest/Resources/Ghosts", info.Id + ".bytes"); double crest = System.IO.File.Exists(file) ? Ghost.ReadAll(System.IO.File.ReadAllBytes(file))[0].Time : 0;
                Console.WriteLine($"{info.Id}: beginners {Third(0)}, average {Third(1)}, good {Third(2)}   [bronze {Medal.Time(crest, 1):0.0} silver {Medal.Time(crest, 2):0.0} gold {Medal.Time(crest, 3):0.0} crest {crest:0.0}]");
                var spots = new List<List<Trouble>>(); foreach (var x in all.SelectMany(o => o.List).OrderBy(x => x.At)) { if (spots.Count > 0 && x.At - spots[spots.Count - 1][spots[spots.Count - 1].Count - 1].At < 14) spots[spots.Count - 1].Add(x); else spots.Add(new List<Trouble> { x }); }
                foreach (var g in spots.Where(g => g.Count >= Math.Max(2, n / 24)).OrderByDescending(g => g.Count).Take(14)) { var m = g[g.Count / 2]; Console.WriteLine($"   {g.Count,3} x at {g[0].At:0}-{g[g.Count - 1].At:0} m  {m.Place,-22} {Median(g.Select(x => x.Kmh)),4:0} km/h  x {Median(g.Select(x => x.X)),5:0.0}  pace {g.Min(x => x.Margin):0.00}-{g.Max(x => x.Margin):0.00}  {string.Join(", ", g.GroupBy(x => x.Why).OrderByDescending(q => q.Count()).Select(q => q.Count() + " " + q.Key))}"); }
            }
            return 0;
        }
    }
}
