using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    /// <summary>
    /// The ground was more than half of all that is drawn, because it goes into every shadow map, and most of it cannot shade anything:
    /// light that enters level ground never comes out again. This class follows the light down through every triangle of land and road.
    /// Those behind which it comes out again, over the edge of a terrace, behind a ridge or above a road that runs below, are joined to a
    /// few meshes that are only drawn into the shadow maps. All others are only seen.
    /// </summary>
    public static class GroundShade
    {
        /// <summary>Metres between two points of the height map, blocks of it that are skipped at once, size of the joined meshes.</summary>
        private const double Finest = 2, Tile = 128; private const int Block = 16, Few = 4, Most = 1600000;
        /// <summary>
        /// Beyond this distance from a road no shadows are drawn. Light that stays in the ground for longer than Reach metres counts as gone:
        /// a mountain does not darken the whole valley behind it.
        /// </summary>
        private const double Margin = 240, Reach = 450;
        /// <summary>Steps lower than this throw no shadow that anybody could see.</summary>
        private const double Slack = 0.06;

        public static void Split(List<PackedMesh> meshes, Theme theme)
        {
            var ground = new List<PackedMesh>(); double x0 = 1e9, z0 = 1e9, x1 = -1e9, z1 = -1e9;
            foreach (var m in meshes)
            {
                var d = theme.Material(m.Material); if (m.Detail || !d.CastShadows || d.Transparent) continue;
                bool road = d.Shader == "Overcrest/Road"; if (!road && d.Shader != "Overcrest/Terrain") continue; ground.Add(m);
                if (road) { x0 = Math.Min(x0, m.Min.x); z0 = Math.Min(z0, m.Min.z); x1 = Math.Max(x1, m.Max.x); z1 = Math.Max(z1, m.Max.z); }
            }
            if (ground.Count == 0 || x1 < x0) return;
            var map = new Lows(x0 - Margin, z0 - Margin, x1 + Margin, z1 + Margin); map.Add(ground, true);
            map.Peaks(); var known = new HashSet<PackedMesh>(ground); var others = new List<PackedMesh>(); foreach (var m in meshes) if (!known.Contains(m) && map.Reaches(m)) others.Add(m); map.Add(others, false); map.Finish(theme.Env.SunDir);

            var chosen = new List<int>[ground.Count]; Rows.Run(ground.Count, k => chosen[k] = map.Choose(ground[k]));
            var tiles = new Dictionary<long, Tiled>(); var order = new List<Tiled>();
            for (int k = 0; k < ground.Count; k++)
            {
                var m = ground[k]; var c = chosen[k]; if (c.Count * 3 == m.Indices.Length) continue; m.Shade = Shade.None; if (c.Count == 0) continue;
                var place = new int[m.Vertices.Length]; var owner = new Tiled[m.Vertices.Length];
                foreach (int t in c)
                {
                    F3 a = m.Vertices[m.Indices[t]].Position; long key = ((long)Math.Floor(a.x / Tile) << 32) ^ ((long)Math.Floor(a.z / Tile) & 0xffffffffL);
                    if (!tiles.TryGetValue(key, out var tile) || tile.Vertices.Count > 65000) { tiles[key] = tile = new Tiled { Material = m.Material }; order.Add(tile); }
                    for (int j = 0; j < 3; j++)
                    {
                        int v = m.Indices[t + j]; if (owner[v] != tile) { owner[v] = tile; place[v] = tile.Vertices.Count; tile.Vertices.Add(m.Vertices[v]); }
                        tile.Indices.Add((ushort)place[v]);
                    }
                }
            }
            foreach (var t in order) meshes.Add(t.Pack());
        }

        private sealed class Tiled
        {
            public Mat Material; public readonly List<PackedVertex> Vertices = new List<PackedVertex>(); public readonly List<ushort> Indices = new List<ushort>();
            public PackedMesh Pack()
            {
                var m = new PackedMesh { Material = Material, Shade = Shade.Only, Vertices = Vertices.ToArray(), Indices = Indices.ToArray(), Min = new F3(1e9f, 1e9f, 1e9f), Max = new F3(-1e9f, -1e9f, -1e9f) };
                foreach (var v in m.Vertices) { F3 p = v.Position; m.Min = new F3(Math.Min(m.Min.x, p.x), Math.Min(m.Min.y, p.y), Math.Min(m.Min.z, p.z)); m.Max = new F3(Math.Max(m.Max.x, p.x), Math.Max(m.Max.y, p.y), Math.Max(m.Max.z, p.z)); }
                return m;
            }
        }

        /// <summary>The lowest ground at every place that light can fall on. Where there is none, over water and clouds, no shadow can be seen either.</summary>
        private sealed class Lows
        {
            private readonly float[] _y; private float[] _block, _small; private int _sx; private readonly int _nx, _nz, _bx, _bz; private readonly double _x0, _z0, _cell, _inv; private double _dx, _dz, _drop, _bottom; private V3 _sun;

            public Lows(double x0, double z0, double x1, double z1)
            {
                _x0 = x0; _z0 = z0; _cell = Math.Max(Finest, Math.Sqrt((x1 - x0) * (z1 - z0) / Most)); _inv = 1 / _cell; _nx = (int)((x1 - x0) * _inv) + 2; _nz = (int)((z1 - z0) * _inv) + 2;
                _bx = (_nx + Block - 1) / Block; _bz = (_nz + Block - 1) / Block; _y = new float[_nx * _nz]; for (int i = 0; i < _y.Length; i++) _y[i] = float.PositiveInfinity;
            }

            /// <summary>Enters all surfaces of some meshes that face up. Of the ground every triangle, of other things those that lie lower than it.</summary>
            public void Add(List<PackedMesh> meshes, bool all)
            {
                const int Band = 48; Rows.Run((_nz + Band - 1) / Band, k =>
                {
                    int from = k * Band, to = Math.Min(_nz, from + Band) - 1; double z0 = _z0 + (from - 1) * _cell, z1 = _z0 + (to + 1) * _cell;
                    foreach (var m in meshes) if (m.Max.z >= z0 && m.Min.z <= z1) Add(m, all, from, to);
                });
            }
            private void Add(PackedMesh m, bool all, int from, int to)
            {
                for (int t = 0; t < m.Indices.Length; t += 3)
                {
                    ref PackedVertex p = ref m.Vertices[m.Indices[t]], q = ref m.Vertices[m.Indices[t + 1]], r = ref m.Vertices[m.Indices[t + 2]]; if (p.NormalY + q.NormalY + r.NormalY <= 600) continue;
                    double ax = (p.Position.x - _x0) * _inv, az = (p.Position.z - _z0) * _inv, bx = (q.Position.x - _x0) * _inv, bz = (q.Position.z - _z0) * _inv, cx = (r.Position.x - _x0) * _inv, cz = (r.Position.z - _z0) * _inv;
                    double area = (bx - ax) * (cz - az) - (bz - az) * (cx - ax); if (Math.Abs(area) < 1e-9) continue; double inv = 1 / area, ay = p.Position.y, by = q.Position.y, cy = r.Position.y;
                    int i0 = Math.Max(0, (int)Math.Ceiling(Math.Min(ax, Math.Min(bx, cx)) - 1e-3)), i1 = Math.Min(_nx - 1, (int)Math.Floor(Math.Max(ax, Math.Max(bx, cx)) + 1e-3));
                    int j0 = Math.Max(from, (int)Math.Ceiling(Math.Min(az, Math.Min(bz, cz)) - 1e-3)), j1 = Math.Min(to, (int)Math.Floor(Math.Max(az, Math.Max(bz, cz)) + 1e-3));
                    for (int j = j0; j <= j1; j++) for (int i = i0; i <= i1; i++)
                    {
                        double v = ((i - ax) * (cz - az) - (j - az) * (cx - ax)) * inv, w = ((bx - ax) * (j - az) - (bz - az) * (i - ax)) * inv; if (v < -1e-3 || w < -1e-3 || v + w > 1.001) continue;
                        float y = (float)(ay + (by - ay) * v + (cy - ay) * w); ref float low = ref _y[j * _nx + i]; if (all ? y < low : y < low - 0.3f && low < float.PositiveInfinity) low = y;
                    }
                }
            }

            /// <summary>The highest ground of every block, to find out which other things can reach below it.</summary>
            public void Peaks() { _block = new float[_bx * _bz]; for (int i = 0; i < _block.Length; i++) _block[i] = float.NegativeInfinity; for (int j = 0; j < _nz; j++) for (int i = 0; i < _nx; i++) { float y = _y[j * _nx + i]; ref float b = ref _block[j / Block * _bx + i / Block]; if (y < float.PositiveInfinity && y > b) b = y; } }
            public bool Reaches(PackedMesh m)
            {
                int i0 = At(m.Min.x - _x0, _bx), i1 = At(m.Max.x - _x0, _bx), j0 = At(m.Min.z - _z0, _bz), j1 = At(m.Max.z - _z0, _bz);
                for (int j = j0; j <= j1; j++) for (int i = i0; i <= i1; i++) if (_block[j * _bx + i] > m.Min.y + 0.3f) return true; return false;
            }
            private int At(double d, int n) { return Math.Max(0, Math.Min(n - 1, (int)Math.Floor(d * _inv / Block))); }

            public void Finish(V3 sun)
            {
                double flat = Math.Max(1e-3, Math.Sqrt(sun.x * sun.x + sun.z * sun.z)); _sun = sun; _dx = -sun.x / flat; _dz = -sun.z / flat; _drop = Math.Max(0.02, sun.y / flat);
                _block = Lowest(Block, out _); _small = Lowest(Few, out _sx); _bottom = 1e9; foreach (float y in _y) if (y < _bottom) _bottom = y;
            }

            /// <summary>The lowest ground of every block of so many cells and its eight neighbours: light that is deeper stays below ground for a whole block.</summary>
            private float[] Lowest(int size, out int bx)
            {
                int nx = bx = (_nx + size - 1) / size, nz = (_nz + size - 1) / size; var low = new float[nx * nz]; var all = new float[nx * nz];
                Rows.Run(nz, b => { for (int i = 0; i < nx; i++) low[b * nx + i] = float.PositiveInfinity; for (int j = b * size; j < Math.Min(_nz, b * size + size); j++) for (int i = 0; i < _nx; i++) { float y = _y[j * _nx + i]; ref float l = ref low[b * nx + i / size]; if (float.IsPositiveInfinity(y)) l = float.NegativeInfinity; else if (y < l) l = y; } });
                Rows.Run(nz, j => { for (int i = 0; i < nx; i++) { float b = float.PositiveInfinity; for (int v = Math.Max(0, j - 1); v <= Math.Min(nz - 1, j + 1); v++) for (int u = Math.Max(0, i - 1); u <= Math.Min(nx - 1, i + 1); u++) b = Math.Min(b, low[v * nx + u]); all[j * nx + i] = b; } });
                return all;
            }

            /// <summary>First index of every triangle that faces the sun and behind which its light comes out of the ground again.</summary>
            public List<int> Choose(PackedMesh m)
            {
                var result = new List<int>(); var known = new byte[m.Vertices.Length];
                for (int t = 0; t < m.Indices.Length; t += 3)
                {
                    int ia = m.Indices[t], ib = m.Indices[t + 1], ic = m.Indices[t + 2]; F3 a = m.Vertices[ia].Position, b = m.Vertices[ib].Position, c = m.Vertices[ic].Position;
                    var e = new V3(b.x - a.x, b.y - a.y, b.z - a.z); var f = new V3(c.x - a.x, c.y - a.y, c.z - a.z); V3 n = V3.Cross(e, f);
                    double side = n.x * ((double)m.Vertices[ia].NormalX + m.Vertices[ib].NormalX + m.Vertices[ic].NormalX) + n.y * ((double)m.Vertices[ia].NormalY + m.Vertices[ib].NormalY + m.Vertices[ic].NormalY) + n.z * ((double)m.Vertices[ia].NormalZ + m.Vertices[ib].NormalZ + m.Vertices[ic].NormalZ);
                    double face = V3.Dot(n, _sun) * (side < 0 ? -1 : 1); if (face <= 0) continue; // a shadow map leaves them out by itself
                    if (Known(known, ia, a) || Known(known, ib, b) || Known(known, ic, c) || Inside(a, e, f)) result.Add(t);
                }
                return result;
            }
            private bool Known(byte[] known, int i, in F3 p) { if (known[i] == 0) known[i] = (byte)(Shades(p.x, p.y, p.z) ? 2 : 1); return known[i] == 2; }
            private bool Inside(in F3 a, in V3 e, in V3 f)
            {
                double longest = Math.Max((e - f).LengthSq, Math.Max(e.LengthSq, f.LengthSq)); if (longest < 10) return false; int n = Math.Max(2, Math.Min(14, (int)Math.Ceiling(Math.Sqrt(longest) / (2 * _cell))));
                for (int i = 0; i <= n; i++) for (int j = 0; i + j <= n; j++)
                {
                    if (i == 0 && j == 0 || i == n || j == n) continue; double u = i / (double)n, v = j / (double)n;
                    if (Shades(a.x + e.x * u + f.x * v, a.y + e.y * u + f.y * v, a.z + e.z * u + f.z * v)) return true;
                }
                return false;
            }

            private bool Shades(double x, double y, double z)
            {
                // From outside straight to the edge of the map.
                double t = Math.Max(0.4, Math.Max(Enter(x - _x0, _dx, _nx), Enter(z - _z0, _dz, _nz)));
                while (t < Reach)
                {
                    double h = y - t * _drop, u = (x + _dx * t - _x0) * _inv, v = (z + _dz * t - _z0) * _inv; if (h < _bottom || u < 0 || v < 0 || u >= _nx - 1 || v >= _nz - 1) return false;
                    int i = (int)u, j = (int)v; if (h < _block[j / Block * _bx + i / Block]) { t += Block * _cell; continue; }
                    if (t >= 2 && h < _small[j / Few * _sx + i / Few]) { t += Few * _cell; continue; }
                    int k = j * _nx + i; u -= i; v -= j; double low = (_y[k] * (1 - u) + _y[k + 1] * u) * (1 - v) + (_y[k + _nx] * (1 - u) + _y[k + _nx + 1] * u) * v; if (!(h <= low + Slack)) return true;
                    t += t < 2 ? 0.8 : _cell;
                }
                return false;
            }
            private double Enter(double at, double step, int n) { double far = (n - 1) * _cell; if (at < 0) return step > 1e-9 ? (0.01 - at) / step : 1e9; return at >= far ? step < -1e-9 ? (at - far + 0.01) / -step : 1e9 : 0; }
        }
    }
}
