using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    public sealed partial class Scenery
    {
        // ================================================================ Azure Coast

        private void Coast()
        {
            CoastNature(); Venue();
            // lighthouse on the headland, visible from the start straight
            for (double x = -240; x < 60; x += 4) if (_land.At(x, 262) > 13) { V3 p = new V3(x + 12, 0, 262); p.y = _land.At(p.x, p.z); if (_field.Distance(p.x, p.z, 40) > 16) Lighthouse(p, 27); break; }
            var r = new Rng(_seed + 77); for (int i = 0; i < 8; i++) { double z = -150 + i * 150 + r.Range(-40, 40), x = _d.Max.x + 620 + r.Range(0, 420) + 180 * DM.Sin(i * 1.7); Turbine(new V3(x, _land.At(x, z), z), r.Range(58, 74), -2.2 + r.Range(-0.25, 0.25)); }
            for (int i = 0, n = 0; i < 60 && n < 9; i++) { double x = r.Range(-620, -110), z = r.Range(-200, 900); if (_land.At(x, z) > -5) continue; Boat(new V3(x, 0.05, z), r.Range(0, DM.TAU)); n++; }
            Village(new V3(120, 0, 440), 105, 44, 5); Village(new V3(860, 0, 560), 150, 40, 9);
        }

        private void Lighthouse(in V3 p, double h)
        {
            _m.At(p); var o = new Pose(p - V3.Up * 1.5, Qd.Identity); double r = h * 0.115; Kit.Prism(_m, Mat.Concrete, new Pose(p - V3.Up * 3, Qd.Identity), r * 2.1, r * 2.1, r * 1.9, r * 1.9, 4.0, 0.8, Kit.W); int N = 6;
            for (int i = 0; i < N; i++) { double a = i / (double)N, b = (i + 1) / (double)N, ra = r * (1 - 0.36 * a), rb = r * (1 - 0.36 * b); _m.Lathe(Mat.PanelLight, o, new double[] { ra, 1 + a * h, rb, 1 + b * h }, 20, (i & 1) == 1 ? Kit.Paint(0xE8432F, 1.2) : Kit.W, true); }
            double y = h + 1, g = r * 0.64; _m.Lathe(Mat.PanelDark, o, new double[] { g, y - 0.5, g * 1.55, y, g * 1.55, y + 0.3, 0.01, y + 0.3 }, 20, Kit.W, true); for (int i = 0; i < 12; i++) { DM.SinCos(i * DM.TAU / 12, out double s, out double c); V3 q = p + new V3(s * g * 1.5, y - 1.2, c * g * 1.5); _m.Beam(Mat.Steel, q, q + V3.Up * 1.1, V3.Right, 0.06, 0.06, Kit.W); DM.SinCos((i + 1) * DM.TAU / 12, out double s2, out double c2); _m.Beam(Mat.Steel, q + V3.Up * 1.1, p + new V3(s2 * g * 1.5, y - 0.1, c2 * g * 1.5), V3.Up, 0.06, 0.06, Kit.W); }
            _m.Lathe(Mat.LightWhite, o, new double[] { g * 0.55, y + 0.5, g * 0.62, y + 1.6, g * 0.55, y + 2.6 }, 12, Kit.W); _m.Lathe(Mat.Glass, o, new double[] { g * 0.95, y + 0.3, g * 0.95, y + 3.0 }, 12, Kit.W, true); _m.Lathe(Mat.PanelAccent, o, new double[] { g * 1.12, y + 3.0, g * 0.75, y + 3.9, 0.12, y + 4.8, 0.05, y + 6.6 }, 16, Kit.W);
            House(p + new V3(9, 0, 3), 0.4, 4.2, 3.2, 3.6, new Rng(5));
        }

        private void House(V3 p, double yaw, double hx, double hz, double h, Rng r)
        {
            p.y = _land.At(p.x, p.z); double low = p.y; for (int i = 0; i < 4; i++) { V3 c = p + Qd.AxisAngle(V3.Up, yaw) * new V3((i & 1) == 0 ? -hx : hx, 0, i < 2 ? -hz : hz); low = Math.Min(low, _land.At(c.x, c.z)); }
            _m.At(p); var q = Qd.AxisAngle(V3.Up, yaw); C32 wall = Kit.Paint(r.Chance(0.7) ? 0xF4EEE2u : r.Chance(0.5) ? 0xF0DDBFu : 0xE9C9A8u, 1.35), roof = Kit.Paint(r.Chance(0.6) ? 0xB9603Bu : 0xA8522Fu, 1.2); double y0 = low - 0.5, top = p.y + h; V3 c0 = new V3(p.x, 0, p.z);
            V3 P(double x, double y, double z) { return new V3(p.x, y, p.z) + q * new V3(x, 0, z); }
            double ov = 0.35, rise = hz * r.Range(0.42, 0.6);
            for (int s = -1; s <= 1; s += 2)
            {
                _m.Quad(Mat.Fabric, P(-hx * s, y0, -hz * s), P(-hx * s, top, -hz * s), P(hx * s, top, -hz * s), P(hx * s, y0, -hz * s), wall);
                _m.Quad(Mat.Fabric, P(hx * s, y0, -hz * s), P(hx * s, top, -hz * s), P(hx * s, top, hz * s), P(hx * s, y0, hz * s), wall); _m.Tri(Mat.Fabric, P(hx * s, top, -hz * s), P(hx * s, top + rise, 0), P(hx * s, top, hz * s), wall);
                _m.Quad(Mat.Fabric, P(-(hx + ov) * s, top - ov * rise / hz, -(hz + ov) * s), P(-(hx + ov) * s, top + rise + 0.08, 0), P((hx + ov) * s, top + rise + 0.08, 0), P((hx + ov) * s, top - ov * rise / hz, -(hz + ov) * s), roof);
                // windows and shutters
                int n = Math.Max(1, (int)(hx / 1.5)); for (int f = 0; f < (h > 5 ? 2 : 1); f++) for (int i = 0; i < n; i++) { double x = (-hx + (i + 0.5) * 2 * hx / n), y = p.y + 0.9 + f * 2.8, z = -(hz + 0.03) * s; if (r.Chance(0.15)) continue; _m.Quad(Mat.Facade, P((x - 0.45) * s, y, z), P((x - 0.45) * s, y + 1.3, z), P((x + 0.45) * s, y + 1.3, z), P((x + 0.45) * s, y, z), Kit.Grey(0.15), 0.35, 0.8); }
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
