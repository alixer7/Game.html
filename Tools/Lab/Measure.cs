using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Overcrest.Core;

namespace Overcrest.Lab
{
    /// <summary>
    /// Measures a track the way the 25 tracks of Trackmania's Summer 2026 campaign were measured (Docs/Summer2026.md): the fastest
    /// known run, one sample every 0.05 s, the same definitions. Beside each figure stands the range of the campaign.
    /// </summary>
    public static class Measure
    {
        /// <summary>10, 50 and 90 % of the 25 tracks.</summary>
        static readonly (string key, string what, double lo, double mid, double hi)[] Campaign25 =
        {
            ("avg", "average speed (km/h)", 209, 245, 351), ("max", "top speed (km/h)", 303, 388, 586), ("hrange", "height range (m)", 26, 79, 151), ("vert", "climb + drop (m/km)", 48, 113, 177),
            ("bends", "bends per minute", 14.8, 18.3, 24.9), ("deg", "degrees turned per km", 256, 495, 639), ("big", "bends over 120 deg", 1, 4, 7.6), ("rev", "wheel reversals per minute", 22, 31.7, 44.7),
            ("steer", "% steering", 37, 52, 78), ("brake", "% braking", 0.4, 1.8, 7), ("slide", "% sliding", 19, 32, 63), ("air", "% in the air", 0.8, 13.5, 23.9), ("fl", "flights per minute", 0.5, 7.9, 17),
            ("bank", "% banked over 10 deg", 11, 27, 44), ("slope", "% sloped over 5 deg", 17, 30, 49), ("outward", "% of turning that hangs outwards", 0.1, 6.7, 18), ("inward", "% of turning banked in", 13, 33, 57),
            ("surfs", "surfaces", 1, 2, 5), ("chg", "surface changes per minute", 0, 8.9, 17.4), ("event", "seconds between events", 0.72, 0.84, 1.15), ("gapmax", "longest pause (s)", 2.1, 2.9, 3.7),
            ("ingr", "ingredients per bend", 1.17, 2.0, 2.49), ("plain", "% plain bends", 0, 10, 30), ("still", "% wheel still over 1 s", 0, 8, 16), ("border", "% between two barriers", 3, 27, 83),
            ("pave50", "paved width, median (m)", 24, 32, 71), ("pave90", "paved width, 90 % (m)", 24, 104, 128), ("open50", "drivable width, median (m)", 24, 64, 156), ("open90", "drivable width, 90 % (m)", 24, 232, 264),
            ("wchg", "width changes per minute", 25, 73, 107), ("ground", "% on the ground or an embankment", 32, 71, 90), ("high", "% on pillars or free", 4, 13, 41), ("cp", "seconds per checkpoint", 3.6, 4.5, 5.4),
        };

        public static int Run(string[] a)
        {
            if (a.Length > 1 && a[1] == "detail") { var i1 = Report.Find(a[0]); var t1 = Report.Dress(i1); One(t1, Best.Load(t1, i1.Id, 0, out _) ?? Line.Create(t1, t1.Routes[0]), Console.WriteLine); return 0; }
            if (a.Length > 0 && a[0] == "rules") return Rules(a.Skip(1).ToArray());
            var ids = a.Length > 0 ? a : Campaign.Tracks.Select(t => t.Id).ToArray(); var res = new Dictionary<string, double>[ids.Length];
            Parallel.For(0, ids.Length, new ParallelOptions { MaxDegreeOfParallelism = 3 }, i => { var info = Report.Find(ids[i]); var t = Report.Dress(info); var l = Best.Load(t, info.Id, 0, out _) ?? Line.Create(t, t.Routes[0]); res[i] = One(t, l); });
            Console.WriteLine($"{"",-36}{"campaign 10/50/90 %",-22}" + string.Join("", ids.Select(i => $"{(i.Length > 7 ? i.Substring(0, 7) : i),8}")) + "   outside");
            foreach (var c in Campaign25)
            {
                var v = res.Select(r => r.TryGetValue(c.key, out double x) ? x : double.NaN).ToArray(); string f = c.mid < 10 ? "0.0" : "0"; int below = v.Count(x => x < c.lo), above = v.Count(x => x > c.hi);
                Console.WriteLine($"{c.what,-36}{c.lo.ToString(f) + " / " + c.mid.ToString(f) + " / " + c.hi.ToString(f),-22}" + string.Join("", v.Select(x => $"{x.ToString(f) + (x < c.lo ? "-" : x > c.hi ? "+" : " "),8}")) + $"   {(below > 0 ? below + " below " : "")}{(above > 0 ? above + " above" : "")}");
            }
            return 0;
        }

