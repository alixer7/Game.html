using System;

namespace Overcrest.Core
{
    /// <summary>
    /// Grows plants out of cut-out cards from the foliage atlas (Textures/Foliage, packed by Tools/Assets/foliage.py) and
    /// tapered tubes. Everything ends up in the merged world mesh, so a forest costs a few draw calls.
    /// </summary>
    public static class Plants
    {
        /// <summary>A rectangle of the atlas. The stem enters at the bottom, or on the left when Along is set.</summary>
        public struct Leaf
        {
            public float U0, V0, U1, V1; public bool Along;
            public Leaf(double x, double y, double w, double h, bool along = false) { U0 = (float)((x + 1) / 2048); U1 = (float)((x + w - 1) / 2048); V1 = (float)(1 - (y + 1) / 1024); V0 = (float)(1 - (y + h - 1) / 1024); Along = along; }
        }

        public static readonly Leaf FirTwig = new Leaf(0, 0, 512, 1024), PineTop = new Leaf(512, 0, 512, 512), PineSide = new Leaf(512, 512, 320, 512), Grass = new Leaf(832, 512, 192, 512), BushTall = new Leaf(1024, 0, 512, 512),
            BushWide = new Leaf(1024, 512, 512, 512), Dry = new Leaf(1536, 0, 256, 512), Sprig = new Leaf(1792, 0, 256, 512), Frond = new Leaf(1536, 512, 512, 256, true), GrassWide = new Leaf(1536, 768, 512, 256);

        /// <summary>
        /// A card that starts at p and follows dir, bending by curve radians over its length. side is its width direction;
        /// fold lifts the edges into a shallow V. Normals lean away from centre.
        /// </summary>
        public static void Card(MeshPart m, in Leaf r, V3 p, V3 dir, V3 side, double length, double width, int seg, double curve, in V3 centre, double round, double sway0, double sway1, double phase, double open0, double open1, C32 col, double fold = 0)
        {
            side = (side - dir * V3.Dot(side, dir)).Normalized; V3 face = V3.Cross(dir, side); if (face.y < 0) face = -face; double step = length / seg; int cols = fold != 0 ? 3 : 2, first = m.Pos.Count; var bend = Qd.AxisAngle(V3.Cross(face, dir).Normalized, -curve / seg);
            for (int i = 0; i <= seg; i++)
            {
                double t = i / (double)seg;
                for (int k = 0; k < cols; k++)
                {
                    double x = k / (double)(cols - 1) * 2 - 1; V3 q = p + side * (x * width * 0.5) + face * (Math.Abs(x) * fold * width); V3 o = q - centre; V3 n = o.LengthSq > 1e-6 ? V3.Lerp(face, o.Normalized, round).Normalized : face;
                    double a = 0.5 + 0.5 * x; float u = r.Along ? (float)DM.Lerp(r.U0, r.U1, t) : (float)DM.Lerp(r.U0, r.U1, a), v = r.Along ? (float)DM.Lerp(r.V0, r.V1, a) : (float)DM.Lerp(r.V0, r.V1, t);
                    MeshSet.V(m, q, n, side, 1f, u, v, new F4((float)DM.Lerp(sway0, sway1, t), (float)phase, (float)DM.Lerp(open0, open1, t), 0), col);
                }
                p += dir * step; dir = (bend * dir).Normalized; face = (bend * face).Normalized;
            }
            for (int i = 0; i < seg; i++) for (int k = 0; k < cols - 1; k++) { int q = first + i * cols + k; MeshSet.T(m, q, q + cols, q + cols + 1); MeshSet.T(m, q, q + cols + 1, q + 1); }
        }

        private static C32 Tint(Rng r, double g, double spread, double warm = 0) { double k = g * (1 + r.Range(-spread, spread)), w = warm + r.Range(-spread, spread) * 0.5; return C32.From(k * (1 + w), k, k * (1 - w), 1); }
        private static V3 Around(double a) { DM.SinCos(a, out double s, out double c); return new V3(s, 0, c); }

