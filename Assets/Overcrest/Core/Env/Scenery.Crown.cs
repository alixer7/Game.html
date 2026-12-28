using System;

namespace Overcrest.Core
{
    /// <summary>
    /// The crown of the last track: ribs that rise from the roof of a ring building, swell out and hold a plate high above its court,
    /// and what belongs to a garden at night: lights set into the ground along the way, fountains, bands of light on walls.
    /// </summary>
    public sealed partial class Scenery
    {
        /// <summary>
        /// One rib. bearing: where it stands, foot: distance of its foot from the middle, belly: the greatest distance it swells out to,
        /// rim: distance of the plate's edge, top: height of the plate above zero. It ends as a hook above the edge of the plate.
        /// </summary>
        public void Rib(double bearing, double foot, double belly, double rim, double top)
        {
            DM.SinCos(bearing * DM.DEG, out double s, out double c); V3 o = new V3(s, 0, c), across = new V3(c, 0, -s); double low = LandAt(s * foot, c * foot), h = top - low;
            // distance and height of the points that the centre line runs through
            double[] r = { foot, DM.Lerp(foot, belly, 0.42), belly, DM.Lerp(belly, rim, 0.14), DM.Lerp(belly, rim, 0.42), DM.Lerp(belly, rim, 0.72), DM.Lerp(belly, rim, 0.93), rim + 0.4 }, y = { low - 1, low + h * 0.30, low + h * 0.62, low + h * 0.88, top + 5.6, top + 7.4, top + 4.4, top - 0.4 };
            const int Step = 4; int n = (r.Length - 1) * Step + 1; var line = new V3[n]; var size = new double[n * 2]; var outer = new V3[n]; var inner = new V3[n]; var strip = new double[n * 2];
            double At(double[] v, int i, double t) { double a = v[Math.Max(0, i - 1)], b = v[i], e = v[Math.Min(v.Length - 1, i + 1)], f = v[Math.Min(v.Length - 1, i + 2)]; return 0.5 * (2 * b + (e - a) * t + (2 * a - 5 * b + 4 * e - f) * t * t + (3 * b - a - 3 * e + f) * t * t * t); }
            for (int i = 0; i < n; i++) { int k = Math.Min(r.Length - 2, i / Step); double t = i / (double)Step - k, u = i / (n - 1.0); line[i] = o * At(r, k, t) + V3.Up * At(y, k, t); size[i * 2] = DM.Lerp(2.9, 1.3, u); size[i * 2 + 1] = DM.Lerp(4.4, 1.5, u); }
            for (int i = 0; i < n; i++) { V3 d = (line[Math.Min(n - 1, i + 1)] - line[Math.Max(0, i - 1)]).Normalized, up = V3.Cross(d, across).Normalized; double half = size[i * 2 + 1] * 0.5 + 0.03; outer[i] = line[i] + up * half; inner[i] = line[i] - up * half; strip[i * 2] = size[i * 2] * 0.26; strip[i * 2 + 1] = 0.1; }
            _m.At(line[n / 2]); Kit.Loft(_m, Mat.PanelLight, line, across, size, Kit.W); Kit.Loft(_m, Mat.LightAccent, outer, across, strip, Kit.W, false); Kit.Loft(_m, Mat.LightAccent, inner, across, strip, Kit.W, false);
            // a pearl on the shoulder, a padded foot
            V3 high = line[(int)(n * 0.70)] + V3.Up * 2.2; var pearl = new double[14]; for (int i = 0; i < 7; i++) { DM.SinCos((i / 6.0 - 0.5) * DM.PI, out double sn, out double cs); pearl[i * 2] = Math.Max(0, cs) * 1.25; pearl[i * 2 + 1] = sn * 1.25; } _m.Lathe(Mat.LightWhite, new Pose(high, Qd.Identity), pearl, 12, Kit.W);
            var q = Qd.Look(o, V3.Up); V3 f0 = new V3(s * foot, low, c * foot); _m.At(f0); Kit.Prism(_m, Mat.PanelDark, new Pose(f0 - V3.Up * 1.2, q), 1.75, 2.6, 1.6, 2.4, 2.7, 0.12, Kit.W); Kit.Prism(_m, Mat.LightAccent, new Pose(f0 + V3.Up * 1.1, q), 1.78, 2.62, 1.78, 2.62, 0.22, 0.02, Kit.W);
            Solid(new Pose(f0 + V3.Up * 3, q), new V3(1.65, 5, 2.5)); Around(f0.x, f0.z, 2.7);
        }

