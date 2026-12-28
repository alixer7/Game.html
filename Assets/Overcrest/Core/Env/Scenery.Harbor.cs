using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    public sealed partial class Scenery
    {
        // ================================================================ Night Harbor

        private readonly List<int> _near = new List<int>();

        private LandSpec HarborLand()
        {
            return new LandSpec { Water = 1.0, Cell = 6, Margin = 60, Quay = (x, z) => false, Far = 3200, Solid = 60, Height = (x, z, g, d) => -6, Paint = (x, z, h, s, d) => new F4(0, 0, 0, 0) };
        }

        private static readonly uint[] BoxColours = { 0xB23A2A, 0x1F5FA8, 0x1C8C86, 0xD98A1F, 0xD7DBE0, 0x6B7480, 0x7A2A66, 0x2E7D4B, 0xC74B2B, 0x24406E };

        private void Container(in V3 p, in Qd q, int colour, bool doors = true)
        {
            C32 c = Kit.Paint(BoxColours[colour % BoxColours.Length], 1.15); var pose = new Pose(p, q); const double L = 6.08, H = 1.29, W = 1.22; V3 P(double x, double y, double z) { return pose.TransformPoint(new V3(x, y, z)); }
            _m.Quad(Mat.Corrugated, P(-W, -H, L), P(-W, H, L), P(-W, H, -L), P(-W, -H, -L), c); _m.Quad(Mat.Corrugated, P(W, -H, -L), P(W, H, -L), P(W, H, L), P(W, -H, L), c); _m.Quad(Mat.Corrugated, P(-W, -H, -L), P(-W, H, -L), P(W, H, -L), P(W, -H, -L), c); _m.Quad(Mat.Corrugated, P(W, -H, L), P(W, H, L), P(-W, H, L), P(-W, -H, L), c); _m.Quad(Mat.Corrugated, P(-W, H, -L), P(-W, H, L), P(W, H, L), P(W, H, -L), c);
        }

        private void Stack(in V3 p, in Qd q, int high, Rng r, bool solid)
        {
            _m.At(p); int c = r.Range(0, 10); for (int i = 0; i < high; i++) { if (r.Chance(0.62)) c = r.Range(0, 10); Container(p + V3.Up * (1.31 + i * 2.62) + q * new V3(r.Range(-0.05, 0.05), 0, r.Range(-0.1, 0.1)), q, c); }
            if (solid) _b.Collision.Box(new Pose(p + V3.Up * (high * 1.31), q), new V3(1.22, high * 1.31, 6.08), Surf.Barrier);
        }

        /// <summary>Everything on the quays is placed by the track itself; around them lie the water and the city across it.</summary>
        private void Harbor() { Works(); Skyline(); Buoys(new Rng(_seed + 9)); }

        /// <summary>Ship to shore gantry crane; the boom points along forward.</summary>
        private void Crane(in V3 p, double yaw, double h, double X = 8.5, double Z = 10)
        {
            _m.At(p); var q = Qd.AxisAngle(V3.Up, yaw); V3 o = p; V3 P(double x, double y, double z) { return o + q * new V3(x, y, z); } V3 f = q.Forward, u = V3.Up; C32 c = Kit.W;
            for (int i = -1; i <= 1; i += 2)
            {
                for (int k = -1; k <= 1; k += 2) { _m.Beam(Mat.PanelAccent, P(i * X, 0, k * Z), P(i * X * 0.86, h * 0.72, k * Z * 0.86), f, 1.3, 1.5, c, 0.16); _m.Bevel(Mat.PanelDark, new Pose(P(i * X, 0.7, k * Z), q), new V3(1.1, 0.7, 2.6), 0.2, c); _b.Collision.Box(new Pose(P(i * X, 4, k * Z), q), new V3(1.0, 5, 1.6), Surf.Barrier); }
                _m.Beam(Mat.PanelAccent, P(i * X * 0.96, h * 0.24, -Z), P(i * X * 0.96, h * 0.24, Z), u, 1.0, 1.3, c, 0.12); _m.Beam(Mat.PanelAccent, P(i * X * 0.95, h * 0.25, -Z), P(i * X * 0.87, h * 0.71, Z * 0.88), u, 0.6, 0.6, c); _m.Beam(Mat.PanelAccent, P(i * 3.2, h * 0.76, -Z * 2.4), P(i * 3.2, h * 0.76, h * 0.95), u, 1.0, 1.7, c, 0.14); _m.Beam(Mat.LightAccent, P(i * 3.75, h * 0.76, -Z * 2.4), P(i * 3.75, h * 0.76, h * 0.95), u, 0.05, 0.22, c);
                _m.Beam(Mat.PanelAccent, P(i * X * 0.86, h * 0.72, Z * 0.86), P(i * 1.6, h * 1.12, 2), u, 0.8, 0.9, c); _m.Beam(Mat.PanelAccent, P(i * X * 0.86, h * 0.72, -Z * 0.86), P(i * 1.6, h * 1.12, 2), u, 0.7, 0.8, c); _m.Beam(Mat.Steel, P(i * 1.6, h * 1.12, 2), P(i * 3.2, h * 0.79, h * 0.9), u, 0.24, 0.24, c); _m.Beam(Mat.Steel, P(i * 1.6, h * 1.12, 2), P(i * 3.2, h * 0.79, h * 0.5), u, 0.24, 0.24, c); _m.Beam(Mat.Steel, P(i * 1.6, h * 1.12, 2), P(i * 3.2, h * 0.79, -Z * 2.2), u, 0.24, 0.24, c);
            }
            for (int k = -1; k <= 1; k += 2) _m.Beam(Mat.PanelAccent, P(-X * 0.86, h * 0.72, k * Z * 0.86), P(X * 0.86, h * 0.72, k * Z * 0.86), u, 1.1, 1.5, c, 0.12); for (double z = -Z * 2.2; z < h * 0.95; z += 6) _m.Beam(Mat.PanelDark, P(-3.2, h * 0.76, z), P(3.2, h * 0.76, z), u, 0.4, 0.5, c);
            Kit.Prism(_m, Mat.PanelLight, new Pose(P(0, h * 0.785, -Z * 1.8), q), 2.8, 4.4, 2.8, 4.4, 4, 0.3, c); Kit.Prism(_m, Mat.Facade, new Pose(P(4.6, h * 0.66, Z * 0.9), q), 1.1, 1.4, 1.2, 1.7, 2.4, 0.2, Kit.Grey(0.4)); _m.Box(Mat.Holo, new Pose(P(0, h * 1.12 + 0.6, 2), q), new V3(0.5, 0.5, 0.5), c); Kit.Board(_m, Mat.Screen, new Pose(P(-3.95, h * 0.76, h * 0.42), q * Qd.AxisAngle(u, -DM.HALF_PI)), 13, 2.0, Signs.Name, Accent2, 0.1); Kit.Board(_m, Mat.Screen, new Pose(P(3.95, h * 0.76, h * 0.42), q * Qd.AxisAngle(u, DM.HALF_PI)), 13, 2.0, Signs.Name, Accent2, 0.1);
            V3 hook = P(0, h * 0.735, h * 0.42); _m.Bevel(Mat.PanelDark, new Pose(hook, q), new V3(2.8, 0.8, 2.2), 0.2, c); for (int i = 0; i < 4; i++) { V3 a = hook + q * new V3((i & 1) == 0 ? -1 : 1, 0, i < 2 ? -2 : 2); _m.Beam(Mat.Rubber, a, a - u * 8, f, 0.07, 0.07, c); } _m.Bevel(Mat.Hazard, new Pose(hook - u * 8, q), new V3(1.2, 0.3, 5.9), 0.1, c); Container(hook - u * 9.6, q, (int)(Math.Abs(yaw) * 10 + 13) & 7);
            for (int k = -1; k <= 1; k += 2) { V3 lp = P(0, h * 0.70, k * Z); _m.Box(Mat.LightWhite, new Pose(lp, q), new V3(1.4, 0.06, 0.4), c); _d.Lamps.Add(new Lamp(lp - u * 0.4, -u, new F4(2.0f, 2.1f, 2.3f, 1), 62, h * 1.3)); }
        }

        /// <summary>Warehouse with roller doors, a lit office strip and a neon sign towards forward.</summary>
        private void Shed(in V3 p, double yaw, double hx, double hz, double h, int banner)
        {
            _m.At(p); var q = Qd.AxisAngle(V3.Up, yaw); double g = p.y; for (int i = 0; i < 4; i++) { V3 k = p + q * new V3((i & 1) == 0 ? -hx : hx, 0, i < 2 ? -hz : hz); g = Math.Min(g, Math.Max(_land.At(k.x, k.z), 0)); } var o = new Pose(new V3(p.x, g - 0.3, p.z), q); double H = h + p.y - g; V3 P(double x, double y, double z) { return o.TransformPoint(new V3(x, y, z)); }
            C32 wall = Kit.Paint(0x5A6470, 1.1), roof = Kit.Paint(0x3A4048, 1.1); int bays = Math.Max(2, (int)Math.Round(hz * 2 / 8.5)); double bz = hz * 2 / bays, rise = 2.6;
            for (int s = -1; s <= 1; s += 2) { _m.Quad(Mat.Corrugated, P(s * hx, 0, -s * hz), P(s * hx, H, -s * hz), P(s * hx, H, s * hz), P(s * hx, 0, s * hz), wall); _m.Quad(Mat.Corrugated, P(-s * hx, 0, -s * hz), P(-s * hx, H, -s * hz), P(s * hx, H, -s * hz), P(s * hx, 0, -s * hz), wall); }
            for (int b = 0; b < bays; b++)
            {
                double z0 = -hz + b * bz, z1 = z0 + bz; _m.Quad(Mat.Corrugated, P(-hx, H, z0), P(-hx, H + rise, z1), P(hx, H + rise, z1), P(hx, H, z0), roof); _m.Quad(Mat.Facade, P(hx, H, z1), P(hx, H + rise, z1), P(-hx, H + rise, z1), P(-hx, H, z1), Kit.Grey(0.3), b * 7, 0.4); for (int s = -1; s <= 1; s += 2) { V3 a = P(s * hx, H, z0), d = P(s * hx, H, z1), t = P(s * hx, H + rise, z1); if (s < 0) _m.Tri(Mat.Corrugated, d, t, a, wall); else _m.Tri(Mat.Corrugated, a, t, d, wall); }
                for (int s = -1; s <= 1; s += 2) { double x = s * (hx + 0.04), c = (z0 + z1) * 0.5; V3 a = P(x, 0.2, c - s * 2.4), e = P(x, 4.8, c - s * 2.4), f = P(x, 4.8, c + s * 2.4), d = P(x, 0.2, c + s * 2.4); _m.Quad(((b + banner) & 1) == 0 ? Mat.Hazard : Mat.PanelDark, a, e, f, d, Kit.W); V3 l = P(s * (hx + 0.5), 5.6, c); _m.Box(Mat.LightWhite, new Pose(l, q), new V3(0.3, 0.05, 1.2), Kit.W); _d.Lamps.Add(new Lamp(l - V3.Up * 0.15 + q * new V3(s * 0.5, 0, 0), -V3.Up, b % 2 == 0 ? new F4(1.1f, 0.72f, 0.38f, 1) : new F4(2.2f, 4.2f, 5.4f, 1), 75, 17)); }
            }
            Kit.Board(_m, Mat.Screen, new Pose(P(hx + 0.4, H - 1.9, 0), q * Qd.AxisAngle(V3.Up, DM.HALF_PI)), 14, 3.4, Signs.Banner(banner), Kit.W, 0.3); Kit.Board(_m, Mat.Screen, new Pose(P(-hx - 0.4, H - 1.9, 0), q * Qd.AxisAngle(V3.Up, -DM.HALF_PI)), 14, 3.4, Signs.Banner(banner + 1), Kit.W, 0.3); Kit.Board(_m, Mat.Screen, new Pose(P(0, H - 1.6, -hz - 0.4), q * Qd.AxisAngle(V3.Up, DM.PI)), 12, 2.9, Signs.Banner(banner + 2), Kit.W, 0.3);
            _b.Collision.Box(new Pose(P(0, H * 0.5, 0), q), new V3(hx, H * 0.5, hz), Surf.Barrier);
        }

        /// <summary>The city across the water.</summary>
        private void Skyline()
        {
            var r = new Rng(_seed + 21); V3 c = (_d.Min + _d.Max) * 0.5; double span = Math.Max(_d.Max.x - _d.Min.x, _d.Max.z - _d.Min.z) * 0.5;
            for (int arc = 0; arc < 2; arc++)
            {
                double a0 = arc == 0 ? 0.25 : 2.3, a1 = arc == 0 ? 2.0 : 3.9, R0 = span + 460; int n = arc == 0 ? 78 : 58; V3 prev = V3.Zero;
                for (int i = 0; i <= 20; i++) { double a = DM.Lerp(a0, a1, i / 20.0); DM.SinCos(a, out double s, out double co); V3 q = c + new V3(s * (R0 - 40), 0, co * (R0 - 40)), q2 = c + new V3(s * (R0 + 900), 0, co * (R0 + 900)); if (i > 0) { _m.At(q); V3 y = V3.Up * 3.2, p2 = prev + (prev - c).Normalized * 940; p2.y = 0; V3 b0 = new V3(prev.x, 0, prev.z), b1 = new V3(q.x, 0, q.z); _m.Quad(Mat.Concrete, b0 - V3.Up, b0 + y, b1 + y, b1 - V3.Up, Kit.Grey(0.6)); _m.Quad(Mat.Concrete, b1 - V3.Up, b1 + y, b0 + y, b0 - V3.Up, Kit.Grey(0.6)); _m.Quad(Mat.Concrete, b0 + y, p2 + y, new V3(q2.x, 3.2, q2.z), b1 + y, Kit.Grey(0.12)); _m.Quad(Mat.Concrete, b1 + y, new V3(q2.x, 3.2, q2.z), p2 + y, b0 + y, Kit.Grey(0.12)); _m.Beam(Mat.LightWhite, b0 + V3.Up * 3.6, b1 + V3.Up * 3.6, V3.Up, 0.5, 0.5, Kit.Paint(0xFFB45A, 0.5)); } prev = q; }
                for (int i = 0; i < n; i++) { double u = r.Next(), a = DM.Lerp(a0, a1, u), d = R0 + r.Next() * r.Next() * 760; DM.SinCos(a, out double s, out double co); double core = DM.Exp(-DM.Sq((u - 0.45) / 0.22)); double h = r.Range(18, 60) + core * r.Range(20, 190) * r.Next(); Tower(c + new V3(s * d, 3, co * d), a + r.Range(-0.1, 0.1), r.Range(9, 19), r.Range(9, 17), h, r, 0); }
                // Low houses close to the shore: without them the towers seem to float above the water.
                int low = (int)((a1 - a0) * R0 / 34); for (int i = 0; i < low; i++) { double a = DM.Lerp(a0, a1, (i + r.Range(0.2, 0.8)) / low), d = R0 - r.Range(4, 22), h = r.Range(6, 15) + (r.Chance(0.2) ? r.Range(5, 16) : 0), wide = r.Range(13, 21); DM.SinCos(a, out double s, out double co); V3 at = c + new V3(s * d, 3, co * d); _m.At(at); Kit.Prism(_m, Mat.Facade, new Pose(at, Qd.AxisAngle(V3.Up, a)), wide, 9, wide, 9, h, 0.5, C32.From(r.Range(0.35, 1.0), r.Range(0.35, 1.0), r.Range(0.45, 1.0), 1), false); }
            }
        }

        /// <summary>High-rise in one of a few shapes. detail 0 is for the horizon.</summary>
        private void Tower(in V3 p, double yaw, double hx, double hz, double h, Rng r, int detail)
        {
            _m.At(p); var q = Qd.AxisAngle(V3.Up, yaw); C32 c = C32.From(r.Range(0.35, 1.0), r.Range(0.35, 1.0), r.Range(0.45, 1.0), 1); int kind = r.Range(0, 4); double y = 0, ch = kind == 1 ? Math.Min(hx, hz) * 0.5 : 0.6; if (kind == 2 && h > 40) { double h1 = h * r.Range(0.45, 0.65), h2 = h * r.Range(0.15, 0.25); Kit.Prism(_m, Mat.Facade, new Pose(p, q), hx, hz, hx, hz, h1, ch, c, false); Cap(p + V3.Up * h1, q, hx, hz, detail); Kit.Prism(_m, Mat.Facade, new Pose(p + V3.Up * h1, q), hx * 0.74, hz * 0.74, hx * 0.74, hz * 0.74, h2, ch, c, false); Cap(p + V3.Up * (h1 + h2), q, hx * 0.74, hz * 0.74, detail); Kit.Prism(_m, Mat.Facade, new Pose(p + V3.Up * (h1 + h2), q), hx * 0.5, hz * 0.5, hx * 0.5, hz * 0.5, h - h1 - h2, ch, c, false); hx *= 0.5; hz *= 0.5; y = h; }
            else if (kind == 3 && h > 60) { Kit.Prism(_m, Mat.Facade, new Pose(p, q), hx, hz, hx * 0.62, hz * 0.62, h, ch, c, false); hx *= 0.62; hz *= 0.62; y = h; } else { Kit.Prism(_m, Mat.Facade, new Pose(p, q), hx, hz, hx, hz, h, ch, c, false); y = h; }
            Cap(p + V3.Up * y, q, hx, hz, detail); if (h > 70 || r.Chance(0.2)) { double m = r.Range(6, 16) + h * 0.06; _m.Beam(Mat.PanelDark, p + V3.Up * y, p + V3.Up * (y + m), q.Forward, 0.5, 0.5, Kit.W); _m.Box(Mat.LightWhite, new Pose(p + V3.Up * (y + m), q), new V3(0.6, 0.6, 0.6), Kit.Paint(0xFF2A1A, 1)); } if (r.Chance(0.34)) { bool acc = r.Chance(0.5); for (int s = -1; s <= 1; s += 2) _m.Box(acc ? Mat.LightAccent : Mat.Holo, new Pose(p + V3.Up * (y - 0.6) + q * new V3(s * (hx + 0.1), 0, 0), q), new V3(0.12, 0.4, hz), Kit.W); for (int s = -1; s <= 1; s += 2) _m.Box(acc ? Mat.LightAccent : Mat.Holo, new Pose(p + V3.Up * (y - 0.6) + q * new V3(0, 0, s * (hz + 0.1)), q), new V3(hx, 0.4, 0.12), Kit.W); }
        }

        private void Cap(in V3 p, in Qd q, double hx, double hz, int detail)
        {
            Kit.Prism(_m, Mat.PanelDark, new Pose(p - V3.Up * 0.2, q), hx + 0.3, hz + 0.3, hx + 0.3, hz + 0.3, 1.2, 0.5, Kit.Paint(0x9098A4, 1.4)); if (detail > 0) { Kit.Prism(_m, Mat.PanelLight, new Pose(p + V3.Up + q * new V3(hx * 0.3, 0, hz * 0.2), q), hx * 0.4, hz * 0.35, hx * 0.4, hz * 0.35, 3, 0.3, Kit.Grey(0.6)); for (int i = 0; i < 3; i++) _m.Bevel(Mat.Steel, new Pose(p + V3.Up * 1.7 + q * new V3(-hx * 0.5, 0, (i - 1) * hz * 0.4), q), new V3(1.2, 0.7, 1.0), 0.1, Kit.W); }
        }

        private void Buoys(Rng r)
        {
            var m = new MeshSet(); m.Lathe(Mat.PanelAccent, Pose.Identity, new double[] { 0.2, -0.6, 1.1, -0.1, 1.1, 0.4, 0.5, 0.7, 0.28, 2.4, 0.02, 2.5 }, 10, Kit.W); m.Box(Mat.Holo, new Pose(new V3(0, 2.8, 0), Qd.Identity), new V3(0.22, 0.28, 0.22), Kit.W);
            for (int i = 0, k = 0; i < 200 && k < 16; i++) { double x = r.Range(_d.Min.x - 80, _d.Max.x + 80), z = r.Range(_d.Min.z - 80, _d.Max.z + 80); if (_land.At(x, z) > -5 || _field.Distance(x, z, 30) < 16) continue; _d.Props.Add(Bob(m, new V3(x, 1.0, z), 0, 0.25, r.Range(3, 5), r.Next())); k++; }
        }
    }
}