        /// <summary>Spruce: whorls of drooping branches that shorten towards the tip.</summary>
        public static void Fir(MeshSet m, in V3 p, double h, Rng r, double quality = 1, double bright = 0.62)
        {
            var f = m.Part(Mat.Foliage); double phase = r.Next(), rad = h * r.Range(0.19, 0.235); int whorls = quality > 0.8 ? Math.Max(6, (int)(h * 0.62)) : quality > 0.4 ? 5 : 3, per = quality > 0.8 ? 6 : quality > 0.4 ? 5 : 4; whorls = Math.Min(whorls, 10); double y0 = h * r.Range(0.07, 0.14);
            if (quality > 0.4) m.Tube(Mat.Bark, p - V3.Up * 0.6, p + V3.Up * (h * 0.8), h * 0.018 + 0.05, 0.03, quality > 0.8 ? 6 : 4, Kit.W); var tint = Tint(r, bright, 0.13);
            for (int k = 0; k < whorls; k++)
            {
                double t = k / (double)whorls, y = DM.Lerp(y0, h * 0.93, DM.Pow(t, 0.86)), R = rad * DM.Pow(1 - t, 0.82) + h * 0.022, a0 = r.Range(0, DM.TAU); V3 b = p + V3.Up * y;
                for (int i = 0; i < per; i++)
                {
                    double a = a0 + (i + r.Range(-0.18, 0.18)) * DM.TAU / per; V3 o = Around(a), dir = (o - V3.Up * r.Range(0.12, 0.36)).Normalized, side = V3.Cross(V3.Up, o); side = (side + V3.Up * r.Range(-0.35, 0.35)).Normalized; double len = R * r.Range(0.92, 1.12) * 1.12;
                    Card(f, FirTwig, b, dir, side, len, len * (quality > 0.8 ? 0.82 : 1.15), quality > 0.4 ? 2 : 1, -0.36, p + V3.Up * (y * 0.72), 0.62, 0, 0.6, phase, 0.12, 1, tint);
                }
            }
            for (int i = 0; i < 2; i++) { V3 s = Around(phase * 3 + i * DM.HALF_PI); Card(f, FirTwig, p + V3.Up * (h * 0.76), V3.Up, s, h * 0.26, h * 0.12, 1, 0, p + V3.Up * (h * 0.6), 0.8, 0.4, 1, phase, 0.7, 1, tint); }
        }

