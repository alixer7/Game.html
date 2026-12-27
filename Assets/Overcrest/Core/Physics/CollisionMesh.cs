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
            public readonly List<float> V = new List<float>(1 << 16);
            public readonly List<float> N = new List<float>(1 << 16);
            public readonly List<byte> S = new List<byte>(1 << 14), B = new List<byte>(1 << 14);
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

            public CollisionMesh Build()
            {
                var m = new CollisionMesh { V = V.ToArray(), N = N.ToArray(), Surface = S.ToArray(), Bent = B.ToArray(), TriCount = S.Count };
                m.BuildBvh();
                return m;
            }
        }

        public void BoundsOf(out V3 min, out V3 max)
        {
            if (_nodeCount == 0) { min = V3.Zero; max = V3.Zero; return; }
            min = new V3(_bounds[0], _bounds[1], _bounds[2]);
            max = new V3(_bounds[3], _bounds[4], _bounds[5]);
        }

        // ---------------------------------------------------------------- build

        private void BuildBvh()
        {
            int n = TriCount;
            if (n == 0) { _nodeCount = 0; _bounds = new float[6]; _first = new int[1]; _count = new int[1]; return; }
            var order = new int[n];
            var tb = new float[n * 6];
            var cen = new float[n * 3];
            for (int i = 0; i < n; i++)
            {
                order[i] = i;
                int o = i * 9;
                for (int k = 0; k < 3; k++)
                {
                    float a = V[o + k], b = V[o + 3 + k], c = V[o + 6 + k];
                    float lo = Math.Min(a, Math.Min(b, c)), hi = Math.Max(a, Math.Max(b, c));
                    tb[i * 6 + k] = lo; tb[i * 6 + 3 + k] = hi;
                    cen[i * 3 + k] = (lo + hi) * 0.5f;
                }
            }

            int cap = n * 2 + 2;
            _bounds = new float[cap * 6]; _first = new int[cap]; _count = new int[cap];
            _nodeCount = 1;
            var stack = new Stack<int>();
            var start = new int[cap]; var end = new int[cap];
            start[0] = 0; end[0] = n; stack.Push(0);
            const int Bins = 16;
            var binCount = new int[Bins];
            var binB = new float[Bins * 6];
            var rightArea = new float[Bins];
            var rightCount = new int[Bins];

            while (stack.Count > 0)
            {
                int node = stack.Pop();
                int s = start[node], e = end[node], cnt = e - s;
                float x0 = float.MaxValue, y0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue, z1 = float.MinValue;
                float cx0 = float.MaxValue, cy0 = float.MaxValue, cz0 = float.MaxValue, cx1 = float.MinValue, cy1 = float.MinValue, cz1 = float.MinValue;
                for (int i = s; i < e; i++)
                {
                    int t = order[i] * 6, c = order[i] * 3;
                    if (tb[t] < x0) x0 = tb[t]; if (tb[t + 1] < y0) y0 = tb[t + 1]; if (tb[t + 2] < z0) z0 = tb[t + 2];
                    if (tb[t + 3] > x1) x1 = tb[t + 3]; if (tb[t + 4] > y1) y1 = tb[t + 4]; if (tb[t + 5] > z1) z1 = tb[t + 5];
                    if (cen[c] < cx0) cx0 = cen[c]; if (cen[c + 1] < cy0) cy0 = cen[c + 1]; if (cen[c + 2] < cz0) cz0 = cen[c + 2];
                    if (cen[c] > cx1) cx1 = cen[c]; if (cen[c + 1] > cy1) cy1 = cen[c + 1]; if (cen[c + 2] > cz1) cz1 = cen[c + 2];
                }
                int b = node * 6;
                _bounds[b] = x0; _bounds[b + 1] = y0; _bounds[b + 2] = z0; _bounds[b + 3] = x1; _bounds[b + 4] = y1; _bounds[b + 5] = z1;

                int bestAxis = -1, bestSplit = 0;
                float bestCost = float.MaxValue;
                if (cnt > 4)
                {
                    for (int axis = 0; axis < 3; axis++)
                    {
                        float c0 = axis == 0 ? cx0 : axis == 1 ? cy0 : cz0;
                        float c1 = axis == 0 ? cx1 : axis == 1 ? cy1 : cz1;
                        if (c1 - c0 < 1e-5f) continue;
                        float k = Bins * 0.9999f / (c1 - c0);
                        for (int i = 0; i < Bins; i++)
                        {
                            binCount[i] = 0;
                            binB[i * 6] = binB[i * 6 + 1] = binB[i * 6 + 2] = float.MaxValue;
                            binB[i * 6 + 3] = binB[i * 6 + 4] = binB[i * 6 + 5] = float.MinValue;
                        }
                        for (int i = s; i < e; i++)
                        {
                            int t = order[i];
                            int bi = (int)((cen[t * 3 + axis] - c0) * k);
                            binCount[bi]++;
                            int q = bi * 6; t *= 6;
                            for (int d = 0; d < 3; d++)
                            {
                                if (tb[t + d] < binB[q + d]) binB[q + d] = tb[t + d];
                                if (tb[t + 3 + d] > binB[q + 3 + d]) binB[q + 3 + d] = tb[t + 3 + d];
                            }
                        }
                        float ax0 = float.MaxValue, ay0 = float.MaxValue, az0 = float.MaxValue, ax1 = float.MinValue, ay1 = float.MinValue, az1 = float.MinValue;
                        int acc = 0;
                        for (int i = Bins - 1; i > 0; i--)
                        {
                            int q = i * 6;
                            if (binCount[i] > 0)
                            {
                                ax0 = Math.Min(ax0, binB[q]); ay0 = Math.Min(ay0, binB[q + 1]); az0 = Math.Min(az0, binB[q + 2]);
                                ax1 = Math.Max(ax1, binB[q + 3]); ay1 = Math.Max(ay1, binB[q + 4]); az1 = Math.Max(az1, binB[q + 5]);
                            }
                            acc += binCount[i];
                            rightCount[i] = acc;
                            rightArea[i] = acc > 0 ? Area(ax1 - ax0, ay1 - ay0, az1 - az0) : 0;
                        }
                        ax0 = ay0 = az0 = float.MaxValue; ax1 = ay1 = az1 = float.MinValue; acc = 0;
                        for (int i = 0; i < Bins - 1; i++)
                        {
                            int q = i * 6;
                            if (binCount[i] > 0)
                            {
                                ax0 = Math.Min(ax0, binB[q]); ay0 = Math.Min(ay0, binB[q + 1]); az0 = Math.Min(az0, binB[q + 2]);
                                ax1 = Math.Max(ax1, binB[q + 3]); ay1 = Math.Max(ay1, binB[q + 4]); az1 = Math.Max(az1, binB[q + 5]);
                            }
                            acc += binCount[i];
                            if (acc == 0 || rightCount[i + 1] == 0) continue;
                            float cost = Area(ax1 - ax0, ay1 - ay0, az1 - az0) * acc + rightArea[i + 1] * rightCount[i + 1];
                            if (cost < bestCost) { bestCost = cost; bestAxis = axis; bestSplit = i; }
                        }
                    }
                }

                bool leaf = bestAxis < 0;
                if (!leaf && cnt <= 8 && bestCost >= Area(x1 - x0, y1 - y0, z1 - z0) * cnt) leaf = true;
                if (leaf && cnt <= 16) { _first[node] = s; _count[node] = cnt; continue; }

                int mid;
                if (leaf) mid = s + cnt / 2; // coincident centroids: split by index
                else
                {
                    float c0 = bestAxis == 0 ? cx0 : bestAxis == 1 ? cy0 : cz0;
                    float c1 = bestAxis == 0 ? cx1 : bestAxis == 1 ? cy1 : cz1;
                    float k = Bins * 0.9999f / (c1 - c0);
                    int i = s, j = e - 1;
                    while (i <= j)
                    {
                        if ((int)((cen[order[i] * 3 + bestAxis] - c0) * k) <= bestSplit) i++;
                        else { int tmp = order[i]; order[i] = order[j]; order[j] = tmp; j--; }
                    }
                    mid = i;
                    if (mid == s || mid == e) mid = s + cnt / 2;
                }
                int left = _nodeCount; _nodeCount += 2;
                _first[node] = left; _count[node] = 0;
                start[left] = s; end[left] = mid; start[left + 1] = mid; end[left + 1] = e;
                stack.Push(left + 1); stack.Push(left);
            }

            // Reorder triangle data so leaves reference contiguous memory.
            var nv = new float[n * 9]; var nn = new float[n * 9]; var ns = new byte[n]; var nb = new byte[n];
            for (int i = 0; i < n; i++)
            {
                Array.Copy(V, order[i] * 9, nv, i * 9, 9);
                Array.Copy(N, order[i] * 9, nn, i * 9, 9);
                ns[i] = Surface[order[i]]; nb[i] = Bent[order[i]];
            }
            V = nv; N = nn; Surface = ns; Bent = nb;
            Array.Resize(ref _bounds, _nodeCount * 6);
            Array.Resize(ref _first, _nodeCount);
            Array.Resize(ref _count, _nodeCount);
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