        /// <summary>A band round a middle, between two directions and two heights above zero, seen from outside or from inside.</summary>
        public void Band(double x, double z, double radius, double from, double to, double y0, double y1, bool outside = true, Mat mat = Mat.LightAccent)
        {
            int n = Math.Max(1, (int)Math.Ceiling((to - from) * DM.DEG * radius / 5)); V3 a0 = V3.Zero;
            for (int i = 0; i <= n; i++) { DM.SinCos((from + (to - from) * i / n) * DM.DEG, out double s, out double c); V3 a = new V3(x + s * radius, y0, z + c * radius); if (i > 0) { _m.At((a0 + a) * 0.5); Facing(mat, a0, a, a + V3.Up * (y1 - y0), a0 + V3.Up * (y1 - y0), new V3(s, 0, c) * (outside ? 1 : -1), Kit.W); } a0 = a; }
        }

        /// <summary>Slender posts with a light on top along the edge of a roof: they show where it ends.</summary>
        public void Pinnacles(double x, double z, double radius, double from, double to, double gap, double height = 2.6)
        {
            int n = Math.Max(1, (int)Math.Round((to - from) / gap));
            for (int i = 0; i <= n; i++)
            {
                DM.SinCos((from + (to - from) * i / n) * DM.DEG, out double s, out double c); double px = x + s * radius, pz = z + c * radius; V3 p = new V3(px, LandAt(px - s * 1.2, pz - c * 1.2), pz); _m.At(p); var o = new Pose(p, Qd.Identity);
                _m.Lathe(Mat.PanelLight, o, new[] { 0.42, -1.4, 0.42, 0.25, 0.17, 0.5, 0.13, height - 0.5, 0.30, height - 0.25 }, 8, Kit.W); _m.Lathe(Mat.LightAccent, o, new[] { 0.30, height - 0.25, 0.44, height + 0.1, 0.30, height + 0.45, 0, height + 0.62 }, 8, Kit.W); Drum(p, 0.45, 1, height); Around(px, pz, 0.6);
            }
        }

        /// <summary>
        /// Lights set flush into the ground on both sides of a way, like those of a runway. One drives over them; at night they are what
        /// draws the way into open land.
        /// </summary>
        public void Studs(Road road, double from, double to, double gap, double inset = 0, Mat mat = Mat.LightAccent)
        {
            int n = Math.Max(1, (int)Math.Round((to - from) / gap));
            for (int i = 0; i <= n; i++)
            {
                double s = from + (to - from) * i / n; var sp = road.SpanAt(s, out bool hole); if (hole || sp == null) continue; var a = road.Sample(s);
                foreach (int side in new[] { -1, 1 })
                {
                    V3 p = a.Point(side < 0 ? inset - a.WL : a.WR - inset, 0); if (sp.Grounded) p.y = LandAt(p.x, p.z, p.y); V3 up = sp.Grounded ? LandNormal(p.x, p.z) : a.U, t = V3.Cross(V3.Cross(up, a.T), up).Normalized, r = V3.Cross(up, t); p += up * 0.05; _m.At(p);
                    Facing(mat, p - r * 0.22 - t * 0.7, p + r * 0.22 - t * 0.7, p + r * 0.22 + t * 0.7, p - r * 0.22 + t * 0.7, up, Kit.W);
                }
            }
        }

        /// <summary>Lanterns, rims and glows shine in the second colour of the track instead of the first, until this is set back.</summary>
        public bool Second;
        private Mat Shine => Second ? Mat.Holo : Mat.LightAccent;

