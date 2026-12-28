using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Overcrest.Core;

namespace Overcrest.Lab
{
    /// <summary>
    /// seams [track...] [step=cm]: feels every road with a finger, five lines side by side, every quarter of a metre, and lists the places where
    /// the ground jumps or is missing although the road should be smooth there. Meant are joints between a road and a square or the land. Teeth,
    /// planned holes, gaps and obstacles that reach above a car's knee are left out. Also lists where a house or a terrace stands on a road.
    /// seams TRACK at ROAD S0 S1 X [every]: the height of the ground above the planned road along one of these lines, in centimetres.
    /// </summary>
    internal static class Seams
    {
        private const double Every = 0.25;
        private sealed class Find { public double S0, S1, X0, X1, Up, Down; public bool Hole; }

        public static int Run(string[] a)
        {
            if (a.Length > 5 && a[1] == "at") return Along(a); double limit = 0.06; var names = new List<string>(); foreach (var s in a) if (s.StartsWith("step=")) limit = double.Parse(s.Substring(5)) / 100; else names.Add(s);
            var tracks = Campaign.Tracks.Where(t => names.Count == 0 || names.Contains(t.Id)).ToList(); var text = new string[tracks.Count]; int bad = 0;
            Parallel.For(0, tracks.Count, new ParallelOptions { MaxDegreeOfParallelism = 2 }, k => { text[k] = Of(tracks[k], limit, out int n); System.Threading.Interlocked.Add(ref bad, n); });
            foreach (var s in text) Console.Write(s); Console.WriteLine($"{tracks.Count} tracks, {bad} places"); return bad > 0 ? 1 : 0;
        }

        private static int Along(string[] a)
        {
            var t = Report.Dress(Campaign.Tracks.First(q => q.Id == a[0])); var w = t.NewWorld(); var r = t.Roads.First(q => q.Name == a[2]); double x = double.Parse(a[5]), every = a.Length > 6 ? double.Parse(a[6]) : 0.25; int n = 0;
            for (double s = double.Parse(a[3]); s <= double.Parse(a[4]); s += every)
            {
                var o = r.Sample(s); double lift = r.HeightAt(o, x); bool hit = w.Raycast(o.Point(x, lift + 1.3), -o.U, 3.4, out RayHit h);
                Console.Write($"{s:0.00}: {(hit ? $"{V3.Dot(h.P - o.Point(x, lift), o.U) * 100:0} {h.Surface}" : "-")}  "); if (++n % 10 == 0) Console.WriteLine();
            }
            Console.WriteLine(); return 0;
        }

        private static string Of(TrackInfo info, double limit, out int bad)
        {
            var t = Report.Dress(info); var w = t.NewWorld(); var sb = new System.Text.StringBuilder(); bad = 0; int wrong = 0;
            foreach (var r in t.Roads)
            {
                var finds = new List<Find>();
                foreach (double f in new[] { -0.88, -0.45, 0, 0.45, 0.88 })
                {
                    double before = double.NaN, last = -9;
                    for (double s = 0.2; s < r.Length - 0.2; s += Every)
                    {
                        r.SpanAt(s, out bool gap); if (gap || Planned(r, s, f)) { before = double.NaN; continue; }
                        var n = r.Sample(s); double x = f > 0 ? f * n.WR : f * n.WL; double lift = r.HeightAt(n, x);
                        bool hit = w.Raycast(n.Point(x, lift + 1.3), -n.U, 3.4, out RayHit h); if (!hit) { Add(finds, s, x, 0, 0, true); before = double.NaN; last = s; continue; }
                        double high = V3.Dot(h.P - n.Point(x, lift), n.U);
                        if (!double.IsNaN(before)) { double d = high - before; if (Math.Abs(d) > limit && Math.Abs(high) < 0.75 && Math.Abs(before) < 0.75) Add(finds, s, x, d, high, false); }
                        before = high;
                    }
                }
                foreach (var f in finds.OrderBy(q => q.S0)) { bad++; sb.AppendLine($"{info.Id,-16}{r.Name,-6}s {f.S0,7:0.0} to {f.S1,7:0.0}  x {f.X0,6:0.0} to {f.X1,5:0.0}  {(f.Hole ? "NOTHING there" : $"steps {f.Down * 100,4:0} / +{f.Up * 100:0} cm")}  {Near(r, f.S0)}"); }
                foreach (int side in new[] { -1, 1 })
                {
                    double from = -1, last = -9, room = 99, w0 = 0; void Tell() { if (from >= 0 && last - from > 1.5) { wrong++; sb.AppendLine($"{info.Id,-16}{r.Name,-6}s {from,7:0.0} to {last,7:0.0}  a WALL stands on the road, {(side < 0 ? "left" : "right")}: {room:0.0} of {w0:0.0} m are free  {Near(r, from)}"); } from = -1; room = 99; }
                    for (double s = 1; s < r.Length - 1; s += 1)
                    {
                        var sp = r.SpanAt(s, out bool gap); var n = r.Sample(s); double w1 = side < 0 ? n.WL : n.WR, free = gap || sp.Body == BodyKind.Trace || !n.Open ? w1 : Line.Inside(t, r, s, n, side); if (free > w1 - 0.8) { if (s - last > 3) Tell(); continue; }
                        if (from < 0) from = s; last = s; if (free < room) { room = free; w0 = w1; }
                    }
                    Tell();
                }
            }
            bad += wrong; return sb.ToString();
        }

        private static string Near(Road r, double s) { string best = ""; double d = 1e9; foreach (var m in r.Marks) if (m.Value <= s && s - m.Value < d) { d = s - m.Value; best = m.Key; } return best == "" ? "" : $"({best} + {d:0})"; }

        private static bool Planned(Road r, double s, double f)
        {
            var n = r.Sample(s); double x = f > 0 ? f * n.WR : f * n.WL; foreach (var z in r.Zones) if (z.Hole && s > z.S0 - 0.6 && s < z.S1 + 0.6 && x > z.X0 - 0.6 && x < z.X1 + 0.6) return true;
            foreach (var q in r.Reliefs) if (s > q.S0 - 1 && s < q.S1 + 1 && q.Kind == ReliefKind.Teeth) return true; return false;
        }

        private static void Add(List<Find> all, double s, double x, double step, double high, bool hole)
        {
            foreach (var f in all) if (f.Hole == hole && s > f.S0 - 3 && s < f.S1 + 3) { f.S0 = Math.Min(f.S0, s); f.S1 = Math.Max(f.S1, s); f.X0 = Math.Min(f.X0, x); f.X1 = Math.Max(f.X1, x); f.Up = Math.Max(f.Up, step); f.Down = Math.Min(f.Down, step); return; }
            all.Add(new Find { S0 = s, S1 = s, X0 = x, X1 = x, Up = Math.Max(0, step), Down = Math.Min(0, step), Hole = hole });
        }
    }
}
