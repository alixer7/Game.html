using System.Collections.Generic;
using Unity.Collections;
using Unity.Mathematics;

namespace Attrition.Simulation
{
    public struct StairsLink { public int2 Bottom; public int2 Top; }
    public struct LadderLink { public int2 Bottom; public int2 Top; }

    /// <summary>Result of rasterising a blueprint: the simulation map plus placement data for the visual builder.</summary>
    public sealed class RasterizedMap
    {
        public MapBlueprint Blueprint;
        public TacticalMap Map;
        public readonly List<LadderLink> Ladders = new List<LadderLink>();
        public readonly List<StairsLink> Stairs = new List<StairsLink>();
        public readonly List<float3> Trees = new List<float3>();
        public readonly List<float> BuildingBaseHeights = new List<float>();

        public void Dispose() => Map.Dispose();
    }

    /// <summary>Converts a <see cref="MapBlueprint"/> into the 1 m multi-span <see cref="TacticalMap"/>. Load-time only.</summary>
    public static class MapRasterizer
    {
        const float Clearance = TacticalMap.StandClearance;

        public static RasterizedMap Rasterize(MapBlueprint bp, Allocator allocator)
        {
            var r = new RasterizedMap { Blueprint = bp, Map = new TacticalMap(bp.Width, bp.Depth, allocator) };
            var cells = r.Map.Cells;
            int W = bp.Width, D = bp.Depth;

            // ---------------------------------------------------------------- terrain heights
            var ground = new float[W * D];
            for (int z = 0; z < D; z++)
                for (int x = 0; x < W; x++)
                {
                    float2 p = new float2(x + 0.5f, z + 0.5f);
                    float h = bp.BaseHeight;
                    foreach (var hill in bp.Hills)
                    {
                        float2 q = (p - hill.Center) / hill.Radius;
                        float d2 = math.dot(q, q);
                        if (d2 > 9f) continue;
                        h += hill.Height * math.exp(-2f * math.pow(d2, hill.Sharpness));
                    }
                    ground[z * W + x] = h;
                }
            foreach (var f in bp.Flatten)
            {
                if (f.Blend < 0f) continue;
                ApplyFlatten(ground, W, D, f);
            }

            var mat = new SurfaceMaterial[W * D];
            var flags = new ushort[W * D];
            for (int i = 0; i < mat.Length; i++) mat[i] = SurfaceMaterial.Earth;

            // town ground is paved
            if (bp.Flatten.Count > 0)
                FillRect(bp.Flatten[0].Min, bp.Flatten[0].Max, W, D, (i) => mat[i] = SurfaceMaterial.Concrete);

            foreach (var w in bp.Water)
            {
                if (w.Max.x <= w.Min.x) continue;
                FillRect(w.Min, w.Max, W, D, (i) => { ground[i] -= w.BankDrop; flags[i] |= CellFlags.Water; mat[i] = SurfaceMaterial.Water; });
            }
            foreach (var f in bp.Flatten)
            {
                if (f.Blend >= 0f) continue; // hard overrides (bridges)
                FillRect(f.Min, f.Max, W, D, (i) => { ground[i] = f.Height; flags[i] = (ushort)((flags[i] & ~CellFlags.Water) | CellFlags.Road); mat[i] = SurfaceMaterial.Concrete; });
            }

            // ---------------------------------------------------------------- write ground
            for (int i = 0; i < cells.Length; i++)
            {
                var c = default(MapCell);
                c.Ground = ToCm(ground[i]);
                c.Flags = flags[i];
                c.GroundMaterial = mat[i];
                cells[i] = c;
            }

            foreach (var road in bp.Roads)
                StampSegment(r.Map, road.A, road.B, road.Width * 0.5f, false, (ref MapCell c) =>
                {
                    if ((c.Flags & CellFlags.Water) != 0) return;
                    c.Flags |= CellFlags.Road; c.VegDensity = 0; c.VegTop = 0;
                });

            foreach (var f in bp.Fields)
                FillRect(f.Min, f.Max, W, D, (i) =>
                {
                    var c = cells[i];
                    if ((c.Flags & (CellFlags.Road | CellFlags.Water)) != 0) return;
                    c.VegDensity = ToByte(f.Density); c.VegTop = (byte)math.clamp(f.Height * 10f, 0, 255);
                    cells[i] = c;
                });

            foreach (var forest in bp.Forests) StampForest(r, forest);

            foreach (var h in bp.Hedges)
                StampSegment(r.Map, h.A, h.B, h.Width * 0.5f, h.Mirrored, (ref MapCell c) =>
                {
                    if ((c.Flags & CellFlags.Water) != 0) return;
                    c.VegDensity = ToByte(h.Density); c.VegTop = (byte)math.clamp(h.Height * 10f, 0, 255);
                    c.Flags |= CellFlags.Rough;
                });

            foreach (var w in bp.Walls)
            {
                float half = math.max(w.Thickness * 0.5f, 0.01f);
                var wall = w;
                StampSegment(r.Map, w.A, w.B, half, w.Mirrored, (ref MapCell c) =>
                {
                    float g = c.Ground * TacticalMap.HeightScale;
                    AddSolid(ref c, g, g + wall.Height, wall.Material);
                    if (wall.Climbable) c.Flags |= CellFlags.Climbable;
                    c.VegDensity = 0;
                });
            }

            foreach (var rock in bp.Rocks)
            {
                int x0 = (int)math.floor(rock.Center.x - rock.Radius), x1 = (int)math.ceil(rock.Center.x + rock.Radius);
                int z0 = (int)math.floor(rock.Center.y - rock.Radius), z1 = (int)math.ceil(rock.Center.y + rock.Radius);
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                    {
                        if (!r.Map.InBounds(x, z)) continue;
                        float d = math.distance(new float2(x + 0.5f, z + 0.5f), rock.Center);
                        if (d >= rock.Radius) continue;
                        float h = rock.Height * math.sqrt(1f - (d / rock.Radius) * (d / rock.Radius));
                        if (h < 0.35f) { var c0 = cells[r.Map.Index(x, z)]; c0.Flags |= CellFlags.Rough; c0.GroundMaterial = SurfaceMaterial.Rock; cells[r.Map.Index(x, z)] = c0; continue; }
                        int i = r.Map.Index(x, z);
                        var c = cells[i];
                        float g = c.Ground * TacticalMap.HeightScale;
                        AddSolid(ref c, g, g + h, SurfaceMaterial.Rock);
                        if (rock.Height <= 2.3f) c.Flags |= CellFlags.Climbable;
                        c.VegDensity = 0;
                        cells[i] = c;
                    }
            }

            foreach (var b in bp.Boxes) StampBox(r.Map, b);
            foreach (var b in bp.Buildings) StampBuilding(r, b);

            foreach (var l in bp.Ladders)
            {
                var ll = new LadderLink { Bottom = r.Map.CellOf(l.Bottom), Top = r.Map.CellOf(l.Top) };
                MarkFlag(r.Map, ll.Bottom, CellFlags.Ladder);
                MarkFlag(r.Map, ll.Top, CellFlags.Ladder);
                r.Ladders.Add(ll);
            }

            foreach (var s in bp.SpawnZones)
                FillRect(s.Min, s.Max, W, D, (i) => { var c = cells[i]; c.Flags |= CellFlags.Base; cells[i] = c; });

            DeriveFlags(r.Map);
            return r;
        }

