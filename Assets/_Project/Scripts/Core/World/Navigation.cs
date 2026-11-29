using Unity.Collections;
using Unity.Mathematics;

namespace Attrition.Simulation
{
    /// <summary>A connected walkable area inside one 4x4 m coarse cell on one level.</summary>
    public struct NavRegion
    {
        public float3 Center;
        public int Coarse;
        public byte Level;
        public short CellCount;
        public float CostMul;      // terrain cost multiplier (water, rough, roads)
    }

    public struct NavEdge
    {
        public int Owner;          // region the edge leaves from
        public int To;
        public float Cost;
        public float3 From;        // where to stand to take the edge (crossing point or link start)
        public float3 ToPos;       // where the edge ends (same as From for walk edges)
        public TraversalType Link;
    }

    /// <summary>
    /// Hierarchical navigation graph: fine 1 m walkability (TacticalMap) is clustered into small connected regions per
    /// 4x4 m coarse cell and level. Regions are linked by walk edges and traversal links (vault, climb, drop, ladder,
    /// stairs). Long trips use shared flow fields over regions; tactical moves use budgeted A* over regions.
    /// </summary>
    public struct NavGraph
    {
        public const int CoarseSize = 4;
        public int FineW, FineD, CW, CD;
        [NativeDisableParallelForRestriction] public NativeArray<byte> Local0, Local1;      // per fine cell: local region index in its coarse cell (255 = none)
        [NativeDisableParallelForRestriction] public NativeArray<int> First0, First1;       // per coarse cell: first region id (-1 none)
        [NativeDisableParallelForRestriction] public NativeArray<NavRegion> Regions;
        [NativeDisableParallelForRestriction] public NativeArray<int> EdgeStart;            // CSR, Regions.Length + 1
        [NativeDisableParallelForRestriction] public NativeArray<NavEdge> Edges;

        public int RegionCount => Regions.Length;

        public int RegionAt(int fx, int fz, byte level)
        {
            if (fx < 0 || fz < 0 || fx >= FineW || fz >= FineD) return -1;
            int fi = fz * FineW + fx;
            byte l = level == 0 ? Local0[fi] : Local1[fi];
            if (l == 255) return -1;
            int coarse = (fz / CoarseSize) * CW + (fx / CoarseSize);
            int first = level == 0 ? First0[coarse] : First1[coarse];
            return first < 0 ? -1 : first + l;
        }

        public int RegionAt(float3 p, byte level) => RegionAt((int)math.floor(p.x), (int)math.floor(p.z), level);

        /// <summary>Region at a position, searching the 8 neighbouring fine cells if the exact cell is blocked.</summary>
        public int RegionNear(float3 p, byte level)
        {
            int fx = (int)math.floor(p.x), fz = (int)math.floor(p.z);
            int r = RegionAt(fx, fz, level);
            if (r >= 0) return r;
            for (int rad = 1; rad <= 3; rad++)
                for (int dz = -rad; dz <= rad; dz++)
                    for (int dx = -rad; dx <= rad; dx++)
                    {
                        if (math.abs(dx) != rad && math.abs(dz) != rad) continue;
                        r = RegionAt(fx + dx, fz + dz, level);
                        if (r >= 0) return r;
                    }
            return -1;
        }

        public void Dispose()
        {
            if (Local0.IsCreated) Local0.Dispose();
            if (Local1.IsCreated) Local1.Dispose();
            if (First0.IsCreated) First0.Dispose();
            if (First1.IsCreated) First1.Dispose();
            if (Regions.IsCreated) Regions.Dispose();
            if (EdgeStart.IsCreated) EdgeStart.Dispose();
            if (Edges.IsCreated) Edges.Dispose();
        }
    }

    /// <summary>Binary min-heap with lazy deletion (fixed capacity, Burst-friendly).</summary>
    public struct MinHeap
    {
        public NativeArray<float> Keys;
        public NativeArray<int> Values;
        public int Count;

        public MinHeap(int capacity, Allocator allocator)
        {
            Keys = new NativeArray<float>(capacity, allocator);
            Values = new NativeArray<int>(capacity, allocator);
            Count = 0;
        }

        public void Dispose() { if (Keys.IsCreated) Keys.Dispose(); if (Values.IsCreated) Values.Dispose(); }

