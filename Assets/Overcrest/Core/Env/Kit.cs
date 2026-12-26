using System;

namespace Overcrest.Core
{
    /// <summary>Building blocks shared by all scenery, on top of the basic shapes in MeshSet.</summary>
    public static class Kit
    {
        public static readonly C32 W = MeshSet.White;
        public static C32 Rgb(uint c) { return new C32((byte)(c >> 16), (byte)(c >> 8), (byte)c, 255); }
        /// <summary>Tint that turns the light panel material (0.67 grey) into a given sRGB colour.</summary>
        public static C32 Paint(uint c, double k = 1.45)
        {
            return C32.From(MaterialDef.ToLinear(((c >> 16) & 255) / 255.0) * k, MaterialDef.ToLinear(((c >> 8) & 255) / 255.0) * k, MaterialDef.ToLinear((c & 255) / 255.0) * k, 1);
        }
        public static C32 Grey(double v) { return C32.From(v, v, v, 1); }

        /// <summary>
        /// Upright block with chamfered corners whose footprint may change from bottom to top. x, z are half sizes.
        /// </summary>
        public static void Prism(MeshSet m, Mat mat, in Pose pose, double x0, double z0, double x1, double z1, double h, double chamfer, C32 col, bool top = true, bool bottom = false, double shiftX = 0, double shiftZ = 0)
        {
            var a = new V3[8]; var b = new V3[8];
            for (int k = 0; k < 2; k++)
            {
                double x = k == 0 ? x0 : x1, z = k == 0 ? z0 : z1, y = k == 0 ? 0 : h, c = Math.Min(chamfer, Math.Min(x, z) * 0.9), sx = k == 0 ? 0 : shiftX, sz = k == 0 ? 0 : shiftZ;
                var o = k == 0 ? a : b;
                o[0] = new V3(-x + c, y, -z); o[1] = new V3(x - c, y, -z); o[2] = new V3(x, y, -z + c); o[3] = new V3(x, y, z - c);
                o[4] = new V3(x - c, y, z); o[5] = new V3(-x + c, y, z); o[6] = new V3(-x, y, z - c); o[7] = new V3(-x, y, -z + c);
                for (int i = 0; i < 8; i++) o[i] = pose.TransformPoint(o[i] + new V3(sx, 0, sz));
            }
            for (int i = 0; i < 8; i++) { int j = (i + 1) & 7; if ((a[i] - a[j]).LengthSq < 1e-6 && (b[i] - b[j]).LengthSq < 1e-6) continue; m.Quad(mat, a[i], b[i], b[j], a[j], col); }
            for (int i = 1; i < 7; i++) { if (top) m.Tri(mat, b[0], b[(i + 1) & 7], b[i], col); if (bottom) m.Tri(mat, a[0], a[i], a[(i + 1) & 7], col); }
        }

        /// <summary>Flat sheet showing a rectangle of the sign atlas; a = lower left, then clockwise seen from the front.</summary>
        public static void Sheet(MeshSet m, Mat mat, in V3 a, in V3 b, in V3 c, in V3 d, in Signs r, C32 col)
        {
            V3 n = V3.Cross(b - a, c - a).Normalized, t = (d - a).Normalized; var p = m.Part(mat); double w = (d - a).Length, h = (b - a).Length;
            float s = V3.Dot(V3.Cross(n, t), b - a) >= 0 ? 1f : -1f; const float Dots = 9;
            int i0 = MeshSet.V(p, a, n, t, s, r.U0, r.V0, new F4(0, 0, Dots, Dots), col), i1 = MeshSet.V(p, b, n, t, s, r.U0, r.V1, new F4(0, (float)h, Dots, Dots), col);
            int i2 = MeshSet.V(p, c, n, t, s, r.U1, r.V1, new F4((float)w, (float)h, Dots, Dots), col), i3 = MeshSet.V(p, d, n, t, s, r.U1, r.V0, new F4((float)w, 0, Dots, Dots), col);
            MeshSet.T(p, i0, i1, i2); MeshSet.T(p, i0, i2, i3);
        }

        /// <summary>Screen or printed board in a frame. The pose's forward axis is the side people look at.</summary>
        public static void Board(MeshSet m, Mat face, in Pose pose, double w, double h, in Signs r, C32 tint, double depth = 0.22, bool both = false, double frame = 0.09)
        {
            V3 x = -pose.q.Right * (w * 0.5), y = pose.q.Up * (h * 0.5), z = pose.q.Forward * (depth * 0.5 + 0.012);
            m.Bevel(Mat.PanelDark, pose, new V3(w * 0.5 + frame, h * 0.5 + frame, depth * 0.5), 0.05, W);
            Sheet(m, face, pose.p - x - y + z, pose.p - x + y + z, pose.p + x + y + z, pose.p + x - y + z, r, tint);
            if (both) Sheet(m, face, pose.p + x - y - z, pose.p + x + y - z, pose.p - x + y - z, pose.p - x - y - z, r, tint);
        }

