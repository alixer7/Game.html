using System;
using System.Globalization;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Overcrest.Core;

namespace Overcrest.Lab
{
    /// <summary>Builds a track, drives it, and writes down what the design actually does: speeds, corners, jumps, routes.</summary>
    public static class Report
    {
        public static TrackInfo Find(string id) => id == "proving" ? Proving.Ground() : id == "parts" ? Parts.Ground() : id == "landtest" ? Parts.Land() : Campaign.Tracks.First(t => t.Id == id || t.Id.StartsWith(id));
        /// <summary>The track as the player gets it, scenery and its collision included.</summary>
        public static TrackData Dress(TrackInfo info) => new TrackBuilder(info).Build(new Scenery(Theme.For(info)));
        public static string OutDir = Environment.GetEnvironmentVariable("OC_OUT") ?? Path.Combine(Path.GetTempPath(), "overcrest-out");

        /// <summary>report track [seconds of optimisation per route] [detail]</summary>
        public static int Run(string[] a)
        {
            var info = Find(a[0]); double secs = a.Length > 1 ? double.Parse(a[1]) : 15; bool detail = a.Length > 2; Directory.CreateDirectory(OutDir);
            var sw = Stopwatch.StartNew(); var t = Dress(info);
            Console.WriteLine($"=== {info.Name} ({info.Id}) theme {Theme.Names[info.Theme]} difficulty {info.Difficulty}: built in {sw.ElapsedMilliseconds} ms, {t.Collision.TriCount} collision tris, {t.Mesh.TriangleCount} render tris, {t.CheckpointCount} checkpoints, height {t.Min.y:0}..{t.Max.y:0}, size {t.Max.x - t.Min.x:0} x {t.Max.z - t.Min.z:0}");
            foreach (var r in t.Roads) foreach (var j in r.Jumps) Jump(r, j);
            Clearance(t); Kinks(t, Console.WriteLine); Intruders(t); Headroom(t, Console.WriteLine);
            // routes are independent, so they are optimised side by side
            int cnt = t.Routes.Count; var results = new (Line line, RunResult res, string log, int cps)[cnt]; int per = Math.Max(1, Environment.ProcessorCount / cnt);
            System.Threading.Tasks.Parallel.For(0, cnt, i =>
            {
                var log = new List<string>(); var line = Optimiser.Improve(t, Line.Create(t, t.Routes[i]), secs, 1, log.Add, true, per);
                var race = new RaceSim(t, new VehicleTuning(), SurfaceTable.Default()); var res = Driver.Run(race, line, new Driver(line), 150, true); results[i] = (line, res, string.Join("; ", log), race.CheckpointsHit);
            });
            RunResult main = results[0].res;
            for (int i = 0; i < cnt; i++)
            {
                var (line, res, log, cps) = results[i]; var route = t.Routes[i];
                Console.WriteLine($"  route {route.Name}: {route.Length:0} m, {(res.Finished ? res.Time.ToString("0.000") + " s" : "FAILED " + res.Why)}, average {(res.Finished ? res.Dist / res.Time * 3.6 : 0):0} top {res.TopSpeed:0} km/h, drift {res.DriftTicks * 0.01:0.0} s, air {res.AirTicks * 0.01:0.0} s, wall ticks {res.WallTicks}, hardest landing {res.WorstLanding:0.0} m/s | {log}");
                Console.WriteLine("    splits " + string.Join(" ", res.Splits.Take(cps).Select(x => x.ToString("0.00"))));
                if (detail && (i == 0 || a.Length > 3)) Features(t, line, res);
                if (i == 0 || a.Length > 3) Marks(t, route, res);
            }
            string svg = Path.Combine(OutDir, info.Id + ".svg"); Map(svg, t, main); Console.WriteLine("  map " + svg);
            return main.Finished ? 0 : 1;
        }

