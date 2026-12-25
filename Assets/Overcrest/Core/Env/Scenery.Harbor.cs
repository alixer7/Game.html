using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    public sealed partial class Scenery
    {
        // ================================================================ Night Harbor

        private static readonly double[] Yards = { -84, 84, -48, 108, 84, 180, 96, 324, -24, 96, 150, 330, -204, -36, -48, 204 }; // x0, x1, z0, z1 of paved areas

        private bool IsQuay(double x, double z)
        {
            double cx = (Math.Floor(x / 12) + 0.5) * 12, cz = (Math.Floor(z / 12) + 0.5) * 12; for (int i = 0; i < Yards.Length; i += 4) if (cx > Yards[i] && cx < Yards[i + 1] && cz > Yards[i + 2] && cz < Yards[i + 3]) return true;
            _field.Gather(cx, cz, 44, _near); foreach (int k in _near) if (_field.All[k].Ground) return true; return false;
        }
        private readonly List<int> _near = new List<int>();

        private LandSpec HarborLand()
        {
            var pts = new List<V3>(); int n = 0; foreach (var s in _field.All) if (s.Ground && n++ % 4 == 0) pts.Add(s.P);
            return new LandSpec
            {
                Water = 1.0, Cell = 6, Margin = 60, Clear = 5.2, Cutting = 0.9, Quay = IsQuay, Far = 3200, Solid = 60,
                Height = (x, z, g, d) => { double sw = 0, sh = 0; foreach (var p in pts) { double q = DM.Sq(p.x - x) + DM.Sq(p.z - z) + 120, w = 1 / (q * q); sw += w; sh += w * p.y; } return Math.Max(3.4, sh / sw - 0.55); },
                Paint = (x, z, h, s, d) => new F4((float)DM.Clamp01(Noise.Fbm(x / 38, z / 38, 2, _seed) * 1.2 + 0.35), 0, 0, 0)
            };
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

        private void Harbor()
        {
            var r = new Rng(_seed + 9); Venue();
            // quay walls with a coping, fenders and bollards
            int e = 0; _land.Shore((a, b, o) =>
            {
                _m.At(a); double y = -3; V3 lo = V3.Up * 0; _m.Quad(Mat.Concrete, new V3(a.x, y, a.z), a, b, new V3(b.x, y, b.z), Kit.Grey(0.8)); V3 up = V3.Up * 0.32, back = o * -0.7; _m.Quad(Mat.PanelLight, a + up, a + up + back, b + up + back, b + up, Kit.W); _m.Quad(Mat.PanelLight, a + o * 0.02, a + up + o * 0.02, b + up + o * 0.02, b + o * 0.02, Kit.W); _m.Quad(Mat.PanelLight, b + back, b + back + up, a + back + up, a + back, Kit.W);
                if (e++ % 2 == 0) { V3 m = (a + b) * 0.5; for (int k = -1; k <= 1; k += 2) _m.Tube(Mat.Rubber, m + o * 0.35 - V3.Up * 0.5 + (b - a) * (k * 0.2), m + o * 0.35 - V3.Up * 3.4 + (b - a) * (k * 0.2), 0.32, 0.32, 6, Kit.W, true); _m.Lathe(Mat.PanelDark, new Pose(m - o * 1.3, Qd.Identity), new double[] { 0.32, 0, 0.24, 0.3, 0.42, 0.55, 0.36, 0.75, 0.02, 0.78 }, 8, Kit.W); }
            });
            // the narrow line runs over stacked boxes
            foreach (var road in _d.Roads) if (road.Name == "top") for (double s = 26; s < road.Length - 20; s += 6.3)
            {
                var sp = road.SpanAt(s, out bool gap); if (gap || sp == null) continue; var n = road.Sample(s); if (n.P.y < 17) continue; var q = Qd.Look(new V3(n.T.z, 0, -n.T.x).Normalized, V3.Up); double top = n.P.y - 2.75; int ix = (int)Math.Floor(s / 2.62); V3 c = new V3(n.P.x, 0, n.P.z); double g = _land.At(c.x, c.z); if (g < 2) continue;
                int k = (int)Math.Floor((top - g) / 2.62); if (k < 1) continue; if (!_field.Clear(c.x, c.z, 6.4, g, top - 1, 0.4, road, s - 40, s + 40)) continue; for (int j = -1; j <= 1; j++) { V3 p = c + new V3(n.T.x, 0, n.T.z).Normalized * (j * 2.5 * 0.42); p.y = top - k * 2.62; if (j == 0) { if (p.y > g + 0.2) Kit.Prism(_m, Mat.Concrete, new Pose(new V3(p.x, g - 0.5, p.z), q), 2.4, 6.0, 2.4, 6.0, p.y - g + 0.5, 0.2, Kit.W); } if (j != 0) continue; Stack(p, q, k, r, true); Stack(p + new V3(n.T.x, 0, n.T.z).Normalized * 2.52, q, k, r, true); }
            }
            // storage rows on the open yard
            for (double x = -204; x < 190; x += 15) for (double z = -60; z < 335; z += 5.4)
            {
                double block = Math.Floor(z / 32.4); if (Noise.At(x / 37, block * 1.7, _seed + 3) < -0.12) continue; if (((int)Math.Floor(z / 5.4)) % 6 >= 4) continue; double cx = x + 7, cz = z + 2; if (!IsQuay(cx - 7, cz) || !IsQuay(cx + 7, cz)) continue; double g = _land.At(cx, cz); if (g < 2) continue; if (_field.Distance(cx, cz, 30) < 9.5) continue;
                int high = 1 + (int)(4.6 * DM.Clamp01(0.5 + Noise.Fbm(x / 45, z / 45, 2, _seed + 4))); var q = Qd.AxisAngle(V3.Up, DM.HALF_PI); while (high > 0 && !_field.Clear(cx, cz, 6.6, g, g + high * 2.62, 1.2)) high--; if (high == 0) continue; double lo = Math.Min(_land.At(cx - 6, cz), _land.At(cx + 6, cz)); Stack(new V3(cx, Math.Min(g, lo) + 0.05, cz), q, high, r, _field.Distance(cx, cz, 40) < 36);
            }
            // cranes along the water and one inside the crane wall
            if (Site(new V3(20, 0, 238), 30, 13, 20, 7, out V3 c0)) Crane(c0, 0.4, 46); if (Site(new V3(-170, 0, 60), 46, 13, 30, 9, out V3 c1)) Crane(c1, -DM.HALF_PI, 42); if (Site(new V3(-176, 0, 150), 40, 13, 30, 9, out V3 c2)) Crane(c2, -DM.HALF_PI, 42); if (Site(new V3(150, 0, 250), 40, 13, 30, 9, out V3 c3)) Crane(c3, DM.HALF_PI, 44);
            if (Site(new V3(-56, 0, 40), 40, 16, 16, 12, out V3 w0)) Shed(w0, 0, 13, 26, 11, 0); if (Site(new V3(56, 0, 40), 40, 16, 16, 12, out V3 w1)) Shed(w1, DM.PI, 12, 26, 12, 3); if (Site(new V3(140, 0, 170), 40, 16, 16, 12, out V3 w2)) Shed(w2, DM.HALF_PI, 13, 22, 10, 5);
            Ship(); Skyline(); Masts(42, 11.5, new F4(11, 8.2f, 5.0f, 1)); EdgeStuds(9, Mat.LightAccent); Buoys(r);
        }

        /// <summary>Ship to shore gantry crane; the boom points along forward.</summary>
        private void Crane(in V3 p, double yaw, double h)
        {
            _m.At(p); var q = Qd.AxisAngle(V3.Up, yaw); V3 o = p; V3 P(double x, double y, double z) { return o + q * new V3(x, y, z); } const double X = 8.5, Z = 10; V3 f = q.Forward, u = V3.Up; C32 c = Kit.W;
            for (int i = -1; i <= 1; i += 2)
            {
                for (int k = -1; k <= 1; k += 2) { _m.Beam(Mat.PanelAccent, P(i * X, 0, k * Z), P(i * X * 0.86, h * 0.72, k * Z * 0.86), f, 1.3, 1.5, c, 0.16); _m.Bevel(Mat.PanelDark, new Pose(P(i * X, 0.7, k * Z), q), new V3(1.1, 0.7, 2.6), 0.2, c); _b.Collision.Box(new Pose(P(i * X, 4, k * Z), q), new V3(1.0, 5, 1.6), Surf.Barrier); }
                _m.Beam(Mat.PanelAccent, P(i * X * 0.96, h * 0.24, -Z), P(i * X * 0.96, h * 0.24, Z), u, 1.0, 1.3, c, 0.12); _m.Beam(Mat.PanelAccent, P(i * X * 0.95, h * 0.25, -Z), P(i * X * 0.87, h * 0.71, Z * 0.88), u, 0.6, 0.6, c); _m.Beam(Mat.PanelAccent, P(i * 3.2, h * 0.76, -Z * 2.4), P(i * 3.2, h * 0.76, h * 0.95), u, 1.0, 1.7, c, 0.14); _m.Beam(Mat.LightAccent, P(i * 3.75, h * 0.76, -Z * 2.4), P(i * 3.75, h * 0.76, h * 0.95), u, 0.05, 0.22, c);
                _m.Beam(Mat.PanelAccent, P(i * X * 0.86, h * 0.72, Z * 0.86), P(i * 1.6, h * 1.12, 2), u, 0.8, 0.9, c); _m.Beam(Mat.PanelAccent, P(i * X * 0.86, h * 0.72, -Z * 0.86), P(i * 1.6, h * 1.12, 2), u, 0.7, 0.8, c); _m.Beam(Mat.Steel, P(i * 1.6, h * 1.12, 2), P(i * 3.2, h * 0.79, h * 0.9), u, 0.24, 0.24, c); _m.Beam(Mat.Steel, P(i * 1.6, h * 1.12, 2), P(i * 3.2, h * 0.79, h * 0.5), u, 0.24, 0.24, c); _m.Beam(Mat.Steel, P(i * 1.6, h * 1.12, 2), P(i * 3.2, h * 0.79, -Z * 2.2), u, 0.24, 0.24, c);
            }
            for (int k = -1; k <= 1; k += 2) _m.Beam(Mat.PanelAccent, P(-X * 0.86, h * 0.72, k * Z * 0.86), P(X * 0.86, h * 0.72, k * Z * 0.86), u, 1.1, 1.5, c, 0.12); for (double z = -Z * 2.2; z < h * 0.95; z += 6) _m.Beam(Mat.PanelDark, P(-3.2, h * 0.76, z), P(3.2, h * 0.76, z), u, 0.4, 0.5, c);
            Kit.Prism(_m, Mat.PanelLight, new Pose(P(0, h * 0.785, -Z * 1.8), q), 2.8, 4.4, 2.8, 4.4, 4, 0.3, c); Kit.Prism(_m, Mat.Facade, new Pose(P(4.6, h * 0.66, Z * 0.9), q), 1.1, 1.4, 1.2, 1.7, 2.4, 0.2, Kit.Grey(0.4)); _m.Box(Mat.Holo, new Pose(P(0, h * 1.12 + 0.6, 2), q), new V3(0.5, 0.5, 0.5), c); Kit.Board(_m, Mat.Screen, new Pose(P(-3.95, h * 0.76, h * 0.42), q * Qd.AxisAngle(u, -DM.HALF_PI)), 13, 2.0, Signs.Name, Accent2, 0.1); Kit.Board(_m, Mat.Screen, new Pose(P(3.95, h * 0.76, h * 0.42), q * Qd.AxisAngle(u, DM.HALF_PI)), 13, 2.0, Signs.Name, Accent2, 0.1);
            var t = new MeshSet(); var save = _m; _m = t; t.Bevel(Mat.PanelDark, new Pose(V3.Zero, Qd.Identity), new V3(2.8, 0.8, 2.2), 0.2, c); for (int i = 0; i < 4; i++) t.Beam(Mat.Rubber, new V3((i & 1) == 0 ? -1 : 1, 0, i < 2 ? -2 : 2), new V3((i & 1) == 0 ? -1 : 1, -13, i < 2 ? -2 : 2), V3.Forward, 0.07, 0.07, c); t.Bevel(Mat.Hazard, new Pose(new V3(0, -13, 0), Qd.Identity), new V3(1.2, 0.3, 5.9), 0.1, c); Container(new V3(0, -14.6, 0), Qd.Identity, (int)(yaw * 10 + 13) & 7); _m = save;
            _d.Props.Add(new Prop { Mesh = t, Base = new Pose(P(0, h * 0.735, h * 0.42), q), Swing = f * (h * 0.3), Period = 44, Phase = yaw }); for (int k = -1; k <= 1; k += 2) { V3 lp = P(0, h * 0.70, k * Z); _m.Box(Mat.LightWhite, new Pose(lp, q), new V3(1.4, 0.06, 0.4), c); _d.Lamps.Add(new Lamp { P = lp - u * 0.4, Dir = -u, Colour = new F4(34, 36, 40, 1), Cone = 58, Range = h * 1.5 }); }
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
                for (int s = -1; s <= 1; s += 2) { double x = s * (hx + 0.04), c = (z0 + z1) * 0.5; V3 a = P(x, 0.2, c - s * 2.4), e = P(x, 4.8, c - s * 2.4), f = P(x, 4.8, c + s * 2.4), d = P(x, 0.2, c + s * 2.4); _m.Quad(((b + banner) & 1) == 0 ? Mat.Hazard : Mat.PanelDark, a, e, f, d, Kit.W); V3 l = P(s * (hx + 0.5), 5.6, c); _m.Box(Mat.LightWhite, new Pose(l, q), new V3(0.3, 0.05, 1.2), Kit.W); _d.Lamps.Add(new Lamp { P = l - V3.Up * 0.15 + q * new V3(s * 0.5, 0, 0), Dir = -V3.Up, Colour = b % 2 == 0 ? new F4(5.5f, 3.6f, 1.9f, 1) : new F4(2.2f, 4.2f, 5.4f, 1), Cone = 75, Range = 17 }); }
            }
            Kit.Board(_m, Mat.Screen, new Pose(P(hx + 0.4, H - 1.9, 0), q * Qd.AxisAngle(V3.Up, DM.HALF_PI)), 14, 3.4, Signs.Banner(banner), Kit.W, 0.3); Kit.Board(_m, Mat.Screen, new Pose(P(-hx - 0.4, H - 1.9, 0), q * Qd.AxisAngle(V3.Up, -DM.HALF_PI)), 14, 3.4, Signs.Banner(banner + 1), Kit.W, 0.3); Kit.Board(_m, Mat.Screen, new Pose(P(0, H - 1.6, -hz - 0.4), q * Qd.AxisAngle(V3.Up, DM.PI)), 12, 2.9, Signs.Banner(banner + 2), Kit.W, 0.3);
            _b.Collision.Box(new Pose(P(0, H * 0.5, 0), q), new V3(hx, H * 0.5, hz), Surf.Barrier);
        }

        /// <summary>The vessel that carries the finish: hull around the landing deck, bridge behind it, boxes on both sides.</summary>
        private void Ship()
        {
            Road a = _d.Roads[0]; double s1 = a.Length, s0 = s1 - 150; var n = a.Sample(s1 - 20); double yaw = DM.Atan2(n.T.x, n.T.z); var q = Qd.AxisAngle(V3.Up, yaw); double deck = 1e9; for (double s = s1 - 105; s <= s1; s += 5) deck = Math.Min(deck, a.Sample(s).P.y); deck -= 2.9; V3 end = n.P; end.y = 0; V3 o = end + q.Forward * (-46); V3 P(double x, double y, double z) { return o + q * new V3(x, y, z); }
            const double L = 118, W = 21; int N = 26; var top = new V3[2][]; var mid = new V3[2][]; var bot = new V3[2][]; for (int k = 0; k < 2; k++) { top[k] = new V3[N + 1]; mid[k] = new V3[N + 1]; bot[k] = new V3[N + 1]; double sx = k == 0 ? -1 : 1; for (int i = 0; i <= N; i++) { double t = i / (double)N, z = DM.Lerp(-L * 0.62, L, t), bow = DM.Smooth((t - 0.62) / 0.38), w = W * (1 - 0.96 * bow * bow), y = deck + 3.4 * DM.Smooth((t - 0.8) / 0.2) + 0.9; top[k][i] = P(sx * w, y, z + 6 * bow * bow); mid[k][i] = P(sx * w * (1 - 0.12 * bow), 2.6, z); bot[k][i] = P(sx * w * (0.9 - 0.2 * bow), -3, z * (1 - 0.04 * bow)); } }
            C32 hull = Kit.Paint(0x1E2C46, 1.2), red = Kit.Paint(0x8E2B2B, 1.0); for (int i = 0; i < N; i++) { _m.At(top[0][i]); _m.Quad(Mat.PanelLight, mid[0][i + 1], top[0][i + 1], top[0][i], mid[0][i], hull); _m.Quad(Mat.PanelLight, mid[1][i], top[1][i], top[1][i + 1], mid[1][i + 1], hull); _m.Quad(Mat.PanelLight, bot[0][i + 1], mid[0][i + 1], mid[0][i], bot[0][i], red); _m.Quad(Mat.PanelLight, bot[1][i], mid[1][i], mid[1][i + 1], bot[1][i + 1], red); V3 d = V3.Up * 0.9; _m.Quad(Mat.PanelDark, top[0][i] - d, top[0][i + 1] - d, top[1][i + 1] - d, top[1][i] - d, Kit.W); _m.Quad(Mat.PanelLight, top[0][i] - d, top[0][i], top[0][i + 1], top[0][i + 1] - d, Kit.W); _m.Quad(Mat.PanelLight, top[1][i + 1] - d, top[1][i + 1], top[1][i], top[1][i] - d, Kit.W); V3 l = V3.Up * -1.3; for (int k = 0; k < 2; k++) { V3 ox = q.Right * (k == 0 ? -0.06 : 0.06); _m.Beam(Mat.LightAccent, top[k][i] + l + ox, top[k][i + 1] + l + ox, V3.Up, 0.08, 0.26, Kit.W); } }
            _m.At(top[0][0]); _m.Quad(Mat.PanelLight, bot[0][0], top[0][0], top[1][0], bot[1][0], hull); var r = new Rng(_seed + 31);
            // bridge beyond the end of the road
            V3 br = P(0, deck, 46 + 24); _m.At(br); Kit.Prism(_m, Mat.PanelLight, new Pose(br, q), 15, 7, 14, 6.4, 9, 0.8, Kit.W); Kit.Prism(_m, Mat.Facade, new Pose(br + V3.Up * 9, q), 13, 5.6, 13, 5.6, 6.8, 0.6, Kit.Grey(0.6)); Kit.Prism(_m, Mat.Facade, new Pose(br + V3.Up * 16.2, q), 19, 4.2, 19.5, 4.6, 3.4, 0.5, Kit.Grey(0.25)); Kit.Prism(_m, Mat.PanelLight, new Pose(br + V3.Up * 15.6, q), 19.6, 4.9, 19.6, 4.9, 0.6, 0.4, Kit.W); Kit.Prism(_m, Mat.PanelLight, new Pose(br + V3.Up * 19.6, q), 19.8, 5, 19.2, 4.4, 0.7, 0.4, Kit.W); Kit.Board(_m, Mat.Screen, new Pose(br + V3.Up * 6 - q.Forward * 7.3, q * Qd.AxisAngle(V3.Up, DM.PI)), 22, 2.7, Signs.Name, Accent, 0.3);
            for (int i = -1; i <= 1; i += 2) { Kit.Prism(_m, Mat.PanelAccent, new Pose(br + V3.Up * 20 + q * new V3(i * 6, 0, 1), q), 2.0, 2.8, 1.6, 2.2, 6, 0.5, Kit.W); _m.Box(Mat.LightWhite, new Pose(br + V3.Up * 15.4 + q * new V3(i * 12, 0, -5.2), q), new V3(1.4, 0.2, 0.1), Kit.W); _d.Lamps.Add(new Lamp { P = br + V3.Up * 15.2 + q * new V3(i * 12, 0, -5.6), Dir = (q * new V3(-i * 0.2, -0.45, -1)).Normalized, Colour = new F4(60, 58, 54, 1), Cone = 40, Range = 90 }); } _m.Tube(Mat.Steel, br + V3.Up * 20, br + V3.Up * 33, 0.3, 0.1, 6, Kit.W); _m.Box(Mat.Holo, new Pose(br + V3.Up * 33, q), new V3(0.4, 0.4, 0.4), Kit.W); _b.Collision.Box(new Pose(br + V3.Up * 9, q), new V3(15, 9, 7), Surf.Barrier);
            for (int side = -1; side <= 1; side += 2) for (double z = -L * 0.55; z < 40; z += 13) for (double x = 13.6; x < 20; x += 2.6) { V3 c = P(side * x, deck, z); if (_field.Distance(c.x, c.z, 12) < 2.2) continue; int h = r.Range(1, 5); while (h > 0 && !_field.Clear(c.x, c.z, 1.4, deck, deck + h * 2.62, 0.6)) h--; if (h > 0) Stack(c, q, h, r, true); }
        }

        /// <summary>The city across the water.</summary>
        private void Skyline()
        {
            var r = new Rng(_seed + 21); V3 c = (_d.Min + _d.Max) * 0.5; double span = Math.Max(_d.Max.x - _d.Min.x, _d.Max.z - _d.Min.z) * 0.5;
            for (int arc = 0; arc < 2; arc++)
            {
                double a0 = arc == 0 ? 0.25 : 2.3, a1 = arc == 0 ? 2.0 : 3.9, R0 = span + 460; int n = arc == 0 ? 78 : 58; V3 prev = V3.Zero;
                for (int i = 0; i <= 20; i++) { double a = DM.Lerp(a0, a1, i / 20.0); DM.SinCos(a, out double s, out double co); V3 q = c + new V3(s * (R0 - 40), 0, co * (R0 - 40)), q2 = c + new V3(s * (R0 + 900), 0, co * (R0 + 900)); if (i > 0) { _m.At(q); V3 y = V3.Up * 3.2, p2 = prev + (prev - c).Normalized * 940; p2.y = 0; V3 b0 = new V3(prev.x, 0, prev.z), b1 = new V3(q.x, 0, q.z); _m.Quad(Mat.Concrete, b0 - V3.Up, b0 + y, b1 + y, b1 - V3.Up, Kit.Grey(0.6)); _m.Quad(Mat.Concrete, b1 - V3.Up, b1 + y, b0 + y, b0 - V3.Up, Kit.Grey(0.6)); _m.Quad(Mat.Concrete, b0 + y, p2 + y, new V3(q2.x, 3.2, q2.z), b1 + y, Kit.Grey(0.35)); _m.Quad(Mat.Concrete, b1 + y, new V3(q2.x, 3.2, q2.z), p2 + y, b0 + y, Kit.Grey(0.35)); _m.Beam(Mat.LightWhite, b0 + V3.Up * 3.6, b1 + V3.Up * 3.6, V3.Up, 0.5, 0.5, Kit.Paint(0xFFB45A, 0.5)); } prev = q; }
                for (int i = 0; i < n; i++) { double u = r.Next(), a = DM.Lerp(a0, a1, u), d = R0 + r.Next() * r.Next() * 760; DM.SinCos(a, out double s, out double co); double core = DM.Exp(-DM.Sq((u - 0.45) / 0.22)); double h = r.Range(18, 60) + core * r.Range(20, 190) * r.Next(); Tower(c + new V3(s * d, 3, co * d), a + r.Range(-0.1, 0.1), r.Range(9, 19), r.Range(9, 17), h, r, 0); }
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