        /// <summary>A lantern on a slender post. bright: how much light falls below it, reach: metres to the end of its light.</summary>
        public void Lantern(double x, double z, double height = 5, double reach = 26, double bright = 1.3, bool solid = true)
        {
            V3 p = On(x, z); var o = new Pose(p, Qd.Identity); double k = Math.Sqrt(height / 5); _m.At(p); _m.Lathe(Mat.PanelDark, o, new[] { 0.34 * k, -0.6, 0.34 * k, 0.35, 0.13 * k, 0.6, 0.09 * k, height - 0.9 * k, 0.26 * k, height - 0.72 * k }, 8, Kit.W);
            _m.Lathe(Shine, o, new[] { 0.24 * k, height - 0.72 * k, 0.34 * k, height - 0.05 * k }, 8, Kit.W); _m.Lathe(Mat.PanelDark, o, new[] { 0.42 * k, height - 0.05 * k, 0.40 * k, height + 0.04 * k, 0.10 * k, height + 0.30 * k, 0, height + 0.52 * k }, 8, Kit.W);
            Glow(p + V3.Up * height, reach, bright, p.y); if (!solid) return; Drum(p, 0.35 * k, 1, 3); Around(x, z, 0.5);
        }

        /// <summary>Light without a body in the first colour of the track, a little whiter than that. foot: height of the ground it falls on.</summary>
        public void Glow(V3 p, double reach, double bright, double foot = double.NaN)
        {
            if (_theme.Env.Night <= 0) return; var c = MaterialDef.Colour(Second ? _theme.Accent2 : _theme.Accent); float m = Math.Max(c.x, Math.Max(c.y, c.z)), b = (float)bright; _d.Lamps.Add(new Lamp(p, -V3.Up, new F4((0.45f + 0.55f * c.x / m) * b, (0.40f + 0.55f * c.y / m) * b, (0.30f + 0.55f * c.z / m) * b, 1), 180, reach, foot));
        }

        /// <summary>Lanterns beside a road, in turn on its left and right (both = on both sides), so many metres from its edge. On the inside of a bend they stand further back, where nobody cuts the corner.</summary>
        public void Lanterns(Road road, double from, double to, double gap, double outside = 3, bool both = false, double height = 6, double reach = 32, double bright = 1.2)
        {
            int n = Math.Max(1, (int)Math.Round((to - from) / gap));
            for (int i = 0; i <= n; i++)
            {
                double s = from + (to - from) * i / n; var sp = road.SpanAt(s, out bool hole); if (hole || sp == null) continue; var a = road.Sample(s); V3 t0 = road.Sample(s - 8).T, t1 = road.Sample(s + 8).T; double bend = (t0.z * t1.x - t0.x * t1.z) / 16;
                foreach (int side in new[] { -1, 1 }) { if (!both && (side < 0) == ((i & 1) == 0)) continue; double off = outside + (bend * side > 0.003 ? 8 : 0); V3 p = a.Point(side < 0 ? -a.WL - off : a.WR + off, 0); if (Clear(p.x, p.z, Math.Min(2, outside * 0.8))) Lantern(p.x, p.z, height, reach, bright); }
            }
        }

        /// <summary>
        /// A square of a formal garden: a hedge round it with a gate in the middle of every side, a ring of hedges inside, beds between
        /// them, a cypress in every corner and a fountain in the middle that is lit at night.
        /// </summary>
        public void Parterre(double x, double z, double size, double yaw = 0)
        {
            DM.SinCos(yaw * DM.DEG, out double s, out double c); double h = size * 0.5, gate = size * 0.10, ring = size * 0.27; (double x, double z) P(double u, double v) => (x + u * c + v * s, z - u * s + v * c);
            void Bed(double u0, double v0, double u1, double v1, double high, double wide) { var a = P(u0, v0); var b = P(u1, v1); Hedge(a.x, a.z, b.x, b.z, high, wide); }
            for (int k = 0; k < 4; k++)
            {
                DM.SinCos(k * DM.PI * 0.5, out double q, out double w); (double u, double v) T(double u, double v) => (u * w + v * q, -u * q + v * w);
                void Side(double u0, double v0, double u1, double v1, double high, double wide) { var a = T(u0, v0); var b = T(u1, v1); Bed(a.u, a.v, b.u, b.v, high, wide); }
                Side(-h, h, -gate, h, 1.5, 1.4); Side(gate, h, h, h, 1.5, 1.4); Side(ring * 0.86, ring * 0.86, h * 0.82, h * 0.82, 0.8, 1.0); Side(gate, h * 0.84, h * 0.70, h * 0.84, 0.7, 1.0); Side(h * 0.84, gate, h * 0.84, h * 0.70, 0.7, 1.0); Side(gate, h * 0.84, gate, ring * 1.18, 0.7, 1.0); Side(h * 0.84, gate, ring * 1.18, gate, 0.7, 1.0);
                for (int i = 0; i < 3; i++) { DM.SinCos((18 + i * 18) * DM.DEG, out double s0, out double c0); DM.SinCos((36 + i * 18) * DM.DEG, out double s1, out double c1); Side(s0 * ring, c0 * ring, s1 * ring, c1 * ring, 1.0, 1.1); }
                var e = T(h * 0.90, h * 0.90); var t = P(e.u, e.v); Plant(Core.Plant.Cypress, t.x, t.z, 9 + 2 * ((k + (int)Math.Abs(x)) % 2));
            }
            Fountain(x, z, size * 0.065, 3.4);
        }

