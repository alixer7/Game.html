using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    /// <summary>What stands in open country, where the land around the road belongs to the race: a town whose street is the track, vineyards, walls of stone.</summary>
    public sealed partial class Scenery
    {
        /// <summary>Metres beside the roads that stay free of trees and rocks. 0 where nobody can leave the road.</summary>
        private double Kept { get { return _b.Open != null ? _b.Open.Near * 0.9 : 0; } }

        /// <summary>
        /// A row of houses along a road between two places, off metres away from its edge. They stand close together, front to the street,
        /// and are as solid as they look.
        /// </summary>
        public void Houses(Road r, double s0, double s1, int side, double off, int seed = 1, double low = 5.6, double high = 9.4)
        {
            var g = new Rng(_seed * 17 + seed); double s = s0;
            while (s < s1 - 6)
            {
                double hx = g.Range(3.6, 5.6), hz = g.Range(3.2, 4.4), h = g.Range(low, high); var n = r.Sample(s + hx); V3 p = n.Point(side * ((side < 0 ? n.WL : n.WR) + off + hz), 0); V3 t = new V3(n.T.x, 0, n.T.z).Normalized;
                House(p, DM.Atan2(t.x, t.z) - DM.HALF_PI, hx, hz, h, g, false, true); s += hx * 2 + (g.Chance(0.3) ? g.Range(2.2, 3.6) : 0.15);
            }
        }

        /// <summary>The bell tower of a town: a tall shaft with a belfry of open arches, a clock and a pointed roof.</summary>
        public void Campanile(double x, double z, double height, double yaw = 0)
        {
            V3 p = On(x, z, -0.6); var q = Qd.AxisAngle(V3.Up, yaw * DM.DEG); double w = height * 0.085, belfry = height * 0.70, top = height * 0.86; _m.At(p + V3.Up * (height * 0.5)); C32 wall = Kit.Paint(0xF1E3CB, 1.3), trim = Kit.Paint(0xC9A57A, 1.15), roof = Kit.Paint(0xC2613F, 1.15);
            Pose At(double y) { return new Pose(p + V3.Up * y, q); }
            Kit.Prism(_m, Mat.Concrete, At(-2), w * 1.3, w * 1.3, w * 1.22, w * 1.22, 5.2, 0.2, Kit.Paint(0xA89A84, 1.1)); Kit.Prism(_m, Mat.Fabric, At(2), w, w, w * 0.94, w * 0.94, belfry - 2, 0.1, wall);
            for (int k = 1; k < 4; k++) _m.Box(Mat.Fabric, At(belfry * k / 4.0 + 1), new V3(w * 1.05, 0.16, w * 1.05), trim); _m.Box(Mat.Fabric, At(belfry), new V3(w * 1.16, 0.34, w * 1.16), trim);
            for (int i = 0; i < 4; i++) _m.Box(Mat.Fabric, new Pose(p + V3.Up * ((belfry + top) * 0.5) + q * new V3((i & 1) == 0 ? -w * 0.74 : w * 0.74, 0, i < 2 ? -w * 0.74 : w * 0.74), q), new V3(w * 0.2, (top - belfry) * 0.5, w * 0.2), wall);
            for (int i = 0; i < 4; i++) { var f = q * Qd.AxisAngle(V3.Up, i * DM.HALF_PI); _m.Box(Mat.Fabric, new Pose(p + V3.Up * (top - height * 0.02) + f * new V3(0, 0, w * 0.74), f), new V3(w * 0.74, height * 0.02, w * 0.2), wall); }
            _m.Lathe(Mat.PanelDark, At(belfry + 0.5), new[] { 0.1, height * 0.10, w * 0.30, height * 0.095, w * 0.36, height * 0.05, w * 0.50, 0.6, w * 0.44, 0.5 }, 16, Kit.Paint(0xB08A3A, 1.0)); _m.Box(Mat.Fabric, At(top + 0.2), new V3(w * 1.14, 0.3, w * 1.14), trim);
            Kit.Prism(_m, Mat.Fabric, At(top + 0.5), w * 1.02, w * 1.02, 0.12, 0.12, height * 0.13, 0.02, roof); _m.Beam(Mat.PanelAccent, p + V3.Up * (height * 0.985), p + V3.Up * (height * 1.05), q.Right, 0.14, 0.14, Kit.W);
            for (int i = 0; i < 4; i++)
            {
                var f = q * Qd.AxisAngle(V3.Up, i * DM.HALF_PI); V3 c = p + V3.Up * (belfry * 0.88) + f * new V3(0, 0, w * 0.965), a = f * V3.Right, u = V3.Up; double k = w * 0.52; _m.Lathe(Mat.Fabric, new Pose(c, Qd.Look(u, f * V3.Forward)), new[] { k, 0, k, 0.12, k * 0.9, 0.14, 0, 0.14 }, 20, Kit.Paint(0xFBF6EA, 1.4));
                V3 face = c + f * new V3(0, 0, 0.17); _m.Beam(Mat.PanelDark, face, face + u * (k * 0.66), f * V3.Forward, 0.12, 0.05, Kit.W); _m.Beam(Mat.PanelDark, face, face + (a * 0.8 + u * 0.3) * (k * 0.5), f * V3.Forward, 0.14, 0.05, Kit.W);
            }
            Solid(new Pose(p + V3.Up * 5, q), new V3(w * 1.3, 7, w * 1.3)); Around(x, z, w * 1.6);
        }

        /// <summary>
        /// A town gate across a road: two square towers, and between them an arch with a walk on top. left and right: where the
        /// opening begins and ends, in metres to the right of the middle of the road.
        /// </summary>
        public void TownGate(Road r, double s, double left, double right, double height = 13)
        {
            var n = r.Sample(s); V3 f = new V3(n.T.x, 0, n.T.z).Normalized, side = V3.Cross(V3.Up, f); var q = Qd.Look(f, V3.Up); double half = 2.5, clear = height * 0.58; C32 wall = Kit.Paint(0xE9D9BD, 1.25), trim = Kit.Paint(0xB9976C, 1.1), roof = Kit.Paint(0xC2613F, 1.15); double y = 1e9; var foot = new V3[2];
            for (int e = 0; e < 2; e++) { V3 c = n.P + side * (e == 0 ? left - half : right + half); foot[e] = On(c.x, c.z); y = Math.Min(y, foot[e].y); }
            for (int e = 0; e < 2; e++)
            {
                V3 c = new V3(foot[e].x, y, foot[e].z); _m.At(c); Kit.Prism(_m, Mat.Concrete, new Pose(c - V3.Up * 2.5, q), half + 0.3, half + 0.3, half + 0.2, half + 0.2, 3.9, 0.12, Kit.Paint(0xA89A84, 1.1)); Kit.Prism(_m, Mat.Fabric, new Pose(c + V3.Up * 1.2, q), half, half, half * 0.95, half * 0.95, height - 1.2, 0.1, wall);
                _m.Box(Mat.Fabric, new Pose(c + V3.Up * height, q), new V3(half * 1.14, 0.3, half * 1.14), trim); Kit.Prism(_m, Mat.Fabric, new Pose(c + V3.Up * (height + 0.3), q), half * 1.12, half * 1.12, 0.2, 0.2, 3.0, 0.03, roof);
                for (int g = -1; g <= 1; g += 2) { V3 w = c + V3.Up * (height * 0.72) + f * (g * (half * 0.96 + 0.03)); _m.Box(Mat.PanelDark, new Pose(w, q), new V3(0.34, 0.75, 0.05), Kit.W); }
                Solid(new Pose(c + V3.Up * 3, q), new V3(half + 0.25, 4, half + 0.25)); Around(c.x, c.z, half * 1.25);
            }
            // the arch: stones around a half round opening, the wall above it, a walk with a parapet
            V3 mid = new V3((foot[0].x + foot[1].x) * 0.5, y, (foot[0].z + foot[1].z) * 0.5); double open = (right - left) * 0.5, rise = Math.Min(open, height * 0.8 - clear), deck = clear + rise + 0.9; const int N = 12; _m.At(mid + V3.Up * clear); V3 In(int i, double k) { DM.SinCos(-DM.HALF_PI + DM.PI * i / N, out double sn, out double cs); return mid + side * (sn * (open + k)) + V3.Up * (clear + cs * (rise + k)); }
            for (int g = -1; g <= 1; g += 2) for (int i = 0; i < N; i++)
            {
                V3 a = In(i, 0) + f * (1.3 * g), b = In(i + 1, 0) + f * (1.3 * g), d = new V3(b.x, y + deck, b.z), c = new V3(a.x, y + deck, a.z); if (g < 0) { _m.Quad(Mat.Fabric, a, c, d, b, wall); } else { _m.Quad(Mat.Fabric, b, d, c, a, wall); }
                V3 a2 = In(i, 0.55) + f * (1.36 * g), b2 = In(i + 1, 0.55) + f * (1.36 * g), a1 = In(i, 0) + f * (1.36 * g), b1 = In(i + 1, 0) + f * (1.36 * g); if (g < 0) _m.Quad(Mat.Fabric, a1, a2, b2, b1, trim); else _m.Quad(Mat.Fabric, b1, b2, a2, a1, trim);
                if (g > 0) _m.Quad(Mat.Fabric, In(i, 0) - f * 1.3, In(i, 0) + f * 1.3, In(i + 1, 0) + f * 1.3, In(i + 1, 0) - f * 1.3, trim);
            }
            _m.Box(Mat.Fabric, new Pose(mid + V3.Up * (deck + 0.15), q), new V3(open + 0.4, 0.18, 1.6), trim); for (int g = -1; g <= 1; g += 2) for (double x = -open + 0.5; x < open; x += 1.5) _m.Box(Mat.Fabric, new Pose(mid + V3.Up * (deck + 0.75) + side * x + f * (g * 1.35), q), new V3(0.46, 0.45, 0.2), wall);
        }

        /// <summary>
        /// An avalanche gallery along a road: a wall on the side of the mountain (hill -1 left, 1 right), columns behind a low wall on the
        /// other, and a roof of concrete that carries the snow across. left and right: metres from the middle of the road to its sides.
        /// </summary>
        public void Gallery(Road r, double s0, double s1, int hill, double left, double right, double height = 8.4)
        {
            int n = Math.Max(1, (int)Math.Round((s1 - s0) / 7.5)); double step = (s1 - s0) / n; C32 wall = Kit.Paint(0xC9C6BE, 1.15), dark = Kit.Paint(0x8F8C86, 1.0), snow = Kit.Grey(1.05); var a = new V3[2, n + 1]; var up = new double[2]; for (int e = 0; e < 2; e++) up[e] = height + (e == (hill < 0 ? 0 : 1) ? 1.5 : 0);
            for (int i = 0; i <= n; i++) { var q = r.Sample(s0 + i * step); V3 o = new V3(q.R.x, 0, q.R.z).Normalized; a[0, i] = q.P - o * left; a[1, i] = q.P + o * right; }
            int h = hill < 0 ? 0 : 1, v = 1 - h; V3 Y(double y) { return V3.Up * y; } void Face(Mat m, in V3 p, in V3 q, in V3 s, in V3 t, C32 c, bool turn) { if (turn) _m.Quad(m, p, t, s, q, c); else _m.Quad(m, p, q, s, t, c); }
            for (int i = 0; i < n; i++)
            {
                V3 l0 = a[0, i], l1 = a[0, i + 1], r0 = a[1, i], r1 = a[1, i + 1], mid = (l0 + l1 + r0 + r1) * 0.25, f = (l1 - l0 + r1 - r0).Normalized, side = (r0 - l0 + r1 - l1).Normalized; _m.At(mid + Y(height));
                V3 L0 = l0 - side * 0.8, L1 = l1 - side * 0.8, R0 = r0 + side * 1.2, R1 = r1 + side * 1.2;
                Face(Mat.Concrete, L0 + Y(up[0]), R0 + Y(up[1]), R1 + Y(up[1]), L1 + Y(up[0]), dark, false); Face(Mat.Fabric, L0 + Y(up[0] + 0.9), L1 + Y(up[0] + 0.9), R1 + Y(up[1] + 0.9), R0 + Y(up[1] + 0.9), snow, false);
                Face(Mat.Concrete, L0 + Y(up[0]), L1 + Y(up[0]), L1 + Y(up[0] + 0.9), L0 + Y(up[0] + 0.9), wall, false); Face(Mat.Concrete, R1 + Y(up[1]), R0 + Y(up[1]), R0 + Y(up[1] + 0.9), R1 + Y(up[1] + 0.9), wall, false);
                if (i == 0) Face(Mat.Concrete, R0 + Y(up[1]), L0 + Y(up[0]), L0 + Y(up[0] + 0.9), R0 + Y(up[1] + 0.9), wall, false); if (i == n - 1) Face(Mat.Concrete, L1 + Y(up[0]), R1 + Y(up[1]), R1 + Y(up[1] + 0.9), L1 + Y(up[0] + 0.9), wall, false);
                // the side of the mountain: a wall with a stripe; the other: a parapet, and a column at every bay
                V3 w0 = a[h, i], w1 = a[h, i + 1], c0 = a[v, i], c1 = a[v, i + 1], outH = side * (h == 0 ? -1 : 1), outV = -outH; bool t = h == 1; Face(Mat.Concrete, w0 - Y(1), w0 + Y(up[h]), w1 + Y(up[h]), w1 - Y(1), wall, t); Face(Mat.PanelAccent, w0 - outH * 0.03 + Y(1.5), w0 - outH * 0.03 + Y(1.9), w1 - outH * 0.03 + Y(1.9), w1 - outH * 0.03 + Y(1.5), Kit.W, t);
                Face(Mat.Concrete, w1 + outH * 0.7 - Y(3), w1 + outH * 0.7 + Y(up[h]), w0 + outH * 0.7 + Y(up[h]), w0 + outH * 0.7 - Y(3), wall, t);
                _m.Beam(Mat.Concrete, (c0 + outV * 0.35) + Y(-0.6), (c0 + outV * 0.35) + Y(up[v] + 0.1), f, 0.7, 0.9, wall); if (i == n - 1) _m.Beam(Mat.Concrete, (c1 + outV * 0.35) + Y(-0.6), (c1 + outV * 0.35) + Y(up[v] + 0.1), f, 0.7, 0.9, wall);
                var q = Qd.Look(f, V3.Up); double half = (r1 - r0).Length * 0.25 + (l1 - l0).Length * 0.25 + 0.15; _m.Box(Mat.Concrete, new Pose((c0 + c1) * 0.5 + outV * 0.25 + Y(0.25), q), new V3(0.25, 0.85, half), wall);
                _m.Box(Mat.LightWhite, new Pose(Lerp3(w0, w1, 0.5) - outH * 1.2 + Y(up[h] - 0.35), q), new V3(0.12, 0.06, 1.1), Kit.Paint(0xFFE2B8, 0.9));
                Solid(new Pose((w0 + w1) * 0.5 + outH * 0.5 + Y(up[h] * 0.5), q), new V3(0.5, up[h] * 0.5 + 1, half)); Solid(new Pose((c0 + c1) * 0.5 + outV * 0.35 + Y(0.3), q), new V3(0.35, 0.9, half)); Solid(new Pose(mid + Y(height + 1.4), q), new V3((left + right) * 0.5 + 1, 0.3, half));
            }
        }
        private static V3 Lerp3(in V3 a, in V3 b, double t) { return a + (b - a) * t; }

        /// <summary>Rows of vines along a road between two places, on the hillside beside the race's own land.</summary>
        public void Vines(Road road, double s0, double s1, int side, double from, int rows, double gap = 3.2)
        {
            var r = new Rng(_seed * 31 + (int)s0 + side); const double Step = 2.6;
            for (int k = 0; k < rows; k++) for (double s = s0 + r.Range(0, Step); s < s1; s += Step)
            {
                var n = road.Sample(s); V3 p = n.Point(side * ((side < 0 ? n.WL : n.WR) + from + k * gap), 0); if (_field.Distance(p.x, p.z, 12) < 8 || LandNormal(p.x, p.z).y < 0.79) continue; p.y = LandAt(p.x, p.z); _m.At(p); Plants.Vine(_m, p, new V3(n.T.x, 0, n.T.z).Normalized, r.Range(1.15, 1.5), r);
            }
        }

        /// <summary>What a designer placed on the land, and the flags along the bends.</summary>
        private void Works() { if (_b.Open == null) return; foreach (var f in _d.Ground.Works) f(this); BendFlags(); }
    }
}
