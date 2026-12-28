using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    public sealed partial class Scenery
    {
        // ================================================================ Azure Coast

        private void Coast()
        {
            CoastNature(); Venue(); if (_b.Open != null) { Works(); Shipping(); return; }
            // lighthouse on the headland, visible from the start straight
            for (double x = -240; x < 60; x += 4) if (_land.At(x, 262) > 13) { V3 p = new V3(x + 12, 0, 262); p.y = _land.At(p.x, p.z); if (_field.Distance(p.x, p.z, 40) > 16) Lighthouse(p, 27); break; }
            var r = new Rng(_seed + 77); for (int i = 0; i < 8; i++) { double z = -150 + i * 150 + r.Range(-40, 40), x = _d.Max.x + 620 + r.Range(0, 420) + 180 * DM.Sin(i * 1.7); Turbine(new V3(x, _land.At(x, z), z), r.Range(58, 74), -2.2 + r.Range(-0.25, 0.25)); }
            for (int i = 0, n = 0; i < 60 && n < 9; i++) { double x = r.Range(-620, -110), z = r.Range(-200, 900); if (_land.At(x, z) > -5) continue; Boat(new V3(x, 0.05, z), r.Range(0, DM.TAU)); n++; }
            Village(new V3(120, 0, 440), 105, 44, 5); Village(new V3(860, 0, 560), 150, 40, 9);
        }

        /// <summary>What lies around the race's own land: turbines on the ridge, boats on the water, a town further inland.</summary>
        private void Shipping()
        {
            var r = new Rng(_seed + 77); for (int i = 0; i < 8; i++) { double z = _d.Min.z + (i - 0.5) * 140 + r.Range(-40, 40), x = _d.Max.x + 560 + r.Range(0, 420) + 180 * DM.Sin(i * 1.7); Turbine(new V3(x, _land.At(x, z), z), r.Range(58, 74), -2.2 + r.Range(-0.25, 0.25)); }
            for (int i = 0, n = 0; i < 160 && n < 14; i++) { double x = r.Range(_d.Min.x - 380, _d.Max.x + 60), z = r.Range(_d.Min.z - 160, _d.Max.z + 260); if (_land.At(x, z) > -4.2 || _field.Distance(x, z, 60) < 50) continue; Boat(new V3(x, 0.05, z), r.Range(0, DM.TAU)); n++; }
            Village(new V3(_d.Max.x + 380, 0, (_d.Min.z + _d.Max.z) * 0.5 + 90), 150, 40, 9);
        }

        private void Lighthouse(in V3 p, double h)
        {
            _m.At(p); var o = new Pose(p - V3.Up * 1.5, Qd.Identity); double r = h * 0.115; Kit.Prism(_m, Mat.Concrete, new Pose(p - V3.Up * 3, Qd.Identity), r * 2.1, r * 2.1, r * 1.9, r * 1.9, 4.0, 0.8, Kit.W); int N = 6;
            for (int i = 0; i < N; i++) { double a = i / (double)N, b = (i + 1) / (double)N, ra = r * (1 - 0.36 * a), rb = r * (1 - 0.36 * b); _m.Lathe(Mat.PanelLight, o, new double[] { ra, 1 + a * h, rb, 1 + b * h }, 20, (i & 1) == 1 ? Kit.Paint(0xE8432F, 1.2) : Kit.W, true); }
            double y = h + 1, g = r * 0.64; _m.Lathe(Mat.PanelDark, o, new double[] { g, y - 0.5, g * 1.55, y, g * 1.55, y + 0.3, 0.01, y + 0.3 }, 20, Kit.W, true); for (int i = 0; i < 12; i++) { DM.SinCos(i * DM.TAU / 12, out double s, out double c); V3 q = p + new V3(s * g * 1.5, y - 1.2, c * g * 1.5); _m.Beam(Mat.Steel, q, q + V3.Up * 1.1, V3.Right, 0.06, 0.06, Kit.W); DM.SinCos((i + 1) * DM.TAU / 12, out double s2, out double c2); _m.Beam(Mat.Steel, q + V3.Up * 1.1, p + new V3(s2 * g * 1.5, y - 0.1, c2 * g * 1.5), V3.Up, 0.06, 0.06, Kit.W); }
            _m.Lathe(Mat.LightWhite, o, new double[] { g * 0.55, y + 0.5, g * 0.62, y + 1.6, g * 0.55, y + 2.6 }, 12, Kit.W); _m.Lathe(Mat.Glass, o, new double[] { g * 0.95, y + 0.3, g * 0.95, y + 3.0 }, 12, Kit.W, true); _m.Lathe(Mat.PanelAccent, o, new double[] { g * 1.12, y + 3.0, g * 0.75, y + 3.9, 0.12, y + 4.8, 0.05, y + 6.6 }, 16, Kit.W);
            House(p + new V3(9, 0, 3), 0.4, 4.2, 3.2, 3.6, new Rng(5));
        }

        private static readonly uint[] Shutters = { 0x3E6E8Cu, 0x55794Eu, 0x7A4B35u, 0x8FA6A0u, 0x2F4F6Bu };

        /// <summary>A plastered house with a stone foot, rows of tiles, windows with shutters, a door, a chimney and sometimes a lower wing.</summary>
        private void House(V3 p, double yaw, double hx, double hz, double h, Rng r, bool wing = true, bool solid = false)
        {
            p.y = LandAt(p.x, p.z); double low = p.y, high = p.y; for (int i = 0; i < 4; i++) { V3 c = p + Qd.AxisAngle(V3.Up, yaw) * new V3((i & 1) == 0 ? -hx : hx, 0, i < 2 ? -hz : hz); double g = LandAt(c.x, c.z); low = Math.Min(low, g); high = Math.Max(high, g); }
            if (solid) { p.y = high; Solid(new Pose(new V3(p.x, (low + p.y + h) * 0.5, p.z), Qd.AxisAngle(V3.Up, yaw)), new V3(hx, (p.y + h - low) * 0.5 + 0.5, hz)); for (int i = -1; i <= 1; i++) { V3 c = p + Qd.AxisAngle(V3.Up, yaw) * new V3(hx * 0.62 * i, 0, 0); Around(c.x, c.z, hz); } }
            _m.At(p); var q = Qd.AxisAngle(V3.Up, yaw); C32 wall = Kit.Paint(r.Chance(0.6) ? 0xEFE8DAu : r.Chance(0.5) ? 0xEBD9BAu : 0xE2BE9Bu, 1.3), stone = Kit.Paint(0xA89A84u, 1.1), wood = Kit.Paint(Shutters[(int)(r.Next() * Shutters.Length) % Shutters.Length], 1.15), frame = Kit.Paint(0xF6F2E8u, 1.35); uint tile = r.Chance(0.5) ? 0xA9583Bu : r.Chance(0.5) ? 0x9C5038u : 0xB26C48u;
            double y0 = low - 0.5, top = p.y + h, ov = 0.38, rise = hz * r.Range(0.42, 0.56), slope = rise / hz;
            V3 P(double x, double y, double z) { return new V3(p.x, y, p.z) + q * new V3(x, 0, z); }
            for (int s = -1; s <= 1; s += 2)
            {
                _m.Quad(Mat.Fabric, P(-hx * s, y0, -hz * s), P(-hx * s, top, -hz * s), P(hx * s, top, -hz * s), P(hx * s, y0, -hz * s), wall);
                _m.Quad(Mat.Fabric, P(hx * s, y0, -hz * s), P(hx * s, top, -hz * s), P(hx * s, top, hz * s), P(hx * s, y0, hz * s), wall); _m.Tri(Mat.Fabric, P(hx * s, top, -hz * s), P(hx * s, top + rise, 0), P(hx * s, top, hz * s), wall);
                // the foot of the wall
                double f0 = p.y + 0.55, o = 0.07; _m.Quad(Mat.Concrete, P(-(hx + o) * s, y0, -(hz + o) * s), P(-(hx + o) * s, f0, -(hz + o) * s), P((hx + o) * s, f0, -(hz + o) * s), P((hx + o) * s, y0, -(hz + o) * s), stone); _m.Quad(Mat.Concrete, P((hx + o) * s, y0, -(hz + o) * s), P((hx + o) * s, f0, -(hz + o) * s), P((hx + o) * s, f0, (hz + o) * s), P((hx + o) * s, y0, (hz + o) * s), stone);
                // rows of tiles, each lying on the one below
                const int rows = 7; double ex = hx + ov, ez = hz + ov, y1 = top - ov * slope;
                for (int k = 0; k < rows; k++)
                {
                    double a = k / (double)rows, b = (k + 1) / (double)rows, za = ez * (1 - a), zb = ez * (1 - b), ya = y1 + (top + rise - y1) * a, yb = y1 + (top + rise - y1) * b; C32 col = Kit.Paint(tile, 1.12 * r.Range(0.88, 1.1));
                    _m.Quad(Mat.Fabric, P(-ex * s, ya + 0.13, -za * s), P(-ex * s, yb + 0.03, -zb * s), P(ex * s, yb + 0.03, -zb * s), P(ex * s, ya + 0.13, -za * s), col);
                    _m.Quad(Mat.Fabric, P(-ex * s, ya + 0.0, -za * s), P(-ex * s, ya + 0.13, -za * s), P(ex * s, ya + 0.13, -za * s), P(ex * s, ya + 0.0, -za * s), Kit.Paint(tile, 0.62));
                }
                // the edge of the roof over the gable, and the boards below the eaves
                _m.Beam(Mat.Fabric, P(ex * s, y1, -ez), P(ex * s, top + rise, 0), V3.Up, 0.12, 0.2, frame); _m.Beam(Mat.Fabric, P(ex * s, y1, ez), P(ex * s, top + rise, 0), V3.Up, 0.12, 0.2, frame);
                _m.Quad(Mat.Fabric, P(ex * s, y1, -ez * s), P(ex * s, y1, -(hz - 0.02) * s), P(-ex * s, y1, -(hz - 0.02) * s), P(-ex * s, y1, -ez * s), frame);
                int floors = h > 8 ? 3 : h > 5 ? 2 : 1, n = Math.Max(1, (int)(hx / 1.5)), door = s < 0 ? (int)(r.Next() * n) % n : -1;
                for (int f = 0; f < floors; f++) for (int i = 0; i < n; i++)
                {
                    double x = -hx + (i + 0.5) * 2 * hx / n, y = p.y + 0.95 + f * 2.8; if (f == 0 && i == door) { Pane(x, p.y + 0.05, -(hz + 0.03), s, 0.52, 2.15, wood, frame); _m.Box(Mat.Concrete, new Pose(P(x * s, p.y - 0.1, -(hz + 0.6) * s), q), new V3(0.9, 0.16, 0.6), stone); continue; }
                    if (r.Chance(0.12)) continue; Window(x, y, -(hz + 0.03), s);
                }
                if (r.Chance(0.75)) for (int f = 0; f < floors; f++) Gable(p.y + 0.95 + f * 2.8, s);
            }
            _m.Beam(Mat.Fabric, P(-hx - ov, top + rise + 0.06, 0), P(hx + ov, top + rise + 0.06, 0), V3.Up, 0.34, 0.2, Kit.Paint(tile, 0.95));
            { double cx = hx * r.Range(-0.6, 0.6), cz = hz * 0.35 * (r.Chance(0.5) ? 1 : -1), cy = top + rise * 0.65; _m.Box(Mat.Fabric, new Pose(P(cx, cy + 0.75, cz), q), new V3(0.34, 0.95, 0.34), wall); _m.Box(Mat.Fabric, new Pose(P(cx, cy + 1.75, cz), q), new V3(0.44, 0.09, 0.44), Kit.Paint(tile, 0.9)); }
            if (wing && r.Chance(0.5)) { double side = r.Chance(0.5) ? 1 : -1, wx = hx * r.Range(0.4, 0.55), wz = hz * r.Range(0.6, 0.78); V3 w = p + q * new V3(side * (hx + wx - 0.1), 0, r.Range(-0.2, 0.2) * hz); if (_field.Distance(w.x, w.z, 40) > 16) House(w, yaw, wx, wz, Math.Max(2.7, h - 2.6), new Rng((int)(r.Next() * 100000)), false); }

            void Pane(double x, double y, double z, int s, double hw, double tall, C32 col, C32 rim)
            {
                double e = 0.09; _m.Quad(Mat.Fabric, P((x - hw - e) * s, y - e, z * s), P((x - hw - e) * s, y + tall + e, z * s), P((x + hw + e) * s, y + tall + e, z * s), P((x + hw + e) * s, y - e, z * s), rim); z -= 0.02;
                _m.Quad(Mat.Fabric, P((x - hw) * s, y, z * s), P((x - hw) * s, y + tall, z * s), P((x + hw) * s, y + tall, z * s), P((x + hw) * s, y, z * s), col);
            }
            void Window(double x, double y, double z, int s)
            {
                double hw = 0.42, tall = 1.3, e = 0.09; _m.Quad(Mat.Fabric, P((x - hw - e) * s, y - e, z * s), P((x - hw - e) * s, y + tall + e, z * s), P((x + hw + e) * s, y + tall + e, z * s), P((x + hw + e) * s, y - e, z * s), frame); double g = z - 0.02;
                _m.Quad(Mat.Facade, P((x - hw) * s, y, g * s), P((x - hw) * s, y + tall, g * s), P((x + hw) * s, y + tall, g * s), P((x + hw) * s, y, g * s), Kit.Grey(0.15), 0.35, 0.8);
                for (int k = -1; k <= 1; k += 2) { double c = x + k * (hw + e + 0.24); _m.Quad(Mat.Fabric, P((c - 0.22) * s, y - 0.05, g * s), P((c - 0.22) * s, y + tall + 0.05, g * s), P((c + 0.22) * s, y + tall + 0.05, g * s), P((c + 0.22) * s, y - 0.05, g * s), wood); }
            }
            void Gable(double y, int s)
            {
                double hw = 0.4, tall = 1.2, e = 0.08, x = (hx + 0.03) * s, g = x + 0.02 * s; _m.Quad(Mat.Fabric, P(x, y - e, -(hw + e) * s), P(x, y + tall + e, -(hw + e) * s), P(x, y + tall + e, (hw + e) * s), P(x, y - e, (hw + e) * s), frame);
                _m.Quad(Mat.Facade, P(g, y, -hw * s), P(g, y + tall, -hw * s), P(g, y + tall, hw * s), P(g, y, hw * s), Kit.Grey(0.15), 0.35, 0.8);
            }
        }

        /// <summary>White hillside village with a bell tower.</summary>
        private void Village(in V3 centre, double radius, int houses, int seed)
        {
            var r = new Rng(_seed * 13 + seed); var put = new List<V3>(); double yaw0 = r.Range(0, DM.TAU);
            for (int i = 0; i < houses * 12 && put.Count < houses; i++)
            {
                double a = r.Range(0, DM.TAU), d = radius * Math.Sqrt(r.Next()); DM.SinCos(a, out double s, out double c); V3 p = centre + new V3(s * d, 0, c * d); double g = _land.At(p.x, p.z); if (g < 3 || 1 - _land.NormalAt(p.x, p.z).y > 0.22) continue; if (_field.Distance(p.x, p.z, 60) < 26) continue;
                bool free = true; foreach (var q in put) if (DM.Sq(q.x - p.x) + DM.Sq(q.z - p.z) < 150) { free = false; break; } if (!free) continue; put.Add(p);
                if (put.Count == 1) { p.y = g; BellTower(p, yaw0); continue; }
                House(p, yaw0 + r.Range(-0.35, 0.35) + (r.Chance(0.4) ? DM.HALF_PI : 0), r.Range(3.4, 6.0), r.Range(2.6, 4.0), r.Chance(0.55) ? 6.2 : 3.4, r);
            }
        }

        private void BellTower(in V3 p, double yaw)
        {
            _m.At(p); var q = Qd.AxisAngle(V3.Up, yaw); C32 w = Kit.Paint(0xF6F1E6, 1.4); Kit.Prism(_m, Mat.Fabric, new Pose(p - V3.Up * 2, q), 2.2, 2.2, 2.1, 2.1, 15, 0.1, w); for (int i = 0; i < 4; i++) _m.Box(Mat.Fabric, new Pose(p + V3.Up * 14.4 + q * new V3((i & 1) == 0 ? -1.7 : 1.7, 0, i < 2 ? -1.7 : 1.7), q), new V3(0.4, 1.5, 0.4), w);
            Kit.Prism(_m, Mat.Fabric, new Pose(p + V3.Up * 15.8, q), 2.4, 2.4, 2.4, 2.4, 0.4, 0.1, w); _m.Lathe(Mat.Fabric, new Pose(p + V3.Up * 16.2, q), new double[] { 2.0, 0, 1.75, 1.1, 1.0, 1.9, 0.05, 2.3 }, 14, Kit.Paint(0x2F86B5, 1.2)); _m.Box(Mat.PanelDark, new Pose(p + V3.Up * 14.2, q), new V3(0.5, 0.6, 0.5), Kit.W); House(p + q * new V3(9, 0, 0), yaw, 7, 3.8, 6.8, new Rng(3));
        }
    }
}
