using Unity.Collections;
using Unity.Mathematics;

namespace Attrition.Simulation
{
    /// <summary>
    /// Uniform grid over the battlefield rebuilt every simulation tick with a counting sort (O(N), no allocations).
    /// Used for every proximity query (perception candidates, separation, bullet vs soldier, morale events),
    /// so no system ever compares every soldier with every other soldier.
    /// </summary>
    public struct SpatialGrid
    {
        public float CellSize;
        public int Width, Depth;
        [NativeDisableParallelForRestriction] public NativeArray<int> CellStart;   // Width*Depth + 1 prefix sums
        [NativeDisableParallelForRestriction] public NativeArray<int> Items;       // soldier ids sorted by cell
        [NativeDisableParallelForRestriction] public NativeArray<int> ItemCell;    // per soldier cell index (-1 = not inserted)
        public int ItemCount;

        public SpatialGrid(float worldWidth, float worldDepth, float cellSize, int capacity, Allocator allocator)
        {
            CellSize = cellSize;
            Width = (int)math.ceil(worldWidth / cellSize);
            Depth = (int)math.ceil(worldDepth / cellSize);
            CellStart = new NativeArray<int>(Width * Depth + 1, allocator);
            Items = new NativeArray<int>(capacity, allocator);
            ItemCell = new NativeArray<int>(capacity, allocator);
            ItemCount = 0;
        }

        public void Dispose()
        {
            if (CellStart.IsCreated) CellStart.Dispose();
            if (Items.IsCreated) Items.Dispose();
            if (ItemCell.IsCreated) ItemCell.Dispose();
        }

        public int CellIndex(float3 p)
        {
            int cx = math.clamp((int)(p.x / CellSize), 0, Width - 1);
            int cz = math.clamp((int)(p.z / CellSize), 0, Depth - 1);
            return cz * Width + cx;
        }

        /// <summary>Inclusive cell range covering a circle.</summary>
        public void CellRange(float2 center, float radius, out int x0, out int z0, out int x1, out int z1)
        {
            x0 = math.clamp((int)((center.x - radius) / CellSize), 0, Width - 1);
            z0 = math.clamp((int)((center.y - radius) / CellSize), 0, Depth - 1);
            x1 = math.clamp((int)((center.x + radius) / CellSize), 0, Width - 1);
            z1 = math.clamp((int)((center.y + radius) / CellSize), 0, Depth - 1);
        }

        public int Start(int cell) => CellStart[cell];
        public int End(int cell) => CellStart[cell + 1];
    }

    public static class SpatialGridBuilder
    {
        /// <summary>
        /// Rebuilds the grid. `include[i] != 0` selects soldiers to insert (alive ones).
        /// `counts` must be a scratch array of Width*Depth ints.
        /// </summary>
        public static void Build(ref SpatialGrid grid, NativeArray<SoldierKinematics> kin, NativeArray<SoldierHealth> health,
            NativeArray<int> counts)
        {
            int cells = grid.Width * grid.Depth;
            for (int c = 0; c < cells; c++) counts[c] = 0;
            int n = kin.Length;
            for (int i = 0; i < n; i++)
            {
                if (health[i].Alive == 0) { grid.ItemCell[i] = -1; continue; }
                int cell = grid.CellIndex(kin[i].Position);
                grid.ItemCell[i] = cell;
                counts[cell] = counts[cell] + 1;
            }
            int sum = 0;
            for (int c = 0; c < cells; c++)
            {
                grid.CellStart[c] = sum;
                sum += counts[c];
                counts[c] = grid.CellStart[c]; // reuse as write cursor
            }
            grid.CellStart[cells] = sum;
            grid.ItemCount = sum;
            for (int i = 0; i < n; i++)
            {
                int cell = grid.ItemCell[i];
                if (cell < 0) continue;
                int w = counts[cell];
                grid.Items[w] = i;
                counts[cell] = w + 1;
            }
        }
    }
}