        /// <summary>Umbrella pine: a leaning bare trunk, a few limbs and a flat dome of needle clusters.</summary>
        public static void StonePine(MeshSet m, in V3 p, double h, Rng r, double quality = 1, double bright = 0.55)
        {
            var f = m.Part(Mat.Foliage); double phase = r.Next(), lean = r.Range(0.02, 0.16), la = r.Range(0, DM.TAU), R = h * r.Range(0.36, 0.48), H = R * r.Range(0.42, 0.55); var tint = Tint(r, bright, 0.12);
            V3 bend = Around(la) * (h * lean), mid = p + V3.Up * (h * 0.38) + bend * 0.75, fork = p + V3.Up * (h * 0.64) + bend, top = p + V3.Up * (h - H) + bend; double tr = h * 0.026 + 0.05; int sides = quality > 0.8 ? 7 : 4;
            m.Tube(Mat.Bark, p - V3.Up * 0.5, mid, tr * 1.25, tr, sides, Kit.W); m.Tube(Mat.Bark, mid, fork, tr, tr * 0.8, sides, Kit.W);
            int limbs = quality > 0.8 ? 6 : quality > 0.4 ? 4 : 0; for (int i = 0; i < limbs; i++) { V3 o = Around(la + (i + r.Range(-0.2, 0.2)) * DM.TAU / limbs), e = top + o * (R * r.Range(0.5, 0.72)) + V3.Up * (H * r.Range(0.05, 0.3)); m.Tube(Mat.Bark, fork - V3.Up * r.Range(0, h * 0.07), e, tr * 0.5, tr * 0.2, 4, Kit.W); }
            int n = quality > 0.8 ? 30 : quality > 0.4 ? 17 : 9; V3 c = top - V3.Up * (H * 0.25); const double GA = 2.399963;
            for (int i = 0; i < n; i++)
            {
                double t = (i + 0.5) / n, rr = Math.Sqrt(t), a = i * GA + la; V3 o = Around(a); double yy = H * (1 - rr * rr * 0.92) + r.Range(-0.08, 0.08) * H; V3 q = top + o * (R * rr * 0.86) + V3.Up * yy, nn = (o * (rr * 0.95) + V3.Up * (1.05 - rr * 0.55)).Normalized;
                V3 s1 = V3.Cross(nn, Around(r.Range(0, DM.TAU)) + V3.Up * 0.1).Normalized, d1 = V3.Cross(s1, nn); double sz = R * r.Range(0.62, 0.86) * (quality > 0.8 ? 0.92 : quality > 0.4 ? 1.15 : 1.5);
                Card(f, PineTop, q - d1 * (sz * 0.5), d1, s1, sz, sz, 1, 0, c, 0.72, 0.5, 0.7, phase, 0.62 + 0.38 * (1 - rr * 0.3), 1, tint, quality > 0.8 ? -0.07 : 0);
            }
            // the underside of the crown is dark and closed
            for (int i = 0; i < (quality > 0.4 ? 5 : 2); i++) { V3 o = Around(la + i * DM.TAU / 5), d1 = V3.Cross(o, V3.Up); double sz = R * 1.05; Card(f, PineTop, top + o * (R * 0.4) + V3.Up * (H * 0.12) - d1 * (sz * 0.5), d1, o, sz, sz, 1, 0, top + V3.Up * H, 0.8, 0.3, 0.3, phase, 0.1, 0.1, tint); }
        }

        /// <summary>Slim Mediterranean column.</summary>
        public static void Cypress(MeshSet m, in V3 p, double h, Rng r, double quality = 1, double bright = 0.34)
        {
            var f = m.Part(Mat.Foliage); double phase = r.Next(), R = h * r.Range(0.075, 0.1); var tint = Tint(r, bright, 0.12, -0.04); int rows = quality > 0.8 ? 7 : 4, per = quality > 0.8 ? 4 : 3;
            for (int k = 0; k < rows; k++) { double t = k / (double)rows, y = h * (0.02 + 0.84 * t), w = R * DM.Sin(DM.PI * DM.Lerp(0.28, 0.93, t)); for (int i = 0; i < per; i++) { double a = (i + (k & 1) * 0.5 + r.Range(-0.15, 0.15)) * DM.TAU / per; V3 o = Around(a), d = (V3.Up + o * 0.12).Normalized; double l = h / rows * 1.9; Card(f, PineSide, p + V3.Up * y + o * (w * 0.45), d, V3.Cross(V3.Up, o), l, w * 2.3, 1, 0, p + V3.Up * (y + l * 0.3), 0.85, 0.2 * t, 0.3 + 0.5 * t, phase, 0.55, 1, tint); } }
        }

