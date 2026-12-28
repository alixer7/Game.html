using System;

namespace Overcrest.Core
{
    /// <summary>
    /// Things that a designer places in a port: cranes, sheds, rows of containers, ships, light masts and lines of neon. All positions are
    /// metres on the map, all angles degrees (0 = north).
    /// </summary>
    public sealed partial class Scenery
    {
        /// <summary>A crane that loads ships; its boom points along yaw. wide and deep: metres from the middle to its legs, across the boom and along it.</summary>
        public void PortCrane(double x, double z, double yaw, double height, double wide = 8.5, double deep = 10) { Crane(On(x, z), yaw * DM.DEG, height, wide, deep); for (int i = -1; i <= 1; i += 2) for (int k = -1; k <= 1; k += 2) { V3 o = Qd.AxisAngle(V3.Up, yaw * DM.DEG) * new V3(i * wide, 0, k * deep); Around(x + o.x, z + o.z, 2.6); } }

        /// <summary>A shed with roller doors and signs; half its width across yaw and half its depth along it.</summary>
        public void Depot(double x, double z, double yaw, double halfWidth, double halfDepth, double height, int sign = 0) { Shed(On(x, z), yaw * DM.DEG, halfWidth, halfDepth, height, sign); }

        /// <summary>A block of containers: rows beside each other, bays behind each other, stacked up to so many high. All of it is solid.</summary>
        public void Boxes(double x, double z, double yaw, int rows, int bays, int high, int seed = 0)
        {
            var q = Qd.AxisAngle(V3.Up, yaw * DM.DEG); var r = new Rng(_seed + 77 + seed * 13); V3 o = On(x, z);
            for (int i = 0; i < rows; i++) for (int k = 0; k < bays; k++)
            {
                int n = Math.Max(1, high - (r.Chance(0.55) ? 0 : 1) - (r.Chance(0.2) ? 1 : 0)); V3 p = o + q * new V3((i - (rows - 1) * 0.5) * 2.62, 0, (k - (bays - 1) * 0.5) * 12.6); p.y = LandAt(p.x, p.z); Stack(p, q, n, r, true); for (int e = -1; e <= 1; e++) { V3 w = p + q * new V3(0, 0, e * 4.4); Around(w.x, w.z, 1.9); }
            }
        }

        /// <summary>Containers along both sides of a road on a platform, up to its lanes, so that the platform looks like a stack of them. half: metres to the wall of the platform.</summary>
        public void Clad(Road road, double s0, double s1, double half, int seed = 0)
        {
            var r = new Rng(_seed + 177 + seed * 13); int n = Math.Max(1, (int)Math.Round((s1 - s0) / 12.4)); double step = (s1 - s0) / n;
            for (int i = 0; i < n; i++) for (int side = -1; side <= 1; side += 2)
            {
                var f = road.Sample(s0 + (i + 0.5) * step); V3 flat = new V3(f.T.x, 0, f.T.z).Normalized, right = new V3(flat.z, 0, -flat.x), c = f.P + right * (side * (half + 1.24)); double low = LandAt(c.x, c.z), top = Math.Min(road.Sample(s0 + i * step + 0.5).P.y, road.Sample(s0 + (i + 1) * step - 0.5).P.y) - 0.1; if (top - low < 1.2) continue;
                var q = Qd.Look(flat, V3.Up); int colour = r.Range(0, 10); _m.At(c); for (double y = top - 1.29; y > low - 1.29; y -= 2.62) { if (r.Chance(0.6)) colour = r.Range(0, 10); Container(new V3(c.x, y, c.z), q, colour); }
                Solid(new Pose(new V3(c.x, (top + low) * 0.5, c.z), q), new V3(1.22, (top - low) * 0.5, Math.Min(6.08, step * 0.5)));
            }
        }

