using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    /// <summary>
    /// What stands on the field of the arena: the pylons that carry the roads, pools, squares, paths and groves. Everything
    /// follows the rings of the bowl, which are scaled copies of its wall.
    /// </summary>
    public sealed partial class Scenery
    {
        /// <summary>Ground that is taken by pools, squares and paths, in cells of three metres. Nothing grows there.</summary>
        private bool[] _taken; private int _takenN; private double _takenX, _takenZ; private const double TakenCell = 3;

        private bool Taken(double x, double z)
        {
            if (_taken == null) return false; int i = (int)Math.Floor((x - _takenX) / TakenCell), j = (int)Math.Floor((z - _takenZ) / TakenCell);
            return i >= 0 && j >= 0 && i < _takenN && j < _takenN && _taken[j * _takenN + i];
        }

        private void Take(in V3 p, double radius)
        {
            int n = (int)Math.Ceiling(radius / TakenCell), ci = (int)Math.Floor((p.x - _takenX) / TakenCell), cj = (int)Math.Floor((p.z - _takenZ) / TakenCell);
            for (int j = cj - n; j <= cj + n; j++) for (int i = ci - n; i <= ci + n; i++)
            {
                if (i < 0 || j < 0 || i >= _takenN || j >= _takenN) continue; double dx = _takenX + (i + 0.5) * TakenCell - p.x, dz = _takenZ + (j + 0.5) * TakenCell - p.z;
                if (dx * dx + dz * dz < (radius + 1.5) * (radius + 1.5)) _taken[j * _takenN + i] = true;
            }
        }

        /// <summary>A point on a ring of the field: q = 1 is the wall. i counts the pieces of the wall and may have a fraction.</summary>
        private V3 Ring(double i, double q, double y) { var w = _bowl; V3 p = w.Mid(i, 0, 0); return new V3(w.X + (p.x - w.X) * q, w.Floor + y, w.Z + (p.z - w.Z) * q); }

        private bool Open(in V3 p, double radius, double height) { return !Taken(p.x, p.z) && _field.Clear(p.x, p.z, radius, _bowl.Floor - 1, _bowl.Floor + height, 1.2); }

        private void Infield()
        {
            var w = _bowl; double size = Math.Max(w.A, w.B) * 2 + 40; _takenN = (int)Math.Ceiling(size / TakenCell); _taken = new bool[_takenN * _takenN]; _takenX = w.X - size * 0.5; _takenZ = w.Z - size * 0.5;
            Squares(); Pools();
        }

        // ---------------------------------------------------------------- pylons

        private static readonly double[] StiltShifts = { 0, 5, -5, 10, -10, 15, -15 };

        /// <summary>Forked pylons. Two arms reach along the road, so one foot carries twice the length and the field stays open.</summary>
        private void Stilts(double spacing)
        {
            foreach (var r in _d.Roads)
            {
                double s = 9;
                while (s < r.Length - 4)
                {
                    var sp = r.SpanAt(s, out bool gap); if (gap || sp == null || sp.Body == BodyKind.Ground) { s += 6; continue; }
                    double next = 0;
                    foreach (double d in StiltShifts)
                    {
                        double q = s + d; if (q < 2 || q > r.Length - 2) continue; var spq = r.SpanAt(q, out bool g2); if (g2 || spq == null || spq.Body == BodyKind.Ground) continue;
                        bool upright = r.Sample(q).U.y > 0.62; if (upright ? Stilt(r, q, spq) : Support(r, q, spq, null)) { next = (upright ? spacing : 30) + d; break; }
                    }
                    s += next > 0 ? next : 10;
                }
            }
        }

        private bool Stilt(Road r, double s, Span sp)
        {
            var n = r.Sample(s); double drop = sp.Body == BodyKind.Thin ? 0.35 : 2.4, lean = (n.WL - n.WR) * 0.5, sin = Math.Abs(DM.Clamp(n.R.y, -1, 1)); V3 top = n.Point(-lean, -drop);
            double g = Ground(top.x, top.z), h = top.y - g; if (h < 1.2) return true;
            if (!_field.Clear(top.x, top.z, 1.4, g, top.y - 2.5, 1.5, r, s - 18, s + 18)) return false;
            V3 t = new V3(n.T.x, 0, n.T.z).Normalized, x = V3.Cross(V3.Up, t); double wide = sin < 0.12 ? Math.Min((n.WL + n.WR) * 0.40, 5.4) : 2.2, foot = DM.Clamp(1.7 + h * 0.012, 1.7, 2.6), fork = Math.Max(g + 0.9, top.y - 25);
            const int N = 7; var arm = new V3[2][]; double reach = h < 7 ? 0 : DM.Clamp(h * 0.42, 3.5, 10);
            for (; reach > 3; reach -= 2.2)
            {
                bool fits = true;
                for (int e = 0; e < 2 && fits; e++)
                {
                    double q = s + (e == 0 ? -reach : reach); if (q < 1 || q > r.Length - 1) { fits = false; break; } var sq = r.SpanAt(q, out bool gap); var m = r.Sample(q); if (gap || sq == null || sq.Body != sp.Body || m.U.y < 0.62) { fits = false; break; }
                    double l2 = (m.WL - m.WR) * 0.5; V3 a = m.Point(-l2, -drop) - V3.Up * (Math.Abs(m.R.y) * wide * 0.5 + 0.05); var c = arm[e] = new V3[N];
                    for (int k = 0; k < N; k++) { double u = k / (N - 1.0), v = DM.Pow(u, 1.7); c[k] = new V3(DM.Lerp(top.x, a.x, v), DM.Lerp(fork, a.y, u), DM.Lerp(top.z, a.z, v)); }
                    for (int k = 2; k < N - 1 && fits; k++) fits = _field.Clear(c[k].x, c[k].z, 1.0, c[k].y - 2, c[k].y + 2, 1.0, r, s - 34, s + 34);
                }
                if (fits) break;
            }
            _m.At(top); C32 white = Kit.W; var rot = Qd.Look(t, V3.Up);
            if (reach <= 3)
            {
                // One blade that widens towards the road.
                var c = new V3[N]; var size = new double[N * 2]; double end = top.y - sin * wide * 0.5 - 0.05; for (int k = 0; k < N; k++) { double u = k / (N - 1.0); c[k] = new V3(top.x, DM.Lerp(g - 1.5, end, u), top.z); size[k * 2] = DM.Lerp(foot, wide, u * u * u); size[k * 2 + 1] = DM.Lerp(1.25, 1.0, u); }
                Kit.Loft(_m, Mat.PanelLight, c, x, size, white, false);
            }
            else
            {
                if (fork > g + 1.5) Kit.Loft(_m, Mat.PanelLight, new[] { new V3(top.x, g - 1.5, top.z), new V3(top.x, (g + fork) * 0.5, top.z), new V3(top.x, fork + 0.6, top.z) }, x, new[] { foot + 0.7, 2.5, foot + 0.25, 2.2, foot, 1.9 }, white, false);
                var size = new double[N * 2]; for (int k = 0; k < N; k++) { double u = k / (N - 1.0); size[k * 2] = DM.Lerp(foot, wide, u * u); size[k * 2 + 1] = DM.Lerp(1.25, 0.8, u); }
                for (int e = 0; e < 2; e++) Kit.Loft(_m, Mat.PanelLight, arm[e], x, size, white, false);
                // light along the outer edges of the arms
                _m.At(top, true);
                for (int e = 0; e < 2; e++) for (int side = -1; side <= 1; side += 2)
                {
                    var c = new V3[N - 3]; var thin = new double[(N - 3) * 2]; for (int k = 0; k < N - 3; k++) { c[k] = arm[e][k + 3] + x * (side * (size[(k + 3) * 2] * 0.5 + 0.02)); thin[k * 2] = 0.08; thin[k * 2 + 1] = 0.16; }
                    Kit.Loft(_m, Mat.LightAccent, c, x, thin, white, false);
                }
                _m.At(top);
            }
            _m.Box(Mat.PanelDark, new Pose(top + V3.Up * 0.0, rot * Qd.AxisAngle(V3.Forward, DM.Asin(DM.Clamp(n.R.y, -1, 1)))), new V3(Math.Min((n.WL + n.WR) * 0.36, 4.6), 0.16, 0.8), white);
            _m.Lathe(Mat.Concrete, new Pose(new V3(top.x, g - 1.2, top.z), rot), new[] { 2.9, 0.0, 2.9, 1.65, 2.55, 1.95, 0.0, 1.95 }, 14, white, true);
            return true;
        }

        // ---------------------------------------------------------------- squares

        private void Squares()
        {
            var w = _bowl; var rng = new Rng(_seed + 611); double[] rings = { 0.70, 0.45, 0.72 }; int made = 0;
            for (int k = 0; k < rings.Length; k++)
            {
                double at = rng.Range(0, w.K), step = w.K / (k == 1 ? 4.0 : 7.0);
                for (int m = 0; m < (k == 1 ? 4 : 7); m++)
                {
                    if (k == 2 && made >= 9) break; double best = -1; for (int t = 0; t < 7 && best < 0; t++) { double i = at + m * step + (t - 3) * step * 0.14; V3 c = Ring(i, rings[k], 0); if (Open(c, 12, 4) && _field.Clear(c.x, c.z, 1.6, w.Floor, w.Floor + 31, 2.0)) best = i; }
                    if (best < 0) continue; V3 p = Ring(best, rings[k], 0); Square(p, w.Out(best), (made & 1) == 0, rng); made++;
                    // the way there, as long as nothing is in the way
                    V3 a = p + (Ring(best, 0.99, 0) - p).Normalized * 10.4, b = Ring(best, 1 - 12.4 / Math.Min(w.A, w.B), 0); if (rings[k] < 0.5) continue; int parts = Math.Max(1, (int)((b - a).Length / 6)); bool free = true;
                    for (int q = 1; q < parts && free; q++) free = Open(V3.Lerp(a, b, q / (double)parts), 2.4, 4); if (!free) continue;
                    V3 d = (b - a).Normalized, side = V3.Cross(V3.Up, d);
                    for (int q = 0; q < parts; q++)
                    {
                        V3 c0 = V3.Lerp(a, b, q / (double)parts) + V3.Up * 0.06, c1 = V3.Lerp(a, b, (q + 1.0) / parts) + V3.Up * 0.06; _m.At(c0); Take(c0, 2.6);
                        _m.Quad(Mat.Concrete, c0 - side * 2, c1 - side * 2, c1 + side * 2, c0 + side * 2, Kit.Grey(0.62)); _m.At(c0, true);
                        for (int e = -1; e <= 1; e += 2) _m.Quad(Mat.PanelLight, c0 + side * (e * 2.0 - 0.12) + V3.Up * 0.02, c1 + side * (e * 2.0 - 0.12) + V3.Up * 0.02, c1 + side * (e * 2.0 + 0.12) + V3.Up * 0.02, c0 + side * (e * 2.0 + 0.12) + V3.Up * 0.02, Kit.W);
                    }
                }
            }
        }

        private void Square(in V3 p, in V3 outward, bool mast, Rng rng)
        {
            var w = _bowl; bool snow = _theme.Env.Snow > 0; const double R = 11; V3 up = V3.Up; Take(p, R + 1.5); _m.At(p); var rot = Qd.Look(outward, up);
            _m.Disc(Mat.Concrete, p + up * 0.06, up, R, 36, Kit.Grey(0.62)); _m.Lathe(Mat.PanelLight, new Pose(p, rot), new[] { R + 0.35, 0.0, R + 0.35, 0.34, R - 0.25, 0.34, R - 0.25, 0.0 }, 36, Kit.W, true);
            _m.Lathe(Mat.LightAccent, new Pose(p, rot), new[] { 5.3, 0.10, 5.05, 0.10 }, 36, Kit.W, true); _m.Lathe(Mat.PanelDark, new Pose(p, rot), new[] { 3.6, 0.0, 3.4, 0.7, 0.0, 0.7 }, 24, Kit.W, true);
            for (int k = 0; k < 10; k++)
            {
                if (k % 5 == 0) continue; double a = k * DM.TAU / 10; V3 q = p + rot * new V3(DM.Sin(a) * 8.6, 0, DM.Cos(a) * 8.6); double h = rng.Range(5.4, 7.2); if (!Room(q, 1.3, h)) continue; _m.At(q);
                if (snow) Plants.Fir(_m, q, h, rng, 1); else Plants.Cypress(_m, q, h, rng, 1);
            }
            _m.At(p);
            if (mast)
            {
                // A mast with a crown of lamps.
                double top = 27; Kit.Prism(_m, Mat.PanelLight, new Pose(p + up * 0.6, rot), 0.75, 0.75, 0.42, 0.42, top, 0.24, Kit.W); _m.Box(Mat.LightAccent, new Pose(p + up * (top * 0.62), rot), new V3(0.66, 5.2, 0.08), Kit.W);
                for (int k = 0; k < 6; k++)
                {
                    double a = (k + 0.5) * DM.TAU / 6; V3 o = rot * new V3(DM.Sin(a), 0, DM.Cos(a)), c = p + up * (top + 0.4) + o * 2.3; _m.Beam(Mat.PanelDark, p + up * (top - 1.2), c, up, 0.16, 0.22, Kit.W); var head = new Pose(c, Qd.Look(o, up) * Qd.AxisAngle(V3.Right, 0.5));
                    _m.Box(Mat.PanelDark, head, new V3(0.95, 0.10, 0.55), Kit.W); _m.Box(Mat.LightWhite, new Pose(c - head.q.Up * 0.12, head.q), new V3(0.82, 0.02, 0.44), Kit.W);
                }
            }
            else
            {
                // The crest: two blades that lean against each other, the mark of the place.
                for (int e = -1; e <= 1; e += 2)
                {
                    double tall = e < 0 ? 15.5 : 11.0, foot = e < 0 ? -3.0 : 3.1; const int N = 8; var c = new V3[N]; var size = new double[N * 2];
                    for (int k = 0; k < N; k++) { double u = k / (N - 1.0); c[k] = p + rot * new V3(foot * (1 - DM.Pow(u, 0.8)) + (e < 0 ? 0.5 : 0.9) * u, 0.6 + tall * u, 0); size[k * 2] = DM.Lerp(1.5, 0.5, u); size[k * 2 + 1] = DM.Lerp(2.6, 0.35, u); }
                    Kit.Loft(_m, e < 0 ? Mat.PanelAccent : Mat.PanelLight, c, rot * V3.Forward, size, Kit.W);
                }
                _m.Box(Mat.LightAccent, new Pose(p + up * 0.74, rot), new V3(3.0, 0.05, 1.4), Kit.W);
            }
        }

        // ---------------------------------------------------------------- pools

        private void Pools()
        {
            var w = _bowl; var rng = new Rng(_seed + 77); double[] rings = { 0.82, 0.575, 0.30 };
            foreach (double q in rings)
            {
                double wide = rng.Range(17, 25), dq = wide / Math.Min(w.A, w.B), piece = w.Total / w.K * q; var ok = new bool[w.K]; int start = 0;
                for (int i = 0; i < w.K; i++) { bool free = true; for (int k = -1; k <= 1 && free; k++) free = Open(Ring(i, q + dq * 0.5 * k, 0), 2.2, 3.2); ok[i] = free; if (!free) start = i; }
                for (int k = 0; k < w.K;)
                {
                    int i = start + k; if (!ok[i % w.K]) { k++; continue; }
                    int run = 0; while (run < w.K - k && ok[(i + run) % w.K]) run++; int want = (int)(rng.Range(58, 125) / piece), least = (int)(44 / piece), n = Math.Min(run - 1, want);
                    if (n < least) { k += run + 1; continue; }
                    Pool(i + 0.5, i + 0.5 + n - 1, q, dq, wide); k += n + (int)(rng.Range(26, 60) / piece) + 1;
                }
            }
        }

        private void Pool(double i0, double i1, double q, double dq, double wide)
        {
            const double Rim = 0.42, Level = 0.26, Edge = 0.85; var w = _bowl; bool ice = _theme.Env.Snow > 0; double len = (i1 - i0) * w.Total / w.K * q, round = Math.Min(0.5, wide * 0.5 / len); var ts = new List<double>(); const int E = 7;
            for (int k = 0; k <= E; k++) ts.Add(round * (1 - DM.Cos(k * DM.HALF_PI / E))); int mid = Math.Max(2, (int)Math.Round((1 - 2 * round) * len / 7)); for (int k = 1; k < mid; k++) ts.Add(DM.Lerp(round, 1 - round, k / (double)mid)); for (int k = E; k >= 0; k--) ts.Add(1 - round * (1 - DM.Cos(k * DM.HALF_PI / E)));
            int n = ts.Count; var a = new V3[n]; var b = new V3[n];
            for (int k = 0; k < n; k++)
            {
                double t = ts[k], u = Math.Max(0, 1 - Math.Min(t, 1 - t) / round), hw = Math.Sqrt(Math.Max(0, 1 - u * u)) * dq * 0.5, i = DM.Lerp(i0, i1, t); a[k] = Ring(i, q + hw, 0); b[k] = Ring(i, q - hw, 0);
                V3 c = (a[k] + b[k]) * 0.5; double half = (a[k] - b[k]).Length * 0.5; for (double x = -half; x <= half; x += 3) Take(c + (a[k] - b[k]).Normalized * x, 4);
            }
            V3 lift = V3.Up * Level, low = V3.Up * 0.05; var no = new F4(0, 0, 0, 0); C32 tile = C32.From(0.42, 0.72, 0.80, 1);
            for (int k = 0; k + 1 < n; k++)
            {
                _m.At((a[k] + b[k]) * 0.5); if (!ice) Flat(Mat.PanelLight, a[k] + low, a[k + 1] + low, b[k + 1] + low, b[k] + low, tile, no, no, 1);
                double wa = (a[k] - b[k]).Length, wb = (a[k + 1] - b[k + 1]).Length; if (ice) Flat(Mat.Ice, a[k] + lift, a[k + 1] + lift, b[k + 1] + lift, b[k] + lift, Kit.W, new F4(0, (float)wa, (float)wide, 0), new F4((float)wb, 0, (float)wide, 0), 1);
                else Flat(Mat.Water, a[k] + lift, a[k + 1] + lift, b[k + 1] + lift, b[k] + lift, Kit.W, new F4(2.6f, 0, 0, 0), new F4(2.6f, 0, 0, 0), 1);
            }
            // The rim runs once around: along a, then back along b.
            var ring = new List<V3>(); ring.AddRange(a); for (int k = n - 2; k > 0; k--) ring.Add(b[k]); int m = ring.Count; var o = new V3[m]; V3 centre = V3.Zero; foreach (var p in ring) centre += p; centre = centre / m;
            for (int k = 0; k < m; k++) { V3 d = (ring[(k + 1) % m] - ring[(k + m - 1) % m]).Normalized; o[k] = V3.Cross(V3.Up, d); }
            // Outward is away from the other side: decided once, as the ring has one direction.
            double area = 0; for (int k = 0; k < m; k++) { V3 p = ring[k] - centre, r = ring[(k + 1) % m] - centre; area += p.z * r.x - p.x * r.z; } double sign = area > 0 ? -1 : 1;
            for (int k = 0; k < m; k++)
            {
                int j = (k + 1) % m; V3 p0 = ring[k], p1 = ring[j], o0 = o[k] * (sign * Edge), o1 = o[j] * (sign * Edge), h = V3.Up * Rim; _m.At(p0);
                Facing(Mat.PanelLight, p0 + h, p1 + h, p1 + o1 + h, p0 + o0 + h, V3.Up, Kit.W); Facing(Mat.PanelLight, p0 + o0 + h, p1 + o1 + h, p1 + o1 - V3.Up * 0.3, p0 + o0 - V3.Up * 0.3, o0 + o1, Kit.W); Facing(Mat.PanelLight, p0 + h, p1 + h, p1, p0, -(o0 + o1), Kit.Grey(0.7));
                _m.At(p0, true); Facing(Mat.LightAccent, p0 - o0 * 0.02 + V3.Up * 0.40, p1 - o1 * 0.02 + V3.Up * 0.40, p1 - o1 * 0.02 + V3.Up * 0.31, p0 - o0 * 0.02 + V3.Up * 0.31, -(o0 + o1), Kit.W);
            }
        }

        /// <summary>Quad that shows its front in the given direction, whatever the order of its corners.</summary>
        private void Facing(Mat mat, in V3 a, in V3 b, in V3 c, in V3 d, in V3 n, C32 col) { if (V3.Dot(V3.Cross(b - a, c - a), n) >= 0) _m.Quad(mat, a, b, c, d, col); else _m.Quad(mat, a, d, c, b, col); }

        /// <summary>Level strip with world coordinates as texture place: a-b on one side, d-c on the other. Material data per side when wide is 1.</summary>
        private void Flat(Mat mat, in V3 a, in V3 b, in V3 c, in V3 d, C32 col, F4 left, F4 right, double scale)
        {
            var m = _m.Part(mat); V3 up = V3.Up, t = V3.Right; bool turn = V3.Dot(V3.Cross(b - a, c - a), up) < 0; bool ice = mat == Mat.Ice; float wa = left.y, wb = right.x;
            F4 A = ice ? new F4(0, wa, left.z, 0) : left, B = ice ? new F4(0, wb, left.z, 0) : left, C = ice ? new F4(wb, 0, left.z, 0) : right, D = ice ? new F4(wa, 0, left.z, 0) : right;
            int i0 = MeshSet.V(m, a, up, t, -1f, a.x * scale, a.z * scale, A, col), i1 = MeshSet.V(m, b, up, t, -1f, b.x * scale, b.z * scale, B, col), i2 = MeshSet.V(m, c, up, t, -1f, c.x * scale, c.z * scale, C, col), i3 = MeshSet.V(m, d, up, t, -1f, d.x * scale, d.z * scale, D, col);
            if (turn) { MeshSet.T(m, i0, i2, i1); MeshSet.T(m, i0, i3, i2); } else { MeshSet.T(m, i0, i1, i2); MeshSet.T(m, i0, i2, i3); }
        }
    }
}