        /// <summary>Lattice girder between two points: four chords and zigzag braces.</summary>
        public static void Truss(MeshSet m, Mat mat, in V3 a, in V3 b, in V3 up, double size, double bar, C32 col)
        {
            V3 d = b - a; double len = d.Length; if (len < 0.5) return; d = d / len; V3 r = V3.Cross(up, d).Normalized, u = V3.Cross(d, r); double s = size * 0.5;
            V3[] c = { r * s + u * s, r * -s + u * s, r * -s - u * s, r * s - u * s };
            for (int i = 0; i < 4; i++) m.Beam(mat, a + c[i], b + c[i], u, bar, bar, col);
            int n = Math.Max(1, (int)Math.Round(len / (size * 1.25)));
            for (int k = 0; k < n; k++)
                for (int i = 0; i < 4; i++) { V3 p = a + d * (len * k / n), q = a + d * (len * (k + 1) / n); int j = (i + 1) & 3; m.Beam(mat, p + c[(k & 1) == 0 ? i : j], q + c[(k & 1) == 0 ? j : i], u, bar * 0.6, bar * 0.6, col); }
        }

        /// <summary>The same points in the opposite order, as (a, b) pairs.</summary>
        public static double[] Reversed(this double[] uy) { var r = new double[uy.Length]; for (int i = 0; i < uy.Length; i += 2) { r[i] = uy[uy.Length - 2 - i]; r[i + 1] = uy[uy.Length - 1 - i]; } return r; }

        /// <summary>
        /// Girder with a rectangular section that changes along the way. across is its horizontal axis; sizes are (width, depth)
        /// for every point of the centre line. Shaded smoothly along its length, with hard edges between its four faces.
        /// </summary>
        public static void Loft(MeshSet m, Mat mat, V3[] c, in V3 across, double[] size, C32 col, bool caps = true)
        {
            int n = c.Length; var d = new V3[n]; for (int i = 0; i < n; i++) d[i] = (c[Math.Min(n - 1, i + 1)] - c[Math.Max(0, i - 1)]).Normalized; var x = new V3[n]; var y = new V3[n];
            for (int i = 0; i < n; i++) { y[i] = V3.Cross(d[i], across).Normalized; x[i] = across * (size[i * 2] * 0.5); y[i] = y[i] * (size[i * 2 + 1] * 0.5); }
            for (int f = 0; f < 4; f++)
            {
                var p = m.Part(mat); int first = p.Pos.Count; double run = 0, half = f < 2 ? 1 : 0;
                for (int i = 0; i < n; i++)
                {
                    if (i > 0) run += (c[i] - c[i - 1]).Length; V3 o = f == 0 ? y[i] : f == 1 ? -y[i] : f == 2 ? x[i] : -x[i], s = f < 2 ? x[i] : y[i], nn = o.Normalized, t = d[i]; float w = V3.Dot(V3.Cross(nn, t), s) >= 0 ? 1f : -1f; var no = new F4(0, 0, 0, 0); double l = s.Length;
                    MeshSet.V(p, c[i] + o - s, nn, t, w, run, 0, no, col); MeshSet.V(p, c[i] + o + s, nn, t, w, run, l * 2, no, col);
                }
                for (int i = 0; i + 1 < n; i++)
                {
                    int a = first + i * 2; V3 g = V3.Cross((V3)p.Pos[a + 2] - (V3)p.Pos[a], (V3)p.Pos[a + 3] - (V3)p.Pos[a]);
                    if (V3.Dot(g, (V3)p.Nrm[a]) > 0) { MeshSet.T(p, a, a + 2, a + 3); MeshSet.T(p, a, a + 3, a + 1); } else { MeshSet.T(p, a, a + 3, a + 2); MeshSet.T(p, a, a + 1, a + 3); }
                }
            }
            if (!caps) return;
            for (int e = 0; e < 2; e++) { int i = e == 0 ? 0 : n - 1; V3 a = c[i] - x[i] - y[i], b = c[i] - x[i] + y[i], g = c[i] + x[i] + y[i], h = c[i] + x[i] - y[i]; if (V3.Dot(V3.Cross(b - a, g - a), d[i]) > 0 == (e == 1)) m.Quad(mat, a, b, g, h, col); else m.Quad(mat, h, g, b, a, col); }
        }