        /// <summary>
        /// A ship with its stern at a point, afloat along yaw. length: of the part with straight sides; the bow is 54 metres more. deck: height
        /// of its deck, which is a block or a plate of the ground of its own. free: metres to both sides of the middle that stay without cargo.
        /// </summary>
        public void Vessel(double x, double z, double yaw, double length, double half, double deck, double free, uint paint = 0x1E2C46, bool bridge = true, int seed = 0, double from = 40)
        {
            var q = Qd.AxisAngle(V3.Up, yaw * DM.DEG); V3 o = new V3(x, 0, z), u = V3.Up; V3 P(double a, double b, double c) { return o + q * new V3(a, b, c); } const int N = 26; double all = length + 54, w = half + 0.5; C32 hull = Kit.Paint(paint, 1.2), red = Kit.Paint(0x8E2B2B, 1.0); var r = new Rng(_seed + 31 + seed);
            V3 T(int k, int i, int row)
            {
                double t = i / (double)N, c = t * all, bow = DM.Smooth((c - length) / 54 * 0.94), sx = k == 0 ? -1 : 1, out0 = w * (1 - 0.96 * bow * bow), y = deck + 0.95 + 3.6 * DM.Smooth((c - length + 6) / 40);
                return row == 0 ? P(sx * out0, y, c + 6 * bow * bow) : row == 1 ? P(sx * out0 * (1 - 0.12 * bow), 2.6, c) : P(sx * w * (0.92 - 0.90 * bow * bow), -3, c - 5 * bow);
            }
            for (int i = 0; i < N; i++)
            {
                _m.At(T(0, i, 0)); for (int row = 0; row < 2; row++) { C32 c = row == 0 ? hull : red; _m.Quad(Mat.PanelLight, T(0, i + 1, row + 1), T(0, i + 1, row), T(0, i, row), T(0, i, row + 1), c); _m.Quad(Mat.PanelLight, T(1, i, row + 1), T(1, i, row), T(1, i + 1, row), T(1, i + 1, row + 1), c); }
                // the bulwark from inside, the deck of the bow, and a line of light along the hull
                V3 d = u * 0.95; _m.Quad(Mat.PanelLight, T(0, i, 0) - d, T(0, i, 0), T(0, i + 1, 0), T(0, i + 1, 0) - d, Kit.W); _m.Quad(Mat.PanelLight, T(1, i + 1, 0) - d, T(1, i + 1, 0), T(1, i, 0), T(1, i, 0) - d, Kit.W); if (i * all / N > length - all / N) _m.Quad(Mat.PanelDark, T(0, i, 0) - d, T(0, i + 1, 0) - d, T(1, i + 1, 0) - d, T(1, i, 0) - d, Kit.W);
                for (int k = 0; k < 2; k++) { V3 ox = q.Right * (k == 0 ? -0.07 : 0.07) - u * 1.5; _m.Beam(Mat.LightAccent, T(k, i, 0) + ox, T(k, i + 1, 0) + ox, u, 0.08, 0.26, Kit.W); }
            }
            V3 s0 = T(0, 0, 0) - u * 1.1, s1 = T(1, 0, 0) - u * 1.1; _m.At(o); _m.Quad(Mat.PanelLight, T(0, 0, 2), s0, s1, T(1, 0, 2), hull); for (int k = -1; k <= 1; k += 2) Solid(new Pose(P(k * (half + 0.3), deck + 0.4, length * 0.5), q), new V3(0.3, 0.6, length * 0.5));
            if (bridge)
            {
                V3 b = P(0, deck, length - 9); _m.At(b); Kit.Prism(_m, Mat.PanelLight, new Pose(b, q), half * 0.72, 7, half * 0.68, 6.4, 9, 0.8, Kit.W); Kit.Prism(_m, Mat.Facade, new Pose(b + u * 9, q), half * 0.62, 5.6, half * 0.62, 5.6, 6.8, 0.6, Kit.Grey(0.6)); Kit.Prism(_m, Mat.PanelLight, new Pose(b + u * 15.6, q), half * 0.94, 4.9, half * 0.94, 4.9, 0.6, 0.4, Kit.W);
                Kit.Prism(_m, Mat.Facade, new Pose(b + u * 16.2, q), half * 0.9, 4.2, half * 0.92, 4.6, 3.4, 0.5, Kit.Grey(0.25)); Kit.Prism(_m, Mat.PanelLight, new Pose(b + u * 19.6, q), half * 0.95, 5, half * 0.92, 4.4, 0.7, 0.4, Kit.W); _m.Tube(Mat.Steel, b + u * 20, b + u * 33, 0.3, 0.1, 6, Kit.W); _m.Box(Mat.Holo, new Pose(b + u * 33, q), new V3(0.4, 0.4, 0.4), Kit.W);
                for (int i = -1; i <= 1; i += 2) { Kit.Prism(_m, Mat.PanelAccent, new Pose(b + u * 20 + q * new V3(i * 6, 0, 1), q), 2.0, 2.8, 1.6, 2.2, 6, 0.5, Kit.W); V3 l = b + u * 15.4 + q * new V3(i * half * 0.6, 0, -5.4); _m.Box(Mat.LightWhite, new Pose(l, q), new V3(1.4, 0.2, 0.1), Kit.W); _d.Lamps.Add(new Lamp(l - q.Forward * 0.4, (q * new V3(-i * 0.2, -0.45, -1)).Normalized, new F4(3.0f, 2.9f, 2.7f, 1), 60, 80, deck)); }
                Kit.Board(_m, Mat.Screen, new Pose(b + u * 6 - q.Forward * 7.3, q * Qd.AxisAngle(u, DM.PI)), half, half * 0.12, Signs.Name, Accent, 0.3); Solid(new Pose(b + u * 9, q), new V3(half * 0.72, 9, 7));
            }
            for (int side = -1; side <= 1; side += 2) for (double c = from; c < length - 22; c += 13) for (double a = half - 1.7; a - 1.3 > free; a -= 2.6)
            {
                V3 p = P(side * a, deck, c); int n = r.Range(1, 5); if (r.Chance(0.12)) continue; while (n > 0 && !_field.Clear(p.x, p.z, 1.4, deck, deck + n * 2.62, 0.6)) n--; if (n > 0) Stack(p, q, n, r, true);
            }
        }

