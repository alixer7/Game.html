using System;

namespace Overcrest.Core
{
    /// <summary>
    /// A road seen from above, for finding the place on it next to a point of the map. Lateral offsets are horizontal metres
    /// along the road's own cross line, so that ground beside a road and a road built as a strip agree on every edge.
    /// </summary>
    public sealed class RoadPlan
    {
        /// <summary>One cross line: middle, direction to the right, direction forward (square to it), half widths.</summary>
        public struct Line { public double S, X, Z, RX, RZ, FX, FZ, WL, WR, Flat; }
        public struct Spot { public double S, Lat, WL, WR, Flat; }

        /// <summary>Lines in a block, blocks in a group. Searches pass over whole groups and blocks that lie too far away.</summary>
        private const int Block = 8, Group = 8;
        private struct Disc { public double X, Z, R; public bool Beyond(double x, double z, double reach) { x -= X; z -= Z; reach += R; return x * x + z * z > reach * reach; } }
        private readonly Line[] _l; private readonly Disc[] _b, _g; private readonly double _wide;

        public RoadPlan(Road road)
        {
            int n = road.Nodes.Count; _l = new Line[n];
            for (int i = 0; i < n; i++) { _l[i] = Of(road.Nodes[i]); _wide = Math.Max(_wide, Math.Max(_l[i].WL, _l[i].WR)); }
            _b = new Disc[Math.Max(1, (n + Block - 2) / Block)];
            for (int k = 0; k < _b.Length; k++)
            {
                int i0 = k * Block, i1 = Math.Min(n - 1, i0 + Block); double x0 = 1e9, z0 = 1e9, x1 = -1e9, z1 = -1e9, r = 0;
                for (int i = i0; i <= i1; i++) { x0 = Math.Min(x0, _l[i].X); x1 = Math.Max(x1, _l[i].X); z0 = Math.Min(z0, _l[i].Z); z1 = Math.Max(z1, _l[i].Z); }
                var d = new Disc { X = (x0 + x1) * 0.5, Z = (z0 + z1) * 0.5 }; for (int i = i0; i <= i1; i++) r = Math.Max(r, Math.Sqrt(DM.Sq(_l[i].X - d.X) + DM.Sq(_l[i].Z - d.Z))); d.R = r; _b[k] = d;
            }
            _g = new Disc[(_b.Length + Group - 1) / Group];
            for (int k = 0; k < _g.Length; k++)
            {
                int i0 = k * Group, i1 = Math.Min(_b.Length, i0 + Group); var d = new Disc(); for (int i = i0; i < i1; i++) { d.X += _b[i].X / (i1 - i0); d.Z += _b[i].Z / (i1 - i0); }
                for (int i = i0; i < i1; i++) d.R = Math.Max(d.R, Math.Sqrt(DM.Sq(_b[i].X - d.X) + DM.Sq(_b[i].Z - d.Z)) + _b[i].R + 1e-6); _g[k] = d;
            }
        }

        private static Line Of(in RNode n)
        {
            double f = Math.Sqrt(n.R.x * n.R.x + n.R.z * n.R.z); var l = new Line { S = n.S, X = n.P.x, Z = n.P.z, Flat = f, WL = n.WL * f, WR = n.WR * f };
            if (f > 1e-4) { l.RX = n.R.x / f; l.RZ = n.R.z / f; } else { double h = Math.Max(1e-6, Math.Sqrt(n.T.x * n.T.x + n.T.z * n.T.z)); l.RX = n.T.z / h; l.RZ = -n.T.x / h; }
            l.FX = -l.RZ; l.FZ = l.RX; return l;
        }

        public Line At(double s)
        {
            int lo = 0, hi = _l.Length - 1; if (s <= _l[0].S) return _l[0]; if (s >= _l[hi].S) return _l[hi];
            while (hi - lo > 1) { int m = (lo + hi) >> 1; if (_l[m].S <= s) lo = m; else hi = m; }
            double d = _l[hi].S - _l[lo].S; return Mix(lo, d < 1e-9 ? 0 : (s - _l[lo].S) / d);
        }

        /// <summary>The first block that does not end before s.</summary>
        private int From(double s) { int lo = 0, hi = _b.Length - 1; while (lo < hi) { int m = (lo + hi) >> 1; if (_l[Math.Min(_l.Length - 1, (m + 1) * Block)].S < s) lo = m + 1; else hi = m; } return lo; }

        /// <summary>Between two lines: the middle follows a smooth curve, everything else changes evenly.</summary>
        private Line Mix(int i, double t)
        {
            ref Line a = ref _l[i]; ref Line b = ref _l[i + 1]; double dx = b.X - a.X, dz = b.Z - a.Z, len = Math.Sqrt(dx * dx + dz * dz), t2 = t * t, t3 = t2 * t, h1 = t3 - 2 * t2 + t, h3 = t3 - t2, h2 = 3 * t2 - 2 * t3;
            double rx = a.RX + (b.RX - a.RX) * t, rz = a.RZ + (b.RZ - a.RZ) * t, l = Math.Sqrt(rx * rx + rz * rz); if (l < 1e-9) { rx = a.RX; rz = a.RZ; l = 1; } rx /= l; rz /= l;
            return new Line
            {
                S = a.S + (b.S - a.S) * t, X = a.X + dx * h2 + (a.FX * h1 + b.FX * h3) * len, Z = a.Z + dz * h2 + (a.FZ * h1 + b.FZ * h3) * len, RX = rx, RZ = rz, FX = -rz, FZ = rx,
                WL = a.WL + (b.WL - a.WL) * t, WR = a.WR + (b.WR - a.WR) * t, Flat = a.Flat + (b.Flat - a.Flat) * t
            };
        }

