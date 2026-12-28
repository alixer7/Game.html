using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    public sealed partial class Scenery
    {
        /// <summary>Looks around a wished spot for the flattest free ground. y of the result is the ground height.</summary>
        private bool Site(in V3 want, double search, double radius, double height, double nearest, out V3 p)
        {
            p = want; double best = 1e9; for (int k = 0; k < 260; k++)
            {
                double a = k * 2.399963, d = search * Math.Sqrt(k / 260.0); DM.SinCos(a, out double s, out double c); double x = want.x + s * d, z = want.z + c * d; if (_field.Distance(x, z, nearest + radius + 1) < nearest + radius) continue; double g = _land.At(x, z); if (!double.IsNaN(_land.Water) && g < _land.Water + 1) continue;
                double lo = g, hi = g; for (int i = 0; i < 6; i++) { DM.SinCos(i * DM.TAU / 6, out double s2, out double c2); double q = _land.At(x + s2 * radius, z + c2 * radius); lo = Math.Min(lo, q); hi = Math.Max(hi, q); }
                double cost = (hi - lo) + d * 0.03; if (cost >= best) continue; if (!_field.Clear(x, z, radius, lo - 2, hi + height, 3)) continue; best = cost; p = new V3(x, g, z);
            }
            return best < 1e8;
        }

        // ================================================================ Red Mesa

        private void Desert()
        {
            int sd = _seed; double kept = Kept; Venue(); var r = new Rng(sd + 5);
            Scatter(22, 150, 6 + kept, 1, (x, z, h, s, d) => s > 0.16 ? 0 : 0.10 + 0.42 * DM.Smooth(Noise.Fbm(x / 90, z / 90, 2, sd + 41) / 0.25), (p, d, q) => { double h = q.Range(3.0, 7.5); if (!Room(p, 1.4, h)) { h = 2.4; if (!Room(p, 1.0, h)) return; } _m.At(p); Plants.Cactus(_m, p, h, q, Quality(d)); Trunk(p, 0.3, d); });
            Scatter(8.5, 110, 3 + kept * 0.6, 2, (x, z, h, s, d) => s > 0.3 ? 0 : 0.14 + 0.36 * DM.Smooth((Noise.Fbm(x / 40, z / 40, 2, sd + 43) - 0.02) / 0.2), (p, d, q) => { double h = q.Range(0.6, 1.5); if (!Room(p, h * 0.5, h)) return; _m.At(p, d > 60); Plants.Bush(_m, p, h, q, q.Chance(0.75) ? 2 : 0, q.Range(0.55, 0.85), 3); });
            Scatter(17, 170, 5 + kept, 3, (x, z, h, s, d) => s > 0.42 ? 0 : 0.16 + DM.Smooth((s - 0.08) / 0.25) * 0.4, (p, d, q) => { double s = q.Range(0.5, 2.4) * (q.Chance(0.15) ? 2.2 : 1); if (!Room(p, s, s * 1.5)) return; _m.At(p); Kit.Rock(_m, p, new V3(s, s * q.Range(0.6, 1.1), s * q.Range(0.7, 1.2)), q.Range(1, 99999), C32.From(q.Range(0, 0.4), 0, 1, 0)); });
            Scatter(74, 120, 14 + kept, 4, (x, z, h, s, d) => s > 0.2 ? 0 : 0.36, (p, d, q) => { double h = q.Range(9, 21); if (Room(p, h * 0.26, h)) Hoodoo(p, h, q); });
            Verge(1.1, 6, 0.42, C32.From(0.95, 0.72, 0.42, 1), C32.From(0.86, 0.62, 0.38, 1), 0.6, 11, 0.04);
            if (_b.Open != null) { Works(); Balloons(_d.Min.x - 160, _d.Max.x + 160, _d.Min.z, _d.Max.z + 260, r); return; }
            // deep space array on the high plateau beside the start
            for (int i = 0; i < 4; i++) if (Site(new V3(96 + i * 14, 0, 40 + i * 92), 60, 17, 46, 26, out V3 q)) Dish(q, 15, -2.35, 0.62);
            if (Site(new V3(70, 0, 235), 60, 12, 14, 16, out V3 c)) Station(c, -0.6);
            for (int i = 0; i < 7; i++) { uint[] ca = { 0xFF7A1A, 0x18C7B4, 0xF3E9D8, 0xD92B2B, 0x7A3FF2, 0xFFC933, 0x1D6FE0 }, cb = { 0xF6EEDF, 0xF6EEDF, 0xD92B2B, 0xFFC933, 0xF6EEDF, 0x1D3557, 0xF6EEDF }; double z = r.Range(80, 860), x = i % 2 == 0 ? r.Range(-900, -640) : r.Range(-330, 160); double g = Math.Max(_land.At(x, z), 30); if (_field.Distance(x, z, 60) < 40) x -= 90; Balloon(new V3(x, g + r.Range(70, 170), z), ca[i], cb[i], r.Range(9, 12), r.Next()); }
            foreach (double s in new double[] { 2300, 1700, 1080 }) if (RockArch(_d.Roads[0], s)) break;
        }

        private void Balloons(double x0, double x1, double z0, double z1, Rng r)
        {
            uint[] ca = { 0xFF7A1A, 0x18C7B4, 0xF3E9D8, 0xD92B2B, 0x7A3FF2, 0xFFC933, 0x1D6FE0 }, cb = { 0xF6EEDF, 0xF6EEDF, 0xD92B2B, 0xFFC933, 0xF6EEDF, 0x1D3557, 0xF6EEDF };
            for (int i = 0; i < 7; i++) { double x = DM.Lerp(x0, x1, (i + 0.5) / 7) + r.Range(-40, 40), z = r.Range(z0, z1); if (_field.Distance(x, z, 60) < 40) z = z1 + 40; Balloon(new V3(x, Math.Max(LandAt(x, z), 30) + r.Range(70, 170), z), ca[i], cb[i], r.Range(9, 12), r.Next()); }
        }

        /// <summary>A radio telescope that stands on the land. yaw and tilt say where it listens, in degrees.</summary>
        public void Telescope(double x, double z, double radius, double yaw, double tilt) { V3 p = On(x, z); Dish(p, radius, yaw * DM.DEG, tilt * DM.DEG); Solid(new Pose(p + V3.Up * 4, Qd.AxisAngle(V3.Up, yaw * DM.DEG)), new V3(radius * 0.5, 6, radius * 0.5)); Around(x, z, radius * 0.7); }
        /// <summary>The low buildings of a research station.</summary>
        public void Outpost(double x, double z, double yaw) { Station(On(x, z), yaw * DM.DEG); Around(x, z, 9); }
        /// <summary>A needle of stacked rock, solid.</summary>
        public void Stack(double x, double z, double height, int seed) { V3 p = On(x, z); Hoodoo(p, height, new Rng(_seed + seed)); Solid(new Pose(p + V3.Up * 3, Qd.Identity), new V3(height * 0.13, 5, height * 0.13)); Around(x, z, height * 0.2); }

        private void Hoodoo(in V3 p, double h, Rng r)
        {
            _m.At(p); double y = 0, w = h * r.Range(0.15, 0.2); int k = 0; while (y < h) { double t = y / h, hh = h * r.Range(0.13, 0.2), ww = w * (k == 0 ? 1.5 : (k & 1) == 0 ? 0.78 : 1.02) * (1 - 0.25 * t); if (y + hh * 1.4 > h) { ww = w * 1.35; hh = h * 0.12; } Kit.Rock(_m, p + new V3(r.Range(-0.1, 0.1) * w, y - hh * 0.35, r.Range(-0.1, 0.1) * w), new V3(ww, hh * 0.85, ww * r.Range(0.85, 1.1)), r.Range(1, 99999), C32.From(0, 0, 1, 0), Mat.Terrain, 8, 0.12); y += hh * 1.15; k++; }
        }

        /// <summary>Radio telescope. yaw and elevation say where it listens.</summary>
        private void Dish(in V3 p, double R, double yaw, double elevation)
        {
            _m.At(p); var q = Qd.AxisAngle(V3.Up, yaw); double h = R * 0.95; Kit.Prism(_m, Mat.Concrete, new Pose(p - V3.Up * 3, q), R * 0.52, R * 0.52, R * 0.48, R * 0.48, 4, 1.5, Kit.W);
            Kit.Prism(_m, Mat.PanelLight, new Pose(p + V3.Up, q), R * 0.30, R * 0.30, R * 0.2, R * 0.2, h - 1, R * 0.09, Kit.W); for (int s = -1; s <= 1; s += 2) Kit.Prism(_m, Mat.PanelLight, new Pose(p + V3.Up * h + q * new V3(s * R * 0.24, 0, 0), q), R * 0.05, R * 0.17, R * 0.045, R * 0.08, R * 0.42, 0.1, Kit.W);
            V3 hub = p + V3.Up * (h + R * 0.34); var dq = q * Qd.AxisAngle(V3.Right, DM.HALF_PI - elevation); var pose = new Pose(hub + dq.Up * (R * 0.12), dq); _m.Tube(Mat.Steel, hub - q.Right * (R * 0.3), hub + q.Right * (R * 0.3), R * 0.05, R * 0.05, 10, Kit.W, true, true);
            const int K = 7; var inn = new double[K * 2 + 2]; var ext = new double[K * 2 + 2]; double F = R * 0.42; for (int i = 0; i <= K; i++) { double t = i / (double)K, rr = R * Math.Max(0.02, t), y = rr * rr / (4 * F); inn[(K - i) * 2] = rr; inn[(K - i) * 2 + 1] = y + 0.12; ext[i * 2] = rr; ext[i * 2 + 1] = y - 0.12; }
            _m.Lathe(Mat.PanelLight, pose, inn, 40, Kit.W); _m.Lathe(Mat.PanelLight, pose, ext, 40, Kit.Grey(0.92)); double rim = R * R / (4 * F); _m.Lathe(Mat.PanelAccent, pose, new double[] { R, rim - 0.18, R + 0.16, rim, R, rim + 0.18 }, 40, Kit.W, true);
            V3 focus = pose.TransformPoint(new V3(0, F * 1.02, 0)); for (int i = 0; i < 4; i++) { DM.SinCos(i * DM.HALF_PI + 0.785, out double s, out double c); V3 a = pose.TransformPoint(new V3(s * R * 0.72, R * R * 0.52 / (4 * F), c * R * 0.72)); _m.Beam(Mat.Steel, a, focus, dq.Up, 0.2, 0.2, Kit.W); V3 b0 = pose.TransformPoint(new V3(s * R * 0.62, R * R * 0.38 / (4 * F) - 0.1, c * R * 0.62)); _m.Beam(Mat.Steel, b0, hub - dq.Up * (R * 0.06), dq.Up, 0.3, 0.3, Kit.W); }
            Kit.Prism(_m, Mat.PanelDark, new Pose(focus - dq.Up * 0.6, dq), 0.7, 0.7, 0.9, 0.9, 1.4, 0.3, Kit.W); _m.Box(Mat.LightAccent, new Pose(focus + dq.Up * 1.0, dq), new V3(0.3, 0.2, 0.3), Kit.W);
        }

        /// <summary>Research station: two low wings, a glass front and a field of solar panels.</summary>
        private void Station(in V3 p, double yaw)
        {
            _m.At(p); var q = Qd.AxisAngle(V3.Up, yaw); V3 P(double x, double y, double z, V3 o) { return o + q * new V3(x, y, z); } Kit.Prism(_m, Mat.Concrete, new Pose(p - V3.Up * 4, q), 17, 9, 17, 9, 4.4, 1, Kit.W);
            Kit.Prism(_m, Mat.PanelLight, new Pose(P(-5, 0.4, 0, p), q), 9, 5, 9, 5, 4.2, 0.8, Kit.W); Kit.Prism(_m, Mat.Facade, new Pose(P(7.5, 0.4, 0, p), q), 5, 6, 5, 6, 7.6, 0.6, Kit.Grey(0.8)); Kit.Prism(_m, Mat.PanelLight, new Pose(P(7.5, 8.0, 0, p), q), 5.6, 6.6, 5.6, 6.6, 0.6, 0.6, Kit.W); _m.Box(Mat.LightAccent, new Pose(P(-5, 4.3, -5.0, p), q), new V3(8, 0.08, 0.06), Kit.W); _m.Tube(Mat.Steel, P(-10, 4, 2, p), P(-10, 15, 2, p), 0.16, 0.08, 6, Kit.W);
            for (int i = 0; i < 5; i++) for (int j = 0; j < 7; j++) { V3 c = P(-14 + j * 5.4, 0, 16 + i * 5.2, p); c.y = _land.At(c.x, c.z); if (_field.Distance(c.x, c.z, 12) < 9) continue; var t = new Pose(c + V3.Up * 1.7, q * Qd.AxisAngle(V3.Right, -0.5)); _m.At(c); _m.Box(Mat.PanelDark, t, new V3(2.4, 0.05, 1.4), Kit.W); V3 u = t.q.Up * 0.06; _m.Quad(Mat.Facade, t.TransformPoint(new V3(-2.3, 0, -1.3)) + u, t.TransformPoint(new V3(-2.3, 0, 1.3)) + u, t.TransformPoint(new V3(2.3, 0, 1.3)) + u, t.TransformPoint(new V3(2.3, 0, -1.3)) + u, Kit.Paint(0x2A5CA8, 1.6)); _m.Beam(Mat.Steel, c - V3.Up * 0.5, c + V3.Up * 1.7, q.Forward, 0.16, 0.16, Kit.W); }
        }

        /// <summary>Natural arch over a road that lies on the ground.</summary>
        private bool RockArch(Road r, double s)
        {
            var n = r.Sample(s); double hw = Math.Max(n.WL, n.WR) + 10; V3 o = new V3(n.R.x, 0, n.R.z).Normalized; V3 c = n.P; double gl = _land.At(c.x - o.x * hw, c.z - o.z * hw), gr = _land.At(c.x + o.x * hw, c.z + o.z * hw); if (Math.Abs(gl - c.y) > 14 || Math.Abs(gr - c.y) > 14) return false;
            double H = 17; for (double a = -1; a <= 1; a += 0.25) { V3 q = c + o * (a * hw); if (!_field.Clear(q.x, q.z, 3, Math.Abs(a) > 0.7 ? c.y - 5 : c.y + 9, c.y + H + 7, 1, r, s - 26, s + 26)) return false; }
            _m.At(c); var g = new Rng(_seed + (int)s); const int N = 11; for (int i = 0; i <= N; i++) { double a = DM.PI * i / N; DM.SinCos(a, out double sn, out double cs); V3 q = c + o * (-cs * hw * 1.02); double y = (i == 0 ? gl - 2 : i == N ? gr - 2 : c.y - 2 + sn * H) - 1; double w = DM.Lerp(5.2, 3.6, sn) * g.Range(0.92, 1.12); Kit.Rock(_m, new V3(q.x, y, q.z), new V3(w * 1.12, w * 0.86, w * 1.05), g.Range(1, 99999), C32.From(0, 0, 1, 0), Mat.Terrain, 7, 0.12); }
            for (int i = -1; i <= 1; i += 2) _b.Collision.Box(new Pose(c + o * (i * (hw + 1)) + V3.Up * 3, Qd.Look(n.T, V3.Up)), new V3(3.4, 6, 3.2), Surf.Barrier);
            return true;
        }

        // ================================================================ Glacier Pass

        private void Alpine()
        {
            int sd = _seed; Venue(); var r = new Rng(sd + 5);
            Func<double, double, double> wood = (x, z) => DM.Smooth((Noise.Fbm(x / 150, z / 150, 3, sd + 41) + 0.10) / 0.26);
            double kept = Kept * 0.62; Scatter(8.4, 180, 6 + kept, 1, (x, z, h, s, d) => s > 0.32 ? 0 : wood(x, z) * (d < 90 ? 0.52 : 0.34) * DM.Smooth((230 - d) / 60), (p, d, q) => { double h = q.Range(6, 17) * (q.Chance(0.2) ? 0.5 : 1); if (!Room(p, h * 0.22, h)) { h = q.Range(2.5, 4.5); if (!Room(p, h * 0.25, h)) return; } _m.At(p); Plants.Fir(_m, p, h, q, Quality(d * 0.9), 0.5); if (h > 5) Trunk(p, 0.35, d); Crowned(p + V3.Up * (h * 0.45), h * 0.17, h * 0.45, 0.9); });
            Scatter(16, 180, 5 + kept, 3, (x, z, h, s, d) => 0.14 + DM.Smooth((s - 0.10) / 0.25) * 0.45, (p, d, q) => { double s = q.Range(0.6, 2.6) * (q.Chance(0.15) ? 2.3 : 1); if (!Room(p, s, s * 1.5)) return; _m.At(p); Kit.Rock(_m, p, new V3(s, s * q.Range(0.6, 1.0), s * q.Range(0.7, 1.2)), q.Range(1, 99999), C32.From(q.Range(0, 0.4), 0, 0.15, 0)); });
            if (_b.Open != null) { Works(); return; }
            if (Site(new V3(-70, 0, 60), 70, 15, 16, 16, out V3 l)) Lodge(l, 1.9); if (Site(new V3(60, 0, 470), 80, 9, 9, 12, out V3 l2)) Lodge(l2, -2.2, 0.62); if (Site(new V3(-560, 0, 860), 120, 9, 9, 12, out V3 l3)) Lodge(l3, 0.8, 0.62);
            CableCar(new V3(84, 0, 30), new V3(430, 0, 520)); Fences();
        }

        /// <summary>Timber mountain lodge with a deep snow roof and warm windows.</summary>
        private void Lodge(in V3 p, double yaw, double k = 1)
        {
            _m.At(p); var q = Qd.AxisAngle(V3.Up, yaw); V3 o = p; V3 P(double x, double y, double z) { return o + q * new V3(x * k, y * k, z * k); } double low = 1e9; for (int i = 0; i < 4; i++) { V3 c = P((i & 1) == 0 ? -12 : 12, 0, i < 2 ? -7 : 7); low = Math.Min(low, _land.At(c.x, c.z)); }
            Kit.Prism(_m, Mat.Concrete, new Pose(new V3(p.x, low - 1, p.z), q), 12.6 * k, 7.6 * k, 12.2 * k, 7.2 * k, p.y - low + 1 + 1.6 * k, 0.4, Kit.Grey(0.75)); C32 wood = Kit.Paint(0x8A5A34, 0.85), dark = Kit.Paint(0x5B3A22, 0.8); const double T = 8.2, B = 1.6, Rise = 6.2;
            for (int s = -1; s <= 1; s += 2)
            {
                _m.Quad(Mat.Fabric, P(-11 * s, B, -6 * s), P(-11 * s, T, -6 * s), P(11 * s, T, -6 * s), P(11 * s, B, -6 * s), wood); _m.Quad(Mat.Fabric, P(11 * s, B, -6 * s), P(11 * s, T, -6 * s), P(11 * s, T, 6 * s), P(11 * s, B, 6 * s), wood); _m.Tri(Mat.Fabric, P(11 * s, T, -6 * s), P(11 * s, T + Rise, 0), P(11 * s, T, 6 * s), wood);
                V3 e0 = P(-12.6 * s, T - 1.9, -7.9 * s), e1 = P(-12.6 * s, T + Rise + 0.35, 0), e2 = P(12.6 * s, T + Rise + 0.35, 0), e3 = P(12.6 * s, T - 1.9, -7.9 * s); V3 up = V3.Up * (0.55 * k); _m.Quad(Mat.Fabric, e0, e1, e2, e3, dark); _m.Quad(Mat.Fabric, e0 + up, e1 + up, e2 + up, e3 + up, Kit.Grey(1)); _m.Quad(Mat.Fabric, e3, e3 + up, e0 + up, e0, Kit.Grey(1)); _m.Quad(Mat.Fabric, e3 + up, e3, e2, e2 + up, Kit.Grey(1)); _m.Quad(Mat.Fabric, e0, e0 + up, e1 + up, e1, Kit.Grey(1)); _m.Quad(Mat.Fabric, e0, e3, e2, e1, dark);
                for (int f = 0; f < 2; f++) for (int i = 0; i < 6; i++) { double x = -9.2 + i * 3.7, y = B + 0.9 + f * 3.1; _m.Quad(Mat.LightWhite, P((x - 0.7) * s, y, -6.04 * s), P((x - 0.7) * s, y + 1.5, -6.04 * s), P((x + 0.7) * s, y + 1.5, -6.04 * s), P((x + 0.7) * s, y, -6.04 * s), Kit.Paint(0xFFB458, 0.5)); _m.Box(Mat.Fabric, new Pose(P(x * s, y - 0.12, -6.1 * s), q), new V3(0.95, 0.1, 0.12) * k, dark); }
                _m.Box(Mat.Fabric, new Pose(P(0, 4.6, -6.9 * s), q), new V3(11, 0.12, 0.9) * k, dark); for (int i = 0; i <= 8; i++) _m.Beam(Mat.Fabric, P(-11 + i * 2.75, 4.7, -7.7 * s), P(-11 + i * 2.75, 5.7, -7.7 * s), q.Forward, 0.12 * k, 0.12 * k, dark); _m.Beam(Mat.Fabric, P(-11, 5.7, -7.7 * s), P(11, 5.7, -7.7 * s), V3.Up, 0.14 * k, 0.12 * k, dark);
            }
            Kit.Prism(_m, Mat.Concrete, new Pose(P(6, T + 2, 1.5), q), 0.9 * k, 0.9 * k, 0.8 * k, 0.8 * k, 7 * k, 0.1, Kit.Grey(0.7));
        }

        /// <summary>Cable car across the valley: pylons, two ropes and six cabins that travel up one side and down the other.</summary>
        private void CableCar(V3 a, V3 b)
        {
            a.y = _land.At(a.x, a.z); b.y = _land.At(b.x, b.z); V3 d = b - a; double len = Math.Sqrt(d.x * d.x + d.z * d.z); V3 dir = new V3(d.x / len, 0, d.z / len), side = new V3(dir.z, 0, -dir.x); double yaw = DM.Atan2(dir.x, dir.z); var up = new List<V3>(); int spans = Math.Max(3, (int)Math.Round(len / 210)); var q = Qd.AxisAngle(V3.Up, yaw); var tops = new List<V3>();
            for (int i = 0; i <= spans; i++) { V3 p = a + dir * (len * i / spans); bool ok = false; foreach (double sh in new double[] { 0, 18, -18, 36, -36, 54, -54 }) { V3 t = p + dir * sh; t.y = _land.At(t.x, t.z); if (_field.Clear(t.x, t.z, 3, t.y, t.y + 40, 4)) { p = t; ok = true; break; } } if (!ok) p.y = _land.At(p.x, p.z); tops.Add(p + V3.Up * (i == 0 || i == spans ? 16 : 38)); if (ok) { double h = tops[i].y - p.y; _m.At(p); Kit.Prism(_m, Mat.Concrete, new Pose(p - V3.Up * 2, q), 2.6, 2.6, 2.2, 2.2, 3, 0.5, Kit.W); Kit.Prism(_m, Mat.PanelLight, new Pose(p + V3.Up, q), 1.5, 1.5, 0.7, 0.7, h - 0.4, 0.35, Kit.W); _m.Beam(Mat.PanelDark, tops[i] - side * 5.2, tops[i] + side * 5.2, V3.Up, 0.8, 0.9, Kit.W, 0.1); for (int s = -1; s <= 1; s += 2) _m.Beam(Mat.LightAccent, tops[i] + side * (s * 5.2) - dir * 1.2 - V3.Up * 0.5, tops[i] + side * (s * 5.2) + dir * 1.2 - V3.Up * 0.5, V3.Up, 0.2, 0.2, Kit.W); } }
            const int K = 10; var pu = new List<V3>(); var pd = new List<V3>(); for (int i = 0; i < spans; i++) for (int k = 0; k < K; k++) { double t = k / (double)K; V3 p = V3.Lerp(tops[i], tops[i + 1], t) - V3.Up * (4 * 7.0 * t * (1 - t)); pu.Add(p + side * 5); pd.Add(p - side * 5); } pu.Add(tops[spans] + side * 5); pd.Add(tops[spans] - side * 5);
            for (int i = 1; i < pu.Count; i++) { _m.At(pu[i]); _m.Beam(Mat.Rubber, pu[i - 1], pu[i], V3.Up, 0.14, 0.14, Kit.W); _m.Beam(Mat.Rubber, pd[i - 1], pd[i], V3.Up, 0.14, 0.14, Kit.W); }
            var m = new MeshSet(); Kit.Prism(m, Mat.PanelAccent, new Pose(new V3(0, -5.6, 0), Qd.Identity), 1.15, 1.7, 1.35, 1.95, 1.1, 0.35, Kit.W, false, true); Kit.Prism(m, Mat.Facade, new Pose(new V3(0, -4.5, 0), Qd.Identity), 1.35, 1.95, 1.3, 1.9, 1.35, 0.35, Kit.Grey(0.3), false); Kit.Prism(m, Mat.PanelLight, new Pose(new V3(0, -3.15, 0), Qd.Identity), 1.36, 1.96, 1.0, 1.5, 0.4, 0.35, Kit.W); m.Beam(Mat.PanelDark, new V3(0, -2.8, 0), new V3(0, 0, 0), V3.Forward, 0.16, 0.3, Kit.W); m.Beam(Mat.PanelDark, new V3(0, 0.05, -0.9), new V3(0, 0.05, 0.9), V3.Up, 0.2, 0.3, Kit.W);
            pd.Reverse(); var loop = new List<V3>(pu); loop.AddRange(pd); var path = loop.ToArray(); double total = 0; for (int i = 0; i < path.Length; i++) total += V3.Distance(path[i], path[(i + 1) % path.Length]); for (int i = 0; i < 10; i++) _d.Props.Add(new Prop { Mesh = m, Base = new Pose(V3.Zero, q), Path = path, Trip = total / 7.0, Phase = i / 10.0 });
        }

        /// <summary>Snow fences in rows on open slopes.</summary>
        private void Fences()
        {
            Scatter(64, 40, 12, 9, (x, z, h, s, d) => s < 0.03 || s > 0.2 || d > 60 ? 0 : 0.34, (p, d, r) => { V3 n = _land.NormalAt(p.x, p.z); V3 down = new V3(n.x, 0, n.z); if (down.LengthSq < 1e-4) return; down = down.Normalized; V3 al = new V3(down.z, 0, -down.x); for (int i = -4; i < 4; i++) { V3 a = p + al * (i * 2.6), b = p + al * ((i + 1) * 2.6); a.y = _land.At(a.x, a.z); b.y = _land.At(b.x, b.z); if (!Room(a, 1, 3)) continue; _m.At(p, true); _m.Beam(Mat.Bark, a - V3.Up * 0.3, a + V3.Up * 1.7, al, 0.12, 0.12, Kit.W); for (int k = 0; k < 4; k++) _m.Beam(Mat.Bark, a + V3.Up * (0.45 + k * 0.36), b + V3.Up * (0.45 + k * 0.36), V3.Up, 0.05, 0.16, Kit.Grey(0.9)); } });
        }
    }
}
