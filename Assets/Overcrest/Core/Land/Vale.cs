using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    /// <summary>
    /// A curve across the land that knows its heights: the axis of a valley, of a gorge or of a dam. Its floor leans into the bends like
    /// that of a bobsleigh run, so a road that simply follows it is banked where it has to be.
    /// </summary>
    public sealed class Vale
    {
        private const double Step = 4; private const int Coarse = 6;
        private readonly double[] _x, _z, _y, _k, _raw; private readonly int _n;
        public double Length { get { return (_n - 1) * Step; } }

        /// <summary>Triples of x, z and height. The curve passes through every one of them.</summary>
        public Vale(params double[] xzy)
        {
            int m = xzy.Length / 3; if (m < 3 || xzy.Length % 3 != 0) throw new ArgumentException("a valley needs at least three points of x, z and height");
            var t = new double[m]; var x = new double[m]; var z = new double[m]; var y = new double[m]; for (int i = 0; i < m; i++) { x[i] = xzy[i * 3]; z[i] = xzy[i * 3 + 1]; y[i] = xzy[i * 3 + 2]; if (i > 0) t[i] = t[i - 1] + Math.Sqrt(DM.Sq(x[i] - x[i - 1]) + DM.Sq(z[i] - z[i - 1])); }
            var ax = Bends(t, x); var az = Bends(t, z); var ay = Bends(t, y); int fine = Math.Max(64, (int)(t[m - 1] / 0.5)); var run = new List<V3>(); var at = new List<double>(); double len = 0; V3 last = V3.Zero;
            for (int i = 0; i <= fine; i++) { double q = t[m - 1] * i / fine; V3 p = new V3(Value(t, x, ax, q), Value(t, y, ay, q), Value(t, z, az, q)); if (i > 0) len += Math.Sqrt(DM.Sq(p.x - last.x) + DM.Sq(p.z - last.z)); run.Add(p); at.Add(len); last = p; }
            _n = Math.Max(4, (int)Math.Round(len / Step) + 1); double k = len / ((_n - 1) * Step); _x = new double[_n]; _z = new double[_n]; _y = new double[_n]; _k = new double[_n]; int j = 0;
            for (int i = 0; i < _n; i++) { double s = i * Step * k; while (j < at.Count - 2 && at[j + 1] < s) j++; V3 p = V3.Lerp(run[j], run[j + 1], DM.Clamp01((s - at[j]) / Math.Max(1e-9, at[j + 1] - at[j]))); _x[i] = p.x; _z[i] = p.z; _y[i] = p.y; }
            // curvature, evened out over some twenty metres; positive in a bend to the right
            var raw = new double[_n]; for (int i = 1; i < _n - 1; i++) { double ux = _x[i] - _x[i - 1], uz = _z[i] - _z[i - 1], vx = _x[i + 1] - _x[i], vz = _z[i + 1] - _z[i]; raw[i] = DM.Atan2(vx * uz - vz * ux, ux * vx + uz * vz) / Step; } raw[0] = raw[1]; raw[_n - 1] = raw[_n - 2];
            _raw = raw; Calm(20);
        }

        /// <summary>
        /// Over how many metres before and behind a place the bends count for the lean of the floor there. More for faster places: a floor that
        /// changes its lean too soon throws the cars into the air.
        /// </summary>
        public Vale Calm(double metres)
        {
            int m = Math.Max(1, (int)Math.Round(metres / Step)); for (int i = 0; i < _n; i++) { double sum = 0, w = 0; for (int q = 1 - m; q < m; q++) { double g = 1 - q * q / (double)(m * m); sum += g * _raw[Math.Max(0, Math.Min(_n - 1, i + q))]; w += g; } _k[i] = sum / w; } return this;
        }

        /// <summary>Second derivatives of a natural cubic spline.</summary>
        private static double[] Bends(double[] t, double[] v)
        {
            int n = t.Length; var m = new double[n]; var c = new double[n]; var d = new double[n];
            for (int i = 1; i < n - 1; i++) { double a = t[i] - t[i - 1], b = t[i + 1] - t[i], r = 6 * ((v[i + 1] - v[i]) / b - (v[i] - v[i - 1]) / a), p = 2 * (a + b) - a * c[i - 1]; c[i] = b / p; d[i] = (r - a * d[i - 1]) / p; }
            for (int i = n - 2; i > 0; i--) m[i] = d[i] - c[i] * m[i + 1]; return m;
        }
        private static double Value(double[] t, double[] v, double[] m, double q)
        {
            int i = 0; while (i < t.Length - 2 && t[i + 1] < q) i++; double h = t[i + 1] - t[i], a = (t[i + 1] - q) / h, b = (q - t[i]) / h;
            return a * v[i] + b * v[i + 1] + ((a * a * a - a) * m[i] + (b * b * b - b) * m[i + 1]) * h * h / 6;
        }

        /// <summary>
        /// The place on the axis next to a point: metres along it, metres to the right of it. False when it lies further away than reach.
        /// </summary>
        public bool At(double x, double z, double reach, out double along, out double side)
        {
            int best = 0; double bd = 1e18; for (int i = 0; ; i += Coarse) { if (i > _n - 1) i = _n - 1; double d = DM.Sq(x - _x[i]) + DM.Sq(z - _z[i]); if (d < bd) { bd = d; best = i; } if (i == _n - 1) break; }
            along = best * Step; side = 0; double far = reach + Coarse * Step; if (bd > far * far) return false;
            int a = Math.Max(0, best - Coarse), b = Math.Min(_n - 1, best + Coarse); bd = 1e18; for (int i = a; i <= b; i++) { double d = DM.Sq(x - _x[i]) + DM.Sq(z - _z[i]); if (d < bd) { bd = d; best = i; } }
            double most = 1e18;
            for (int i = Math.Max(0, best - 1); i < Math.Min(_n - 1, best + 1); i++)
            {
                double ex = _x[i + 1] - _x[i], ez = _z[i + 1] - _z[i], l2 = ex * ex + ez * ez, dx = x - _x[i], dz = z - _z[i], u = (dx * ex + dz * ez) / l2, c = DM.Clamp01(u), px = dx - ex * c, pz = dz - ez * c, d = px * px + pz * pz;
                if (d < most) { most = d; along = (i + c) * Step; side = Math.Sqrt(d) * (dx * ez - dz * ex >= 0 ? 1 : -1); }
            }
            return most <= reach * reach;
        }

        private double Look(double[] a, double s) { double q = DM.Clamp(s / Step, 0, _n - 1.000001); int i = (int)q; return a[i] + (a[i + 1] - a[i]) * (q - i); }
        /// <summary>Height of the axis.</summary>
        public double Y(double s) { return Look(_y, s); }
        /// <summary>How strongly it bends there: 1 / radius, positive to the right.</summary>
        public double Bend(double s) { return Look(_k, s); }
        /// <summary>A place beside it: side metres to the right.</summary>
        public (double x, double z) Place(double s, double side = 0)
        {
            double q = DM.Clamp(s / Step, 0, _n - 1.000001); int i = (int)q; double ex = Look(_x, Math.Min(Length, s + 2)) - Look(_x, Math.Max(0, s - 2)), ez = Look(_z, Math.Min(Length, s + 2)) - Look(_z, Math.Max(0, s - 2)), l = Math.Sqrt(ex * ex + ez * ez);
            return (Look(_x, s) + ez / l * side, Look(_z, s) - ex / l * side);
        }
        /// <summary>Its direction, degrees clockwise from north.</summary>
        public double Yaw(double s) { var a = Place(Math.Max(0, s - 2)); var b = Place(Math.Min(Length, s + 2)); return DM.Atan2(b.x - a.x, b.z - a.z) * DM.RAD2DEG; }

        /// <summary>
        /// The land h with this valley in it. Within flat metres of the axis lies the floor, beyond reach metres the land is untouched.
        /// lean: slope of the floor in a bend, as a multiple of its curvature in 1/m, but never more than most.
        /// </summary>
        public double Carve(double x, double z, double h, double flat, double reach, double lean, double most)
        {
            if (!At(x, z, reach, out double s, out double side)) return h; double t = DM.Clamp(Bend(s) * lean, -most, most), q = DM.Clamp(side, -flat - 8, flat + 8);
            return DM.Lerp(Y(s) - t * q, h, DM.Smooth((Math.Abs(side) - flat) / (reach - flat)) );
        }

        /// <summary>The strip between two distances along and two offsets beside it.</summary>
        public Area Strip(double from, double to, double left, double right, double gap = 9)
        {
            int n = Math.Max(2, (int)Math.Ceiling((to - from) / gap)); var c = new List<double>(); for (int i = 0; i <= n; i++) { var p = Place(from + (to - from) * i / n, left); c.Add(p.x); c.Add(p.z); } for (int i = n; i >= 0; i--) { var p = Place(from + (to - from) * i / n, right); c.Add(p.x); c.Add(p.z); }
            return Area.Poly(c.ToArray());
        }
    }

    public sealed partial class Road
    {
        public sealed partial class Way
        {
            /// <summary>Goes on along a valley from one distance to another, with a point every gap metres.</summary>
            public Way Along(Vale v, double from, double to, double gap = 40, double loose = 1.5, Func<double, double> side = null)
            {
                int n = Math.Max(1, (int)Math.Round(Math.Abs(to - from) / gap)); for (int i = 1; i <= n; i++) { double s = from + (to - from) * i / n; var p = v.Place(s, side == null ? 0 : side(s)); To(p.x, p.z, loose); } return this;
            }
        }
    }
}