        /// <summary>Looks for land or buildings inside the space cars drive and fly through.</summary>
        public static int Intruders(TrackData t)
        {
            var w = new CollisionWorld(t.Collision); int total = 0;
            foreach (var r in t.Roads)
            {
                double from = -1, last = -1; string what = "";
                void Flush() { if (from >= 0) Console.WriteLine($"  INTRUDER on {r.Name} from {from:0} to {last:0}: {what} near {r.Sample(from).P}"); from = -1; }
                // How far to the side one can drive, the slope beside the lane included.
                double Reach(double at, bool right) { var q = r.Sample(at); var sq = r.SpanAt(at, out bool g); double lane = right ? q.WR : q.WL; if (sq == null || g) return lane * 0.92; var e = right ? sq.Right : sq.Left; return e.Kind == EdgeKind.Quarter && sq.Tunnel <= 0 ? Math.Max(lane * 0.92, lane + (right ? q.QR * q.KR : q.QL * q.KL) * e.Slope - 1.0) : lane * 0.92; }
                for (double s = 1; s < r.Length - 3; s += 2)
                {
                    var n = r.Sample(s); var sp = r.SpanAt(s, out bool gap); string hit = null; double z = Math.Min(r.Length, s + 2); double l0 = Reach(s, false), r0 = Reach(s, true), l1 = Reach(z, false), r1 = Reach(z, true);
                    int k0 = -(int)Math.Ceiling(l0 / 1.2), k1 = (int)Math.Ceiling(r0 / 1.2);
                    for (int i = k0; i <= k1; i++)
                    {
                        double f = i < 0 ? i / (double)-k0 : i / (double)Math.Max(1, k1), x = f < 0 ? f * l0 : f * r0; var a = r.At(s, x); var b = r.At(z, f < 0 ? f * l1 : f * r1); V3 au = a.q.Up, bu = b.q.Up;
                        if (!gap && Math.Abs(x) < (x < 0 ? n.WL : n.WR) && w.Raycast(a.p + au * 3.4, -au, 3.2, out RayHit h) && h.Surface != 0 && (h.Surface == Surf.Wild || h.Surface == Surf.Barrier || h.T < 2.9)) hit = $"{h.Surface} {3.4 - h.T:0.0} m above the road at x {x:0.0}";
                        foreach (double up in new[] { 0.7, 1.8, 3.0 }) { V3 o = a.p + au * up, d = b.p + bu * up - o; double l = d.Length; if (l > 0.1 && w.Raycast(o, d / l, l, out RayHit k) && (k.Surface == Surf.Wild || k.Surface == Surf.Barrier || k.Surface == Surf.Wall)) hit = $"{k.Surface} at x {x:0.0}, {up} m up"; }
                    }
                    if (hit != null && t.Obstacles.Exists(o => o.Road == r && s > o.S0 - 5 && s < o.S1 + 3)) hit = null; // meant to be there
                    if (hit != null) { if (from < 0) { from = s; what = hit; total++; } last = s; } else if (s - last > 6) Flush();
                }
                Flush();
            }
            return total;
        }

        /// <summary>trace track route seconds from to every: what the car does tick by tick on one stretch.</summary>
        public static int Trace(string[] a)
        {
            var t = Dress(Find(a[0]));
            if (a[1] == "stored")
            {
                // trace TRACK stored FROM TO [every ticks]: the stored line, second by second
                var l0 = Best.Load(t, Find(a[0]).Id, 0, out _) ?? Line.Create(t, t.Routes[0]); var run = Driver.Run(Grade.Fresh(t), l0, new Driver(l0), 150, true); int every = a.Length > 4 ? int.Parse(a[4]) : 10; double f = double.Parse(a[2]), g = double.Parse(a[3]);
                for (int i = (int)(f * 100); i < Math.Min(run.Trace.Count, g * 100); i += every)
                {
                    var q = run.Trace[i]; var u = run.Inputs[i]; double land = t.Ground != null ? t.Ground.At(q.P.x, q.P.z) : 0;
                    Console.WriteLine($"{i * 0.01,6:0.00} s {run.TraceDist[Math.Min(i, run.TraceDist.Count - 1)],6:0} m  x {q.P.x,7:0.0} z {q.P.z,7:0.0} y {q.P.y,6:0.00} over land {q.P.y - land,5:0.00}  {q.Kmh,4:0} km/h  vy {q.V.y,6:0.0}  wheels {q.Ground} {(q.Ground > 0 ? t.Ground?.SurfaceAt(q.P.x, q.P.z).ToString() : "-"),-8} pitch {Math.Asin(DM.Clamp(q.Q.Forward.y, -1, 1)) * 57.3,5:0} roll {Math.Asin(DM.Clamp(q.Q.Right.y, -1, 1)) * -57.3,5:0} slip {q.Slip * 57.3,5:0}  steer {u.SteerF,5:0.0}{(u.Brake ? " brake" : "")}{(u.Gas ? "" : " coast")}");
                }
                return 0;
            }
            var line = Optimiser.Improve(t, Line.Create(t, t.Routes[int.Parse(a[1])]), double.Parse(a[2]), 1, Console.WriteLine);
            var res = Driver.Run(new RaceSim(t, new VehicleTuning(), SurfaceTable.Default()), line, new Driver(line), 150, true); Console.WriteLine(res.Finished ? $"{res.Time:0.000} s" : res.Why); Proving.Dump(res, line, a.Length > 5 ? int.Parse(a[5]) : 10, double.Parse(a[3]), double.Parse(a[4])); return 0;
        }