        /// <summary>A light mast with four floodlights, standing on the ground.</summary>
        public void Flood(double x, double z, double height = 22, double bright = 10, double reach = 60)
        {
            V3 p = On(x, z); _m.At(p); _m.Lathe(Mat.PanelDark, new Pose(p, Qd.Identity), new[] { 0.55, -0.4, 0.5, 1.0, 0.3, 1.2, 0.2, height }, 10, Kit.W); _m.Lathe(Mat.PanelAccent, new Pose(p, Qd.Identity), new[] { 0.75, -0.3, 0.75, 0.9, 0.5, 1.0 }, 10, Kit.W); V3 top = p + V3.Up * height; _m.Lathe(Mat.PanelDark, new Pose(top, Qd.Identity), new[] { 0.2, -0.3, 1.9, 0, 1.9, 0.25, 0.1, 0.3 }, 14, Kit.W);
            for (int i = 0; i < 4; i++) { var q = Qd.AxisAngle(V3.Up, i * DM.HALF_PI + 0.4); _m.Box(Mat.LightWhite, new Pose(top + q * new V3(0, -0.35, 1.5), q * Qd.AxisAngle(new V3(1, 0, 0), 0.7)), new V3(0.75, 0.1, 0.4), Kit.W); } Around(x, z, 0.9); Solid(new Pose(p + V3.Up * 3, Qd.Identity), new V3(0.4, 3.4, 0.4));
            if (_theme.Env.Night > 0) { float b = (float)bright; _d.Lamps.Add(new Lamp(top - V3.Up * 0.5, -V3.Up, new F4(1.0f * b, 0.80f * b, 0.55f * b, 1), 180, reach, p.y)); }
        }

        /// <summary>Light masts beside a road, in turn on its left and right, so many metres from its edge.</summary>
        public void Floods(Road road, double from, double to, double gap, double outside = 5, double height = 20, double bright = 9, double reach = 58)
        {
            int n = Math.Max(1, (int)Math.Round((to - from) / gap));
            for (int i = 0; i <= n; i++)
            {
                double s = from + (to - from) * i / n; var sp = road.SpanAt(s, out bool hole); if (hole || sp == null) continue; var a = road.Sample(s); V3 t0 = road.Sample(s - 8).T, t1 = road.Sample(s + 8).T; double bend = (t0.z * t1.x - t0.x * t1.z) / 16; int side = bend > 0.003 ? -1 : bend < -0.003 ? 1 : (i & 1) * 2 - 1;
                var e = side < 0 ? sp.Left : sp.Right; double off = outside + (e.Kind == EdgeKind.Quarter ? (side < 0 ? a.QL : a.QR) + 9 : 0); V3 p = a.Point(side < 0 ? -a.WL - off : a.WR + off, 0); if (LandAt(p.x, p.z) > 1 && Clear(p.x, p.z, 2)) Flood(p.x, p.z, height, bright, reach);
            }
        }

