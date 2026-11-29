using Unity.Collections;
using Unity.Mathematics;

namespace Attrition.Simulation
{
    /// <summary>
    /// Shared flow fields (one Dijkstra per destination, reused by every soldier heading there).
    /// Static destinations (objectives, crates) are built at load; a few dynamic slots per team are rebuilt
    /// on demand by the commander (time-sliced, one per tick at most).
    /// </summary>
    public struct FlowFieldSet
    {
        public int RegionCount;
        public int Capacity;
        [NativeDisableParallelForRestriction] public NativeArray<float> Dist;      // Capacity * RegionCount
        [NativeDisableParallelForRestriction] public NativeArray<float3> Goal;
        [NativeDisableParallelForRestriction] public NativeArray<byte> Valid;
        [NativeDisableParallelForRestriction] public NativeArray<int> Version;

        public FlowFieldSet(int capacity, int regionCount, Allocator allocator)
        {
            RegionCount = regionCount;
            Capacity = capacity;
            Dist = new NativeArray<float>(capacity * regionCount, allocator, NativeArrayOptions.UninitializedMemory);
            Goal = new NativeArray<float3>(capacity, allocator);
            Valid = new NativeArray<byte>(capacity, allocator);
            Version = new NativeArray<int>(capacity, allocator);
        }

        public void Dispose()
        {
            if (Dist.IsCreated) Dist.Dispose();
            if (Goal.IsCreated) Goal.Dispose();
            if (Valid.IsCreated) Valid.Dispose();
            if (Version.IsCreated) Version.Dispose();
        }

        public float DistanceAt(int field, int region) => region < 0 ? float.MaxValue : Dist[field * RegionCount + region];

        /// <summary>Best outgoing edge following the field from `region`. Returns false at the goal or if unreachable.</summary>
        public bool Next(in NavGraph g, int field, int region, out NavEdge best)
        {
            best = default;
            if (region < 0 || Valid[field] == 0) return false;
            float here = Dist[field * RegionCount + region];
            if (here <= 0.01f || here >= 1e8f) return false;
            float bestScore = here + 0.01f;
            bool found = false;
            int e0 = g.EdgeStart[region], e1 = g.EdgeStart[region + 1];
            for (int e = e0; e < e1; e++)
            {
                var edge = g.Edges[e];
                float d = Dist[field * RegionCount + edge.To];
                if (d >= 1e8f) continue;
                float score = edge.Cost + d;
                if (score < bestScore) { bestScore = score; best = edge; found = true; }
            }
            return found;
        }
    }

    public static class FlowFieldBuilder
    {
        /// <summary>Dijkstra from every region within `radius` of the goal (preferring `level` when given).</summary>
        public static void Build(ref FlowFieldSet set, int field, in NavGraph g, float3 goal, float radius, int preferLevel, ref MinHeap heap)
        {
            int rc = set.RegionCount;
            int baseIdx = field * rc;
            for (int r = 0; r < rc; r++) set.Dist[baseIdx + r] = 1e9f;
            heap.Count = 0;
            int x0 = (int)((goal.x - radius) / NavGraph.CoarseSize), x1 = (int)((goal.x + radius) / NavGraph.CoarseSize);
            int z0 = (int)((goal.z - radius) / NavGraph.CoarseSize), z1 = (int)((goal.z + radius) / NavGraph.CoarseSize);
            int seeds = 0;
            for (int cz = math.max(0, z0); cz <= math.min(g.CD - 1, z1); cz++)
                for (int cx = math.max(0, x0); cx <= math.min(g.CW - 1, x1); cx++)
                {
                    int coarse = cz * g.CW + cx;
                    for (byte level = 0; level < 2; level++)
                    {
                        int first = level == 0 ? g.First0[coarse] : g.First1[coarse];
                        if (first < 0) continue;
                        for (int r = first; r < g.Regions.Length && g.Regions[r].Coarse == coarse && g.Regions[r].Level == level; r++)
                        {
                            float d = math.distance(g.Regions[r].Center.xz, goal.xz);
                            if (d > radius) continue;
                            float bias = (preferLevel >= 0 && level != preferLevel) ? 6f : 0f;
                            float v = d * 0.5f + bias;
                            if (v < set.Dist[baseIdx + r]) { set.Dist[baseIdx + r] = v; heap.Push(v, r); seeds++; }
                        }
                    }
                }
            if (seeds == 0)
            {
                // goal inside an obstacle: seed the nearest region found by expanding search
                int r = g.RegionNear(goal, 0);
                if (r >= 0) { set.Dist[baseIdx + r] = 0f; heap.Push(0f, r); }
            }
            // Edges are stored outgoing; for an (almost) symmetric graph we relax using the reverse edge cost
            // approximation: cost(from->to) is used for to->from as well. Links with asymmetric costs
            // (climb vs drop) both exist as separate edges, so we look up the reverse edge explicitly.
            while (heap.Pop(out float key, out int cur))
            {
                if (key > set.Dist[baseIdx + cur] + 1e-4f) continue;
                int e0 = g.EdgeStart[cur], e1 = g.EdgeStart[cur + 1];
                for (int e = e0; e < e1; e++)
                {
                    var edge = g.Edges[e];
                    int nb = edge.To;
                    float back = ReverseCost(g, nb, cur, edge.Cost);
                    float nd = key + back;
                    if (nd < set.Dist[baseIdx + nb]) { set.Dist[baseIdx + nb] = nd; heap.Push(nd, nb); }
                }
            }
            set.Goal[field] = goal;
            set.Valid[field] = 1;
            set.Version[field] = set.Version[field] + 1;
        }