        public bool Push(float key, int value)
        {
            if (Count >= Keys.Length) return false;
            int i = Count++;
            while (i > 0)
            {
                int p = (i - 1) >> 1;
                if (Keys[p] <= key) break;
                Keys[i] = Keys[p]; Values[i] = Values[p];
                i = p;
            }
            Keys[i] = key; Values[i] = value;
            return true;
        }

        public bool Pop(out float key, out int value)
        {
            if (Count == 0) { key = 0; value = -1; return false; }
            key = Keys[0]; value = Values[0];
            Count--;
            if (Count == 0) return true;
            float k = Keys[Count]; int v = Values[Count];
            int i = 0;
            while (true)
            {
                int l = i * 2 + 1;
                if (l >= Count) break;
                int r = l + 1;
                int m = (r < Count && Keys[r] < Keys[l]) ? r : l;
                if (Keys[m] >= k) break;
                Keys[i] = Keys[m]; Values[i] = Values[m];
                i = m;
            }
            Keys[i] = k; Values[i] = v;
            return true;
        }
    }

    public struct LinkCandidate
    {
        public int From, To;
        public float3 A, B;
        public TraversalType Type;
        public int Count;
    }

    public static class NavGraphBuilder
    {
        public const float VaultCost = 3f, ClimbCost = 9f, DropCost = 2.5f, LadderCost = 14f, StairsCost = 4f;

        public static NavGraph Build(TacticalMap map, RasterizedMap raster, Allocator allocator)
        {
            int W = map.Width, D = map.Depth, CS = NavGraph.CoarseSize;
            var g = new NavGraph
            {
                FineW = W, FineD = D,
                CW = (W + CS - 1) / CS, CD = (D + CS - 1) / CS,
            };
            g.Local0 = new NativeArray<byte>(W * D, allocator);
            g.Local1 = new NativeArray<byte>(W * D, allocator);
            g.First0 = new NativeArray<int>(g.CW * g.CD, allocator);
            g.First1 = new NativeArray<int>(g.CW * g.CD, allocator);
            for (int i = 0; i < W * D; i++) { g.Local0[i] = 255; g.Local1[i] = 255; }

            var regions = new NativeList<NavRegion>(80000, Allocator.Temp);
            var stack = new NativeArray<int>(CS * CS, Allocator.Temp);
            var sum = new NativeArray<float3>(16, Allocator.Temp);
            var costSum = new NativeArray<float>(16, Allocator.Temp);
            var cnt = new NativeArray<int>(16, Allocator.Temp);

            // ---------------------------------------------------- 1) regions (connected components per coarse cell & level)
            for (int cz = 0; cz < g.CD; cz++)
                for (int cx = 0; cx < g.CW; cx++)
                {
                    int coarse = cz * g.CW + cx;
                    for (byte level = 0; level < 2; level++)
                    {
                        var local = level == 0 ? g.Local0 : g.Local1;
                        int n = 0;
                        for (int k = 0; k < 16; k++) { sum[k] = float3.zero; costSum[k] = 0; cnt[k] = 0; }
                        for (int lz = 0; lz < CS; lz++)
                            for (int lx = 0; lx < CS; lx++)
                            {
                                int fx = cx * CS + lx, fz = cz * CS + lz;
                                if (fx >= W || fz >= D) continue;
                                int fi = fz * W + fx;
                                if (local[fi] != 255 || !map.IsWalkable(fi, level)) continue;
                                if (n >= 16) continue;
                                // flood fill within this coarse cell
                                int sp = 0;
                                stack[sp++] = fi;
                                local[fi] = (byte)n;
                                while (sp > 0)
                                {
                                    int cur = stack[--sp];
                                    int x = cur % W, z = cur / W;
                                    sum[n] += map.CellCenter(x, z, level);
                                    costSum[n] += CellCost(map, cur);
                                    cnt[n] += 1;
                                    for (int d = 0; d < 4; d++)
                                    {
                                        int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0);
                                        int nz = z + (d == 2 ? 1 : d == 3 ? -1 : 0);
                                        if (nx < cx * CS || nx >= cx * CS + CS || nz < cz * CS || nz >= cz * CS + CS) continue;
                                        if (nx >= W || nz >= D) continue;
                                        int ni = nz * W + nx;
                                        if (local[ni] != 255 || !map.CanStep(cur, ni, level)) continue;
                                        local[ni] = (byte)n;
                                        stack[sp++] = ni;
                                    }
                                }
                                n++;
                            }
                        if (level == 0) g.First0[coarse] = n > 0 ? regions.Length : -1;
                        else g.First1[coarse] = n > 0 ? regions.Length : -1;
                        for (int k = 0; k < n; k++)
                            regions.Add(new NavRegion
                            {
                                Center = sum[k] / cnt[k], Coarse = coarse, Level = level, CellCount = (short)cnt[k],
                                CostMul = costSum[k] / cnt[k]
                            });
                    }
                }
            stack.Dispose(); sum.Dispose(); costSum.Dispose(); cnt.Dispose();

