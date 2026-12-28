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

        /// <summary>What the distance search needs of a sample: place, direction across the road, half widths seen from above.</summary>
        private struct Edge { public double X, Z, RX, RZ, WL, WR; }

        // The same samples cell by cell in one array, for searches from several threads.
        private Edge[] _edges = new Edge[0]; private int[] _start = new int[1]; private int _cx0, _cz0, _cnx, _cnz; private double _widest;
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
                        Add(new Smp { P = n.P, R = n.R, U = n.U, T = n.T, WL = n.WL + Side(sp.Left, sp), WR = n.WR + Side(sp.Right, sp), Ground = sp.Grounded, Road = r, S = n.S });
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
            Sort();
        }

        private void Sort()
        {
            if (All.Count == 0) return;
            int x1 = int.MinValue, z1 = int.MinValue; _cx0 = _cz0 = int.MaxValue;
            foreach (var s in All) { int x = (int)Math.Floor(s.P.x / Cell), z = (int)Math.Floor(s.P.z / Cell); _cx0 = Math.Min(_cx0, x); _cz0 = Math.Min(_cz0, z); x1 = Math.Max(x1, x); z1 = Math.Max(z1, z); }
            _cnx = x1 - _cx0 + 1; _cnz = z1 - _cz0 + 1; _start = new int[_cnx * _cnz + 1]; _edges = new Edge[All.Count]; int n = 0;
            for (int j = 0; j < _cnz; j++) for (int i = 0; i < _cnx; i++)
            {
                _start[j * _cnx + i] = n; if (!_map.TryGetValue(Key(_cx0 + i, _cz0 + j), out var l)) continue;
                foreach (int k in l) { var s = All[k]; double flat = Math.Sqrt(s.R.x * s.R.x + s.R.z * s.R.z); _edges[n++] = new Edge { X = s.P.x, Z = s.P.z, RX = s.R.x, RZ = s.R.z, WL = s.WL * flat, WR = s.WR * flat }; _widest = Math.Max(_widest, Math.Max(s.WL, s.WR) * flat); }
            }
            _start[_cnx * _cnz] = n;
        }

        private static double Side(in EdgeDef e, Span sp)
        {
            if (sp.Tunnel > 0) return 1.3;
            switch (e.Kind)
            {
                case EdgeKind.Quarter: return e.SlopeReach + 0.6;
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

        /// <summary>Horizontal distance to the closest road edge, up to limit. Several threads may ask at the same time.</summary>
        public double Distance(double x, double z, double limit)
        {
            double best = limit, reach = (limit + 24) * (limit + 24);
            int cx = (int)Math.Floor(x / Cell), cz = (int)Math.Floor(z / Cell), rings = (int)Math.Ceiling((limit + 24) / Cell);

            // Ring by ring from the inside. A ring that begins further away than the best answer cannot hold a better one.
            for (int ring = 0; ring <= rings && (ring - 1) * Cell - _widest < best; ring++)
                for (int j = Math.Max(cz - ring, _cz0); j <= Math.Min(cz + ring, _cz0 + _cnz - 1); j++)
                {
                    bool side = j == cz - ring || j == cz + ring; int step = side || ring == 0 ? 1 : 2 * ring;
                    for (int i = cx - ring; i <= cx + ring; i += step)
                    {
                        if (i < _cx0 || i >= _cx0 + _cnx) continue; int cell = (j - _cz0) * _cnx + i - _cx0, end = _start[cell + 1]; if (_start[cell] == end) continue;
                        double ox = Math.Max(0, Math.Max(i * Cell - x, x - (i + 1) * Cell)), oz = Math.Max(0, Math.Max(j * Cell - z, z - (j + 1) * Cell)), far = best + _widest + 1e-6; if (ox * ox + oz * oz > far * far) continue;
                        for (int k = _start[cell]; k < end; k++)
                        {
                            ref Edge s = ref _edges[k]; double dx = x - s.X, dz = z - s.Z, dd = dx * dx + dz * dz; if (dd > reach) continue;
                            double w = dx * s.RX + dz * s.RZ < 0 ? s.WL : s.WR, m = best + w; if (dd > m * m * (1 + 1e-9)) continue; double d = Math.Max(0, Math.Sqrt(dd) - w); if (d < best) best = d;
                        }
                    }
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
                // Tall walls make a road up to fifty metres wide: enough points that nothing slips between them.
                int across = Math.Max(4, (int)Math.Ceiling((s.WL + s.WR) / (radius + margin + 1.2)));
                for (int i = 0; i <= across; i++)
                {
                    double lx = -s.WL + (s.WL + s.WR) * i / across;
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
