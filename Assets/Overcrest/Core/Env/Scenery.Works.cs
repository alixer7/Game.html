using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    /// <summary>Kinds of trees a designer can plant.</summary>
    public enum Plant : byte { Pine, Cypress, Fir, Palm, Bush }

    /// <summary>
    /// Things that a designer places on open land: trees one by one, rocks, stands, arches, rings, masts, marks of chalk. What can
    /// be hit is solid; nothing moves.
    /// </summary>
    public sealed partial class Scenery
    {
        private V3 On(double x, double z, double up = 0) { return new V3(x, LandAt(x, z) + up, z); }
        private void Around(double x, double z, double r) { _b.Solids.Add(new V3(x, r, z)); }

        // ---------------------------------------------------------------- plants

        public void Plant(Plant kind, double x, double z, double h, bool solid = true)
        {
            V3 p = On(x, z, -0.05); var r = new Rng((int)(x * 73 + z * 179) ^ _seed); double q = 0.8; _m.At(p);
            switch (kind)
            {
                case Core.Plant.Cypress: Plants.Cypress(_m, p, h, r, q); break;
                case Core.Plant.Fir: Plants.Fir(_m, p, h, r, q); break;
                case Core.Plant.Palm: Plants.Palm(_m, p, h, r, q); break;
                case Core.Plant.Bush: Plants.Bush(_m, p, h, r, 0, 0.62); return;
                default: Plants.StonePine(_m, p, h, r, q); break;
            }
            if (!solid) return; double t = kind == Core.Plant.Cypress ? 0.5 : 0.36; _b.Collision.Box(new Pose(p + V3.Up * 2.2, Qd.Identity), new V3(t, 2.6, t), Surf.Barrier); Around(x, z, t);
        }

        /// <summary>A group of trees inside an area, about so many metres apart.</summary>
        public void Grove(Plant kind, Area a, double gap, double h0, double h1)
        {
            double x0 = 1e9, z0 = 1e9, x1 = -1e9, z1 = -1e9; foreach (var p in a.Parts) { x0 = Math.Min(x0, p.X0); z0 = Math.Min(z0, p.Z0); x1 = Math.Max(x1, p.X1); z1 = Math.Max(z1, p.Z1); }
            var r = new Rng(_seed * 53 + (int)(x0 * 3 + z0 * 7)); for (double z = z0; z < z1; z += gap) for (double x = x0; x < x1; x += gap) { double px = x + r.Next() * gap * 0.8, pz = z + r.Next() * gap * 0.8, h = r.Range(h0, h1); if (a.Outside(px, pz) <= 0) Plant(kind, px, pz, h); }
        }

        /// <summary>Trees in a row.</summary>
        public void Alley(Plant kind, double x0, double z0, double x1, double z1, double gap, double h)
        {
            double l = Math.Sqrt(DM.Sq(x1 - x0) + DM.Sq(z1 - z0)); int n = Math.Max(1, (int)Math.Round(l / gap)); for (int i = 0; i <= n; i++) Plant(kind, DM.Lerp(x0, x1, i / (double)n), DM.Lerp(z0, z1, i / (double)n), h * (0.92 + 0.16 * ((i * 7 + 3) % 5) / 4.0));
        }

        /// <summary>A rock on the land. Solid up to its height.</summary>
        public void Rock(double x, double z, double size, double height, double yaw = 0)
        {
            V3 p = On(x, z); _m.At(p); int seed = (int)(x * 31 + z * 17) ^ _seed; Kit.Rock(_m, p, new V3(size, height * 0.9, size * 0.82), seed, Kit.W, Mat.Terrain, 11, 0.25, 16);
            const int N = 10; double r = size * 0.80; for (int i = 0; i < N; i++) { DM.SinCos(i * DM.TAU / N, out double s0, out double c0); DM.SinCos((i + 1) * DM.TAU / N, out double s1, out double c1); V3 n0 = new V3(c0, 0, s0), n1 = new V3(c1, 0, s1), lo = p - V3.Up * 1.5, hi = p + V3.Up * (height * 0.8); _b.Collision.Quad(lo + n0 * r, hi + n0 * r, hi + n1 * r, lo + n1 * r, Surf.Barrier); _b.Collision.Quad(lo + n1 * r, hi + n1 * r, hi + n0 * r, lo + n0 * r, Surf.Barrier); }
            Around(x, z, size * 0.85);
        }

        // ---------------------------------------------------------------- landmarks

        /// <summary>A great parabola over the track. yaw: the direction one drives through it.</summary>
        public void Arch(double x, double z, double yaw, double span, double height, double thick = 3.2)
        {
            DM.SinCos(yaw * DM.DEG, out double s, out double c); V3 side = new V3(c, 0, -s), f = new V3(s, 0, c), a = On(x - side.x * span * 0.5, z - side.z * span * 0.5), b = On(x + side.x * span * 0.5, z + side.z * span * 0.5); const int N = 28; var p = new V3[N + 1]; var size = new double[(N + 1) * 2];
            for (int i = 0; i <= N; i++) { double t = i / (double)N, q = 2 * t - 1, y = 1 - q * q; p[i] = V3.Lerp(a, b, t) + V3.Up * (height * y - 1.5 * (1 - y)); size[i * 2] = thick * (1.25 - 0.75 * y); size[i * 2 + 1] = thick * (0.95 - 0.55 * y); }
            for (int i = 0; i < N; i += 4) { _m.At(p[i + 2]); var part = new V3[5]; var ps = new double[10]; for (int k = 0; k < 5; k++) { part[k] = p[i + k]; ps[k * 2] = size[(i + k) * 2]; ps[k * 2 + 1] = size[(i + k) * 2 + 1]; } Kit.Loft(_m, Mat.PanelLight, part, f, ps, Kit.W, i == 0 || i == N - 4); }
            for (int i = 0; i < N; i++) for (int e = -1; e <= 1; e += 2) { V3 d = (p[i + 1] - p[i]).Normalized, n = V3.Cross(f, d).Normalized; if (n.y > 0) n = -n; _m.At(p[i]); _m.Beam(Mat.LightAccent, p[i] + n * (size[i * 2 + 1] * 0.5 + 0.02) + f * (e * size[i * 2] * 0.34), p[i + 1] + n * (size[i * 2 + 3] * 0.5 + 0.02) + f * (e * size[i * 2 + 2] * 0.34), f, 0.22, 0.06, Kit.W); }
            foreach (var foot in new[] { a, b }) { Solid(new Pose(foot + V3.Up * 3, Qd.Look(f, V3.Up)), new V3(thick * 0.62, 5, thick * 0.66)); Around(foot.x, foot.z, thick * 0.9); }
        }

        /// <summary>A ring standing upright, driven through. Its lowest part is sunk into the ground.</summary>
        public void Ring(double x, double z, double yaw, double radius, double sink, double thick = 2.2)
        {
            DM.SinCos(yaw * DM.DEG, out double s, out double c); V3 side = new V3(c, 0, -s), f = new V3(s, 0, c), m = On(x, z, radius - sink); const int N = 48, Q = 8; double r1 = thick * 0.5;
            for (int i = 0; i < N; i++)
            {
                double a0 = i * DM.TAU / N, a1 = (i + 1) * DM.TAU / N; DM.SinCos(a0, out double s0, out double c0); DM.SinCos(a1, out double s1, out double c1); V3 o0 = side * s0 + V3.Up * c0, o1 = side * s1 + V3.Up * c1, p0 = m + o0 * radius, p1 = m + o1 * radius; if (Math.Max(p0.y - LandAt(p0.x, p0.z), p1.y - LandAt(p1.x, p1.z)) < -thick) continue; _m.At(p0);
                for (int k = 0; k < Q; k++)
                {
                    DM.SinCos((k + 0.5) * DM.TAU / Q, out double t0, out double g0); DM.SinCos((k + 1.5) * DM.TAU / Q, out double t1, out double g1); double wide = 1.5; V3 A = p0 + o0 * (r1 * g0) + f * (wide * r1 * t0), B = p0 + o0 * (r1 * g1) + f * (wide * r1 * t1), C = p1 + o1 * (r1 * g1) + f * (wide * r1 * t1), D = p1 + o1 * (r1 * g0) + f * (wide * r1 * t0); bool inner = k == 3;
                    Facing(inner ? Mat.LightAccent : Mat.PanelLight, A, B, C, D, o0 * (g0 + g1) + f * (t0 + t1), Kit.W);
                }
            }
            for (int e = -1; e <= 1; e += 2)
            {
                // the feet where the ring enters the ground
                double t = Math.Sqrt(Math.Max(0, radius * radius - DM.Sq(radius - sink))); V3 foot = On(x + side.x * e * (t + 0.4), z + side.z * e * (t + 0.4)); _m.At(foot); Kit.Prism(_m, Mat.PanelDark, new Pose(foot - V3.Up * 1.4, Qd.Look(f, V3.Up)), 2.4, 3.2, 1.9, 2.6, 2.9, 0.35, Kit.W); Solid(new Pose(foot + V3.Up * 2, Qd.Look(f, V3.Up)), new V3(1.9, 3.4, 2.5)); Around(foot.x, foot.z, 2.6);
            }
        }

        /// <summary>A tall slender blade, seen from everywhere on the track.</summary>
        public void Spire(double x, double z, double height, double yaw = 0, double wide = 7)
        {
            V3 p = On(x, z, -1); DM.SinCos(yaw * DM.DEG, out double s, out double c); V3 f = new V3(s, 0, c), side = new V3(c, 0, -s); _m.At(p);
            for (int e = -1; e <= 1; e += 2)
            {
                var line = new V3[7]; var size = new double[14]; for (int k = 0; k < 7; k++) { double t = k / 6.0; line[k] = p + V3.Up * (height * t * (e < 0 ? 1 : 0.8)) + side * (e * wide * (0.34 * (1 - t) * (1 - t) + 0.05)) + f * (e * wide * 0.30 * t * t); size[k * 2] = DM.Lerp(wide * 0.5, 0.35, DM.Pow(t, 0.8)); size[k * 2 + 1] = DM.Lerp(wide * 0.20, 0.2, t); }
                Kit.Loft(_m, Mat.PanelLight, line, f, size, Kit.W); for (int k = 0; k < 6; k++) _m.Beam(Mat.LightAccent, line[k] - side * (e * (size[k * 2 + 1] * 0.5 + 0.03)), line[k + 1] - side * (e * (size[k * 2 + 3] * 0.5 + 0.03)), f, 0.3 * (1 - k / 8.0), 0.06, Kit.W);
            }
            _m.Lathe(Mat.PanelDark, new Pose(p, Qd.Identity), new[] { wide * 0.72, 0, wide * 0.72, 1.5, wide * 0.62, 1.8, 0, 1.8 }, 24, Kit.W); Solid(new Pose(p + V3.Up * 3, Qd.Identity), new V3(wide * 0.5, 4, wide * 0.5)); Around(x, z, wide * 0.72);
        }

        /// <summary>A stand of its own. yaw: where the people look.</summary>
        public void Tribune(double x, double z, double yaw, double length, int rows, bool roof = true)
        {
            V3 p = On(x, z, 0.1); var q = Qd.AxisAngle(V3.Up, yaw * DM.DEG); double depth = rows * 0.95 + 1.2; double low = p.y; V3 r = q.Right, back = -q.Forward; for (int i = -2; i <= 2; i++) for (int k = 0; k < 2; k++) { V3 c = p + r * (length * 0.25 * i) + back * (depth * k); p.y = Math.Max(p.y, LandAt(c.x, c.z) + 0.1); low = Math.Min(low, LandAt(c.x, c.z)); }
            Podium(p + back * (depth * 0.5), q, length * 0.5 + 1.2, depth * 0.5 + 0.6, p.y - low + 1.4); Stand(new Pose(p, q), length, rows, roof); for (int i = -3; i <= 3; i++) { V3 c = p + r * (length * i / 6.0) + back * (depth * 0.5); Around(c.x, c.z, depth * 0.62); }
            Solid(new Pose(p + back * (depth * 0.5) + V3.Up * 1.5, q), new V3(length * 0.5 + 1.2, 2.5, depth * 0.5 + 0.6));
        }

        /// <summary>Masts with banners in a row.</summary>
        public void Flags(double x0, double z0, double x1, double z1, double gap, double h = 8)
        {
            double l = Math.Sqrt(DM.Sq(x1 - x0) + DM.Sq(z1 - z0)); int n = Math.Max(1, (int)Math.Round(l / gap)); V3 t = new V3((x1 - x0) / l, 0, (z1 - z0) / l); for (int i = 0; i <= n; i++) Flag(On(DM.Lerp(x0, x1, i / (double)n), DM.Lerp(z0, z1, i / (double)n), -0.3), t, h, i % 3 == 0 ? Accent2 : i % 3 == 1 ? Accent : Kit.Grey(0.95));
        }

        // ---------------------------------------------------------------- guidance on open land

        /// <summary>A line of chalk that lies on the land.</summary>
        private void Chalk(Mat mat, C32 col, double wide, params double[] xz)
        {
            for (int k = 0; k + 3 < xz.Length; k += 2)
            {
                double dx = xz[k + 2] - xz[k], dz = xz[k + 3] - xz[k + 1], l = Math.Sqrt(dx * dx + dz * dz); if (l < 0.01) continue; int n = Math.Max(1, (int)Math.Ceiling(l / 1.4)), m = Math.Max(1, (int)Math.Ceiling(wide / 1.3)); V3 t = new V3(dx / l, 0, dz / l), s = new V3(t.z, 0, -t.x); _m.At(On(xz[k], xz[k + 1]), true); var p = _m.Part(mat); int first = p.Pos.Count; var no = new F4(0, 0, 0, 0);
                for (int i = 0; i <= n; i++) for (int j = 0; j <= m; j++) { double x = xz[k] + dx * i / n + s.x * wide * (j / (double)m - 0.5), z = xz[k + 1] + dz * i / n + s.z * wide * (j / (double)m - 0.5); MeshSet.V(p, new V3(x, LandAt(x, z) + 0.035, z), LandNormal(x, z), s, 1f, x, z, no, col); }
                for (int i = 0; i < n; i++) for (int j = 0; j < m; j++) { int q = first + i * (m + 1) + j; MeshSet.T(p, q, q + m + 1, q + m + 2); MeshSet.T(p, q, q + m + 2, q + 1); }
            }
        }

        /// <summary>Big arrows of chalk on the ground, one behind the other.</summary>
        public void Arrows(double x, double z, double yaw, int count = 3, double size = 9, double gap = 11)
        {
            DM.SinCos(yaw * DM.DEG, out double s, out double c); for (int i = 0; i < count; i++) { double ax = x + s * gap * i, az = z + c * gap * i; for (int e = -1; e <= 1; e += 2) Chalk(Mat.Fabric, Kit.Grey(1.0), size * 0.2, ax + (c * e - s * 0.9) * size * 0.5, az + (-s * e - c * 0.9) * size * 0.5, ax + s * size * 0.12, az + c * size * 0.12); }
        }

        /// <summary>Tall flags along the outside of the bends of roads that lie on open land. They give way: only what is heavy is solid.</summary>
        private void BendFlags()
        {
            foreach (var r in _d.Roads) foreach (var b in Bends(r))
            {
                if (b.Deg < 28) continue; double step = DM.Clamp(b.Rmin * 0.12, 9, 16), a = b.S0 + (b.S1 - b.S0) * 0.12, z = b.S0 + (b.S1 - b.S0) * 0.88; int i = 0;
                for (double s = a; s <= z; s += step, i++)
                {
                    var sp = r.SpanAt(s, out bool gap); if (gap || sp == null || sp.Body != BodyKind.Land && sp.Body != BodyKind.Trace) continue; var n = r.Sample(s); int side = -b.Side; V3 p = n.Point((side > 0 ? n.WR : -n.WL) + side * 3.4, 0); if (_field.Distance(p.x, p.z, 6) < 2.4) continue; V3 t = new V3(n.T.x, 0, n.T.z).Normalized; Feather(On(p.x, p.z, -0.2), t, 4.6, i % 2 == 0 ? Accent : Kit.Grey(0.95));
                }
            }
        }

        /// <summary>A feather flag: a bent pole with a narrow sail.</summary>
        private void Feather(in V3 foot, in V3 along, double h, C32 col)
        {
            _m.At(foot, true); V3 up = V3.Up; const int N = 5; var pole = new V3[N + 1]; for (int i = 0; i <= N; i++) { double t = i / (double)N; pole[i] = foot + up * (h * (t - 0.10 * t * t * t)) + along * (0.55 * t * t * t); }
            for (int i = 0; i < N; i++) _m.Beam(Mat.PanelLight, pole[i], pole[i + 1], along, 0.07, 0.07, Kit.W); V3 no = V3.Cross(up, along).Normalized;
            for (int i = 1; i < N; i++) { double w0 = Wide(i), w1 = Wide(i + 1); V3 a = pole[i], b = pole[i + 1], c = b + along * w1, d = a + along * w0; Facing(Mat.Fabric, a, b, c, d, no, col); Facing(Mat.Fabric, a, b, c, d, -no, col); }
            double Wide(int i) { double t = i / (double)N; return 0.95 * Math.Sqrt(Math.Max(0, 1 - t * t * 0.72)) * (i == N ? 0.25 : 1); }
        }
    }
}
