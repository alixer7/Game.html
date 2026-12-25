using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    /// <summary>What a location asks from its land.</summary>
    public sealed class LandSpec
    {
        public Mat Material = Mat.Terrain;
        public double Cell = 6, Margin = 180, Far = 3600;
        /// <summary>Height of the water surface, NaN for none.</summary>
        public double Water = double.NaN;
        /// <summary>Room kept below a raised road.</summary>
        public double Clear = 3.6;
        /// <summary>Steepness of the cutting beside a road (rise per metre).</summary>
        public double Cutting = 1.15;
        /// <summary>(x, z, height of the roads around here, distance to the next road edge) to ground height.</summary>
        public Func<double, double, double, double, double> Height;
        /// <summary>(x, z, height, slope 0..1, distance to road) to layer weights: second ground, third ground, rock, special.</summary>
        public Func<double, double, double, double, double, F4> Paint;
        /// <summary>Distance from a road inside which the ground can be driven on.</summary>
        public double Solid = 46;
        public bool Collide = true;
    }

    /// <summary>
    /// Height field that knows where the roads are. It keeps below raised roads and flight paths, meets ground level roads at
    /// their verge, and runs out to the horizon with ever larger cells.
    /// </summary>
    public sealed class Terrain
    {
        public readonly LandSpec Spec;
        public readonly RoadField Field;
        public readonly double Water;
        public double[] X, Z;
        /// <summary>Heights, row by row along x.</summary>
        public float[] H;
        /// <summary>Distance to the closest road edge, capped.</summary>
        public float[] D;
        private double _ix, _iz; private int _i0, _i1, _j0, _j1;

        public Terrain(LandSpec spec, RoadField field, V3 min, V3 max)
        {
            Spec = spec; Field = field; Water = spec.Water;
            X = Lines(min.x - spec.Margin, max.x + spec.Margin, spec.Cell, spec.Far, out _i0, out _i1); Z = Lines(min.z - spec.Margin, max.z + spec.Margin, spec.Cell, spec.Far, out _j0, out _j1);
            _ix = X[_i0]; _iz = Z[_j0];
            Guide(min, max); Solve();
        }

        private static double[] Lines(double a, double b, double cell, double far, out int i0, out int i1)
        {
            a = Math.Floor(a / cell) * cell; int n = (int)Math.Ceiling((b - a) / cell - 1e-6);
            var outer = new List<double>(); double d = 0, s = cell;
            while (d < far) { s = Math.Min(s * 1.17, cell < 10 ? 150 : 320); d += s; outer.Add(d); }
            var l = new double[n + 1 + outer.Count * 2];
            for (int i = 0; i < outer.Count; i++) { l[outer.Count - 1 - i] = a - outer[i]; l[outer.Count + n + 1 + i] = a + n * cell + outer[i]; }
            for (int i = 0; i <= n; i++) l[outer.Count + i] = a + i * cell;
            i0 = outer.Count; i1 = outer.Count + n; return l;
        }

        // ---------------------------------------------------------------- guide: a smooth surface through the roads

        private const double GC = 24;
        private double _gx, _gz; private int _gnx, _gnz; private float[] _g;

        private void Guide(V3 min, V3 max)
        {
            double pad = Spec.Margin + 120; _gx = min.x - pad; _gz = min.z - pad; _gnx = (int)((max.x - min.x + pad * 2) / GC) + 2; _gnz = (int)((max.z - min.z + pad * 2) / GC) + 2; _g = new float[_gnx * _gnz];
            var pts = new List<double>(); int step = 0; double low = min.y;
            foreach (var s in Field.All) { if (s.Flight || step++ % 4 != 0) continue; pts.Add(s.P.x); pts.Add(s.P.z); pts.Add(s.P.y); pts.Add(DM.Exp(-(s.P.y - low) / 30.0)); }
            for (int j = 0; j < _gnz; j++) for (int i = 0; i < _gnx; i++)
            {
                double x = _gx + i * GC, z = _gz + j * GC, sw = 0, sh = 0;
                for (int k = 0; k < pts.Count; k += 4) { double dx = pts[k] - x, dz = pts[k + 1] - z, q = dx * dx + dz * dz + 1200; double w = pts[k + 3] / (q * q); sw += w; sh += w * pts[k + 2]; }
                _g[j * _gnx + i] = (float)(sw > 0 ? sh / sw : low);
            }
        }

        private double GuideAt(double x, double z)
        {
            double fx = DM.Clamp((x - _gx) / GC, 0, _gnx - 1.001), fz = DM.Clamp((z - _gz) / GC, 0, _gnz - 1.001); int i = (int)fx, j = (int)fz; fx -= i; fz -= j;
            return DM.Lerp(DM.Lerp(_g[j * _gnx + i], _g[j * _gnx + i + 1], fx), DM.Lerp(_g[(j + 1) * _gnx + i], _g[(j + 1) * _gnx + i + 1], fx), fz);
        }

        // ---------------------------------------------------------------- heights

        private void Solve()
        {
            int nx = X.Length, nz = Z.Length; H = new float[nx * nz]; D = new float[nx * nz]; var near = new List<int>();
            const double Reach = 150;
            for (int j = 0; j < nz; j++) for (int i = 0; i < nx; i++)
            {
                double x = X[i], z = Z[j], dist = 900, top = 1e9, floor = -1e9;
                bool inner = i >= _i0 && i <= _i1 && j >= _j0 && j <= _j1;
                if (inner)
                {
                    dist = Reach; Field.Gather(x, z, Reach + 14, near);
                    foreach (int k in near)
                    {
                        var s = Field.All[k]; double dx = x - s.P.x, dz = z - s.P.z, flat = Math.Sqrt(s.R.x * s.R.x + s.R.z * s.R.z);
                        double lat = flat > 0.05 ? (dx * s.R.x + dz * s.R.z) / flat : 0, cl = DM.Clamp(lat, -s.WL * flat, s.WR * flat);
                        double px = dx - (flat > 0.05 ? s.R.x / flat * cl : 0), pz = dz - (flat > 0.05 ? s.R.z / flat * cl : 0), e = Math.Sqrt(px * px + pz * pz);
                        if (e < dist) dist = e;
                        if (e > 70) continue;
                        double ye = s.P.y + (flat > 0.05 ? s.R.y * cl / flat : 0);
                        if (s.Ground)
                        {
                            double hi = ye - 0.95 + Math.Max(0, e - 4.6) * 0.62, lo = ye - 0.95 - Math.Max(0, e - 3.6) * 0.42;
                            if (hi < top) top = hi; if (e < 26 && lo > floor) floor = lo;
                        }
                        else
                        {
                            double hi = ye - (s.Flight ? 9 : Spec.Clear) + Math.Max(0, e - 2.5) * Spec.Cutting; if (hi < top) top = hi;
                        }
                    }
                }
                else { double ox = Math.Max(0, Math.Max(X[_i0] - x, x - X[_i1])), oz = Math.Max(0, Math.Max(Z[_j0] - z, z - Z[_j1])); dist = Spec.Margin + Math.Sqrt(ox * ox + oz * oz); }
                double h = Spec.Height(x, z, GuideAt(x, z), dist);
                if (floor > h) h = floor;
                // A soft minimum keeps the edge of a cutting from looking like a fold.
                if (top < 1e8) { double q = h - top; h = q > 3 ? top : q > -3 ? h - (q + 3) * (q + 3) / 12 : h; if (h > top) h = top; }
                H[j * nx + i] = (float)h; D[j * nx + i] = (float)dist;
            }
        }

        private int Index(double[] l, int a, double origin, double v)
        {
            int n = l.Length; int i = a + (int)Math.Floor((v - origin) / Spec.Cell);
            if (i >= 0 && i < n - 1 && l[i] <= v && v <= l[i + 1]) return i;
            int lo = 0, hi = n - 2; while (lo < hi) { int m = (lo + hi + 1) >> 1; if (l[m] <= v) lo = m; else hi = m - 1; }
            return lo;
        }

        /// <summary>Height of the rendered surface, on the very triangle that is drawn.</summary>
        public double At(double x, double z)
        {
            int i = Index(X, _i0, _ix, x), j = Index(Z, _j0, _iz, z), nx = X.Length; double u = DM.Clamp01((x - X[i]) / (X[i + 1] - X[i])), v = DM.Clamp01((z - Z[j]) / (Z[j + 1] - Z[j]));
            double a = H[j * nx + i], b = H[(j + 1) * nx + i], c = H[(j + 1) * nx + i + 1], d = H[j * nx + i + 1];
            return v >= u ? a + (b - a) * v + (c - b) * u : a + (d - a) * u + (c - d) * v;
        }

        public V3 NormalAt(double x, double z)
        {
            const double e = 3; return new V3(At(x - e, z) - At(x + e, z), 2 * e, At(x, z - e) - At(x, z + e)).Normalized;
        }

        private V3 NormalOf(int i, int j)
        {
            int nx = X.Length, nz = Z.Length, a = Math.Max(0, i - 1), b = Math.Min(nx - 1, i + 1), c = Math.Max(0, j - 1), d = Math.Min(nz - 1, j + 1);
            return new V3(-(H[j * nx + b] - H[j * nx + a]) / (X[b] - X[a]), 1, -(H[d * nx + i] - H[c * nx + i]) / (Z[d] - Z[c])).Normalized;
        }

        // ---------------------------------------------------------------- mesh

        public void Mesh(MeshSet set, CollisionMesh.Builder col)
        {
            int nx = X.Length, nz = Z.Length; const int B = 28; bool wet = !double.IsNaN(Water);
            var map = new int[(B + 1) * (B + 1)];
            for (int bj = 0; bj < nz - 1; bj += B) for (int bi = 0; bi < nx - 1; bi += B)
            {
                int ei = Math.Min(nx - 1, bi + B), ej = Math.Min(nz - 1, bj + B); MeshPart m = null;
                for (int k = 0; k < map.Length; k++) map[k] = -1;
                for (int j = bj; j < ej; j++) for (int i = bi; i < ei; i++)
                {
                    float a = H[j * nx + i], b = H[(j + 1) * nx + i], c = H[(j + 1) * nx + i + 1], d = H[j * nx + i + 1];
                    if (wet && Math.Max(Math.Max(a, b), Math.Max(c, d)) < Water - 9) continue;
                    if (m == null) { set.At(new V3((X[bi] + X[ei]) * 0.5, 0, (Z[bj] + Z[ej]) * 0.5)); m = set.Fresh(Spec.Material); }
                    int q0 = Vert(m, map, B, bi, bj, i, j), q1 = Vert(m, map, B, bi, bj, i, j + 1), q2 = Vert(m, map, B, bi, bj, i + 1, j + 1), q3 = Vert(m, map, B, bi, bj, i + 1, j);
                    MeshSet.T(m, q0, q1, q2); MeshSet.T(m, q0, q2, q3);
                    if (col != null && Spec.Collide)
                    {
                        float near = Math.Min(Math.Min(D[j * nx + i], D[(j + 1) * nx + i]), Math.Min(D[(j + 1) * nx + i + 1], D[j * nx + i + 1]));
                        if (near < Spec.Solid && !(wet && Math.Max(Math.Max(a, b), Math.Max(c, d)) < Water - 1))
                        {
                            V3 p0 = new V3(X[i], a, Z[j]), p1 = new V3(X[i], b, Z[j + 1]), p2 = new V3(X[i + 1], c, Z[j + 1]), p3 = new V3(X[i + 1], d, Z[j]);
                            V3 n0 = NormalOf(i, j), n1 = NormalOf(i, j + 1), n2 = NormalOf(i + 1, j + 1), n3 = NormalOf(i + 1, j);
                            col.Tri(p0, p1, p2, n0, n1, n2, Surf.Wild); col.Tri(p0, p2, p3, n0, n2, n3, Surf.Wild);
                        }
                    }
                }
            }
            if (wet) WaterMesh(set);
        }

        private int Vert(MeshPart m, int[] map, int B, int bi, int bj, int i, int j)
        {
            int k = (j - bj) * (B + 1) + i - bi; if (map[k] >= 0) return map[k];
            int nx = X.Length; double x = X[i], z = Z[j], h = H[j * nx + i]; V3 n = NormalOf(i, j);
            F4 w = Spec.Paint != null ? Spec.Paint(x, z, h, 1 - n.y, D[j * nx + i]) : new F4(0, 0, 0, 0);
            return map[k] = MeshSet.V(m, new V3(x, h, z), n, new V3(1, 0, 0), -1f, x, z, new F4((float)(double.IsNaN(Water) ? 50 : h - Water), 0, 0, 0), C32.From(w.x, w.y, w.z, w.w));
        }

        /// <summary>Water surface. aux.x carries the depth, from which the shader makes colour, transparency and surf.</summary>
        private void WaterMesh(MeshSet set)
        {
            int nx = X.Length, nz = Z.Length; const int B = 56, S = 2; var map = new int[(B / S + 1) * (B / S + 1)];
            for (int bj = 0; bj < nz - 1; bj += B) for (int bi = 0; bi < nx - 1; bi += B)
            {
                MeshPart m = null; for (int k = 0; k < map.Length; k++) map[k] = -1;
                for (int j = bj; j < bj + B && j < nz - 1; j += S) for (int i = bi; i < bi + B && i < nx - 1; i += S)
                {
                    int i2 = Math.Min(nx - 1, i + S), j2 = Math.Min(nz - 1, j + S); float low = 1e9f;
                    for (int b = j; b <= j2; b++) for (int a = i; a <= i2; a++) low = Math.Min(low, H[b * nx + a]);
                    if (low > Water + 0.4) continue;
                    if (m == null) { set.At(new V3((X[bi] + X[Math.Min(nx - 1, bi + B)]) * 0.5, 0, (Z[bj] + Z[Math.Min(nz - 1, bj + B)]) * 0.5)); m = set.Fresh(Mat.Water); }
                    int W(int a, int b)
                    {
                        int k = ((b - bj + S - 1) / S) * (B / S + 1) + (a - bi + S - 1) / S; if (map[k] >= 0) return map[k];
                        return map[k] = MeshSet.V(m, new V3(X[a], Water, Z[b]), V3.Up, new V3(1, 0, 0), -1f, X[a], Z[b], new F4((float)(Water - H[b * nx + a]), 0, 0, 0), MeshSet.White);
                    }
                    int q0 = W(i, j), q1 = W(i, j2), q2 = W(i2, j2), q3 = W(i2, j); MeshSet.T(m, q0, q1, q2); MeshSet.T(m, q0, q2, q3);
                }
            }
        }
    }
}
