using System;

namespace Overcrest.Core
{
    /// <summary>What stands on a mountain: woods that end at the snow line, a cable car whose cabins hang still, huts, stakes in the snow.</summary>
    public sealed partial class Scenery
    {
        /// <summary>
        /// Trees where trees would grow: on open grass between two heights, not on roads, rock, snow or water, and not on faces that are too
        /// steep for them.
        /// </summary>
        public void Wood(Plant kind, Area a, double gap, double h0, double h1, double low = -10, double high = 1000)
        {
            double x0 = 1e9, z0 = 1e9, x1 = -1e9, z1 = -1e9; foreach (var p in a.Parts) { x0 = Math.Min(x0, p.X0); z0 = Math.Min(z0, p.Z0); x1 = Math.Max(x1, p.X1); z1 = Math.Max(z1, p.Z1); }
            var g = _b.Ground; var r = new Rng(_seed * 61 + (int)(x0 * 5 + z0 * 11));
            for (double z = z0; z < z1; z += gap) for (double x = x0; x < x1; x += gap)
            {
                double px = x + r.Next() * gap * 0.85, pz = z + r.Next() * gap * 0.85, h = r.Range(h0, h1), thin = Noise.At(px / 38, pz / 38, _seed); if (thin < -0.35 || a.Outside(px, pz) > 0) continue;
                if (g.Top(px, pz) != g.Land || g.SurfaceAt(px, pz) != Surf.Grass) continue; double y = g.At(px, pz); if (y < low || y > high || g.NormalAt(px, pz, 1.5).y < 0.72 || !Clear(px, pz, 6)) continue; Plant(kind, px, pz, h);
            }
        }

        /// <summary>
        /// A cable car between two stations on the land. up0 and up1: how high the rope leaves them; sag: how far it hangs through in the
        /// middle. The cabins hang where they are.
        /// </summary>
        public void Cableway(double x0, double z0, double up0, double x1, double z1, double up1, double sag, int cabins)
        {
            V3 a = On(x0, z0, up0), b = On(x1, z1, up1), d = new V3(b.x - a.x, 0, b.z - a.z).Normalized, side = new V3(d.z, 0, -d.x); const int N = 18; const double Half = 2.6;
            V3 Rope(double t, int e) { return V3.Lerp(a, b, t) - V3.Up * (4 * sag * t * (1 - t)) + side * (e * Half); }
            for (int i = 0; i < N; i++) { V3 m = Rope((i + 0.5) / N, 0); _m.At(m); for (int e = -1; e <= 1; e += 2) { _m.Beam(Mat.Steel, Rope(i / (double)N, e), Rope((i + 1) / (double)N, e), V3.Up, 0.13, 0.13, Kit.W); _m.Beam(Mat.Steel, Rope(i / (double)N, e) - V3.Up * 0.55, Rope((i + 1) / (double)N, e) - V3.Up * 0.55, V3.Up, 0.08, 0.08, Kit.W); } }
            for (int k = 0; k < cabins; k++)
            {
                double t = (k + 0.6) / (cabins + 0.2); int e = (k & 1) == 0 ? 1 : -1; V3 p = Rope(t, e); V3 along = (Rope(t + 0.01, e) - Rope(t - 0.01, e)).Normalized; var q = Qd.Look(d, V3.Up); _m.At(p); C32 body = (k & 1) == 0 ? Accent : Accent2;
                _m.Beam(Mat.PanelDark, p - along * 1.1 + V3.Up * 0.12, p + along * 1.1 + V3.Up * 0.12, V3.Up, 0.34, 0.30, Kit.W); _m.Beam(Mat.PanelDark, p, p - V3.Up * 3.4, d, 0.22, 0.22, Kit.W); V3 c = p - V3.Up * 5.1;
                _m.Bevel(Mat.PanelAccent, new Pose(c - V3.Up * 0.75, q), new V3(1.45, 0.62, 2.3), 0.28, body); _m.Bevel(Mat.PanelDark, new Pose(c + V3.Up * 0.42, q), new V3(1.38, 0.62, 2.2), 0.12, Kit.W); _m.Bevel(Mat.PanelLight, new Pose(c + V3.Up * 1.28, q), new V3(1.5, 0.26, 2.35), 0.2, Kit.W); _m.Box(Mat.LightWhite, new Pose(c + V3.Up * 1.02, q), new V3(1.44, 0.03, 2.27), Kit.W);
            }
            Station(a, d, side, Half, up0); Station(b, -d, side, Half, up1);
        }

