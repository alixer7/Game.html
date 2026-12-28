using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    /// <summary>What a location asks from its land.</summary>
    public sealed class LandSpec
    {
        public Mat Material = Mat.Terrain;
        public double Cell = 6, Margin = 180, Far = 3600;
        /// <summary>Squares from one level of detail to the next, whose squares are twice as long. More of them for sharp mountains far away.</summary>
        public int Band = 12;
        /// <summary>Height of the water surface, NaN for none.</summary>
        public double Water = double.NaN;
        /// <summary>Room kept below a raised road.</summary>
        public double Clear = 3.6;
        /// <summary>Steepness of the cutting beside a road (rise per metre).</summary>
        public double Cutting = 1.15;
        /// <summary>How much the slopes above and below a road vary, 0..1: ribs and gullies instead of one plane.</summary>
        public double Rough = 0;
        /// <summary>(x, z, height of the roads around here, distance to the next road edge) to ground height.</summary>
        public Func<double, double, double, double, double> Height;
        /// <summary>(x, z, height, slope 0..1, distance to road) to layer weights: second ground, third ground, rock, special.</summary>
        public Func<double, double, double, double, double, F4> Paint;
        /// <summary>For lawns: the distance in metres that the mowing pattern counts, for example from the wall of a stadium.</summary>
        public Func<double, double, double> Rings;
        /// <summary>Over how many metres the land beside a road changes from the look of the verge to its own; 0 for a hard edge.</summary>
        public double Soft;
        /// <summary>Distance from a road inside which the ground can be driven on.</summary>
        public double Solid = 46;
        /// <summary>When set, only cells for which it returns true are land; everything else is open water down to Floor.</summary>
        public Func<double, double, bool> Quay;
        /// <summary>Cells for which it returns true are left out of the picture: something else lies there.</summary>
        public Func<double, double, bool> Skip;
        public double Floor = -14;
        /// <summary>Squares that lie below this height everywhere are left out of the picture: something else covers them. NaN for none.</summary>
        public double Hidden = double.NaN;
        public bool Collide = true;
        /// <summary>Height of land that the track has formed itself. It replaces everything that would be worked out from the roads.</summary>
        public Func<double, double, double> Own;
        /// <summary>Told when the wild land can be asked for its height, before any of it is needed.</summary>
        public Action<Terrain> Ready;
        /// <summary>How much the land at so many metres from a road looks like its verge. A verge does not grow on a beach.</summary>
        public float Verge(in F4 paint, double dist) { return (float)((1 - DM.Smooth((dist - 1) / Soft)) * (Own != null ? 1 - 0.9 * paint.y : 1)); }
    }

    /// <summary>
    /// Height field that knows where the roads are. It keeps below raised roads and flight paths, meets ground level roads at
    /// their verge, and runs out to the horizon in rings of square cells that double in size.
    /// </summary>
    public sealed class Terrain
    {
        /// <summary>One grid. All but the first have a hole that the finer grid fills.</summary>
        public sealed class Level
        {
            public double X0, Z0, Cell; public int NX, NZ, HI0, HI1, HJ0, HJ1;
            public float[] H, D;
            public double X1 { get { return X0 + (NX - 1) * Cell; } }
            public double Z1 { get { return Z0 + (NZ - 1) * Cell; } }
            public bool Hole(int i, int j) { return i >= HI0 && i < HI1 && j >= HJ0 && j < HJ1; }
            /// <summary>Cells that exist, null when all do.</summary>
            public bool[] Land;
            public bool Dry(int i, int j) { return Land == null || i >= 0 && j >= 0 && i < NX - 1 && j < NZ - 1 && Land[j * NX + i]; }
        }

        public readonly LandSpec Spec;
        public readonly RoadField Field;
        public readonly double Water;
        public readonly List<Level> Levels = new List<Level>();
        private const double Reach = 150, Steepest = 2.2;

        public Terrain(LandSpec spec, RoadField field, V3 min, V3 max)
        {
            Spec = spec; Field = field; Water = spec.Water; Guide(min, max); spec.Ready?.Invoke(this);
            double c = spec.Cell, a = c * 2, x0 = Math.Floor((min.x - spec.Margin) / a) * a, x1 = Math.Ceiling((max.x + spec.Margin) / a) * a, z0 = Math.Floor((min.z - spec.Margin) / a) * a, z1 = Math.Ceiling((max.z + spec.Margin) / a) * a;
            Levels.Add(new Level { X0 = x0, Z0 = z0, Cell = c, NX = (int)Math.Round((x1 - x0) / c) + 1, NZ = (int)Math.Round((z1 - z0) / c) + 1 }); double out0 = 0;
            while (out0 < spec.Far)
            {
                c *= 2; a = c * 2; double w = c * spec.Band, u0 = Math.Floor((x0 - w) / a) * a, u1 = Math.Ceiling((x1 + w) / a) * a, v0 = Math.Floor((z0 - w) / a) * a, v1 = Math.Ceiling((z1 + w) / a) * a;
                var l = new Level { X0 = u0, Z0 = v0, Cell = c, NX = (int)Math.Round((u1 - u0) / c) + 1, NZ = (int)Math.Round((v1 - v0) / c) + 1 };
                l.HI0 = (int)Math.Round((x0 - u0) / c); l.HI1 = (int)Math.Round((x1 - u0) / c); l.HJ0 = (int)Math.Round((z0 - v0) / c); l.HJ1 = (int)Math.Round((z1 - v0) / c);
                Levels.Add(l); out0 += w; x0 = u0; x1 = u1; z0 = v0; z1 = v1;
            }
            Solve();
        }

        // ---------------------------------------------------------------- guide: a smooth surface through the roads

        private const double GC = 24;
        private double _gx, _gz; private int _gnx, _gnz; private float[] _g;

        private void Guide(V3 min, V3 max)
        {
            double pad = Spec.Margin + 120; _gx = min.x - pad; _gz = min.z - pad; _gnx = (int)((max.x - min.x + pad * 2) / GC) + 2; _gnz = (int)((max.z - min.z + pad * 2) / GC) + 2; _g = new float[_gnx * _gnz];
            var pts = new List<double>(); int step = 0; double low = min.y;
            foreach (var s in Field.All) { if (s.Flight || step++ % 4 != 0) continue; pts.Add(s.P.x); pts.Add(s.P.z); pts.Add(s.P.y); pts.Add(Spec.Own != null ? 1 : DM.Exp(-(s.P.y - low) / 30.0)); }
            var points = pts.ToArray();
            Rows.Run(_gnz, j =>
            {
                for (int i = 0; i < _gnx; i++)
                {
                    double x = _gx + i * GC, z = _gz + j * GC, sw = 0, sh = 0;
                    for (int k = 0; k < points.Length; k += 4) { double dx = points[k] - x, dz = points[k + 1] - z, q = dx * dx + dz * dz + 1200; double w = points[k + 3] / (q * q); sw += w; sh += w * points[k + 2]; }
                    _g[j * _gnx + i] = (float)(sw > 0 ? sh / sw : low);
                }
            });
        }

        private double GuideAt(double x, double z)
        {
            double fx = DM.Clamp((x - _gx) / GC, 0, _gnx - 1.001), fz = DM.Clamp((z - _gz) / GC, 0, _gnz - 1.001); int i = (int)fx, j = (int)fz; fx -= i; fz -= j;
            return DM.Lerp(DM.Lerp(_g[j * _gnx + i], _g[j * _gnx + i + 1], fx), DM.Lerp(_g[(j + 1) * _gnx + i], _g[(j + 1) * _gnx + i + 1], fx), fz);
        }

        // ---------------------------------------------------------------- heights

        /// <summary>What the location alone would put at a place so many metres from the next road.</summary>
        public double Wild(double x, double z, double dist) { return Spec.Height(x, z, GuideAt(x, z), dist); }

        private void Solve()
        {
            Level l = Levels[0]; int nx = l.NX, nz = l.NZ; l.H = new float[nx * nz]; l.D = new float[nx * nz]; var all = Field.All.ToArray();
            Rows.Run(nz, j => { var near = new List<int>(); for (int i = 0; i < nx; i++)
            {
                double x = l.X0 + i * l.Cell, z = l.Z0 + j * l.Cell, dist = Reach, top = 1e9, floor = -1e9; if (Spec.Own != null) { dist = Field.Distance(x, z, Reach); l.D[j * nx + i] = (float)dist; l.H[j * nx + i] = (float)(dist < 100 ? Spec.Own(x, z) : Wild(x, z, dist)); continue; }
                Field.Gather(x, z, Reach + 14, near);
                double rib = Spec.Rough > 0 ? Math.Max(0.35, 1 + Spec.Rough * (1.7 * Noise.Fbm(x / 62, z / 62, 4, 77) + 0.5 * Noise.Fbm(x / 210, z / 210, 2, 78))) : 1;
                foreach (int k in near)
                {
                    ref readonly var s = ref all[k]; double dx = x - s.P.x, dz = z - s.P.z, flat = Math.Sqrt(s.R.x * s.R.x + s.R.z * s.R.z);
                    double lat = flat > 0.05 ? (dx * s.R.x + dz * s.R.z) / flat : 0, cl = DM.Clamp(lat, -s.WL * flat, s.WR * flat);
                    double px = dx - (flat > 0.05 ? s.R.x / flat * cl : 0), pz = dz - (flat > 0.05 ? s.R.z / flat * cl : 0), e = Math.Sqrt(px * px + pz * pz);
                    if (e < dist) dist = e;
                    if (e > 70 && !s.Ground) continue;
                    double ye = s.P.y + (flat > 0.05 ? s.R.y * cl / flat : 0);
                    if (s.Ground)
                    {
                        // meet the verge, then fall away: gently at first, like a hillside further out
                        double hi = ye - 0.95 + Math.Max(0, Math.Min(e, 22) - 4.6) * 0.62 + Math.Max(0, Math.Min(e, 60) - 22) * 0.62 * rib + Math.Max(0, e - 60) * (Spec.Rough > 0 ? 1.8 : 0.62) * rib, lo = ye - 0.95 - Math.Max(0, Math.Min(e, 26) - 3.6) * 0.42 - Math.Max(0, e - 26) * 0.95 * rib;
                        if (hi < top) top = hi; if (lo > floor) floor = lo;
                    }
                    else { double hi = ye - (s.Flight ? 9 : Spec.Clear) + Math.Max(0, e - 2.5) * Spec.Cutting; if (hi < top) top = hi; }
                }
                double h = Spec.Height(x, z, GuideAt(x, z), dist); if (floor > h) h = floor;
                // A soft minimum keeps the edge of a cutting from looking like a fold.
                if (top < 1e8) { double q = h - top; h = q > 3 ? top : q > -3 ? h - (q + 3) * (q + 3) / 12 : h; if (h > top) h = top; }
                l.H[j * nx + i] = (float)h; l.D[j * nx + i] = (float)dist;
            } });
            Relax(l);
            if (Spec.Quay != null) foreach (var q in Levels) { q.Land = new bool[q.NX * q.NZ]; if (q == l) for (int j = 0; j < nz - 1; j++) for (int i = 0; i < nx - 1; i++) q.Land[j * nx + i] = Spec.Quay(l.X0 + (i + 0.5) * l.Cell, l.Z0 + (j + 0.5) * l.Cell); }
            for (int k = 1; k < Levels.Count; k++)
            {
                Level o = Levels[k], f = Levels[k - 1]; o.H = new float[o.NX * o.NZ]; o.D = new float[o.NX * o.NZ];
                Rows.Run(o.NZ, j => { for (int i = 0; i < o.NX; i++)
                {
                    int q = j * o.NX + i; double x = o.X0 + i * o.Cell, z = o.Z0 + j * o.Cell;
                    if (i >= o.HI0 && i <= o.HI1 && j >= o.HJ0 && j <= o.HJ1) { int a = (i - o.HI0) * 2, b = (j - o.HJ0) * 2; o.H[q] = f.H[b * f.NX + a]; o.D[q] = f.D[b * f.NX + a]; continue; }
                    double ox = Math.Max(0, Math.Max(l.X0 - x, x - l.X1)), oz = Math.Max(0, Math.Max(l.Z0 - z, z - l.Z1)), dist = Reach + Math.Sqrt(ox * ox + oz * oz); o.D[q] = (float)dist; o.H[q] = (float)Spec.Height(x, z, GuideAt(x, z), dist);
                } });
                // Points on the rim of the finer grid that the coarser one lacks sit on the coarser edge, so no crack opens.
                for (int i = 1; i < f.NX; i += 2) { f.H[i] = (f.H[i - 1] + f.H[i + 1]) * 0.5f; int q = (f.NZ - 1) * f.NX + i; f.H[q] = (f.H[q - 1] + f.H[q + 1]) * 0.5f; }
                for (int j = 1; j < f.NZ; j += 2) { int q = j * f.NX; f.H[q] = (f.H[q - f.NX] + f.H[q + f.NX]) * 0.5f; q += f.NX - 1; f.H[q] = (f.H[q - f.NX] + f.H[q + f.NX]) * 0.5f; }
            }
        }

        /// <summary>
        /// Lowers whatever would be steeper than the grid can draw without teeth, in two sweeps. On rough land the limit itself varies,
        /// so that a cliff breaks up into ribs and gullies instead of becoming a plane.
        /// </summary>
        private void Relax(Level l)
        {
            int nx = l.NX, nz = l.NZ; float a = (float)(Steepest * l.Cell); var h = l.H; var lim = new float[nx * nz];
            Rows.Run(nz, j => { for (int i = 0; i < nx; i++) lim[j * nx + i] = Spec.Own != null && l.D[j * nx + i] < 100 ? 1e6f : Spec.Rough <= 0 ? a : a * (float)DM.Clamp(1 - Spec.Rough * (0.28 + 1.1 * Noise.Fbm((l.X0 + i * l.Cell) / 44, (l.Z0 + j * l.Cell) / 44, 3, 79)), 0.5, 1); });
            const float D = 1.4142f;
            for (int j = 0; j < nz; j++) for (int i = 0; i < nx; i++)
            {
                int q = j * nx + i; float v = h[q], c = lim[q]; if (i > 0) v = Math.Min(v, h[q - 1] + c);
                if (j > 0) { v = Math.Min(v, h[q - nx] + c); if (i > 0) v = Math.Min(v, h[q - nx - 1] + c * D); if (i < nx - 1) v = Math.Min(v, h[q - nx + 1] + c * D); }
                h[q] = v;
            }
            for (int j = nz - 1; j >= 0; j--) for (int i = nx - 1; i >= 0; i--)
            {
                int q = j * nx + i; float v = h[q], c = lim[q]; if (i < nx - 1) v = Math.Min(v, h[q + 1] + c);
                if (j < nz - 1) { v = Math.Min(v, h[q + nx] + c); if (i < nx - 1) v = Math.Min(v, h[q + nx + 1] + c * D); if (i > 0) v = Math.Min(v, h[q + nx - 1] + c * D); }
                h[q] = v;
            }
        }

        /// <summary>Height of the rendered surface, on the very triangle that is drawn.</summary>
        public double At(double x, double z)
        {
            Level l = Levels[Levels.Count - 1]; for (int k = 0; k < Levels.Count; k++) { var q = Levels[k]; if (x >= q.X0 && x <= q.X1 && z >= q.Z0 && z <= q.Z1) { l = q; break; } }
            double fx = DM.Clamp((x - l.X0) / l.Cell, 0, l.NX - 1.0001), fz = DM.Clamp((z - l.Z0) / l.Cell, 0, l.NZ - 1.0001); int i = (int)fx, j = (int)fz; double u = fx - i, v = fz - j; int n = j * l.NX + i; if (!l.Dry(i, j)) return Spec.Floor;
            double a = l.H[n], b = l.H[n + l.NX], c = l.H[n + l.NX + 1], d = l.H[n + 1]; if (Math.Abs(a - c) > Math.Abs(b - d)) return u + v <= 1 ? a + (b - a) * v + (d - a) * u : c + (b - c) * (1 - u) + (d - c) * (1 - v);
            return v >= u ? a + (b - a) * v + (c - b) * u : a + (d - a) * u + (c - d) * v;
        }

        public V3 NormalAt(double x, double z, double e = 3) { return new V3(At(x - e, z) - At(x + e, z), 2 * e, At(x, z - e) - At(x, z + e)).Normalized; }

        private V3 NormalOf(Level l, int i, int j)
        {
            if (i > 0 && j > 0 && i < l.NX - 1 && j < l.NZ - 1 && (l.Land != null || !(i >= l.HI0 && i <= l.HI1 && j >= l.HJ0 && j <= l.HJ1))) { int q = j * l.NX + i; return new V3(l.H[q - 1] - l.H[q + 1], 2 * l.Cell, l.H[q - l.NX] - l.H[q + l.NX]).Normalized; }
            // on a rim both grids must agree, so both measure with the finer cell
            double e = l != Levels[0] && i >= l.HI0 && i <= l.HI1 && j >= l.HJ0 && j <= l.HJ1 ? l.Cell * 0.5 : l.Cell; return NormalAt(l.X0 + i * l.Cell, l.Z0 + j * l.Cell, e);
        }

        /// <summary>Calls back for every stretch of shore between a land cell and open water: two ends, and the direction to the water.</summary>
        public void Shore(Action<V3, V3, V3> edge)
        {
            var l = Levels[0]; if (l.Land == null) return; int nx = l.NX;
            for (int j = 0; j < l.NZ - 1; j++) for (int i = 0; i < nx - 1; i++)
            {
                if (!l.Dry(i, j)) continue; double x = l.X0 + i * l.Cell, z = l.Z0 + j * l.Cell, c = l.Cell; int q = j * nx + i; V3 p0 = new V3(x, l.H[q], z), p1 = new V3(x, l.H[q + nx], z + c), p2 = new V3(x + c, l.H[q + nx + 1], z + c), p3 = new V3(x + c, l.H[q + 1], z);
                if (!l.Dry(i - 1, j)) edge(p1, p0, -V3.Right); if (!l.Dry(i + 1, j)) edge(p3, p2, V3.Right); if (!l.Dry(i, j - 1)) edge(p0, p3, -V3.Forward); if (!l.Dry(i, j + 1)) edge(p2, p1, V3.Forward);
            }
        }

        // ---------------------------------------------------------------- mesh

        public void Mesh(MeshSet set, CollisionMesh.Builder col)
        {
            const int B = 28; bool wet = !double.IsNaN(Water); var map = new int[(B + 1) * (B + 1)];
            foreach (var l in Levels) for (int bj = 0; bj < l.NZ - 1; bj += B) for (int bi = 0; bi < l.NX - 1; bi += B)
            {
                int nx = l.NX, ei = Math.Min(nx - 1, bi + B), ej = Math.Min(l.NZ - 1, bj + B); MeshPart m = null; bool solid = l == Levels[0] && col != null && Spec.Collide;
                for (int k = 0; k < map.Length; k++) map[k] = -1;
                for (int j = bj; j < ej; j++) for (int i = bi; i < ei; i++)
                {
                    if (l.Hole(i, j) || !l.Dry(i, j)) continue; int q = j * nx + i; float a = l.H[q], b = l.H[q + nx], c = l.H[q + nx + 1], d = l.H[q + 1], hi = Math.Max(Math.Max(a, b), Math.Max(c, d)); if (wet && hi < Water - 9 || hi < Spec.Hidden) continue; if (Spec.Skip != null && Spec.Skip(l.X0 + (i + 0.5) * l.Cell, l.Z0 + (j + 0.5) * l.Cell)) continue;
                    if (m == null) { set.At(new V3(l.X0 + (bi + ei) * 0.5 * l.Cell, 0, l.Z0 + (bj + ej) * 0.5 * l.Cell)); m = set.Fresh(Spec.Material); }
                    int q0 = Vert(l, m, map, B, bi, bj, i, j), q1 = Vert(l, m, map, B, bi, bj, i, j + 1), q2 = Vert(l, m, map, B, bi, bj, i + 1, j + 1), q3 = Vert(l, m, map, B, bi, bj, i + 1, j); bool flip = Math.Abs(a - c) > Math.Abs(b - d); // cut each cell along its flatter diagonal
                    if (flip) { MeshSet.T(m, q0, q1, q3); MeshSet.T(m, q1, q2, q3); } else { MeshSet.T(m, q0, q1, q2); MeshSet.T(m, q0, q2, q3); }
                    if (!solid || wet && hi < Water - 1) continue; float near = Math.Min(Math.Min(l.D[q], l.D[q + nx]), Math.Min(l.D[q + nx + 1], l.D[q + 1])); if (near >= Spec.Solid) continue;
                    double x0 = l.X0 + i * l.Cell, z0 = l.Z0 + j * l.Cell; V3 p0 = new V3(x0, a, z0), p1 = new V3(x0, b, z0 + l.Cell), p2 = new V3(x0 + l.Cell, c, z0 + l.Cell), p3 = new V3(x0 + l.Cell, d, z0);
                    V3 n0 = NormalOf(l, i, j), n1 = NormalOf(l, i, j + 1), n2 = NormalOf(l, i + 1, j + 1), n3 = NormalOf(l, i + 1, j); if (flip) { col.Tri(p0, p1, p3, n0, n1, n3, Surf.Wild); col.Tri(p1, p2, p3, n1, n2, n3, Surf.Wild); } else { col.Tri(p0, p1, p2, n0, n1, n2, Surf.Wild); col.Tri(p0, p2, p3, n0, n2, n3, Surf.Wild); }
                }
            }
            if (wet) WaterMesh(set);
        }

        private int Vert(Level l, MeshPart m, int[] map, int B, int bi, int bj, int i, int j)
        {
            int k = (j - bj) * (B + 1) + i - bi; if (map[k] >= 0) return map[k];
            double x = l.X0 + i * l.Cell, z = l.Z0 + j * l.Cell, h = l.H[j * l.NX + i]; V3 n = NormalOf(l, i, j);
            F4 w = Spec.Paint != null ? Spec.Paint(x, z, h, 1 - n.y, l.D[j * l.NX + i]) : new F4(0, 0, 0, 0);
            if (Spec.Soft > 0) w.w = Spec.Verge(w, l.D[j * l.NX + i]);
            return map[k] = MeshSet.V(m, new V3(x, h, z), n, new V3(1, 0, 0), -1f, x, z, new F4((float)(double.IsNaN(Water) ? 50 : h - Water), Spec.Rings != null ? (float)Spec.Rings(x, z) : 0, 0, 0), C32.From(w.x, w.y, w.z, w.w));
        }

        /// <summary>Water surface. aux.x carries the depth, from which the shader makes colour, transparency and surf.</summary>
        private void WaterMesh(MeshSet set)
        {
            const int B = 56; var map = new int[(B + 1) * (B + 1)];
            foreach (var l in Levels) for (int bj = 0; bj < l.NZ - 1; bj += B) for (int bi = 0; bi < l.NX - 1; bi += B)
            {
                int S = l == Levels[0] ? 2 : 1, nx = l.NX; MeshPart m = null; for (int k = 0; k < map.Length; k++) map[k] = -1;
                for (int j = bj; j < bj + B && j < l.NZ - 1; j += S) for (int i = bi; i < bi + B && i < nx - 1; i += S)
                {
                    if (l.Hole(i, j)) continue; int i2 = Math.Min(nx - 1, i + S), j2 = Math.Min(l.NZ - 1, j + S); float low = 1e9f; if (l.Land != null) { bool dry = true; for (int b = j; b < j2; b++) for (int a = i; a < i2; a++) dry &= l.Land[b * nx + a]; if (dry) continue; low = -9; } else for (int b = j; b <= j2; b++) for (int a = i; a <= i2; a++) low = Math.Min(low, l.H[b * nx + a]);
                    if (low > Water + 0.4) continue; if (Spec.Own == null && Spec.Skip != null && Spec.Skip(l.X0 + (i + i2) * 0.5 * l.Cell, l.Z0 + (j + j2) * 0.5 * l.Cell)) continue;
                    if (m == null) { set.At(new V3(l.X0 + (bi + Math.Min(nx - 1, bi + B)) * 0.5 * l.Cell, 0, l.Z0 + (bj + Math.Min(l.NZ - 1, bj + B)) * 0.5 * l.Cell)); m = set.Fresh(Mat.Water); }
                    int W(int a, int b)
                    {
                        int k = (b - bj) * (B + 1) + a - bi; if (map[k] >= 0) return map[k];
                        return map[k] = MeshSet.V(m, new V3(l.X0 + a * l.Cell, Water, l.Z0 + b * l.Cell), V3.Up, new V3(1, 0, 0), -1f, l.X0 + a * l.Cell, l.Z0 + b * l.Cell, new F4((float)(l.Land != null ? 12 : Water - l.H[b * nx + a]), 0, 0, 0), MeshSet.White);
                    }
                    int q0 = W(i, j), q1 = W(i, j2), q2 = W(i2, j2), q3 = W(i2, j); MeshSet.T(m, q0, q1, q2); MeshSet.T(m, q0, q2, q3);
                }
            }
        }
    }
}
