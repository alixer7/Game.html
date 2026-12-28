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
        private double _above = double.NaN;

        /// <summary>Everything placed within stands on the plate at about this height instead of the ground below it.</summary>
        public void Above(double y, Action place) { _above = y; place(); _above = double.NaN; }
        private void Around(double x, double z, double r) { _b.Solids.Add(new V3(x, r, z)); _b.SolidFeet.Add(LandAt(x, z)); }

        /// <summary>A place seen from a road: metres behind one of its marks and metres to the right of its middle.</summary>
        public void By(Road r, string mark, double ahead, double right, Action<double, double, double> put) { var n = r.Sample(r.MarkS(mark) + ahead); V3 p = n.Point(right, 0); put(p.x, p.z, DM.Atan2(n.T.x, n.T.z) * DM.RAD2DEG); }

        /// <summary>Is there a gap of so many metres between a place and the paving of every road?</summary>
        public bool Clear(double x, double z, double gap)
        {
            foreach (var road in _d.Roads) for (int k = 0; k < road.Spans.Count; k++) { var sp = road.Spans[k]; for (int i = sp.I0; i <= sp.I1; i++) { var n = road.Nodes[i]; double dx = x - n.P.x, dz = z - n.P.z, side = dx * n.R.x + dz * n.R.z, along = dx * n.T.x + dz * n.T.z; if (Math.Abs(along) < gap + 2 && side > -n.WL - gap && side < n.WR + gap) return false; } }
            return true;
        }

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
            var r = new Rng(_seed * 53 + (int)(x0 * 3 + z0 * 7)); for (double z = z0; z < z1; z += gap) for (double x = x0; x < x1; x += gap) { double px = x + r.Next() * gap * 0.8, pz = z + r.Next() * gap * 0.8, h = r.Range(h0, h1); if (a.Outside(px, pz) <= 0 && Clear(px, pz, kind == Core.Plant.Bush ? 1.5 : 4)) Plant(kind, px, pz, h); }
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

        /// <summary>A block of sawn stone. up: how far its foot lies above the land, for stacks.</summary>
        public void Stone(double x, double z, double width, double depth, double height, double yaw = 0, double up = 0)
        {
            V3 p = On(x, z, up - (up > 0 ? 0 : 0.6)); if (up <= 0) height += 0.6; var q = Qd.AxisAngle(V3.Up, yaw * DM.DEG); _m.At(p); Kit.Prism(_m, Mat.Terrain, new Pose(p, q), width * 0.5, depth * 0.5, width * 0.5, depth * 0.5, height, 0.12, new C32(0, 0, 255, 0)); Solid(new Pose(p + V3.Up * (height * 0.5), q), new V3(width * 0.5, height * 0.5, depth * 0.5));
            if (up <= 0) { int n = Math.Max(1, (int)Math.Ceiling(Math.Max(width, depth) / Math.Min(width, depth) - 0.2)); for (int i = 0; i < n; i++) { double t = (i + 0.5) / n - 0.5; V3 c = p + q * new V3(width >= depth ? width * t : 0, 0, width >= depth ? 0 : depth * t); Around(c.x, c.z, Math.Min(width, depth) * 0.62); } }
        }

        /// <summary>A round planter with trees or bushes in it: something to steer around.</summary>
        public void Planter(double x, double z, double radius, Plant kind = Core.Plant.Cypress, double h = 8)
        {
            V3 p = On(x, z); var o = new Pose(p, Qd.Identity); double k = radius; const int N = 32; _m.At(p); _m.Lathe(Mat.PanelLight, o, new[] { k, -0.8, k, 0.35, k + 0.25, 0.45, k + 0.25, 1.05, k - 0.35, 1.05, k - 0.35, 0.8 }, N, Kit.W); _m.Lathe(Mat.LightAccent, o, new[] { k + 0.02, 0.24, k + 0.05, 0.26, k + 0.05, 0.36, k + 0.02, 0.38 }, N, Kit.W); _m.Lathe(Mat.Lawn, o, new[] { k - 0.35, 0.8, k * 0.5, 0.98, 0, 1.1 }, N, new C32(60, 120, 0, 255));
            var r = new Rng((int)(x * 71 + z * 173) ^ _seed); V3 up = p + V3.Up * 0.9; int n = k > 3.4 ? 5 : 1; for (int i = 0; i < n; i++) { DM.SinCos(i * DM.TAU / n + 0.4, out double sn, out double cs); V3 q = n == 1 ? up : up + new V3(cs, 0, sn) * (k * 0.5); if (kind == Core.Plant.Palm) Plants.Palm(_m, q, h, r, 0.8); else if (kind == Core.Plant.Pine) Plants.StonePine(_m, q, h, r, 0.8); else if (kind == Core.Plant.Fir) Plants.Fir(_m, q, h, r, 0.8); else Plants.Cypress(_m, q, h, r, 0.8); }
            for (int i = 0; i < 6; i++) { DM.SinCos(i * DM.TAU / 6, out double sn, out double cs); Plants.Bush(_m, up + new V3(cs, -0.1, sn) * (k * 0.72), 0.9, r, 0, 0.6, 3); } Drum(p, k + 0.2, 1.0, n == 1 ? 4 : 2.4); Around(x, z, k + 0.3);
        }

        /// <summary>Upright round wall that cars bounce off.</summary>
        private void Drum(in V3 p, double r, double down, double up) { const int N = 16; for (int i = 0; i < N; i++) { DM.SinCos(i * DM.TAU / N, out double s0, out double c0); DM.SinCos((i + 1) * DM.TAU / N, out double s1, out double c1); V3 a = p + new V3(c0 * r, -down, s0 * r), b = p + new V3(c1 * r, -down, s1 * r), h = V3.Up * (down + up); _b.Collision.Quad(a, a + h, b + h, b, Surf.Barrier); _b.Collision.Quad(b, b + h, a + h, a, Surf.Barrier); } }

        /// <summary>A wall of rough stones laid without mortar, as it keeps cattle on mountain pastures.</summary>
        public void Dyke(double x0, double z0, double x1, double z1, double h = 1.25, double wide = 1.2)
        {
            double l = Math.Sqrt(DM.Sq(x1 - x0) + DM.Sq(z1 - z0)); int n = Math.Max(1, (int)Math.Round(l / 1.35)); double yaw = DM.Atan2(x1 - x0, z1 - z0); var r = new Rng((int)(x0 * 71 + z0 * 173) ^ _seed); var stone = new C32(0, 0, 255, 0);
            for (int i = 0; i < n; i++)
            {
                double t = (i + 0.5) / n, x = DM.Lerp(x0, x1, t), z = DM.Lerp(z0, z1, t), w = wide * r.Range(0.42, 0.58), d = l / n * r.Range(0.47, 0.58), up = h * r.Range(0.78, 1.08); V3 p = On(x, z, -0.5); _m.At(p);
                Kit.Prism(_m, Mat.Terrain, new Pose(p, Qd.AxisAngle(V3.Up, yaw + r.Range(-0.09, 0.09))), w, d, w * 0.86, d * r.Range(0.84, 0.97), up + 0.5, 0.14, stone);
            }
            int m = Math.Max(1, (int)Math.Round(l / 5)); var q = Qd.AxisAngle(V3.Up, yaw); for (int i = 0; i < m; i++) { double t = (i + 0.5) / m, x = DM.Lerp(x0, x1, t), z = DM.Lerp(z0, z1, t); Solid(new Pose(On(x, z, h * 0.5), q), new V3(wide * 0.5, h * 0.5 + 0.5, l / m * 0.5)); Around(x, z, wide * 0.6 + l / m * 0.4); }
        }

        /// <summary>A trimmed hedge from one point to another.</summary>
        public void Hedge(double x0, double z0, double x1, double z1, double h = 1.6, double wide = 1.6)
        {
            double l = Math.Sqrt(DM.Sq(x1 - x0) + DM.Sq(z1 - z0)); int n = Math.Max(1, (int)Math.Round(l / 5)); double yaw = DM.Atan2(x1 - x0, z1 - z0); var q = Qd.AxisAngle(V3.Up, yaw); C32 col = new C32(0, 0, 0, 255);
            for (int i = 0; i < n; i++) { double t = (i + 0.5) / n, x = DM.Lerp(x0, x1, t), z = DM.Lerp(z0, z1, t); V3 p = On(x, z, -0.5); _m.At(p); Kit.Prism(_m, Mat.Lawn, new Pose(p, q), wide * 0.5, l / n * 0.5 + 0.02, wide * 0.44, l / n * 0.5 + 0.02, h + 0.5, 0.05, col); Solid(new Pose(p + V3.Up * (h * 0.5), q), new V3(wide * 0.5, h * 0.5 + 0.5, l / n * 0.5)); Around(x, z, wide * 0.6 + l / n * 0.4); }
        }

        /// <summary>A row of arches that carries water. height: from the ground to the channel on top.</summary>
        public void Aqueduct(double x0, double z0, double x1, double z1, int arches, double height, double thick = 3.4)
        {
            V3 a = On(x0, z0), b = On(x1, z1), d = new V3(x1 - x0, 0, z1 - z0); double l = d.Length, top = Math.Max(a.y, b.y) + height, bay = l / arches; d = d / l; V3 o = V3.Cross(V3.Up, d); double pier = bay * 0.13, r = (bay - pier * 2) * 0.5; var q = Qd.Look(d, V3.Up);
            for (int i = 0; i <= arches; i++) { double at = i * bay; V3 p = a + d * at; p.y = LandAt(p.x, p.z); double w = i == 0 || i == arches ? pier * 1.3 : pier; _m.At(p); Kit.Prism(_m, Mat.PanelLight, new Pose(p - V3.Up, q), thick * 0.62, w * 1.15, thick * 0.5, w, top - r - 1.2 - p.y + 1, 0.15, Kit.W); Solid(new Pose(p + V3.Up * 4, q), new V3(thick * 0.6, 5, w * 1.1)); Around(p.x, p.z, Math.Max(thick * 0.6, w)); }
            for (int i = 0; i < arches; i++)
            {
                const int N = 10; V3 c = a + d * ((i + 0.5) * bay); c.y = top - 1.2 - r; _m.At(c);
                for (int k = 0; k < N; k++)
                {
                    DM.SinCos(DM.PI * k / N, out double s0, out double c0); DM.SinCos(DM.PI * (k + 1) / N, out double s1, out double c1); V3 p0 = c - d * (c0 * r) + V3.Up * (s0 * r), p1 = c - d * (c1 * r) + V3.Up * (s1 * r), t0 = p0, t1 = p1; t0.y = t1.y = top; V3 h = o * (thick * 0.5);
                    Facing(Mat.PanelLight, p0 - h, p1 - h, p1 + h, p0 + h, (c - p0) + (c - p1), Kit.Grey(0.9)); Facing(Mat.PanelLight, p0 + h, t0 + h, t1 + h, p1 + h, o, Kit.W); Facing(Mat.PanelLight, p0 - h, t0 - h, t1 - h, p1 - h, -o, Kit.W);
                }
                for (int e = -1; e <= 1; e += 2) { V3 s0 = a + d * (i * bay) + o * (e * thick * 0.5), s1 = s0 + d * bay, w0 = a + d * (i * bay - pier) + o * (e * thick * 0.5); s0.y = s1.y = top; _m.Beam(Mat.PanelLight, s0 + V3.Up * 0.5, s1 + V3.Up * 0.5, V3.Up, 0.7, 1.0, Kit.W); _m.Beam(Mat.LightAccent, s0 + o * (e * 0.36) + V3.Up * 0.3, s1 + o * (e * 0.36) + V3.Up * 0.3, V3.Up, 0.05, 0.16, Kit.W); }
                V3 u0 = a + d * (i * bay), u1 = u0 + d * bay; u0.y = u1.y = top + 0.6; V3 w1 = o * (thick * 0.42); Facing(Mat.PanelLight, u0 - w1, u1 - w1, u1 + w1, u0 + w1, V3.Up, Kit.Grey(0.8));
            }
            // masonry above the piers between the arches
            for (int i = 0; i <= arches; i++) { V3 p = a + d * (i * bay); _m.At(p); double y0 = top - r - 1.2; p.y = (y0 + top) * 0.5; _m.Box(Mat.PanelLight, new Pose(p, q), new V3(thick * 0.5, (top - y0) * 0.5, pier), Kit.W, false); }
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

        /// <summary>A sewing needle that stands with its eye round the road. wide: clear width of the eye at the ground; yaw: direction of the road through it.</summary>
        public void Eye(double x, double z, double yaw, double wide, double height)
        {
            V3 p = On(x, z); DM.SinCos(yaw * DM.DEG, out double s, out double c); V3 f = new V3(s, 0, c), side = new V3(c, 0, -s); double oval = wide * 1.05, w = wide * 0.5; const int N = 16; _m.At(p + V3.Up * (height * 0.35));
            for (int e = -1; e <= 1; e += 2)
            {
                // from the foot along the oval of the eye, then up the shaft where both halves are one
                var line = new V3[N + 1]; var size = new double[(N + 1) * 2];
                for (int k = 0; k <= N; k++)
                {
                    double t = k / (double)N, y, o, thick; if (k <= 10) { double a = k / 10.0; DM.SinCos(-0.42 + a * (DM.HALF_PI + 0.42), out double sa, out double ca); y = oval * (0.36 + 0.64 * sa); o = (w + 1.1) * ca / 0.913 * DM.Lerp(1, 0.95, a) + 0.55 * a; thick = DM.Lerp(2.2, 2.6, a); if (k == 0) y = -2; } else { double a = (k - 10) / 6.0; y = DM.Lerp(oval, height, a); o = DM.Lerp(0.55, 0.05, a); thick = DM.Lerp(2.6, 0.24, a); }
                    line[k] = p + V3.Up * y + side * (e * o); size[k * 2] = DM.Lerp(3.0, 0.24, DM.Pow(t, 1.6)); size[k * 2 + 1] = thick;
                }
                Kit.Loft(_m, Mat.PanelLight, line, f, size, Kit.W); for (int k = 0; k < 10; k++) { V3 a = line[k] - side * (e * (size[k * 2 + 1] * 0.5 + 0.02)), b = line[k + 1] - side * (e * (size[k * 2 + 3] * 0.5 + 0.02)); if (k == 9) break; _m.Beam(Mat.LightAccent, a, b, f, 0.34, 0.07, Kit.W); }
                V3 foot = p + side * (e * (w + 1.1)); _m.Beam(Mat.PanelDark, foot - f * 2.4, foot + f * 2.4, V3.Up, 3.4, 1.6, Kit.W, 0.2); Solid(new Pose(foot + V3.Up * 3, Qd.Look(f, V3.Up)), new V3(1.2, 5, 1.7)); Around(foot.x, foot.z, 2.6);
            }
        }

        /// <summary>A thread as thick as an arm that sags from point to point: x, height above sea level, z, and again. Smooth all the way.</summary>
        public void Thread(double thick, params double[] xyz)
        {
            int n = xyz.Length / 3; V3 P(int i) { i = Math.Max(0, Math.Min(n - 1, i)); return new V3(xyz[i * 3], xyz[i * 3 + 1], xyz[i * 3 + 2]); }
            for (int i = 0; i + 1 < n; i++)
            {
                V3 a = P(i - 1), b = P(i), c = P(i + 1), d = P(i + 2); int m = Math.Max(4, (int)((c - b).Length / 6)); V3 last = b; _m.At((b + c) * 0.5);
                for (int k = 1; k <= m; k++) { double t = k / (double)m; V3 q = (b * 2 + (c - a) * t + (a * 2 - b * 5 + c * 4 - d) * (t * t) + (b * 3 - a - c * 3 + d) * (t * t * t)) * 0.5; _m.Tube(Mat.PanelAccent, last, q, thick, thick, 7, Kit.W); last = q; }
            }
        }

        /// <summary>One stitch: a glowing thread that comes out of the ground, spans what lies between, and goes back into it.</summary>
        public void Stitch(double x0, double z0, double x1, double z1, double height, double thick = 0.34)
        {
            V3 a = On(x0, z0, -1), b = On(x1, z1, -1), last = a; const int N = 14; _m.At((a + b) * 0.5);
            for (int i = 1; i <= N; i++) { double t = i / (double)N, u = 2 * t - 1, k = 1 - u * u * u * u; V3 q = V3.Lerp(a, b, DM.Lerp(t, DM.Smooth(t), 0.35)); q.y = DM.Lerp(a.y, b.y, t) + height * k; _m.Tube(Mat.LightAccent, last, q, thick, thick, 7, Kit.W); last = q; }
            foreach (V3 p in new[] { a, b }) { V3 g = p + V3.Up; _m.At(g); _m.Lathe(Mat.PanelDark, new Pose(g, Qd.Identity), new[] { 1.1, -0.5, 1.1, 0.3, 0.8, 0.6, 0, 0.6 }, 14, Kit.W); Drum(g, 0.9, 1, 4); Around(g.x, g.z, 1.4); }
        }

        /// <summary>A reel wound with thread, big as a house.</summary>
        public void Reel(double x, double z, double radius, double height)
        {
            V3 p = On(x, z); var o = new Pose(p, Qd.Identity); double r = radius, h = height, rim = h * 0.09; _m.At(p + V3.Up * (h * 0.5));
            _m.Lathe(Mat.PanelLight, o, new[] { r * 0.99, -2, r * 0.99, 0.1, r, 0.3, r, rim, r * 0.97, rim + 0.2, r * 0.5, rim + 0.2 }, 32, Kit.W); _m.Lathe(Mat.PanelLight, o, new[] { r * 0.5, h - rim - 0.2, r * 0.97, h - rim - 0.2, r, h - rim, r, h - 0.3, r * 0.97, h, r * 0.42, h, r * 0.38, h - 0.9, 0, h - 0.9 }, 32, Kit.W);
            _m.Lathe(Mat.LightAccent, o, new[] { r + 0.02, rim - 0.5, r + 0.07, rim - 0.45, r + 0.07, rim - 0.25, r + 0.02, rim - 0.2 }, 32, Kit.W); int turns = Math.Max(6, (int)((h - 2 * rim) / 1.1)); var w = new double[(turns * 4 + 1) * 2]; double y0 = rim + 0.2, y1 = h - rim - 0.2;
            for (int i = 0; i <= turns * 4; i++) { double t = i / (turns * 4.0); w[i * 2] = r * (0.80 + 0.06 * (1 - DM.Sq(2 * t - 1))) + 0.26 * Math.Abs(DM.Sin(t * turns * DM.PI)); w[i * 2 + 1] = DM.Lerp(y0, y1, t); }
            _m.Lathe(Mat.PanelAccent, o, w, 32, Kit.W); Drum(p, r, 4, 12); Around(x, z, r + 0.5);
        }

        /// <summary>A button that stands on its edge, with its face towards yaw. The ground holds a sixth of it.</summary>
        public void Button(double x, double z, double yaw, double radius)
        {
            V3 p = On(x, z); double r = radius; var q = Qd.AxisAngle(V3.Up, yaw * DM.DEG); V3 f = q.Forward, side = q.Right, m = p + V3.Up * (r * 0.7); _m.At(m); var face = new Pose(m, Qd.Look(V3.Up, f)); double d = r * 0.13;
            var shape = new[] { r * 0.70, d * 0.55, r * 0.76, d * 0.62, r * 0.84, d, r * 0.93, d * 0.98, r * 0.99, d * 0.5, r, 0, r * 0.99, -d * 0.5, r * 0.93, -d * 0.98, r * 0.84, -d, r * 0.76, -d * 0.62, r * 0.70, -d * 0.55 };
            var turned = new double[shape.Length]; for (int i = 0; i < shape.Length; i += 2) { turned[i] = shape[shape.Length - 2 - i]; turned[i + 1] = shape[shape.Length - 1 - i]; }
            _m.Lathe(Mat.PanelAccent, face, turned, 40, Kit.W); foreach (int e in new[] { -1, 1 })
            {
                V3 c = m + f * (e * d * 0.55), n = f * e; _m.Disc(Mat.PanelLight, c, n, r * 0.705, 40, Kit.W);
                for (int i = 0; i < 4; i++) { V3 h = c + side * ((i & 1) == 0 ? r * 0.24 : -r * 0.24) + V3.Up * (i < 2 ? r * 0.24 : -r * 0.24) + n * 0.04; _m.Disc(Mat.PanelDark, h, n, r * 0.13, 20, Kit.W); }
                for (int i = -1; i <= 1; i += 2) { V3 a = c + side * (r * 0.24) + V3.Up * (r * 0.24 * i) + n * 0.12, b = c - side * (r * 0.24) - V3.Up * (r * 0.24 * i) + n * 0.12; _m.Beam(Mat.LightAccent, a, b, n, r * 0.06, 0.16, Kit.W); }
            }
            Solid(new Pose(m, q), new V3(r * 0.86, r * 0.9, d)); Around(x, z, r * 0.9);
        }

        /// <summary>A lighthouse in bands of white and the colour of the track, with a gallery below its lantern.</summary>
        public void Lighthouse(double x, double z, double height)
        {
            V3 p = On(x, z); var o = new Pose(p, Qd.Identity); double h = height, k = height / 36; _m.At(p + V3.Up * (h * 0.5)); double R(double t) { return k * (3.7 - 1.5 * t + 0.5 * (1 - t) * (1 - t)); }
            _m.Lathe(Mat.Concrete, o, new[] { 5.6 * k, -2, 5.6 * k, 0.9 * k, 5.3 * k, 1.2 * k, R(0) + 0.3 * k, 1.2 * k }, 20, Kit.W); double y0 = 1.2 * k, y1 = h * 0.78; const int Bands = 7;
            for (int i = 0; i < Bands; i++) { double a = i / (double)Bands, b = (i + 1) / (double)Bands; _m.Lathe((i & 1) == 0 ? Mat.PanelLight : Mat.PanelAccent, o, new[] { R(a), DM.Lerp(y0, y1, a), R(b), DM.Lerp(y0, y1, b) }, 20, Kit.W); }
            double g = y1 + 0.5 * k, r = 3.5 * k; _m.Lathe(Mat.PanelDark, o, new[] { R(1), y1 - 0.9 * k, r, y1, r, g, 1.7 * k, g }, 20, Kit.W); _m.Lathe(Mat.PanelLight, o, new[] { r - 0.05, g + 1.0 * k, r + 0.03, g + 1.0 * k, r + 0.03, g + 1.1 * k, r - 0.05, g + 1.1 * k }, 20, Kit.W);
            for (int i = 0; i < 10; i++) { DM.SinCos(i * DM.TAU / 10, out double s, out double c); V3 q = p + new V3(s * r * 0.99, g, c * r * 0.99); _m.Beam(Mat.PanelLight, q, q + V3.Up * k, new V3(c, 0, -s), 0.09, 0.09, Kit.W); V3 w = p + new V3(s * 1.75 * k, g, c * 1.75 * k); _m.Beam(Mat.PanelDark, w, w + V3.Up * (3.1 * k), new V3(c, 0, -s), 0.12, 0.12, Kit.W); }
            _m.Lathe(Mat.LightWhite, o, new[] { 0.9 * k, g + 0.4 * k, 1.25 * k, g + 1.5 * k, 0.9 * k, g + 2.6 * k }, 14, Kit.W); double top = g + 3.1 * k;
            _m.Lathe(Mat.PanelAccent, o, new[] { 1.6 * k, top - 0.1 * k, 2.3 * k, top, 2.0 * k, top + 0.5 * k, 0.55 * k, top + 1.9 * k, 0.18 * k, top + 2.3 * k, 0.1 * k, Math.Max(h, top + 2.6 * k), 0, h + 0.1 }, 20, Kit.W);
            Drum(p, 5.4 * k, 4, 10); Around(x, z, 5.6 * k);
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

        /// <summary>
        /// The hand of a sundial: legs that rise from the ground, meet above the road and go on as one slender blade. legs: the
        /// directions of the feet seen from the middle; out: how far from it they stand. One drives between them.
        /// </summary>
        public void Needle(double x, double z, double height, double out_, double thick, params double[] legs)
        {
            V3 m = On(x, z); const int N = 16; double join = height * 0.5; _m.At(m);
            foreach (double yaw in legs)
            {
                DM.SinCos(yaw * DM.DEG, out double s, out double c); V3 o = new V3(s, 0, c), side = new V3(c, 0, -s), foot = On(x + o.x * out_, z + o.z * out_, -1.5); var line = new V3[N + 1]; var size = new double[(N + 1) * 2];
                for (int i = 0; i <= N; i++)
                {
                    double t = i / (double)N, r = out_ * DM.Pow(1 - t, 1.35) + thick * 0.18; line[i] = new V3(x + o.x * r, DM.Lerp(foot.y, m.y + join, t), z + o.z * r); size[i * 2] = thick * (1 - 0.42 * t); size[i * 2 + 1] = thick * (0.72 - 0.30 * t);
                }
                for (int i = 0; i < N; i += 4) { var part = new V3[5]; var ps = new double[10]; for (int k = 0; k < 5; k++) { part[k] = line[i + k]; ps[k * 2] = size[(i + k) * 2]; ps[k * 2 + 1] = size[(i + k) * 2 + 1]; } _m.At(line[i + 2]); Kit.Loft(_m, Mat.PanelLight, part, side, ps, Kit.W, i == 0); }
                for (int i = 0; i < N; i++)
                {
                    V3 d = (line[i + 1] - line[i]).Normalized, n = V3.Cross(side, d).Normalized; if (V3.Dot(n, o) > 0) n = -n; _m.At(line[i]); double w0 = size[i * 2 + 1] * 0.5 + 0.03, w1 = size[i * 2 + 3] * 0.5 + 0.03;
                    for (int e = -1; e <= 1; e += 2) _m.Beam(Mat.LightAccent, line[i] + n * w0 + side * (e * size[i * 2] * 0.36), line[i + 1] + n * w1 + side * (e * size[i * 2 + 2] * 0.36), side, 0.22, 0.06, Kit.W);
                    if (i > 7) continue; double mid = (size[i * 2] + size[i * 2 + 2]) * 0.25, deep = (size[i * 2 + 1] + size[i * 2 + 3]) * 0.25; Solid(new Pose((line[i] + line[i + 1]) * 0.5, Qd.Look(d, n)), new V3(mid, deep, (line[i + 1] - line[i]).Length * 0.5 + 0.1));
                }
                Around(foot.x, foot.z, thick * 0.7);
            }
            // the blade
            { DM.SinCos(legs[0] * DM.DEG, out double s, out double c); V3 a = new V3(s, 0, c), q = new V3(c, 0, -s); const int K = 8; var line = new V3[K + 1]; var size = new double[(K + 1) * 2]; for (int i = 0; i <= K; i++) { double t = i / (double)K; line[i] = m + V3.Up * DM.Lerp(join * 0.93, height, t); size[i * 2] = DM.Lerp(thick * 1.05, 0.4, DM.Pow(t, 1.15)); size[i * 2 + 1] = DM.Lerp(thick * 0.75, 0.3, DM.Pow(t, 1.15)); }
              _m.At(line[4]); Kit.Loft(_m, Mat.PanelLight, line, a, size, Kit.W); for (int i = 0; i < K; i++) for (int e = -1; e <= 1; e += 2) _m.Beam(Mat.LightAccent, line[i] + q * (e * (size[i * 2 + 1] * 0.5 + 0.03)), line[i + 1] + q * (e * (size[i * 2 + 3] * 0.5 + 0.03)), a, 0.34 * (1 - i / 11.0), 0.06, Kit.W);
              _m.Lathe(Mat.LightAccent, new Pose(m + V3.Up * (join * 0.985), Qd.Identity), new[] { thick * 0.80, 0, thick * 0.86, 0.1, thick * 0.86, 0.55, thick * 0.80, 0.65 }, 24, Kit.W); }
        }

        /// <summary>
        /// The finish at a place where a gantry would be in the way of others: checks on the ground and a banner on ropes between two
        /// points, up metres above the land at the line.
        /// </summary>
        public void Goal(double x0, double z0, double x1, double z1, double up, double width = 17)
        {
            var gate = _d.Gates.Find(q => q.Kind == GateKind.Finish); var road = gate.Road; Pose g = gate.Pose; double y = g.p.y + up, wl = gate.HalfWidth, wr = gate.HalfWidth; V3 a = new V3(x0, y + 3, z0), b = new V3(x1, y + 3, z1), mid = new V3((x0 + x1) * 0.5, y, (z0 + z1) * 0.5), d = (b - a).Normalized, f = V3.Cross(d, V3.Up).Normalized;
            if (V3.Dot(f, g.q.Forward) < 0) f = -f; _m.At(mid); double h = width / 8.2; Kit.Board(_m, Mat.Screen, new Pose(mid - f * 0.2, Qd.Look(-f, V3.Up)), width, h, Signs.Finish, Lin(0xFFFFFF), 0.35, false, 0.14); Kit.Board(_m, Mat.Screen, new Pose(mid + f * 0.2, Qd.Look(f, V3.Up)), width, h, Signs.Motto, Accent2, 0.35, false, 0.14);
            for (int e = -1; e <= 1; e += 2) for (int k = -1; k <= 1; k += 2) _m.Beam(Mat.Steel, e < 0 ? a : b, mid + d * (e * width * 0.5) + V3.Up * (k * h * 0.45), f, 0.12, 0.12, Kit.W);
            var n = road.Sample(gate.S); wl = n.WL; wr = n.WR; int cols = Math.Max(6, (int)Math.Round((wl + wr - 1.2) / 1.15)); double cw = (wl + wr - 1.2) / cols;
            for (int row = 0; row < 3; row++) for (int c = 0; c < cols; c++) Paint(road, gate.S - 1.7 + row * 1.15, gate.S - 1.7 + (row + 1) * 1.15, -wl + 0.6 + c * cw, -wl + 0.6 + (c + 1) * cw, ((row + c) & 1) == 0 ? Mat.PanelLight : Mat.Rubber, Kit.W);
        }

        /// <summary>A derrick as it lifts blocks out of a quarry: mast, boom, ropes, a stone on the hook. yaw: where the boom points.</summary>
        public void Derrick(double x, double z, double yaw, double h, double reach)
        {
            V3 p = On(x, z); DM.SinCos(yaw * DM.DEG, out double s, out double c); V3 f = new V3(s, 0, c), side = new V3(c, 0, -s), top = p + V3.Up * h, tip = p + f * reach + V3.Up * (h * 0.86), heel = p + V3.Up * 2.2 + f * 0.8; _m.At(p);
            _m.Lathe(Mat.Concrete, new Pose(p, Qd.Identity), new[] { 3.4, -1.0, 3.4, 1.2, 2.8, 1.6, 0, 1.6 }, 20, Kit.W); Kit.Truss(_m, Mat.PanelAccent, p + V3.Up * 1.2, top, f, 1.7, 0.22, Kit.W); Kit.Truss(_m, Mat.PanelAccent, heel, tip, V3.Up, 1.4, 0.18, Kit.W);
            for (int e = -1; e <= 1; e += 2) { _m.Beam(Mat.Steel, top + side * (e * 0.5), tip + side * (e * 0.4), V3.Up, 0.12, 0.12, Kit.W); _m.Beam(Mat.Steel, top, p - f * (h * 0.55) + side * (e * h * 0.42) + V3.Up * 0.4, V3.Up, 0.14, 0.14, Kit.W); }
            V3 hook = tip - V3.Up * (h * 0.38); _m.Beam(Mat.Steel, tip, hook, f, 0.10, 0.10, Kit.W); Kit.Prism(_m, Mat.Terrain, new Pose(hook - V3.Up * 3.4, Qd.AxisAngle(V3.Up, yaw * DM.DEG + 0.5)), 2.2, 1.5, 2.2, 1.5, 2.6, 0.08, new C32(0, 0, 255, 0)); _m.Beam(Mat.Steel, hook, hook - V3.Up * 0.8 + side * 1.6, f, 0.08, 0.08, Kit.W); _m.Beam(Mat.Steel, hook, hook - V3.Up * 0.8 - side * 1.6, f, 0.08, 0.08, Kit.W);
            _m.Box(Mat.LightAccent, new Pose(top + V3.Up * 0.3, Qd.Identity), new V3(0.4, 0.25, 0.4), Kit.W); Solid(new Pose(p + V3.Up * 3, Qd.Identity), new V3(2.4, 4, 2.4)); Around(x, z, 3.4);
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