        /// <summary>Derives walkability / vaultability flags from geometry (also used after runtime edits).</summary>
        public static void DeriveFlags(TacticalMap map)
        {
            var cells = map.Cells;
            const int border = 2;
            for (int z = 0; z < map.Depth; z++)
                for (int x = 0; x < map.Width; x++)
                {
                    int i = map.Index(x, z);
                    var c = cells[i];
                    c.Flags = (ushort)(c.Flags & ~(CellFlags.Walk0 | CellFlags.Walk1 | CellFlags.Vaultable));
                    bool inside = x >= border && z >= border && x < map.Width - border && z < map.Depth - border;
                    float g = c.Ground * TacticalMap.HeightScale;
                    bool walk0 = inside && (c.Flags & CellFlags.DeepWater) == 0
                                 && !Overlaps(c, g + 0.05f, g + Clearance);
                    if (walk0) c.Flags |= CellFlags.Walk0;
                    if (inside && (c.Flags & CellFlags.Platform) != 0 && c.HasSpan0)
                    {
                        float h1 = c.S0Hi * TacticalMap.HeightScale;
                        bool clear = !c.HasSpan1 || (c.S1Lo * TacticalMap.HeightScale - h1) >= Clearance;
                        if (clear && h1 >= g + 1.0f) c.Flags |= CellFlags.Walk1;
                    }
                    if (!walk0 && c.HasSpan0 && !c.HasSpan1 && (c.Flags & CellFlags.Platform) == 0)
                    {
                        float lo = c.S0Lo * TacticalMap.HeightScale, hi = c.S0Hi * TacticalMap.HeightScale;
                        if (lo <= g + 0.1f && hi - g >= 0.3f && hi - g <= 1.3f) c.Flags |= CellFlags.Vaultable;
                    }
                    cells[i] = c;
                }
        }

