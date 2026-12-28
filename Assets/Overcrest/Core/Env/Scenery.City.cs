using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    /// <summary>
    /// A city after sunset: blocks of houses along a grid of streets, wherever the track and its squares leave them room, and the things that
    /// stand between them. All positions are metres on the map, all angles degrees (0 = north).
    /// </summary>
    public sealed partial class Scenery
    {
        // ---------------------------------------------------------------- streets and houses

        private const double Block = 84, Street = 20;

        /// <summary>Concrete on every slope that people have built. The shader draws streets and pavements on what is level with the city; the floors below it are concrete too.</summary>
        private LandSpec TownLand()
        {
            return new LandSpec { Cell = 5, Margin = 200, Far = 0, Height = (x, z, g, d) => 0, Paint = (x, z, h, slope, d) => new F4((float)DM.Smooth(1.5 - Math.Abs(h) * 2), (float)DM.Smooth(-h - 1), (float)DM.Smooth((slope - 0.02) / 0.05), 0) };
        }

        /// <summary>The ground of the rest of the city, up to the horizon.</summary>
        private LandSpec CityLand()
        {
            double x0 = _d.Min.x - 190, x1 = _d.Max.x + 190, z0 = _d.Min.z - 190, z1 = _d.Max.z + 190;
            return new LandSpec { Material = Mat.Street, Cell = 42, Margin = 420, Height = (x, z, g, d) => -0.25, Collide = false, Paint = (x, z, h, s, d) => new F4(1, 1, 1, 1), Skip = (x, z) => x > x0 && x < x1 && z > z0 && z < z1 };
        }

        /// <summary>
        /// The houses of the city. keep: where none may stand. low, high: how tall they are near the track; further away they grow. clear: metres
        /// between a house and the edge of a road.
        /// </summary>
        public void Town(Area keep, double low = 14, double high = 40, double clear = 11)
        {
            var r = new Rng(_seed + 17); const double m = 300; int i0 = (int)Math.Floor((_d.Min.x - m) / Block), i1 = (int)Math.Floor((_d.Max.x + m) / Block), j0 = (int)Math.Floor((_d.Min.z - m) / Block), j1 = (int)Math.Floor((_d.Max.z + m) / Block);
            for (int i = i0; i <= i1; i++) for (int j = j0; j <= j1; j++)
            {
                double cx = (i + 0.5) * Block, cz = (j + 0.5) * Block, half = (Block - Street) * 0.5 - 2.5; int split = r.Range(0, 10); int nx = split < 2 ? 1 : 2, nz = split < 5 ? 1 : 2; double far = _field.Distance(cx, cz, 400); bool near = far < 150; if (near) nx = nz = 2;
                for (int a = 0; a < nx; a++) for (int b = 0; b < nz; b++)
                {
                    double hx = half / nx - (nx > 1 ? 1.0 : 0), hz = half / nz - (nz > 1 ? 1.0 : 0), x = cx + (nx == 1 ? 0 : (a - 0.5) * half), z = cz + (nz == 1 ? 0 : (b - 0.5) * half), tall = r.Range(low, high), extra = r.Next(), grow = DM.Smooth((far - 90) / 260); hx -= r.Range(0, 2.5); hz -= r.Range(0, 2.5);
                    double top = Room(x, z, hx, hz, clear); if (keep != null && Inside(keep, x, z, hx + 3, hz + 3)) continue; if (top < low * 0.7) continue;
                    double h = Math.Min(top, tall + grow * (24 + 60 * extra) + (extra > 0.86 ? grow * 90 * (extra - 0.5) : 0)); V3 p = new V3(x, 0, z); double dist = _field.Distance(x, z, 200); Tower(p, 0, hx, hz, h, r, dist < 80 ? 1 : 0); if (top > 1e8 && dist < 110 && r.Chance(0.4)) Billboard(p + V3.Up * (h + 1), hx, hz, r);
                    if (dist < _b.Open.Reach + 50) { Solid(new Pose(p + V3.Up * (h * 0.5), Qd.Identity), new V3(hx, h * 0.5, hz)); double q = Math.Min(hx, hz) * 0.5; for (int u = -1; u <= 1; u += 2) for (int v = -1; v <= 1; v += 2) Around(x + u * (hx - q), z + v * (hz - q), q * 1.3); }
                }
            }
        }

        private static bool Inside(Area keep, double x, double z, double hx, double hz)
        {
            for (int i = -2; i <= 2; i++) for (int j = -2; j <= 2; j++) if (keep.Has(x + i * hx * 0.5, z + j * hz * 0.5)) return true; return false;
        }

        /// <summary>How tall a house may be on a footprint: below a bridge it keeps seven metres of air, beside a road on the ground there is none.</summary>
        private double Room(double x, double z, double hx, double hz, double clear)
        {
            double top = 1e9; _field.Gather(x, z, 90, _near);
            foreach (int k in _near) { var s = _field.All[k]; double w = Math.Max(s.WL, s.WR) + clear, dx = Math.Max(0, Math.Abs(s.P.x - x) - hx), dz = Math.Max(0, Math.Abs(s.P.z - z) - hz); if (dx * dx + dz * dz > w * w) continue; top = Math.Min(top, s.P.y - 7); }
            return top;
        }

        /// <summary>The city beyond, up to the horizon.</summary>
        private void Downtown()
        {
            var r = new Rng(_seed + 23); V3 c0 = (_d.Min + _d.Max) * 0.5; const double m = 380;
            for (int k = 0; k < 330; k++)
            {
                double a = r.Range(0, DM.TAU), d = 800 + 2400 * r.Next(); DM.SinCos(a, out double s, out double c); double x = Math.Floor((c0.x + s * d) / Block) * Block + Block * 0.5, z = Math.Floor((c0.z + c * d) / Block) * Block + Block * 0.5, core = Noise.Fbm(x / 900, z / 900, 2, _seed) + 0.35, h = r.Range(30, 90) + Math.Max(0, core) * r.Range(40, 230), hx = r.Range(12, 29), hz = r.Range(12, 29);
                if (x > _d.Min.x - m && x < _d.Max.x + m && z > _d.Min.z - m && z < _d.Max.z + m) continue; Tower(new V3(x, 0, z), 0, hx, hz, h, r, 0);
            }
        }

        /// <summary>Lit advertising wall on a roof, turned towards the closest road.</summary>
        private void Billboard(in V3 p, double hx, double hz, Rng r)
        {
            _field.Gather(p.x, p.z, 120, _near); double best = 1e9; V3 t = V3.Zero; foreach (int k in _near) { var s = _field.All[k]; double d = DM.Sq(s.P.x - p.x) + DM.Sq(s.P.z - p.z) + DM.Sq(s.P.y - p.y) * 4; if (d < best) { best = d; t = s.P; } } if (best > 1e8 || Math.Abs(t.y - p.y) > 60) return;
            V3 f = new V3(t.x - p.x, 0, t.z - p.z).Normalized; double w = r.Range(12, 20), h = w / 4.05; V3 c = p + V3.Up * (h * 0.5 + 2.6); if (!_field.Clear(c.x, c.z, w * 0.5, p.y, p.y + h + 4, 3)) return; var q = Qd.Look(f, V3.Up); Kit.Board(_m, Mat.Screen, new Pose(c, q), w, h, Signs.Banner(r.Range(0, 8)), Kit.W, 0.5, true, 0.2); for (int k = -1; k <= 1; k++) { _m.Beam(Mat.Steel, p + q.Right * (k * w * 0.36), c + q.Right * (k * w * 0.36), f, 0.3, 0.3, Kit.W); _m.Beam(Mat.Steel, p + q.Right * (k * w * 0.36) - f * 2.6, c + q.Right * (k * w * 0.36), V3.Up, 0.2, 0.2, Kit.W); }
        }

        // ---------------------------------------------------------------- what stands between them

        /// <summary>
        /// The house behind a wall ride. Its curved face follows the road that climbs onto it, a hand's breadth away. deep: metres to its
        /// back, top: height of its roof above zero.
        /// </summary>
        public void Front(Road road, double s0, double s1, double deep, double top)
        {
            int n = Math.Max(2, (int)Math.Ceiling((s1 - s0) / 5)) + 1; var f = new V3[n]; var b = new V3[n]; int side = road.Sample((s0 + s1) * 0.5).R.y > 0 ? 1 : -1; C32 glass = C32.From(0.72, 0.86, 1.0, 1), dark = Kit.Grey(0.7); double run = 0;
            for (int i = 0; i < n; i++) { var a = road.Sample(s0 + (s1 - s0) * i / (n - 1)); V3 t = new V3(a.T.x, 0, a.T.z).Normalized, o = new V3(t.z, 0, -t.x) * side, rim = a.Point(side < 0 ? -a.WL : a.WR, 0); f[i] = new V3(rim.x, -0.4, rim.z) + o * 1.7; b[i] = f[i] + o * deep; }
            V3 u = V3.Up * (top + 0.4); void Wall(V3 a, V3 c, C32 col, double from) { V3 mid = (a + c) * 0.5; _m.At(mid + u); Facing(Mat.Facade, a, c, c + u, a + u, mid - (f[0] + b[n - 1]) * 0.5, col); _b.Collision.Quad(a, c, c + u, a + u, Surf.Barrier); _b.Collision.Quad(a, a + u, c + u, c, Surf.Barrier); }
            for (int i = 0; i + 1 < n; i++)
            {
                double len = (f[i + 1] - f[i]).Length; V3 face = f[i] - b[i]; _m.At((f[i] + b[i + 1]) * 0.5 + u); _m.Quad(Mat.Facade, side < 0 ? f[i] : f[i + 1], side < 0 ? f[i] + u : f[i + 1] + u, side < 0 ? f[i + 1] + u : f[i] + u, side < 0 ? f[i + 1] : f[i], glass, side < 0 ? run : -run); Facing(Mat.Facade, b[i], b[i + 1], b[i + 1] + u, b[i] + u, -face, dark); Facing(Mat.Concrete, f[i] + u, f[i + 1] + u, b[i + 1] + u, b[i] + u, V3.Up, Kit.Grey(0.5)); run += len;
                _b.Collision.Quad(f[i], f[i] + u, f[i + 1] + u, f[i + 1], Surf.Barrier); _b.Collision.Quad(f[i + 1], f[i + 1] + u, f[i] + u, f[i], Surf.Barrier);
                V3 e0 = u + face.Normalized * 0.35, e1 = u + (f[i + 1] - b[i + 1]).Normalized * 0.35; _m.Beam(Mat.PanelLight, f[i] + e0 + V3.Up * 0.2, f[i + 1] + e1 + V3.Up * 0.2, V3.Up, 0.6, 1.0, Kit.W); _m.Beam(Mat.LightAccent, f[i] + e0 - V3.Up * 0.6, f[i + 1] + e1 - V3.Up * 0.6, V3.Up, 0.5, 0.3, Kit.W); if (i % 5 == 2) _m.Bevel(Mat.Steel, new Pose((f[i] + b[i + 1]) * 0.5 + u + V3.Up, Qd.Look((f[i + 1] - f[i]).Normalized, V3.Up)), new V3(2.6, 1.0, 1.8), 0.15, Kit.W);
            }
            Facing(Mat.Facade, f[0], b[0], b[0] + u, f[0] + u, f[0] - f[1], dark); Facing(Mat.Facade, f[n - 1], b[n - 1], b[n - 1] + u, f[n - 1] + u, f[n - 1] - f[n - 2], dark); foreach (int i in new[] { 0, n - 1 }) { _b.Collision.Quad(f[i], b[i], b[i] + u, f[i] + u, Surf.Barrier); _b.Collision.Quad(f[i], f[i] + u, b[i] + u, b[i], Surf.Barrier); }
        }

        /// <summary>
        /// A coronet of light on the edges of a roof: slender blades that lean outwards, tall and short in turn, with a line of light hanging
        /// from tip to tip. xz: corners of the roof one after the other. free: places along which nothing stands because a road passes.
        /// </summary>
        public void Coronet(double y, double height, double gap, double[] xz, params (double x, double z, double r)[] free)
        {
            int m = xz.Length / 2; V3 mid = V3.Zero; for (int i = 0; i < m; i++) mid += new V3(xz[i * 2], y, xz[i * 2 + 1]) / m; V3 last = V3.Zero; bool joined = false; V3 first = V3.Zero; int k = 0;
            for (int i = 0; i < m; i++)
            {
                V3 a = new V3(xz[i * 2], y, xz[i * 2 + 1]), c = new V3(xz[(i + 1) % m * 2], y, xz[(i + 1) % m * 2 + 1]), d = c - a; double len = d.Length; d /= len; V3 o = V3.Cross(V3.Up, d); if (V3.Dot(o, a - mid) < 0) o = -o; int parts = Math.Max(1, (int)Math.Round(len / gap));
                for (int j = 0; j < parts; j++, k++)
                {
                    V3 p = a + d * (len * j / parts), lean = (j == 0 ? (p - mid).Normalized : o); bool open = false; foreach (var q in free) open |= DM.Sq(q.x - p.x) + DM.Sq(q.z - p.z) < DM.Sq(q.r); if (open) { joined = false; continue; }
                    double h = height * (j == 0 ? 1.25 : k % 2 == 0 ? 0.62 : 0.92); V3 foot = p - V3.Up * 5 + lean * 0.4, belly = p + V3.Up * (h * 0.45) + lean * (h * 0.13), tip = p + V3.Up * h + lean * (h * 0.36); V3 side = V3.Cross(V3.Up, lean); _m.At(belly);
                    _m.Beam(Mat.PanelLight, foot, belly, side, 0.8, 2.6, Kit.W, 0.2); _m.Beam(Mat.PanelLight, belly, tip, side, 0.6, 1.7, Kit.W, 0.2); _m.Beam(Mat.LightAccent, foot + lean * 1.32, belly + lean * 1.0, side, 0.34, 0.12, Kit.W); _m.Beam(Mat.LightAccent, belly + lean * 0.95, tip + lean * 0.6, side, 0.34, 0.12, Kit.W); _m.Box(Mat.LightWhite, new Pose(tip + V3.Up * 0.8, Qd.AxisAngle(new V3(1, 0, 1).Normalized, 0.95)), new V3(0.8, 0.8, 0.8), Kit.W);
                    if (joined) Hang(last, tip); else if (k == 0) first = tip; last = tip; joined = true;
                }
            }
            if (joined && first.LengthSq > 0) Hang(last, first);
            void Hang(V3 a, V3 b) { const int N = 6; V3 p0 = a; _m.At((a + b) * 0.5); double sag = (b - a).Length * 0.16; for (int i = 1; i <= N; i++) { double t = i / (double)N; V3 p = V3.Lerp(a, b, t) - V3.Up * (4 * sag * t * (1 - t)); _m.Beam(Mat.Holo, p0, p, V3.Up, 0.22, 0.22, Kit.W); p0 = p; } }
        }

        /// <summary>A crane as it stands beside a house that is being built. Its arm points along yaw.</summary>
        public void TowerCrane(double x, double z, double yaw, double height)
        {
            DM.SinCos(yaw * DM.DEG, out double sn, out double cs); V3 foot = On(x, z), d = new V3(sn, 0, cs), head = foot + V3.Up * height, side = V3.Cross(V3.Up, d); C32 c = Kit.Paint(0xFFB21A, 1.15); var r = new Rng(_seed + (int)(x * 3 + z * 7));
            _m.At(foot + V3.Up * (height * 0.5)); Kit.Prism(_m, Mat.Concrete, new Pose(foot - V3.Up * 0.5, Qd.Look(d, V3.Up)), 2.6, 2.6, 2.4, 2.4, 1.7, 0.2, Kit.Grey(0.8)); Kit.Truss(_m, Mat.Corrugated, foot + V3.Up, head, d, 2.0, 0.22, c); _m.At(head); Kit.Truss(_m, Mat.Corrugated, head + V3.Up * 1.2 - d * 14, head + V3.Up * 1.2 + d * 46, V3.Up, 1.5, 0.18, c);
            V3 peak = head + V3.Up * 9; _m.Beam(Mat.Corrugated, head + V3.Up * 1.8, peak, d, 0.6, 0.6, c); _m.Beam(Mat.Rubber, peak, head + V3.Up * 2 + d * 32, V3.Up, 0.10, 0.10, Kit.W); _m.Beam(Mat.Rubber, peak, head + V3.Up * 2 - d * 12.5, V3.Up, 0.10, 0.10, Kit.W);
            _m.Bevel(Mat.Concrete, new Pose(head - d * 12 - V3.Up * 0.8, Qd.Look(d, V3.Up)), new V3(1.1, 1.7, 1.6), 0.1, Kit.Grey(0.7)); _m.Bevel(Mat.PanelLight, new Pose(head + side * 1.9 + d * 1.2 - V3.Up * 0.3, Qd.Look(d, V3.Up)), new V3(0.9, 1.2, 1.2), 0.15, Kit.W); _m.Box(Mat.Glass, new Pose(head + side * 1.9 + d * 2.42 - V3.Up * 0.1, Qd.Look(d, V3.Up)), new V3(0.75, 0.8, 0.04), Kit.W);
            V3 hook = head + d * r.Range(24, 38); double drop = r.Range(7, 13); _m.Beam(Mat.Rubber, hook, hook - V3.Up * drop, d, 0.08, 0.08, Kit.W); _m.Bevel(Mat.Steel, new Pose(hook - V3.Up * (drop + 0.5), Qd.Look(d, V3.Up)), new V3(0.4, 0.6, 0.4), 0.1, Kit.W); foreach (V3 q in new[] { peak, head + V3.Up * 2.4 + d * 45.6 }) _m.Box(Mat.LightWhite, new Pose(q + V3.Up * 0.5, Qd.Identity), new V3(0.45, 0.45, 0.45), Kit.Paint(0xFF2A1A, 1));
            for (int i = -1; i <= 1; i += 2) { V3 l = head - V3.Up * 1.2 + side * (i * 1.1); _m.Box(Mat.LightWhite, new Pose(l, Qd.Look(d, V3.Up)), new V3(0.6, 0.35, 0.2), Kit.W); } if (_theme.Env.Night > 0) _d.Lamps.Add(new Lamp(head - V3.Up * 1.5, (d * 0.5 - V3.Up).Normalized, new F4(9, 8, 6.4f, 1), 130, Math.Min(180, height * 2.6), foot.y));
            Solid(new Pose(foot + V3.Up * 3, Qd.Look(d, V3.Up)), new V3(2.5, 3.6, 2.5)); Around(x, z, 3.2);
        }

        /// <summary>Concrete pipes in a pile, so many beside each other in the lowest row. They lie along yaw.</summary>
        public void PipeStack(double x, double z, double yaw, int wide = 3, double radius = 1.15, double length = 7)
        {
            var q = Qd.AxisAngle(V3.Up, yaw * DM.DEG); V3 o = On(x, z), r = q * V3.Right, d = q * V3.Forward; _m.At(o); double top = 0;
            for (int row = 0; row < wide; row++) for (int i = 0; i < wide - row; i++) { V3 e = o + r * ((i - (wide - row - 1) * 0.5) * radius * 2.02) + V3.Up * (radius * (1 + row * 1.74)), h = d * (length * 0.5); top = Math.Max(top, radius * (2 + row * 1.74)); _m.Tube(Mat.Concrete, e - h, e + h, radius, radius, 14, Kit.Grey(0.95 - 0.12 * ((i + row) % 2)), true, true); _m.Disc(Mat.Rubber, e - h - d * 0.04, -d, radius * 0.76, 14, Kit.W); _m.Disc(Mat.Rubber, e + h + d * 0.04, d, radius * 0.76, 14, Kit.W); }
            Solid(new Pose(o + V3.Up * (top * 0.5), q), new V3(wide * radius, top * 0.5, length * 0.5)); int n = Math.Max(1, (int)Math.Round(length / (wide * radius * 1.4))); for (int i = 0; i < n; i++) { V3 c = o + d * (length * ((i + 0.5) / n - 0.5)); Around(c.x, c.z, wide * radius * 1.12); }
        }

        /// <summary>An excavator at rest. turn: how many degrees its upper part looks away from its tracks.</summary>
        public void Digger(double x, double z, double yaw, double turn = 35, uint paint = 0xF0A81E)
        {
            const double K = 1.35; var q = Qd.AxisAngle(V3.Up, yaw * DM.DEG); var t = Qd.AxisAngle(V3.Up, (yaw + turn) * DM.DEG); V3 o = On(x, z), u = V3.Up; C32 c = Kit.Paint(paint, 1.3), grey = Kit.Grey(0.5); _m.At(o); V3 P(double a, double b, double d) { return o + t * new V3(a * K, b * K, d * K); }
            for (int i = -1; i <= 1; i += 2) { _m.Bevel(Mat.Rubber, new Pose(o + q * new V3(i * 1.25 * K, 0.5 * K, 0), q), new V3(0.34 * K, 0.5 * K, 2.3 * K), 0.36 * K, Kit.W); _m.Bevel(Mat.Steel, new Pose(o + q * new V3(i * 1.25 * K, 0.52 * K, 0), q), new V3(0.36 * K, 0.26 * K, 1.7 * K), 0.1, grey); } _m.Lathe(Mat.Steel, new Pose(o + u * (0.8 * K), q), new[] { 1.0 * K, 0, 1.0 * K, 0.35 * K }, 14, grey);
            Kit.Prism(_m, Mat.PanelLight, new Pose(P(0, 1.15, -0.5), t), 1.45 * K, 2.0 * K, 1.45 * K, 1.9 * K, 1.0 * K, 0.18, c); Kit.Prism(_m, Mat.PanelDark, new Pose(P(0, 1.1, -2.2), t), 1.4 * K, 0.55 * K, 1.3 * K, 0.45 * K, 1.35 * K, 0.2, Kit.W); Kit.Prism(_m, Mat.PanelLight, new Pose(P(-0.85, 2.15, 0.45), t), 0.6 * K, 0.95 * K, 0.52 * K, 0.7 * K, 1.35 * K, 0.1, c); _m.Box(Mat.Glass, new Pose(P(-0.85, 2.75, 1.32), t), new V3(0.46 * K, 0.5 * K, 0.05), Kit.W);
            V3 a0 = P(0.3, 1.9, 1.3), a1 = P(0.3, 4.6, 3.4), a2 = P(0.3, 4.3, 5.6), a3 = P(0.3, 1.7, 6.6); _m.Beam(Mat.PanelLight, a0, a1, t.Right, 0.75 * K, 0.5 * K, c, 0.06); _m.Beam(Mat.PanelLight, a1, a2, t.Right, 0.65 * K, 0.46 * K, c, 0.06); _m.Beam(Mat.PanelLight, a2 + (a2 - a3).Normalized * 0.8, a3, t.Right, 0.5 * K, 0.42 * K, c, 0.06); _m.Tube(Mat.Steel, P(0.3, 1.9, 2.2), P(0.3, 4.0, 3.6), 0.12 * K, 0.1 * K, 8, Kit.W); _m.Tube(Mat.Steel, P(0.3, 5.2, 3.8), P(0.3, 4.9, 5.4), 0.1 * K, 0.1 * K, 8, Kit.W);
            Kit.Prism(_m, Mat.Steel, new Pose(P(0.3, 0.75, 6.2), t), 0.7 * K, 0.35 * K, 0.7 * K, 0.7 * K, 1.0 * K, 0.1, grey); _m.Box(Mat.LightWhite, new Pose(P(-0.85, 3.6, 1.0), t), new V3(0.4 * K, 0.08, 0.1), Kit.W); if (_theme.Env.Night > 0) _d.Lamps.Add(new Lamp(P(-0.85, 3.7, 1.4), (t.Forward - u * 0.35).Normalized, new F4(1.7f, 1.6f, 1.3f, 1), 80, 34, o.y));
            Solid(new Pose(o + u * (1.7 * K), t), new V3(1.5 * K, 1.8 * K, 2.6 * K)); Solid(new Pose(P(0.3, 1.6, 6.1), t), new V3(0.8 * K, 1.6 * K, 0.9 * K)); Around(x, z, 3.2 * K); V3 w = P(0.3, 0, 6.1); Around(w.x, w.z, 1.2 * K);
        }

        /// <summary>A tram standing on its line, its middle at x, z: so many cars of thirteen metres.</summary>
        public void Tram(double x, double z, double yaw, int cars = 2, uint paint = 0xE4572E)
        {
            var q = Qd.AxisAngle(V3.Up, yaw * DM.DEG); V3 o = On(x, z), d = q * V3.Forward, r = q * V3.Right, u = V3.Up; C32 c = Kit.Paint(paint, 1.25); const double L = 12.6, Gap = 0.8, W = 1.42; double all = cars * (L + Gap) - Gap;
            for (int i = 0; i < cars; i++)
            {
                V3 m = o + d * (i * (L + Gap) - all * 0.5 + L * 0.5); _m.At(m); var p = new Pose(m, q); bool nose = i == cars - 1, tail = i == 0; double h = L * 0.5;
                Kit.Prism(_m, Mat.PanelDark, new Pose(m + u * 0.12, q), W - 0.16, h - 0.5, W - 0.16, h - 0.5, 0.5, 0.05, Kit.W); Kit.Prism(_m, Mat.PanelLight, new Pose(m + u * 0.42, q), W, h, W, h, 0.95, 0.25, c); Kit.Prism(_m, Mat.PanelLight, new Pose(m + u * 1.37, q), W, h, W - 0.04, h - 0.1, 0.12, 0.25, Kit.W); Kit.Prism(_m, Mat.PanelLight, new Pose(m + u * 2.72, q), W - 0.02, h - 0.05, W - 0.1, h - 0.2, 0.42, 0.25, c); Kit.Prism(_m, Mat.Steel, new Pose(m + u * 3.14, q), W * 0.6, h * 0.6, W * 0.5, h * 0.55, 0.32, 0.1, Kit.W);
                Kit.Prism(_m, Mat.LightWhite, new Pose(m + u * 1.5, q), W - 0.12, h - 0.2, W - 0.12, h - 0.2, 1.2, 0.2, C32.From(0.36, 0.33, 0.27, 1), false); for (int k = -4; k <= 4; k++) foreach (int s in new[] { -1, 1 }) _m.Box(Mat.PanelDark, new Pose(m + d * (k * L / 8.4) + r * (s * (W - 0.04)) + u * 2.1, q), new V3(0.06, 0.64, k % 3 == 0 ? 0.10 : 0.05), Kit.W);
                foreach (int s in new[] { -1, 1 }) _m.Beam(Mat.LightAccent, m - d * (h - 0.4) + r * (s * (W + 0.01)) + u * 0.62, m + d * (h - 0.4) + r * (s * (W + 0.01)) + u * 0.62, u, 0.05, 0.1, Kit.W); if (!nose) _m.Box(Mat.Rubber, new Pose(m + d * (h + Gap * 0.5) + u * 1.7, q), new V3(W - 0.25, 1.25, Gap * 0.5 + 0.05), Kit.W);
                foreach (int e in new[] { -1, 1 }) if (e < 0 ? tail : nose) { _m.Box(Mat.Glass, new Pose(m + d * (e * (h - 0.02)) + u * 2.1, q), new V3(W - 0.3, 0.58, 0.05), Kit.W); for (int s = -1; s <= 1; s += 2) _m.Box(Mat.LightWhite, new Pose(m + d * (e * (h + 0.01)) + r * (s * 0.95) + u * 0.95, q), new V3(0.2, 0.12, 0.04), e > 0 ? Kit.W : Kit.Paint(0xFF2A1A, 1)); }
                Solid(new Pose(m + u * 1.75, q), new V3(W, 1.75, h + Gap * 0.5)); for (int k = -1; k <= 1; k++) { V3 w = m + d * (k * 4.3); Around(w.x, w.z, 2.0); }
            }
        }

        /// <summary>
        /// A great fountain whose water stands still in arcs of light: a ring of jets that leap towards the middle, and a bundle of them there.
        /// level: height of the water. Cars fly over it and drive through it.
        /// </summary>
        public void Jets(double x, double z, double level, double radius, int count, double height, double middle)
        {
            V3 o = new V3(x, level, z); _m.At(o); _m.Lathe(Mat.LightAccent, new Pose(o, Qd.Identity), new[] { radius + 1.2, -0.05, radius + 1.2, 0.10, radius + 0.9, 0.10 }, 48, Kit.W, true);
            for (int i = 0; i < count; i++)
            {
                DM.SinCos((i + 0.5) * DM.TAU / count, out double s, out double c); V3 u = new V3(s, 0, c), side = new V3(c, 0, -s), last = o + u * radius; const int K = 8; _m.At(last); _m.Lathe(Mat.PanelLight, new Pose(last - V3.Up * 0.4, Qd.Identity), new[] { 0.45, 0, 0.3, 0.7, 0.1, 0.7 }, 8, Kit.W);
                for (int j = 1; j <= K; j++) { double t = j / (double)K; V3 p = o + u * (radius * (1 - 0.46 * t)) + V3.Up * (4 * height * t * (1 - t)); double w = 0.17 - 0.07 * t; _m.Beam(Mat.Holo, last, p, side, w, w, Kit.W); last = p; }
            }
            for (int i = 0; i < 12; i++) { DM.SinCos((i + 0.25) * DM.TAU / 12, out double s, out double c); double far = i % 2 == 0 ? 5.5 : 2.6, high = middle * (i % 2 == 0 ? 0.78 : 1); V3 u = new V3(s, 0, c), last = o + u * 0.7; for (int j = 1; j <= 7; j++) { double t = j / 7.0; V3 p = o + u * (0.7 + far * t) + V3.Up * (4 * high * (t * 0.8) * (1 - t * 0.8)); double w = 0.15 - 0.07 * t; _m.Beam(Mat.Holo, last, p, new V3(c, 0, -s), w, w, Kit.W); last = p; } }
            Glow(o + V3.Up * 6, radius * 2.4, 2.2, level);
        }

        /// <summary>A glass passage between two houses, high above the ground.</summary>
        public void Skywalk(double x0, double z0, double x1, double z1, double y)
        {
            V3 a = new V3(x0, y, z0), b = new V3(x1, y, z1), d = (b - a).Normalized, r = V3.Cross(V3.Up, d); double len = (b - a).Length; int n = Math.Max(2, (int)Math.Round(len / 6)); _m.At((a + b) * 0.5);
            _m.Beam(Mat.PanelLight, a, b, V3.Up, 4.4, 0.6, Kit.W); _m.Beam(Mat.PanelLight, a + V3.Up * 3.9, b + V3.Up * 3.9, V3.Up, 4.4, 0.4, Kit.W); _m.Beam(Mat.LightAccent, a - V3.Up * 0.36, b - V3.Up * 0.36, V3.Up, 1.2, 0.08, Kit.W);
            foreach (int s in new[] { -1, 1 }) { V3 o = r * (s * 2.1); Facing(Mat.Glass, a + o + V3.Up * 0.3, b + o + V3.Up * 0.3, b + o + V3.Up * 3.7, a + o + V3.Up * 3.7, o, Kit.W); Facing(Mat.LightWhite, a + o * 0.9 + V3.Up * 3.5, b + o * 0.9 + V3.Up * 3.5, b + o * 0.9 + V3.Up * 3.66, a + o * 0.9 + V3.Up * 3.66, o, Kit.W); for (int i = 0; i <= n; i++) { V3 p = V3.Lerp(a, b, i / (double)n) + o; _m.Beam(Mat.PanelLight, p, p + V3.Up * 3.8, d, 0.24, 0.24, Kit.W); if (i < n) _m.Beam(Mat.PanelLight, p + V3.Up * (i % 2 == 0 ? 0.3 : 3.7), V3.Lerp(a, b, (i + 1) / (double)n) + o + V3.Up * (i % 2 == 0 ? 3.7 : 0.3), r, 0.16, 0.16, Kit.W); } }
        }

        /// <summary>The stone edge of a quay along a road that lies below it, with a line of light under its nose. off: metres from the edge of the lane, y: height of the quay.</summary>
        public void Rim(Road road, double s0, double s1, int side, double off, double y)
        {
            int n = Math.Max(1, (int)Math.Round((s1 - s0) / 9)); V3 last = V3.Zero;
            for (int i = 0; i <= n; i++) { var a = road.Sample(s0 + (s1 - s0) * i / n); V3 p = a.Point(side < 0 ? -a.WL - off : a.WR + off, 0); p = new V3(p.x, y, p.z); V3 low = a.Point(side < 0 ? -a.WL - off + 24 : a.WR + off - 24, 0); if (i > 0 && y - LandAt(low.x, low.z, y) > 2) { V3 d = (p - last).Normalized, o = V3.Cross(V3.Up, d) * side; _m.At((p + last) * 0.5); _m.Beam(Mat.PanelLight, last + V3.Up * 0.02, p + V3.Up * 0.02, V3.Up, 1.0, 0.24, Kit.W, 0.04); _m.Beam(Shine, last - o * 0.52 - V3.Up * 0.06, p - o * 0.52 - V3.Up * 0.06, V3.Up, 0.08, 0.10, Kit.W); } last = p; }
        }

        /// <summary>Rows of solar panels on low frames, tilted to one side. nx: panels in a row, nz: rows, one behind the other every 4.2 metres.</summary>
        public void Solar(double x, double z, double yaw, int nx, int nz)
        {
            var q = Qd.AxisAngle(V3.Up, yaw * DM.DEG); V3 o = On(x, z), r = q * V3.Right, f = q * V3.Forward, u = V3.Up; double w = nx * 2.1; var lean = q * Qd.AxisAngle(V3.Right, -24 * DM.DEG); C32 blue = C32.From(0.10, 0.16, 0.34, 1);
            for (int i = 0; i < nz; i++)
            {
                V3 m = o + f * ((i - (nz - 1) * 0.5) * 4.2); _m.At(m); V3 up = lean * V3.Up, back = lean * V3.Forward; _m.Bevel(Mat.Glass, new Pose(m + u * 0.98 + up * 0.05, lean), new V3(w * 0.5, 0.04, 1.35), 0.01, blue); _m.Bevel(Mat.PanelDark, new Pose(m + u * 0.95, lean), new V3(w * 0.5 + 0.05, 0.05, 1.42), 0.02, Kit.W);
                for (int k = 0; k <= nx; k += 2) { V3 b = m + r * ((k - nx * 0.5) * 2.1); _m.Beam(Mat.Steel, b + back * 1.42 + u * 1.01 , b - back * 1.42 + u * 0.95, up, 0.07, 0.09, Kit.W); _m.Beam(Mat.Steel, b + back * 1.1 + u * 0.9, b + new V3(back.x, 0, back.z) * 1.1, f, 0.08, 0.08, Kit.W); _m.Beam(Mat.Steel, b - back * 1.1 + u * 0.9, b - new V3(back.x, 0, back.z) * 1.1, f, 0.08, 0.08, Kit.W); }
                Solid(new Pose(m + u * 0.8, q), new V3(w * 0.5, 0.8, 1.3)); for (int k = 0; k <= nx; k += 2) { V3 b = m + r * ((k - nx * 0.5) * 2.1); Around(b.x, b.z, 1.6); }
            }
        }

        /// <summary>The bare frame of a house that is being built: floors on columns, a shaft in the middle, steel that sticks out at the top. nx, nz: columns each way.</summary>
        public void Shell(double x, double z, double yaw, int nx, int nz, int floors, double pitch = 7.5, double storey = 4.2)
        {
            var q = Qd.AxisAngle(V3.Up, yaw * DM.DEG); V3 o = On(x, z), r = q * V3.Right, f = q * V3.Forward; double hx = (nx - 1) * pitch * 0.5, hz = (nz - 1) * pitch * 0.5; _m.At(o); C32 c = Kit.Grey(0.92);
            _m.Bevel(Mat.Concrete, new Pose(o + V3.Up * 0.1, q), new V3(hx + 2.4, 0.5, hz + 2.4), 0.06, Kit.Grey(0.75));
            for (int k = 1; k <= floors; k++) { _m.Bevel(Mat.Concrete, new Pose(o + V3.Up * (0.6 + k * storey), q), new V3(hx + 1.6, 0.18, hz + 1.6), 0.05, c); if (k == floors) foreach (int s in new[] { -1, 1 }) { _m.Beam(Mat.PanelAccent, o + r * (s * (hx + 1.5)) - f * (hz + 1.5) + V3.Up * (1.9 + k * storey), o + r * (s * (hx + 1.5)) + f * (hz + 1.5) + V3.Up * (1.9 + k * storey), V3.Up, 0.12, 0.2, Kit.W); _m.Beam(Mat.PanelAccent, o - r * (hx + 1.5) + f * (s * (hz + 1.5)) + V3.Up * (1.9 + k * storey), o + r * (hx + 1.5) + f * (s * (hz + 1.5)) + V3.Up * (1.9 + k * storey), V3.Up, 0.12, 0.2, Kit.W); } }
            for (int i = 0; i < nx; i++) for (int j = 0; j < nz; j++)
            {
                V3 p = o + r * (i * pitch - hx) + f * (j * pitch - hz); double h = floors * storey + 0.6 + ((i + j) % 2 == 0 ? storey * 0.8 : 0); _m.Beam(Mat.Concrete, p, p + V3.Up * h, f, 0.7, 0.7, c, 0.04); if ((i + j) % 2 == 1) foreach (int s in new[] { -1, 1 }) _m.Beam(Mat.Rubber, p + V3.Up * h + r * (s * 0.22), p + V3.Up * (h + 1.5) + r * (s * 0.24), f, 0.07, 0.3, Kit.W);
                if (i > 0 && i < nx - 1 && j > 0 && j < nz - 1) continue; _m.Box(Mat.LightWhite, new Pose(p + V3.Up * (0.4 + storey) + (o - p).Normalized * 0.6, q), new V3(0.5, 0.05, 0.12), Kit.W);
            }
            _m.Bevel(Mat.Concrete, new Pose(o + V3.Up * ((floors + 1.6) * storey * 0.5), q), new V3(3.4, (floors + 1.6) * storey * 0.5, 2.8), 0.05, Kit.Grey(0.82)); if (_theme.Env.Night > 0) Glow(o + V3.Up * (storey * 0.9), Math.Max(hx, hz) * 2, 1.1, o.y);
            Solid(new Pose(o + V3.Up * 1.6, q), new V3(hx + 2.4, 2, hz + 2.4)); double step = Math.Min(hx, hz) * 1.4; int m = Math.Max(1, (int)Math.Round(Math.Max(hx, hz) * 2 / step)); V3 d = hx > hz ? r : f; double all = Math.Max(hx, hz); for (int i = 0; i < m; i++) { V3 w = o + d * (all * (2 * (i + 0.5) / m - 1)); Around(w.x, w.z, Math.Min(hx, hz) + 3); }
        }

        /// <summary>
        /// A slender bridge for people from one quay of a canal to the other, bent upwards in its middle, on one pier that cars pass on either side.
        /// y: height of the quays, rise: how much higher it is in the middle, pier: where the pier meets the ground.
        /// </summary>
        public void Footbridge(double x0, double z0, double x1, double z1, double y, double rise, V3 pier)
        {
            V3 a = new V3(x0, y, z0), b = new V3(x1, y, z1), d = b - a; double len = d.Length; d /= len; V3 r = V3.Cross(V3.Up, d); const int N = 14; V3 P(double t) { return V3.Lerp(a, b, t) + V3.Up * (4 * rise * t * (1 - t) + 0.1); }
            for (int i = 0; i < N; i++)
            {
                V3 p = P(i / (double)N), q = P((i + 1.0) / N); _m.At((p + q) * 0.5); _m.Beam(Mat.PanelLight, p, q, V3.Up, 4.2, 0.5, Kit.W); _m.Beam(Mat.LightAccent, p - V3.Up * 0.3, q - V3.Up * 0.3, V3.Up, 0.9, 0.1, Kit.W); foreach (int s in new[] { -1, 1 }) { V3 o = r * (s * 2.0); _m.Beam(Mat.Steel, p + o + V3.Up * 1.3, q + o + V3.Up * 1.3, V3.Up, 0.09, 0.09, Kit.W); _m.Beam(Mat.Steel, p + o, p + o + V3.Up * 1.3, d, 0.07, 0.07, Kit.W); Facing(Mat.Glass, p + o + V3.Up * 0.3, q + o + V3.Up * 0.3, q + o + V3.Up * 1.2, p + o + V3.Up * 1.2, o, Kit.W); }
                _b.Collision.Quad(p - r * 2.1 + V3.Up * 0.25, q - r * 2.1 + V3.Up * 0.25, q + r * 2.1 + V3.Up * 0.25, p + r * 2.1 + V3.Up * 0.25, Surf.Asphalt); _b.Collision.Quad(p - r * 2.1 - V3.Up * 0.25, p + r * 2.1 - V3.Up * 0.25, q + r * 2.1 - V3.Up * 0.25, q - r * 2.1 - V3.Up * 0.25, Surf.Barrier);
            }
            V3 mid = P(0.5) - V3.Up * 0.25, foot = new V3(pier.x, pier.y, pier.z); double h = mid.y - foot.y; _m.At(foot + V3.Up * (h * 0.5)); foreach (int s in new[] { -1, 1 }) _m.Beam(Mat.PanelLight, foot + V3.Up * 1.2, new V3(foot.x, mid.y, foot.z) + d * (s * 7), r, 1.1, 0.8, Kit.W, 0.1); var o0 = new Pose(foot, Qd.Look(r, V3.Up)); Kit.Prism(_m, Mat.Concrete, new Pose(foot - V3.Up * 0.6, Qd.Look(r, V3.Up)), 1.25, 3.0, 0.8, 2.3, 2.6, 0.7, Kit.Grey(0.9)); Kit.Prism(_m, Mat.PanelAccent, new Pose(foot + V3.Up * 0.9, Qd.Look(r, V3.Up)), 1.16, 2.86, 1.10, 2.78, 0.4, 0.65, Kit.W);
            Solid(new Pose(foot + V3.Up * 1.6, Qd.Look(r, V3.Up)), new V3(1.05, 2.4, 2.7)); foreach (int s in new[] { -1, 0, 1 }) { V3 w = foot + r * (s * 1.7); Around(w.x, w.z, 1.4); } Glow(mid - V3.Up, 26, 0.9, foot.y);
        }

        /// <summary>White bars across a street where people walk over it. yaw: direction in which cars drive.</summary>
        public void Zebra(double x, double z, double yaw, double wide, double length = 4) { DM.SinCos(yaw * DM.DEG, out double s, out double c); int n = (int)(wide / 1.3); for (int i = 0; i < n; i++) { double a = (i - (n - 1) * 0.5) * 1.3, mx = x + c * a, mz = z - s * a; Stripe(0.62, 0xD9DDE2, mx - s * length * 0.5, mz - c * length * 0.5, mx + s * length * 0.5, mz + c * length * 0.5); } }

        private void City() { Venue(); Works(); Downtown(); }
    }
}
