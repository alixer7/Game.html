using Unity.Collections;
using Unity.Mathematics;

namespace Attrition.Simulation
{
    /// <summary>
    /// One 1 m x 1 m column of the battlefield. Heights are absolute, in centimetres.
    /// A column can contain up to two solid spans above the ground (e.g. wall below + lintel above a window,
    /// or an upper-floor slab + a roof). This "2.5D multi-span" model is what every soldier — near or far,
    /// player or AI — uses for line of sight, ballistics, cover and navigation, so distance from the player
    /// never changes the rules.
    /// </summary>
    public struct MapCell
    {
        public ushort Ground;
        public ushort S0Lo, S0Hi;
        public ushort S1Lo, S1Hi;
        public ushort Flags;
        public SurfaceMaterial Material;   // material of the spans
        public byte VegDensity;           // 0..255 concealment density below VegTop
        public byte VegTop;               // decimetres above ground
        public SurfaceMaterial GroundMaterial;

        public bool HasSpan0 => S0Hi > S0Lo;
        public bool HasSpan1 => S1Hi > S1Lo;
    }

    public struct RayHit
    {
        public float T;                    // 0..1 along the segment, 1 = no hit
        public float3 Position;
        public float3 Normal;
        public SurfaceMaterial Material;
        public byte Penetrated;            // number of solid cells the bullet went through before stopping / exiting
        public float FirstPenetrationT;    // segment parameter of the first penetrated obstacle (1 = none)
    }

    public struct TacticalMap
    {
        public int Width;                  // cells along X
        public int Depth;                  // cells along Z
        [ReadOnly] public NativeArray<MapCell> Cells;   // static after load: read-only in every job

        public const float CellSize = 1f;
        public const float HeightScale = 0.01f;
        public const float MaxStepHeight = 0.6f;
        public const float StandClearance = 1.85f;
        public const float WaterWadeDepth = 0.6f;

        public TacticalMap(int width, int depth, Allocator allocator)
        {
            Width = width;
            Depth = depth;
            Cells = new NativeArray<MapCell>(width * depth, allocator);
        }

        public void Dispose() { if (Cells.IsCreated) Cells.Dispose(); }

        public bool InBounds(int x, int z) => x >= 0 && z >= 0 && x < Width && z < Depth;
        public int Index(int x, int z) => z * Width + x;
        public int2 CellOf(float3 p) => new int2((int)math.floor(p.x), (int)math.floor(p.z));
        public int2 CellOf(float2 p) => new int2((int)math.floor(p.x), (int)math.floor(p.y));
        public int IndexOf(float3 p)
        {
            int2 c = CellOf(p);
            return InBounds(c.x, c.y) ? Index(c.x, c.y) : -1;
        }
        public float3 CellCenter(int x, int z, byte level)
        {
            int i = Index(x, z);
            return new float3(x + 0.5f, SurfaceHeight(i, level), z + 0.5f);
        }

        public float Ground(int idx) => Cells[idx].Ground * HeightScale;

        public ushort FlagsAt(float3 p)
        {
            int i = IndexOf(p);
            return i < 0 ? (ushort)0 : Cells[i].Flags;
        }

        /// <summary>Height a soldier stands at in this column for the given navigation level.</summary>
        public float SurfaceHeight(int idx, byte level)
        {
            var c = Cells[idx];
            if (level == 0) return c.Ground * HeightScale;
            return c.S0Hi * HeightScale;
        }

        /// <summary>Smoothed (bilinear) ground height for level 0, exact slab height for level 1.</summary>
        public float SampleSurface(float3 p, byte level)
        {
            int2 c = CellOf(p);
            c.x = math.clamp(c.x, 0, Width - 1);
            c.y = math.clamp(c.y, 0, Depth - 1);
            int idx = Index(c.x, c.y);
            if (level != 0) return Cells[idx].S0Hi * HeightScale;
            // bilinear over cell centres, only between neighbours whose ground is continuous
            float fx = p.x - 0.5f, fz = p.z - 0.5f;
            int x0 = math.clamp((int)math.floor(fx), 0, Width - 1), z0 = math.clamp((int)math.floor(fz), 0, Depth - 1);
            int x1 = math.min(x0 + 1, Width - 1), z1 = math.min(z0 + 1, Depth - 1);
            float tx = math.saturate(fx - x0), tz = math.saturate(fz - z0);
            float h00 = Ground(Index(x0, z0)), h10 = Ground(Index(x1, z0)), h01 = Ground(Index(x0, z1)), h11 = Ground(Index(x1, z1));
            float self = Ground(idx);
            // reject discontinuities (kerbs, canal walls): fall back to the own cell
            if (math.abs(h00 - self) > MaxStepHeight || math.abs(h10 - self) > MaxStepHeight ||
                math.abs(h01 - self) > MaxStepHeight || math.abs(h11 - self) > MaxStepHeight)
                return self;
            return math.lerp(math.lerp(h00, h10, tx), math.lerp(h01, h11, tx), tz);
        }

        public bool IsWalkable(int idx, byte level)
        {
            ushort f = Cells[idx].Flags;
            return level == 0 ? (f & CellFlags.Walk0) != 0 : (f & CellFlags.Walk1) != 0;
        }

