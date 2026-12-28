using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    /// <summary>Vertex streams for one material in one spatial cell.</summary>
    public sealed class MeshPart
    {
        public Mat Material;
        public int CellX, CellZ;
        /// <summary>Small features that can be skipped at a distance.</summary>
        public bool Detail;
        public readonly List<F3> Pos = new List<F3>();
        public readonly List<F3> Nrm = new List<F3>();
        public readonly List<F4> Tan = new List<F4>();
        public readonly List<F2> Uv = new List<F2>();
        /// <summary>Material specific: distances to lane edges for roads, module data elsewhere.</summary>
        public readonly List<F4> Aux = new List<F4>();
        public readonly List<C32> Col = new List<C32>();
        /// <summary>Baked light: rgb = sky and bounce irradiance (square root encoded), a = sun visibility.</summary>
        public C32[] Light;
        public readonly List<int> Idx = new List<int>();
        public F3 Min = new F3(1e9f, 1e9f, 1e9f), Max = new F3(-1e9f, -1e9f, -1e9f);

        public int VertexCount { get { return Pos.Count; } }

        /// <summary>Gives the memory back once the part has been packed.</summary>
        internal void Release() { Pos.Clear(); Nrm.Clear(); Tan.Clear(); Uv.Clear(); Aux.Clear(); Col.Clear(); Idx.Clear(); Pos.TrimExcess(); Nrm.TrimExcess(); Tan.TrimExcess(); Uv.TrimExcess(); Aux.TrimExcess(); Col.TrimExcess(); Idx.TrimExcess(); Light = null; }
    }

    /// <summary>
    /// Collects geometry into cells by material so the renderer can cull it. Every emitter writes final world space
    /// vertices; there is no per object transform to pay for at run time.
    /// </summary>
    public sealed class MeshSet
    {
        public const double Cell = 90;
        public readonly List<MeshPart> Parts = new List<MeshPart>();
        private readonly Dictionary<long, MeshPart> _map = new Dictionary<long, MeshPart>();
        private int _cx, _cz;
        private bool _detail;

        /// <summary>Selects the cell for the geometry that follows from a representative point.</summary>
        public void At(in V3 p, bool detail = false)
        {
            _cx = (int)Math.Floor(p.x / Cell); _cz = (int)Math.Floor(p.z / Cell); _detail = detail;
        }

        private long Key(Mat m) { return ((long)(_cx + 4096) << 32) | ((long)(_cz + 4096) << 12) | ((long)m << 1) | (_detail ? 1L : 0L); }

        public MeshPart Part(Mat m)
        {
            long key = Key(m);
            if (!_map.TryGetValue(key, out MeshPart p) || p.Pos.Count > 60000)
            {
                p = new MeshPart { Material = m, CellX = _cx, CellZ = _cz, Detail = _detail };
                _map[key] = p;
                Parts.Add(p);
            }
            return p;
        }

        /// <summary>Adds everything that was collected elsewhere, for emitters that work on several threads.</summary>
        public void Take(MeshSet o)
        {
            foreach (var q in o.Parts)
            {
                if (q.Idx.Count == 0) continue; _cx = q.CellX; _cz = q.CellZ; _detail = q.Detail; long key = Key(q.Material);
                if (!_map.TryGetValue(key, out MeshPart p) || p.Pos.Count + q.Pos.Count > 60000) { Parts.Add(q); if (p == null || p.Pos.Count > q.Pos.Count) _map[key] = q; continue; }
                int first = p.Pos.Count; p.Pos.AddRange(q.Pos); p.Nrm.AddRange(q.Nrm); p.Tan.AddRange(q.Tan); p.Uv.AddRange(q.Uv); p.Aux.AddRange(q.Aux); p.Col.AddRange(q.Col); foreach (int i in q.Idx) p.Idx.Add(first + i);
                p.Min = new F3(Math.Min(p.Min.x, q.Min.x), Math.Min(p.Min.y, q.Min.y), Math.Min(p.Min.z, q.Min.z)); p.Max = new F3(Math.Max(p.Max.x, q.Max.x), Math.Max(p.Max.y, q.Max.y), Math.Max(p.Max.z, q.Max.z));
            }
        }

        /// <summary>A part of its own in the selected cell, for emitters that keep their own index bookkeeping.</summary>
        public MeshPart Fresh(Mat m)
        {
            var p = new MeshPart { Material = m, CellX = _cx, CellZ = _cz, Detail = _detail }; Parts.Add(p); return p;
        }

        public static int V(MeshPart m, in V3 p, in V3 n, in V3 t, float tw, double u, double v, in F4 aux, C32 c)
        {
            var f = new F3(p);
            m.Pos.Add(f); m.Nrm.Add(new F3(n)); m.Tan.Add(new F4(new F3(t), tw)); m.Uv.Add(new F2(u, v)); m.Aux.Add(aux); m.Col.Add(c);
            if (f.x < m.Min.x) m.Min.x = f.x; if (f.y < m.Min.y) m.Min.y = f.y; if (f.z < m.Min.z) m.Min.z = f.z;
            if (f.x > m.Max.x) m.Max.x = f.x; if (f.y > m.Max.y) m.Max.y = f.y; if (f.z > m.Max.z) m.Max.z = f.z;
            return m.Pos.Count - 1;
        }

        public static void T(MeshPart m, int a, int b, int c) { m.Idx.Add(a); m.Idx.Add(b); m.Idx.Add(c); }

        public static readonly C32 White = new C32(255, 255, 255, 255);

        /// <summary>Flat quad a-b-c-d with front side Cross(b-a, c-a). U runs a to d, V runs a to b, in metres.</summary>
        /// <summary>A strip of wall: a and d below, b and c above them. Its pattern runs from u0 to u1, and upward with the height above zero.</summary>
        public void Strip(Mat mat, in V3 a, in V3 b, in V3 c, in V3 d, C32 col, double u0, double u1)
        {
            V3 n = V3.Cross(b - a, c - a); if (n.LengthSq < 1e-12) n = V3.Cross(c - a, d - a); if (n.LengthSq < 1e-12) return; n = n.Normalized; V3 t = d - a; t = new V3(t.x, 0, t.z).Normalized; var m = Part(mat); float w = V3.Dot(V3.Cross(n, t), V3.Up) >= 0 ? 1f : -1f; var ax = new F4(0, 0, 0, 0);
            int i0 = V(m, a, n, t, w, u0, a.y, ax, col), i1 = V(m, b, n, t, w, u0, b.y, ax, col), i2 = V(m, c, n, t, w, u1, c.y, ax, col), i3 = V(m, d, n, t, w, u1, d.y, ax, col); T(m, i0, i1, i2); T(m, i0, i2, i3);
        }

        public void Quad(Mat mat, in V3 a, in V3 b, in V3 c, in V3 d, C32 col, double u0 = 0, double v0 = 0, double uvScale = 1)
        {
            V3 n = V3.Cross(b - a, c - a);
            if (n.LengthSq < 1e-12) n = V3.Cross(c - a, d - a);
            if (n.LengthSq < 1e-12) return;
            n = n.Normalized;
            V3 tu = (d - a).Normalized;
            double lu = (d - a).Length * uvScale, lv = (b - a).Length * uvScale;
            double lu2 = (c - b).Length * uvScale;
            var m = Part(mat);
            // bitangent = cross(n, t) * w must run along a->b
            float w = V3.Dot(V3.Cross(n, tu), b - a) >= 0 ? 1f : -1f;
            var ax = new F4(0, 0, 0, 0);
            int i0 = V(m, a, n, tu, w, u0, v0, ax, col);
            int i1 = V(m, b, n, tu, w, u0, v0 + lv, ax, col);
            int i2 = V(m, c, n, tu, w, u0 + lu2, v0 + lv, ax, col);
            int i3 = V(m, d, n, tu, w, u0 + lu, v0, ax, col);
            T(m, i0, i1, i2); T(m, i0, i2, i3);
        }

        /// <summary>Quad with explicit 0..1 texture rectangle, for signs and decals.</summary>
        public void QuadUv(Mat mat, in V3 a, in V3 b, in V3 c, in V3 d, C32 col, float u0, float v0, float u1, float v1, in F4 aux)
        {
            V3 n = V3.Cross(b - a, c - a).Normalized;
            V3 tu = (d - a).Normalized;
            var m = Part(mat);
            float w = V3.Dot(V3.Cross(n, tu), b - a) >= 0 ? 1f : -1f;
            int i0 = V(m, a, n, tu, w, u0, v0, aux, col);
            int i1 = V(m, b, n, tu, w, u0, v1, aux, col);
            int i2 = V(m, c, n, tu, w, u1, v1, aux, col);
            int i3 = V(m, d, n, tu, w, u1, v0, aux, col);
            T(m, i0, i1, i2); T(m, i0, i2, i3);
        }

        public void Tri(Mat mat, in V3 a, in V3 b, in V3 c, C32 col)
        {
            V3 n = V3.Cross(b - a, c - a); if (n.LengthSq < 1e-12) return; n = n.Normalized;
            V3 t = (b - a).Normalized; V3 bt = V3.Cross(n, t);
            var m = Part(mat); var ax = new F4(0, 0, 0, 0);
            int i0 = V(m, a, n, t, 1, 0, 0, ax, col);
            int i1 = V(m, b, n, t, 1, V3.Dot(b - a, t), V3.Dot(b - a, bt), ax, col);
            int i2 = V(m, c, n, t, 1, V3.Dot(c - a, t), V3.Dot(c - a, bt), ax, col);
            T(m, i0, i1, i2);
        }

        public void Box(Mat mat, in Pose pose, in V3 half, C32 col, bool bottom = true)
        {
            V3 c = pose.p, x = pose.q.Right * half.x, y = pose.q.Up * half.y, z = pose.q.Forward * half.z;
            V3 p000 = c - x - y - z, p100 = c + x - y - z, p010 = c - x + y - z, p110 = c + x + y - z;
            V3 p001 = c - x - y + z, p101 = c + x - y + z, p011 = c - x + y + z, p111 = c + x + y + z;
            Quad(mat, p010, p011, p111, p110, col);
            if (bottom) Quad(mat, p000, p100, p101, p001, col);
            Quad(mat, p000, p010, p110, p100, col);
            Quad(mat, p101, p111, p011, p001, col);
            Quad(mat, p001, p011, p010, p000, col);
            Quad(mat, p100, p110, p111, p101, col);
        }

        /// <summary>Box with chamfered edges. The chamfer is what catches a highlight and stops shapes looking like primitives.</summary>
        public void Bevel(Mat mat, in Pose pose, in V3 half, double b, C32 col)
        {
            b = Math.Min(b, Math.Min(half.x, Math.Min(half.y, half.z)) * 0.8);
            V3 hx = pose.q.Right, hy = pose.q.Up, hz = pose.q.Forward;
            V3 o = pose.p;
            double X = half.x, Y = half.y, Z = half.z, x = X - b, y = Y - b, z = Z - b;
            Func<double, double, double, V3> P = (px, py, pz) => o + hx * px + hy * py + hz * pz;
            // faces
            Quad(mat, P(-x, Y, -z), P(-x, Y, z), P(x, Y, z), P(x, Y, -z), col);
            Quad(mat, P(-x, -Y, z), P(-x, -Y, -z), P(x, -Y, -z), P(x, -Y, z), col);
            Quad(mat, P(-x, -y, -Z), P(-x, y, -Z), P(x, y, -Z), P(x, -y, -Z), col);
            Quad(mat, P(x, -y, Z), P(x, y, Z), P(-x, y, Z), P(-x, -y, Z), col);
            Quad(mat, P(-X, -y, z), P(-X, y, z), P(-X, y, -z), P(-X, -y, -z), col);
            Quad(mat, P(X, -y, -z), P(X, y, -z), P(X, y, z), P(X, -y, z), col);
            // top and bottom edges
            Quad(mat, P(-x, y, -Z), P(-x, Y, -z), P(x, Y, -z), P(x, y, -Z), col);
            Quad(mat, P(x, y, Z), P(x, Y, z), P(-x, Y, z), P(-x, y, Z), col);
            Quad(mat, P(-X, y, z), P(-x, Y, z), P(-x, Y, -z), P(-X, y, -z), col);
            Quad(mat, P(X, y, -z), P(x, Y, -z), P(x, Y, z), P(X, y, z), col);
            Quad(mat, P(-x, -Y, -z), P(-x, -y, -Z), P(x, -y, -Z), P(x, -Y, -z), col);
            Quad(mat, P(x, -Y, z), P(x, -y, Z), P(-x, -y, Z), P(-x, -Y, z), col);
            Quad(mat, P(-x, -Y, z), P(-X, -y, z), P(-X, -y, -z), P(-x, -Y, -z), col);
            Quad(mat, P(x, -Y, -z), P(X, -y, -z), P(X, -y, z), P(x, -Y, z), col);
            // vertical edges
            Quad(mat, P(-X, -y, -z), P(-X, y, -z), P(-x, y, -Z), P(-x, -y, -Z), col);
            Quad(mat, P(x, -y, -Z), P(x, y, -Z), P(X, y, -z), P(X, -y, -z), col);
            Quad(mat, P(X, -y, z), P(X, y, z), P(x, y, Z), P(x, -y, Z), col);
            Quad(mat, P(-x, -y, Z), P(-x, y, Z), P(-X, y, z), P(-X, -y, z), col);
            // corners
            Tri(mat, P(-X, y, -z), P(-x, Y, -z), P(-x, y, -Z), col);
            Tri(mat, P(x, y, -Z), P(x, Y, -z), P(X, y, -z), col);
            Tri(mat, P(X, y, z), P(x, Y, z), P(x, y, Z), col);
            Tri(mat, P(-x, y, Z), P(-x, Y, z), P(-X, y, z), col);
            Tri(mat, P(-X, -y, -z), P(-x, -y, -Z), P(-x, -Y, -z), col);
            Tri(mat, P(X, -y, -z), P(x, -Y, -z), P(x, -y, -Z), col);
            Tri(mat, P(X, -y, z), P(x, -y, Z), P(x, -Y, z), col);
            Tri(mat, P(-X, -y, z), P(-x, -Y, z), P(-x, -y, Z), col);
        }

        /// <summary>Smooth shaded tube between two points. Radii may differ; caps are optional.</summary>
        public void Tube(Mat mat, in V3 a, in V3 b, double ra, double rb, int sides, C32 col, bool capA = false, bool capB = false)
        {
            V3 d = b - a; double len = d.Length; if (len < 1e-6) return; d = d / len;
            V3 x = V3.Cross(Math.Abs(d.y) < 0.95 ? V3.Up : V3.Right, d).Normalized, y = V3.Cross(d, x);
            var m = Part(mat); var ax = new F4(0, 0, 0, 0);
            int first = m.Pos.Count;
            double slope = (ra - rb) / len;
            for (int i = 0; i <= sides; i++)
            {
                DM.SinCos(i * DM.TAU / sides, out double s, out double c);
                V3 rad = x * c + y * s;
                V3 n = (rad + d * slope).Normalized;
                V3 tu = (y * c - x * s);
                double u = i / (double)sides * DM.TAU * Math.Max(ra, rb);
                // cross(n, tu) = d or -d; keep V running a to b.
                float w = V3.Dot(V3.Cross(n, tu), d) >= 0 ? 1f : -1f;
                V(m, a + rad * ra, n, tu, w, u, 0, ax, col);
                V(m, b + rad * rb, n, tu, w, u, len, ax, col);
            }
            for (int i = 0; i < sides; i++)
            {
                int k = first + i * 2;
                T(m, k, k + 2, k + 3); T(m, k, k + 3, k + 1);
            }
            // Fix winding if it came out inverted.
            V3 e1 = (V3)m.Pos[first + 2] - (V3)m.Pos[first], e2 = (V3)m.Pos[first + 3] - (V3)m.Pos[first];
            if (V3.Dot(V3.Cross(e1, e2), (V3)m.Nrm[first]) < 0)
            {
                for (int i = m.Idx.Count - sides * 6; i < m.Idx.Count; i += 3) { int t = m.Idx[i + 1]; m.Idx[i + 1] = m.Idx[i + 2]; m.Idx[i + 2] = t; }
            }
            if (capA) Disc(mat, a, -d, ra, sides, col);
            if (capB) Disc(mat, b, d, rb, sides, col);
        }

        public void Disc(Mat mat, in V3 c, in V3 n, double r, int sides, C32 col)
        {
            V3 x = V3.Cross(Math.Abs(n.y) < 0.95 ? V3.Up : V3.Right, n).Normalized, y = V3.Cross(n, x);
            var m = Part(mat); var ax = new F4(0, 0, 0, 0);
            int first = V(m, c, n, x, 1, 0, 0, ax, col);
            for (int i = 0; i <= sides; i++)
            {
                DM.SinCos(i * DM.TAU / sides, out double s, out double k);
                V(m, c + (x * k + y * s) * r, n, x, 1, k * r, s * r, ax, col);
            }
            for (int i = 0; i < sides; i++)
            {
                V3 e1 = (V3)m.Pos[first + 1 + i] - c, e2 = (V3)m.Pos[first + 2 + i] - c;
                if (V3.Dot(V3.Cross(e1, e2), n) > 0) T(m, first, first + 1 + i, first + 2 + i);
                else T(m, first, first + 2 + i, first + 1 + i);
            }
        }

        /// <summary>Straight beam with a rectangular section between two points.</summary>
        public void Beam(Mat mat, in V3 a, in V3 b, in V3 upHint, double w, double h, C32 col, double bevel = 0)
        {
            V3 d = b - a; double len = d.Length; if (len < 1e-4) return;
            var pose = new Pose((a + b) * 0.5, Qd.Look(d, upHint));
            if (bevel > 0) Bevel(mat, pose, new V3(w * 0.5, h * 0.5, len * 0.5), bevel, col);
            else Box(mat, pose, new V3(w * 0.5, h * 0.5, len * 0.5), col);
        }

        /// <summary>Lathe: revolves (radius, height) points about the pose's up axis with smooth shading.</summary>
        public void Lathe(Mat mat, in Pose pose, double[] rh, int sides, C32 col, bool hard = false)
        {
            int n = rh.Length / 2;
            var m = Part(mat); var ax = new F4(0, 0, 0, 0);
            double run = 0;
            for (int k = 0; k < n - 1; k++)
            {
                double r0 = rh[k * 2], h0 = rh[k * 2 + 1], r1 = rh[k * 2 + 2], h1 = rh[k * 2 + 3];
                double dl = Math.Sqrt((r1 - r0) * (r1 - r0) + (h1 - h0) * (h1 - h0));
                if (dl < 1e-6) continue;
                // outward normal of the segment in (r, h)
                V3 Np(int seg)
                {
                    if (seg < 0 || seg >= n - 1) return V3.Zero;
                    double a = rh[seg * 2 + 2] - rh[seg * 2], b = rh[seg * 2 + 3] - rh[seg * 2 + 1];
                    double l = Math.Sqrt(a * a + b * b); if (l < 1e-9) return V3.Zero;
                    return new V3(b / l, -a / l, 0);
                }
                V3 nk = Np(k), np = Np(k - 1), nn = Np(k + 1);
                V3 n0 = !hard && V3.Dot(nk, np) > 0.55 ? (nk + np).Normalized : nk;
                V3 n1 = !hard && V3.Dot(nk, nn) > 0.55 ? (nk + nn).Normalized : nk;
                int first = m.Pos.Count;
                for (int i = 0; i <= sides; i++)
                {
                    DM.SinCos(i * DM.TAU / sides, out double s, out double c);
                    V3 rad = pose.q * new V3(c, 0, s), up = pose.q.Up, tan = pose.q * new V3(-s, 0, c);
                    double u = i / (double)sides * DM.TAU * Math.Max(r0, r1);
                    V(m, pose.p + rad * r0 + up * h0, (rad * n0.x + up * n0.y).Normalized, tan, -1, u, run, ax, col);
                    V(m, pose.p + rad * r1 + up * h1, (rad * n1.x + up * n1.y).Normalized, tan, -1, u, run + dl, ax, col);
                }
                for (int i = 0; i < sides; i++)
                {
                    int q = first + i * 2;
                    V3 e1 = (V3)m.Pos[q + 1] - (V3)m.Pos[q], e2 = (V3)m.Pos[q + 3] - (V3)m.Pos[q];
                    V3 g = V3.Cross(e1, e2); if (g.LengthSq < 1e-12) { e1 = (V3)m.Pos[q + 3] - (V3)m.Pos[q]; e2 = (V3)m.Pos[q + 2] - (V3)m.Pos[q]; g = V3.Cross(e1, e2); }
                    if (V3.Dot(g, (V3)m.Nrm[q] + (V3)m.Nrm[q + 1]) > 0) { T(m, q, q + 1, q + 3); T(m, q, q + 3, q + 2); }
                    else { T(m, q, q + 3, q + 1); T(m, q, q + 2, q + 3); }
                }
                run += dl;
            }
        }

        public int TriangleCount { get { int n = 0; foreach (var p in Parts) n += p.Idx.Count / 3; return n; } }
        public int VertexTotal { get { int n = 0; foreach (var p in Parts) n += p.Pos.Count; return n; } }
    }
}