            g.Regions = new NativeArray<NavRegion>(regions.Length, allocator);
            for (int i = 0; i < regions.Length; i++) g.Regions[i] = regions[i];
            regions.Dispose();

            // ---------------------------------------------------- 2) edges
            var raw = new NativeList<LinkCandidate>(400000, Allocator.Temp);
            var border = new NativeList<LinkCandidate>(8, Allocator.Temp);
            for (int cz = 0; cz < g.CD; cz++)
                for (int cx = 0; cx < g.CW; cx++)
                    for (byte level = 0; level < 2; level++)
                    {
                        // east border
                        border.Clear();
                        int ax = cx * CS + CS - 1;
                        if (ax + 1 < W)
                            for (int k = 0; k < CS; k++)
                            {
                                int az = cz * CS + k;
                                if (az >= D) continue;
                                int a = az * W + ax, b = a + 1;
                                if (!map.CanStep(a, b, level)) continue;
                                Accumulate(border, g.RegionAt(ax, az, level), g.RegionAt(ax + 1, az, level),
                                    (map.CellCenter(ax, az, level) + map.CellCenter(ax + 1, az, level)) * 0.5f, float3.zero, TraversalType.Walk);
                            }
                        // north border
                        int bz = cz * CS + CS - 1;
                        if (bz + 1 < D)
                            for (int k = 0; k < CS; k++)
                            {
                                int bx = cx * CS + k;
                                if (bx >= W) continue;
                                int a = bz * W + bx, b = a + W;
                                if (!map.CanStep(a, b, level)) continue;
                                Accumulate(border, g.RegionAt(bx, bz, level), g.RegionAt(bx, bz + 1, level),
                                    (map.CellCenter(bx, bz, level) + map.CellCenter(bx, bz + 1, level)) * 0.5f, float3.zero, TraversalType.Walk);
                            }
                        for (int e = 0; e < border.Length; e++)
                        {
                            var c = border[e];
                            float3 p = c.A / c.Count;
                            raw.Add(new LinkCandidate { From = c.From, To = c.To, A = p, B = p, Type = TraversalType.Walk, Count = 1 });
                            raw.Add(new LinkCandidate { From = c.To, To = c.From, A = p, B = p, Type = TraversalType.Walk, Count = 1 });
                        }
                    }