        /// <summary>Palm with a curved trunk and arching fronds.</summary>
        public static void Palm(MeshSet m, in V3 p, double h, Rng r, double quality = 1, double bright = 0.75)
        {
            var f = m.Part(Mat.Foliage); double phase = r.Next(), la = r.Range(0, DM.TAU), lean = h * r.Range(0.03, 0.14); V3 o0 = Around(la); int seg = quality > 0.8 ? 5 : 3; V3 last = p - V3.Up * 0.4; double r0 = 0.24 + h * 0.008; var tint = Tint(r, bright, 0.1);
            for (int i = 1; i <= seg; i++) { double t = i / (double)seg; V3 q = p + V3.Up * (h * t) + o0 * (lean * t * t); double r1 = DM.Lerp(r0, r0 * 0.62, t); m.Tube(Mat.Bark, last, q, i == 1 ? r0 * 1.35 : DM.Lerp(r0, r0 * 0.62, (i - 1) / (double)seg) * 1.06, r1, quality > 0.8 ? 8 : 5, Kit.W); last = q; }
            int n = quality > 0.8 ? 17 : 10; double L = 2.5 + h * 0.13; m.Lathe(Mat.Bark, new Pose(last - V3.Up * 0.35, Qd.Identity), new double[] { r0 * 0.6, 0, r0 * 1.15, 0.3, r0 * 0.8, 0.75, 0.02, 0.95 }, 6, Kit.Grey(0.8));
            for (int i = 0; i < n; i++)
            {
                double t = i / (double)n, a = i * 2.399963 + la, el = DM.Lerp(1.15, -0.25, DM.Pow(t, 0.8)) + r.Range(-0.1, 0.1); V3 o = Around(a); DM.SinCos(el, out double s, out double c); V3 d = o * c + V3.Up * s; double len = L * r.Range(0.85, 1.1);
                Card(f, Frond, last + V3.Up * 0.25 + o * 0.12, d, V3.Cross(V3.Up, o), len, len * 0.44, quality > 0.8 ? 4 : 2, 1.0 + 0.75 * (1 - t) + r.Range(-0.1, 0.2), last - V3.Up * (L * 0.5), 0.55, 0.05, 1.3, phase + i * 0.07, 0.45, 1, tint, -0.13);
            }
        }

        /// <summary>Round shrub from a few upright cards.</summary>
        public static void Bush(MeshSet m, in V3 p, double h, Rng r, int kind = 0, double bright = 0.62, int cards = 4)
        {
            var f = m.Part(Mat.Foliage); double phase = r.Next(), a0 = r.Range(0, DM.TAU); var tint = Tint(r, bright, 0.16); Leaf l = kind == 0 ? BushWide : kind == 1 ? BushTall : kind == 2 ? Dry : Sprig; double w = kind == 2 ? 0.62 : kind == 3 ? 0.55 : 1.15; V3 c = p + V3.Up * (h * 0.15);
            for (int i = 0; i < cards; i++) { V3 s = Around(a0 + i * DM.PI / cards), o = V3.Cross(s, V3.Up) * ((i & 1) == 0 ? 1 : -1); Card(f, l, p - V3.Up * (h * 0.06) - o * (h * 0.12), (V3.Up + o * r.Range(0.1, 0.42)).Normalized, s, h * r.Range(0.85, 1.1), h * w, 1, 0, c, 0.85, 0, 0.5, phase, 0.25, 1, tint); }
        }

        /// <summary>One plant of a row of vines: two leaves in a flat zigzag, so that the row looks closed from the side and has depth from its end.</summary>
        public static void Vine(MeshSet m, in V3 p, in V3 along, double h, Rng r)
        {
            var f = m.Part(Mat.Foliage); double phase = r.Next(); var tint = Tint(r, 0.60, 0.13); V3 c = p + V3.Up * (h * 0.1);
            for (int i = 0; i < 2; i++) { V3 s = Qd.AxisAngle(V3.Up, (i == 0 ? 1 : -1) * r.Range(0.22, 0.42)) * along; Card(f, BushWide, p + V3.Up * (h * 0.16) + along * ((i - 0.5) * 0.5), V3.Up, s, h * r.Range(0.9, 1.1), 3.1, 1, 0, c, 0.8, 0, 0.35, phase, 0.3, 1, tint); }
        }

