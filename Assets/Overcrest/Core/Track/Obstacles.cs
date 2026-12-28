using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    /// <summary>
    /// Something solid that stands on a road, described the way a driver sees it: a strip from one point of the road to
    /// another with a half width. None of them ever moves.
    /// </summary>
    public sealed class Obstacle
    {
        public Road Road;
        public double S0, X0, S1, X1, R;
        /// <summary>Side to pass it on as the design intends: -1 left, 1 right, 0 either.</summary>
        public int Side;
    }

    public sealed partial class TrackBuilder
    {
        public readonly List<Obstacle> Obstacles = new List<Obstacle>();
        private static readonly C32 Pale = C32.From(0.92, 0.93, 0.95, 1);

        /// <summary>
        /// Round pillar. Its padded foot is what the car meets; arrows on it say where to pass. Side: -1 left, 1 right, 0 both.
        /// </summary>
        public void Pillar(Road r, double s, double x, double radius = 0.9, double height = 5, int side = 0)
        {
            Obstacles.Add(new Obstacle { Road = r, S0 = s, X0 = x, S1 = s, X1 = x, R = radius, Side = side });
            Late.Add(() =>
            {
                Pose p = r.At(s, x); double k = radius; Mesh.At(p.p); const int N = 24;
                Mesh.Lathe(Mat.PanelDark, p, new[] { k * 1.02, -0.4, k * 1.02, 0.10, k, 0.16 }, N, MeshSet.White);
                Mesh.Lathe(Mat.PanelAccent, p, new[] { k, 0.16, k, 1.00 }, N, MeshSet.White);
                Mesh.Lathe(Mat.LightAccent, p, new[] { k * 1.015, 1.00, k * 1.03, 1.03, k * 1.03, 1.15, k * 1.015, 1.18 }, N, MeshSet.White);
                Mesh.Lathe(Mat.PanelLight, p, new[] { k * 0.94, 1.18, k * 0.90, height - 0.5, k * 0.96, height - 0.42, k * 0.96, height - 0.10, k * 0.86, height, 0, height }, N, MeshSet.White);
                Mesh.Lathe(Mat.LightAccent, p, new[] { k * 0.965, height - 0.36, k * 0.985, height - 0.34, k * 0.985, height - 0.22, k * 0.965, height - 0.20 }, N, MeshSet.White);
                Round(p, k, -0.4, 1.18, height, Surf.Barrier);
                double w = Math.Max(1.1, k * 1.5); Arrow(new Pose(p.p + p.q.Up * (1.42 + w * 0.5) - p.q.Forward * (k * 0.92 + 0.16), p.q), w, side);
            });
        }

        /// <summary>A giant pin with a glowing head. For the car it is a pillar: its padded foot takes the blow, the arrows on it say where to pass.</summary>
        public void Pin(Road r, double s, double x, double radius = 0.8, double height = 6, int side = 0, bool white = false)
        {
            Obstacles.Add(new Obstacle { Road = r, S0 = s, X0 = x, S1 = s, X1 = x, R = radius, Side = side });
            Late.Add(() => { Pose p = r.At(s, x); PinAt(p, radius, height, white); double w = Math.Max(1.1, radius * 1.5); if (side != 0) Arrow(new Pose(p.p + p.q.Up * 0.62 - p.q.Forward * (radius * 0.92 + 0.16), p.q), w * 0.9, side); });
        }

        internal void PinAt(in Pose p, double k, double height, bool white)
        {
            Mat glow = white ? Mat.LightWhite : Mat.LightAccent; Mesh.At(p.p); const int N = 16; double b = k * 0.95, y = height - b; var ball = new double[18]; for (int i = 0; i <= 8; i++) { DM.SinCos(-DM.HALF_PI + 0.24 + i / 8.0 * (DM.PI - 0.24), out double s, out double c); ball[i * 2] = b * c; ball[i * 2 + 1] = y + b * s; }
            Mesh.Lathe(Mat.PanelDark, p, new[] { k * 1.02, -0.4, k * 1.02, 0.10, k, 0.16 }, N, MeshSet.White); Mesh.Lathe(Mat.PanelAccent, p, new[] { k, 0.16, k, 1.00, k * 0.86, 1.16, 0.3, 1.34 }, N, MeshSet.White);
            Mesh.Lathe(Mat.PanelLight, p, new[] { 0.19, 1.2, 0.17, y }, 10, MeshSet.White); Mesh.Lathe(glow, p, ball, N, MeshSet.White); Round(p, k, -0.4, 1.18, height, Surf.Barrier);
        }

        /// <summary>
        /// Boulder that has come to rest on the road. A steel collar round its foot takes the blow and says that it is meant to be
        /// here; the arrows say where to pass, as on a pillar.
        /// </summary>
        public void Boulder(Road r, double s, double x, double radius = 1.6, double height = 3.0, int side = 0)
        {
            Obstacles.Add(new Obstacle { Road = r, S0 = s, X0 = x, S1 = s, X1 = x, R = radius, Side = side }); int seed = 7919 * Obstacles.Count + (int)(s * 10);
            Late.Add(() =>
            {
                Pose p = r.At(s, x); double k = radius; Mesh.At(p.p); const int N = 24;
                Mesh.Lathe(Mat.PanelDark, p, new[] { k * 1.02, -0.4, k * 1.02, 0.10, k, 0.16, k, 0.62, k * 1.03, 0.68, k * 1.03, 0.80, k * 0.98, 0.86, k * 0.70, 0.86 }, N, MeshSet.White);
                Mesh.Lathe(Mat.LightAccent, p, new[] { k * 1.035, 0.69, k * 1.045, 0.71, k * 1.045, 0.77, k * 1.035, 0.79 }, N, MeshSet.White);
                Kit.Rock(Mesh, p.p, new V3(k * 1.06, height * 0.62, k * 1.02), seed, Stone, Mat.Terrain, 9, 0.18, 14);
                Round(p, k, -0.4, 1.0, height, Surf.Barrier);
                double w = Math.Max(1.2, k * 1.1); Arrow(new Pose(p.p + p.q.Up * (1.05 + w * 0.43) - p.q.Forward * (k * 1.0 + 0.16), p.q), w, side);
            });
        }

        /// <summary>
        /// Block of glacier ice frozen into the road, in the same steel collar as a boulder. The clear faces show the cracks inside, the
        /// edges are frosted, snow lies on top.
        /// </summary>
        public void Serac(Road r, double s, double x, double radius = 1.8, double height = 4.2, int side = 0)
        {
            Obstacles.Add(new Obstacle { Road = r, S0 = s, X0 = x, S1 = s, X1 = x, R = radius, Side = side }); var rng = new Rng(6271 * Obstacles.Count + (int)(s * 10));
            Late.Add(() =>
            {
                Pose p = r.At(s, x); double k = radius; Mesh.At(p.p); const int N = 24, F = 7;
                Mesh.Lathe(Mat.PanelDark, p, new[] { k * 1.02, -0.4, k * 1.02, 0.10, k, 0.16, k, 0.62, k * 1.03, 0.68, k * 1.03, 0.80, k * 0.98, 0.86, k * 0.62, 0.86 }, N, MeshSet.White);
                Mesh.Lathe(Mat.LightAccent, p, new[] { k * 1.035, 0.69, k * 1.045, 0.71, k * 1.045, 0.77, k * 1.035, 0.79 }, N, MeshSet.White);
                // Three rings of corners: foot, shoulder, crown. Each face is a pane of its own, so that the edges stay sharp.
                var ring = new V3[3, F]; double turn = rng.Range(0, 1.0); V3 lean = new V3(rng.Range(-0.16, 0.16), 0, rng.Range(-0.16, 0.16)) * k;
                for (int i = 0; i < F; i++)
                {
                    DM.SinCos((i + turn + rng.Range(-0.16, 0.16)) * DM.TAU / F, out double sn, out double cs); double w = rng.Range(0.88, 0.97), top = rng.Range(0.80, 1.06);
                    ring[0, i] = p.TransformPoint(new V3(sn * k * w, 0.7, cs * k * w));
                    ring[1, i] = p.TransformPoint(new V3(sn * k * w * rng.Range(0.90, 1.0), height * rng.Range(0.50, 0.68), cs * k * w * rng.Range(0.90, 1.0)) + lean * 0.5);
                    ring[2, i] = p.TransformPoint(new V3(sn * k * w * 0.62, height * top, cs * k * w * 0.62) + lean);
                }
                V3 mid = V3.Zero; for (int i = 0; i < F; i++) mid += ring[2, i] * (1.0 / F); mid += p.q.Up * 0.12;
                for (int i = 0; i < F; i++)
                {
                    int j = (i + 1) % F; for (int h = 0; h < 2; h++) Pane(Mat.Ice, ring[h, i], ring[h, j], ring[h + 1, j], ring[h + 1, i], p.p + p.q.Up * (height * 0.4), i * 3.1);
                    // snow on the crown, hanging over a little
                    V3 a = ring[2, i], b = ring[2, j], ao = a + (a - mid) * 0.10, bo = b + (b - mid) * 0.10, u = p.q.Up;
                    Pane(Mat.Snow, ao - u * 0.10, bo - u * 0.10, bo + u * 0.16, ao + u * 0.16, mid - u * 2, i); Pane(Mat.Snow, ao + u * 0.16, bo + u * 0.16, mid + u * 0.24, mid + u * 0.24, mid - u * 2, i);
                }
                Round(p, k, -0.4, 1.0, height, Surf.Barrier);
                double g = Math.Max(1.2, k * 1.1); Arrow(new Pose(p.p + p.q.Up * (1.05 + g * 0.43) - p.q.Forward * (k * 1.0 + 0.16), p.q), g, side);
            });
        }

        /// <summary>One flat face with a road material: metres along and up it, and how far it is to its edges. Faces away from a point behind it.</summary>
        private void Pane(Mat mat, in V3 a, in V3 b, in V3 c, in V3 d, in V3 behind, double u)
        {
            V3 n = V3.Cross(b - a, d - a); if (n.LengthSq < 1e-8) return; n = n.Normalized; bool flip = V3.Dot(n, a - behind) < 0; if (flip) n = n * -1;
            V3 t = (b - a).Normalized; double w = V3.Distance(a, b), h = V3.Distance(a, d); var m = Mesh.Part(mat); int q = m.Pos.Count; float wide = (float)w; double along = V3.Dot(c - d, t), off = V3.Dot(d - a, t);
            MeshSet.V(m, a, n, t, -1f, u, 0, new F4(0, wide, wide, 0), MeshSet.White); MeshSet.V(m, b, n, t, -1f, u + w, 0, new F4(wide, 0, wide, 0), MeshSet.White);
            MeshSet.V(m, c, n, t, -1f, u + off + along, h, new F4((float)along, 0, (float)along, 0), MeshSet.White); MeshSet.V(m, d, n, t, -1f, u + off, h, new F4(0, (float)along, (float)along, 0), MeshSet.White);
            if (flip) { MeshSet.T(m, q, q + 2, q + 1); MeshSet.T(m, q, q + 3, q + 2); } else { MeshSet.T(m, q, q + 1, q + 2); MeshSet.T(m, q, q + 2, q + 3); }
        }

        /// <summary>
        /// Fishing boat left on the beach, bow towards the coming car: a bad aim slides off the hull instead of ending the run. Yaw in
        /// degrees turns it on its keel.
        /// </summary>
        public void Dinghy(Road r, double s, double x, double yaw = 0, uint paint = 0x1F78C8, int side = 0)
        {
            const double L = 3.3, W = 1.25; double sn = DM.Sin(yaw * DM.DEG);
            Obstacles.Add(new Obstacle { Road = r, S0 = s - L * 0.72, X0 = x - sn * L * 0.72, S1 = s + L * 0.72, X1 = x + sn * L * 0.72, R = W * 0.92, Side = side });
            Late.Add(() =>
            {
                Pose p = r.At(s, x); p.q = p.q * Qd.AxisAngle(V3.Up, yaw * DM.DEG); Mesh.At(p.p); C32 hull = Kit.Paint(paint, 1.25), white = Kit.Paint(0xF6F4EC, 1.3), keel = Kit.Paint(0x7A2B20, 1.1), wood = Kit.Paint(0xC79A63, 1.2);
                const int N = 12; var K = new V3[N + 1]; var C = new V3[2, N + 1]; var B = new V3[2, N + 1]; var G = new V3[2, N + 1]; var I = new V3[2, N + 1];
                V3 At(double px, double py, double pz) { return p.TransformPoint(new V3(px, py, pz)); }
                for (int i = 0; i <= N; i++)
                {
                    // from the bow, which points at the coming car, to the flat stern
                    double t = i / (double)N, z = DM.Lerp(-L, L, t), w = W * DM.Pow(DM.Sin(DM.HALF_PI * Math.Min(1, 0.03 + t * 1.9)), 0.8) * (1 - 0.16 * DM.Sq(Math.Max(0, t - 0.5) * 2)), rake = -0.62 * DM.Sq(1 - t) * (1 - t), rim = 1.12 + 0.62 * DM.Sq(1 - t);
                    K[i] = At(0, -0.06 + 0.35 * DM.Sq(DM.Sq(1 - t)), z);
                    for (int g = 0; g < 2; g++) { double k = g == 0 ? -1 : 1; C[g, i] = At(k * w * 0.66, 0.24 + 0.22 * (1 - t), z + rake * 0.3); B[g, i] = At(k * w * 0.95, rim - 0.24, z + rake * 0.8); G[g, i] = At(k * w, rim, z + rake); I[g, i] = At(k * Math.Max(0, w - 0.14), rim, z + rake + 0.10 * (1 - t)); }
                }
                void Strip(Mat m, V3 a, V3 b, V3 c, V3 d, V3 away, C32 col) { if (V3.Dot(V3.Cross(b - a, c - a), away) > 0) Mesh.Quad(m, a, b, c, d, col); else Mesh.Quad(m, d, c, b, a, col); }
                V3 up = p.q.Up;
                for (int i = 0; i < N; i++) for (int g = 0; g < 2; g++)
                {
                    V3 away = p.q.Right * (g == 0 ? -1 : 1);
                    Strip(Mat.PanelLight, K[i], C[g, i], C[g, i + 1], K[i + 1], away - up, keel); Strip(Mat.PanelLight, C[g, i], B[g, i], B[g, i + 1], C[g, i + 1], away, hull); Strip(Mat.PanelLight, B[g, i], G[g, i], G[g, i + 1], B[g, i + 1], away, white);
                    Strip(Mat.Fabric, G[g, i], I[g, i], I[g, i + 1], G[g, i + 1], up, wood); V3 f0 = V3.Lerp(I[g, i], K[i], 0.62), f1 = V3.Lerp(I[g, i + 1], K[i + 1], 0.62); Strip(Mat.Fabric, I[g, i], f0, f1, I[g, i + 1], up - away, wood);
                    if (g == 0) Strip(Mat.Fabric, f0, V3.Lerp(I[1, i], K[i], 0.62), V3.Lerp(I[1, i + 1], K[i + 1], 0.62), f1, up, wood);
                }
                Strip(Mat.PanelLight, C[0, N], B[0, N], B[1, N], C[1, N], p.q.Forward, hull); Strip(Mat.PanelLight, B[0, N], G[0, N], G[1, N], B[1, N], p.q.Forward, white); Mesh.Tri(Mat.PanelLight, C[1, N], C[0, N], K[N], keel); Strip(Mat.Fabric, G[0, N], I[0, N], I[1, N], G[1, N], up, wood); Strip(Mat.Fabric, V3.Lerp(I[0, N], K[N], 0.62), I[0, N], I[1, N], V3.Lerp(I[1, N], K[N], 0.62), -p.q.Forward, wood);
                foreach (double z in new[] { -0.7, 0.7, 2.0 }) Mesh.Box(Mat.Fabric, new Pose(At(0, 0.86, z), p.q), new V3(W * 0.86, 0.04, 0.15), wood, true);
                Mesh.Lathe(Mat.PanelLight, new Pose(At(0, 0.5, -L * 0.62), p.q), new[] { 0.07, 0, 0.06, 2.0 }, 8, white); Arrow(new Pose(At(0, 2.15, -L * 0.62 - 0.12), p.q), 1.5, side);
                // what the car meets: the outline of the gunwale, straight down
                V3[] o = { At(0, 0, -L - 0.55), At(W * 0.74, 0, -L * 0.5), At(W, 0, 0), At(W * 0.86, 0, L), At(-W * 0.86, 0, L), At(-W, 0, 0), At(-W * 0.74, 0, -L * 0.5) };
                for (int i = 0; i < o.Length; i++)
                {
                    V3 a = o[i], q = o[(i + 1) % o.Length], a1 = a + up * 1.3, q1 = q + up * 1.3, mid = (a + q) * 0.5 - p.p; a -= up * 0.3; q -= up * 0.3;
                    if (V3.Dot(V3.Cross(a1 - a, q1 - a), mid) > 0) Collision.Quad(a, a1, q1, q, Surf.Barrier); else Collision.Quad(q, q1, a1, a, Surf.Barrier);
                    if (i > 0 && i + 1 < o.Length) { V3 t0 = o[0] + up * 1.3; if (V3.Dot(V3.Cross(a1 - t0, q1 - t0), up) > 0) Collision.Tri(t0, a1, q1, Surf.Barrier); else Collision.Tri(t0, q1, a1, Surf.Barrier); }
                }
            });
        }

        /// <summary>Vertex colour of boulders, set from the landscape before the scenery is built.</summary>
        public C32 Stone = C32.From(0.2, 0, 1, 0);

        /// <summary>Block with arrows on it. Yaw in degrees turns it on its foot.</summary>
        public void Cube(Road r, double s, double x, double size = 2.4, double yaw = 0, int side = 0, double height = double.NaN)
        {
            double h = double.IsNaN(height) ? size : height, a = Math.Abs(DM.Sin(yaw * DM.DEG)) + Math.Abs(DM.Cos(yaw * DM.DEG));
            Obstacles.Add(new Obstacle { Road = r, S0 = s - size * 0.4, X0 = x, S1 = s + size * 0.4, X1 = x, R = size * 0.5 * a, Side = side });
            Late.Add(() =>
            {
                Pose p = r.At(s, x); p.q = p.q * Qd.AxisAngle(V3.Up, yaw * DM.DEG); double k = size * 0.5; Mesh.At(p.p);
                Mesh.Bevel(Mat.PanelLight, new Pose(p.p + p.q.Up * (h * 0.5), p.q), new V3(k, h * 0.5, k), 0.16, MeshSet.White);
                Mesh.Box(Mat.PanelDark, new Pose(p.p + p.q.Up * 0.12, p.q), new V3(k + 0.03, 0.14, k + 0.03), MeshSet.White, false);
                foreach (double y in new[] { 0.34, h - 0.30 }) Mesh.Box(Mat.LightAccent, new Pose(p.p + p.q.Up * y, p.q), new V3(k + 0.02, 0.05, k + 0.02), MeshSet.White, false);
                Collision.Box(new Pose(p.p + p.q.Up * (h * 0.5 - 0.2), p.q), new V3(k, h * 0.5 + 0.2, k), Surf.Barrier);
                double w = Math.Min(size, h) * 0.74;
                for (int i = 0; i < 2; i++) Arrow(new Pose(p.p + p.q.Up * (h * 0.5 + 0.02) + p.q.Forward * ((i == 0 ? -1 : 1) * (k + 0.05)), i == 0 ? p.q : p.q * Qd.AxisAngle(V3.Up, DM.PI)), w, i == 0 ? side : -side);
            });
        }

        /// <summary>
        /// Block with a pointed front, like the nose where two roads part. Whoever aims badly slides off it to the side; only a hit
        /// on the tip stops a car. Half is half of its width.
        /// </summary>
        public void Wedge(Road r, double s, double x, double half = 1.2, double length = 6, double height = 1.7)
        {
            Obstacles.Add(new Obstacle { Road = r, S0 = s - length * 0.3, X0 = x, S1 = s + length * 0.3, X1 = x, R = half * 0.9 });
            Late.Add(() =>
            {
                Pose p = r.At(s, x); Mesh.At(p.p); V3 up = p.q.Up, f = p.q.Forward * (length * 0.5), w = p.q.Right * half; V3[] c = { p.p - f, p.p - w, p.p + f, p.p + w }; // front, left, back, right
                for (int i = 0; i < 4; i++)
                {
                    V3 a = c[i], q = c[(i + 1) % 4], nrm = V3.Cross(up, q - a).Normalized; if (V3.Dot(nrm, (a + q) * 0.5 - p.p) < 0) nrm = -nrm; V3 along = (q - a).Normalized; double len = (q - a).Length;
                    void Face(Mat m, double y0, double y1, double o) { V3 d = nrm * o, a0 = a + d + up * y0, a1 = a + d + up * y1, b1 = q + d + up * y1, b0 = q + d + up * y0; if (V3.Dot(V3.Cross(a1 - a0, b1 - a0), nrm) > 0) Mesh.Quad(m, a0, a1, b1, b0, MeshSet.White); else Mesh.Quad(m, b0, b1, a1, a0, MeshSet.White); }
                    Face(Mat.PanelDark, -0.3, 0.2, 0.05); Face(Mat.PanelAccent, 0.2, height - 0.16, 0); Face(Mat.LightAccent, height - 0.16, height - 0.06, 0.03); Face(Mat.PanelLight, height - 0.06, height, 0);
                    V3 k0 = a - up * 0.3, k1 = a + up * height, k2 = q + up * height, k3 = q - up * 0.3; if (V3.Dot(V3.Cross(k1 - k0, k2 - k0), nrm) > 0) Collision.Quad(k0, k1, k2, k3, Surf.Barrier); else Collision.Quad(k3, k2, k1, k0, Surf.Barrier);
                    if (i == 0 || i == 3) { double h = height * 0.5; Kit.Board(Mesh, Mat.Screen, new Pose((a + q) * 0.5 + up * (height * 0.5 + 0.02) + nrm * 0.05 + along * 0, Qd.Look(nrm, up)), Math.Min(len * 0.62, 2.2), h, i == 3 ? Signs.Chevron : Signs.Chevron.Mirrored, Accent, 0.08, false, 0.05); }
                }
                V3 t = up * height; if (V3.Dot(V3.Cross(c[1] - c[0], c[2] - c[0]), up) > 0) { Mesh.Quad(Mat.PanelLight, c[0] + t, c[1] + t, c[2] + t, c[3] + t, MeshSet.White); Collision.Quad(c[0] + t, c[1] + t, c[2] + t, c[3] + t, Surf.Barrier); }
                else { Mesh.Quad(Mat.PanelLight, c[3] + t, c[2] + t, c[1] + t, c[0] + t, MeshSet.White); Collision.Quad(c[3] + t, c[2] + t, c[1] + t, c[0] + t, Surf.Barrier); }
                Beacon(p, height);
            });
        }

        /// <summary>Thin mast with a light, so that a low block can be seen over a crest.</summary>
        private void Beacon(in Pose p, double y)
        {
            Mesh.Lathe(Mat.PanelDark, p, new[] { 0.10, y, 0.07, y + 2.1 }, 8, MeshSet.White); Mesh.Lathe(Mat.LightAccent, p, new[] { 0.13, y + 2.1, 0.13, y + 2.75, 0, y + 2.8 }, 8, MeshSet.White);
        }

        /// <summary>
        /// Low wall across part of the road, from one point to another, with rounded ends. At an angle it turns a mistake into a
        /// glancing hit; along the road it splits two lines.
        /// </summary>
        public void Fin(Road r, double s0, double x0, double s1, double x1, double height = 1.15, double thick = 0.6, int side = 0, bool register = true)
        {
            if (register) Obstacles.Add(new Obstacle { Road = r, S0 = Math.Min(s0, s1), X0 = s0 <= s1 ? x0 : x1, S1 = Math.Max(s0, s1), X1 = s0 <= s1 ? x1 : x0, R = thick * 0.5, Side = side });
            Late.Add(() =>
            {
                double len = Math.Sqrt((s1 - s0) * (s1 - s0) + (x1 - x0) * (x1 - x0)); int n = Math.Max(1, (int)Math.Ceiling(len / 2.4 - 1e-6)); double k = thick * 0.5;
                var P = new V3[n + 1]; var U = new V3[n + 1]; for (int i = 0; i <= n; i++) { Pose q = r.At(DM.Lerp(s0, s1, i / (double)n), DM.Lerp(x0, x1, i / (double)n)); P[i] = q.p; U[i] = q.q.Up; }
                var Rt = new V3[n + 1]; for (int i = 0; i <= n; i++) Rt[i] = V3.Cross(U[i], P[Math.Min(n, i + 1)] - P[Math.Max(0, i - 1)]).Normalized;
                Mesh.At(P[n / 2]); double run = 0;
                for (int i = 0; i < n; i++)
                {
                    V3 a = P[i], b = P[i + 1], ua = U[i], ub = U[i + 1]; double l = (b - a).Length;
                    for (int g = -1; g <= 1; g += 2)
                    {
                        V3 ra = Rt[i] * (g * k), rb = Rt[i + 1] * (g * k);
                        void Face(Mat m, double y0, double y1, double e) { V3 p = a + ra * e + ua * y0, q = a + ra * e + ua * y1, s = b + rb * e + ub * y1, t = b + rb * e + ub * y0; if (g > 0) Mesh.Quad(m, p, q, s, t, MeshSet.White, run); else Mesh.Quad(m, t, s, q, p, MeshSet.White, run); }
                        Face(Mat.PanelDark, -0.2, 0.18, 1); Face(Mat.Hazard, 0.18, height * 0.62, 1); Face(Mat.LightAccent, height * 0.62, height * 0.62 + 0.09, 1.03); Face(Mat.PanelLight, height * 0.62 + 0.09, height, 1);
                        V3 c0 = a + ra - ua * 0.2, c1 = a + ra + ua * height, c2 = b + rb + ub * height, c3 = b + rb - ub * 0.2; if (g > 0) Collision.Quad(c0, c1, c2, c3, Surf.Barrier); else Collision.Quad(c3, c2, c1, c0, Surf.Barrier);
                    }
                    V3 la = a - Rt[i] * k + ua * height, lb = b - Rt[i + 1] * k + ub * height, qa = a + Rt[i] * k + ua * height, qb = b + Rt[i + 1] * k + ub * height;
                    Mesh.Quad(Mat.PanelAccent, la, lb, qb, qa, MeshSet.White, run); Collision.Quad(la, lb, qb, qa, Surf.Barrier); run += l;
                }
                foreach (int e in new[] { 0, n })
                {
                    Pose p = new Pose(P[e], Qd.Look(V3.Cross(Rt[e], U[e]), U[e]));
                    Mesh.Lathe(Mat.PanelDark, p, new[] { k, -0.2, k, 0.18 }, 12, MeshSet.White); Mesh.Lathe(Mat.PanelAccent, p, new[] { k, 0.18, k, height * 0.62 }, 12, MeshSet.White); Mesh.Lathe(Mat.LightAccent, p, new[] { k * 1.03, height * 0.62, k * 1.03, height * 0.62 + 0.09 }, 12, MeshSet.White);
                    Mesh.Lathe(Mat.PanelLight, p, new[] { k, height * 0.62 + 0.09, k, height }, 12, MeshSet.White); Mesh.Lathe(Mat.PanelAccent, p, new[] { k, height, 0, height }, 12, MeshSet.White);
                    Round(p, k, -0.2, height, height, Surf.Barrier);
                }
            });
        }

        private readonly List<(Road road, double s)> _narrow = new List<(Road, double)>();
        /// <summary>Where the narrow gates of a road stand, for what the landscape adds beside them.</summary>
        public IEnumerable<double> Gaps(Road r) { foreach (var g in _narrow) if (g.road == r) yield return g.s; }

        /// <summary>
        /// Narrow gate: wedges reach in from both edges and leave a gap. Their fronts are slanted, so aiming badly costs speed
        /// instead of ending the run.
        /// </summary>
        public void Narrow(Road r, double s, double gap, double x = 0, double lead = 9, double hold = 5, double height = 1.3)
        {
            _narrow.Add((r, s));
            var n = r.Sample(s); var sp = r.SpanAt(s, out bool _);
            foreach (int g in new[] { -1, 1 })
            {
                // Close to the edge the border itself is the side of the gate. Otherwise the wedge starts at the outer end of the slope, so that nobody passes behind it.
                double edge = g < 0 ? -n.WL : n.WR, inner = x + g * (gap * 0.5 + 0.3); if (g * (edge - inner) < 1.7) continue;
                EdgeDef e = sp == null ? EdgeDef.Open : g < 0 ? sp.Left : sp.Right; if (e.Kind == EdgeKind.Quarter) edge += g * e.Slope * (g < 0 ? n.KL : n.KR) * 0.98;
                // A wedge that has far to reach begins earlier, so that it always meets a car at a flat angle.
                double run = Math.Max(lead, Math.Abs(edge - inner) * 2.1); Fin(r, s - run, edge, s, inner, height, 0.6, -g); Fin(r, s, inner, s + hold, inner, height, 0.6, -g); Fin(r, s + hold, inner, s + hold + run * 0.5, edge, height, 0.6, -g);
            }
            Late.Add(() =>
            {
                // Posts on both sides of the gap carry an arch, so that the opening can be seen from far away.
                Pose l = r.At(s + hold * 0.5, x - gap * 0.5 - 0.3), q = r.At(s + hold * 0.5, x + gap * 0.5 + 0.3); double h = 4.6; Mesh.At(l.p);
                foreach (var p in new[] { l, q }) { Mesh.Beam(Mat.PanelLight, p.p + p.q.Up * height, p.p + p.q.Up * h, p.q.Forward, 0.42, 0.42, MeshSet.White, 0.08); Mesh.Box(Mat.LightAccent, new Pose(p.p + p.q.Up * (h * 0.5 + 0.5) - p.q.Forward * 0.22, p.q), new V3(0.08, h * 0.5 - 1.1, 0.03), MeshSet.White, false); }
                Mesh.Beam(Mat.PanelDark, l.p + l.q.Up * h - l.q.Right * 0.4, q.p + q.q.Up * h + q.q.Right * 0.4, l.q.Up, 0.5, 0.42, MeshSet.White, 0.08); Mesh.Box(Mat.LightAccent, new Pose((l.p + q.p) * 0.5 + l.q.Up * h - l.q.Forward * 0.27, l.q), new V3(gap * 0.5, 0.07, 0.03), MeshSet.White, false);
            });
        }

        /// <summary>Panel with arrows. The pose looks along the road; the panel faces the coming car.</summary>
        private void Arrow(in Pose p, double w, int side)
        {
            var face = new Pose(p.p, p.q * Qd.AxisAngle(V3.Up, DM.PI)); // boards show their forward side
            if (side != 0) { Kit.Board(Mesh, Mat.Screen, face, w, w * 0.86, side > 0 ? Signs.Chevron : Signs.Chevron.Mirrored, Accent, 0.12); return; }
            for (int g = -1; g <= 1; g += 2) Kit.Board(Mesh, Mat.Screen, new Pose(p.p + p.q.Right * (g * w * 0.29), face.q), w * 0.52, w * 0.52, g > 0 ? Signs.Chevron : Signs.Chevron.Mirrored, Accent, 0.12, false, 0.05);
        }
        /// <summary>Colour of glowing signs, set from the theme before the scenery is built.</summary>
        public C32 Accent = Pale;

        /// <summary>Collision for a round post: smooth sides, and a flat top when it is low.</summary>
        private void Round(in Pose p, double radius, double y0, double waist, double height, Surf surf)
        {
            const int N = 16; V3 lo = p.p + p.q.Up * y0, hi = p.p + p.q.Up * height;
            for (int i = 0; i < N; i++)
            {
                DM.SinCos(i * DM.TAU / N, out double s0, out double c0); DM.SinCos((i + 1) * DM.TAU / N, out double s1, out double c1);
                V3 n0 = p.q * new V3(c0, 0, s0), n1 = p.q * new V3(c1, 0, s1), a = lo + n0 * radius, b = lo + n1 * radius, c = hi + n1 * radius, d = hi + n0 * radius;
                // the order that makes the front face outward
                if (V3.Dot(V3.Cross(d - a, c - a), n0) > 0) { Collision.Tri(a, d, c, n0, n0, n1, surf); Collision.Tri(a, c, b, n0, n1, n1, surf); Collision.Tri(hi, c, d, surf); }
                else { Collision.Tri(a, c, d, n0, n1, n0, surf); Collision.Tri(a, b, c, n0, n1, n1, surf); Collision.Tri(hi, d, c, surf); }
            }
        }
    }
}