            // traversal links grouped per coarse cell for de-duplication
            var local2 = new NativeList<LinkCandidate>(32, Allocator.Temp);
            for (int cz = 0; cz < g.CD; cz++)
                for (int cx = 0; cx < g.CW; cx++)
                {
                    local2.Clear();
                    for (int lz = 0; lz < CS; lz++)
                        for (int lx = 0; lx < CS; lx++)
                        {
                            int x = cx * CS + lx, z = cz * CS + lz;
                            if (x <= 0 || z <= 0 || x >= W - 1 || z >= D - 1) continue;
                            int i = z * W + x;
                            var cell = map.Cells[i];
                            for (int d = 0; d < 2; d++)
                            {
                                int dx = d == 0 ? 1 : 0, dz = d == 0 ? 0 : 1;
                                int ni = (z + dz) * W + (x + dx);
                                // (a) ledges between ground cells (canal walls, terrain steps)
                                if (map.IsWalkable(i, 0) && map.IsWalkable(ni, 0))
                                {
                                    float dh = map.SurfaceHeight(ni, 0) - map.SurfaceHeight(i, 0);
                                    if (math.abs(dh) > TacticalMap.MaxStepHeight && math.abs(dh) <= 2.4f)
                                    {
                                        int lowI = dh > 0 ? i : ni, highI = dh > 0 ? ni : i;
                                        float3 lowP = CellCenterIdx(map, lowI, 0), highP = CellCenterIdx(map, highI, 0);
                                        int rl = g.RegionAt((int)lowP.x, (int)lowP.z, 0), rh = g.RegionAt((int)highP.x, (int)highP.z, 0);
                                        Accumulate(local2, rl, rh, lowP, highP, TraversalType.Climb);
                                        Accumulate(local2, rh, rl, highP, lowP, TraversalType.Drop);
                                    }
                                }
                                // (e) seamless level change (bridges / ramps)
                                for (byte la = 0; la < 2; la++)
                                {
                                    byte lb = (byte)(1 - la);
                                    if (map.IsWalkable(i, la) && map.IsWalkable(ni, lb) &&
                                        math.abs(map.SurfaceHeight(i, la) - map.SurfaceHeight(ni, lb)) <= TacticalMap.MaxStepHeight)
                                    {
                                        float3 pa = CellCenterIdx(map, i, la), pb = CellCenterIdx(map, ni, lb);
                                        int ra = g.RegionAt(x, z, la), rb = g.RegionAt(x + dx, z + dz, lb);
                                        Accumulate(local2, ra, rb, pa, pb, TraversalType.Walk);
                                        Accumulate(local2, rb, ra, pb, pa, TraversalType.Walk);
                                    }
                                }
                            }
                            // (b) vault / (c) climb over a thin obstacle
                            if (!map.IsWalkable(i, 0) && cell.HasSpan0 && !cell.HasSpan1 && (cell.Flags & CellFlags.Platform) == 0)
                            {
                                float gH = cell.Ground * TacticalMap.HeightScale;
                                float h = cell.S0Hi * TacticalMap.HeightScale - gH;
                                bool vault = (cell.Flags & CellFlags.Vaultable) != 0;
                                bool climb = !vault && (cell.Flags & CellFlags.Climbable) != 0 && h > 1.3f && h <= 2.5f && cell.S0Lo * TacticalMap.HeightScale <= gH + 0.1f;
                                if (vault || climb)
                                    for (int d = 0; d < 2; d++)
                                    {
                                        int dx = d == 0 ? 1 : 0, dz = d == 0 ? 0 : 1;
                                        int ai = (z - dz) * W + (x - dx), bi = (z + dz) * W + (x + dx);
                                        if (!map.IsWalkable(ai, 0) || !map.IsWalkable(bi, 0)) continue;
                                        if (math.abs(map.SurfaceHeight(ai, 0) - map.SurfaceHeight(bi, 0)) > 0.8f) continue;
                                        float3 pa = CellCenterIdx(map, ai, 0), pb = CellCenterIdx(map, bi, 0);
                                        int ra = g.RegionAt(x - dx, z - dz, 0), rb = g.RegionAt(x + dx, z + dz, 0);
                                        var t = vault ? TraversalType.Vault : TraversalType.Climb;
                                        Accumulate(local2, ra, rb, pa, pb, t);
                                        Accumulate(local2, rb, ra, pb, pa, t);
                                    }
                            }
                            // (d) climb onto a walkable obstacle top (containers)
                            if (map.IsWalkable(i, 1) && (cell.Flags & CellFlags.Climbable) != 0)
                                for (int d = 0; d < 4; d++)
                                {
                                    int dx = d == 0 ? 1 : d == 1 ? -1 : 0, dz = d == 2 ? 1 : d == 3 ? -1 : 0;
                                    int ai = (z + dz) * W + (x + dx);
                                    if (!map.IsWalkable(ai, 0)) continue;
                                    float dh = map.SurfaceHeight(i, 1) - map.SurfaceHeight(ai, 0);
                                    if (dh < 0.6f || dh > 2.8f) continue;
                                    float3 pa = CellCenterIdx(map, ai, 0), pb = CellCenterIdx(map, i, 1);
                                    int ra = g.RegionAt(x + dx, z + dz, 0), rb = g.RegionAt(x, z, 1);
                                    Accumulate(local2, ra, rb, pa, pb, TraversalType.Climb);
                                    Accumulate(local2, rb, ra, pb, pa, TraversalType.Drop);
                                }
                        }
                    for (int e = 0; e < local2.Length; e++)
                    {
                        var c = local2[e];
                        c.A /= c.Count; c.B /= c.Count; c.Count = 1;
                        raw.Add(c);
                    }
                }
            local2.Dispose();
            border.Dispose();