        /// <summary>Clump of grass, two crossed cards.</summary>
        public static void Tuft(MeshSet m, in V3 p, double h, Rng r, bool wide, C32 col, in V3 up)
        {
            var f = m.Part(Mat.Foliage); double a = r.Range(0, DM.TAU), phase = r.Next(); Leaf l = wide ? GrassWide : Grass; double w = wide ? h * 2.2 : h * 0.5;
            for (int i = 0; i < 2; i++) Card(f, l, p - up * 0.04, up, Around(a + i * 1.45), h, w, 1, 0, p - up * 2, 0.9, 0, 0.5, phase, 0.55, 1, col);
        }

        /// <summary>Column cactus with ribs and raised arms.</summary>
        public static void Cactus(MeshSet m, in V3 p, double h, Rng r, double quality = 1)
        {
            int N = quality > 0.8 ? 18 : quality > 0.4 ? 12 : 8;
            var col = Kit.Paint(0x6E8450, r.Range(0.75, 1.0)); double R = h * 0.055 + 0.07; Ribbed(m, new[] { p - V3.Up * 0.3, p + V3.Up * (h * 0.5), p + V3.Up * h }, R, col, N); int arms = quality > 0.4 ? r.Range(1, 4) : 1; double a = r.Range(0, DM.TAU);
            for (int i = 0; i < arms; i++) { a += r.Range(1.6, 2.6); V3 o = Around(a); double y = h * r.Range(0.32, 0.55), e = R * r.Range(2.6, 3.6), up = h * r.Range(0.22, 0.42); V3 b = p + V3.Up * y; Ribbed(m, new[] { b + o * (R * 0.6), b + o * (e * 0.72) + V3.Up * (R * 0.25), b + o * e + V3.Up * (R * 1.2), b + o * e + V3.Up * up }, R * 0.68, col, quality > 0.8 ? 14 : 8); }
        }

        private static void Ribbed(MeshSet m, V3[] path, double R, C32 col, int N)
        {
            var part = m.Part(Mat.Fabric); int first = part.Pos.Count, n = path.Length; V3 x = V3.Right; double run = 0;
            for (int k = 0; k < n + 2; k++)
            {
                int i = Math.Min(k, n - 1); V3 d = (path[Math.Min(i + 1, n - 1)] - path[Math.Max(i - 1, 0)]).Normalized; double cap = k < n - 1 ? 1 : k == n - 1 ? 0.96 : k == n ? 0.68 : 0.04, lift = k <= n - 1 ? 0 : k == n ? R * 0.62 : R * 0.92; V3 c = path[i] + d * lift; if (k > 0) run += R;
                V3 z = V3.Cross(d, x); if (z.LengthSq < 1e-4) z = V3.Cross(d, V3.Forward); z = z.Normalized; V3 y = V3.Cross(z, d).Normalized;
                for (int j = 0; j <= N; j++) { DM.SinCos(j * DM.TAU / N, out double s, out double co); bool ridge = (j & 1) == 0; V3 o = y * co + z * s; MeshSet.V(part, c + o * (R * cap * (ridge ? 1.0 : 0.80)), (o + d * (k >= n ? (k == n ? 0.8 : 6) : 0)).Normalized, d, 1f, j * 0.12, run, new F4(0, 0, 0, 0), ridge ? col : new C32((byte)(col.r * 0.62), (byte)(col.g * 0.62), (byte)(col.b * 0.6), 255)); }
            }
            for (int k = 0; k < n + 1; k++) for (int j = 0; j < N; j++)
            {
                int q = first + k * (N + 1) + j; V3 a = part.Pos[q], b = part.Pos[q + N + 1], c = part.Pos[q + N + 2]; bool f = V3.Dot(V3.Cross(b - a, c - a), part.Nrm[q]) > 0;
                if (f) { MeshSet.T(part, q, q + N + 1, q + N + 2); MeshSet.T(part, q, q + N + 2, q + 1); } else { MeshSet.T(part, q, q + N + 2, q + N + 1); MeshSet.T(part, q, q + 1, q + N + 2); }
            }
        }
    }
}