        /// <summary>The design rules S1 to S13 of Docs/Summer2026.md, one line per track; a value outside is marked with "!".</summary>
        static int Rules(string[] a)
        {
            foreach (string id in a.Length > 0 ? a : Campaign.Tracks.Select(t => t.Id).ToArray())
            {
                var info = Report.Find(id); var t = Report.Dress(info); var o = One(t, Best.Load(t, info.Id, 0, out _) ?? Line.Create(t, t.Routes[0])); if (o.Count == 0) continue; bool first = info.Difficulty <= 1;
                string V(string k, double lo, double hi, string f = "0") { double x = o[k]; return x.ToString(f) + (x < lo ? "!<" + lo.ToString(f) : x > hi ? "!>" + hi.ToString(f) : ""); }
                Console.WriteLine($"{info.Id}: {o["time"]:0.00} s {o["len"]:0} m, {o["avg"]:0}/{o["max"]:0} km/h | S1 land {V("ground", 60, 101)} free {V("high", -1, 25)} | S2 wide {V("open50", 35, 1e9)}/{V("open90", 90, 1e9)}, >80 m {V("wide", 2, 99)} | S3 walls {V("border", -1, first ? 50 : 30)} | S4 brake {V("brake", -1, info.Difficulty >= 5 ? 12 : 8, "0.0")} | S5 still {V("still", -1, 16)} | S6 ingr {V("ingr", first ? 1.2 : 1.7, 99, "0.0")} plain {V("plain", -1, first ? 40 : 20)} | S7 event {V("event", 0, 1.1, "0.00")} pause {V("gapmax", 0, 3.7, "0.0")} | S8 climb {V("vert", 50, 180)} range {V("hrange", first ? 25 : 45, 999)} | S9 flights {V("fl", first ? 1 : 4, 14, "0.0")} keeps {V("keep", 0.9, 9, "0.00")} | S12 cp {V("cp", 3.6, 5.5, "0.0")} | banked in {o["inward"]:0} out {o["outward"]:0}, bends {o["bends"]:0}/min, surfaces {o["surfs"]:0}, changes {o["chg"]:0.0}/min");
            }
            return 0;
        }

        static List<(int a, int b)> Runs(int n, Func<int, bool> on) { var l = new List<(int, int)>(); for (int i = 0; i < n; i++) if (on(i)) { int j = i; while (j + 1 < n && on(j + 1)) j++; l.Add((i, j)); i = j; } return l; }