            if (raster != null)
            {
                foreach (var l in raster.Ladders) AddExplicit(raw, map, g, l.Bottom, l.Top, TraversalType.Ladder);
                foreach (var s in raster.Stairs) AddExplicit(raw, map, g, s.Bottom, s.Top, TraversalType.Stairs);
            }

            // ---------------------------------------------------- 3) CSR
            int rc = g.Regions.Length;
            g.EdgeStart = new NativeArray<int>(rc + 1, allocator);
            var counts = new NativeArray<int>(rc, Allocator.Temp);
            int valid = 0;
            for (int e = 0; e < raw.Length; e++)
            {
                var c = raw[e];
                if (c.From < 0 || c.To < 0 || c.From == c.To) continue;
                counts[c.From] += 1; valid++;
            }
            int s0 = 0;
            for (int r = 0; r < rc; r++) { g.EdgeStart[r] = s0; s0 += counts[r]; counts[r] = g.EdgeStart[r]; }
            g.EdgeStart[rc] = s0;
            g.Edges = new NativeArray<NavEdge>(valid, allocator);
            for (int e = 0; e < raw.Length; e++)
            {
                var c = raw[e];
                if (c.From < 0 || c.To < 0 || c.From == c.To) continue;
                var ra = g.Regions[c.From]; var rb = g.Regions[c.To];
                float cost = math.distance(ra.Center, c.A) * ra.CostMul + math.distance(c.B, rb.Center) * rb.CostMul;
                switch (c.Type)
                {
                    case TraversalType.Vault: cost += VaultCost; break;
                    case TraversalType.Climb: cost += ClimbCost + math.abs(c.B.y - c.A.y) * 2f; break;
                    case TraversalType.Drop: cost += DropCost; break;
                    case TraversalType.Ladder: cost += LadderCost; break;
                    case TraversalType.Stairs: cost += StairsCost; break;
                }
                g.Edges[counts[c.From]] = new NavEdge { Owner = c.From, To = c.To, Cost = math.max(cost, 0.1f), From = c.A, ToPos = c.B, Link = c.Type };
                counts[c.From] += 1;
            }
            counts.Dispose();
            raw.Dispose();
            return g;
        }

        static float3 CellCenterIdx(TacticalMap map, int idx, byte level) => map.CellCenter(idx % map.Width, idx / map.Width, level);

        static float CellCost(TacticalMap map, int idx)
        {
            var c = map.Cells[idx];
            float k = 1f;
            if ((c.Flags & CellFlags.Water) != 0) k = 3.2f;
            else if ((c.Flags & CellFlags.Rough) != 0) k = 1.35f;
            else if ((c.Flags & CellFlags.Road) != 0) k = 0.96f;
            if (c.VegDensity > 90 && c.VegTop > 12) k += 0.15f;
            return k;
        }

        static void Accumulate(NativeList<LinkCandidate> list, int from, int to, float3 a, float3 b, TraversalType t)
        {
            if (from < 0 || to < 0 || from == to) return;
            for (int i = 0; i < list.Length; i++)
            {
                var c = list[i];
                if (c.From == from && c.To == to && c.Type == t)
                {
                    c.A += a; c.B += b; c.Count++;
                    list[i] = c;
                    return;
                }
            }
            list.Add(new LinkCandidate { From = from, To = to, A = a, B = b, Type = t, Count = 1 });
        }

        static void AddExplicit(NativeList<LinkCandidate> raw, TacticalMap map, NavGraph g, int2 bottom, int2 top, TraversalType t)
        {
            if (!map.InBounds(bottom.x, bottom.y) || !map.InBounds(top.x, top.y)) return;
            int rb = g.RegionAt(bottom.x, bottom.y, 0), rt = g.RegionAt(top.x, top.y, 1);
            if (rb < 0 || rt < 0) return;
            float3 pb = map.CellCenter(bottom.x, bottom.y, 0), pt = map.CellCenter(top.x, top.y, 1);
            raw.Add(new LinkCandidate { From = rb, To = rt, A = pb, B = pt, Type = t, Count = 1 });
            raw.Add(new LinkCandidate { From = rt, To = rb, A = pt, B = pb, Type = t, Count = 1 });
        }
    }
}