        public bool IsWalkable(int x, int z, byte level) => InBounds(x, z) && IsWalkable(Index(x, z), level);

        public bool IsWater(int idx) => (Cells[idx].Flags & CellFlags.Water) != 0;

        /// <summary>True if a soldier can walk directly from cell a to adjacent cell b on the same level.</summary>
        public bool CanStep(int a, int b, byte level)
        {
            if (!IsWalkable(a, level) || !IsWalkable(b, level)) return false;
            return math.abs(SurfaceHeight(a, level) - SurfaceHeight(b, level)) <= MaxStepHeight;
        }

        /// <summary>Height of the highest solid obstacle top in a column that is below `below` (for cover tests).</summary>
        public float ObstacleTop(int idx)
        {
            var c = Cells[idx];
            float top = 0f;
            if (c.HasSpan0) top = c.S0Hi * HeightScale;
            if (c.HasSpan1) top = c.S1Hi * HeightScale;
            return top;
        }

        public static float MaterialResistance(SurfaceMaterial m)
        {
            switch (m)
            {
                case SurfaceMaterial.Wood: return 0.35f;
                case SurfaceMaterial.Metal: return 0.45f;   // thin sheet metal (containers, sheds)
                case SurfaceMaterial.Brick: return 1.6f;
                case SurfaceMaterial.Concrete: return 2.4f;
                case SurfaceMaterial.Sandbag: return 3.0f;
                case SurfaceMaterial.Rock: return 5f;
                case SurfaceMaterial.Earth: return 5f;
                default: return 1f;
            }
        }

        /// <summary>
        /// Visual line of sight. Returns transmission in [0,1]: 0 = blocked by solid geometry or terrain,
        /// values below 1 = partially concealed by vegetation.
        /// </summary>
        public float Visibility(float3 from, float3 to, float vegOpacityPerMeter)
        {
            float3 d = to - from;
            float lenXZ = math.sqrt(d.x * d.x + d.z * d.z);
            if (lenXZ < 1e-4f) return 1f;

            int x = (int)math.floor(from.x), z = (int)math.floor(from.z);
            int ex = (int)math.floor(to.x), ez = (int)math.floor(to.z);
            int stepX = d.x > 0 ? 1 : -1, stepZ = d.z > 0 ? 1 : -1;
            float invX = math.abs(d.x) > 1e-6f ? 1f / math.abs(d.x) : 1e9f;
            float invZ = math.abs(d.z) > 1e-6f ? 1f / math.abs(d.z) : 1e9f;
            float tMaxX = (d.x > 0 ? (x + 1 - from.x) : (from.x - x)) * invX;
            float tMaxZ = (d.z > 0 ? (z + 1 - from.z) : (from.z - z)) * invZ;
            float tDeltaX = invX, tDeltaZ = invZ;

            float transmission = 1f;
            float tEnter = 0f;
            int guard = 0;
            int maxSteps = (int)(lenXZ * 2f) + 4;
            while (guard++ < maxSteps)
            {
                float tExit = math.min(math.min(tMaxX, tMaxZ), 1f);
                if (!InBounds(x, z)) return 0f;
                var c = Cells[Index(x, z)];
                float y0 = from.y + d.y * tEnter, y1 = from.y + d.y * tExit;
                float lo = math.min(y0, y1), hi = math.max(y0, y1);
                bool endpointCell = guard == 1 || (x == ex && z == ez);

                float g = c.Ground * HeightScale;
                if (!endpointCell && lo < g - 0.05f) return 0f;
                if (c.HasSpan0 && lo < c.S0Hi * HeightScale && hi > c.S0Lo * HeightScale) return 0f;
                if (c.HasSpan1 && lo < c.S1Hi * HeightScale && hi > c.S1Lo * HeightScale) return 0f;
                if (c.VegDensity > 0)
                {
                    float vegTop = g + c.VegTop * 0.1f;
                    if (lo < vegTop)
                    {
                        float segLen = (tExit - tEnter) * lenXZ;
                        float frac = hi > lo ? math.saturate((vegTop - lo) / (hi - lo)) : 1f;
                        transmission *= math.exp(-(c.VegDensity / 255f) * vegOpacityPerMeter * segLen * frac);
                        if (transmission < 0.04f) return 0f;
                    }
                }

                if ((x == ex && z == ez) || tExit >= 1f) break;
                tEnter = tExit;
                if (tMaxX < tMaxZ) { x += stepX; tMaxX += tDeltaX; }
                else { z += stepZ; tMaxZ += tDeltaZ; }
            }
            return transmission;
        }