        public static Dictionary<string, double> One(TrackData t, Line line, Action<string> log = null)
        {
            var o = new Dictionary<string, double>(); var run = Driver.Run(Grade.Fresh(t), line, new Driver(line), 200, true); if (!run.Finished) { Console.WriteLine($"{t.Info.Id}: line does not finish ({run.Why})"); return o; }
            const int Every = 5; const double dt = 0.05; var s = new List<VehicleState>(); var inp = new List<VehicleInput>(); for (int i = 0; i < run.Trace.Count; i += Every) { s.Add(run.Trace[i]); inp.Add(run.Inputs[i]); }
            int n = s.Count; double T = run.Time; var len = new double[n]; for (int i = 1; i < n; i++) len[i] = len[i - 1] + (s[i].P - s[i - 1].P).Length; double L = len[n - 1]; double Pc(IEnumerable<double> q, double p) { var x = q.OrderBy(z => z).ToArray(); return x.Length == 0 ? 0 : x[(int)Math.Min(x.Length - 1, p * (x.Length - 1) + 0.5)]; }
            bool G(int i) => s[i].Ground > 0; double Share(Func<int, bool> f) => Enumerable.Range(0, n).Count(f) * 100.0 / n;
            o["time"] = T; o["len"] = L; o["avg"] = L / T * 3.6; o["max"] = s.Max(x => x.Kmh); o["hrange"] = s.Max(x => x.P.y) - s.Min(x => x.P.y); double vert = 0; for (int i = 1; i < n; i++) vert += Math.Abs(s[i].P.y - s[i - 1].P.y); o["vert"] = vert / L * 1000;
            // heading and curvature of the path
            var hd = new double[n]; for (int i = 0; i < n; i++) { hd[i] = Math.Atan2(s[i].V.x, s[i].V.z); if (i > 0) { while (hd[i] - hd[i - 1] > Math.PI) hd[i] -= 2 * Math.PI; while (hd[i] - hd[i - 1] < -Math.PI) hd[i] += 2 * Math.PI; } }
            double Vh(int i) => Math.Sqrt(s[i].V.x * s[i].V.x + s[i].V.z * s[i].V.z); var w = new double[n]; for (int i = 1; i < n - 1; i++) w[i] = Vh(i) > 5 ? (hd[i + 1] - hd[i - 1]) / (2 * dt) : 0; var ws = new double[n]; for (int i = 0; i < n; i++) { double q = 0; int c = 0; for (int j = Math.Max(0, i - 2); j <= Math.Min(n - 1, i + 2); j++) { q += w[j]; c++; } ws[i] = q / c; }
            double turned = 0; for (int i = 1; i < n; i++) if (Vh(i) > 5) turned += Math.Abs(hd[i] - hd[i - 1]); o["deg"] = turned * 57.3 / L * 1000;
            double Bank(int i) => Math.Asin(DM.Clamp(s[i].Q.Right.y, -1, 1)) * 57.3; double Slope(int i) => Math.Asin(DM.Clamp(s[i].Q.Forward.y, -1, 1)) * 57.3;
            // bends: stretches that curve one way with less than 450 m radius, by more than 12 degrees
            int Sg(int i) { double k = Vh(i) > 8 ? ws[i] / Vh(i) : 0; return k > 1 / 450.0 ? 1 : k < -1 / 450.0 ? -1 : 0; }
            var bends = new List<(int a, int b, double ang)>(); for (int i = 0; i < n;) { int g = Sg(i); if (g == 0) { i++; continue; } int j = i, gap = 0, e = i; while (j + 1 < n && (Sg(j + 1) == g || Sg(j + 1) == 0 && gap < 6)) { j++; if (Sg(j) == 0) gap++; else { gap = 0; e = j; } } double ang = Math.Abs(hd[e] - hd[i]) * 57.3; int air = 0; for (int q = i; q <= e; q++) if (!G(q)) air++; if (ang > 12 && e - i > 4 && air < 0.6 * (e - i + 1)) bends.Add((i, e, ang)); i = j + 1; }
            o["bends"] = bends.Count / T * 60; o["big"] = bends.Count(b => b.ang > 120);
            var flights = Runs(n, i => !G(i)).Where(f => f.b - f.a + 1 >= 4).ToArray(); o["fl"] = flights.Length / T * 60; o["keep"] = flights.Length == 0 ? 1 : flights.Min(f => s[Math.Min(n - 1, f.b + 3)].Kmh / Math.Max(1, s[Math.Max(0, f.a - 1)].Kmh)); o["air"] = Share(i => !G(i));
            int rev = 0, last = 0; for (int i = 0; i < n; i++) { int g = inp[i].SteerF > 0.3 ? 1 : inp[i].SteerF < -0.3 ? -1 : 0; if (g != 0) { if (last != 0 && g != last) rev++; last = g; } } o["rev"] = rev / T * 60;
            o["steer"] = Share(i => Math.Abs(inp[i].SteerF) > 0.5); o["brake"] = Share(i => inp[i].Brake); o["slide"] = Share(i => G(i) && Math.Abs(Math.Sin(s[i].Slip)) * s[i].Speed > 1.5);
            o["bank"] = Share(i => G(i) && Math.Abs(Bank(i)) > 10); o["slope"] = Share(i => G(i) && Math.Abs(Slope(i)) > 5);
            // the car's right side is up when it leans left; a bend to the right (w > 0) banked in has the right side down
            var turning = Enumerable.Range(0, n).Where(i => G(i) && Math.Abs(ws[i]) > 0.25).ToArray(); double Out(int i) => Bank(i) * Math.Sign(ws[i]); o["outward"] = turning.Count(i => Out(i) > 5) * 100.0 / Math.Max(1, turning.Length); o["inward"] = turning.Count(i => Out(i) < -8) * 100.0 / Math.Max(1, turning.Length);
            // surfaces
            string Sf(int i) { if (!G(i)) return "air"; var c = new Dictionary<Surf, int>(); for (int k = 0; k < 4; k++) { var q = s[i].Wheel(k); if (q.Contact) { var u = q.Surface == Surf.Curb ? Surf.Asphalt : q.Surface; c[u] = c.TryGetValue(u, out int z) ? z + 1 : 1; } } return c.Count == 0 ? "air" : c.OrderByDescending(z => z.Value).First().Key.ToString(); }
            var m = Enumerable.Range(0, n).Select(Sf).ToArray(); var seq = new List<string>(); var ev = new List<double>(); { string prev = null, cur = null; int cnt = 0; for (int i = 0; i < n; i++) { if (m[i] == "air") continue; if (m[i] == cur) cnt++; else { cur = m[i]; cnt = 1; } if (cnt == 6 && cur != prev) { if (prev != null) ev.Add((i - 5) * dt); prev = cur; seq.Add(cur); } } }
            o["surfs"] = seq.Distinct().Count(); o["chg"] = Math.Max(0, seq.Count - 1) / T * 60;
            foreach (var b in bends) ev.Add(b.a * dt); foreach (var f in flights) { ev.Add(f.a * dt); ev.Add(f.b * dt); } foreach (var q in Runs(n, i => G(i) && Math.Abs(Bank(i)) > 10).Concat(Runs(n, i => G(i) && Math.Abs(Slope(i)) > 6))) if (q.b - q.a > 5) { ev.Add(q.a * dt); ev.Add(q.b * dt); } foreach (var q in Runs(n, i => inp[i].Brake)) ev.Add(q.a * dt);
            ev.Sort(); var evs = new List<double>(); foreach (double e in ev) if (evs.Count == 0 || e - evs[evs.Count - 1] > 0.25) evs.Add(e); o["event"] = T / Math.Max(1, evs.Count); double gm = 0, pe = 0; foreach (double e in evs) { gm = Math.Max(gm, e - pe); pe = e; } o["gapmax"] = Math.Max(gm, T - pe);
            // what a bend is made of besides turning: a change of ground, a slope, a bank, the brake, a take-off or landing
            var ing = bends.Select(b => { int k = 0, a = b.a, e = b.b; if (Enumerable.Range(Math.Max(0, a - 6), Math.Min(n, e + 7) - Math.Max(0, a - 6)).Select(i => m[i]).Where(x => x != "air").Distinct().Count() > 1) k++; double sh(Func<int, bool> f) => Enumerable.Range(a, e - a + 1).Count(f) / (double)(e - a + 1); if (sh(i => Math.Abs(Slope(i)) > 8) > 0.2) k++; if (sh(i => Math.Abs(Bank(i)) > 10) > 0.2) k++; if (sh(i => inp[i].Brake) > 0.05) k++; if (Enumerable.Range(Math.Max(0, a - 8), Math.Min(n, e + 9) - Math.Max(0, a - 8)).Any(i => !G(i))) k++; return k; }).ToArray();
            o["ingr"] = ing.Length > 0 ? ing.Average() : 0; o["plain"] = ing.Length > 0 ? ing.Count(k => k == 0) * 100.0 / ing.Length : 0; o["still"] = Runs(n, i => Math.Abs(inp[i].SteerF) < 0.15).Select(q => (q.b - q.a + 1) * dt).Where(x => x > 1).Sum() / T * 100;
            if (log != null)
            {
                string At(int i) { int q = Math.Min(run.TraceDist.Count - 1, i * Every); return $"{i * dt,6:0.00} s {run.TraceDist[q],5:0} m"; }
                string Place(int i) { double d = run.TraceDist[Math.Min(run.TraceDist.Count - 1, i * Every)]; string name = ""; foreach (var leg in t.Routes[0].Legs) foreach (var mk in leg.Road.Marks) { double md = leg.D0 + (mk.Value - leg.S0) / Math.Max(1e-6, leg.S1 - leg.S0) * (leg.D1 - leg.D0); if (mk.Value >= leg.S0 && mk.Value <= leg.S1 && md <= d + 1) name = mk.Key; } return name; }
                log($"{t.Info.Id}: {T:0.00} s, {L:0} m");
                for (int b = 0; b < bends.Count; b++)
                {
                    var (x, y, ang) = bends[b]; double lo = 1e9, dist = 0, lat = 0; for (int i = x; i <= y; i++) { lo = Math.Min(lo, s[i].Kmh); lat = Math.Max(lat, Math.Abs(ws[i]) * Vh(i)); if (i > x) dist += (s[i].P - s[i - 1].P).Length; }
                    double lock1 = Enumerable.Range(x, y - x + 1).Average(i => Math.Abs(inp[i].SteerF)), br = Enumerable.Range(x, y - x + 1).Count(i => inp[i].Brake) * dt, bk = Enumerable.Range(x, y - x + 1).Average(i => Bank(i) * -Math.Sign(hd[y] - hd[x])), sl = Enumerable.Range(x, y - x + 1).Average(i => Slope(i));
                    log($"  bend {At(x)} {(hd[y] > hd[x] ? "right" : "left "),5} {ang,4:0} deg  radius {dist / (ang / 57.3),4:0} m  {s[x].Kmh,4:0} > {lo,4:0} > {s[y].Kmh,4:0} km/h  lat {lat,3:0}  wheel {lock1 * 100,3:0} %  brake {br:0.00} s  bank {bk,4:0}  slope {sl,4:0}  extras {ing[b]}  {string.Join("+", Enumerable.Range(x, y - x + 1).Select(i => m[i]).Distinct())}  [{Place(x)}]");
                }
                foreach (var q in Runs(n, i => Math.Abs(inp[i].SteerF) < 0.15).Where(q => (q.b - q.a + 1) * dt > 1)) log($"  still {q.a * dt:0.0} to {(q.b + 1) * dt:0.0} s: {(q.b - q.a + 1) * dt:0.0} s from {s[q.a].Kmh:0} to {s[q.b].Kmh:0} km/h  [{Place(q.a)}]");
                for (int e = 0; e + 1 < evs.Count; e++) if (evs[e + 1] - evs[e] > 2) log($"  pause {evs[e]:0.0} to {evs[e + 1]:0.0} s: {evs[e + 1] - evs[e]:0.0} s at {s[Math.Min(n - 1, (int)(evs[e] / dt))].Kmh:0} km/h  [{Place((int)(evs[e] / dt))}]");
                foreach (var q in Runs(n, i => inp[i].Brake)) if (q.b - q.a >= 3) log($"  brake {At(q.a)} for {(q.b - q.a + 1) * dt:0.00} s from {s[q.a].Kmh:0} to {s[Math.Min(n - 1, q.b + 1)].Kmh:0}  [{Place(q.a)}]");
                foreach (var f in flights) log($"  flight {At(f.a)} {(f.b - f.a + 1) * dt:0.00} s {len[f.b] - len[f.a]:0} m, {s[Math.Max(0, f.a - 1)].Kmh:0} > {s[Math.Min(n - 1, f.b + 3)].Kmh:0} km/h, {s[f.b].P.y - s[f.a].P.y:+0;-0} m  [{Place(f.a)}]");
            }
            Space(t, s, o, Pc); o["cp"] = T / (t.CheckpointCount + 1); return o;
        }

