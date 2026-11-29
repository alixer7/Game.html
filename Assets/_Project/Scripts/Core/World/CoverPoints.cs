using Unity.Collections;
using Unity.Mathematics;

namespace Attrition.Simulation
{
    public struct CoverPoint
    {
        public float3 Position;    // where the soldier stands (feet)
        public float2 Normal;      // direction towards the protecting obstacle (protected arc centre)
        public byte Level;
        public byte High;          // 1 = protects a standing soldier, 0 = crouched only
        public float Protection;   // 0..1 how bullet-proof the obstacle is
    }

    /// <summary>
    /// Pre-computed cover positions (next to solid obstacles), indexed by a coarse grid. Built once at load from the
    /// tactical map; occupancy is tracked per point so soldiers do not stack on the same spot.
    /// </summary>
    public struct CoverDatabase
    {
        [NativeDisableParallelForRestriction] public NativeArray<CoverPoint> Points;
        [NativeDisableParallelForRestriction] public NativeArray<int> Owner;          // soldier id or -1
        [NativeDisableParallelForRestriction] public NativeArray<int> CellStart;      // CSR over grid cells
        [NativeDisableParallelForRestriction] public NativeArray<int> Items;
        public float CellSize;
        public int GridW, GridD;
        public int Count;

        public void Dispose()
        {
            if (Points.IsCreated) Points.Dispose();
            if (Owner.IsCreated) Owner.Dispose();
            if (CellStart.IsCreated) CellStart.Dispose();
            if (Items.IsCreated) Items.Dispose();
        }

        public void CellRange(float2 c, float r, out int x0, out int z0, out int x1, out int z1)
        {
            x0 = math.clamp((int)((c.x - r) / CellSize), 0, GridW - 1);
            z0 = math.clamp((int)((c.y - r) / CellSize), 0, GridD - 1);
            x1 = math.clamp((int)((c.x + r) / CellSize), 0, GridW - 1);
            z1 = math.clamp((int)((c.y + r) / CellSize), 0, GridD - 1);
        }

        /// <summary>
        /// How well a cover point protects against a threat located at `threatPos` (0 = exposed, 1 = fully protected).
        /// Cheap angular test; callers confirm the best candidate with a line-of-sight check.
        /// </summary>
        public static float ProtectionAgainst(in CoverPoint p, float3 threatPos)
        {
            float2 toThreat = math.normalizesafe(threatPos.xz - p.Position.xz);
            float facing = math.dot(toThreat, p.Normal);
            if (facing <= 0.3f) return 0f;
            return math.saturate((facing - 0.3f) / 0.5f) * p.Protection * (p.High != 0 ? 1f : 0.8f);
        }
    }

    public static class CoverBuilder
    {
        static readonly int2[] Dirs = { new int2(1, 0), new int2(-1, 0), new int2(0, 1), new int2(0, -1) };

        public static CoverDatabase Build(TacticalMap map, Allocator allocator, float gridCell = 8f)
        {
            var list = new NativeList<CoverPoint>(32768, Allocator.Temp);
            // de-duplicate: one point per 2x2 m block, per direction and level
            var taken = new NativeArray<byte>(((map.Width + 1) / 2) * ((map.Depth + 1) / 2) * 8, Allocator.Temp);
            int bw = (map.Width + 1) / 2;
            for (int z = 1; z < map.Depth - 1; z++)
                for (int x = 1; x < map.Width - 1; x++)
                {
                    int i = map.Index(x, z);
                    for (byte level = 0; level < 2; level++)
                    {
                        if (!map.IsWalkable(i, level)) continue;
                        float surf = map.SurfaceHeight(i, level);
                        for (int d = 0; d < 4; d++)
                        {
                            int nx = x + Dirs[d].x, nz = z + Dirs[d].y;
                            int n = map.Index(nx, nz);
                            if (map.IsWalkable(n, level) && math.abs(map.SurfaceHeight(n, level) - surf) < 0.5f) continue;
                            float crouchCover = map.SolidCoverage(n, surf + 0.3f, surf + 1.05f);
                            if (crouchCover < 0.85f) continue;
                            float standCover = map.SolidCoverage(n, surf + 1.05f, surf + 1.65f);
                            int key = ((z / 2) * bw + (x / 2)) * 8 + d * 2 + level;
                            if (taken[key] != 0) continue;
                            taken[key] = 1;
                            var nc = map.Cells[n];
                            float res = TacticalMap.MaterialResistance(nc.Material == SurfaceMaterial.None ? nc.GroundMaterial : nc.Material);
                            list.Add(new CoverPoint
                            {
                                Position = new float3(x + 0.5f + Dirs[d].x * 0.15f, surf, z + 0.5f + Dirs[d].y * 0.15f),
                                Normal = new float2(Dirs[d].x, Dirs[d].y),
                                Level = level,
                                High = (byte)(standCover >= 0.85f ? 1 : 0),
                                Protection = math.saturate(res / 1.6f),
                            });
                        }
                    }
                }
            taken.Dispose();

            var db = new CoverDatabase
            {
                CellSize = gridCell,
                GridW = (int)math.ceil(map.Width / gridCell),
                GridD = (int)math.ceil(map.Depth / gridCell),
                Count = list.Length,
            };
            db.Points = new NativeArray<CoverPoint>(list.Length, allocator);
            db.Owner = new NativeArray<int>(list.Length, allocator);
            db.Items = new NativeArray<int>(list.Length, allocator);
            db.CellStart = new NativeArray<int>(db.GridW * db.GridD + 1, allocator);
            var counts = new NativeArray<int>(db.GridW * db.GridD, Allocator.Temp);
            for (int k = 0; k < list.Length; k++)
            {
                db.Points[k] = list[k];
                db.Owner[k] = -1;
                counts[CellOf(db, list[k].Position)] += 1;
            }
            int sum = 0;
            for (int c = 0; c < counts.Length; c++) { db.CellStart[c] = sum; sum += counts[c]; counts[c] = db.CellStart[c]; }
            db.CellStart[counts.Length] = sum;
            for (int k = 0; k < list.Length; k++)
            {
                int c = CellOf(db, list[k].Position);
                db.Items[counts[c]] = k;
                counts[c] += 1;
            }
            counts.Dispose();
            list.Dispose();
            return db;
        }

        static int CellOf(in CoverDatabase db, float3 p)
        {
            int cx = math.clamp((int)(p.x / db.CellSize), 0, db.GridW - 1);
            int cz = math.clamp((int)(p.z / db.CellSize), 0, db.GridD - 1);
            return cz * db.GridW + cx;
        }
    }
}