        // ================================================================== helpers
        static bool Overlaps(in MapCell c, float lo, float hi)
        {
            if (c.HasSpan0 && c.S0Lo * TacticalMap.HeightScale < hi && c.S0Hi * TacticalMap.HeightScale > lo) return true;
            if (c.HasSpan1 && c.S1Lo * TacticalMap.HeightScale < hi && c.S1Hi * TacticalMap.HeightScale > lo) return true;
            return false;
        }

        static ushort ToCm(float h) => (ushort)math.clamp(math.round(h * 100f), 0f, 65535f);
        static byte ToByte(float v01) => (byte)math.clamp(math.round(v01 * 255f), 0f, 255f);

        static void MarkFlag(TacticalMap map, int2 cell, ushort flag)
        {
            if (!map.InBounds(cell.x, cell.y)) return;
            int i = map.Index(cell.x, cell.y);
            var c = map.Cells[i]; c.Flags |= flag; map.Cells[i] = c;
        }

        /// <summary>Merges a solid interval into the (max two) spans of a column.</summary>
        public static void AddSolid(ref MapCell c, float lo, float hi, SurfaceMaterial m)
        {
            ushort l = ToCm(lo), h = ToCm(hi);
            if (h <= l) return;
            c.Material = StrongerMaterial(c.Material, m);
            if (!c.HasSpan0) { c.S0Lo = l; c.S0Hi = h; return; }
            // merge with span0 if touching
            if (l <= c.S0Hi + 5 && h + 5 >= c.S0Lo) { c.S0Lo = (ushort)math.min(c.S0Lo, l); c.S0Hi = (ushort)math.max(c.S0Hi, h); MergeSpans(ref c); return; }
            if (!c.HasSpan1)
            {
                if (l > c.S0Hi) { c.S1Lo = l; c.S1Hi = h; }
                else { c.S1Lo = c.S0Lo; c.S1Hi = c.S0Hi; c.S0Lo = l; c.S0Hi = h; }
                MergeSpans(ref c);
                return;
            }
            if (l <= c.S1Hi + 5 && h + 5 >= c.S1Lo) { c.S1Lo = (ushort)math.min(c.S1Lo, l); c.S1Hi = (ushort)math.max(c.S1Hi, h); MergeSpans(ref c); return; }
            // a third disjoint interval: merge into the nearer span (conservative = more solid)
            int d0 = math.min(math.abs(l - c.S0Hi), math.abs(c.S0Lo - h));
            int d1 = math.min(math.abs(l - c.S1Hi), math.abs(c.S1Lo - h));
            if (d0 <= d1) { c.S0Lo = (ushort)math.min(c.S0Lo, l); c.S0Hi = (ushort)math.max(c.S0Hi, h); }
            else { c.S1Lo = (ushort)math.min(c.S1Lo, l); c.S1Hi = (ushort)math.max(c.S1Hi, h); }
            MergeSpans(ref c);
        }

        static void MergeSpans(ref MapCell c)
        {
            if (c.HasSpan0 && c.HasSpan1 && c.S1Lo <= c.S0Hi + 5)
            {
                c.S0Lo = (ushort)math.min(c.S0Lo, c.S1Lo);
                c.S0Hi = (ushort)math.max(c.S0Hi, c.S1Hi);
                c.S1Lo = c.S1Hi = 0;
            }
        }

