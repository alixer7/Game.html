using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    public sealed partial class Road
    {
        /// <summary>
        /// Begins a stretch that is laid through points on the map. Its curvature changes as little and as evenly as the points allow,
        /// so bends open and close by themselves and the car never meets a kink.
        /// </summary>
        public Way Course() { return new Way(this); }

        public sealed partial class Way
        {
            private struct Stop { public double X, Z, Loose, Y, Slope, Lean; public Action<Road> Do; }
            private readonly Road _r; private readonly List<Stop> _stops = new List<Stop>(); private double _lean0;

            internal Way(Road r) { _r = r; _lean0 = 0; }

            /// <summary>The next point. loose: how willingly the way passes beside it; 1 = within some decimetres, 10 = metres.</summary>
            public Way To(double x, double z, double loose = 1) { _stops.Add(new Stop { X = x, Z = z, Loose = loose, Y = double.NaN, Slope = double.NaN, Lean = double.NaN }); return this; }
            private Way Last(Func<Stop, Stop> f) { _stops[_stops.Count - 1] = f(_stops[_stops.Count - 1]); return this; }
            /// <summary>Height at the last point, for roads that do not follow the land, and the slope there in degrees if it matters.</summary>
            public Way Y(double y, double slope = double.NaN) { return Last(s => { s.Y = y; s.Slope = slope; return s; }); }
            /// <summary>Bank from the last point on (before the first one: from the beginning), in degrees at a radius of 110 m and less, in proportion above.</summary>
            public Way Lean(double deg) { if (_stops.Count == 0) { _lean0 = deg; return this; } return Last(s => { s.Lean = deg; return s; }); }
            /// <summary>Something that happens when the road arrives at the last point: a gate, another ground, another width.</summary>
            public Way Do(Action<Road> what) { return Last(s => { var was = s.Do; s.Do = was == null ? what : q => { was(q); what(q); }; return s; }); }

            /// <summary>A hint for the driver near the last point (before the first one: at the beginning), like Road.Tip. It leaves the road as it is.</summary>
            public Way Tip(string text, double ahead = 0, string icon = null) { int at = _stops.Count - 1; _tips.Add((at, text, ahead, icon)); return this; }
            private readonly List<(int at, string text, double ahead, string icon)> _tips = new List<(int, string, double, string)>();

            /// <summary>Lays the road. It ends straight, towards yaw when one is given.</summary>
            public Road End(double yaw = double.NaN)
            {
                var r = _r; int n = _stops.Count; if (n == 0) return r; V3 p0 = r.Position; double yaw0 = r._yaw;
                // ---- first guess: the polygon through the points, its corners rounded
                var px = new double[n + 1]; var pz = new double[n + 1]; var at = new double[n + 1]; var dir = new double[n + 1]; px[0] = p0.x; pz[0] = p0.z; double prev = yaw0;
                for (int i = 0; i < n; i++)
                {
                    px[i + 1] = _stops[i].X; pz[i + 1] = _stops[i].Z; double dx = px[i + 1] - px[i], dz = pz[i + 1] - pz[i], l = Math.Sqrt(dx * dx + dz * dz); at[i + 1] = at[i] + l; double a = l < 1e-6 ? prev : DM.Atan2(dx, dz);
                    while (a - prev > DM.PI) a -= DM.TAU; while (a - prev < -DM.PI) a += DM.TAU; dir[i] = a; prev = a;
                }
                dir[n] = dir[n - 1]; double guess = at[n]; int M = Math.Max(4, (int)Math.Ceiling(guess / 14)); double h = guess / M; var f = new double[M + 1]; if (!double.IsNaN(yaw)) { yaw *= DM.DEG; while (yaw - prev > DM.PI) yaw -= DM.TAU; while (yaw - prev < -DM.PI) yaw += DM.TAU; }
                double Head(double s) { if (s <= 0) return yaw0; int i = 0; while (i < n - 1 && at[i + 1] < s) i++; return dir[i]; }
                double Soft(double s) { double sum = 0; for (int k = -8; k <= 8; k++) sum += Head(Math.Min(guess - 0.01, s + k * 4.0)); return sum / 17; }
                for (int j = 1; j < M; j++) f[j] = Soft((j + 0.5) * h) - Soft((j - 0.5) * h);
                // ---- improve: f = change of heading per knot, h = distance between knots
                const double Even = 5; const int Sub = 4; int N = M + 1; var X = new double[M + 1]; var Z = new double[M + 1]; var T = new double[M + 1]; var where = new double[n]; for (int i = 0; i < n; i++) where[i] = at[i + 1] / h; where[n - 1] = M;
                void Run()
                {
                    X[0] = p0.x; Z[0] = p0.z; T[0] = yaw0;
                    for (int j = 0; j < M; j++) { double x = X[j], z = Z[j]; for (int q = 0; q < Sub; q++) { double u = (q + 0.5) / Sub, a = T[j] + f[j] * u + (f[j + 1] - f[j]) * u * u * 0.5; DM.SinCos(a, out double sn, out double cs); x += sn * h / Sub; z += cs * h / Sub; } X[j + 1] = x; Z[j + 1] = z; T[j + 1] = T[j] + (f[j] + f[j + 1]) * 0.5; }
                }
                void Look(double k, out double x, out double z, out double a) { int j = Math.Min(M - 1, Math.Max(0, (int)k)); double u = k - j; a = T[j] + f[j] * u + (f[j + 1] - f[j]) * u * u * 0.5; double m = T[j] + f[j] * u * 0.5 + (f[j + 1] - f[j]) * u * u * 0.125; DM.SinCos(m, out double sn, out double cs); x = X[j] + sn * h * u; z = Z[j] + cs * h * u; }
                Run(); var A = new double[N, N]; var B = new double[N]; var J = new double[N];
                for (int round = 0; round < 40; round++)
                {
                    Array.Clear(A, 0, A.Length); Array.Clear(B, 0, N); // unknowns: f[1..M] at 0..M-1, log h at M
                    void Row(double err, double w) { for (int a = 0; a < N; a++) { if (J[a] == 0) continue; double q = J[a] * w * w; B[a] += q * err; for (int b = a; b < N; b++) A[a, b] += q * J[b]; } }
                    for (int i = 0; i < n; i++)
                    {
                        for (int q = 0; q < 3 && i < n - 1; q++) { Look(where[i], out double ax, out double az, out double aa); DM.SinCos(aa, out double s1, out double c1); where[i] = DM.Clamp(where[i] + DM.Clamp(((_stops[i].X - ax) * s1 + (_stops[i].Z - az) * c1) / h, -2, 2), i == 0 ? 0.2 : where[i - 1] + 0.05, M - 0.05); }
                        Look(where[i], out double x, out double z, out double t); DM.SinCos(t, out double sn, out double cs); double ex = _stops[i].X - x, ez = _stops[i].Z - z, w = 1 / Math.Max(0.05, _stops[i].Loose);
                        for (int part = 0; part < (i == n - 1 ? 2 : 1); part++)
                        {
                            double nx = part == 0 ? cs : sn, nz = part == 0 ? -sn : cs; Array.Clear(J, 0, N);
                            for (int j = 1; j <= M; j++) { double k = DM.Clamp01((where[i] - j + 1) * 0.5); if (k <= 0) break; double vx = x - X[j], vz = z - Z[j]; J[j - 1] = (vz * nx - vx * nz) * k; }
                            J[M] = (x - p0.x) * nx + (z - p0.z) * nz; Row(ex * nx + ez * nz, w);
                        }
                    }
                    for (int j = 0; j < M; j++) { Array.Clear(J, 0, N); if (j > 0) J[j - 1] = -1; J[j] = 1; Row(-(f[j + 1] - f[j]), Even * 14 / h); }
                    Array.Clear(J, 0, N); J[M - 1] = 1; Row(-f[M], 60); Array.Clear(J, 0, N); J[M] = 1; Row(0, 0.5);
                    if (!double.IsNaN(yaw)) { for (int j = 1; j <= M; j++) J[j - 1] = j == M ? 0.5 : 1; J[M] = 0; Row(yaw - T[M], 60); }
                    double most = 0; Solve(A, B, N); for (int j = 1; j <= M; j++) most = Math.Max(most, Math.Abs(B[j - 1])); double keep = Math.Min(1, 0.12 / Math.Max(1e-12, most)); for (int j = 1; j <= M; j++) f[j] += B[j - 1] * keep; h *= DM.Exp(DM.Clamp(B[M] * keep, -0.2, 0.2)); Run(); if (most < 1e-6) break;
                }
                // ---- heights through the given points, as a smooth curve over the distance on the map
                double L = M * h; var ys = new List<double> { 0 }; var yv = new List<double> { p0.y }; var yd = new List<double> { DM.Tan(r._pitch) }; for (int i = 0; i < n; i++) if (!double.IsNaN(_stops[i].Y)) { ys.Add(where[i] * h); yv.Add(_stops[i].Y); yd.Add(double.IsNaN(_stops[i].Slope) ? double.NaN : DM.Tan(_stops[i].Slope * DM.DEG)); }
                double[] dy = Slopes(ys, yv, yd); double Climb(double s)
                {
                    int i = 0; while (i < ys.Count - 2 && ys[i + 1] < s) i++; if (ys.Count < 2) return yd[0]; double l = ys[i + 1] - ys[i], u = DM.Clamp01((s - ys[i]) / l), e = (yv[i + 1] - yv[i]) / l; return s > ys[ys.Count - 1] ? dy[ys.Count - 1] : dy[i] * (1 - 4 * u + 3 * u * u) + dy[i + 1] * (3 * u * u - 2 * u) + e * (6 * u - 6 * u * u);
                }
                double Bend(double k) { int j = Math.Min(M - 1, Math.Max(0, (int)k)); return (f[j] + (f[j + 1] - f[j]) * (k - j)) / h; }
                double Lean0(double k) { double a = _lean0, ka = 0; for (int i = 0; i < n; i++) { if (double.IsNaN(_stops[i].Lean)) continue; if (where[i] > k) { double t = (k - ka) * h, to = (where[i] - ka) * h; return DM.Lerp(a, _stops[i].Lean, DM.Smooth(DM.Clamp01((t - to * 0.4) / Math.Max(1, to * 0.6)))); } a = _stops[i].Lean; ka = where[i]; } return a; }
                double roll0 = r._roll, worst = 0; for (int i = 0; i < n; i++) { Look(where[i], out double x, out double z, out _); worst = Math.Max(worst, Math.Sqrt(DM.Sq(x - _stops[i].X) + DM.Sq(z - _stops[i].Z)) / _stops[i].Loose); } r.B.WayError = Math.Max(r.B.WayError, worst);
                // ---- lay it, piece by piece between the points where something happens
                double from = 0; bool free = !r._follow;
                void Lay(double b)
                {
                    double a = from; if (b - a < 0.05) return; from = b;
                    const int Q = 48; var run = new double[Q + 1]; for (int q = 0; q < Q; q++) { double t = free ? Climb(a + (b - a) * (q + 0.5) / Q) : 0; run[q + 1] = run[q] + (b - a) / Q * Math.Sqrt(1 + t * t); }
                    double Map(double u) { double d = u * run[Q]; int q = 0; while (q < Q - 1 && run[q + 1] < d) q++; return a + (b - a) * (q + (d - run[q]) / (run[q + 1] - run[q])) / Q; }
                    r.Emit(run[Q], u => { double k = Map(u) / h; int j = Math.Min(M - 1, Math.Max(0, (int)k)); double v = k - j; return T[j] + f[j] * v + (f[j + 1] - f[j]) * v * v * 0.5; }, u => free ? DM.Atan(Climb(Map(u))) : 0,
                        u => { double s = Map(u), k = s / h; return Lean0(k) * DM.DEG * DM.Clamp(Bend(k) * 110, -1, 1) + roll0 * (1 - DM.Smooth(DM.Clamp01(s / 40))); });
                }
                // what a point asks for may need some metres of road, a slope that folds down for instance: it takes them from the course
                r._go = len => { double b = Math.Min(L, from + len); if (from + len > L + 0.05) throw new InvalidOperationException($"{r.B.Info.Id}/{r.Name}: the course ends {from + len - L:0.0} m too early for what its last points ask"); Lay(b); };
                for (int i = 0; i < n; i++)
                {
                    if (_stops[i].Do == null && i < n - 1) continue; double a = from, s0 = r._s; Lay(where[i] * h); double b = from, s1 = r._s;
                    foreach (var tip in _tips) { double p = tip.at < 0 ? 0 : where[tip.at] * h; if (tip.at <= i && (p > a || a == 0) && (p <= b + 1e-6 || tip.at == i)) r.Tip(tip.text, s0 + (s1 - s0) * DM.Clamp01((p - a) / Math.Max(1e-6, b - a)) - r._s + tip.ahead, tip.icon); }
                    if (_stops[i].Do != null) _stops[i].Do(r);
                }
                r._go = null;
                return r;
            }

            /// <summary>Slopes at the points of a cubic spline. Given ones are kept, the others make its curvature continuous.</summary>
            private static double[] Slopes(List<double> s, List<double> v, List<double> d)
            {
                int n = s.Count; var m = new double[n]; if (n == 1) { m[0] = d[0]; return m; } var a = new double[n]; var b = new double[n]; var c = new double[n]; var r = new double[n];
                for (int i = 0; i < n; i++)
                {
                    if (!double.IsNaN(d[i])) { b[i] = 1; r[i] = d[i]; continue; } if (i == n - 1) { double l = s[i] - s[i - 1]; a[i] = 1; b[i] = 2; r[i] = 3 * (v[i] - v[i - 1]) / l; continue; }
                    double l0 = s[i] - s[i - 1], l1 = s[i + 1] - s[i]; a[i] = 1 / l0; b[i] = 2 * (1 / l0 + 1 / l1); c[i] = 1 / l1; r[i] = 3 * ((v[i] - v[i - 1]) / (l0 * l0) + (v[i + 1] - v[i]) / (l1 * l1));
                }
                for (int i = 1; i < n; i++) { double w = a[i] / b[i - 1]; b[i] -= w * c[i - 1]; r[i] -= w * r[i - 1]; } m[n - 1] = r[n - 1] / b[n - 1]; for (int i = n - 2; i >= 0; i--) m[i] = (r[i] - c[i] * m[i + 1]) / b[i]; return m;
            }

            /// <summary>Solves a symmetric positive system in place (upper half given); the result is in b.</summary>
            private static void Solve(double[,] a, double[] b, int n)
            {
                for (int i = 0; i < n; i++) a[i, i] += 1e-7 + a[i, i] * 1e-9;
                for (int i = 0; i < n; i++)
                {
                    double p = 1 / a[i, i]; for (int j = i + 1; j < n; j++) { double w = a[i, j] * p; if (w == 0) continue; for (int k = j; k < n; k++) a[j, k] -= w * a[i, k]; b[j] -= w * b[i]; }
                }
                for (int i = n - 1; i >= 0; i--) { double q = b[i]; for (int k = i + 1; k < n; k++) q -= a[i, k] * b[k]; b[i] = q / a[i, i]; }
            }
        }
    }
}