        /// <summary>Cost of travelling nb -> cur (the edge a soldier standing in nb would take).</summary>
        static float ReverseCost(in NavGraph g, int nb, int cur, float fallback)
        {
            int e0 = g.EdgeStart[nb], e1 = g.EdgeStart[nb + 1];
            float best = float.MaxValue;
            for (int e = e0; e < e1; e++)
            {
                var edge = g.Edges[e];
                if (edge.To == cur && edge.Cost < best) best = edge.Cost;
            }
            return best == float.MaxValue ? 1e7f : best;
        }
    }

    /// <summary>Scratch memory for region A* (single-threaded path job). Uses stamps to avoid clearing.</summary>
    public struct PathScratch
    {
        public NativeArray<float> G;
        public NativeArray<int> ParentEdge;
        public NativeArray<int> Stamp;
        public NativeArray<byte> Closed;
        public NativeArray<int> EdgeBuf;
        public MinHeap Heap;
        public NativeArray<int> Counter;   // [0] search stamp (persisted across jobs: struct copies lose value fields)

        public PathScratch(int regions, Allocator allocator)
        {
            G = new NativeArray<float>(regions, allocator);
            ParentEdge = new NativeArray<int>(regions, allocator);
            Stamp = new NativeArray<int>(regions, allocator);
            Closed = new NativeArray<byte>(regions, allocator);
            EdgeBuf = new NativeArray<int>(4096, allocator);
            Heap = new MinHeap(regions * 4, allocator);
            Counter = new NativeArray<int>(1, allocator);
        }

        public void Dispose()
        {
            if (G.IsCreated) G.Dispose();
            if (ParentEdge.IsCreated) ParentEdge.Dispose();
            if (Stamp.IsCreated) Stamp.Dispose();
            if (Closed.IsCreated) Closed.Dispose();
            if (EdgeBuf.IsCreated) EdgeBuf.Dispose();
            if (Counter.IsCreated) Counter.Dispose();
            Heap.Dispose();
        }
    }

