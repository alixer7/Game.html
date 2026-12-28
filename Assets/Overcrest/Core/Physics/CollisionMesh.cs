using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    public struct RayHit
    {
        public double T;
        public V3 P;
        /// <summary>Interpolated vertex normal; what the suspension rides on.</summary>
        public V3 N;
        /// <summary>Flat triangle normal.</summary>
        public V3 FaceN;
        public Surf Surface;
        public int Tri;
    }

    /// <summary>
    /// Triangle soup with a flattened bounding volume hierarchy. Triangles are one sided: a ray only hits them from the
    /// side their normal points to, so stacked roads never catch wheels from below.
    /// </summary>
    public sealed class CollisionMesh
    {
        // Triangle data, nine floats per triangle.
        public float[] V = new float[0];
        public float[] N = new float[0];
        public byte[] Surface = new byte[0];
        /// <summary>1 where wheels feel a curved surface through the corners and their normals instead of the flat triangle.</summary>
        public byte[] Bent = new byte[0];
        public int TriCount;

        // Flattened BVH. Leaves have Count > 0 and index into _order (triangles are reordered so First is direct).
        private float[] _bounds; // 6 per node: min xyz, max xyz
        private int[] _first;    // leaf: first triangle, inner: left child index (right = left + 1)
        private int[] _count;    // leaf: triangle count, inner: 0
        private int _nodeCount;

        public int NodeCount { get { return _nodeCount; } }

        public sealed class Builder
        {
            public readonly List<float> V = new List<float>(), N = new List<float>(); public readonly List<byte> S = new List<byte>(), B = new List<byte>();
            /// <summary>Triangles added while this is set are parts of a curved surface.</summary>
            public bool Soft;

            public int Count { get { return S.Count; } }

            private void Push(List<float> l, in V3 a) { l.Add((float)a.x); l.Add((float)a.y); l.Add((float)a.z); }

            /// <summary>Adds a triangle whose front side is Cross(b-a, c-a). Degenerate triangles are dropped.</summary>
            public void Tri(in V3 a, in V3 b, in V3 c, in V3 na, in V3 nb, in V3 nc, Surf s)
            {
                V3 fn = V3.Cross(b - a, c - a);
                if (fn.LengthSq < 1e-12) return;
                Push(V, a); Push(V, b); Push(V, c);
                Push(N, na); Push(N, nb); Push(N, nc);
                S.Add((byte)s); B.Add(Soft ? (byte)1 : (byte)0);
            }

            public void Take(Builder o) { V.AddRange(o.V); N.AddRange(o.N); S.AddRange(o.S); B.AddRange(o.B); }

            public void Tri(in V3 a, in V3 b, in V3 c, Surf s)
            {
                V3 fn = V3.Cross(b - a, c - a).Normalized;
                Tri(a, b, c, fn, fn, fn, s);
            }

            /// <summary>Quad a-b-c-d (front side by Cross(b-a, c-a)).</summary>
            public void Quad(in V3 a, in V3 b, in V3 c, in V3 d, Surf s) { Tri(a, b, c, s); Tri(a, c, d, s); }

            /// <summary>Axis aligned box in the frame of pose, all faces outward.</summary>
            public void Box(in Pose pose, in V3 half, Surf s)
            {
                V3 c = pose.p, x = pose.q.Right * half.x, y = pose.q.Up * half.y, z = pose.q.Forward * half.z;
                V3 p000 = c - x - y - z, p100 = c + x - y - z, p010 = c - x + y - z, p110 = c + x + y - z;
                V3 p001 = c - x - y + z, p101 = c + x - y + z, p011 = c - x + y + z, p111 = c + x + y + z;
                Quad(p010, p011, p111, p110, s); // top
                Quad(p000, p100, p101, p001, s); // bottom
                Quad(p000, p010, p110, p100, s); // back (-z)
                Quad(p101, p111, p011, p001, s); // front (+z)
                Quad(p001, p011, p010, p000, s); // left (-x)
                Quad(p100, p110, p111, p101, s); // right (+x)
            }

            /// <summary>Hands everything over to a new mesh; the lists are empty afterwards.</summary>
            public CollisionMesh Build()
            {
                var m = new CollisionMesh { V = V.ToArray(), N = N.ToArray(), Surface = S.ToArray(), Bent = B.ToArray(), TriCount = S.Count }; Release();
                m.BuildBvh();
                return m;
            }

            internal void Release() { V.Clear(); N.Clear(); S.Clear(); B.Clear(); V.TrimExcess(); N.TrimExcess(); S.TrimExcess(); B.TrimExcess(); }
        }

        public void BoundsOf(out V3 min, out V3 max)
        {
            if (_nodeCount == 0) { min = V3.Zero; max = V3.Zero; return; }
            min = new V3(_bounds[0], _bounds[1], _bounds[2]);
            max = new V3(_bounds[3], _bounds[4], _bounds[5]);
        }

        // ---------------------------------------------------------------- build

        /// <summary>
        /// Builds the tree over all triangles. The upper parts are divided side by side, level by level, then every branch grows on its own.
        /// In the end the nodes are numbered in the order in which a single thread would have made them, so that the tree is always the same.
        /// </summary>
        private void BuildBvh()
        {
            int n = TriCount;
            if (n == 0) { _nodeCount = 0; _bounds = new float[6]; _first = new int[1]; _count = new int[1]; return; }
            var w = new Log[n]; const int Row = 16384; int rows = (n + Row - 1) / Row;
            Rows.Run(rows, r =>
            {
                for (int i = r * Row, end = Math.Min(n, i + Row); i < end; i++)
                {
                    int o = i * 9; float ax = V[o], ay = V[o + 1], az = V[o + 2], bx = V[o + 3], by = V[o + 4], bz = V[o + 5], cx = V[o + 6], cy = V[o + 7], cz = V[o + 8]; ref Log t = ref w[i]; t.Tri = i;
                    t.X0 = Math.Min(ax, Math.Min(bx, cx)); t.X1 = Math.Max(ax, Math.Max(bx, cx)); t.Y0 = Math.Min(ay, Math.Min(by, cy)); t.Y1 = Math.Max(ay, Math.Max(by, cy)); t.Z0 = Math.Min(az, Math.Min(bz, cz)); t.Z1 = Math.Max(az, Math.Max(bz, cz));
                    t.X = (t.X0 + t.X1) * 0.5f; t.Y = (t.Y0 + t.Y1) * 0.5f; t.Z = (t.Z0 + t.Z1) * 0.5f;
                }
            });

            // the upper parts
            int small = Math.Max(2048, n / 48); var parts = new List<Branch> { new Branch { S = 0, E = n } };
            for (int from = 0; from < parts.Count;)
            {
                int to = parts.Count, at = from; Rows.Run(to - at, k => { var p = parts[at + k]; if (p.E - p.S > small) { p.Root = new float[6]; p.Cut = new Saw(w).Divide(p.S, p.E, p.Root, 0, out p.M); } });
                for (int k = from; k < to; k++) { var p = parts[k]; if (!p.Cut) continue; p.Left = parts.Count; parts.Add(new Branch { S = p.S, E = p.M }); parts.Add(new Branch { S = p.M, E = p.E }); }
                from = to;
            }
            // the branches
            var free = new List<Branch>(); foreach (var p in parts) if (!p.Cut) free.Add(p); Rows.Run(free.Count, k => free[k].Grow(w));

            int nodes = 1; foreach (var p in parts) nodes += p.Cut ? 2 : p.Nodes - 1;
            _bounds = new float[nodes * 6]; _first = new int[nodes]; _count = new int[nodes]; _nodeCount = 1;
            var stack = new Stack<KeyValuePair<int, int>>(); stack.Push(new KeyValuePair<int, int>(0, 0));
            while (stack.Count > 0)
            {
                var next = stack.Pop(); var p = parts[next.Key]; int node = next.Value, left = _nodeCount;
                if (p.Cut)
                {
                    Array.Copy(p.Root, 0, _bounds, node * 6, 6); _nodeCount += 2; _first[node] = left; _count[node] = 0;
                    stack.Push(new KeyValuePair<int, int>(p.Left + 1, left + 1)); stack.Push(new KeyValuePair<int, int>(p.Left, left)); continue;
                }
                _nodeCount += p.Nodes - 1; Array.Copy(p.Bounds, 0, _bounds, node * 6, 6); Array.Copy(p.Bounds, 6, _bounds, left * 6, (p.Nodes - 1) * 6);
                for (int i = 0; i < p.Nodes; i++) { int j = i == 0 ? node : left + i - 1; _count[j] = p.Count[i]; _first[j] = p.Count[i] > 0 ? p.First[i] : left + p.First[i] - 1; }
            }

            // Reorder triangle data so leaves reference contiguous memory.
            var nv = new float[n * 9]; var nn = new float[n * 9]; var ns = new byte[n]; var nb = new byte[n];
            Rows.Run(rows, r =>
            {
                for (int i = r * Row, end = Math.Min(n, i + Row); i < end; i++)
                {
                    int from = w[i].Tri, a = from * 9, b = i * 9; for (int k = 0; k < 9; k++) { nv[b + k] = V[a + k]; nn[b + k] = N[a + k]; }
                    ns[i] = Surface[from]; nb[i] = Bent[from];
                }
            });
            V = nv; N = nn; Surface = ns; Bent = nb;
        }

        /// <summary>What the tree is made of: box and centre of a triangle. The logs themselves are put in order, so that every step finds its own side by side.</summary>
        private struct Log { public float X0, Y0, Z0, X1, Y1, Z1, X, Y, Z; public int Tri; }

        /// <summary>Triangles S to E of the pile: either cut in two parts or grown to a small tree of its own, whose first node is number 0.</summary>
        private sealed class Branch
        {
            public int S, E, M, Left; public bool Cut; public float[] Root; public int Nodes; public float[] Bounds; public int[] First, Count;

            public void Grow(Log[] w)
            {
                int cap = Math.Max(4, E - S); Bounds = new float[cap * 6]; First = new int[cap]; Count = new int[cap]; var start = new int[cap]; var end = new int[cap];
                var saw = new Saw(w); var stack = new Stack<int>(); Nodes = 1; start[0] = S; end[0] = E; stack.Push(0);
                while (stack.Count > 0)
                {
                    int node = stack.Pop(), s = start[node], e = end[node]; if (!saw.Divide(s, e, Bounds, node * 6, out int mid)) { First[node] = s; Count[node] = e - s; continue; }
                    int left = Nodes; Nodes += 2; if (Nodes > cap) { cap *= 2; Array.Resize(ref Bounds, cap * 6); Array.Resize(ref First, cap); Array.Resize(ref Count, cap); Array.Resize(ref start, cap); Array.Resize(ref end, cap); }
                    First[node] = left; Count[node] = 0; start[left] = s; end[left] = mid; start[left + 1] = mid; end[left + 1] = e; stack.Push(left + 1); stack.Push(left);
                }
            }
        }

        private sealed class Saw
        {
            private const int Bins = 16;
            private struct Bin
            {
                public float X0, Y0, Z0, X1, Y1, Z1; public int Count;
                public void Clear() { X0 = Y0 = Z0 = float.MaxValue; X1 = Y1 = Z1 = float.MinValue; Count = 0; }
                public void Add(in Log t) { if (t.X0 < X0) X0 = t.X0; if (t.Y0 < Y0) Y0 = t.Y0; if (t.Z0 < Z0) Z0 = t.Z0; if (t.X1 > X1) X1 = t.X1; if (t.Y1 > Y1) Y1 = t.Y1; if (t.Z1 > Z1) Z1 = t.Z1; Count++; }
                public void Add(in Bin t) { if (t.X0 < X0) X0 = t.X0; if (t.Y0 < Y0) Y0 = t.Y0; if (t.Z0 < Z0) Z0 = t.Z0; if (t.X1 > X1) X1 = t.X1; if (t.Y1 > Y1) Y1 = t.Y1; if (t.Z1 > Z1) Z1 = t.Z1; Count += t.Count; }
                public float Skin { get { return Area(X1 - X0, Y1 - Y0, Z1 - Z0); } }
            }

            private readonly Log[] _w; private readonly Bin[] _bins = new Bin[Bins * 3]; private readonly float[] _right = new float[Bins]; private readonly int[] _count = new int[Bins];
            public Saw(Log[] w) { _w = w; }

            private static float Scale(float a, float b) { return b - a < 1e-5f ? 0 : Bins * 0.9999f / (b - a); }

            /// <summary>Writes down the box around the triangles s to e and divides them where rays have the least to do. False: they stay together.</summary>
            public bool Divide(int s, int e, float[] bounds, int b, out int mid)
            {
                int cnt = e - s; mid = 0; var w = _w; var all = new Bin(); all.Clear(); float cx0 = float.MaxValue, cy0 = float.MaxValue, cz0 = float.MaxValue, cx1 = float.MinValue, cy1 = float.MinValue, cz1 = float.MinValue;
                for (int i = s; i < e; i++) { ref Log t = ref w[i]; all.Add(t); if (t.X < cx0) cx0 = t.X; if (t.Y < cy0) cy0 = t.Y; if (t.Z < cz0) cz0 = t.Z; if (t.X > cx1) cx1 = t.X; if (t.Y > cy1) cy1 = t.Y; if (t.Z > cz1) cz1 = t.Z; }
                bounds[b] = all.X0; bounds[b + 1] = all.Y0; bounds[b + 2] = all.Z0; bounds[b + 3] = all.X1; bounds[b + 4] = all.Y1; bounds[b + 5] = all.Z1;

                int axis = -1, split = 0; float best = float.MaxValue, kx = Scale(cx0, cx1), ky = Scale(cy0, cy1), kz = Scale(cz0, cz1);
                if (cnt > 4 && kx + ky + kz > 0)
                {
                    var bins = _bins; for (int i = 0; i < bins.Length; i++) bins[i].Clear();
                    for (int i = s; i < e; i++) { ref Log t = ref w[i]; if (kx > 0) bins[(int)((t.X - cx0) * kx)].Add(t); if (ky > 0) bins[Bins + (int)((t.Y - cy0) * ky)].Add(t); if (kz > 0) bins[2 * Bins + (int)((t.Z - cz0) * kz)].Add(t); }
                    for (int k = 0; k < 3; k++)
                    {
                        if ((k == 0 ? kx : k == 1 ? ky : kz) <= 0) continue; var side = new Bin(); side.Clear(); int first = k * Bins;
                        for (int i = Bins - 1; i > 0; i--) { if (bins[first + i].Count > 0) side.Add(bins[first + i]); _count[i] = side.Count; _right[i] = side.Count > 0 ? side.Skin : 0; }
                        side.Clear();
                        for (int i = 0; i < Bins - 1; i++)
                        {
                            if (bins[first + i].Count > 0) side.Add(bins[first + i]); if (side.Count == 0 || _count[i + 1] == 0) continue;
                            float cost = side.Skin * side.Count + _right[i + 1] * _count[i + 1]; if (cost < best) { best = cost; axis = k; split = i; }
                        }
                    }
                }

                bool leaf = axis < 0; if (!leaf && cnt <= 8 && best >= all.Skin * cnt) leaf = true; if (leaf && cnt <= 16) return false;
                if (leaf) { mid = s + cnt / 2; return true; } // they all lie in one place: split by number
                float from = axis == 0 ? cx0 : axis == 1 ? cy0 : cz0, scale = axis == 0 ? kx : axis == 1 ? ky : kz; int lo = s, hi = e - 1;
                while (lo <= hi)
                {
                    ref Log t = ref w[lo]; if ((int)(((axis == 0 ? t.X : axis == 1 ? t.Y : t.Z) - from) * scale) <= split) { lo++; continue; }
                    var tmp = t; t = w[hi]; w[hi] = tmp; hi--;
                }
                mid = lo; if (mid == s || mid == e) mid = s + cnt / 2; return true;
            }
        }

        private static float Area(float dx, float dy, float dz) { return dx * dy + dy * dz + dz * dx; }

        // ---------------------------------------------------------------- queries

        /// <summary>
        /// Closest front face hit along o + d*t for t in [0, maxT]. d must be unit length. The traversal stack is passed in
        /// by the caller so concurrent queries (lighting bake) and the simulation never allocate or share state.
        /// </summary>
        public bool Raycast(in V3 o, in V3 d, double maxT, int[] stack, out int tri, out double t, out double u, out double v, bool anyHit = false, bool twoSided = false)
        {
            tri = -1; t = maxT; u = 0; v = 0;
            if (_nodeCount == 0) return false;
            double ix = 1.0 / (Math.Abs(d.x) < 1e-12 ? 1e-12 : d.x);
            double iy = 1.0 / (Math.Abs(d.y) < 1e-12 ? 1e-12 : d.y);
            double iz = 1.0 / (Math.Abs(d.z) < 1e-12 ? 1e-12 : d.z);
            int sp = 0; stack[sp++] = 0;
            var B = _bounds; var VV = V;
            while (sp > 0)
            {
                int node = stack[--sp];
                int b = node * 6;
                double tx0 = (B[b] - o.x) * ix, tx1 = (B[b + 3] - o.x) * ix;
                if (tx0 > tx1) { double s = tx0; tx0 = tx1; tx1 = s; }
                double ty0 = (B[b + 1] - o.y) * iy, ty1 = (B[b + 4] - o.y) * iy;
                if (ty0 > ty1) { double s = ty0; ty0 = ty1; ty1 = s; }
                double tz0 = (B[b + 2] - o.z) * iz, tz1 = (B[b + 5] - o.z) * iz;
                if (tz0 > tz1) { double s = tz0; tz0 = tz1; tz1 = s; }
                double tn = tx0 > ty0 ? tx0 : ty0; if (tz0 > tn) tn = tz0;
                double tf = tx1 < ty1 ? tx1 : ty1; if (tz1 < tf) tf = tz1;
                if (tn > tf + 1e-9 || tf < 0 || tn > t) continue;
                int cnt = _count[node];
                if (cnt == 0)
                {
                    int l = _first[node];
                    // Visit the child whose centre is nearer first.
                    int bl = l * 6, br = bl + 6;
                    double dl = (B[bl] + B[bl + 3] - 2 * o.x) * d.x + (B[bl + 1] + B[bl + 4] - 2 * o.y) * d.y + (B[bl + 2] + B[bl + 5] - 2 * o.z) * d.z;
                    double dr = (B[br] + B[br + 3] - 2 * o.x) * d.x + (B[br + 1] + B[br + 4] - 2 * o.y) * d.y + (B[br + 2] + B[br + 5] - 2 * o.z) * d.z;
                    if (dl < dr) { stack[sp++] = l + 1; stack[sp++] = l; }
                    else { stack[sp++] = l; stack[sp++] = l + 1; }
                    continue;
                }
                int f = _first[node];
                for (int i = f; i < f + cnt; i++)
                {
                    int q = i * 9;
                    double ax = VV[q], ay = VV[q + 1], az = VV[q + 2];
                    double e1x = VV[q + 3] - ax, e1y = VV[q + 4] - ay, e1z = VV[q + 5] - az;
                    double e2x = VV[q + 6] - ax, e2y = VV[q + 7] - ay, e2z = VV[q + 8] - az;
                    double px = d.y * e2z - d.z * e2y, py = d.z * e2x - d.x * e2z, pz = d.x * e2y - d.y * e2x;
                    double det = e1x * px + e1y * py + e1z * pz;
                    // With normal = Cross(e1, e2), det = -Dot(d, normal): positive means the front side faces the ray.
                    if (det < 1e-12) { if (!twoSided || det > -1e-12) continue; }
                    double inv = 1.0 / det;
                    double sx = o.x - ax, sy = o.y - ay, sz = o.z - az;
                    double uu = (sx * px + sy * py + sz * pz) * inv;
                    if (uu < -1e-7 || uu > 1.0000001) continue;
                    double qx = sy * e1z - sz * e1y, qy = sz * e1x - sx * e1z, qz = sx * e1y - sy * e1x;
                    double vv = (d.x * qx + d.y * qy + d.z * qz) * inv;
                    if (vv < -1e-7 || uu + vv > 1.0000001) continue;
                    double tt = (e2x * qx + e2y * qy + e2z * qz) * inv;
                    if (tt < 0 || tt >= t) continue;
                    t = tt; tri = i; u = uu; v = vv;
                    if (anyHit) return true;
                }
            }
            return tri >= 0;
        }

        public V3 SmoothNormal(int tri, double u, double v)
        {
            int q = tri * 9; double w = 1 - u - v;
            return new V3(N[q] * w + N[q + 3] * u + N[q + 6] * v,
                          N[q + 1] * w + N[q + 4] * u + N[q + 7] * v,
                          N[q + 2] * w + N[q + 5] * u + N[q + 8] * v).Normalized;
        }

        /// <summary>
        /// How far the curved surface that a triangle stands for lies above it at a point: half way to where the slopes at the three
        /// corners would put it, which is exact for everything evenly curved. Wheels then roll over large triangles without a kink.
        /// </summary>
        public double Bulge(int tri, in V3 p, double u, double v, in V3 face)
        {
            int q = tri * 9; double w = 1 - u - v, sum = 0;
            for (int k = 0; k < 3; k++)
            {
                int i = q + k * 3; double nx = N[i], ny = N[i + 1], nz = N[i + 2]; double off = (p.x - V[i]) * nx + (p.y - V[i + 1]) * ny + (p.z - V[i + 2]) * nz, up = nx * face.x + ny * face.y + nz * face.z;
                sum -= (k == 0 ? w : k == 1 ? u : v) * off / Math.Max(0.5, up);
            }
            return sum * 0.5;
        }

        public V3 FaceNormal(int tri)
        {
            int q = tri * 9;
            V3 a = new V3(V[q], V[q + 1], V[q + 2]), b = new V3(V[q + 3], V[q + 4], V[q + 5]), c = new V3(V[q + 6], V[q + 7], V[q + 8]);
            return V3.Cross(b - a, c - a).Normalized;
        }

        public void Triangle(int tri, out V3 a, out V3 b, out V3 c)
        {
            int q = tri * 9;
            a = new V3(V[q], V[q + 1], V[q + 2]); b = new V3(V[q + 3], V[q + 4], V[q + 5]); c = new V3(V[q + 6], V[q + 7], V[q + 8]);
        }

        /// <summary>Collects triangles whose bounds overlap the box. Returns the count written (clamped to the buffer).</summary>
        public int Query(in V3 min, in V3 max, int[] stack, int[] result, int offset)
        {
            if (_nodeCount == 0) return 0;
            int sp = 0, n = 0; stack[sp++] = 0;
            var B = _bounds;
            int cap = result.Length - offset;
            while (sp > 0)
            {
                int node = stack[--sp]; int b = node * 6;
                if (B[b] > max.x || B[b + 3] < min.x || B[b + 1] > max.y || B[b + 4] < min.y || B[b + 2] > max.z || B[b + 5] < min.z) continue;
                int cnt = _count[node];
                if (cnt == 0) { int l = _first[node]; stack[sp++] = l + 1; stack[sp++] = l; continue; }
                int f = _first[node];
                for (int i = f; i < f + cnt; i++)
                {
                    int q = i * 9;
                    double x0 = V[q], x1 = V[q + 3], x2 = V[q + 6];
                    if (Math.Min(x0, Math.Min(x1, x2)) > max.x || Math.Max(x0, Math.Max(x1, x2)) < min.x) continue;
                    double y0 = V[q + 1], y1 = V[q + 4], y2 = V[q + 7];
                    if (Math.Min(y0, Math.Min(y1, y2)) > max.y || Math.Max(y0, Math.Max(y1, y2)) < min.y) continue;
                    double z0 = V[q + 2], z1 = V[q + 5], z2 = V[q + 8];
                    if (Math.Min(z0, Math.Min(z1, z2)) > max.z || Math.Max(z0, Math.Max(z1, z2)) < min.z) continue;
                    if (n >= cap) return n;
                    result[offset + n++] = i;
                }
            }
            return n;
        }

        /// <summary>Closest point on triangle abc to p (Ericson, Real-Time Collision Detection).</summary>
        public static V3 ClosestPoint(in V3 p, in V3 a, in V3 b, in V3 c)
        {
            V3 ab = b - a, ac = c - a, ap = p - a;
            double d1 = V3.Dot(ab, ap), d2 = V3.Dot(ac, ap);
            if (d1 <= 0 && d2 <= 0) return a;
            V3 bp = p - b;
            double d3 = V3.Dot(ab, bp), d4 = V3.Dot(ac, bp);
            if (d3 >= 0 && d4 <= d3) return b;
            double vc = d1 * d4 - d3 * d2;
            if (vc <= 0 && d1 >= 0 && d3 <= 0) return a + ab * (d1 / (d1 - d3));
            V3 cp = p - c;
            double d5 = V3.Dot(ab, cp), d6 = V3.Dot(ac, cp);
            if (d6 >= 0 && d5 <= d6) return c;
            double vb = d5 * d2 - d1 * d6;
            if (vb <= 0 && d2 >= 0 && d6 <= 0) return a + ac * (d2 / (d2 - d6));
            double va = d3 * d6 - d5 * d4;
            if (va <= 0 && (d4 - d3) >= 0 && (d5 - d6) >= 0) return b + (c - b) * ((d4 - d3) / ((d4 - d3) + (d5 - d6)));
            double den = 1.0 / (va + vb + vc);
            return a + ab * (vb * den) + ac * (vc * den);
        }
    }
}