        /// <summary>The house in which a cable car turns round. d: the way the rope leaves it.</summary>
        private void Station(in V3 rope, in V3 d, in V3 side, double half, double up)
        {
            double y = rope.y - up; V3 p = new V3(rope.x, y, rope.z), back = p - d * 5.5; var q = Qd.Look(d, V3.Up); double low = y; for (int i = -1; i <= 1; i++) for (int k = 0; k < 3; k++) { V3 c = p - d * (k * 5.5) + side * (i * 6.0); low = Math.Min(low, LandAt(c.x, c.z)); }
            double floor = rope.y - 6.6; _m.At(back); if (floor < y + 0.3) floor = y + 0.3;
            Kit.Prism(_m, Mat.Concrete, new Pose(new V3(back.x, low - 1.5, back.z), q), 6.4, 7.6, 6.0, 7.2, floor - low + 1.5, 0.35, Kit.W); Solid(new Pose(new V3(back.x, (floor + low) * 0.5, back.z), q), new V3(6.2, (floor - low) * 0.5 + 0.5, 7.4));
            for (int e = -1; e <= 1; e += 2) for (int k = -1; k <= 1; k += 2) _m.Beam(Mat.PanelLight, new V3(back.x, floor, back.z) + side * (e * 5.4) + d * (k * 5.8), new V3(back.x, rope.y + 2.2, back.z) + side * (e * 4.6) + d * (k * 5.2 + 0.8), d, 0.55, 0.55, Kit.W, 0.08);
            _m.Bevel(Mat.PanelLight, new Pose(new V3(back.x, rope.y + 2.6, back.z) + d * 0.8, q), new V3(6.2, 0.45, 8.2), 0.25, Kit.W); for (int e = -1; e <= 1; e += 2) _m.Box(Mat.LightAccent, new Pose(new V3(back.x, rope.y + 2.12, back.z) + d * 0.8 + side * (e * 5.7), q), new V3(0.14, 0.05, 7.8), Kit.W);
            _m.Box(Mat.PanelDark, new Pose(new V3(back.x, floor + 2.3, back.z) - d * 4.6, q), new V3(4.6, 2.3, 2.0), Kit.W); _m.Lathe(Mat.PanelAccent, new Pose(new V3(back.x, rope.y - 0.25, back.z), Qd.Identity), new[] { half + 0.15, 0, half + 0.15, 0.5, half - 0.35, 0.5, half - 0.35, 0.1, 0.5, 0.1, 0.5, 1.6, 0, 1.6 }, 28, Accent);
            Around(back.x, back.z, 8);
        }