        /// <summary>Where cars of different speeds come down, how long they fly and how hard they hit.</summary>
        static void Jump(Road r, Road.JumpInfo j)
        {
            var sb = new StringBuilder($"  jump on {r.Name} at {j.S0:0} for {j.Kmh:0} km/h (at least {j.MinKmh:0}):");
            foreach (double kmh in new[] { j.MinKmh, (j.MinKmh + j.Kmh) * 0.5, j.Kmh, j.Kmh * 1.06, j.Kmh * 1.12 })
            {
                var lip = r.Sample(j.S0); V3 p = lip.P, v = lip.T * (kmh / 3.6); double time = 0; string res = " lost"; int k = r.NodeIndex(j.S1 + 0.01);
                for (int i = 0; i < 2500; i++)
                {
                    r.B.Ballistic(p, v, 0.004, out V3 p2, out V3 v2); p = p2; v = v2; time += 0.004;
                    while (k < r.Nodes.Count - 2 && V3.Dot(p - r.Nodes[k + 1].P, r.Nodes[k + 1].T) > 0) k++;
                    var n = r.Nodes[k]; if (n.S < j.S1 - 0.01 || V3.Dot(p - r.Sample(j.S1).P, r.Sample(j.S1).T) < 0) continue; if (V3.Dot(p - n.P, n.U) <= 0) { var q = r.Sample(n.S + V3.Dot(p - n.P, n.T)); res = $" {time:0.00} s, {q.S - j.S1:0} m in, {-V3.Dot(v, q.U):0.0} m/s"; break; }
                }
                sb.Append($"  [{kmh:0}:{res}]");
            }
            Console.WriteLine(sb);
        }

        /// <summary>line track route from to: the planned line before any optimisation.</summary>
        public static int LineDump(string[] a)
        {
            // line TRACK FROM TO [step] [route=N]: the saved best line with what the car does on it
            double N(int k, double or) => a.Length > k ? double.Parse(a[k], CultureInfo.InvariantCulture) : or;
            int way = 0; var opt = Array.Find(a, q => q.StartsWith("route=")); if (opt != null) { way = int.Parse(opt.Substring(6)); a = Array.FindAll(a, q => q != opt); } var info = Find(a[0]); var t = Dress(info); var l = Best.Load(t, info.Id, way, out _) ?? Line.Create(t, t.Routes[way]); double d0 = N(1, 0), d1 = N(2, 1e9), step = N(3, 8), next = d0;
            var run = Driver.Run(Grade.Fresh(t), l, new Driver(l), 150, true); int st = 0;
            for (int i = 0; i < run.Trace.Count; i++)
            {
                double d = run.TraceDist[i]; if (d < next || d > d1) continue; next = d + step; var s = run.Trace[i]; st = 0; double bd = 1e18; for (int j = 0; j < l.N; j++) { double q = (l.P[j] - s.P).LengthSq; if (q < bd) { bd = q; st = j; } }
                var n = l.R[st].Sample(l.S[st]); V3 o = s.P - n.P; double k = l.K[st];
                Console.WriteLine($"{i * 0.01,6:0.00} s  d {d,5:0} {l.R[st].Name} s {l.S[st],6:0.0}  line x {l.X[st],6:0.0} car x {V3.Dot(o, n.R),6:0.0} y {V3.Dot(o, n.U),5:0.0} [{-n.WL,5:0.0} {n.WR,5:0.0}]  {s.Kmh,4:0} km/h  {(l.Gap[st] ? "gap" : l.Sf[st].ToString()),-8} R {(Math.Abs(k) < 1e-3 ? 9999 : 1 / k),6:0}  steer {run.Inputs[i].SteerF,5:0.00} {(run.Inputs[i].Gas ? "gas" : "   ")} {(run.Inputs[i].Brake ? "BRAKE" : "     ")} slide {s.Slide:0.0} ground {s.Ground:0.0}");
            }
            return 0;
        }

        /// <summary>nodes track road from to [step]: raw geometry of one stretch.</summary>
        /// <summary>land track [step] : how high the edges of the road are above the ground, to decide where barriers are needed.</summary>
        public static int Land(string[] a)
        {
            var t = Dress(Find(a[0])); double step = a.Length > 1 ? double.Parse(a[1], CultureInfo.InvariantCulture) : 20; var w = t.NewWorld();
            foreach (var r in t.Roads)
            {
                Console.WriteLine($"{t.Info.Id} {r.Name} {r.Length:0} m; drop from the edge to the ground 1.5 / 5 / 12 m outside, left and right"); var marks = r.Marks.OrderBy(m => m.Value).ToArray(); int k = 0;
                for (double s = 0; s < r.Length; s += step)
                {
                    while (k < marks.Length && marks[k].Value <= s) Console.WriteLine("  " + marks[k++].Key); var f = r.At(s, 0); var n = r.Sample(s); string row = $"  {s,5:0} y{f.p.y,4:0} roll{DM.Asin(DM.Clamp(-f.q.Right.y, -1, 1)) * 57.3,4:0} ";
                    foreach (int side in new[] { -1, 1 }) { row += side < 0 ? " L" : "  R"; foreach (double o in new[] { 1.5, 5.0, 12.0 }) { double x = side < 0 ? -n.WL - o : n.WR + o; V3 e = f.TransformPoint(new V3(side < 0 ? -n.WL : n.WR, 0, 0)), p = f.TransformPoint(new V3(x, 0, 0)); p.y = e.y; row += w.Raycast(p + V3.Up * 3, V3.Up * -1, 90, out var h) ? $" {e.y - h.P.y,5:0.0}" + (h.Surface == Surf.Wild ? "" : "*") : "   deep"; } } Console.WriteLine(row);
                }
            }
            return 0;
        }

