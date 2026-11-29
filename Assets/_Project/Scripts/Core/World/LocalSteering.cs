using Unity.Collections;
using Unity.Mathematics;

namespace Attrition.Simulation
{
    /// <summary>
    /// Fine-grid helpers for the last metres of movement. Nav regions can be non-convex (a door in a wall inside one
    /// 4x4 m cell), so when the straight line to the next waypoint is blocked we run a tiny bounded BFS on the 1 m
    /// walkability grid and steer towards the first cell of that local path.
    /// </summary>
    public static class LocalSteering
    {
        /// <summary>True if every cell crossed by the segment can be stepped into from the previous one.</summary>
        public static bool LineWalkable(in TacticalMap map, float3 from, float3 to, byte level)
        {
            int x = (int)math.floor(from.x), z = (int)math.floor(from.z);
            int ex = (int)math.floor(to.x), ez = (int)math.floor(to.z);
            if (!map.InBounds(x, z) || !map.InBounds(ex, ez)) return false;
            float dx = to.x - from.x, dz = to.z - from.z;
            int stepX = dx > 0 ? 1 : -1, stepZ = dz > 0 ? 1 : -1;
            float invX = math.abs(dx) > 1e-6f ? 1f / math.abs(dx) : 1e9f;
            float invZ = math.abs(dz) > 1e-6f ? 1f / math.abs(dz) : 1e9f;
            float tMaxX = (dx > 0 ? (x + 1 - from.x) : (from.x - x)) * invX;
            float tMaxZ = (dz > 0 ? (z + 1 - from.z) : (from.z - z)) * invZ;
            int prev = map.Index(x, z);
            int guard = 0;
            while ((x != ex || z != ez) && guard++ < 64)
            {
                if (tMaxX < tMaxZ) { x += stepX; tMaxX += invX; }
                else { z += stepZ; tMaxZ += invZ; }
                if (!map.InBounds(x, z)) return false;
                int cur = map.Index(x, z);
                if (!map.CanStep(prev, cur, level)) return false;
                prev = cur;
            }
            return true;
        }

        public const int Window = 14;

        /// <summary>
        /// BFS (8-neighbour, no corner cutting) from `from` towards `to` inside a Window x Window box.
        /// Returns the centre of the next cell to walk to, or `to` if no local path exists.
        /// </summary>
        public static float3 NextStep(in TacticalMap map, float3 from, float3 to, byte level)
        {
            int sx = (int)math.floor(from.x), sz = (int)math.floor(from.z);
            int tx = (int)math.floor(to.x), tz = (int)math.floor(to.z);
            // clamp the target into the window centred between start and target
            int half = Window / 2;
            int cx = (sx + tx) / 2, cz = (sz + tz) / 2;
            if (math.abs(tx - sx) >= Window - 2 || math.abs(tz - sz) >= Window - 2) { cx = sx + math.clamp(tx - sx, -half + 1, half - 1) / 2; cz = sz + math.clamp(tz - sz, -half + 1, half - 1) / 2; }
            int ox = cx - half, oz = cz - half;
            tx = math.clamp(tx, ox, ox + Window - 1); tz = math.clamp(tz, oz, oz + Window - 1);
            if (sx < ox || sz < oz || sx >= ox + Window || sz >= oz + Window) return to;
            var parent = new NativeArray<short>(Window * Window, Allocator.Temp);
            var queue = new NativeArray<short>(Window * Window, Allocator.Temp);
            for (int i = 0; i < parent.Length; i++) parent[i] = -1;
            int start = (sz - oz) * Window + (sx - ox);
            int goal = (tz - oz) * Window + (tx - ox);
            parent[start] = (short)start;
            int head = 0, tail = 0;
            queue[tail++] = (short)start;
            bool found = false;
            while (head < tail)
            {
                int cur = queue[head++];
                if (cur == goal) { found = true; break; }
                int lx = cur % Window, lz = cur / Window;
                int curIdx = map.Index(lx + ox, lz + oz);
                for (int d = 0; d < 8; d++)
                {
                    int ddx = d == 0 ? 1 : d == 1 ? -1 : d == 2 ? 0 : d == 3 ? 0 : d == 4 ? 1 : d == 5 ? 1 : d == 6 ? -1 : -1;
                    int ddz = d == 0 ? 0 : d == 1 ? 0 : d == 2 ? 1 : d == 3 ? -1 : d == 4 ? 1 : d == 5 ? -1 : d == 6 ? 1 : -1;
                    int nx = lx + ddx, nz = lz + ddz;
                    if (nx < 0 || nz < 0 || nx >= Window || nz >= Window) continue;
                    int ni = nz * Window + nx;
                    if (parent[ni] >= 0) continue;
                    int wx = nx + ox, wz = nz + oz;
                    if (!map.InBounds(wx, wz)) continue;
                    int nIdx = map.Index(wx, wz);
                    if (!map.CanStep(curIdx, nIdx, level)) continue;
                    if (ddx != 0 && ddz != 0)
                    {
                        // no corner cutting: both orthogonal neighbours must be passable
                        if (!map.IsWalkable(lx + ox + ddx, lz + oz, level) || !map.IsWalkable(lx + ox, lz + oz + ddz, level)) continue;
                    }
                    parent[ni] = (short)cur;
                    queue[tail++] = (short)ni;
                }
            }
            float3 result = to;
            if (found && goal != start)
            {
                int step = goal;
                int guard = 0;
                while (parent[step] != start && guard++ < Window * Window) step = parent[step];
                int lx = step % Window, lz = step / Window;
                result = new float3(lx + ox + 0.5f, from.y, lz + oz + 0.5f);
            }
            parent.Dispose();
            queue.Dispose();
            return result;
        }
    }
}