        /// <summary>Painted lines on flat ground from place to place.</summary>
        public void Stripe(double wide, uint colour, params double[] xz)
        {
            C32 c = Kit.Paint(colour, 1.0); var no = new F4(0, 0, 0, 0);
            for (int k = 0; k + 3 < xz.Length; k += 2)
            {
                double dx = xz[k + 2] - xz[k], dz = xz[k + 3] - xz[k + 1], l = Math.Sqrt(dx * dx + dz * dz); if (l < 0.01) continue; int n = Math.Max(1, (int)Math.Ceiling(l / 40)); V3 t = new V3(dx / l, 0, dz / l), s = new V3(t.z, 0, -t.x);
                for (int i = 0; i < n; i++)
                {
                    double x0 = xz[k] + dx * i / n, z0 = xz[k + 1] + dz * i / n, x1 = xz[k] + dx * (i + 1) / n, z1 = xz[k + 1] + dz * (i + 1) / n; _m.At(On((x0 + x1) * 0.5, (z0 + z1) * 0.5), true); var p = _m.Part(Mat.Fabric); int first = p.Pos.Count;
                    for (int e = 0; e < 4; e++) { double x = (e < 2 ? x0 : x1) + s.x * wide * ((e & 1) - 0.5), z = (e < 2 ? z0 : z1) + s.z * wide * ((e & 1) - 0.5); MeshSet.V(p, new V3(x, LandAt(x, z) + 0.03, z), V3.Up, s, 1f, x, z, no, c); }
                    MeshSet.T(p, first, first + 2, first + 3); MeshSet.T(p, first, first + 3, first + 1);
                }
            }
        }

        /// <summary>Painted places for containers: so many beside each other and behind each other, round a middle.</summary>
        public void Bays(double x, double z, double yaw, int across, int along, double wide = 3.4, double deep = 14, uint colour = 0xC9D2DA)
        {
            DM.SinCos(yaw * DM.DEG, out double s, out double c); double w = across * wide * 0.5, d = along * deep * 0.5; double X(double a, double b) => x + c * a + s * b; double Z(double a, double b) => z - s * a + c * b;
            for (int i = 0; i <= across; i++) { double a = i * wide - w; Stripe(0.16, colour, X(a, -d), Z(a, -d), X(a, d), Z(a, d)); } for (int k = 0; k <= along; k++) { double b = k * deep - d; Stripe(0.16, colour, X(-w, b), Z(-w, b), X(w, b), Z(w, b)); }
        }

        /// <summary>A forbidden zone: a frame with slanted stripes.</summary>
        public void Hatch(double x, double z, double yaw, double wide, double length, uint colour = 0xE2A81E)
        {
            DM.SinCos(yaw * DM.DEG, out double s, out double c); double w = wide * 0.5, d = length * 0.5; double X(double a, double b) => x + c * a + s * b; double Z(double a, double b) => z - s * a + c * b;
            Stripe(0.3, colour, X(-w, -d), Z(-w, -d), X(w, -d), Z(w, -d), X(w, d), Z(w, d), X(-w, d), Z(-w, d), X(-w, -d), Z(-w, -d)); for (double b = -d; b < d; b += 3.2) { double top = Math.Min(d, b + wide), share = (top - b) / wide; Stripe(0.45, colour, X(-w, b), Z(-w, b), X(-w + wide * share, top), Z(-w + wide * share, top)); }
        }

        /// <summary>A line of neon through a number of points, x, y, z after each other.</summary>
        public void Neon(double thick, bool second, params double[] xyz) { for (int i = 0; i + 5 < xyz.Length; i += 3) { V3 a = new V3(xyz[i], xyz[i + 1], xyz[i + 2]), b = new V3(xyz[i + 3], xyz[i + 4], xyz[i + 5]); _m.At((a + b) * 0.5); _m.Beam(second ? Mat.Holo : Mat.LightAccent, a, b, Math.Abs((b - a).Normalized.y) > 0.9 ? V3.Forward : V3.Up, thick, thick, Kit.W); } }

        /// <summary>Lamps under the ceiling of a hall that also light the floor: a grid between two corners.</summary>
        public void Ceiling(double x0, double z0, double x1, double z1, double y, int nx, int nz, double bright = 1.1, double reach = 34)
        {
            for (int i = 0; i < nx; i++) for (int k = 0; k < nz; k++)
            {
                double x = x0 + (x1 - x0) * (nx == 1 ? 0.5 : i / (nx - 1.0)), z = z0 + (z1 - z0) * (nz == 1 ? 0.5 : k / (nz - 1.0)); V3 p = new V3(x, y, z); _m.At(p); _m.Box(Mat.PanelLight, new Pose(p, Qd.Identity), new V3(0.5, 0.14, 4.2), Kit.W); _m.Box(Mat.LightWhite, new Pose(p - V3.Up * 0.16, Qd.Identity), new V3(0.34, 0.04, 4.0), Kit.W);
                if (_theme.Env.Night > 0) { float b = (float)bright; _d.Lamps.Add(new Lamp(p - V3.Up * 0.5, -V3.Up, new F4(0.86f * b, 0.93f * b, 1.0f * b, 1), 180, reach, LandAt(x, z))); }
            }
        }
    }
}