    public static class RegionPathfinder
    {
        /// <summary>
        /// A* over nav regions. Writes up to `maxPoints` path points (walk crossings and traversal links) into
        /// `outPoints` starting at `outOffset`, ending with the exact goal. Returns the number of points
        /// (0 = failure). Expansions are capped by `nodeBudget`; on budget exhaustion the partial path towards
        /// the closest explored region is returned so the soldier keeps moving and replans later.
        /// </summary>
        public static int FindPath(in NavGraph g, ref PathScratch s, float3 start, byte startLevel, float3 goal, byte goalLevel,
            int nodeBudget, NativeArray<PathPoint> outPoints, int outOffset, int maxPoints, out byte partial)
        {
            partial = 0;
            int startR = g.RegionNear(start, startLevel);
            int goalR = g.RegionNear(goal, goalLevel);
            if (goalR < 0 && goalLevel != 0) goalR = g.RegionNear(goal, 0);
            if (startR < 0 || goalR < 0) return 0;
            if (startR == goalR)
            {
                outPoints[outOffset] = new PathPoint { Position = goal, Level = goalLevel, Link = TraversalType.Walk };
                return 1;
            }
            int stamp = s.Counter[0] + 1;
            s.Counter[0] = stamp;
            s.Heap.Count = 0;
            s.G[startR] = 0f; s.Stamp[startR] = stamp; s.ParentEdge[startR] = -1; s.Closed[startR] = 0;
            float3 goalC = g.Regions[goalR].Center;
            s.Heap.Push(math.distance(g.Regions[startR].Center, goalC), startR);
            int expansions = 0;
            int bestR = startR; float bestH = float.MaxValue;
            bool reached = false;
            while (s.Heap.Pop(out float f, out int cur))
            {
                if (s.Closed[cur] != 0 && s.Stamp[cur] == stamp) continue;
                s.Closed[cur] = 1;
                if (cur == goalR) { reached = true; break; }
                float h = math.distance(g.Regions[cur].Center, goalC);
                if (h < bestH) { bestH = h; bestR = cur; }
                if (++expansions > nodeBudget) break;
                float gc = s.G[cur];
                int e0 = g.EdgeStart[cur], e1 = g.EdgeStart[cur + 1];
                for (int e = e0; e < e1; e++)
                {
                    var edge = g.Edges[e];
                    int nb = edge.To;
                    float ng = gc + edge.Cost;
                    if (s.Stamp[nb] != stamp) { s.Stamp[nb] = stamp; s.G[nb] = float.MaxValue; s.Closed[nb] = 0; }
                    if (s.Closed[nb] != 0 || ng >= s.G[nb]) continue;
                    s.G[nb] = ng;
                    s.ParentEdge[nb] = e;
                    s.Heap.Push(ng + math.distance(g.Regions[nb].Center, goalC), nb);
                }
            }
            int endR = reached ? goalR : bestR;
            if (!reached) partial = 1;
            if (endR == startR) return 0;

            // collect the edge chain (backwards), then emit points forwards
            int nEdges = 0;
            int r = endR;
            while (r != startR)
            {
                int e = s.ParentEdge[r];
                if (e < 0 || nEdges >= s.EdgeBuf.Length) return 0;
                s.EdgeBuf[nEdges++] = e;
                r = g.Edges[e].Owner;
            }
            int total = 0;
            for (int k = nEdges - 1; k >= 0; k--)
            {
                int ei = s.EdgeBuf[k];
                var edge = g.Edges[ei];
                byte toLevel = g.Regions[edge.To].Level;
                int need = edge.Link == TraversalType.Walk ? 1 : 2;
                if (total + need > maxPoints - 1) { partial = 1; break; }
                if (edge.Link == TraversalType.Walk)
                {
                    outPoints[outOffset + total++] = new PathPoint { Position = edge.From, Level = toLevel, Link = TraversalType.Walk };
                }
                else
                {
                    byte fromLevel = g.Regions[edge.Owner].Level;
                    outPoints[outOffset + total++] = new PathPoint { Position = edge.From, Level = fromLevel, Link = TraversalType.Walk };
                    outPoints[outOffset + total++] = new PathPoint { Position = edge.ToPos, Level = toLevel, Link = edge.Link };
                }
            }
            if (partial == 0)
                outPoints[outOffset + total++] = new PathPoint { Position = goal, Level = goalLevel, Link = TraversalType.Walk };
            return total;
        }

        /// <summary>Region that owns edge index e (binary search over CSR offsets).</summary>
        public static int FindFrom(in NavGraph g, int e)
        {
            int lo = 0, hi = g.Regions.Length - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) >> 1;
                if (g.EdgeStart[mid] <= e) lo = mid; else hi = mid - 1;
            }
            return lo;
        }
    }
}