        /// <summary>plan track [step]: one line per road with x,y,z every step metres, for placing scenery.</summary>
        public static int Plan(string[] a)
        {
            var info = Find(a[0]); var t = Dress(info); double step = a.Length > 1 ? double.Parse(a[1]) : 80;
            Console.WriteLine($"{info.Id} x {t.Min.x:0}..{t.Max.x:0} y {t.Min.y:0}..{t.Max.y:0} z {t.Min.z:0}..{t.Max.z:0}");
            foreach (var r in t.Roads) { var sb = new System.Text.StringBuilder(r.Name + ":"); for (double s = 0; s <= r.Length; s += step) { var n = r.Sample(s); sb.Append($" {s:0}({n.P.x:0},{n.P.y:0},{n.P.z:0})"); } Console.WriteLine(sb); }
            foreach (var g in t.Gates) Console.WriteLine($"{g.Kind} {g.Road.Name}@{g.S:0} ({g.Pose.p.x:0},{g.Pose.p.y:0},{g.Pose.p.z:0}) yaw {Math.Atan2(g.Pose.q.Forward.x, g.Pose.q.Forward.z) * 57.3:0}");
            return 0;
        }

        public static int Nodes(string[] a)
        {
            var t = Dress(Find(a[0])); var r = t.Roads.First(q => q.Name == a[1]); double s0 = double.Parse(a[2]), s1 = double.Parse(a[3]), st = a.Length > 4 ? double.Parse(a[4]) : 0, last = -1e9;
            foreach (var n in r.Nodes) { if (n.S < s0 || n.S > s1 || n.S - last < st) continue; last = n.S; Console.WriteLine($"s {n.S,8:0.00}  p {n.P.x,8:0.00} {n.P.y,7:0.00} {n.P.z,8:0.00}  yaw {Math.Atan2(n.T.x, n.T.z) * 57.3,7:0.0} pitch {Math.Asin(DM.Clamp(n.T.y, -1, 1)) * 57.3,6:0.0} up {n.U.y,5:0.00}  kh {n.Kh,8:0.0000} kv {n.Kv,8:0.0000}  w {n.WL:0.0}/{n.WR:0.0} dish {n.Dish:0.0}"); }
            return 0;
        }

        /// <summary>marks TRACK: where the marked places of all roads lie, and where the roads end.</summary>
        public static int Marks(string[] a)
        {
            foreach (var r in Dress(Find(a[0])).Roads) foreach (var m in r.Marks.Append(new KeyValuePair<string, double>("(end)", r.Length)).OrderBy(q => q.Value)) { var n = r.Sample(m.Value); Console.WriteLine($"{r.Name,-6} {m.Key,-14} s {m.Value,6:0}  x {n.P.x,7:0.0} z {n.P.z,7:0.0} y {n.P.y,6:0.0}  yaw {Math.Atan2(n.T.x, n.T.z) * 57.2958,6:0}"); }
            return 0;
        }

        /// <summary>spans TRACK [road]: what each stretch of the roads consists of.</summary>
        public static int Spans(string[] a)
        {
            var t = Dress(Find(a[0])); string E(EdgeDef e) => e.Kind + (e.Earth ? " earth" : "");
            foreach (var r in t.Roads) if (a.Length < 2 || r.Name == a[1]) for (int i = 0; i < r.Spans.Count; i++) { var sp = r.Spans[i]; Console.WriteLine($"{r.Name} {r.Nodes[sp.I0].S,7:0} to {r.Nodes[sp.I1].S,5:0}  {(r.SpanGap[i] ? "gap" : sp.Low ? "Low " + sp.Body : sp.Body.ToString()),-10} y {r.Nodes[sp.I0].P.y,5:0.0} to {r.Nodes[sp.I1].P.y,5:0.0}  {E(sp.Left)} | {E(sp.Right)}  {string.Join("+", sp.Lanes.Select(l => l.Surface + (l.Tiles ? " tiles" : "")))}"); }
            return 0;
        }

        /// <summary>near TRACK ROAD S X Y RADIUS: the collision triangles around a point, in the road's own frame.</summary>
        public static int Near(string[] a)
        {
            var t = Dress(Find(a[0])); double D(int i) => double.Parse(a[i], System.Globalization.CultureInfo.InvariantCulture); if (a[1] == "at") { var o = new RNode { P = new V3(D(2), D(3), D(4)), R = V3.Right, U = V3.Up, T = V3.Forward }; return Near(t, o.P, D(5), o); }
            var r = t.Roads.First(q => q.Name == a[1]); double s = D(2), x = D(3), y = D(4), rad = D(5);
            var n = r.Sample(s); return Near(t, n.P + n.R * x + n.U * y, rad, n);
        }

