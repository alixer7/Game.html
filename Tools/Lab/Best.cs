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
            File.WriteAllLines(PathOf(track, route), new[] { "time " + F(time), "stations " + l.N, "shoulder " + F(l.Shoulder), "pick " + string.Join(" ", l.Pick), "sides " + string.Join(" ", l.Sides), "pads " + string.Join(" ", l.Take), "bias " + string.Join(" ", l.Bias.Select(b => F(b))), "off " + string.Join(" ", l.Bias.Select((b, k) => F(Math.Round(l.Off(Math.Min(l.N - 1, k * Line.Ctl)), 4)))) }.Concat(l.Corners.Select(c => $"corner {c.Apex} {c.Sign} {(c.Drift ? 1 : 0)} {F(c.Scale)} {F(c.Lead)}")));
        }

        /// <summary>The stored line laid onto the track as it is now. Corners are matched by place, so small edits of the track do not lose everything.</summary>
        public static Line Load(TrackData t, string track, int route, out double time)
        {
            time = 0; string p = PathOf(track, route); if (!File.Exists(p)) return null; var rows = File.ReadAllLines(p).Select(x => x.Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToArray(); string[] Row(string k) => rows.FirstOrDefault(r => r[0] == k);
            time = D(Row("time")[1]); int n = int.Parse(Row("stations")[1]); var pick = Row("pick").Skip(1).Select(int.Parse).ToArray(); var sides = Row("sides")?.Skip(1).Select(int.Parse).ToArray(); var pads = Row("pads")?.Skip(1).Select(int.Parse).ToArray(); double sh = Row("shoulder") != null ? D(Row("shoulder")[1]) : 0; Line l = null; try { l = Line.Create(t, t.Routes[route], pick, null, sh, pads); if (sides != null && sides.Length == l.Sides.Length) l = Line.Create(t, t.Routes[route], pick, sides, sh, pads); } catch (IndexOutOfRangeException) { } if (l == null || l.Multi.Count != pick.Length) l = Line.Create(t, t.Routes[route], null, null, sh);
            var bias = Row("bias").Skip(1).Select(D).ToArray(); for (int i = 0; i < Math.Min(bias.Length, l.Bias.Length); i++) l.Bias[i] = bias[i];
            // Corrections are relative to the plain line. Where that has moved because a hole or a block has changed, the way itself is kept.
            var off = Row("off")?.Skip(1).Select(D).ToArray(); if (off != null) for (int c = 0; c < Math.Min(off.Length, l.Bias.Length); c++) { double d = off[c] - l.Off(Math.Min(l.N - 1, c * Line.Ctl)); if (Math.Abs(d) > 0.01) l.Bias[c] += d; }
            l.Place();
            // The track may have become longer at its end or anywhere else: take the reading under which more corners are where they were.
            var marks = rows.Where(r => r[0] == "corner").Select(r => (at: int.Parse(r[1]), sg: int.Parse(r[2]))).ToArray(); int Fits(double q) => marks.Count(m => l.Corners.Any(c => c.Sign == m.sg && Math.Abs(c.Apex - m.at * q) < 4)); double k = l.N / (double)n; if (Fits(1) > Fits(k)) k = 1;
            foreach (var r in rows.Where(r => r[0] == "corner")) { double at = int.Parse(r[1]) * k; int sg = int.Parse(r[2]); var c = l.Corners.Where(q => q.Sign == sg && Math.Abs(q.Apex - at) < 14).OrderBy(q => Math.Abs(q.Apex - at)).FirstOrDefault(); if (c == null) continue; c.Drift = r[3] == "1"; c.Scale = D(r[4]); c.Lead = D(r[5]); }
            l.VG[0] = 1; l.Speeds(1); return l;
        }

        /// <summary>best seconds threads track... : keeps improving the stored lines. best time [track...] : what they need on the tracks as they are now. best rewrite track... : reads and writes them, for a new file format.</summary>
        public static int Run(string[] a)
        {
            if (a[0] == "time")
            {
                foreach (string id in a.Length > 1 ? a.Skip(1).ToArray() : Campaign.Tracks.Select(q => q.Id).ToArray())
                {
                    var info = Report.Find(id); var t = Report.Dress(info);
                    for (int r = 0; r < t.Routes.Count; r++) { var l = Load(t, info.Id, r, out double time); if (l == null) { Console.WriteLine($"{id,-14} {t.Routes[r].Name,-10} no line"); continue; } var c = Driver.Run(new RaceSim(t, new VehicleTuning(), SurfaceTable.Default()), l, new Driver(l)); Console.WriteLine($"{id,-14} {t.Routes[r].Name,-10} stored {time,7:0.000}  drives {(c.Finished ? c.Time.ToString("0.000") : "NOT: " + c.Why)}"); }
                }
                return 0;
            }
            if (a[0] == "rewrite") { foreach (string id in a.Skip(1)) { var info = Report.Find(id); var t = Report.Dress(info); for (int r = 0; r < t.Routes.Count; r++) { var l = Load(t, info.Id, r, out double time); if (l != null) Save(info.Id, r, l, time); Console.WriteLine($"{id} {r}: {(l != null ? "written" : "no line")}"); } } return 0; }
            double secs = double.Parse(a[0]); int threads = int.Parse(a[1]); var ids = a.Length > 2 ? a.Skip(2).ToArray() : Campaign.Tracks.Select(t => t.Id).ToArray();
            foreach (string id in ids)
            {
                var info = Report.Find(id); var t = Report.Dress(info);
                for (int r = 0; r < t.Routes.Count; r++)
                {
                    var l = Load(t, info.Id, r, out double old); double was = 1e9; if (l != null) { var c = Driver.Run(new RaceSim(t, new VehicleTuning(), SurfaceTable.Default()), l, new Driver(l)); was = c.Finished ? c.Time : 1e9; }
                    var log = new List<string>(); var b = Optimiser.Evolve(t, l, secs, Environment.TickCount & 0xffff, log.Add, threads, secs > 100 ? 6 : 4, t.Routes[r]); var res = Driver.Run(new RaceSim(t, new VehicleTuning(), SurfaceTable.Default()), b, new Driver(b));
                    if (res.Finished && res.Time < was) { string file = PathOf(info.Id, r), old0 = File.Exists(file) ? File.ReadAllText(file) : null; Save(info.Id, r, b, res.Time); var again = Load(t, info.Id, r, out _); var check = Driver.Run(new RaceSim(t, new VehicleTuning(), SurfaceTable.Default()), again, new Driver(again)); if (!check.Finished || Math.Abs(check.Time - res.Time) > 1e-6) { Console.WriteLine($"{info.Id} {t.Routes[r].Name}: stored line does not repeat ({(check.Finished ? check.Time.ToString("0.000") : check.Why)}), keeping the old one"); if (old0 != null) File.WriteAllText(file, old0); } }
                    Console.WriteLine($"{info.Id} {t.Routes[r].Name}: stored {(old > 0 ? old.ToString("0.000") : "-")}, drives {(was < 1e8 ? was.ToString("0.000") : "-")}, now {(res.Finished ? res.Time.ToString("0.000") : "FAILED " + res.Why)}; {string.Join("; ", log)}");
                }
            }
            return 0;
        }

        static (RunResult res, Ghost g, int at) Record(TrackData t, TrackInfo info, Line l, string name, int look)
        {
            var race = new RaceSim(t, new VehicleTuning(), SurfaceTable.Default()); var rec = new GhostRecorder(); var d = new Driver(l); race.Restart(true); d.Reset(); int wild = 0;
            for (int i = 0; i < 16000; i++)
            {
                var inp = d.Drive(race.Car.S); race.Step(inp); rec.Step(race, inp); if (race.Phase == RacePhase.Finished && race.Tick * VehicleSim.Dt > race.FinishTime + 0.35) break; if (race.Car.S.Ground > 0) wild = Driver.OnLand(race.Car.S) ? wild + 1 : 0; if (race.Respawns > 0 || race.Events.OutOfBounds || wild > 40) return (new RunResult { Why = "off the road" }, null, d.Station);
            }
            if (race.Phase != RacePhase.Finished) return (new RunResult { Why = "too slow" }, null, d.Station); return (new RunResult { Finished = true, Time = race.FinishTime }, rec.Finish(race, info.Id, name, look), 0);
        }

        /// <summary>touch track route margin d0 d1 : contacts of a run between two distances, with the surface and the place on the road.</summary>
        public static int Touch(string[] a)
        {
            double D(string x) => double.Parse(x, System.Globalization.CultureInfo.InvariantCulture); var info = Report.Find(a[0]); var t = Report.Dress(info); var l = Load(t, info.Id, int.Parse(a[1]), out _); l.Speeds(D(a[2])); var race = new RaceSim(t, new VehicleTuning(), SurfaceTable.Default()); var d = new Driver(l); race.Restart(true); d.Reset(); double d0 = D(a[3]), d1 = D(a[4]);
            for (int i = 0; i < 9000; i++)
            {
                race.Step(d.Drive(race.Car.S)); double at = race.Tracker.Position.Distance; if (at < d0 || at > d1 || race.Respawns > 0) continue; var s = race.Car.S; int st = d.Station; var road = l.R[st]; var n = road.At(l.S[st], 0); V3 q = n.InverseTransformPoint(s.P);
                Console.Write($"{i * 0.01,6:0.00} d{at,5:0} v{s.Kmh,4:0} x{q.x,6:0.00} y{q.y,5:0.00} (road -{road.Sample(l.S[st]).WL:0.0}..{road.Sample(l.S[st]).WR:0.0}) vup{V3.Dot(s.V, n.q.Up),5:0.0} up{s.Q.Up.y,5:0.00}  "); for (int k = 0; k < 4; k++) { var w = s.Wheel(k); Console.Write(w.Contact ? $"{w.Surface}:{w.Length:0.00} " : "- "); } foreach (var im in race.Car.Events.Impacts) { V3 at2 = n.InverseTransformPoint(im.Point); Console.Write($" HIT {im.Speed:0.0} m/s n({im.Normal.x:0.00},{im.Normal.y:0.00},{im.Normal.z:0.00}) at {at2.x:0.00},{at2.y:0.00}"); } Console.WriteLine();
            }
            return 0;
        }

/// <summary>pace track [margin...] : how the stored lines fare at a slower pace, and where they fail.</summary>
        public static int PaceReport(string[] a)
        {
            var info = Report.Find(a[0]); var t = Report.Dress(info);
            if (a.Length > 3) { var x = Load(t, info.Id, int.Parse(a[1]), out _); x.Speeds(double.Parse(a[2], System.Globalization.CultureInfo.InvariantCulture)); var res = Driver.Run(new RaceSim(t, new VehicleTuning(), SurfaceTable.Default()), x, new Driver(x), 150, true); Console.WriteLine(res.Finished ? $"{res.Time:0.000} s" : res.Why); Proving.Dump(res, x, a.Length > 5 ? int.Parse(a[5]) : 10, double.Parse(a[3]), double.Parse(a[4])); return 0; }
            var ms = a.Length > 1 ? a.Skip(1).Select(x => double.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray() : new[] { 1, 0.99, 0.97, 0.95, 0.92, 0.88, 0.84, 0.8, 0.7, 0.6, 0.5 };
            for (int i = 0; i < t.Routes.Count; i++)
            {
                var b = Load(t, info.Id, i, out double time); if (b == null) continue; Console.WriteLine($"{info.Id} route {i}, best {time:0.000}");
                var rows = new string[ms.Length]; System.Threading.Tasks.Parallel.For(0, ms.Length, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 4 }, k =>
                {
                    var l = b.Clone(); l.Speeds(ms[k]); var r = Record(t, info, l, "", 0); if (r.res.Finished) { rows[k] = $"  {ms[k]:0.00}  {r.res.Time:0.000}"; return; }
                    int at = Math.Min(r.at, l.N - 1); var road = l.R[at]; var mark = road.Marks.Where(m => m.Value <= l.S[at]).OrderByDescending(m => m.Value).Select(m => m.Key).FirstOrDefault(); rows[k] = $"  {ms[k]:0.00}  {r.res.Why} at {l.D[at]:0} m ({road.Name}@{l.S[at]:0}, after '{mark}'), target there {l.V[at] * 3.6:0} km/h";
                }); foreach (var row in rows) Console.WriteLine(row);
            }
            return 0;
        }

                /// <summary>ghosts [track...] : times and splits of the shipped ghosts and of the stored lines, and how they relate to the medal times.</summary>
        public static int Ghosts(string[] a)
        {
            foreach (var info in Campaign.Tracks.Where(t => a.Length == 0 || a.Contains(t.Id)))
            {
                string f = System.IO.Path.Combine(Shots.Root(), "Assets/Overcrest/Resources/Ghosts", info.Id + ".bytes"); if (!System.IO.File.Exists(f)) { Console.WriteLine(info.Id + ": no ghosts"); continue; }
                var all = Ghost.ReadAll(System.IO.File.ReadAllBytes(f)); string S(double[] d) => string.Join(" ", d.Select(x => x.ToString("0.00").PadLeft(6))); Console.WriteLine(info.Id); foreach (var g in all) Console.WriteLine($"  {g.Name,-8} {g.Time,7:0.000}  target {(Array.IndexOf(Medal.Names, g.Name) is int m && m > 0 ? Medal.Time(all[0].Time, m) : 0),6:0.00}  {S(g.Splits)}");
                var t = new TrackBuilder(info).Build(new Scenery(Theme.For(info))); for (int i = 0; i < t.Routes.Count; i++) { var l = Load(t, info.Id, i, out double time); if (l == null) continue; var r = new RaceSim(t, new VehicleTuning(), SurfaceTable.Default()); r.Restart(true); var d = new Driver(l); while (r.Phase != RacePhase.Finished && r.Tick < 20000) r.Step(d.Drive(r.Car.S)); Console.WriteLine($"  route {i}  {r.FinishTime,7:0.000}  stored {time,6:0.00}  {S(r.Splits)}"); }
            }
            return 0;
        }

/// <summary>
        /// medals [track...] : writes Resources/Ghosts. The apex is the driver's best run. Every medal is the same driver taking the
        /// corners more carefully, at a pace that comes close to the time to beat; the run is then stretched to that time exactly.
        /// </summary>
        /// <summary>Runs without slides on purpose, at many paces, on the fast line, on the plain racing line and between the two.</summary>
        private static List<Ghost> Steady(TrackData t, TrackInfo info, List<Line> lines)
        {
            const int Paces = 22; var mixes = new[] { 1, 0.7, 0.4, 0 }; var all = new Ghost[lines.Count * Paces * mixes.Length];
            System.Threading.Tasks.Parallel.For(0, all.Length, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 3 }, i =>
            {
                var l = lines[i / (Paces * mixes.Length)].Clone(); double mix = mixes[i % mixes.Length]; if (mix < 1) { for (int k = 0; k < l.Bias.Length; k++) l.Bias[k] *= mix; l.Place(); l.FindCorners(); }
                foreach (var c in l.Corners) { c.Scale = Math.Min(c.Scale, 1.05); if (!l.Surf[(int)l.Sf[c.Apex]].Loose) c.Drift = false; } l.Speeds(0.98 - i / mixes.Length % Paces * 0.018);
                var r = Record(t, info, l, "", 0); if (r.res.Finished) all[i] = r.g;
            });
            return all.Where(g => g != null).ToList();
        }

        public static int Medals(string[] a)
        {
            string dir = Path.Combine(Shots.Root(), "Assets/Overcrest/Resources/Ghosts"); Directory.CreateDirectory(dir); var ids = a.Length > 0 ? a : Campaign.Tracks.Select(t => t.Id).ToArray(); int fail = 0;
            System.Threading.Tasks.Parallel.ForEach(ids, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 3 }, id =>
            {
                var clock = System.Diagnostics.Stopwatch.StartNew(); int runs = 0; var info = Report.Find(id); var t = Report.Dress(info); var lines = Enumerable.Range(0, t.Routes.Count).Select(r => Load(t, info.Id, r, out _)).Where(l => l != null).Select(l => (l, r: Record(t, info, l, Medal.Apex, 4))).Where(q => q.r.res.Finished).OrderBy(q => q.r.res.Time).ToList();
                if (lines.Count == 0) { Console.WriteLine($"{info.Id}: no line finishes"); fail++; return; }
                var apex = lines[0].r.g; double top = apex.Time; string note = "";
                // Where even that fails, one of the crowd (see Crowd) who gets round without a mistake at that pace.
                List<(Ghost g, double skill)> people = null;
                List<Ghost> steady = null;
                // The run whose time comes closest to the time to beat. Where a careful pace fails, the run-up to that place is driven at full speed, as anybody would.
                Ghost Pace(double want, string name, int look)
                {
                    double Off(Ghost g) => g == null ? 9 : g.Time > want * 1.025 ? 5 + g.Time : Math.Abs(want / g.Time - 1);
                    Ghost pick = null; foreach (var q in lines)
                    {
                        var keep = new bool[q.l.N]; double m = DM.Clamp(1 - (want / q.r.res.Time - 1) * 0.6, 0.6, 0.998); int repairs = 0;
                        for (int i = 0; i < 40 && m > 0.25; i++)
                        {
                            var l = q.l.Clone(); l.Keep = keep; l.Speeds(m); runs++; var r = Record(t, info, l, name, look);
                            if (!r.res.Finished)
                            {
                                if (++repairs > 24) break; int e = Math.Min(r.at, l.N - 1), j = e; while (j > 1 && l.D[e] - l.D[j] < 320 && !(l.Gap[j] && !l.Gap[j - 1])) j--; if (l.D[e] - l.D[j] >= 320) j = e; int k = j; while (k > 0 && keep[k]) k--; int from = k; while (k > 0 && l.D[from] - l.D[k] < 90) keep[k--] = true; for (k = j; k <= e; k++) keep[k] = true; continue;
                            }
                            if (Off(r.g) < Math.Min(1, Off(pick))) pick = r.g; double off = want / r.res.Time - 1; if (off >= 0 && off < 0.004) break; m = Math.Min(0.998, m - (off > 0 ? DM.Clamp(off * 0.7, 0.003, 0.08) : DM.Clamp(off * 0.6, -0.05, -0.003)));
                        }
                        if (Off(pick) < 0.012) break;
                    }
                    if (Off(pick) > 0.012)
                    {
                        steady ??= Steady(t, info, lines.Select(q => q.l).ToList()); var calm = steady.OrderBy(Off).FirstOrDefault(); if (Off(calm) < Math.Min(1, Off(pick))) { pick = calm; note += " (another line)"; }
                    }
                    if (Off(pick) > 0.02)
                    {
                        people ??= Crowd.Clean(t, info, 96); var fit = people.OrderBy(x => Math.Max(0.012, Off(x.g))).ThenByDescending(x => x.skill).FirstOrDefault();
                        if (Off(fit.g) < Math.Min(1, Off(pick))) { pick = fit.g; pick.Name = name; pick.Look = look; note += " (one of the crowd)"; }
                    }
                    if (pick == null) pick = lines[0].r.g; double factor = want / pick.Time; var g = pick.Stretched(factor); g.Name = name; g.Look = look; note += $"  {name} {want:0.000} (x{factor:0.000})"; return g;
                }
                double crest = Math.Floor(top * Medal.Crest(info.Difficulty) * 1000) / 1000; var all = new List<Ghost> { Pace(crest, "Crest", 4) };
                foreach (var (tier, look) in new[] { (Medal.GoldTier, 3), (Medal.SilverTier, 6), (Medal.BronzeTier, 7) }) all.Add(Pace(Medal.Time(crest, tier), Medal.Names[tier], look)); all.Add(apex);
                var data = Ghost.WriteAll(all); File.WriteAllBytes(Path.Combine(dir, info.Id + ".bytes"), data); var back = Ghost.ReadAll(data); double worst = 0; for (int i = 0; i < back[0].Frames.Count; i++) worst = Math.Max(worst, (back[0].Frames[i].P - all[0].Frames[i].P).Length);
                Console.WriteLine($"{info.Id}: apex {top:0.000}{note}, {data.Length / 1024} kB, {runs} runs, {clock.Elapsed.TotalSeconds:0} s, storage error {worst * 1000:0.0} mm");
            });
            return fail;
        }
    }
}