        /// <summary>
        /// A gate that wind and water have cut out of the rock: two shoulders and a bridge of stone between them. yaw: the direction one drives
        /// through it, span: clear width on the ground, height: clear height in the middle.
        /// </summary>
        public void RockGate(double x, double z, double yaw, double span, double height, double foot = 11, double deep = 10)
        {
            DM.SinCos(yaw * DM.DEG, out double s, out double c); V3 side = new V3(c, 0, -s), f = new V3(s, 0, c), mid = new V3(x, 0, z); double half = (span + foot) * 0.5, crown = height + foot * 0.28; int seed = (int)(x * 13 + z * 29) ^ _seed; const int N = 26, K = 12;
            double y0 = LandAt(x - side.x * half, z - side.z * half), y1 = LandAt(x + side.x * half, z + side.z * half); var axis = new V3[N + 1];
            for (int i = 0; i <= N; i++) { DM.SinCos(DM.PI * i / N, out double sn, out double cs); double q = -(cs < 0 ? -1 : 1) * DM.Pow(Math.Abs(cs), 0.62); axis[i] = mid + side * (q * half) + V3.Up * (DM.Lerp(y0, y1, i / (double)N) - 3 + (crown + 3) * DM.Pow(sn, 0.72)); }
            var pos = new V3[(N + 1) * (K + 1)]; var nr = new V3[pos.Length];
            for (int i = 0; i <= N; i++)
            {
                double t = i / (double)N, up = DM.Pow(Parabola(t), 1.2); V3 d = (axis[Math.Min(N, i + 1)] - axis[Math.Max(0, i - 1)]).Normalized, o = V3.Cross(f, d).Normalized;
                double wide = DM.Lerp(foot * 0.62, foot * 0.30, up) * (1 + 0.28 * Noise.At3(t * 7, 3.1, 0.4, seed)), thick = DM.Lerp(deep * 0.66, deep * 0.42, up) * (1 + 0.25 * Noise.At3(t * 6, 8.3, 1.7, seed));
                for (int k = 0; k <= K; k++)
                {
                    DM.SinCos(k % K * DM.TAU / K, out double sn, out double cs); double e = 1 / Math.Max(Math.Abs(sn), Math.Abs(cs)); e = DM.Lerp(1, e, 0.45); V3 p = axis[i] + o * (cs * e * wide) + f * (sn * e * thick);
                    double r = 1 + 0.20 * Noise.At3(p.x * 0.16, p.y * 0.22, p.z * 0.16, seed) + 0.10 * Noise.At3(p.x * 0.5, p.y * 0.6, p.z * 0.5, seed + 5); pos[i * (K + 1) + k] = axis[i] + (p - axis[i]) * r;
                }
            }
            for (int i = 0; i < N; i++) for (int k = 0; k < K; k++) { int a = i * (K + 1) + k; V3 n = V3.Cross(pos[a + K + 1] - pos[a], pos[a + 1] - pos[a]); if (V3.Dot(n, pos[a] - axis[i]) < 0) n = -n; double l = n.Length; if (l < 1e-9) continue; n = n / Math.Sqrt(l); nr[a] += n; nr[a + 1] += n; nr[a + K + 1] += n; nr[a + K + 2] += n; }
            for (int i = 0; i <= N; i++) { int a = i * (K + 1); V3 n = nr[a] + nr[a + K]; nr[a] = nr[a + K] = n; }
            _m.At(mid + V3.Up * (y0 + height * 0.5)); var part = _m.Part(Mat.Terrain); int first = part.Pos.Count; var col = new C32(60, 0, 215, 0);
            for (int i = 0; i < pos.Length; i++) MeshSet.V(part, pos[i], nr[i].Normalized, V3.Right, -1f, pos[i].x, pos[i].z, new F4(50, 0, 0, 0), col);
            for (int i = 0; i < N; i++) for (int k = 0; k < K; k++)
            {
                int a = first + i * (K + 1) + k, b = a + 1, g = a + K + 1, h = g + 1; V3 pa = pos[a - first], pb = pos[b - first], pg = pos[g - first]; bool turn = V3.Dot(V3.Cross(pb - pa, pg - pa), pa - axis[i]) < 0;
                if (turn) { MeshSet.T(part, a, g, b); MeshSet.T(part, b, g, h); } else { MeshSet.T(part, a, b, g); MeshSet.T(part, b, h, g); }
            }
            for (int e = -1; e <= 1; e += 2) { V3 p = On(x + side.x * half * e, z + side.z * half * e); Solid(new Pose(p + V3.Up * 5, Qd.Look(f, V3.Up)), new V3(foot * 0.6, 7, deep * 0.62)); Around(p.x, p.z, foot * 0.7); }
        }
        private static double Parabola(double t) { double q = 2 * t - 1; return Math.Max(0, 1 - q * q); }