        static SurfaceMaterial StrongerMaterial(SurfaceMaterial a, SurfaceMaterial b)
        {
            if (a == SurfaceMaterial.None) return b;
            return TacticalMap.MaterialResistance(b) > TacticalMap.MaterialResistance(a) ? b : a;
        }

        static void ApplyFlatten(float[] ground, int W, int D, FlattenDef f)
        {
            float blend = math.max(f.Blend, 0.001f);
            int x0 = math.max(0, (int)(f.Min.x - blend)), x1 = math.min(W - 1, (int)(f.Max.x + blend));
            int z0 = math.max(0, (int)(f.Min.y - blend)), z1 = math.min(D - 1, (int)(f.Max.y + blend));
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    float2 p = new float2(x + 0.5f, z + 0.5f);
                    float dx = math.max(math.max(f.Min.x - p.x, p.x - f.Max.x), 0f);
                    float dz = math.max(math.max(f.Min.y - p.y, p.y - f.Max.y), 0f);
                    float d = math.sqrt(dx * dx + dz * dz);
                    float w = 1f - math.smoothstep(0f, blend, d);
                    int i = z * W + x;
                    ground[i] = math.lerp(ground[i], f.Height, w);
                }
        }

        delegate void CellAction(int index);
        delegate void CellRefAction(ref MapCell c);

        static void FillRect(float2 min, float2 max, int W, int D, CellAction action)
        {
            int x0 = math.max(0, (int)math.floor(min.x)), x1 = math.min(W - 1, (int)math.ceil(max.x) - 1);
            int z0 = math.max(0, (int)math.floor(min.y)), z1 = math.min(D - 1, (int)math.ceil(max.y) - 1);
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                    action(z * W + x);
        }

