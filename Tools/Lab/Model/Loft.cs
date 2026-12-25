using System;
using System.Collections.Generic;
using System.Linq;
using Overcrest.Core;

namespace Overcrest.Lab
{
    /// <summary>Smooth curve through keys that never overshoots them (monotone cubic).</summary>
    public sealed class Key
    {
        readonly double[] _x, _y, _m;
        public Key(params double[] xy)
        {
            var p = Enumerable.Range(0, xy.Length / 2).Select(i => (x: xy[i * 2], y: xy[i * 2 + 1])).OrderBy(q => q.x).ToArray(); int n = p.Length; _x = p.Select(q => q.x).ToArray(); _y = p.Select(q => q.y).ToArray(); _m = new double[n]; if (n < 2) return;
            var d = new double[n - 1]; for (int i = 0; i < n - 1; i++) d[i] = (_y[i + 1] - _y[i]) / (_x[i + 1] - _x[i]);
            _m[0] = d[0]; _m[n - 1] = d[n - 2]; for (int i = 1; i < n - 1; i++) { if (d[i - 1] * d[i] <= 0) { _m[i] = 0; continue; } double h0 = _x[i] - _x[i - 1], h1 = _x[i + 1] - _x[i], w1 = 2 * h1 + h0, w2 = h1 + 2 * h0; _m[i] = (w1 + w2) / (w1 / d[i - 1] + w2 / d[i]); }
        }
        public double this[double x]
        {
            get
            {
                int n = _x.Length; if (n == 1 || x <= _x[0]) return _y[0]; if (x >= _x[n - 1]) return _y[n - 1]; int i = Array.BinarySearch(_x, x); if (i < 0) i = ~i - 1; i = Math.Min(i, n - 2);
                double h = _x[i + 1] - _x[i], t = (x - _x[i]) / h, a = t * t * (3 - 2 * t), b = t * (1 - t) * (1 - t), c = t * t * (1 - t); return _y[i] * (1 - a) + _y[i + 1] * a + h * (_m[i] * b - _m[i + 1] * c);
            }
        }
    }

    /// <summary>One point of a section's control polygon. Sharp 0 is fully round, 3 is a crisp edge.</summary>
    public struct Cp { public V3 P; public double Sharp; public Cp(double x, double y, double z, double sharp = 0) { P = new V3(x, y, z); Sharp = sharp; } }

    /// <summary>A skin through sections: rows run along the body, columns around it.</summary>
    public sealed class Skin
    {
        public V3[][] P; public V3[][] N; public bool[][] Cut;
        public int Rows => P.Length; public int Cols => P[0].Length;

        /// <summary>Cubic subdivision of an open control polygon with semi sharp points. The end points stay where they are.</summary>
        public static V3[] Round(Cp[] c, int levels)
        {
            var p = c.Select(q => q.P).ToArray(); var s = c.Select(q => q.Sharp).ToArray();
            for (int l = 0; l < levels; l++)
            {
                int n = p.Length; var q = new V3[n * 2 - 1]; var t = new double[n * 2 - 1];
                for (int i = 0; i < n; i++)
                {
                    V3 smooth = i == 0 || i == n - 1 ? p[i] : p[i - 1] * 0.125 + p[i] * 0.75 + p[i + 1] * 0.125; q[i * 2] = V3.Lerp(smooth, p[i], DM.Clamp01(s[i])); t[i * 2] = Math.Max(0, s[i] - 1);
                    if (i < n - 1) q[i * 2 + 1] = (p[i] + p[i + 1]) * 0.5;
                }
                p = q; s = t;
            }
            return p;
        }

        public static Skin Loft(IList<double> stations, Func<double, Cp[]> section, int levels)
        {
            var k = new Skin { P = stations.Select(z => Round(section(z), levels)).ToArray() }; k.Normals(); return k;
        }

        /// <summary>Evenly spread stations from a to b, denser where told: pairs of (position, radius of influence).</summary>
        public static List<double> Span(double a, double b, double step, params double[] must)
        {
            var l = new List<double>(); int n = Math.Max(1, (int)Math.Ceiling(Math.Abs(b - a) / step)); for (int i = 0; i <= n; i++) l.Add(a + (b - a) * i / n);
            foreach (double m in must) { if (m <= Math.Min(a, b) || m >= Math.Max(a, b)) continue; l.RemoveAll(x => Math.Abs(x - m) < step * 0.35 && x != a && x != b); l.Add(m); } l = l.Distinct().OrderBy(x => b > a ? x : -x).ToList(); return l;
        }

        public void Normals()
        {
            int R = Rows, C = Cols; N = new V3[R][];
            for (int i = 0; i < R; i++)
            {
                N[i] = new V3[C];
                for (int j = 0; j < C; j++)
                {
                    V3 n = V3.Zero;
                    for (int w = 1; w <= 4 && n.LengthSq < 1e-16; w++) { V3 a = P[Math.Min(R - 1, i + w)][j] - P[Math.Max(0, i - w)][j], b = P[i][Math.Min(C - 1, j + w)] - P[i][Math.Max(0, j - w)]; n = V3.Cross(b, a); }
                    N[i][j] = n.LengthSq > 1e-16 ? n.Normalized : V3.Up;
                }
            }
        }

        /// <summary>Removes what lies below a height that depends on the station, on the columns between c0 and c1 counted from the start or the end.</summary>
        public void Trim(Func<double, double> floor, int from, int to)
        {
            int dir = to > from ? 1 : -1; if (Cut == null) Cut = P.Select(r => new bool[r.Length]).ToArray();
            for (int i = 0; i < Rows; i++)
            {
                double y = floor(P[i][from].z); int j = from; while (j != to && P[i][j].y < y) j += dir; if (j == from) continue; V3 a = P[i][j - dir], b = P[i][j]; double t = DM.Clamp01((y - a.y) / Math.Max(1e-9, b.y - a.y)); V3 e = V3.Lerp(a, b, t), n = V3.Lerp(N[i][j - dir], N[i][j], t).Normalized;
                for (int k = from; k != j; k += dir) { P[i][k] = e; N[i][k] = n; Cut[i][k] = true; }
            }
        }