        /// <summary>A round fountain: a basin with a lit rim, a bowl on a foot and water that runs over its edge.</summary>
        public void Fountain(double x, double z, double radius, double height = 4)
        {
            V3 p = On(x, z); var o = new Pose(p, Qd.Identity); const int N = 32; double k = radius; _m.At(p);
            _m.Lathe(Mat.PanelLight, o, new[] { k, -0.8, k, 0.3, k + 0.28, 0.42, k + 0.28, 1.0, k - 0.4, 1.0, k - 0.4, 0.5 }, N, Kit.W); _m.Lathe(Mat.LightAccent, o, new[] { k + 0.02, 0.2, k + 0.06, 0.22, k + 0.06, 0.34, k + 0.02, 0.36 }, N, Kit.W);
            _m.Lathe(Mat.PanelLight, o, new[] { 1.1, 0.4, 0.5, 1.2, 0.42, height * 0.62, k * 0.42, height * 0.80, k * 0.46, height * 0.86, k * 0.38, height * 0.84, 0, height * 0.72 }, N, Kit.W); _m.Lathe(Mat.LightWhite, o, new[] { k * 0.40, height * 0.785, k * 0.43, height * 0.80 }, N, Kit.W);
            var m = _m.Part(Mat.Pool); int i0 = m.Pos.Count; MeshSet.V(m, p + V3.Up * 0.82, V3.Up, V3.Right, -1, p.x, p.z, new F4(0.8f, 0, 0, 0), Kit.W);
            for (int i = 0; i <= N; i++) { DM.SinCos(i * DM.TAU / N, out double s, out double c); V3 v = p + new V3(s * (k - 0.4), 0.82, c * (k - 0.4)); MeshSet.V(m, v, V3.Up, V3.Right, -1, v.x, v.z, new F4(0.6f, 0, 0, 0), Kit.W); if (i > 0) MeshSet.T(m, i0, i0 + i, i0 + i + 1); }
            // the veil between bowl and basin, drawn with the shader of falling water
            var w = _m.Part(Mat.Fall); int first = w.Pos.Count; const int Rows = 6; double y0 = height * 0.86, y1 = 0.86, v0 = 1.2, time = Math.Sqrt(2 * (y0 - y1) / 24.8), run = 0; V3 last = V3.Zero;
            for (int j = 0; j <= Rows; j++)
            {
                double t = time * j / Rows, d = k * 0.46 + v0 * t, y = y0 - 12.4 * t * t; V3 here = new V3(d, y, 0); if (j > 0) run += (here - last).Length; last = here; double slope = 24.8 * t;
                for (int i = 0; i <= N; i++) { DM.SinCos(i * DM.TAU / N, out double s, out double c); V3 out_ = new V3(s, 0, c); MeshSet.V(w, p + out_ * d + V3.Up * y, (out_ * slope + V3.Up * v0).Normalized, new V3(c, 0, -s), 1, i / (double)N * k * 3, run + 1.6, new F4((float)(j / (double)Rows), (float)(0.5 + 0.35 * DM.Sin(i * DM.TAU / 8)), 0, 0), Kit.W); }
            }
            for (int j = 0; j < Rows; j++) for (int i = 0; i < N; i++) { int q = first + j * (N + 1) + i; MeshSet.T(w, q, q + N + 1, q + N + 2); MeshSet.T(w, q, q + N + 2, q + 1); }
            Drum(p, k + 0.24, 1.0, 2.2); Around(x, z, k + 0.35); Glow(p + V3.Up * (height + 1.5), 14 + k * 3.2, 1.9, p.y);
        }
    }
}