        /// <summary>The collision triangles around a point, in the frame of a road node.</summary>
        public static int Near(TrackData t, V3 c, double rad, in RNode node)
        {
            var n = node; V3 e = V3.One * rad; var stack = new int[256]; var hit = new int[8192]; int count = t.Collision.Query(c - e, c + e, stack, hit, 0), shown = 0;
            V3 In(V3 p) { V3 q = p - n.P; return new V3(V3.Dot(q, n.R), V3.Dot(q, n.U), V3.Dot(q, n.T)); }
            for (int i = 0; i < count; i++)
            {
                t.Collision.Triangle(hit[i], out V3 p0, out V3 p1, out V3 p2); double d = (CollisionMesh.ClosestPoint(c, p0, p1, p2) - c).Length; if (d > rad) continue; shown++;
                V3 f = V3.Cross(p1 - p0, p2 - p0).Normalized, l0 = In(p0), l1 = In(p1), l2 = In(p2); string F(V3 q) => $"({q.x,7:0.00} {q.y,6:0.00} {q.z,7:0.00})";
                Console.WriteLine($"{(Surf)t.Collision.Surface[hit[i]],-9} away {d:0.00} side {V3.Dot(c - p0, f),6:0.00} normal ({V3.Dot(f, n.R),5:0.00} {V3.Dot(f, n.U),5:0.00} {V3.Dot(f, n.T),5:0.00})  {F(l0)} {F(l1)} {F(l2)}");
            }
            Console.WriteLine($"{shown} triangles, x right, y up, z along the road"); return 0;
        }

        /// <summary>Finds steps and kinks: places where the frames do not follow each other smoothly.</summary>
        public static int Kinks(TrackData t, Action<string> log)
        {
            int bad = 0;
            foreach (var r in t.Roads)
            {
                double last = -1e9;
                for (int i = 1; i < r.Nodes.Count; i++)
                {
                    var a = r.Nodes[i - 1]; var b = r.Nodes[i]; double ds = b.S - a.S; if (ds < 1e-6) { if ((a.P - b.P).Length < 1e-3) continue; } r.SpanAt((a.S + b.S) * 0.5, out bool gap); if (gap) continue;
                    double step = (b.P - a.P - (a.T + b.T) * (0.5 * ds)).Length, ang = Math.Acos(DM.Clamp(V3.Dot(a.T, b.T), -1, 1)), rol = Math.Acos(DM.Clamp(V3.Dot(a.U, b.U), -1, 1));
                    if ((step > 0.03 * Math.Max(ds, 0.5) || ang > 0.12 || rol > 0.16) && b.S - last > 6) { bad++; last = b.S; log($"  KINK {r.Name}@{b.S:0}: step {step:0.000} m over {ds:0.00} m, direction {ang * 57.3:0.0} deg, roll {rol * 57.3:0.0} deg"); }
                }
            }
            // A slope that ends while it still stands leaves whoever rides it with nothing under the wheels.
            foreach (var r in t.Roads) for (int i = 1; i < r.Spans.Count; i++)
            {
                var a = r.Spans[i - 1]; var b = r.Spans[i]; var na = r.Nodes[a.I1]; var nb = r.Nodes[b.I0]; if (na.S < 30 || na.S > r.Length - 30) continue;
                void Side(string name, in EdgeDef p, in EdgeDef q, double wp, double wq, double qp, double kp) { double had = wp + (p.Kind == EdgeKind.Quarter ? p.Slope * kp : 0), has = wq + (q.Kind == EdgeKind.Quarter ? q.Slope : 0); if (p.Kind == EdgeKind.Quarter && had > has + 1.2) { bad++; log($"  SLOPE ENDS {r.Name}@{na.S:0} {name}: {had:0.0} m wide before, {has:0.0} m after, raised {qp:0.00}"); } }
                Side("left", a.Left, b.Left, na.WL, nb.WL, na.QL, na.KL); Side("right", a.Right, b.Right, na.WR, nb.WR, na.QR, na.KR);
            }
            return bad;
        }

        /// <summary>Speed of the car at every named point of the design.</summary>
        static void Marks(TrackData t, Route route, RunResult res)
        {
            var sb = new StringBuilder();
            foreach (var leg in route.Legs)
                foreach (var m in leg.Road.Marks.OrderBy(m => m.Value))
                {
                    if (m.Value < leg.S0 || m.Value > leg.S1) continue; var p = leg.Road.Sample(m.Value); int bi = -1; double bd = 1e9;
                    for (int i = 0; i < res.Trace.Count; i++) { double d = (res.Trace[i].P - p.P).LengthSq; if (d < bd) { bd = d; bi = i; } }
                    V3 f = p.T; sb.Append($"\n      {m.Key,-12} s{m.Value,5:0} at ({p.P.x,5:0},{p.P.y,4:0},{p.P.z,5:0}) heading {Math.Atan2(f.x, f.z) * 57.3,5:0} slope {Math.Asin(f.y) * 57.3,4:0}: {(bd < 900 ? $"{bi * 0.01,6:0.00} s {res.Trace[bi].Kmh,4:0} km/h{(res.Trace[bi].Airborne ? " in the air" : "")}" : "not reached")}");
                }
            if (sb.Length > 0) Console.WriteLine("    sections" + sb);
        }

