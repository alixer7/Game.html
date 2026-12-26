using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    public sealed partial class Scenery
    {
        // ================================================================ Dusk City

        private const double Block = 84, Street = 20;
        private sealed class Lot { public double X, Z, HX, HZ, Top; }
        private Dictionary<long, List<Lot>> _lots;
        private static long LotKey(double x, double z) { return ((long)Math.Floor(x / Block) << 20) + (long)Math.Floor(z / Block); }

        private double RoofAt(double x, double z)
        {
            if (_lots == null || !_lots.TryGetValue(LotKey(x, z), out var l)) return -1e9; double t = -1e9; foreach (var q in l) if (Math.Abs(x - q.X) < q.HX && Math.Abs(z - q.Z) < q.HZ) t = Math.Max(t, q.Top); return t;
        }

        /// <summary>Lowest underside of any road above a footprint, and the height of the closest road.</summary>
        private double HeadRoom(double x, double z, double hx, double hz, double margin, out double dist, out double roadY)
        {
            _field.Gather(x, z, 150, _near); double top = 1e9; dist = 1e9; roadY = 0; foreach (int k in _near) { var s = _field.All[k]; double w = Math.Max(s.WL, s.WR), dx = Math.Max(0, Math.Abs(s.P.x - x) - hx), dz = Math.Max(0, Math.Abs(s.P.z - z) - hz), d = Math.Sqrt(dx * dx + dz * dz); double e = d - w; if (e < dist) { dist = e; roadY = s.P.y; } if (e < margin) top = Math.Min(top, s.P.y - w * Math.Abs(s.R.y) - (s.Flight ? 9 : 7)); if (s.U.y < 0.3 && e < margin + 8) top = Math.Min(top, s.P.y - 16); }
            return top;
        }

        /// <summary>Place that the track shares with a landmark: ordinary buildings inside the circle stay lower than Top.</summary>
        private struct Plot { public double X, Z, R, Top; }
        private readonly List<Plot> _plots = new List<Plot>();
        /// <summary>Middle of the climbing spiral, of the fountain bend and of the bend round the building site, at the height of the road.</summary>
        private V3 _ring, _plaza, _pit;

        private static V3 Aside(RNode n) { return new V3(n.T.z, 0, -n.T.x).Normalized; }

        private void FindPlots()
        {
            Road a = _d.Roads[0]; const double R = 54; double s0 = a.MarkS("crown") + 90; V3 c = V3.Zero; for (int k = 0; k < 40; k++) c += a.Sample(s0 + DM.TAU * R * k / 40).P / 40; _ring = c;
            var f = a.Sample(a.MarkS("turnover") - 87); _plaza = f.P + Aside(f) * 44; var t = a.Sample(a.MarkS("facade") - 92); _pit = t.P - Aside(t) * 48;
            _plots.Add(new Plot { X = _ring.x, Z = _ring.z, R = 44, Top = _plaza.y - 14 }); _plots.Add(new Plot { X = _plaza.x, Z = _plaza.z, R = 34, Top = -1e9 }); _plots.Add(new Plot { X = _pit.x, Z = _pit.z, R = 34, Top = _pit.y - 11 });
            // The tower behind the glass front takes the place of whatever would stand there.
            double e = a.MarkS("silence"); for (double s = a.MarkS("facade") + 90; s < e - 30; s += 18) { var n = a.Sample(s); V3 p = n.P + Aside(n) * 17; _plots.Add(new Plot { X = p.x, Z = p.z, R = 16, Top = -1e9 }); }
        }

        private void CityBlocks()
        {
            FindPlots(); _lots = new Dictionary<long, List<Lot>>(); var r = new Rng(_seed + 17); double g = _d.Min.y - 12, m = 380; int i0 = (int)Math.Floor((_d.Min.x - m) / Block), i1 = (int)Math.Floor((_d.Max.x + m) / Block), j0 = (int)Math.Floor((_d.Min.z - m) / Block), j1 = (int)Math.Floor((_d.Max.z + m) / Block);
            for (int i = i0; i <= i1; i++) for (int j = j0; j <= j1; j++)
            {
                double cx = (i + 0.5) * Block, cz = (j + 0.5) * Block, half = (Block - Street) * 0.5 - 1.5; int split = r.Range(0, 10); int nx = split < 2 ? 1 : 2, nz = split < 5 ? 1 : 2; var list = new List<Lot>(); _lots[LotKey(cx, cz)] = list;
                for (int a = 0; a < nx; a++) for (int b = 0; b < nz; b++)
                {
                    double hx = half / nx - (nx > 1 ? 1.5 : 0), hz = half / nz - (nz > 1 ? 1.5 : 0), x = cx + (nx == 1 ? 0 : (a - 0.5) * half), z = cz + (nz == 1 ? 0 : (b - 0.5) * half); hx -= r.Range(0, 3.5); hz -= r.Range(0, 3.5);
                    double top = HeadRoom(x, z, hx, hz, 7, out double dist, out double ry), h; bool under = top < 1e8; if (under) { h = top - g; if (h < 6) continue; if (h > 40 && r.Chance(0.2)) h *= r.Range(0.55, 0.85); }
                    else if (dist < 150) h = Math.Max(24, ry - g + r.Range(-46, 34) + (r.Chance(0.2) ? r.Range(20, 80) : 0)); else h = r.Range(36, 120) + (r.Chance(0.16) ? r.Range(40, 130) : 0);
                    foreach (var q in _plots) { double dx = Math.Max(0, Math.Abs(q.X - x) - hx), dz = Math.Max(0, Math.Abs(q.Z - z) - hz); if (dx * dx + dz * dz < q.R * q.R && g + h > q.Top) { h = q.Top - g; under = true; } } if (h < 6) continue;
                    var lot = new Lot { X = x, Z = z, HX = hx, HZ = hz, Top = g + h }; list.Add(lot); V3 p = new V3(x, g, z); _m.At(p); bool near = dist < 60; if (under) { C32 c = C32.From(r.Range(0.4, 1.0), r.Range(0.4, 1.0), r.Range(0.5, 1.0), 1); Kit.Prism(_m, Mat.Facade, new Pose(p, Qd.Identity), hx, hz, hx, hz, h, 0.8, c, false); Roof(p + V3.Up * h, hx, hz, r, near); } else { Tower(p, 0, hx, hz, h, r, near ? 1 : 0); if (near && r.Chance(0.5)) Billboard(p + V3.Up * (h + 1), hx, hz, r); }
                    if (near && dist < 26) _b.Collision.Box(new Pose(p + V3.Up * (h * 0.5), Qd.Identity), new V3(hx, h * 0.5, hz), Surf.Barrier);
                }
            }
            // the rest of the city up to the horizon
            V3 c0 = (_d.Min + _d.Max) * 0.5; for (int k = 0; k < 330; k++) { double a = r.Range(0, DM.TAU), d = 900 + 2300 * r.Next(); DM.SinCos(a, out double s, out double c); double x = Math.Floor((c0.x + s * d) / Block) * Block + Block * 0.5, z = Math.Floor((c0.z + c * d) / Block) * Block + Block * 0.5; if (x > _d.Min.x - m - 60 && x < _d.Max.x + m + 60 && z > _d.Min.z - m - 60 && z < _d.Max.z + m + 60) continue; double core = Noise.Fbm(x / 900, z / 900, 2, _seed) + 0.35; Tower(new V3(x, g, z), 0, r.Range(12, 29), r.Range(12, 29), r.Range(30, 90) + Math.Max(0, core) * r.Range(40, 230), r, 0); }
        }

        private void Roof(in V3 p, double hx, double hz, Rng r, bool detail)
        {
            Kit.Prism(_m, Mat.Concrete, new Pose(p - V3.Up * 0.1, Qd.Identity), hx + 0.2, hz + 0.2, hx + 0.2, hz + 0.2, 0.3, 0.5, Kit.Grey(0.5)); for (int s = -1; s <= 1; s += 2) { _m.Box(Mat.PanelDark, new Pose(p + new V3(s * hx, 0.6, 0), Qd.Identity), new V3(0.25, 0.5, hz + 0.25), Kit.Paint(0x9098A4, 1.4)); _m.Box(Mat.PanelDark, new Pose(p + new V3(0, 0.6, s * hz), Qd.Identity), new V3(hx + 0.25, 0.5, 0.25), Kit.Paint(0x9098A4, 1.4)); } if (!detail) return;
            for (int i = 0; i < 7; i++) { double x = r.Range(-0.8, 0.8) * hx, z = r.Range(-0.8, 0.8) * hz; V3 q = p + new V3(x, 0.2, z); if (!_field.Clear(q.x, q.z, 2, q.y, q.y + 3.5, 0.6)) continue; if (r.Chance(0.5)) _m.Bevel(Mat.Steel, new Pose(q + V3.Up * 0.8, Qd.Identity), new V3(1.5, 0.8, 1.1), 0.12, Kit.W); else _m.Lathe(Mat.PanelLight, new Pose(q, Qd.Identity), new double[] { 1.1, 0, 1.1, 2.2, 0.9, 2.5, 0.02, 2.6 }, 10, Kit.Grey(0.7), true); }
            if (r.Chance(0.4)) { V3 q = p + new V3(r.Range(-0.4, 0.4) * hx, 0.24, r.Range(-0.4, 0.4) * hz); _m.Disc(Mat.PanelDark, q, V3.Up, 7, 24, Kit.W); _m.Lathe(Mat.LightAccent, new Pose(q, Qd.Identity), new double[] { 6.7, 0.03, 6.3, 0.03 }, 24, Kit.W, true); for (int s = -1; s <= 1; s += 2) _m.Box(Mat.PanelLight, new Pose(q + new V3(s * 1.8, 0.02, 0), Qd.Identity), new V3(0.35, 0.01, 2.8), Kit.W); _m.Box(Mat.PanelLight, new Pose(q + V3.Up * 0.02, Qd.Identity), new V3(1.8, 0.01, 0.35), Kit.W); }
        }

        /// <summary>Lit advertising wall on a roof, turned towards the closest road.</summary>
        private void Billboard(in V3 p, double hx, double hz, Rng r)
        {
            _field.Gather(p.x, p.z, 120, _near); double best = 1e9; V3 t = V3.Zero; foreach (int k in _near) { var s = _field.All[k]; double d = DM.Sq(s.P.x - p.x) + DM.Sq(s.P.z - p.z) + DM.Sq(s.P.y - p.y) * 4; if (d < best) { best = d; t = s.P; } } if (best > 1e8 || Math.Abs(t.y - p.y) > 60) return;
            V3 f = new V3(t.x - p.x, 0, t.z - p.z).Normalized; double w = r.Range(12, 20), h = w / 4.05; V3 c = p + V3.Up * (h * 0.5 + 2.6); if (!_field.Clear(c.x, c.z, w * 0.5, p.y, p.y + h + 4, 3)) return; var q = Qd.Look(f, V3.Up); Kit.Board(_m, Mat.Screen, new Pose(c, q), w, h, Signs.Banner(r.Range(0, 8)), Kit.W, 0.5, true, 0.2); for (int k = -1; k <= 1; k++) { _m.Beam(Mat.Steel, p + q.Right * (k * w * 0.36), c + q.Right * (k * w * 0.36), f, 0.3, 0.3, Kit.W); _m.Beam(Mat.Steel, p + q.Right * (k * w * 0.36) - f * 2.6, c + q.Right * (k * w * 0.36), V3.Up, 0.2, 0.2, Kit.W); }
        }

        private void City()
        {
            Venue(); CrownTower(); GlassFront(); Site(); Fountain(); Masts(46, 11, new F4(9, 6.2f, 3.9f, 1)); EdgeStuds(9, Mat.LightAccent);
        }

        /// <summary>The landmark that names the track: a tower wearing a crown of light. It stands on legs, because the road runs between them before it winds up around the shaft.</summary>
        private void CrownTower()
        {
            const double R = 23; const int N = 28; double g = _d.Min.y - 12, foot = g; V3 c = new V3(_ring.x, 0, _ring.z);
            _field.Gather(c.x, c.z, 60, _near); foreach (int k in _near) { var s = _field.All[k]; if (s.P.y < _ring.y - 32 && DM.Sq(s.P.x - c.x) + DM.Sq(s.P.z - c.z) < DM.Sq(R + 6 + Math.Max(s.WL, s.WR))) foot = Math.Max(foot, s.P.y + 14); }
            double top = _ring.y + 92, H = top - foot; V3 p = new V3(c.x, foot, c.z); _m.At(p); var o = new Pose(p, Qd.Identity); double At(double y) { return R * DM.Lerp(1, 0.80, DM.Clamp01(y / H)); }
            _m.Lathe(Mat.Facade, o, new double[] { R, 0, At(H * 0.5), H * 0.5, At(H), H }, N, Kit.Grey(0.8));
            // the foot: a dish with a ring of light, and the legs that carry it
            _m.Lathe(Mat.PanelLight, o, new double[] { 0.05, -9.5, R * 0.30, -9.0, R * 0.80, -5.5, R * 1.10, -1.2, R * 1.10, 1.6, R * 1.0, 2.4 }, N, Kit.W, true); _m.Lathe(Mat.LightAccent, o, new double[] { R * 1.105, -0.5, R * 1.105, 0.5 }, N, Kit.W, true);
            if (foot > g + 8) for (int i = 0; i < 9; i++)
            {
                DM.SinCos((i + 0.5) * DM.TAU / 9, out double s, out double k); V3 u = new V3(s, 0, k), a = p + u * (R * 0.92) - V3.Up * 1.5;
                foreach (double wide in new[] { 1.15, 1.5, 1.9, 2.4 })
                {
                    V3 b = new V3(c.x, g, c.z) + u * (R * wide); bool free = true; for (int j = 1; j <= 14 && free; j++) { V3 q = V3.Lerp(a, b, j / 14.0); free = _field.Clear(q.x, q.z, 2.4, q.y - 4, q.y + 4, 1.5); } if (!free) continue;
                    _m.Beam(Mat.PanelLight, a, b, u, 3.0, 2.2, Kit.W, 0.35); _m.Beam(Mat.LightAccent, V3.Lerp(a, b, 0.06) + u * 1.15, V3.Lerp(a, b, 0.5) + u * 1.15, u, 0.35, 0.1, Kit.W); break;
                }
            }
            for (int i = 0; i < 8; i++)
            {
                DM.SinCos(i * DM.TAU / 8, out double s, out double k); V3 u = new V3(s, 0, k), a = p + u * (R * 1.02) + V3.Up * 2, b = p + u * (R * 0.84) + V3.Up * H, t = p + u * (R * 1.36) + V3.Up * (H + 44), m = p + u * (R * 0.95) + V3.Up * (H + 20);
                _m.Beam(Mat.PanelLight, a, b, u, 2.2, 1.7, Kit.W, 0.3); _m.Beam(Mat.PanelLight, b - V3.Up * 4, m, u, 3.4, 2.4, Kit.W, 0.4); _m.Beam(Mat.PanelLight, m, t, u, 2.6, 1.8, Kit.W, 0.4);
                _m.Beam(Mat.LightAccent, b + u * 1.3, m + u * 1.3, u, 0.8, 0.1, Kit.W); _m.Beam(Mat.LightAccent, m + u * 1.0, t + u * 1.0, u, 0.7, 0.1, Kit.W); _m.Box(Mat.LightAccent, new Pose(t + V3.Up * 1.4, Qd.AxisAngle(new V3(1, 0, 1).Normalized, 0.95)), new V3(1.5, 1.5, 1.5), Kit.W);
            }
            for (double y = 9; y < H - 6; y += 13) { double rr = At(y) + 0.35; _m.Lathe(Mat.PanelLight, o, new double[] { rr, y - 0.5, rr + 0.5, y - 0.3, rr + 0.5, y + 0.9, rr, y + 1.1 }, N, Kit.W, true); _m.Lathe(Mat.LightAccent, o, new double[] { rr + 0.52, y, rr + 0.52, y + 0.5 }, N, Kit.W, true); }
            _m.Lathe(Mat.PanelLight, o, new double[] { R * 0.8, H, R * 1.0, H + 3, R * 1.0, H + 6, R * 0.5, H + 8, 0.05, H + 10 }, N, Kit.W, true); _m.Lathe(Mat.LightAccent, o, new double[] { R * 1.01, H + 4, R * 1.01, H + 5 }, N, Kit.W, true);
        }

        /// <summary>The building whose curved front is the wall of the second section. It keeps a hand's breadth away from the road and ends where another road needs the space.</summary>
        private void GlassFront()
        {
            Road a = _d.Roads[0]; double s0 = a.MarkS("facade") + 70, s1 = a.MarkS("silence") - 16, g = _d.Min.y - 12, roof = 0; const double Deep = 17, Step = 6; var from = new List<double>(); for (double s = s0; s <= s1; s += Step) { from.Add(s); roof = Math.Max(roof, a.Sample(s).P.y + 17); }
            int n = from.Count; var f = new V3[n]; var b = new V3[n]; var ok = new bool[n];
            for (int i = 0; i < n; i++)
            {
                var q = a.Sample(from[i]); V3 w = Aside(q); double up = DM.Clamp(q.U.y, 0, 1), side = Math.Sqrt(1 - up * up), d = q.WR * up + 1.5 * side + 1.1; f[i] = new V3(q.P.x, g, q.P.z) + w * d; b[i] = f[i] + w * Deep;
                ok[i] = up < 0.93; for (int k = 0; k <= 3 && ok[i]; k++) { V3 p = V3.Lerp(f[i], b[i], k / 3.0); ok[i] = _field.Clear(p.x, p.z, 2, g, roof + 8, 1.2, a, from[i] - 60, from[i] + 60); }
            }
            double run = 0; C32 glass = C32.From(0.72, 0.86, 1.0, 1), dark = Kit.Grey(0.7); V3 u = V3.Up * (roof - g);
            for (int i = 0; i + 1 < n; i++)
            {
                double len = (f[i + 1] - f[i]).Length; run += len; if (!ok[i] || !ok[i + 1]) continue; V3 f0 = f[i], f1 = f[i + 1], b0 = b[i], b1 = b[i + 1]; _m.At((f0 + b1) * 0.5 + u);
                _m.Quad(Mat.Facade, f1, f1 + u, f0 + u, f0, glass, -run); _m.Quad(Mat.Facade, b0, b0 + u, b1 + u, b1, dark, run - len); _m.Quad(Mat.Concrete, f0 + u, f1 + u, b1 + u, b0 + u, Kit.Grey(0.5)); _b.Collision.Quad(f1, f1 + u, f0 + u, f0, Surf.Barrier); _b.Collision.Quad(f0 + u, f1 + u, b1 + u, b0 + u, Surf.Barrier);
                foreach (double y in new[] { 0.55, 3.4 }) { V3 e = u + V3.Up * (y - 3.4 + 0.1), o0 = (f0 - b0).Normalized * 0.35, o1 = (f1 - b1).Normalized * 0.35; _m.Beam(y > 1 ? Mat.PanelLight : Mat.LightAccent, f0 + e + o0, f1 + e + o1, V3.Up, 0.5, y > 1 ? 0.9 : 0.4, Kit.W); }
                foreach (int end in new[] { i, i + 1 }) if (end == i && (i == 0 || !ok[i - 1])) { _m.Quad(Mat.Facade, f0, f0 + u, b0 + u, b0, dark); _b.Collision.Quad(f0, f0 + u, b0 + u, b0, Surf.Barrier); } else if (end == i + 1 && (i + 2 >= n || !ok[i + 2])) { _m.Quad(Mat.Facade, b1, b1 + u, f1 + u, f1, dark); _b.Collision.Quad(b1, b1 + u, f1 + u, f1, Surf.Barrier); }
                if (i % 4 == 1) { V3 m = (f0 + b1) * 0.5 + u; _m.Bevel(Mat.Steel, new Pose(m + V3.Up * 1.0, Qd.Look((f1 - f0).Normalized, V3.Up)), new V3(2.6, 1.0, 1.8), 0.15, Kit.W); }
            }
        }

        /// <summary>The house that is still being built: open floors, heaps and pipes on the top one, and cranes above it.</summary>
        private void Site()
        {
            var r = new Rng(_seed + 91); double g = _d.Min.y - 12, y = _pit.y - 6.5; const double H = 19; C32 raw = Kit.Grey(0.8); V3 c = new V3(_pit.x, y, _pit.z); _m.At(c);
            for (int k = 0; k < 7; k++) { double yy = y - k * 5.5; if (yy < g + 3) break; Kit.Prism(_m, Mat.Concrete, new Pose(new V3(c.x, yy - 0.45, c.z), Qd.Identity), H + 1.2, H + 1.2, H + 1.2, H + 1.2, 0.45, 0.3, raw, true, true); for (int i = -2; i <= 2; i++) for (int j = -2; j <= 2; j++) if (Math.Abs(i) == 2 || Math.Abs(j) == 2) { V3 p = new V3(c.x + i * H * 0.5, yy - 5.5, c.z + j * H * 0.5); _m.Box(Mat.Concrete, new Pose(p + V3.Up * 2.5, Qd.Identity), new V3(0.45, 2.55, 0.45), raw); if (k > 0 && (i + j & 1) == 0) _m.Box(Mat.LightWhite, new Pose(p + V3.Up * 4.8, Qd.Identity), new V3(0.8, 0.05, 0.16), Kit.Paint(0xFFD9A0, 1)); } }
            for (int i = -2; i <= 2; i++) for (int j = -2; j <= 2; j++) { V3 p = c + new V3(i * H * 0.5, 0, j * H * 0.5); if (r.Chance(0.25)) continue; double h = r.Range(1.5, 3.4); _m.Box(Mat.Concrete, new Pose(p + V3.Up * (h * 0.5), Qd.Identity), new V3(0.45, h * 0.5, 0.45), raw); for (int k = 0; k < 4; k++) _m.Beam(Mat.Steel, p + new V3((k & 1) * 0.5 - 0.25, h, (k >> 1) * 0.5 - 0.25), p + new V3((k & 1) * 0.5 - 0.25 + r.Range(-0.1, 0.1), h + r.Range(0.7, 1.3), (k >> 1) * 0.5 - 0.25), V3.Forward, 0.07, 0.07, Kit.Paint(0x8A4B2A, 1)); }
            for (int i = 0; i < 5; i++) { V3 p = c + new V3(r.Range(-13, 13), 0, r.Range(-13, 13)); double R = r.Range(2.2, 4.0); _m.Lathe(Mat.Dirt, new Pose(p, Qd.Identity), new double[] { R, 0, R * 0.72, R * 0.30, R * 0.30, R * 0.55, 0.05, R * 0.62 }, 14, Kit.W); }
            for (int k = 0; k < 2; k++) { V3 p = c + new V3(k == 0 ? -9 : 7, 0, k == 0 ? 11 : -12); var q = Qd.AxisAngle(V3.Up, r.Range(-0.5, 0.5)); for (int i = 0; i < 6; i++) { int row = i < 3 ? 0 : i < 5 ? 1 : 2, at = i < 3 ? i : i < 5 ? i - 3 : 0; V3 e = p + q * new V3((at + row * 0.5) * 1.9, 0.95 + row * 1.65, 0), d = q * new V3(0, 0, 3.2); _m.Tube(Mat.Concrete, e - d, e + d, 0.93, 0.93, 14, Kit.Grey(0.95), true, true); V3 o = d.Normalized; _m.Disc(Mat.Rubber, e - d - o * 0.04, o * -1, 0.70, 14, Kit.W); _m.Disc(Mat.Rubber, e + d + o * 0.04, o, 0.70, 14, Kit.W); } }
            // cranes: one inside the bend, the others wherever a mast and its arm find room
            int cranes = 0; for (int t = 0; t < 400 && cranes < 3; t++)
            {
                double a = r.Range(0, DM.TAU), far = cranes == 0 ? r.Range(0, 24) : r.Range(74, 170), tall = cranes == 0 ? r.Range(38, 50) : r.Range(44, 78); DM.SinCos(a, out double s, out double k); double x = _pit.x + s * far, z = _pit.z + k * far; if (!_field.Clear(x, z, 2.2, g, _pit.y + tall + 12, 3)) continue; bool low = true; foreach (var q in _plots) if (far > 40 && DM.Sq(q.X - x) + DM.Sq(q.Z - z) < DM.Sq(q.R + 8)) low = false; if (!low) continue;
                double yaw = r.Range(0, DM.TAU); DM.SinCos(yaw, out double ys, out double yc); V3 d = new V3(ys, 0, yc); bool free = true; for (int i = -3; i <= 9 && free; i++) { V3 q = new V3(x, 0, z) + d * (i * 5.0); free = _field.Clear(q.x, q.z, 2, _pit.y + tall - 9, _pit.y + tall + 6, 2); } if (!free) continue; Crane(new V3(x, Math.Max(g, RoofAt(x, z)), z), _pit.y + tall, d, r); cranes++;
            }
        }

        private void Crane(in V3 foot, double top, in V3 d, Rng r)
        {
            C32 c = Kit.Paint(0xFFB21A, 1.15); V3 head = new V3(foot.x, top, foot.z), side = V3.Cross(V3.Up, d); _m.At(head); Kit.Truss(_m, Mat.Corrugated, foot, head, d, 2.0, 0.22, c); Kit.Truss(_m, Mat.Corrugated, head + V3.Up * 1.2 - d * 14, head + V3.Up * 1.2 + d * 46, V3.Up, 1.5, 0.18, c);
            V3 peak = head + V3.Up * 9; _m.Beam(Mat.Corrugated, head + V3.Up * 1.8, peak, d, 0.6, 0.6, c); _m.Beam(Mat.Rubber, peak, head + V3.Up * 2 + d * 32, V3.Up, 0.10, 0.10, Kit.W); _m.Beam(Mat.Rubber, peak, head + V3.Up * 2 - d * 12.5, V3.Up, 0.10, 0.10, Kit.W);
            _m.Bevel(Mat.Concrete, new Pose(head - d * 12 - V3.Up * 0.8, Qd.Look(d, V3.Up)), new V3(1.1, 1.7, 1.6), 0.1, Kit.Grey(0.7)); _m.Bevel(Mat.PanelLight, new Pose(head + side * 1.9 + d * 1.2 - V3.Up * 0.3, Qd.Look(d, V3.Up)), new V3(0.9, 1.2, 1.2), 0.15, Kit.W); _m.Box(Mat.Glass, new Pose(head + side * 1.9 + d * 2.42 - V3.Up * 0.1, Qd.Look(d, V3.Up)), new V3(0.75, 0.8, 0.04), Kit.W);
            double t = r.Range(18, 40); V3 hook = head + d * t; _m.Bevel(Mat.PanelDark, new Pose(hook + V3.Up * 0.1, Qd.Look(d, V3.Up)), new V3(0.8, 0.3, 1.1), 0.1, Kit.W); double drop = r.Range(5, 11); _m.Beam(Mat.Rubber, hook, hook - V3.Up * drop, d, 0.08, 0.08, Kit.W); _m.Bevel(Mat.Steel, new Pose(hook - V3.Up * (drop + 0.5), Qd.Look(d, V3.Up)), new V3(0.4, 0.6, 0.4), 0.1, Kit.W);
            foreach (V3 q in new[] { peak, head + V3.Up * 2.4 + d * 45.6 }) _m.Box(Mat.LightWhite, new Pose(q + V3.Up * 0.5, Qd.Identity), new V3(0.45, 0.45, 0.45), Kit.Paint(0xFF2A1A, 1));
        }

        /// <summary>Round square inside the fountain bend. Its water stands still in arcs of light; nothing on this track moves.</summary>
        private void Fountain()
        {
            const double R = 25.5; double g = _d.Min.y - 12, h = _plaza.y - g; var o = new Pose(_plaza, Qd.Identity); var r = new Rng(_seed + 55); _m.At(_plaza);
            _m.Lathe(Mat.Facade, new Pose(new V3(_plaza.x, g, _plaza.z), Qd.Identity), new double[] { R - 1.2, 0, R - 1.2, h - 1.6 }, 40, C32.From(0.8, 0.9, 1, 1)); _m.Lathe(Mat.PanelLight, o, new double[] { R - 1.4, -2.2, R + 0.4, -1.4, R + 0.4, 0.2, R - 0.5, 0.2 }, 40, Kit.W, true); _m.Lathe(Mat.LightAccent, o, new double[] { R + 0.42, -0.9, R + 0.42, -0.5 }, 40, Kit.W, true);
            _m.Disc(Mat.Concrete, _plaza + V3.Up * 0.15, V3.Up, R - 0.4, 40, Kit.Grey(0.9)); _m.Lathe(Mat.Lawn, o, new double[] { R - 1.6, 0.18, R - 1.9, 0.5, R - 6.8, 0.5, R - 7.1, 0.18 }, 40, Kit.W, true);
            // three basins, each inside and above the last
            double[] rad = { 12.5, 7.0, 3.2 }, y = { 0.9, 2.4, 4.2 }; for (int i = 0; i < 3; i++) { double q = rad[i], t = y[i]; _m.Lathe(Mat.PanelLight, o, i == 0 ? new double[] { q + 0.3, 0.1, q + 0.3, t, q - 0.5, t, q - 0.5, t - 0.5 } : new double[] { q * 0.35, y[i - 1] - 0.4, q * 0.42, t - 0.9, q + 0.3, t - 0.35, q + 0.3, t, q - 0.35, t, q - 0.35, t - 0.35 }, 36, Kit.W, true); _m.Disc(Mat.Water, _plaza + V3.Up * (t - 0.22), V3.Up, q - 0.4, 36, Kit.W); _m.Lathe(Mat.Holo, o, new double[] { q + 0.32, t - 0.25, q + 0.32, t - 0.1 }, 36, Kit.W, true); }
            for (int ring = 0; ring < 2; ring++) { int n = ring == 0 ? 20 : 10; double q0 = rad[ring] - 1.1, q1 = rad[ring + 1] - 0.9, y0 = y[ring] - 0.2, y1 = y[ring + 1] - 0.2, rise = ring == 0 ? 5.2 : 4.4; for (int i = 0; i < n; i++) { DM.SinCos((i + 0.5) * DM.TAU / n, out double s, out double k); V3 u = new V3(s, 0, k), last = V3.Zero; const int K = 9; for (int j = 0; j <= K; j++) { double t = j / (double)K; V3 p = _plaza + u * DM.Lerp(q0, q1, t) + V3.Up * (DM.Lerp(y0, y1, t) + 4 * rise * t * (1 - t)); if (j > 0) _m.Beam(Mat.Holo, last, p, V3.Cross(V3.Up, u), 0.13 * (1.3 - 0.6 * t), 0.13 * (1.3 - 0.6 * t), Kit.W); last = p; } } }
            for (int i = 0; i < 5; i++) { DM.SinCos(i * DM.TAU / 5, out double s, out double k); _m.Beam(Mat.Holo, _plaza + new V3(s * 0.9, y[2], k * 0.9), _plaza + new V3(s * 0.25, y[2] + 7.5, k * 0.25), new V3(s, 0, k), 0.14, 0.14, Kit.W); }
            for (int i = 0; i < 18; i++) { double a = (i + r.Range(-0.2, 0.2)) * DM.TAU / 18, d = R - r.Range(3.4, 5.4); DM.SinCos(a, out double s, out double k); V3 p = _plaza + new V3(s * d, 0.45, k * d); if (i % 3 == 0) Plants.Cypress(_m, p, r.Range(5.5, 8), r, 0.75, 0.42); else Plants.Bush(_m, p, r.Range(1.0, 1.7), r, 0, 0.6, 3); }
        }
    }
}