        /// <summary>
        /// Collects every place between s0 and s1 whose cross line leads through the point, no further than reach beyond the lane
        /// edge: one for each time the road passes by. Returns how many there are.
        /// </summary>
        public int Collect(double x, double z, double s0, double s1, double reach, Spot[] into, int count)
        {
            for (int k = From(s0); k < _b.Length; k++)
            {
                int i0 = k * Block, i1 = Math.Min(_l.Length - 1, i0 + Block); if (_l[i0].S > s1) break; if (k % Group == 0 && _g[k / Group].Beyond(x, z, reach + _wide)) { k += Group - 1; continue; }
                if (_l[i1].S < s0 || _b[k].Beyond(x, z, reach + _wide)) continue;
                double g0 = Ahead(i0, x, z);
                for (int i = i0; i < i1; i++)
                {
                    double g1 = Ahead(i + 1, x, z);
                    if (g0 >= 0 && g1 < 0 && count < into.Length && Solve(i, g0, g1, x, z, out Spot p) && p.S >= s0 && p.S <= s1 && (p.Lat < 0 ? -p.Lat - p.WL : p.Lat - p.WR) <= reach) into[count++] = p;
                    g0 = g1;
                }
            }
            return count;
        }

        /// <summary>
        /// The nearest place between s0 and s1. Beyond an end the end line counts, extended straight: whoever needs to know that
        /// the point lies past it asks the end line itself.
        /// </summary>
        public bool Nearest(double x, double z, double s0, double s1, double reach, out Spot best)
        {
            best = default(Spot); double near = reach; bool any = false; int first = From(s0);
            for (int k = first; k < _b.Length; k++)
            {
                int i0 = k * Block, i1 = Math.Min(_l.Length - 1, i0 + Block); if (_l[i0].S > s1) break; if (k % Group == 0 && _g[k / Group].Beyond(x, z, near)) { k += Group - 1; continue; }
                if (_l[i1].S < s0 || _b[k].Beyond(x, z, near)) continue;
                double g0 = Ahead(i0, x, z);
                for (int i = i0; i < i1; i++) { double g1 = Ahead(i + 1, x, z); if (g0 >= 0 && g1 < 0 && Solve(i, g0, g1, x, z, out Spot p) && p.S >= s0 && p.S <= s1 && Math.Abs(p.Lat) < near) { near = Math.Abs(p.Lat); best = p; any = true; } g0 = g1; }
            }
            for (int e = 0; e < 2; e++)
            {
                if (_b[e == 0 ? first : From(s1)].Beyond(x, z, near + 1)) continue; // the end lies in this block, give or take the bend between two lines
                var l = At(e == 0 ? s0 : s1); double dx = x - l.X, dz = z - l.Z, f = dx * l.FX + dz * l.FZ, lat = dx * l.RX + dz * l.RZ; if (e == 0 ? f > 0 : f < 0) continue;
                double d = Math.Sqrt(f * f + lat * lat); if (d < near) { near = d; best = new Spot { S = l.S, Lat = lat, WL = l.WL, WR = l.WR, Flat = l.Flat }; any = true; }
            }
            return any;
        }

        private double Ahead(int i, double x, double z) { ref Line l = ref _l[i]; return (x - l.X) * l.FX + (z - l.Z) * l.FZ; }

        private bool Solve(int i, double g0, double g1, double x, double z, out Spot p)
        {
            double a = 0, b = 1, ga = g0, gb = g1, t = g0 / (g0 - g1); Line l = default(Line);
            for (int it = 0; it < 6; it++)
            {
                l = Mix(i, t); double g = (x - l.X) * l.FX + (z - l.Z) * l.FZ; if (Math.Abs(g) < 1e-7) break;
                if (g >= 0) { a = t; ga = g; } else { b = t; gb = g; }
                t = a + (b - a) * ga / (ga - gb);
            }
            p = new Spot { S = l.S, Lat = (x - l.X) * l.RX + (z - l.Z) * l.RZ, WL = l.WL, WR = l.WR, Flat = l.Flat }; return true;
        }

        /// <summary>Box on the map around a stretch of the road with something added on both sides.</summary>
        public void Bounds(double s0, double s1, double beyond, out double x0, out double z0, out double x1, out double z1)
        {
            x0 = z0 = 1e9; x1 = z1 = -1e9;
            void Take(in Line l, ref double a, ref double b, ref double c, ref double d) { double m = Math.Max(l.WL, l.WR) + beyond + 1; a = Math.Min(a, l.X - m); b = Math.Min(b, l.Z - m); c = Math.Max(c, l.X + m); d = Math.Max(d, l.Z + m); }
            Take(At(s0), ref x0, ref z0, ref x1, ref z1); Take(At(s1), ref x0, ref z0, ref x1, ref z1);
            for (int i = 0; i < _l.Length; i++) if (_l[i].S > s0 && _l[i].S < s1) Take(_l[i], ref x0, ref z0, ref x1, ref z1);
        }
    }
}