        /// <summary>Lists places where one piece of road runs through or too close above another.</summary>
        public static int Clearance(TrackData t, double need = 7.5)
        {
            var pts = new List<(int r, double s, V3 p, V3 u, double w)>();
            for (int r = 0; r < t.Roads.Count; r++) { var road = t.Roads[r]; for (double s = 0; s <= road.Length; s += 4) { road.SpanAt(s, out bool gap); if (gap) continue; var n = road.Sample(s); pts.Add((r, s, n.P, n.U, Math.Max(n.WL, n.WR))); } }
            int bad = 0; double last = -1e9; string lastKey = "";
            for (int i = 0; i < pts.Count; i++)
                for (int j = i + 1; j < pts.Count; j++)
                {
                    var a = pts[i]; var b = pts[j]; if (a.r == b.r && Math.Abs(a.s - b.s) < 45) continue; V3 d = b.p - a.p; double h = Math.Sqrt(d.x * d.x + d.z * d.z); if (h > a.w + b.w + 1.5 || Math.Abs(d.y) > need || d.Length < 0.01) continue;
                    if (Math.Abs(a.u.y) < 0.4 || Math.Abs(b.u.y) < 0.4) continue;
                    // roads that fork or merge touch by design
                    if (a.r != b.r) { var A = t.Roads[a.r]; var B = t.Roads[b.r]; bool Near(double s, Road r) => s < 70 || s > r.Length - 70; if ((Near(b.s, B) || Near(a.s, A)) && Math.Abs(d.y) < 2.2) continue; }
                    string key = a.r + "/" + b.r; if (key == lastKey && Math.Abs(a.s - last) < 40) { last = a.s; continue; }
                    last = a.s; lastKey = key; bad++; Console.WriteLine($"  CLEARANCE {t.Roads[a.r].Name}@{a.s:0} and {t.Roads[b.r].Name}@{b.s:0}: {h:0.0} m apart sideways, {d.y:0.0} m in height near ({a.p.x:0},{a.p.y:0},{a.p.z:0})");
                }
            return bad;
        }

        /// <summary>
        /// Casts rays up from the driving surface. Whatever faces down within the height of a car is an underside that sticks
        /// out of the road or a beam that hangs too low; a car that touches it is pushed through the road.
        /// </summary>
        public static int Headroom(TrackData t, Action<string> log, double need = 2.2)
        {
            int bad = 0; var world = new CollisionWorld(t.Collision);
            foreach (var road in t.Roads)
            {
                double last = -1e9;
                for (double s = 0.5; s < road.Length; s += 1.0)
                {
                    var sp = road.SpanAt(s, out bool gap); if (gap) continue; var n = road.Sample(s);
                    for (double x = -n.WL + 0.4; x < n.WR; x += 0.8)
                    {
                        if (road.Zones.Exists(z => z.Hole && s > z.S0 - 0.3 && s < z.S1 + 0.3 && x > z.X0 - 0.3 && x < z.X1 + 0.3)) continue;
                        V3 p = n.P + n.R * x + n.U * (road.HeightAt(n, x) + 0.04); if (!world.Raycast(p, n.U, need, out RayHit hit) || Math.Abs(V3.Dot(hit.FaceN, n.U)) < 0.3 || hit.Surface == Surf.Barrier && V3.Dot(hit.FaceN, n.U) > 0) continue; // the side or the top of something that stands there
                        if (s - last > 25) { bad++; log($"  LOW {road.Name}@{s:0} x {x:0.0}: {hit.Surface} {hit.T:0.00} m above the road"); } last = s; break;
                    }
                }
            }
            return bad;
        }