        /// <summary>A hut: a base of stone, a floor of dark timber, a wide roof. yaw: where its front looks; size: metres along the front.</summary>
        public void Hut(double x, double z, double yaw, double size)
        {
            double w = size * 0.5, l = size * 0.42, wall = size * 0.30; double y = -1e9, low = 1e9; DM.SinCos(yaw * DM.DEG, out double s, out double c); V3 f = new V3(s, 0, c), r = new V3(c, 0, -s); for (int i = -1; i <= 1; i++) for (int k = -1; k <= 1; k++) { double h = LandAt(x + r.x * w * i + f.x * l * k, z + r.z * w * i + f.z * l * k); y = Math.Max(y, h); low = Math.Min(low, h); }
            V3 p = new V3(x, y, z); var q = Qd.Look(f, V3.Up); _m.At(p); Kit.Prism(_m, Mat.Concrete, new Pose(new V3(x, low - 0.8, z), q), w + 0.35, l + 0.35, w + 0.2, l + 0.2, y - low + 1.9, 0.12, Kit.Grey(0.8)); V3 b = p + V3.Up * 1.1; C32 wood = new C32(150, 104, 74, 255);
            _m.Box(Mat.Bark, new Pose(b + V3.Up * (wall * 0.5), q), new V3(w, wall * 0.5, l), wood); double rise = l * 0.62, eave = 1.25; V3 top = b + V3.Up * (wall + rise);
            for (int e = -1; e <= 1; e += 2)
            {
                // gables, roof halves, windows on the long sides
                V3 g0 = b + V3.Up * wall + r * (e * w) - f * l, g1 = b + V3.Up * wall + r * (e * w) + f * l, g2 = top + r * (e * w); if (e > 0) _m.Tri(Mat.Bark, g0, g2, g1, wood); else _m.Tri(Mat.Bark, g1, g2, g0, wood);
                V3 down = (f * (e * l) - V3.Up * rise).Normalized, mid = (top + b + V3.Up * wall + f * (e * l)) * 0.5 + down * (eave * 0.5) + V3.Up * 0.16; _m.Box(Mat.PanelDark, new Pose(mid, Qd.Look(down, V3.Cross(down, r) * e)), new V3(w + 0.9, 0.14, Math.Sqrt(l * l + rise * rise) * 0.5 + eave * 0.5), Kit.Grey(0.85));
                for (int k = -1; k <= 1; k++) if (e < 0 || k != 0) _m.Box(Mat.LightWhite, new Pose(b + V3.Up * (wall * 0.52) + r * (k * w * 0.6) + f * (e * (l + 0.02)), q), new V3(w * 0.13, wall * 0.17, 0.03), new C32(255, 214, 150, 255));
            }
            _m.Box(Mat.PanelAccent, new Pose(b + V3.Up * (wall * 0.36) + f * (l + 0.03), q), new V3(w * 0.13, wall * 0.36, 0.05), Accent); Solid(new Pose(b + V3.Up * (wall * 0.4), q), new V3(w + 0.2, wall * 0.5 + 1.2, l + 0.2)); Around(x, z, Math.Max(w, l) + 0.6);
        }

        /// <summary>A stake that marks the edge of a way through snow. Nothing one could be stopped by.</summary>
        public void Stake(double x, double z, bool other = false, double h = 2.6)
        {
            V3 p = On(x, z, -0.3); _m.At(p); C32 col = other ? Accent2 : Accent; for (int i = 0; i < 4; i++) _m.Tube(Mat.PanelLight, p + V3.Up * ((h + 0.3) * i / 4), p + V3.Up * ((h + 0.3) * (i + 1) / 4), 0.085, 0.085, 7, (i & 1) == 0 ? Kit.Grey(0.95) : col, false, i == 3);
        }
    }
}