        /// <summary>What lies to the left and right of the car: road, other ground one can drive on, barriers; and what carries it.</summary>
        static void Space(TrackData t, List<VehicleState> s, Dictionary<string, double> o, Func<IEnumerable<double>, double, double> pc)
        {
            var w = new CollisionWorld(t.Collision); var pave = new List<double>(); var open = new List<double>(); int border = 0, ground = 0, high = 0, count = 0; var tr = new TrackTracker(t); var land = t.Terrain;
            for (int i = 0; i < s.Count; i++)
            {
                tr.Update(s[i].P); if (i % 4 != 0 || s[i].Ground <= 0 || s[i].Speed < 5) continue; count++; V3 r = new V3(s[i].V.z, 0, -s[i].V.x).Normalized, p0 = s[i].P; double wp = 4, wo = 4; int walls = 0; var at = tr.Position; var road = t.Routes[at.Route].Legs[at.Leg].Road; var node = road.Sample(at.S);
                foreach (int sg in new[] { 1, -1 })
                {
                    V3 p = p0; bool pv = true, wall = false; Surf here = s[i].W0.Contact ? s[i].W0.Surface : Surf.Asphalt;
                    for (double d = 4; d <= 128; d += 4)
                    {
                        V3 q = new V3(p0.x + r.x * d * sg, p.y, p0.z + r.z * d * sg); V3 dir = q - p; double l = dir.Length;
                        if (w.Raycast(p + V3.Up * 0.35, dir / l, l, out RayHit side) && Math.Abs(side.FaceN.y) < 0.35 && side.Surface != Surf.Wild) { if (d <= 32) wall = true; break; }
                        if (!w.Raycast(q + V3.Up * 5, -V3.Up, 14, out RayHit h) || h.FaceN.y < 0.45 || h.Surface == Surf.Wild || h.Surface == Surf.Barrier) break;
                        V3 g = q + V3.Up * (5 - h.T); if (Math.Abs(g.y + 0.6 - p.y) > 5) break; bool same = h.Surface == here || h.Surface == Surf.Curb; if (!same) pv = false; if (pv) wp += 4; wo += 4; p = g + V3.Up * 0.6;
                    }
                    if (wall) walls++;
                }
                pave.Add(wp); open.Add(wo); if (walls == 2) border++;
                // carried by the land when the ground beneath the road is close, or when the road is built as one that lies on it
                var sp = road.SpanAt(at.S, out bool gap); double floor = t.Ground != null ? t.Ground.At(s[i].P.x, s[i].P.z) : land != null ? land.At(s[i].P.x, s[i].P.z) : -1e9; if (sp != null && sp.Body == BodyKind.Ground || s[i].P.y - floor < 3) ground++; else high++;
            }
            { int k = 0, on = 0; foreach (double q in open) { if (q >= 80) { if (++on == 2) k++; if (on >= 14) on = 0; } else on = 0; } o["wide"] = k; } o["border"] = border * 100.0 / count; o["pave50"] = pc(pave, 0.5); o["pave90"] = pc(pave, 0.9); o["open50"] = pc(open, 0.5); o["open90"] = pc(open, 0.9); o["ground"] = ground * 100.0 / count; o["high"] = high * 100.0 / count;
            int wc = 0; for (int i = 1; i < pave.Count; i++) if (Math.Abs(pave[i] - pave[i - 1]) >= 6) wc++; o["wchg"] = wc / (s.Count * 0.05) * 60;
        }
    }
}
