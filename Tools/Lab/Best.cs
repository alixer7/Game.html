using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Overcrest.Core;

namespace Overcrest.Lab
{
    /// <summary>
    /// Keeps the fastest known line of every route on disk, so that optimisation continues where it stopped, and turns
    /// the lines into the medal ghosts the game ships with.
    /// </summary>
    public static class Best
    {
        public static string Dir => Path.Combine(Shots.Root(), "Tools", "Lab", "Lines");
        static string PathOf(string track, int route) => Path.Combine(Dir, $"{track}-{route}.line");
        static string F(double v) => v.ToString("R", CultureInfo.InvariantCulture);
        static double D(string s) => double.Parse(s, CultureInfo.InvariantCulture);

        public static void Save(string track, int route, Line l, double time)
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllLines(PathOf(track, route), new[] { "time " + F(time), "stations " + l.N, "pick " + string.Join(" ", l.Pick), "bias " + string.Join(" ", l.Bias.Select(b => F(b))) }.Concat(l.Corners.Select(c => $"corner {c.Apex} {c.Sign} {(c.Drift ? 1 : 0)} {F(c.Scale)} {F(c.Lead)}")));
        }

        /// <summary>The stored line laid onto the track as it is now. Corners are matched by place, so small edits of the track do not lose everything.</summary>
        public static Line Load(TrackData t, string track, int route, out double time)
        {
            time = 0; string p = PathOf(track, route); if (!File.Exists(p)) return null; var rows = File.ReadAllLines(p).Select(x => x.Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToArray(); string[] Row(string k) => rows.First(r => r[0] == k);
            time = D(Row("time")[1]); int n = int.Parse(Row("stations")[1]); var pick = Row("pick").Skip(1).Select(int.Parse).ToArray(); Line l = null; try { l = Line.Create(t, t.Routes[route], pick); } catch (IndexOutOfRangeException) { } if (l == null || l.Multi.Count != pick.Length) l = Line.Create(t, t.Routes[route]);
            var bias = Row("bias").Skip(1).Select(D).ToArray(); for (int i = 0; i < Math.Min(bias.Length, l.Bias.Length); i++) l.Bias[i] = bias[i]; l.Place(); double k = l.N / (double)n;
            foreach (var r in rows.Where(r => r[0] == "corner")) { double at = int.Parse(r[1]) * k; int sg = int.Parse(r[2]); var c = l.Corners.Where(q => q.Sign == sg && Math.Abs(q.Apex - at) < 14).OrderBy(q => Math.Abs(q.Apex - at)).FirstOrDefault(); if (c == null) continue; c.Drift = r[3] == "1"; c.Scale = D(r[4]); c.Lead = D(r[5]); }
            l.VG[0] = 1; l.Speeds(1); return l;
        }

        /// <summary>best seconds threads track... : keeps improving the stored lines.</summary>
        public static int Run(string[] a)
        {
            double secs = double.Parse(a[0]); int threads = int.Parse(a[1]); var ids = a.Length > 2 ? a.Skip(2).ToArray() : Campaign.Tracks.Select(t => t.Id).ToArray();
            foreach (string id in ids)
            {
                var info = Report.Find(id); var t = Report.Dress(info);
                for (int r = 0; r < t.Routes.Count; r++)
                {
                    var l = Load(t, info.Id, r, out double old); double was = 1e9; if (l != null) { var c = Driver.Run(new RaceSim(t, new VehicleTuning(), SurfaceTable.Default()), l, new Driver(l)); was = c.Finished ? c.Time : 1e9; }
                    var log = new List<string>(); var b = Optimiser.Improve(t, l ?? Line.Create(t, t.Routes[r]), secs, Environment.TickCount & 0xffff, log.Add, true, threads); var res = Driver.Run(new RaceSim(t, new VehicleTuning(), SurfaceTable.Default()), b, new Driver(b));
                    if (res.Finished && res.Time < was) { string file = PathOf(info.Id, r), old0 = File.Exists(file) ? File.ReadAllText(file) : null; Save(info.Id, r, b, res.Time); var again = Load(t, info.Id, r, out _); var check = Driver.Run(new RaceSim(t, new VehicleTuning(), SurfaceTable.Default()), again, new Driver(again)); if (!check.Finished || Math.Abs(check.Time - res.Time) > 1e-6) { Console.WriteLine($"{info.Id} {t.Routes[r].Name}: stored line does not repeat ({(check.Finished ? check.Time.ToString("0.000") : check.Why)}), keeping the old one"); if (old0 != null) File.WriteAllText(file, old0); } }
                    Console.WriteLine($"{info.Id} {t.Routes[r].Name}: stored {(old > 0 ? old.ToString("0.000") : "-")}, drives {(was < 1e8 ? was.ToString("0.000") : "-")}, now {(res.Finished ? res.Time.ToString("0.000") : "FAILED " + res.Why)}; {string.Join("; ", log)}");
                }
            }
            return 0;
        }

        static (RunResult res, Ghost g) Record(TrackData t, TrackInfo info, Line l, string name, int look)
        {
            var race = new RaceSim(t, new VehicleTuning(), SurfaceTable.Default()); var rec = new GhostRecorder(); var d = new Driver(l); race.Restart(true); d.Reset(); int wild = 0;
            for (int i = 0; i < 16000; i++)
            {
                var inp = d.Drive(race.Car.S); race.Step(inp); rec.Step(race, inp); if (race.Phase == RacePhase.Finished && race.Tick * VehicleSim.Dt > race.FinishTime + 0.35) break; if (race.Car.S.Ground > 0) wild = Driver.OnLand(race.Car.S) ? wild + 1 : 0; if (race.Respawns > 0 || race.Events.OutOfBounds || wild > 40) return (new RunResult { Why = "off the road" }, null);
            }
            if (race.Phase != RacePhase.Finished) return (new RunResult { Why = "too slow" }, null); return (new RunResult { Finished = true, Time = race.FinishTime }, rec.Finish(race, info.Id, name, look));
        }

        /// <summary>medals [track...] : writes Resources/Ghosts. The crest time is the driver's best, the others are the same driver taking every corner more carefully.</summary>
        public static int Medals(string[] a)
        {
            string dir = Path.Combine(Shots.Root(), "Assets/Overcrest/Resources/Ghosts"); Directory.CreateDirectory(dir); var ids = a.Length > 0 ? a : Campaign.Tracks.Select(t => t.Id).ToArray(); int fail = 0;
            System.Threading.Tasks.Parallel.ForEach(ids, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 3 }, id =>
            {
                var info = Report.Find(id); var t = Report.Dress(info); var lines = Enumerable.Range(0, t.Routes.Count).Select(r => Load(t, info.Id, r, out _)).Where(l => l != null).Select(l => (l, r: Record(t, info, l, "Crest", 4))).Where(q => q.r.res.Finished).OrderBy(q => q.r.res.Time).ToList();
                if (lines.Count == 0) { Console.WriteLine($"{info.Id}: no line finishes"); fail++; return; }
                var apex = lines[0]; apex.r.g.Name = Medal.Apex; double top = apex.r.res.Time; string note = "";
                // Look for a pace that lands just under a time; not every pace survives every jump, so scan instead of bisecting.
                (Ghost g, double t) Pace(double want, string name, int look, double from, double step, double close) { double got = 0; Ghost pick = null; foreach (var q in lines) for (double m = from; m > 0.42; m -= step) { var l = q.l.Clone(); l.Speeds(m); var r = Record(t, info, l, name, look); if (!r.res.Finished || r.res.Time > want) continue; if (r.res.Time > got) { got = r.res.Time; pick = r.g; } if (want - got < close) break; if (from - m > 0.12 && name == "Crest") break; } return (pick, got); }
                var crest = Pace(top * Medal.Crest, "Crest", 4, 0.999, 0.002, 0.06); if (crest.g == null || crest.t < top * 1.006) { crest = (apex.r.g, top); note += " crest falls back to the apex"; } double best = crest.t; var all = new List<Ghost> { crest.g };
                foreach (var (name, f, look) in new[] { ("Gold", Medal.Gold, 3), ("Silver", Medal.Silver, 6), ("Bronze", Medal.Bronze, 7) })
                {
                    double want = Medal.Time(best, f); var p = Pace(want, name, look, 0.98, 0.01, 0.12); if (p.g != null && want - p.t < 2.5) all.Add(p.g); note += $" {name} {want:0.00} (ghost {(p.g != null ? p.t.ToString("0.00") : "-")})";
                }
                if (crest.g != apex.r.g) all.Add(apex.r.g);
                var data = Ghost.WriteAll(all); File.WriteAllBytes(Path.Combine(dir, info.Id + ".bytes"), data); var back = Ghost.ReadAll(data); double worst = 0; for (int i = 0; i < back[0].Frames.Count; i++) worst = Math.Max(worst, (back[0].Frames[i].P - all[0].Frames[i].P).Length);
                Console.WriteLine($"{info.Id}: apex {top:0.000} crest {best:0.000}{note}, {data.Length / 1024} kB, storage error {worst * 1000:0.0} mm");
            });
            return fail;
        }
    }
}
