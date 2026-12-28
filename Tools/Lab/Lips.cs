using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Overcrest.Core;

namespace Overcrest.Lab
{
    /// <summary>
    /// lips [track...]: flies every gap of a track at the slowest speed it is made for and tells where ground or anything solid reaches
    /// into that path. A step of a hand's breadth behind a lip throws a fast car metres into the air.
    /// </summary>
    internal static class Lips
    {
        public static int Run(string[] a)
        {
            var tracks = Campaign.Tracks.Where(t => a.Length == 0 || a.Contains(t.Id)).ToList(); var text = new string[tracks.Count]; int bad = 0;
            Parallel.For(0, tracks.Count, new ParallelOptions { MaxDegreeOfParallelism = 2 }, k => { text[k] = Of(tracks[k], out int n); System.Threading.Interlocked.Add(ref bad, n); });
            foreach (var s in text) if (s.Length > 0) Console.Write(s); Console.WriteLine($"{tracks.Count} tracks, {bad} gaps with something in the way"); return bad > 0 ? 1 : 0;
        }

        private static string Of(TrackInfo info, out int bad)
        {
            var t = Report.Dress(info); var w = t.NewWorld(); var sb = new System.Text.StringBuilder(); bad = 0;
            foreach (var r in t.Roads) for (int i = 0; i < r.Spans.Count; i++)
            {
                if (!r.SpanGap[i]) continue; double s0 = r.Nodes[r.Spans[i].I0].S, s1 = r.Nodes[r.Spans[i].I1].S; if (s0 < 1 || s1 > r.Length - 1) continue;
                var lip = r.Sample(s0 - 0.01); var edge = r.Sample(s1 + 0.01); var jump = r.Jumps.FirstOrDefault(j => j.S0 > s0 - 1 && j.S0 < s1 - 0.5); double kmh = jump != null ? jump.MinKmh : Slowest(r, lip, edge);
                double worst = -1e9, at = 0, side = 0; string what = ""; double high = Math.Max(Math.Abs(lip.P.y - edge.P.y), 0) + 14;
                foreach (double f in new[] { -0.85, -0.45, 0, 0.45, 0.85 })
                {
                    double x = f > 0 ? f * lip.WR : f * lip.WL; V3 p = lip.Point(x, 0), v = lip.T * (kmh / 3.6), o = p; V3 flat = new V3(lip.T.x, 0, lip.T.z).Normalized;
                    for (int n = 0; n < 4000; n++)
                    {
                        r.B.Ballistic(p, v, 0.4 / Math.Max(3, v.Length), out p, out v); if (V3.Dot(p - edge.P, edge.T) > -0.3) break; double d = V3.Dot(p - o, flat); if (d < 0.3) continue;
                        if (w.Raycast(p + V3.Up * 2.6, -V3.Up, high, out RayHit h) && h.P.y - p.y > worst) { worst = h.P.y - p.y; at = d; side = x; what = h.Surface.ToString(); }
                    }
                }
                /* at its slowest a car lands right at the edge: only what stands before it is in the way */ bool hit = worst > 0.12 && at < s1 - s0 - 3; if (hit) bad++;
                sb.AppendLine($"{info.Id,-16}{r.Name,-6}s {s0,6:0}  {(jump != null ? "jump" : "gap "),-5}{s1 - s0,5:0} m at {kmh,4:0} km/h  {(worst < -1e8 ? "nothing below" : $"ground {-worst,6:0.00} m below at {at,4:0} m, x {side,5:0.0} {what}")}{(hit ? "   <<<" : "")}");
            }
            return sb.ToString();
        }

        /// <summary>Slowest speed with which a car reaches the far edge of a gap.</summary>
        private static double Slowest(Road r, in RNode lip, in RNode edge)
        {
            for (double kmh = 40; kmh < 520; kmh += 5)
            {
                V3 p = lip.P, v = lip.T * (kmh / 3.6); for (int n = 0; n < 3000 && V3.Dot(p - edge.P, edge.T) < 0; n++) r.B.Ballistic(p, v, 0.004, out p, out v); if (V3.Dot(p - edge.P, edge.U) > 0.05) return kmh + 5;
            }
            return 520;
        }
    }
}