        /// <summary>Boulder: a sphere cut by random planes, which gives the flat faces and hard edges real rock breaks into.</summary>
        public static void Rock(MeshSet m, in V3 p, in V3 size, int seed, C32 col, Mat mat = Mat.Terrain, int cuts = 11, double sink = 0.25, int detail = 0)
        {
            double big = Math.Max(size.x, size.z); int A = detail > 0 ? detail : big > 4 ? 14 : big > 1.9 ? 11 : 8, B = Math.Max(4, A * 5 / 8); var rng = new Rng(seed); var pos = new V3[(A + 1) * (B + 1)];
            var pn = new V3[cuts]; var pd = new double[cuts];
            for (int k = 0; k < cuts; k++) { V3 n = new V3(rng.Range(-1.0, 1.0), rng.Range(-0.6, 1.0), rng.Range(-1.0, 1.0)); if (n.LengthSq < 0.05) n = V3.Up; pn[k] = n.Normalized; pd[k] = rng.Range(0.52, 0.86); }
            Qd q = Qd.AxisAngle(V3.Up, rng.Range(0, DM.TAU));
            for (int j = 0; j <= B; j++) for (int i = 0; i <= A; i++)
            {
                DM.SinCos(i % A * DM.TAU / A, out double s, out double c); DM.SinCos((j / (double)B - 0.5) * DM.PI, out double sy, out double cy); V3 v = new V3(s * cy, sy, c * cy);
                for (int k = 0; k < cuts; k++) { double t = V3.Dot(v, pn[k]); if (t > pd[k]) v = v - pn[k] * (t - pd[k]); }
                v *= 1 + 0.07 * Noise.At3(v.x * 3.1, v.y * 3.1, v.z * 3.1, seed);
                pos[j * (A + 1) + i] = p + q * new V3(v.x * size.x, (v.y + 1 - sink * 2) * size.y, v.z * size.z);
            }
            // Smooth normals per vertex, pulled a little towards each face, keep the cuts readable without extra vertices.
            var nr = new V3[pos.Length];
            for (int j = 0; j < B; j++) for (int i = 0; i < A; i++)
            {
                int k = j * (A + 1) + i; V3 a = pos[k], b = pos[k + A + 1], c = pos[k + A + 2], d = pos[k + 1]; V3 n = V3.Cross(b - a, c - a) + V3.Cross(c - a, d - a); double l = n.Length; if (l < 1e-9) continue; n = n / Math.Sqrt(l);
                nr[k] += n; nr[k + A + 1] += n; nr[k + A + 2] += n; nr[k + 1] += n;
            }
            for (int j = 0; j <= B; j++) { V3 n = nr[j * (A + 1)] + nr[j * (A + 1) + A]; nr[j * (A + 1)] = nr[j * (A + 1) + A] = n; }
            V3 pole = V3.Zero; for (int i = 0; i <= A; i++) pole += nr[B * (A + 1) + i]; for (int i = 0; i <= A; i++) nr[B * (A + 1) + i] = pole.LengthSq > 0 ? pole : V3.Up; pole = V3.Zero; for (int i = 0; i <= A; i++) pole += nr[i]; for (int i = 0; i <= A; i++) nr[i] = pole.LengthSq > 0 ? pole : -V3.Up;
            var part = m.Part(mat); int first = part.Pos.Count; double sign = 0;
            { int k = (B / 2) * (A + 1); sign = V3.Dot(nr[k], pos[k] - (p + V3.Up * ((1 - sink * 2) * size.y))) >= 0 ? 1 : -1; }
            for (int k = 0; k < pos.Length; k++) MeshSet.V(part, pos[k], (nr[k] * sign).Normalized, V3.Right, -1f, pos[k].x, pos[k].z, new F4(50, 0, 0, 0), col);
            for (int j = 0; j < B; j++) for (int i = 0; i < A; i++)
            {
                int k = first + j * (A + 1) + i;
                if (sign > 0) { if (j > 0) MeshSet.T(part, k, k + A + 2, k + 1); if (j < B - 1) MeshSet.T(part, k, k + A + 1, k + A + 2); }
                else { if (j > 0) MeshSet.T(part, k, k + 1, k + A + 2); if (j < B - 1) MeshSet.T(part, k, k + A + 2, k + A + 1); }
            }
        }
    }
}
