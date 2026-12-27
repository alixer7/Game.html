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
    }

    public sealed class LineBorder : Border
    {
        private readonly double _nx, _nz, _d;
        /// <summary>Through a point, with the outside in the direction of (nx, nz).</summary>
        public LineBorder(double x, double z, double nx, double nz) { double l = Math.Sqrt(nx * nx + nz * nz); _nx = nx / l; _nz = nz / l; _d = _nx * x + _nz * z; }
        public override double At(double x, double z) { return _nx * x + _nz * z - _d; }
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

        private sealed class Last { public Road Road; public double X = double.NaN, Z, S0, S1; public bool Any; public RoadPlan.Spot Spot; }
        [ThreadStatic] private static Last _last;
        /// <summary>The nearest place on a stretch of road. All borders of a lane ask for the same one in turn, so the last answer is kept.</summary>
        internal static bool Place(Road road, double x, double z, double s0, double s1, out RoadPlan.Spot p)
        {
            var l = _last ?? (_last = new Last()); if (l.Road != road || l.X != x || l.Z != z || l.S0 != s0 || l.S1 != s1) { l.Any = road.Plan.Nearest(x, z, s0, s1, 90, out l.Spot); l.Road = road; l.X = x; l.Z = z; l.S0 = s0; l.S1 = s1; }
            p = l.Spot; return l.Any;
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

        /// <summary>What lies inside this area and outside a round or curved one, for example a ring around a pond.</summary>
        public Area Less(Area hole)
        {
            if (hole.Parts.Count != 1 || hole.Parts[0].Edges.Length != 1) throw new ArgumentException("only an area with a single border can be taken out of another");
            var a = new Area(); var h = new ShiftBorder(hole.Parts[0].Edges[0], 0, true);
            foreach (var p in Parts) { var e = new List<Border>(p.Edges) { h }; a.Parts.Add(new Part { Edges = e.ToArray(), X0 = p.X0, Z0 = p.Z0, X1 = p.X1, Z1 = p.Z1 }); }
            return a;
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
            bool convex = true; for (int i = 0; i < n; i++) if (Turn(pts[i], pts[(i + 1) % n], pts[(i + 2) % n]) < -1e-9) convex = false;
            void Add(List<int> ring)
            {
                int m = ring.Count; var p = new Part { Edges = new Border[m], Corners = new double[m * 2], X0 = 1e9, Z0 = 1e9, X1 = -1e9, Z1 = -1e9 };
                for (int i = 0; i < m; i++)
                {
                    int q = ring[i], r = ring[(i + 1) % m]; p.Edges[i] = new LineBorder(X(q), Z(q), Z(r) - Z(q), X(q) - X(r)) { Inner = !Outer(q, r) }; p.Corners[i * 2] = X(q); p.Corners[i * 2 + 1] = Z(q);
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

        /// <summary>The ground along a road between two places, reaching some metres beyond its lane edges. The road has to be finished.</summary>
        public static Area Along(Road r, double s0, double s1, double left = 0, double right = 0) { return Lane(r, s0, s1, 0, 1, left, right); }

        /// <summary>One lane of a road: from one share of its width to another.</summary>
        public static Area Lane(Road r, double s0, double s1, double from, double to, double left = 0, double right = 0)
        {
            var p = new Part { Edges = new Border[] { new LaneBorder(r, s0, s1, -1, left, from), new LaneBorder(r, s0, s1, 1, right, to), new CrossBorder(r, s0, s1, false), new CrossBorder(r, s0, s1, true) } };
            r.Plan.Bounds(s0, s1, Math.Max(left, right), out p.X0, out p.Z0, out p.X1, out p.Z1); return new Area(p);
        }

        /// <summary>A strip beside a road that reaches from one distance to another, measured outward from the lane edge (side -1 = left, 1 = right).</summary>
        public static Area Beside(Road r, double s0, double s1, int side, double from, double to)
        {
            var near = new ShiftBorder(new LaneBorder(r, s0, s1, side, from), 0, true); var p = new Part { Edges = new Border[] { near, new LaneBorder(r, s0, s1, side, to), new CrossBorder(r, s0, s1, false), new CrossBorder(r, s0, s1, true) } };
            r.Plan.Bounds(s0, s1, Math.Max(from, to), out p.X0, out p.Z0, out p.X1, out p.Z1); return new Area(p);
        }
    }
}
