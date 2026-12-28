using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    public sealed partial class Scenery
    {
        // ================================================================ Cloudline

        /// <summary>Slim white mast with a fork, for roads that float far above the clouds.</summary>
        private void SkyMast(V3 top, double ground, double yaw, double width, double bank)
        {
            _m.At(top); var q = Qd.AxisAngle(V3.Up, yaw); double g = ground - 26, h = top.y - g, fork = Math.Min(15, h * 0.3), hw = width * 0.34; V3 b = new V3(top.x, g, top.z), f = top - V3.Up * fork;
            _m.Lathe(Mat.PanelLight, new Pose(b, q), new double[] { 1.5 + h * 0.012, 0, 1.15, h - fork - 1.5, 0.9, h - fork }, 12, Kit.W); _m.Lathe(Mat.PanelDark, new Pose(b, q), new double[] { 1.25, h - fork - 2.8, 1.65, h - fork - 2.4, 1.65, h - fork - 1.2, 1.1, h - fork - 0.7 }, 12, Kit.W, true); _m.Lathe(Mat.LightAccent, new Pose(b, q), new double[] { 1.68, h - fork - 2.0, 1.68, h - fork - 1.6 }, 12, Kit.W, true);
            for (int s = -1; s <= 1; s += 2) { V3 e = top + q * (Qd.AxisAngle(V3.Forward, bank) * new V3(s * hw, 0, 0)); _m.Beam(Mat.PanelLight, f - V3.Up * 0.6, e + V3.Up * 0.2, q.Forward, 1.5, 0.9, Kit.W, 0.2); _m.Beam(Mat.PanelLight, f + (e - f) * 0.55, e + (top - e) * 0.72 - V3.Up * 0.1, q.Forward, 0.8, 0.6, Kit.W, 0.1); }
            _m.Beam(Mat.PanelDark, top + q * new V3(-hw * 1.1, -0.1, 0), top + q * new V3(hw * 1.1, -0.1, 0), V3.Up, 1.4, 0.5, Kit.W);
        }

        private void HighAir()
        {
            var r = new Rng(_seed + 3); Venue(); if (_b.Open != null) { Highland(); return; } Road a = _d.Roads[0]; var put = new List<V3>();
            // The long bends turn round something: a tower with a garden at its waist, seen from the first to the last metre of the slide.
            Heart(a, a.MarkS("first slide") + 235, -176, 26, -20, r, put); Heart(a, a.MarkS("wall") + 285, 140, 40, -34, r, put); Heart(a, a.MarkS("needle") + 376, 232, 46, -16, r, put); Heart(a, a.MarkS("hook") + 190, 205, 30, -22, r, put);
            // hanging gardens beside the road
            for (int i = 0; i < 900 && put.Count < 20; i++)
            {
                double s = r.Range(30, a.Length - 30), R = r.Range(13, 27), d = r.Range(24, 110), ang = r.Range(0, DM.TAU); var n = a.Sample(s); DM.SinCos(ang, out double sn, out double cs); V3 p = n.P + new V3(sn * (d + R), r.Range(-26, 14), cs * (d + R)); if (p.y < _land.At(p.x, p.z) + 12) continue; bool ok = true;
                foreach (var q in put) if ((q - p).Length < 120) { ok = false; break; } if (!ok || !_field.Clear(p.x, p.z, R + 5, p.y - 18, p.y + 16, 3)) continue; put.Add(p); Garden(p, R, r);
            }
            // towers that break through the clouds
            for (int i = 0, k = 0; i < 400 && k < 13; i++) { double x = r.Range(_d.Min.x - 520, _d.Max.x + 520), z = r.Range(_d.Min.z - 350, _d.Max.z + 350); if (_field.Distance(x, z, 200) < 90) continue; bool ok = true; foreach (var q in put) if (DM.Sq(q.x - x) + DM.Sq(q.z - z) < 160 * 160) { ok = false; break; } if (!ok) continue; put.Add(new V3(x, 0, z)); SkyTower(new V3(x, _land.At(x, z) - 40, z), r.Range(130, 330), r.Range(9, 17), r); k++; }
            SkyRing(a, a.MarkS("first slide") + 6, 32); SkyRing(a, a.Jumps[0].S0 + 62, 42); SkyRing(a, a.MarkS("needle") + 210, 48); SkyRing(a, a.MarkS("needle") + 545, 48); SkyRing(a, a.MarkS("finish") - 96, 34);
            uint[] ca = { 0xFFA51F, 0x16C6E8, 0xF2F4F7, 0xE8432F }; for (int i = 0; i < 4; i++) { double z0 = _d.Min.z + (_d.Max.z - _d.Min.z) * (i + 0.3) / 4, x0 = i % 2 == 0 ? _d.Min.x - 170 : _d.Max.x + 190, y = r.Range(90, 190); Airship(new[] { new V3(x0, y, z0 - 260), new V3(x0 + 40, y + 12, z0 + 260), new V3(x0 + (i % 2 == 0 ? -160 : 160), y + 6, z0 + 300), new V3(x0 + (i % 2 == 0 ? -190 : 190), y, z0 - 240) }, ca[i], i); }
        }

        /// <summary>The middle of a bend: 'inward' metres to the right of the road at s (negative: left).</summary>
        private void Heart(Road road, double s, double inward, double R, double lift, Rng r, List<V3> put)
        {
            var n = road.Sample(s); V3 right = new V3(n.T.z, 0, -n.T.x).Normalized, p = n.P + right * inward + V3.Up * lift; if (!_field.Clear(p.x, p.z, R + 6, p.y - 20, p.y + 30, 3)) return; double g = _land.At(p.x, p.z) - 40;
            Garden(p, R, r); SkyTower(new V3(p.x, g, p.z), p.y - g + R * 1.9, R * 0.30, r); put.Add(p);
        }

        /// <summary>Floating platform with a lawn, trees and a glowing rim.</summary>
        private void Garden(in V3 p, double R, Rng r)
        {
            _m.At(p); var o = new Pose(p, Qd.Identity); _m.Lathe(Mat.PanelLight, o, new double[] { R * 0.93, 0.25, R * 0.97, 0.7, R + 0.5, 0.7, R + 0.9, 0.1, R + 0.9, -1.4, R * 0.94, -2.6, R * 0.55, -5.2, R * 0.30, -8.5, R * 0.22, -13, 0.05, -15 }, 36, Kit.W, true); _m.Lathe(Mat.Holo, o, new double[] { R + 0.95, -0.85, R + 0.95, -0.45 }, 36, Kit.W, true); _m.Lathe(Mat.LightAccent, o, new double[] { R * 0.31, -8.6, R * 0.33, -8.1 }, 20, Kit.W, true);
            // lawn: gentle mounds inside the rim
            var g = _m.Part(Mat.Terrain); int first = g.Pos.Count; const int A = 22, K = 5; int sd = r.Range(1, 9999); Func<double, double, double> H = (x, z) => { double q = Math.Sqrt(x * x + z * z) / R; return (1 - q * q) * R * 0.16 * (0.55 + 0.9 * Noise.Fbm(x / (R * 0.8), z / (R * 0.8), 2, sd)) + 0.25; };
            for (int k = 0; k <= K; k++) for (int i = 0; i <= A; i++) { DM.SinCos(i * DM.TAU / A, out double s, out double c); double q = R * 0.94 * k / K, x = s * q, z = c * q, h = H(x, z); V3 nn = new V3(H(x - 1, z) - H(x + 1, z), 2, H(x, z - 1) - H(x, z + 1)).Normalized; MeshSet.V(g, p + new V3(x, h, z), nn, V3.Right, -1f, p.x + x, p.z + z, new F4(50, 0, 0, 0), C32.From(DM.Clamp01(Noise.Fbm(x / 9, z / 9, 2, sd) + 0.4), 0, 0, 0)); }
            for (int k = 0; k < K; k++) for (int i = 0; i < A; i++) { int q = first + k * (A + 1) + i; MeshSet.T(g, q, q + A + 1, q + A + 2); MeshSet.T(g, q, q + A + 2, q + 1); }
            int trees = (int)(R * 0.75); for (int i = 0; i < trees; i++) { double a = r.Range(0, DM.TAU), d = R * 0.82 * Math.Sqrt(r.Next()); DM.SinCos(a, out double s, out double c); V3 t = p + new V3(s * d, H(s * d, c * d), c * d); int kind = r.Range(0, 10); if (kind < 4) { double h = r.Range(6, 11); Plants.StonePine(_m, t, h, r, 0.7, 0.62); Crowned(t + V3.Up * (h * 0.86), h * 0.4, h * 0.17, 0.55); } else if (kind < 7) Plants.Cypress(_m, t, r.Range(6, 11), r, 0.7, 0.42); else Plants.Bush(_m, t, r.Range(1.2, 2.4), r, 0, 0.6, 3); }
        }

        private void SkyTower(in V3 p, double h, double R, Rng r)
        {
            _m.At(p); var o = new Pose(p, Qd.AxisAngle(V3.Up, r.Range(0, DM.TAU))); const int N = 24; int decks = 3 + (int)(h / 60); _m.Lathe(Mat.Facade, o, new double[] { R * 0.82, 0, R * 0.70, h * 0.5, R * 0.56, h * 0.93 }, N, Kit.Grey(0.95)); for (int i = 0; i < 6; i++) { DM.SinCos(i * DM.TAU / 6, out double s, out double c); V3 a = o.TransformPoint(new V3(s * R, 0, c * R)), b = o.TransformPoint(new V3(s * R * 0.74, h * 0.97, c * R * 0.74)); _m.Beam(Mat.PanelLight, a, b, new V3(s, 0, c), R * 0.2, R * 0.14, Kit.W, 0.3); }
            for (int i = 1; i <= decks; i++) { double t = 0.25 + 0.68 * i / decks, y = h * t, rr = R * (1.32 - 0.4 * t) * r.Range(0.95, 1.2); _m.Lathe(Mat.PanelLight, o, new double[] { rr * 0.6, y - 2.2, rr, y, rr, y + 1.0, rr * 0.7, y + 1.4 }, N, Kit.W, true); _m.Lathe(i % 2 == 0 ? Mat.LightAccent : Mat.Holo, o, new double[] { rr + 0.05, y + 0.3, rr + 0.05, y + 0.7 }, N, Kit.W, true); }
            _m.Lathe(Mat.PanelLight, o, new double[] { R * 0.78, h * 0.93, R * 0.80, h * 0.965, R * 0.5, h, 0.6, h * 1.02, 0.35, h * 1.13, 0.05, h * 1.16 }, N, Kit.W, true); _m.Box(Mat.LightWhite, new Pose(p + V3.Up * (h * 1.16), Qd.Identity), new V3(0.5, 0.5, 0.5), Kit.Paint(0xFF2A1A, 1));
        }

        /// <summary>Huge ring the road flies through. Skipped where another road would cut it.</summary>
        private void SkyRing(Road road, double s, double R)
        {
            if (s > road.Length - 60) return; var n = road.Sample(s); V3 f = new V3(n.T.x, 0, n.T.z).Normalized, right = V3.Cross(V3.Up, f), c = n.P + V3.Up * (R * 0.16); const int N = 40; for (int i = 0; i < N; i += 2) { DM.SinCos(i * DM.TAU / N, out double sn, out double cs); V3 q = c + right * (sn * R) + V3.Up * (cs * R); if (!_field.Clear(q.x, q.z, 4, q.y - 3, q.y + 3, 2, road, s - 30, s + 30)) return; }
            for (int i = 0; i < N; i++)
            {
                DM.SinCos(i * DM.TAU / N, out double s0, out double c0); DM.SinCos((i + 1) * DM.TAU / N, out double s1, out double c1); V3 u0 = right * s0 + V3.Up * c0, u1 = right * s1 + V3.Up * c1, a = c + u0 * R, b = c + u1 * R; _m.At(a); bool thick = i % 5 == 0; double k = thick ? 1.25 : 1; V3 mid = (u0 + u1).Normalized; V3 d = (b - a).Normalized * 0.12;
                _m.Beam(thick ? Mat.PanelDark : Mat.PanelLight, a - d, b + d, mid, 5.2 * k, 2.4 * k, Kit.W, 0.45); _m.Beam(Mat.Holo, a - mid * 1.32, b - mid * 1.32, mid, 1.0, 0.1, Kit.W); for (int e = -1; e <= 1; e += 2) _m.Beam(Mat.LightAccent, a + f * (e * 2.7 * k), b + f * (e * 2.7 * k), mid, 0.14, 0.5, Kit.W);
            }
            double g = _land.At(c.x, c.z) - 30; V3 foot = c - V3.Up * R; if (foot.y > g) { _m.At(foot); _m.Lathe(Mat.PanelLight, new Pose(new V3(foot.x, g, foot.z), Qd.Look(f, V3.Up)), new double[] { 6, 0, 3.0, foot.y - g - 6, 4.4, foot.y - g }, 14, Kit.W); }
        }

        private void Airship(V3[] path, uint colour, int banner)
        {
            var m = new MeshSet(); C32 c = Kit.Paint(colour, 1.2); var fwd = Qd.AxisAngle(V3.Right, DM.HALF_PI); const double L = 26, R = 7.4; const int K = 12; var a = new double[K * 2 + 2]; for (int i = 0; i <= K; i++) { double t = i / (double)K, y = DM.Lerp(-L, L, t); a[i * 2] = Math.Max(0.02, R * DM.Pow(DM.Sin(DM.PI * DM.Pow(t, 0.86)), 0.62)); a[i * 2 + 1] = y; } m.Lathe(Mat.PanelLight, new Pose(V3.Zero, fwd), a, 20, Kit.W);
            m.Lathe(Mat.Fabric, new Pose(V3.Zero, fwd), new double[] { R * 0.985, -4.6, R * 1.012, -3, R * 1.012, -1.4, R * 0.995, -0.6 }, 20, c); for (int i = 0; i < 4; i++) { var q = Qd.AxisAngle(V3.Forward, i * DM.HALF_PI + 0.785); m.Bevel(Mat.PanelAccent, new Pose(q * new V3(0, 5.4, -19.5), q), new V3(0.22, 3.6, 3.4), 0.15, Kit.W); }
            Kit.Prism(m, Mat.PanelLight, new Pose(new V3(0, -R - 2.0, 4), Qd.Identity), 1.5, 5, 1.9, 6, 2.2, 0.6, Kit.W, true, true); Kit.Prism(m, Mat.Facade, new Pose(new V3(0, -R - 1.5, 4), Qd.Identity), 1.72, 5.4, 1.86, 5.7, 1.1, 0.6, Kit.Grey(0.3), false); for (int s = -1; s <= 1; s += 2) { V3 e = new V3(s * 4.8, -R + 1.2, -6); m.Beam(Mat.PanelDark, new V3(s * 3, -R + 2.6, -6), e, V3.Forward, 0.5, 0.2, Kit.W); m.Lathe(Mat.PanelDark, new Pose(e - V3.Forward * 1.2, fwd), new double[] { 0.7, 0, 0.9, 0.8, 0.5, 2.6 }, 10, Kit.W); double x = s * (R * 0.985); Kit.Board(m, Mat.Screen, new Pose(new V3(s * 7.35, 0.4, 5), Qd.AxisAngle(V3.Up, s * DM.HALF_PI)), 18, 4.4, Signs.Banner(banner * 2), Kit.W, 0.2); }
            // one mesh per direction of flight keeps the ship pointing where it goes
            double total = 0; for (int i = 0; i < path.Length; i++) total += V3.Distance(path[i], path[(i + 1) % path.Length]); _d.Props.Add(new Prop { Mesh = m, Path = path, Trip = total / 9.0, Phase = banner * 0.13, Turns = true });
        }
    }
}