        /// <summary>Marks every cell whose centre lies within `halfWidth` of the segment; thin lines use a sampled walk.</summary>
        static void StampSegment(TacticalMap map, float2 a, float2 b, float halfWidth, bool mirrored, CellRefAction action)
        {
            var visited = new HashSet<int>();
            if (halfWidth <= 0.55f)
            {
                float len = math.distance(a, b);
                int steps = (int)math.ceil(len / 0.25f) + 1;
                for (int s = 0; s <= steps; s++)
                {
                    // the sampling bias is flipped for mirrored copies so integer-aligned lines land on mirrored cells
                    float bias = mirrored ? -0.01f : 0.01f;
                    float2 p = math.lerp(a, b, steps == 0 ? 0f : (float)s / steps) + new float2(bias, bias);
                    int2 c = map.CellOf(p);
                    if (!map.InBounds(c.x, c.y)) continue;
                    int i = map.Index(c.x, c.y);
                    if (!visited.Add(i)) continue;
                    var cell = map.Cells[i]; action(ref cell); map.Cells[i] = cell;
                }
                return;
            }
            int x0 = (int)math.floor(math.min(a.x, b.x) - halfWidth), x1 = (int)math.ceil(math.max(a.x, b.x) + halfWidth);
            int z0 = (int)math.floor(math.min(a.y, b.y) - halfWidth), z1 = (int)math.ceil(math.max(a.y, b.y) + halfWidth);
            float2 ab = b - a; float len2 = math.max(math.dot(ab, ab), 1e-6f);
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    if (!map.InBounds(x, z)) continue;
                    float2 p = new float2(x + 0.5f, z + 0.5f);
                    float t = math.saturate(math.dot(p - a, ab) / len2);
                    if (math.distance(p, a + ab * t) > halfWidth) continue;
                    int i = map.Index(x, z);
                    var cell = map.Cells[i]; action(ref cell); map.Cells[i] = cell;
                }
        }

        static void StampBox(TacticalMap map, BoxDef b)
        {
            int x0 = (int)math.floor(b.Min.x), x1 = (int)math.ceil(b.Max.x) - 1;
            int z0 = (int)math.floor(b.Min.y), z1 = (int)math.ceil(b.Max.y) - 1;
            float baseH = float.MaxValue;
            for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
                    if (map.InBounds(x, z)) baseH = math.min(baseH, map.Ground(map.Index(x, z)));
            if (baseH == float.MaxValue) return;
            float top = baseH + b.BaseOffset + b.Height;
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    if (!map.InBounds(x, z)) continue;
                    int i = map.Index(x, z);
                    var c = map.Cells[i];
                    float g = c.Ground * TacticalMap.HeightScale;
                    if (b.SlabOnly) AddSolid(ref c, top - 0.3f, top, b.Material);
                    else AddSolid(ref c, g, top, b.Material);
                    if (b.WalkableTop) c.Flags |= CellFlags.Platform;
                    if (b.Climbable) c.Flags |= CellFlags.Climbable;
                    c.VegDensity = 0;
                    map.Cells[i] = c;
                }
        }

        static void StampForest(RasterizedMap r, ForestDef f)
        {
            var map = r.Map;
            var rng = new Random(f.Seed == 0 ? 1u : f.Seed);
            float area = MathX.PI * f.Radius * f.Radius / 10000f;
            int count = (int)(area * f.TreesPerHectare);
            var placed = new List<float2>();
            int attempts = count * 6;
            while (placed.Count < count && attempts-- > 0)
            {
                float2 offset = rng.NextFloat2Direction() * f.Radius * math.sqrt(rng.NextFloat());
                float2 p = f.Center + (f.Mirrored ? -offset : offset);
                bool ok = true;
                foreach (var q in placed) if (math.distancesq(p, q) < 9f) { ok = false; break; }
                if (!ok) continue;
                int2 c = map.CellOf(p);
                if (!map.InBounds(c.x, c.y)) continue;
                int i = map.Index(c.x, c.y);
                var cell = map.Cells[i];
                if ((cell.Flags & (CellFlags.Road | CellFlags.Water)) != 0 || cell.HasSpan0) continue;
                placed.Add(p);
                float g = cell.Ground * TacticalMap.HeightScale;
                AddSolid(ref cell, g, g + 9f, SurfaceMaterial.Wood);
                map.Cells[i] = cell;
                r.Trees.Add(new float3(p.x, g, p.y));
            }
            // undergrowth: value noise on a 5 m lattice gives natural clumps of bushes
            int x0 = (int)(f.Center.x - f.Radius), x1 = (int)(f.Center.x + f.Radius);
            int z0 = (int)(f.Center.y - f.Radius), z1 = (int)(f.Center.y + f.Radius);
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    if (!map.InBounds(x, z)) continue;
                    float2 p = new float2(x + 0.5f, z + 0.5f);
                    float d = math.distance(p, f.Center) / f.Radius;
                    if (d > 1f) continue;
                    int i = map.Index(x, z);
                    var cell = map.Cells[i];
                    if ((cell.Flags & (CellFlags.Road | CellFlags.Water)) != 0 || cell.HasSpan0) continue;
                    float2 rel = (p - f.Center) * (f.Mirrored ? -1f : 1f);
                    float n = ValueNoise(rel / 5f + new float2(512f, 512f), f.Seed);
                    float dens = math.saturate((n - 0.45f) * 2.2f) * f.UndergrowthDensity * 2f * (1f - d * 0.5f);
                    float baseDens = 0.08f;
                    float total = math.saturate(baseDens + dens);
                    if (total > cell.VegDensity / 255f)
                    {
                        cell.VegDensity = ToByte(total);
                        cell.VegTop = (byte)(dens > 0.2f ? 14 : 6);
                    }
                    cell.Flags |= dens > 0.3f ? CellFlags.Rough : (ushort)0;
                    map.Cells[i] = cell;
                }
        }

        static float ValueNoise(float2 p, uint seed)
        {
            int2 i = new int2((int)math.floor(p.x), (int)math.floor(p.y));
            float2 f = p - new float2(i.x, i.y);
            float a = Hash01(i.x, i.y, seed), b = Hash01(i.x + 1, i.y, seed), c = Hash01(i.x, i.y + 1, seed), d = Hash01(i.x + 1, i.y + 1, seed);
            float2 u = f * f * (new float2(3f, 3f) - 2f * f);
            return math.lerp(math.lerp(a, b, u.x), math.lerp(c, d, u.x), u.y);
        }

        static float Hash01(int x, int z, uint seed) => (MathX.Hash((uint)(x * 73856093) ^ seed, (uint)(z * 19349663)) & 0xFFFFFF) / 16777215f;

        static void StampBuilding(RasterizedMap r, BuildingDef b)
        {
            var map = r.Map;
            int x0 = (int)math.floor(b.Min.x), x1 = (int)math.ceil(b.Max.x) - 1;
            int z0 = (int)math.floor(b.Min.y), z1 = (int)math.ceil(b.Max.y) - 1;
            float baseH = float.MinValue;
            for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
                    if (map.InBounds(x, z)) baseH = math.max(baseH, map.Ground(map.Index(x, z)));
            baseH += 0.15f; // foundation
            r.BuildingBaseHeights.Add(baseH);
            float sh = b.StoreyHeight;
            int storeys = math.clamp(b.Storeys, 1, 2);
            float roofTop = baseH + storeys * sh;
            float wallTop = roofTop + (b.RoofAccessible ? 1.0f : 0.3f);
            uint seed = b.PairSeed != 0 ? b.PairSeed : MathX.Hash((uint)(x0 * 31 + z0), (uint)(x1 * 17 + z1));

            int sizeX = x1 - x0 + 1, sizeZ = z1 - z0 + 1;
            bool divideAlongX = sizeX >= sizeZ;      // divider wall perpendicular to the longest axis
            int longLen = divideAlongX ? sizeX : sizeZ;
            int dividerAt = longLen >= 18 ? longLen / 2 : -1;

            var intervals = new List<float2>(4);
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    if (!map.InBounds(x, z)) continue;
                    int i = map.Index(x, z);
                    var c = map.Cells[i];
                    c.Ground = ToCm(baseH);
                    c.GroundMaterial = SurfaceMaterial.Concrete;
                    c.VegDensity = 0; c.VegTop = 0;
                    c.S0Lo = c.S0Hi = c.S1Lo = c.S1Hi = 0;
                    c.Material = SurfaceMaterial.None;
                    c.Flags = (ushort)(c.Flags & ~(CellFlags.Water | CellFlags.Road | CellFlags.Rough));

                    bool south = z == z0, north = z == z1, west = x == x0, east = x == x1;
                    bool perimeter = south || north || west || east;
                    // local coordinates measured from the opposite corner for mirrored buildings (exact mirror image)
                    int lxL = b.Mirrored ? x1 - x : x - x0, lzL = b.Mirrored ? z1 - z : z - z0;
                    int localLong = divideAlongX ? lxL : lzL;
                    bool divider = !perimeter && dividerAt > 0 && localLong == dividerAt;

                    if (perimeter || divider)
                    {
                        intervals.Clear();
                        float top = divider ? roofTop : wallTop;
                        if (b.Ruined && perimeter)
                        {
                            // deterministic per local cell (mirrored buildings use mirrored local coordinates)
                            int lx = b.Mirrored ? x1 - x : x - x0, lz = b.Mirrored ? z1 - z : z - z0;
                            uint hh = MathX.Hash(seed, (uint)(lx * 977 + lz * 131));
                            float k = (hh & 0xFFFF) / 65535f, k2 = ((hh >> 16) & 0xFFFF) / 65535f;
                            top = k < 0.18f ? baseH + 0.6f : (k < 0.55f ? baseH + math.lerp(1.2f, sh, k2) : wallTop - 0.3f);
                        }
                        intervals.Add(new float2(baseH, top));
                        bool corner = (south || north) && (west || east);
                        if (divider)
                        {
                            // door gaps in the middle of the divider on every storey
                            int localShort = divideAlongX ? lzL : lxL;
                            int shortLen = divideAlongX ? sizeZ : sizeX;
                            if (math.abs(localShort - shortLen / 2) <= 0)
                                for (int s = 0; s < storeys; s++) CutInterval(intervals, baseH + s * sh, baseH + s * sh + 2.15f);
                        }
                        else if (!corner)
                        {
                            Side side = south ? Side.South : north ? Side.North : west ? Side.West : Side.East;
                            float u = (side == Side.South || side == Side.North) ? (x + 0.5f) - b.Min.x : (z + 0.5f) - b.Min.y;
                            foreach (var o in b.Openings)
                            {
                                if (o.Side != side || u < o.Offset || u > o.Offset + o.Width) continue;
                                float floorH = baseH + math.min((int)o.Storey, storeys - 1) * sh;
                                CutInterval(intervals, floorH + o.Bottom, floorH + o.Top);
                                c.Flags |= o.Bottom < 0.1f ? CellFlags.Door : CellFlags.Window;
                            }
                        }
                        foreach (var iv in intervals) AddSolid(ref c, iv.x, iv.y, b.Material);
                        if (b.Ruined) c.Flags |= CellFlags.Climbable;
                    }
                    if (!perimeter && !b.Ruined)
                    {
                        c.Flags |= CellFlags.Interior;
                        if (storeys == 2)
                        {
                            float f1 = baseH + sh;
                            AddSolid(ref c, f1 - 0.25f, f1, SurfaceMaterial.Concrete);
                            AddSolid(ref c, roofTop - 0.25f, roofTop, b.Material == SurfaceMaterial.Metal ? SurfaceMaterial.Metal : SurfaceMaterial.Concrete);
                            c.Flags |= CellFlags.Platform;
                        }
                        else
                        {
                            AddSolid(ref c, roofTop - 0.25f, roofTop, b.Material == SurfaceMaterial.Metal ? SurfaceMaterial.Metal : SurfaceMaterial.Concrete);
                            if (b.RoofAccessible) c.Flags |= CellFlags.Platform;
                        }
                    }
                    map.Cells[i] = c;
                }

            if (storeys == 2 && !b.Ruined)
            {
                int2 bottom = map.CellOf(b.StairsAt);
                bottom.x = math.clamp(bottom.x, x0 + 1, x1 - 1);
                bottom.y = math.clamp(bottom.y, z0 + 1, z1 - 1);
                int2 top = b.Mirrored ? bottom + (bottom.x - 1 > x0 ? new int2(-1, 0) : new int2(1, 0))
                                      : bottom + (bottom.x + 1 < x1 ? new int2(1, 0) : new int2(-1, 0));
                MarkFlag(map, bottom, CellFlags.Stairs);
                MarkFlag(map, top, CellFlags.Stairs);
                r.Stairs.Add(new StairsLink { Bottom = bottom, Top = top });
            }
            if (b.RoofAccessible && storeys == 1 && !b.Ruined)
            {
                // ladder on the outside wall: bottom cell outside, top cell on the roof just inside the parapet
                int2 wallCell, outward;
                float off = b.LadderOffset;
                // mirrored buildings round the other way so the ladder lands on the exact mirror cell
                int Along(float v) => b.Mirrored ? (int)math.ceil(v) - 1 : (int)math.floor(v);
                switch (b.LadderSide)
                {
                    case Side.North: wallCell = new int2(Along(b.Min.x + off), z1); outward = new int2(0, 1); break;
                    case Side.South: wallCell = new int2(Along(b.Min.x + off), z0); outward = new int2(0, -1); break;
                    case Side.East: wallCell = new int2(x1, Along(b.Min.y + off)); outward = new int2(1, 0); break;
                    default: wallCell = new int2(x0, Along(b.Min.y + off)); outward = new int2(-1, 0); break;
                }
                wallCell.x = math.clamp(wallCell.x, x0, x1); wallCell.y = math.clamp(wallCell.y, z0, z1);
                if (outward.x == 0) wallCell.x = math.clamp(wallCell.x, x0 + 1, x1 - 1); else wallCell.y = math.clamp(wallCell.y, z0 + 1, z1 - 1);
                int2 bottomCell = wallCell + outward;
                int2 topCell = wallCell - outward;
                MarkFlag(map, bottomCell, CellFlags.Ladder);
                MarkFlag(map, topCell, CellFlags.Ladder);
                r.Ladders.Add(new LadderLink { Bottom = bottomCell, Top = topCell });
            }
        }

        static void CutInterval(List<float2> intervals, float lo, float hi)
        {
            for (int k = intervals.Count - 1; k >= 0; k--)
            {
                float2 iv = intervals[k];
                if (hi <= iv.x || lo >= iv.y) continue;
                intervals.RemoveAt(k);
                if (iv.x < lo - 0.05f) intervals.Add(new float2(iv.x, lo));
                if (iv.y > hi + 0.05f) intervals.Add(new float2(hi, iv.y));
            }
        }
    }
}
