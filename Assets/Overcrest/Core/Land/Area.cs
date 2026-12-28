using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    /// <summary>A line on the map. The distance to it is negative on the side that belongs to the area.</summary>
    public abstract class Border
    {
        public abstract double At(double x, double z);
        /// <summary>Called once the roads are final and before several threads ask at the same time.</summary>
        public virtual void Prepare() { }
        /// <summary>True where two parts of one area touch: nothing is painted or built along such a line.</summary>
        public bool Inner;
        /// <summary>
        /// Metres along the line, for the pattern of the wall below it: windows go round a building without a break. Stretched a little,
        /// so that whole bays fit between two corners. NaN when the line does not know. Round: after so many metres it begins anew.
        /// </summary>
        public virtual double Along(double x, double z, out double round) { round = 0; return double.NaN; }
        public const double Bay = 4.2;
        internal static double Whole(double length) { double n = Math.Max(1, Math.Round(length / Bay)) * Bay / length; return n > 0.75 && n < 1.34 ? n : 1; }
    }

    public sealed class LineBorder : Border
    {
        private readonly double _nx, _nz, _d;
        /// <summary>Through a point, with the outside in the direction of (nx, nz).</summary>
        public LineBorder(double x, double z, double nx, double nz) { double l = Math.Sqrt(nx * nx + nz * nz); _nx = nx / l; _nz = nz / l; _d = _nx * x + _nz * z; }
        public override double At(double x, double z) { return _nx * x + _nz * z - _d; }
        private double _x, _z, _run = double.NaN, _scale;
        /// <summary>Where the line begins, how much of the outline lies before that, and the stretch.</summary>
        public void Run(double x, double z, double run, double scale) { _x = x; _z = z; _run = run; _scale = scale; }
        public override double Along(double x, double z, out double round) { round = 0; return (_run + Math.Sqrt(DM.Sq(x - _x) + DM.Sq(z - _z))) * _scale; }
    }

    /// <summary>Rounded rectangle; a circle when both halves equal the radius.</summary>
    public sealed class RoundBorder : Border
    {
        private readonly double _x, _z, _hx, _hz, _r, _s, _c;
        public RoundBorder(double x, double z, double width, double depth, double radius, double yaw)
        {
            _x = x; _z = z; _r = Math.Min(radius, Math.Min(width, depth) * 0.5); _hx = width * 0.5 - _r; _hz = depth * 0.5 - _r; DM.SinCos(yaw * DM.DEG, out _s, out _c);
        }
        public override double At(double x, double z)
        {
            double dx = x - _x, dz = z - _z, u = Math.Abs(dx * _c - dz * _s) - _hx, v = Math.Abs(dx * _s + dz * _c) - _hz;
            return (u > 0 && v > 0 ? Math.Sqrt(u * u + v * v) : Math.Max(u, v)) - _r;
        }
        public override double Along(double x, double z, out double round)
        {
            double dx = x - _x, dz = z - _z, a = dx * _c - dz * _s, b = dx * _s + dz * _c, u = Math.Abs(a) - _hx, v = Math.Abs(b) - _hz, q = DM.PI * 0.5 * _r, all = 4 * (_hx + _hz + q), k = Whole(all), s; round = all * k;
            // clockwise from the middle of the northern side
            if (u > 0 && v > 0) { double f = DM.Atan2(u, v) * _r; s = a > 0 ? b > 0 ? _hx + f : _hx + 2 * q + 2 * _hz - f : b < 0 ? 3 * _hx + 2 * q + 2 * _hz + f : 3 * _hx + 4 * q + 4 * _hz - f; }
            else if (u > v) s = a > 0 ? _hx + q + _hz - b : 3 * _hx + 3 * q + 3 * _hz + b; else s = b > 0 ? a : 2 * _hx + 2 * q + 2 * _hz - a; return s * k;
        }
    }

    /// <summary>A smooth closed curve through given points.</summary>
    public sealed class CurveBorder : Border
    {
        private readonly double[] _p; private readonly int _n; private readonly double _x0, _z0, _x1, _z1;
        public CurveBorder(double[] xz, int steps)
        {
            int k = xz.Length / 2; _n = k * steps; _p = new double[(_n + 1) * 2]; _x0 = _z0 = 1e9; _x1 = _z1 = -1e9;
            for (int i = 0; i < k; i++) for (int j = 0; j < steps; j++)
            {
                double t = j / (double)steps, t2 = t * t, t3 = t2 * t; int at = (i * steps + j) * 2;
                for (int c = 0; c < 2; c++)
                {
                    double a = xz[((i + k - 1) % k) * 2 + c], b = xz[i * 2 + c], d = xz[((i + 1) % k) * 2 + c], e = xz[((i + 2) % k) * 2 + c];
                    _p[at + c] = 0.5 * (2 * b + (d - a) * t + (2 * a - 5 * b + 4 * d - e) * t2 + (3 * b - a - 3 * d + e) * t3);
                }
                _x0 = Math.Min(_x0, _p[at]); _x1 = Math.Max(_x1, _p[at]); _z0 = Math.Min(_z0, _p[at + 1]); _z1 = Math.Max(_z1, _p[at + 1]);
            }
            _p[_n * 2] = _p[0]; _p[_n * 2 + 1] = _p[1];
        }
        public void Bounds(out double x0, out double z0, out double x1, out double z1) { x0 = _x0; z0 = _z0; x1 = _x1; z1 = _z1; }
        public override double At(double x, double z)
        {
            // Far away the box around the curve is a good enough answer.
            double bx = Math.Max(0, Math.Max(_x0 - x, x - _x1)), bz = Math.Max(0, Math.Max(_z0 - z, z - _z1)), far = bx * bx + bz * bz; if (far > 6400) return Math.Sqrt(far) + 2;
            double best = 1e18; bool inside = false;
            for (int i = 0; i < _n; i++)
            {
                double ax = _p[i * 2], az = _p[i * 2 + 1], bx1 = _p[i * 2 + 2], bz1 = _p[i * 2 + 3], ex = bx1 - ax, ez = bz1 - az, px = x - ax, pz = z - az;
                double t = DM.Clamp01((px * ex + pz * ez) / Math.Max(1e-12, ex * ex + ez * ez)), qx = px - ex * t, qz = pz - ez * t, d = qx * qx + qz * qz; if (d < best) best = d;
                if (az > z != bz1 > z && x < ax + ex * (z - az) / (bz1 - az)) inside = !inside;
            }
            double r = Math.Sqrt(best); return inside ? -r : r;
        }
    }

    /// <summary>Another border, moved outward by some metres (inward when negative), or turned inside out.</summary>
    public sealed class ShiftBorder : Border
    {
        private readonly Border _of; private readonly double _by; private readonly bool _flip;
        public ShiftBorder(Border of, double by, bool flip = false) { _of = of; _by = by; _flip = flip; }
        public override void Prepare() { _of.Prepare(); }
        public override double At(double x, double z) { double d = _of.At(x, z); return (_flip ? -d : d) - _by; }
        public override double Along(double x, double z, out double round) { return _of.Along(x, z, out round); }
    }

    /// <summary>
    /// A line that follows a road: at a share of its width (0 = left lane edge, 1 = right lane edge) and some metres further out.
    /// The area lies to the right of it (side -1) or to the left of it (side 1).
    /// </summary>
    public sealed class LaneBorder : Border
    {
        private readonly Road _road; private readonly double _s0, _s1, _share, _out; private readonly int _side;
        public LaneBorder(Road road, double s0, double s1, int side, double beyond, double share = double.NaN) { _road = road; _s0 = s0; _s1 = s1; _side = side; _out = beyond; _share = double.IsNaN(share) ? side < 0 ? 0 : 1 : share; }
        public override double At(double x, double z)
        {
            if (!Place(_road, x, z, _s0, _s1, out RoadPlan.Spot p)) return 90;
            double line = -p.WL + (p.WL + p.WR) * _share + _side * _out; return _side < 0 ? line - p.Lat : p.Lat - line;
        }
        public override double Along(double x, double z, out double round) { round = 0; return Place(_road, x, z, _s0, _s1, out RoadPlan.Spot p) ? p.S : double.NaN; }

        private sealed class Last { public Road Road; public double X = double.NaN, Z, S0, S1; public bool Any; public RoadPlan.Spot Spot; }
        [ThreadStatic] private static Last _last;
        /// <summary>The nearest place on a stretch of road. All borders of a lane ask for the same one in turn, so the last answer is kept.</summary>
        internal static bool Place(Road road, double x, double z, double s0, double s1, out RoadPlan.Spot p)
        {
            var l = _last ?? (_last = new Last()); if (l.Road != road || l.X != x || l.Z != z || l.S0 != s0 || l.S1 != s1) { l.Any = road.Plan.Nearest(x, z, s0, s1, 90, out l.Spot); l.Road = road; l.X = x; l.Z = z; l.S0 = s0; l.S1 = s1; }
            p = l.Spot; return l.Any;
        }
    }

    /// <summary>The rim of a bank of earth beside a road, which comes and goes with the bank.</summary>
    internal sealed class RimBorder : Border
    {
        private readonly Road _road; private readonly double _s0, _s1, _inset; private readonly int _side;
        public RimBorder(Road road, double s0, double s1, int side, double inset) { _road = road; _s0 = s0; _s1 = s1; _side = side; _inset = inset; }
        public override double At(double x, double z)
        {
            if (!LaneBorder.Place(_road, x, z, _s0, _s1, out RoadPlan.Spot p)) return 90; double beyond = _side * p.Lat - (_side < 0 ? p.WL : p.WR); if (beyond > 24) return beyond;
            return _road.Rim(_road.SampleSmooth(p.S), _side, out _, out _, out double wide) ? beyond - wide + _inset : beyond + _inset;
        }
    }

    /// <summary>
    /// The line across a road where a stretch of it begins or ends. It only counts near that place: a road that has turned back may
    /// well lie beyond its own end line.
    /// </summary>
    public sealed class CrossBorder : Border
    {
        private readonly Road _road; private readonly double _s, _s0, _s1; private readonly bool _end; private double _x, _z, _fx, _fz;
        /// <summary>end: the area ends at s1; otherwise it begins at s0.</summary>
        public CrossBorder(Road road, double s0, double s1, bool end) { _road = road; _s = end ? s1 : s0; _s0 = s0; _s1 = s1; _end = end; }
        public override void Prepare() { var n = _road.Plan.At(_s); _x = n.X; _z = n.Z; _fx = n.FX; _fz = n.FZ; }
        public override double At(double x, double z)
        {
            if (LaneBorder.Place(_road, x, z, _s0, _s1, out RoadPlan.Spot p) && Math.Abs(p.S - _s) > 40) return -40; double d = (x - _x) * _fx + (z - _z) * _fz; return _end ? d : -d;
        }
    }

    /// <summary>A piece of the map: the union of parts, each lying inside all of its borders.</summary>
    public sealed class Area
    {
        public sealed class Part
        {
            public Border[] Edges; public double X0, Z0, X1, Z1;
            /// <summary>Corners of a polygon, for exact distances; null when a border is curved.</summary>
            public double[] Corners;
            /// <summary>Largest of the distances: negative inside.</summary>
            public double At(double x, double z) { double m = -1e18; for (int i = 0; i < Edges.Length; i++) { double d = Edges[i].At(x, z); if (d > m) m = d; } return m; }
        }

        public readonly List<Part> Parts = new List<Part>();

        private Area() { }
        private Area(Part p) { Parts.Add(p); }

        public void Prepare() { foreach (var p in Parts) foreach (var e in p.Edges) e.Prepare(); }

        /// <summary>Distance to the area, 0 inside.</summary>
        public double Outside(double x, double z)
        {
            double best = 1e18;
            foreach (var p in Parts)
            {
                double d = p.At(x, z); if (d <= 0) return 0;
                if (p.Corners != null)
                {
                    int n = p.Corners.Length / 2; double q = 1e18;
                    for (int i = 0; i < n; i++)
                    {
                        int j = (i + 1) % n; double ax = p.Corners[i * 2], az = p.Corners[i * 2 + 1], ex = p.Corners[j * 2] - ax, ez = p.Corners[j * 2 + 1] - az, px = x - ax, pz = z - az, t = DM.Clamp01((px * ex + pz * ez) / Math.Max(1e-12, ex * ex + ez * ez));
                        px -= ex * t; pz -= ez * t; q = Math.Min(q, px * px + pz * pz);
                    }
                    d = Math.Sqrt(q);
                }
                if (d < best) best = d;
            }
            return best;
        }

        /// <summary>Metres to the nearest edge of the area, seen from inside (0 outside).</summary>
        public double Depth(double x, double z)
        {
            double best = 0; foreach (var p in Parts) { double m = 1e18; bool ok = true; foreach (var e in p.Edges) { double d = -e.At(x, z); if (d < 0) { ok = false; break; } if (!e.Inner && d < m) m = d; } if (ok && m > best) best = m; }
            return best;
        }

        public bool Has(double x, double z) { foreach (var p in Parts) if (x >= p.X0 && x <= p.X1 && z >= p.Z0 && z <= p.Z1 && p.At(x, z) <= 0) return true; return false; }

        public Area Plus(Area o) { var a = new Area(); a.Parts.AddRange(Parts); a.Parts.AddRange(o.Parts); return a; }

        /// <summary>The same shape, larger or (negative) smaller all round.</summary>
        public Area Grow(double by)
        {
            var a = new Area();
            foreach (var p in Parts)
            {
                var e = new Border[p.Edges.Length]; for (int i = 0; i < e.Length; i++) e[i] = p.Edges[i].Inner ? p.Edges[i] : new ShiftBorder(p.Edges[i], by);
                a.Parts.Add(new Part { Edges = e, X0 = p.X0 - by, Z0 = p.Z0 - by, X1 = p.X1 + by, Z1 = p.Z1 + by });
            }
            return a;
        }

        /// <summary>What has been taken out of it: middle, and in y the radius.</summary>
        public readonly List<V3> Holes = new List<V3>();
        /// <summary>What lies inside this area and outside a round or curved one, for example a ring around a pond.</summary>
        public Area Less(Area hole)
        {
            if (hole.Parts.Count != 1 || hole.Parts[0].Edges.Length != 1) throw new ArgumentException("only an area with a single border can be taken out of another");
            var a = new Area(); var h = new ShiftBorder(hole.Parts[0].Edges[0], 0, true);
            foreach (var p in Parts) { var e = new List<Border>(p.Edges) { h }; a.Parts.Add(new Part { Edges = e.ToArray(), X0 = p.X0, Z0 = p.Z0, X1 = p.X1, Z1 = p.Z1 }); }
            var q = hole.Parts[0]; a.Holes.AddRange(Holes); a.Holes.Add(new V3((q.X0 + q.X1) * 0.5, (q.X1 - q.X0) * 0.5, (q.Z0 + q.Z1) * 0.5)); return a;
        }

        // ---------------------------------------------------------------- shapes

        public static Area Round(double x, double z, double width, double depth, double radius, double yaw = 0)
        {
            double r = Math.Sqrt(width * width + depth * depth) * 0.5; return new Area(new Part { Edges = new Border[] { new RoundBorder(x, z, width, depth, radius, yaw) }, X0 = x - r, Z0 = z - r, X1 = x + r, Z1 = z + r });
        }
        public static Area Disc(double x, double z, double radius) { return Round(x, z, radius * 2, radius * 2, radius); }

        /// <summary>Part of a ring between two radii and two directions seen from its middle, clockwise in degrees: 0 = north, 90 = east.</summary>
        public static Area Ring(double x, double z, double inner, double outer, double from, double to)
        {
            while (to < from) to += 360; int n = Math.Max(1, (int)Math.Ceiling((to - from) / 170)); var a = new Area();
            for (int i = 0; i < n; i++)
            {
                double a0 = (from + (to - from) * i / n) * DM.DEG, a1 = (from + (to - from) * (i + 1) / n) * DM.DEG; DM.SinCos(a0, out double s0, out double c0); DM.SinCos(a1, out double s1, out double c1); var e = new List<Border> { new RoundBorder(x, z, outer * 2, outer * 2, outer, 0) };
                if (inner > 0) e.Add(new ShiftBorder(new RoundBorder(x, z, inner * 2, inner * 2, inner, 0), 0, true));
                if (to - from < 359.99 || n > 1) { e.Add(new LineBorder(x, z, -c0, s0) { Inner = i > 0 || to - from > 359.99 }); e.Add(new LineBorder(x, z, c1, -s1) { Inner = i < n - 1 || to - from > 359.99 }); }
                a.Parts.Add(new Part { Edges = e.ToArray(), X0 = x - outer, Z0 = z - outer, X1 = x + outer, Z1 = z + outer });
            }
            return a;
        }

        /// <summary>Smooth outline through points given as x, z, x, z...</summary>
        public static Area Blob(params double[] xz)
        {
            var c = new CurveBorder(xz, 10); c.Bounds(out double x0, out double z0, out double x1, out double z1); return new Area(new Part { Edges = new Border[] { c }, X0 = x0, Z0 = z0, X1 = x1, Z1 = z1 });
        }

        /// <summary>Rectangle; depth runs in the direction of yaw (0 = north, +z).</summary>
        public static Area Box(double x, double z, double width, double depth, double yaw = 0)
        {
            DM.SinCos(yaw * DM.DEG, out double s, out double c); double hx = width * 0.5, hz = depth * 0.5; var p = new double[8]; double[] u = { -hx, -hx, hx, hx }, v = { -hz, hz, hz, -hz };
            for (int i = 0; i < 4; i++) { p[i * 2] = x + u[i] * c + v[i] * s; p[i * 2 + 1] = z - u[i] * s + v[i] * c; }
            return Poly(p);
        }

        /// <summary>Polygon with exact corners, convex or not, as x, z, x, z...</summary>
        public static Area Poly(params double[] xz)
        {
            int n = xz.Length / 2; double sum = 0; for (int i = 0; i < n; i++) { int j = (i + 1) % n; sum += xz[i * 2] * xz[j * 2 + 1] - xz[j * 2] * xz[i * 2 + 1]; }
            // walk counter clockwise as seen on a map with x to the right and z up
            var pts = new List<int>(); for (int i = 0; i < n; i++) pts.Add(sum > 0 ? i : n - 1 - i); var a = new Area();
            double X(int i) => xz[i * 2]; double Z(int i) => xz[i * 2 + 1];
            double Turn(int i, int j, int k) => (X(j) - X(i)) * (Z(k) - Z(i)) - (X(k) - X(i)) * (Z(j) - Z(i));
            bool Outer(int i, int j) { int d = Math.Abs(i - j); return d == 1 || d == n - 1; }
            // stretches of the outline without a sharp corner, each with whole bays of the wall's pattern
            var run = new double[n]; var fit = new double[n]; int first = 0; bool Sharp(int i) { int u = pts[(i + n - 1) % n], v = pts[i % n], w = pts[(i + 1) % n]; double ax = X(v) - X(u), az = Z(v) - Z(u), bx = X(w) - X(v), bz = Z(w) - Z(v); return ax * bx + az * bz < 0.9 * Math.Sqrt((ax * ax + az * az) * (bx * bx + bz * bz)); }
            while (first < n && !Sharp(first)) first++; first %= n;
            for (int i = 0; i < n;) { double l = 0; int j = i; do { int u = pts[(first + j) % n], w = pts[(first + j + 1) % n]; run[u] = l; l += Math.Sqrt(DM.Sq(X(w) - X(u)) + DM.Sq(Z(w) - Z(u))); j++; } while (j < n && !Sharp(first + j)); double k = Border.Whole(l); for (; i < j; i++) fit[pts[(first + i) % n]] = k; }
            bool convex = true; for (int i = 0; i < n; i++) if (Turn(pts[i], pts[(i + 1) % n], pts[(i + 2) % n]) < -1e-9) convex = false;
            void Add(List<int> ring)
            {
                int m = ring.Count; var p = new Part { Edges = new Border[m], Corners = new double[m * 2], X0 = 1e9, Z0 = 1e9, X1 = -1e9, Z1 = -1e9 };
                for (int i = 0; i < m; i++)
                {
                    int q = ring[i], r = ring[(i + 1) % m]; var line = new LineBorder(X(q), Z(q), Z(r) - Z(q), X(q) - X(r)) { Inner = !Outer(q, r) }; line.Run(X(q), Z(q), run[q], fit[q]); p.Edges[i] = line; p.Corners[i * 2] = X(q); p.Corners[i * 2 + 1] = Z(q);
                    p.X0 = Math.Min(p.X0, X(q)); p.X1 = Math.Max(p.X1, X(q)); p.Z0 = Math.Min(p.Z0, Z(q)); p.Z1 = Math.Max(p.Z1, Z(q));
                }
                a.Parts.Add(p);
            }
            if (convex) { Add(pts); return a; }
            // cut off ears until a triangle is left
            for (int guard = 0; pts.Count > 3 && guard < 1000; guard++)
            {
                bool cut = false;
                for (int i = 0; i < pts.Count && !cut; i++)
                {
                    int u = pts[(i + pts.Count - 1) % pts.Count], v = pts[i], w = pts[(i + 1) % pts.Count]; if (Turn(u, v, w) <= 1e-9) continue;
                    bool free = true; foreach (int q in pts) if (q != u && q != v && q != w && Turn(u, v, q) >= -1e-9 && Turn(v, w, q) >= -1e-9 && Turn(w, u, q) >= -1e-9) { free = false; break; }
                    if (!free) continue; Add(new List<int> { u, v, w }); pts.RemoveAt(i); cut = true;
                }
                if (!cut) throw new ArgumentException("the outline crosses itself");
            }
            Add(pts); return a;
        }

        private static readonly int[] HexU = { 1, 0, -1, -1, 0, 1 }, HexV = { 0, 1, 1, 0, -1, -1 };
        /// <summary>
        /// Cells of a honeycomb. pitch: metres from one side of a cell to the opposite one; the sides look towards yaw and every 60 degrees
        /// from there. cells: pairs of numbers, steps from the first cell at (x, z) towards yaw and towards yaw + 60.
        /// </summary>
        public static Area Hex(double x, double z, double pitch, double yaw, params int[] cells)
        {
            var has = new HashSet<long>(); long Key(int u, int v) => ((long)(u + 10000) << 20) | (uint)(v + 10000); for (int i = 0; i + 1 < cells.Length; i += 2) has.Add(Key(cells[i], cells[i + 1]));
            DM.SinCos(yaw * DM.DEG, out double su, out double cu); DM.SinCos((yaw + 60) * DM.DEG, out double sv, out double cv); double r = pitch / Math.Sqrt(3); var a = new Area();
            for (int i = 0; i + 1 < cells.Length; i += 2)
            {
                int u = cells[i], v = cells[i + 1]; double cx = x + (u * su + v * sv) * pitch, cz = z + (u * cu + v * cv) * pitch; var p = new Part { Edges = new Border[6], Corners = new double[12], X0 = cx - r, Z0 = cz - r, X1 = cx + r, Z1 = cz + r };
                for (int e = 0; e < 6; e++)
                {
                    int k = 5 - e; DM.SinCos((yaw + 60 * k) * DM.DEG, out double sn, out double cs); DM.SinCos((yaw + 60 * k + 30) * DM.DEG, out double s1, out double c1);
                    p.Edges[e] = new LineBorder(cx + sn * pitch * 0.5, cz + cs * pitch * 0.5, sn, cs) { Inner = has.Contains(Key(u + HexU[k], v + HexV[k])) }; p.Corners[e * 2] = cx + s1 * r; p.Corners[e * 2 + 1] = cz + c1 * r;
                }
                a.Parts.Add(p);
            }
            return a;
        }

        /// <summary>
        /// The cells of a honeycomb whose middles pass a test. has gets metres along yaw and to the right of it, both from (x, z), where the
        /// middle of one cell lies. lattice: where the sides of the cells look. reach: how far from (x, z) cells are looked for.
        /// </summary>
        public static Area Cells(double x, double z, double yaw, double pitch, double lattice, double reach, Func<double, double, bool> has)
        {
            DM.SinCos(yaw * DM.DEG, out double s, out double c); DM.SinCos(lattice * DM.DEG, out double su, out double cu); DM.SinCos((lattice + 60) * DM.DEG, out double sv, out double cv); int n = (int)(reach / pitch * 1.3) + 3; var cells = new List<int>();
            for (int u = -n; u <= n; u++) for (int v = -n; v <= n; v++) { double dx = (u * su + v * sv) * pitch, dz = (u * cu + v * cv) * pitch; if (dx * dx + dz * dz <= reach * reach && has(dx * s + dz * c, dx * c - dz * s)) { cells.Add(u); cells.Add(v); } }
            return Hex(x, z, pitch, lattice, cells.ToArray());
        }
        /// <summary>A strip of a width from one distance to another along a line from (x, z) towards yaw.</summary>
        public static Area Strip(double x, double z, double yaw, double from, double to, double width) { DM.SinCos(yaw * DM.DEG, out double s, out double c); double m = (from + to) * 0.5; return Box(x + s * m, z + c * m, width, to - from, yaw); }

        /// <summary>The ground along a road between two places, reaching some metres beyond its lane edges. The road has to be finished.</summary>
        public static Area Along(Road r, double s0, double s1, double left = 0, double right = 0) { return Lane(r, s0, s1, 0, 1, left, right); }

        /// <summary>One lane of a road: from one share of its width to another.</summary>
        public static Area Lane(Road r, double s0, double s1, double from, double to, double left = 0, double right = 0)
        {
            var p = new Part { Edges = new Border[] { new LaneBorder(r, s0, s1, -1, left, from), new LaneBorder(r, s0, s1, 1, right, to), new CrossBorder(r, s0, s1, false), new CrossBorder(r, s0, s1, true) } };
            r.Plan.Bounds(s0, s1, Math.Max(left, right), out p.X0, out p.Z0, out p.X1, out p.Z1); return new Area(p);
        }

        /// <summary>The ground under a bank of earth beside a road, from some way off the lane to some way before the rim.</summary>
        internal static Area Slope(Road r, double s0, double s1, int side, double from, double inset)
        {
            var near = new ShiftBorder(new LaneBorder(r, s0, s1, side, from), 0, true); var p = new Part { Edges = new Border[] { near, new RimBorder(r, s0, s1, side, inset), new CrossBorder(r, s0, s1, false), new CrossBorder(r, s0, s1, true) } };
            r.Plan.Bounds(s0, s1, 24, out p.X0, out p.Z0, out p.X1, out p.Z1); return new Area(p);
        }

        /// <summary>A strip beside a road that reaches from one distance to another, measured outward from the lane edge (side -1 = left, 1 = right).</summary>
        public static Area Beside(Road r, double s0, double s1, int side, double from, double to)
        {
            var near = new ShiftBorder(new LaneBorder(r, s0, s1, side, from), 0, true); var p = new Part { Edges = new Border[] { near, new LaneBorder(r, s0, s1, side, to), new CrossBorder(r, s0, s1, false), new CrossBorder(r, s0, s1, true) } };
            r.Plan.Bounds(s0, s1, Math.Max(from, to), out p.X0, out p.Z0, out p.X1, out p.Z1); return new Area(p);
        }
    }
}