        /// <summary>
        /// Traces a bullet segment through the map. Solid spans consume penetration according to their material;
        /// returns the first point where the bullet is stopped (T &lt; 1) or T = 1 if it flew through.
        /// </summary>
        public RayHit TraceBullet(float3 from, float3 to, ref float penetration)
        {
            var hit = new RayHit { T = 1f, Position = to, Normal = new float3(0, 1, 0), Material = SurfaceMaterial.None, FirstPenetrationT = 1f };
            float3 d = to - from;
            float lenXZ = math.sqrt(d.x * d.x + d.z * d.z);
            float len3 = math.length(d);
            if (len3 < 1e-5f) return hit;

            int x = (int)math.floor(from.x), z = (int)math.floor(from.z);
            int ex = (int)math.floor(to.x), ez = (int)math.floor(to.z);
            int stepX = d.x > 0 ? 1 : -1, stepZ = d.z > 0 ? 1 : -1;
            float invX = math.abs(d.x) > 1e-6f ? 1f / math.abs(d.x) : 1e9f;
            float invZ = math.abs(d.z) > 1e-6f ? 1f / math.abs(d.z) : 1e9f;
            float tMaxX = (d.x > 0 ? (x + 1 - from.x) : (from.x - x)) * invX;
            float tMaxZ = (d.z > 0 ? (z + 1 - from.z) : (from.z - z)) * invZ;
            float tEnter = 0f;
            int lastAxis = -1; // 0 = x face, 1 = z face
            int guard = 0;
            int maxSteps = (int)(lenXZ * 2f) + 4;
            while (guard++ < maxSteps)
            {
                float tExit = math.min(math.min(tMaxX, tMaxZ), 1f);
                if (!InBounds(x, z))
                {
                    hit.T = tEnter; hit.Position = from + d * tEnter; hit.Material = SurfaceMaterial.None;
                    return hit;
                }
                var c = Cells[Index(x, z)];
                float y0 = from.y + d.y * tEnter, y1 = from.y + d.y * tExit;
                float lo = math.min(y0, y1), hi = math.max(y0, y1);
                float g = c.Ground * HeightScale;
                bool water = (c.Flags & CellFlags.Water) != 0;
                float waterTop = g + WaterWadeDepth;

                // ground / water surface
                float groundTop = water ? waterTop : g;
                if (lo < groundTop)
                {
                    float tHit = tEnter;
                    if (math.abs(d.y) > 1e-5f && y0 >= groundTop) tHit = math.clamp(tEnter + (groundTop - y0) / d.y, tEnter, tExit);
                    hit.T = tHit; hit.Position = from + d * tHit;
                    hit.Normal = (y0 >= groundTop) ? new float3(0, 1, 0) : FaceNormal(lastAxis, stepX, stepZ);
                    hit.Material = water ? SurfaceMaterial.Water : c.GroundMaterial;
                    return hit;
                }

                bool solid0 = c.HasSpan0 && lo < c.S0Hi * HeightScale && hi > c.S0Lo * HeightScale;
                bool solid1 = c.HasSpan1 && lo < c.S1Hi * HeightScale && hi > c.S1Lo * HeightScale;
                if (solid0 || solid1)
                {
                    float segLen = (tExit - tEnter) * len3;
                    float cost = MaterialResistance(c.Material) * math.max(segLen, 0.25f);
                    if (penetration < cost)
                    {
                        hit.T = tEnter; hit.Position = from + d * tEnter;
                        // entering from above/below a slab rather than through a side face
                        float spanTop = solid1 ? c.S1Hi * HeightScale : c.S0Hi * HeightScale;
                        float spanBot = solid1 ? c.S1Lo * HeightScale : c.S0Lo * HeightScale;
                        if (y0 >= spanTop - 0.02f) hit.Normal = new float3(0, 1, 0);
                        else if (y0 <= spanBot + 0.02f) hit.Normal = new float3(0, -1, 0);
                        else hit.Normal = FaceNormal(lastAxis, stepX, stepZ);
                        hit.Material = c.Material;
                        penetration = 0f;
                        return hit;
                    }
                    penetration -= cost;
                    if (hit.Penetrated == 0) hit.FirstPenetrationT = tEnter;
                    hit.Penetrated++;
                }

                if ((x == ex && z == ez) || tExit >= 1f) break;
                tEnter = tExit;
                if (tMaxX < tMaxZ) { x += stepX; tMaxX += 1f * invX; lastAxis = 0; }
                else { z += stepZ; tMaxZ += 1f * invZ; lastAxis = 1; }
            }
            return hit;
        }

        static float3 FaceNormal(int axis, int stepX, int stepZ)
        {
            if (axis == 0) return new float3(-stepX, 0, 0);
            if (axis == 1) return new float3(0, 0, -stepZ);
            return new float3(0, 1, 0);
        }

        /// <summary>Coverage of a vertical interval [y0,y1] by solid spans/terrain in a column (0..1). Used for cover quality.</summary>
        public float SolidCoverage(int idx, float y0, float y1)
        {
            var c = Cells[idx];
            float len = y1 - y0;
            if (len <= 0f) return 0f;
            float covered = 0f;
            float g = c.Ground * HeightScale;
            if (g > y0) covered += math.min(g, y1) - y0;
            if (c.HasSpan0) covered += math.max(0f, math.min(y1, c.S0Hi * HeightScale) - math.max(y0, c.S0Lo * HeightScale));
            if (c.HasSpan1) covered += math.max(0f, math.min(y1, c.S1Hi * HeightScale) - math.max(y0, c.S1Lo * HeightScale));
            return math.saturate(covered / len);
        }
    }
}
