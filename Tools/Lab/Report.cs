using System;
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
        public static TrackInfo Find(string id) => id == "proving" ? Proving.Ground() : Campaign.Tracks.First(t => t.Id == id || t.Id.StartsWith(id));
        public static string OutDir = Environment.GetEnvironmentVariable("OC_OUT") ?? Path.Combine(Path.GetTempPath(), "overcrest-out");

        /// <summary>report track [seconds of optimisation per route] [detail]</summary>
        public static int Run(string[] a)
        {
            var info = Find(a[0]); double secs = a.Length > 1 ? double.Parse(a[1]) : 15; bool detail = a.Length > 2; Directory.CreateDirectory(OutDir);
            var sw = Stopwatch.StartNew(); var t = new TrackBuilder(info).Build();
            Console.WriteLine($"=== {info.Name} ({info.Id}) theme {Theme.Names[info.Theme]} difficulty {info.Difficulty}: built in {sw.ElapsedMilliseconds} ms, {t.Collision.TriCount} collision tris, {t.Mesh.TriangleCount} render tris, {t.CheckpointCount} checkpoints, height {t.Min.y:0}..{t.Max.y:0}, size {t.Max.x - t.Min.x:0} x {t.Max.z - t.Min.z:0}");
            foreach (var r in t.Roads) foreach (var j in r.Jumps) Console.WriteLine($"  jump on {r.Name} at {j.S0:0}: nominal {j.Kmh:0} km/h, minimum {j.MinKmh:0}, air {j.Air:0.00} s, touchdown {j.Early:0} m down the ramp ({j.LandPitch:0} deg) at {j.TouchSpeed:0.0} m/s into the surface");
            RunResult main = null; Line mainLine = null; int k = 0;
            foreach (var route in t.Routes)
            {
                var line = Line.Create(t, route); var log = new List<string>(); line = Optimiser.Improve(t, line, secs, 1, log.Add); var race = new RaceSim(t, new VehicleTuning(), SurfaceTable.Default()); var res = Driver.Run(race, line, new Driver(line), 150, true);
                Console.WriteLine($"  route {route.Name}: {route.Length:0} m, {(res.Finished ? res.Time.ToString("0.000") + " s" : "FAILED " + res.Why)}, average {(res.Finished ? res.Dist / res.Time * 3.6 : 0):0} top {res.TopSpeed:0} km/h, drift {res.DriftTicks * 0.01:0.0} s, air {res.AirTicks * 0.01:0.0} s, wall ticks {res.WallTicks}, hardest landing {res.WorstLanding:0.0} m/s | {string.Join("; ", log)}");
                Console.WriteLine("    splits " + string.Join(" ", res.Splits.Take(race.CheckpointsHit).Select(x => x.ToString("0.00"))));
                if (detail) Features(t, line, res);
                if (k++ == 0) { main = res; mainLine = line; }
            }
            string svg = Path.Combine(OutDir, info.Id + ".svg"); Map(svg, t, main); Images.Shell("convert", $"-density 96 \"{svg}\" \"{Path.ChangeExtension(svg, ".png")}\""); Console.WriteLine("  map " + Path.ChangeExtension(svg, ".png"));
            return main.Finished ? 0 : 1;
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
                var a = r.Nodes[i]; var b = r.Nodes[i + 1]; if (b.S - a.S < 1e-6) continue; var sp = r.SpanAt((a.S + b.S) * 0.5, out bool gap); if (gap) continue; V3 p0 = a.Point(-a.WL, 0), p1 = a.Point(a.WR, 0), p2 = b.Point(b.WR, 0), p3 = b.Point(-b.WL, 0); double h = (a.P.y - mn.y) / Math.Max(1, mx.y - mn.y);
                string col = sp.Lanes[0].Surface switch { Surf.Dirt => "#8a5a34", Surf.Ice => "#8fd3e8", Surf.Snow => "#dfe6ee", Surf.Grass => "#4d7a33", Surf.Sand => "#c9a66b", Surf.Polymer => "#d9763a", Surf.Mag => "#8a6bd6", Surf.Wet => "#3d5a78", _ => $"rgb({70 + h * 90:0},{74 + h * 90:0},{82 + h * 92:0})" };
                quads.Add((a.P.y, $"<polygon points='{X(p0):0.0},{Y(p0):0.0} {X(p1):0.0},{Y(p1):0.0} {X(p2):0.0},{Y(p2):0.0} {X(p3):0.0},{Y(p3):0.0}' fill='{col}' stroke='{col}' stroke-width='0.6'/>"));
            }
            if (res != null && res.Trace != null) for (int i = 4; i < res.Trace.Count; i += 4) { V3 a = res.Trace[i - 4].P, b = res.Trace[i].P; double v = res.Trace[i].Kmh; string dash = res.Trace[i].Airborne ? " stroke-dasharray='2,2'" : ""; quads.Add((a.y + 0.6, $"<line x1='{X(a):0.0}' y1='{Y(a):0.0}' x2='{X(b):0.0}' y2='{Y(b):0.0}' stroke='{Heat((v - 80) / 300)}' stroke-width='{(res.Trace[i].Slide > 0.5 ? 4 : 2)}'{dash}/>")); }
            foreach (var q in quads.OrderBy(q => q.y)) sb.Append(q.s);
            foreach (var p in t.Pads) sb.Append($"<circle cx='{X(p.Pose.p):0.0}' cy='{Y(p.Pose.p):0.0}' r='4' fill='{(p.Kind == PadKind.Boost ? "#ffd23a" : p.Kind == PadKind.Super ? "#ff4a3a" : "#55aaff")}'/>");
            foreach (var g in t.Gates) { V3 l = g.Pose.p - g.Pose.q.Right * g.HalfWidth, r = g.Pose.p + g.Pose.q.Right * g.HalfWidth; sb.Append($"<line x1='{X(l):0.0}' y1='{Y(l):0.0}' x2='{X(r):0.0}' y2='{Y(r):0.0}' stroke='#ffffff' stroke-width='3'/><text x='{X(r) + 4:0.0}' y='{Y(r):0.0}' fill='#fff' font-size='13' font-family='DejaVu-Sans'>{(g.Kind == GateKind.Checkpoint ? "C" + (g.Group + 1) : g.Kind.ToString())}</text>"); }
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
