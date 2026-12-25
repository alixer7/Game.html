using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    /// <summary>Spatial index over every road of a track. Terrain and scenery ask it where they may not be.</summary>
    public sealed class RoadField
    {
        public struct Smp
        {
            public V3 P, R, U, T;
            /// <summary>Half widths including everything drivable or solid beside the lanes.</summary>
            public double WL, WR;
            public bool Ground, Flight;
            public Road Road; public double S;
        }

        private const double Cell = 40;
        public readonly List<Smp> All = new List<Smp>();
        private readonly Dictionary<long, List<int>> _map = new Dictionary<long, List<int>>();

        private static long Key(int x, int z) { return ((long)(x + 100000) << 24) | (long)(z + 100000); }

        public RoadField(IEnumerable<Road> roads)
        {
            foreach (var r in roads)
            {
                for (int k = 0; k < r.Spans.Count; k++)
                {
                    if (r.SpanGap[k]) continue;
                    var sp = r.Spans[k]; double last = -1e9;
                    for (int i = sp.I0; i <= sp.I1; i++)
                    {
                        var n = r.Nodes[i];
                        if (n.S - last < 2.2 && i != sp.I1) continue;
                        last = n.S;
                        Add(new Smp { P = n.P, R = n.R, U = n.U, T = n.T, WL = n.WL + Side(sp.Left, sp), WR = n.WR + Side(sp.Right, sp), Ground = sp.Body == BodyKind.Ground, Road = r, S = n.S });
                    }
                }
                foreach (var j in r.Jumps)
                {
                    // The air a car needs: a parabola from lip to landing, sampled every few metres.
                    double len = V3.Distance(j.Lip, j.Touch); int n = Math.Max(2, (int)(len / 4)); double time = len / Math.Max(10, j.Kmh / 3.6);
                    var a = r.Sample(j.S0); V3 t = (j.Touch - j.Lip).Normalized, right = V3.Cross(V3.Up, t).Normalized;
                    for (int i = 1; i < n; i++)
                    {
                        double u = i / (double)n; V3 p = V3.Lerp(j.Lip, j.Touch, u) + V3.Up * (12.0 * time * time * u * (1 - u));
                        Add(new Smp { P = p, R = right, U = V3.Up, T = t, WL = a.WL + 1, WR = a.WR + 1, Flight = true, Road = r, S = j.S0 + (j.S1 - j.S0) * u });
                    }
                }
            }
        }

        private static double Side(in EdgeDef e, Span sp)
        {
            if (sp.Tunnel > 0) return 1.3;
            switch (e.Kind)
            {
                case EdgeKind.Quarter: { DM.SinCos(e.Angle * DM.DEG, out double s, out double c); return e.Size * s + e.Extend * c + 0.6; }
                case EdgeKind.Shoulder: return e.Size + Math.Max(1, e.Extend) + 1.2;
                case EdgeKind.None: return 0;
                default: return 0.8;
            }
        }

        private void Add(in Smp s)
        {
            int cx = (int)Math.Floor(s.P.x / Cell), cz = (int)Math.Floor(s.P.z / Cell); long k = Key(cx, cz);
            if (!_map.TryGetValue(k, out var l)) _map[k] = l = new List<int>();
            l.Add(All.Count); All.Add(s);
        }

        public void Gather(double x, double z, double r, List<int> into)
        {
            into.Clear();
            int x0 = (int)Math.Floor((x - r) / Cell), x1 = (int)Math.Floor((x + r) / Cell), z0 = (int)Math.Floor((z - r) / Cell), z1 = (int)Math.Floor((z + r) / Cell);
            for (int i = x0; i <= x1; i++) for (int j = z0; j <= z1; j++)
                if (_map.TryGetValue(Key(i, j), out var l)) foreach (int k in l) { var s = All[k]; double dx = s.P.x - x, dz = s.P.z - z; if (dx * dx + dz * dz <= r * r) into.Add(k); }
        }

        private readonly List<int> _tmp = new List<int>();

        /// <summary>Horizontal distance to the closest road edge, up to limit.</summary>
        public double Distance(double x, double z, double limit)
        {
            Gather(x, z, limit + 24, _tmp); double best = limit;
            foreach (int k in _tmp)
            {
                var s = All[k]; double dx = x - s.P.x, dz = z - s.P.z; double d = Math.Sqrt(dx * dx + dz * dz);
                double lat = dx * s.R.x + dz * s.R.z; double w = lat < 0 ? s.WL : s.WR; d = Math.Max(0, d - w * Math.Sqrt(s.R.x * s.R.x + s.R.z * s.R.z)); if (d < best) best = d;
            }
            return best;
        }

        /// <summary>True when an upright cylinder keeps out of the space every road needs for itself, its girder and the car.</summary>
        public bool Clear(double x, double z, double radius, double y0, double y1, double margin = 1.5, Road ignore = null, double ignoreFrom = 0, double ignoreTo = 0)
        {
            Gather(x, z, radius + margin + 26, _tmp);
            foreach (int k in _tmp)
            {
                var s = All[k]; if (ignore != null && s.Road == ignore && s.S >= ignoreFrom && s.S <= ignoreTo) continue;
                for (int i = 0; i <= 4; i++)
                {
                    double lx = -s.WL + (s.WL + s.WR) * i / 4;
                    for (int j = 0; j < 4; j++)
                    {
                        double h = j == 0 ? -2.8 : j == 1 ? 0 : j == 2 ? 3.5 : 7; V3 q = s.P + s.R * lx + s.U * h;
                        if (q.y < y0 - 0.6 || q.y > y1 + 0.6) continue;
                        double dx = q.x - x, dz = q.z - z, rr = radius + margin + 1.2;
                        if (dx * dx + dz * dz < rr * rr) return false;
                    }
                }
            }
            return true;
        }
    }
}