        static void Features(TrackData t, Line line, RunResult res)
        {
            // one row per corner or flight, from the run itself
            int at = 0; var st = new int[res.Trace.Count]; for (int i = 0; i < st.Length; i++) { at = line.Nearest(res.Trace[i].P, at); st[i] = at; }
            Console.WriteLine("      time   dist   what");
            var rows = new List<(double time, string s)>();
            foreach (var c in line.Corners)
            {
                int i0 = Array.FindIndex(st, q => q >= c.I0), i1 = Array.FindIndex(st, q => q >= c.I1); if (i0 < 0 || i1 <= i0) continue; double turn = 0; for (int i = c.I0; i < c.I1; i++) turn += line.K[i] * (line.D[Math.Min(i + 1, line.N - 1)] - line.D[i]); if (Math.Abs(turn) < 0.2) continue;
                double vmin = 1e9, slip = 0; int dr = 0, br = 0, lift = 0; for (int i = i0; i < i1; i++) { vmin = Math.Min(vmin, res.Trace[i].Kmh); if (res.Trace[i].Slide > 0.5) dr++; if (res.Inputs[i].Brake) br++; else if (!res.Inputs[i].Gas) lift++; slip = Math.Max(slip, Math.Abs(res.Trace[i].Slip) * 57.3); }
                rows.Add((i0 * 0.01, $"{(c.Sign > 0 ? "right" : "left "),5} {Math.Abs(turn) * 57.3,4:0} deg, tightest line radius {1 / Math.Abs(line.K[c.Apex]),4:0} m on {line.Sf[c.Apex]}: in {res.Trace[i0].Kmh,3:0}, slowest {vmin,3:0}, out {res.Trace[Math.Min(i1, st.Length - 1)].Kmh,3:0} km/h, drift {dr * 100 / (i1 - i0)}% ({slip:0} deg), brake {br * 0.01:0.00} s, lift {lift * 0.01:0.00} s{(c.Drift ? " [drift]" : "")}"));
            }
            for (int i = 1; i < st.Length; i++) if (res.Trace[i].AirTicks == 0 && res.Trace[i - 1].AirTicks > 25) rows.Add((i * 0.01, $"flight of {res.Trace[i - 1].AirTicks * 0.01:0.00} s, off at {res.Trace[Math.Max(0, i - 1 - res.Trace[i - 1].AirTicks)].Kmh:0}, landing at {res.Trace[i].Kmh:0} km/h, pitch error {Pitch(res.Trace[i - 1]):0} deg, load peak {Enumerable.Range(i, Math.Min(12, st.Length - i)).Max(q => (res.Trace[q].W0.Load + res.Trace[q].W1.Load + res.Trace[q].W2.Load + res.Trace[q].W3.Load) / 4):0.0}"));
            for (int i = 1, from = -1000; i < st.Length; i++) if (res.Trace[i].WallTicks > 0) { if (i - from > 60) rows.Add((i * 0.01, $"touches a wall at {res.Trace[i].Kmh:0} km/h, {res.Trace[i - 1].Kmh - res.Trace[Math.Min(i + 20, st.Length - 1)].Kmh:0} km/h lost, on {res.Trace[i].W0.Surface}")); from = i; }
            foreach (var r in rows.OrderBy(r => r.time)) Console.WriteLine($"    {r.time,6:0.00} {res.TraceDist[Math.Min((int)(r.time * 100), st.Length - 1)],6:0}   {r.s}");
        }
        static double Pitch(in VehicleState s) { V3 v = s.V.Normalized; return (DM.Asin(DM.Clamp(s.Q.Forward.y, -1, 1)) - DM.Asin(DM.Clamp(v.y, -1, 1))) * 57.3; }

        static string Heat(double t) { t = DM.Clamp01(t); double r = DM.Clamp01(t * 2), g = DM.Clamp01(t < 0.5 ? 0.45 + t : 1.9 - t * 1.8), b = DM.Clamp01(1 - t * 1.8); return $"rgb({r * 255:0},{g * 255:0},{b * 255:0})"; }

