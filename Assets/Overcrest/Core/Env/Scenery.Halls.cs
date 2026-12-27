using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    /// <summary>Parts of buildings that cars drive over, through and around: skylights, columns, lamps under a ceiling, walls of glass.</summary>
    public sealed partial class Scenery
    {
        /// <summary>A round column from the ground up to a height above zero, with a padded foot. Belongs under a deck.</summary>
        public void Column(double x, double z, double top, double radius = 1.1)
        {
            V3 p = On(x, z); var o = new Pose(p, Qd.Identity); double h = top - p.y; _m.At(p); _m.Lathe(Mat.PanelLight, o, new[] { radius, -0.6, radius, h - 1.6, radius * 1.9, h }, 20, Kit.W); _m.Lathe(Mat.PanelAccent, o, new[] { radius + 0.18, -0.2, radius + 0.18, 1.3, radius, 1.42 }, 20, Kit.W);
            _m.Lathe(Mat.LightAccent, o, new[] { radius + 0.02, h - 1.9, radius + 0.06, h - 1.88, radius + 0.06, h - 1.72, radius + 0.02, h - 1.7 }, 20, Kit.W); Drum(p, radius + 0.18, 1, Math.Min(h, 6)); Around(x, z, radius + 0.2);
        }

        /// <summary>A glass roof light standing up from a terrace, lit from inside: something to steer around on top of a building.</summary>
        public void Skylight(double x, double z, double width, double depth, double height = 2.6, double yaw = 0)
        {
            V3 p = On(x, z); var q = Qd.AxisAngle(V3.Up, yaw * DM.DEG); V3 r = q * new V3(1, 0, 0), f = q * new V3(0, 0, 1); double w = width * 0.5, d = depth * 0.5, foot = 1.0, low = 0; _m.At(p);
            foreach (int a in new[] { -1, 1 }) foreach (int b in new[] { -1, 1 }) { V3 c = p + r * (w * a) + f * (d * b); low = Math.Min(low, LandAt(c.x, c.z) - p.y); }
            p += V3.Up * low; height -= low; foot -= low * 0.5; Kit.Prism(_m, Mat.PanelLight, new Pose(p - V3.Up * 0.3, q), w, d, w, d, foot + 0.3, 0.1, new C32(255, 255, 255, 255)); Kit.Prism(_m, Mat.LightAccent, new Pose(p + V3.Up * (foot - 0.34), q), w + 0.03, d + 0.03, w + 0.03, d + 0.03, 0.14, 0.01, new C32(255, 255, 255, 255));
            // a hipped roof of glass over a bright floor, with a rib every two metres
            bool along = depth >= width; double half = Math.Min(w, d), run = Math.Max(w, d) - half; V3 u = along ? f : r, v = along ? r : f, e = p + V3.Up * foot, top = p + V3.Up * height; half -= 0.25;
            V3 A = e - u * (run + half) - v * half, B = e + u * (run + half) - v * half, C = e + u * (run + half) + v * half, D = e - u * (run + half) + v * half, R0 = top - u * run, R1 = top + u * run; var white = new C32(255, 255, 255, 255);
            Facing(Mat.LightWhite, A + V3.Up * 0.05, B + V3.Up * 0.05, C + V3.Up * 0.05, D + V3.Up * 0.05, V3.Up, new C32(120, 120, 120, 255)); Facing(Mat.Glass, A, B, R1, R0, -v + V3.Up, white); Facing(Mat.Glass, C, D, R0, R1, v + V3.Up, white); Facing(Mat.Glass, D, A, R0, R0, -u + V3.Up, white); Facing(Mat.Glass, B, C, R1, R1, u + V3.Up, white);
            void Rib(V3 a, V3 b, double t) { V3 dir = (b - a).Normalized, side = V3.Cross(V3.Up, dir).Normalized * t, up = V3.Cross(dir, side).Normalized * t; Facing(Mat.PanelLight, a - side + up, b - side + up, b + side + up, a + side + up, up, white); Facing(Mat.PanelLight, a - side - up, b - side - up, b - side + up, a - side + up, -side, white); Facing(Mat.PanelLight, a + side - up, b + side - up, b + side + up, a + side + up, side, white); }
            int n = Math.Max(1, (int)Math.Round(run)); for (int i = 0; i <= n; i++) { V3 c = u * (run * (2.0 * i / n - 1)); Rib(e + c - v * half, top + c, 0.07); Rib(e + c + v * half, top + c, 0.07); } Rib(R0, R1, 0.11); foreach (var (a, b) in new[] { (A, R0), (D, R0), (B, R1), (C, R1) }) Rib(a, b, 0.10);
            Solid(new Pose(p + V3.Up * (height * 0.5), q), new V3(w, height * 0.5, d)); int m = Math.Max(1, (int)Math.Ceiling(Math.Max(width, depth) / Math.Min(width, depth) - 0.2)); for (int i = 0; i < m; i++) { V3 c = p + u * (Math.Max(width, depth) * ((i + 0.5) / m - 0.5)); Around(c.x, c.z, Math.Min(width, depth) * 0.62); }
        }

        /// <summary>
        /// Water that runs over an edge from x0, z0 to x1, z1, to the right as seen on the way there. It leaves the edge at a speed in m/s,
        /// falls, and runs on over whatever ground lies below, down to a height above zero, where it lies as foam on the pool. Cars drive
        /// through it.
        /// </summary>
        public void Fall(double x0, double z0, double x1, double z1, double top, double bottom, double push = 3.2, bool pool = true)
        {
            V3 a = new V3(x0, top, z0), along = new V3(x1 - x0, 0, z1 - z0); double len = along.Length; along *= 1 / len; V3 to = new V3(along.z, 0, -along.x); int cols = Math.Max(3, (int)Math.Ceiling(len / 3.2)); var ways = new List<(double d, double y, double s)>[cols + 1]; double longest = 0, foot = 0;
            for (int i = 0; i <= cols; i++)
            {
                V3 back = a + along * (i / (double)cols * len) - to * 0.8; double u = i / (double)cols, d = 0, y = LandAt(back.x, back.z), s = 0, down = 0; if (Math.Abs(y - top) > 2.5) y = top; double wild = Noise.Fbm((x0 + along.x * u * len + 300) / 6, (z0 + along.z * u * len) / 6, 2, _seed), v = push * (1 + 0.35 * wild); var way = ways[i] = new List<(double, double, double)> { (-1.7, y + 0.06, 0), (-0.1, y + 0.06, 1.6) }; V3 o = a + along * (u * len); s = 1.6;
                for (int k = 0; k < 500 && y > bottom + 0.06; k++)
                {
                    const double dt = 0.03; double d2 = d + v * dt, y2; down -= 24.8 * dt; y2 = y + down * dt; V3 q = o + to * d2; double floor = LandAt(q.x, q.z) + 0.16; if (floor > y + 0.5 && d > 3) break;
                    if (y2 < floor) { y2 = floor; down = (floor - y) / dt; v = Math.Min(v + 0.12, 6); } if (y2 < bottom + 0.06) y2 = bottom + 0.06; s += Math.Sqrt(DM.Sq(d2 - d) + DM.Sq(y2 - y)); d = d2; y = y2; way.Add((d, y, s));
                }
                longest = Math.Max(longest, s); foot += d / (cols + 1);
            }
            int rows = (int)DM.Clamp(longest / 1.8, 12, 44); _m.At(a + along * (len * 0.5)); var m = _m.Part(Mat.Fall); int first = m.Pos.Count;
            for (int j = 0; j <= rows; j++) for (int i = 0; i <= cols; i++)
            {
                var way = ways[i]; double u = i / (double)cols, t = Math.Max(0, (j - 1) / (double)(rows - 1)), end = way[way.Count - 1].s, s = j == 0 ? 0 : 1.6 + (end - 1.6) * t; int k = 1; while (k < way.Count - 1 && way[k].s < s) k++; var p0 = way[k - 1]; var p1 = way[k]; double w = p1.s > p0.s ? DM.Clamp01((s - p0.s) / (p1.s - p0.s)) : 0, dd = p1.d - p0.d, dy = p1.y - p0.y;
                V3 p = a + along * (u * len) + to * DM.Lerp(p0.d, p1.d, w); p.y = DM.Lerp(p0.y, p1.y, w); MeshSet.V(m, p, (to * -dy + V3.Up * dd).Normalized, along, 1, u * len, s, new F4((float)t, (float)u, 0, 0), Kit.W);
            }
            void Net(int start, int n) { for (int j = 0; j < n; j++) for (int i = 0; i < cols; i++) { int q = start + j * (cols + 1) + i; MeshSet.T(m, q, q + cols + 1, q + cols + 2); MeshSet.T(m, q, q + cols + 2, q + 1); } }
            Net(first, rows); if (!pool) return;
            foreach (int side in new[] { 1, -1 })
            {
                int start = m.Pos.Count; const int R = 4; double wide = side > 0 ? 9 : 3.5;
                for (int j = 0; j <= R; j++) for (int i = 0; i <= cols; i++) { double u = i / (double)cols, s = j / (double)R; V3 p = a + along * ((u - 0.5) * (len + 5 * s) + len * 0.5) + to * (foot + side * wide * s); p.y = bottom + 0.05; MeshSet.V(m, p, V3.Up, along, 1, u * len, wide * s, new F4((float)s, (float)u, 1, 0), Kit.W); }
                Net(start, R);
            }
        }

        /// <summary>A raised basin full of water, its rim at a height above zero.</summary>
        public void Tank(double x, double z, double width, double depth, double y, double rim, double yaw = 0)
        {
            var q = Qd.AxisAngle(V3.Up, yaw * DM.DEG); V3 p = new V3(x, y, z), r = q * new V3(1, 0, 0), f = q * new V3(0, 0, 1); double w = width * 0.5, d = depth * 0.5; _m.At(p);
            foreach (int s in new[] { -1, 1 }) { Kit.Prism(_m, Mat.PanelLight, new Pose(p + r * (s * (w - 0.4)), q), 0.4, d, 0.4, d, rim, 0.06, Kit.W); Kit.Prism(_m, Mat.PanelLight, new Pose(p + f * (s * (d - 0.4)), q), w - 0.8, 0.4, w - 0.8, 0.4, rim, 0.06, Kit.W); Kit.Prism(_m, Mat.LightAccent, new Pose(p + r * (s * (w - 0.4)) + V3.Up * 0.25, q), 0.42, d + 0.02, 0.42, d + 0.02, 0.12, 0.01, Kit.W); Kit.Prism(_m, Mat.LightAccent, new Pose(p + f * (s * (d - 0.4)) + V3.Up * 0.25, q), w + 0.02, 0.42, w + 0.02, 0.42, 0.12, 0.01, Kit.W); }
            var m = _m.Part(Mat.Pool); V3 c = p + V3.Up * (rim - 0.16); int i0 = m.Pos.Count; foreach (var (a, b) in new[] { (-1, -1), (-1, 1), (1, 1), (1, -1) }) { V3 v = c + r * (a * (w - 0.7)) + f * (b * (d - 0.7)); MeshSet.V(m, v, V3.Up, V3.Right, -1, v.x, v.z, new F4((float)Math.Max(0.6, rim), 0, 0, 0), Kit.W); } MeshSet.T(m, i0, i0 + 1, i0 + 2); MeshSet.T(m, i0, i0 + 2, i0 + 3);
            Solid(new Pose(p + V3.Up * (rim * 0.5), q), new V3(w, rim * 0.5, d));
        }

        /// <summary>
        /// Light strips in circles around x, z under a ceiling whose height above zero is a function of the place: arcs of 24 degrees with
        /// gaps between them. Where the ceiling has ended there are no lamps.
        /// </summary>
        public void Halo(double x, double z, double radius, Func<double, double, double> ceiling, Area under, double wide = 0.5, double turn = 0)
        {
            var c = Kit.W; double r0 = radius - wide * 0.5, r1 = radius + wide * 0.5;
            for (int i = 0; i < 12; i++)
            {
                const int N = 4; V3 pa = V3.Zero, pb = V3.Zero;
                for (int j = 0; j <= N; j++)
                {
                    DM.SinCos((turn + i * 30 + j * 24.0 / N) * DM.DEG, out double s, out double k); double mx = x + s * radius, mz = z + k * radius; if (!under.Has(mx, mz)) { pa = pb = V3.Zero; continue; } double y = ceiling(mx, mz) - 0.18; V3 a = new V3(x + s * r0, y, z + k * r0), b = new V3(x + s * r1, y, z + k * r1), up = V3.Up * 0.18;
                    if (j > 0 && pa.LengthSq > 0) { _m.At(a); Facing(Mat.LightWhite, pa, a, b, pb, -V3.Up, c); Facing(Mat.PanelLight, pa, a, a + up, pa + up, new V3(-s, 0, -k), c); Facing(Mat.PanelLight, pb, b, b + up, pb + up, new V3(s, 0, k), c); }
                    pa = a; pb = b;
                }
            }
        }

        /// <summary>Rows of lamps under a ceiling at a height above zero, seen from below.</summary>
        public void Lamps(double x0, double z0, double x1, double z1, double y, int rows, double wide = 0.5)
        {
            bool along = Math.Abs(x1 - x0) > Math.Abs(z1 - z0); _m.At(new V3((x0 + x1) * 0.5, y, (z0 + z1) * 0.5));
            for (int i = 0; i < rows; i++)
            {
                double t = (i + 0.5) / rows; V3 a = along ? new V3(x0, y, z0 + (z1 - z0) * t) : new V3(x0 + (x1 - x0) * t, y, z0), b = along ? new V3(x1, y, a.z) : new V3(a.x, y, z1), s = along ? new V3(0, 0, wide * 0.5) : new V3(wide * 0.5, 0, 0), d = V3.Up * 0.16; var c = new C32(255, 255, 255, 255);
                Facing(Mat.LightWhite, a - s - d, b - s - d, b + s - d, a + s - d, -V3.Up, c); Facing(Mat.PanelLight, a - s, b - s, b - s - d, a - s - d, -s, c); Facing(Mat.PanelLight, a + s, b + s, b + s - d, a + s - d, s, c);
            }
        }
    }
}