        public V3[] Column(int j) => P.Select(r => r[j]).ToArray();

        /// <summary>Emits the skin into a part. Front faces look along Cross(column direction, row direction); flip turns them round. mirror adds the other half of the car.</summary>
        /// <summary>Emits only the side where a linear function of the position is positive, cutting triangles exactly on the line.</summary>
        public void EmitCut(MeshPart m, bool flip, bool mirror, C32 col, F4 aux, params Func<V3, double>[] f)
        {
            for (int side = 0; side < (mirror ? 2 : 1); side++)
            {
                double s = side == 0 ? 1 : -1; bool turn = flip ^ (side == 1); var map = new Dictionary<long, int>();
                int Vert(V3 p, V3 n)
                {
                    long key = ((long)Math.Round(p.x * 20000) * 73856093L) ^ ((long)Math.Round(p.y * 20000) * 19349663L * 1000003L) ^ ((long)Math.Round(p.z * 20000) * 83492791L * 998244353L); if (map.TryGetValue(key, out int v)) return v;
                    n = n * (flip ? -1 : 1); V3 t = V3.Reject(V3.Forward, n); t = t.LengthSq > 1e-9 ? t.Normalized : V3.Up; p.x *= s; n.x *= s; t.x *= s; v = MeshSet.V(m, p, n.Normalized, t, 1, p.z, p.y, aux, col); map[key] = v; return v;
                }
                void Poly(List<(V3 p, V3 n)> q)
                {
                    foreach (var g in f)
                    {
                        var o = new List<(V3 p, V3 n)>(); for (int i = 0; i < q.Count; i++) { var a = q[i]; var b = q[(i + 1) % q.Count]; double fa = g(a.p), fb = g(b.p); if (fa >= 0) o.Add(a); if (fa >= 0 != fb >= 0) { double t = fa / (fa - fb); o.Add((V3.Lerp(a.p, b.p, t), V3.Lerp(a.n, b.n, t))); } } q = o; if (q.Count < 3) return;
                    }
                    for (int i = 1; i + 1 < q.Count; i++) { if (V3.Cross(q[i].p - q[0].p, q[i + 1].p - q[0].p).LengthSq < 1e-13) continue; int a = Vert(q[0].p, q[0].n), b = Vert(q[i].p, q[i].n), c = Vert(q[i + 1].p, q[i + 1].n); if (turn) MeshSet.T(m, a, c, b); else MeshSet.T(m, a, b, c); }
                }
                for (int i = 0; i < Rows - 1; i++) for (int j = 0; j < Cols - 1; j++)
                {
                    var a = (P[i][j], N[i][j]); var b = (P[i][j + 1], N[i][j + 1]); var c = (P[i + 1][j + 1], N[i + 1][j + 1]); var d = (P[i + 1][j], N[i + 1][j]);
                    if ((P[i][j] - P[i + 1][j + 1]).LengthSq <= (P[i][j + 1] - P[i + 1][j]).LengthSq) { Poly(new List<(V3, V3)> { a, b, c }); Poly(new List<(V3, V3)> { a, c, d }); } else { Poly(new List<(V3, V3)> { a, b, d }); Poly(new List<(V3, V3)> { b, c, d }); }
                }
            }
        }

        public void Emit(MeshPart m, bool flip, bool mirror, C32 col, F4 aux, Func<V3, V3, bool> keep = null)
        {
            for (int side = 0; side < (mirror ? 2 : 1); side++)
            {
                double s = side == 0 ? 1 : -1; bool f = flip ^ (side == 1); int first = m.Pos.Count, C = Cols; var len = new double[C];
                for (int i = 0; i < Rows; i++)
                {
                    double v = 0; for (int j = 0; j < C; j++)
                    {
                        if (j > 0) v += (P[i][j] - P[i][j - 1]).Length; if (i > 0) len[j] += (P[i][j] - P[i - 1][j]).Length; V3 p = P[i][j], n = N[i][j] * (flip ? -1 : 1); V3 t = P[Math.Min(Rows - 1, i + 1)][j] - P[Math.Max(0, i - 1)][j]; t = V3.Reject(t, n); t = t.LengthSq > 1e-14 ? t.Normalized : V3.Forward;
                        p.x *= s; n.x *= s; t.x *= s; MeshSet.V(m, p, n, t, 1, len[j], v, aux, col);
                    }
                }
                for (int i = 0; i < Rows - 1; i++) for (int j = 0; j < C - 1; j++)
                {
                    V3 a = P[i][j], b = P[i][j + 1], c = P[i + 1][j + 1], d = P[i + 1][j]; if (keep != null && !keep((a + b + c + d) * 0.25, N[i][j])) continue; int q = first + i * C + j;
                    void Tri(int x, int y, int z, V3 X, V3 Y, V3 Z) { if (V3.Cross(Y - X, Z - X).LengthSq < 1e-14) return; if (f) MeshSet.T(m, x, z, y); else MeshSet.T(m, x, y, z); }
                    // split along the shorter diagonal, it follows the shape better
                    if ((a - c).LengthSq <= (b - d).LengthSq) { Tri(q, q + 1, q + C + 1, a, b, c); Tri(q, q + C + 1, q + C, a, c, d); } else { Tri(q, q + 1, q + C, a, b, d); Tri(q + 1, q + C + 1, q + C, b, c, d); }
                }
            }
        }
    }
}