        public static void Map(string path, TrackData t, RunResult res)
        {
            const double W = 1100, HM = 760, HP = 150, M = 30; V3 mn = t.Min, mx = t.Max; double sc = Math.Min((W - 2 * M) / Math.Max(1, mx.x - mn.x), (HM - 2 * M) / Math.Max(1, mx.z - mn.z));
            double X(V3 p) => M + (p.x - mn.x) * sc; double Y(V3 p) => HM - M - (p.z - mn.z) * sc;
            var sb = new StringBuilder($"<svg xmlns='http://www.w3.org/2000/svg' width='{W}' height='{HM + HP}'><rect width='100%' height='100%' fill='#14171c'/>");
            var quads = new List<(double y, string s)>();
            foreach (var r in t.Roads) for (int i = 0; i + 1 < r.Nodes.Count; i++)
            {
                var a = r.Nodes[i]; var b = r.Nodes[i + 1]; if (b.S - a.S < 1e-6) continue; var sp = r.SpanAt((a.S + b.S) * 0.5, out bool gap); if (gap) continue; double h = (a.P.y - mn.y) / Math.Max(1, mx.y - mn.y), tot = sp.Lanes.Sum(l => l.Share), acc = 0;
                foreach (var lane in sp.Lanes)
                {
                    double f0 = acc / tot; acc += lane.Share; double f1 = acc / tot; double L(in RNode n, double f) => -n.WL + (n.WL + n.WR) * f;
                    V3 p0 = a.Point(L(a, f0), 0), p1 = a.Point(L(a, f1), 0), p2 = b.Point(L(b, f1), 0), p3 = b.Point(L(b, f0), 0);
                    string col = lane.Surface switch { Surf.Dirt => "#8a5a34", Surf.Ice => "#8fd3e8", Surf.Snow => "#dfe6ee", Surf.Grass => "#4d7a33", Surf.Sand => "#c9a66b", Surf.Polymer => "#d9763a", Surf.Mag => "#8a6bd6", Surf.Wet => "#3d5a78", Surf.Water => "#2a8fd0", _ => $"rgb({70 + h * 90:0},{74 + h * 90:0},{82 + h * 92:0})" };
                    quads.Add((a.P.y, $"<polygon points='{X(p0):0.0},{Y(p0):0.0} {X(p1):0.0},{Y(p1):0.0} {X(p2):0.0},{Y(p2):0.0} {X(p3):0.0},{Y(p3):0.0}' fill='{col}' stroke='{col}' stroke-width='0.6'/>"));
                }
            }
            var over = new StringBuilder();
            if (res != null && res.Trace != null) for (int i = 4; i < res.Trace.Count; i += 4) { V3 a = res.Trace[i - 4].P, b = res.Trace[i].P; double v = res.Trace[i].Kmh; string dash = res.Trace[i].Airborne ? " stroke-dasharray='2,2'" : ""; over.Append($"<line x1='{X(a):0.0}' y1='{Y(a):0.0}' x2='{X(b):0.0}' y2='{Y(b):0.0}' stroke='{Heat((v - 80) / 300)}' stroke-width='{(res.Trace[i].Slide > 0.5 ? 4 : 2)}'{dash}/>"); }
            foreach (var q in quads.OrderBy(q => q.y)) sb.Append(q.s); sb.Append(over);
            foreach (var p in t.Pads) sb.Append($"<circle cx='{X(p.Pose.p):0.0}' cy='{Y(p.Pose.p):0.0}' r='4' fill='{(p.Kind == PadKind.Boost ? "#ffd23a" : p.Kind == PadKind.Super ? "#ff4a3a" : "#55aaff")}'/>");
            foreach (var g in t.Gates) { V3 l = g.Pose.p - g.Pose.q.Right * g.HalfWidth, r = g.Pose.p + g.Pose.q.Right * g.HalfWidth; sb.Append($"<line x1='{X(l):0.0}' y1='{Y(l):0.0}' x2='{X(r):0.0}' y2='{Y(r):0.0}' stroke='#ffffff' stroke-width='3'/><text x='{X(r) + 4:0.0}' y='{Y(r):0.0}' fill='#fff' font-size='13' font-family='DejaVu-Sans'>{(g.Kind == GateKind.Checkpoint ? "C" + (g.Group + 1) : g.Kind.ToString())}</text>"); }
            foreach (var r in t.Roads) foreach (var m in r.Marks) { var n = r.Sample(m.Value); sb.Append($"<text x='{X(n.P) - 8:0.0}' y='{Y(n.P) - 10:0.0}' fill='#9fd' font-size='11' font-family='DejaVu-Sans'>{m.Key} {n.P.y:0}</text>"); }
            // elevation and speed against distance
            if (res != null && res.Trace != null)
            {
                double L = t.Routes[0].Length; double PX(double d) => M + d / L * (W - 2 * M); double PY(double y) => HM + HP - 14 - (y - mn.y) / Math.Max(1, mx.y - mn.y) * (HP - 40);
                sb.Append($"<rect x='0' y='{HM}' width='{W}' height='{HP}' fill='#0d0f13'/>");
                for (int i = 5; i < res.Trace.Count; i += 5) { if (res.TraceDist[i] < res.TraceDist[i - 5]) continue; sb.Append($"<line x1='{PX(res.TraceDist[i - 5]):0.0}' y1='{PY(res.Trace[i - 5].P.y):0.0}' x2='{PX(res.TraceDist[i]):0.0}' y2='{PY(res.Trace[i].P.y):0.0}' stroke='{Heat((res.Trace[i].Kmh - 80) / 300)}' stroke-width='3'/>"); }
                foreach (var g in t.Gates) if (g.Progress >= 0) sb.Append($"<line x1='{PX(g.Progress):0.0}' y1='{HM + 6}' x2='{PX(g.Progress):0.0}' y2='{HM + HP}' stroke='#ffffff' stroke-width='0.7' stroke-opacity='0.5'/>");
                for (int d = 0; d < L; d += 200) sb.Append($"<text x='{PX(d):0}' y='{HM + HP - 2}' fill='#889' font-size='10' font-family='DejaVu-Sans'>{d}</text>");
            }
            sb.Append($"<text x='10' y='20' fill='#fff' font-size='16' font-family='DejaVu-Sans'>{t.Info.Name}  {(res != null && res.Finished ? res.Time.ToString("0.00") + " s" : "")}  scale: 100 m = {100 * sc:0} px</text></svg>"); File.WriteAllText(path, sb.ToString());
        }
    }
}
