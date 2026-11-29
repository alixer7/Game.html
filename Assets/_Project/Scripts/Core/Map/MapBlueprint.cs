using System.Collections.Generic;
using Unity.Mathematics;

namespace Attrition.Simulation
{
    // =====================================================================================
    // Authored description of the battlefield. The SAME blueprint produces
    //   1) the TacticalMap used by the simulation (MapRasterizer), and
    //   2) the Unity greybox / art layout (Editor: BattlefieldBuilder),
    // so what the player sees and what the simulation reasons about cannot drift apart.
    // Managed types are fine here: the blueprint is only used at load time, never inside jobs.
    // =====================================================================================

    public enum Side : byte { North = 0, East = 1, South = 2, West = 3 }

    public struct Opening
    {
        public Side Side;
        public float Offset;      // metres from the min corner along the wall
        public float Width;
        public float Bottom;      // metres above the storey floor (0 = door)
        public float Top;
        public byte Storey;       // 0 ground floor, 1 upper floor
    }

    public sealed class BuildingDef
    {
        public string Name;
        public float2 Min, Max;           // footprint (axis aligned)
        public int Storeys = 1;           // 1 or 2
        public float StoreyHeight = 3.2f;
        public SurfaceMaterial Material = SurfaceMaterial.Brick;
        public bool RoofAccessible;       // flat roof walkable (ladder required)
        public Side LadderSide = Side.North;
        public float LadderOffset = 2f;   // along the side
        public float2 StairsAt;           // interior stairs cell (2 storeys)
        public bool Ruined;               // no roof, partially collapsed walls
        public bool Mirrored;             // 180° copy of another building (ruins / ladders generated as an exact mirror)
        public uint PairSeed;             // shared by both buildings of a mirrored pair
        public List<Opening> Openings = new List<Opening>();
    }

    public struct WallDef
    {
        public bool Mirrored;     // set on the 180° copy: rasterised as an exact mirror image
        public float2 A, B;
        public float Height;
        public float Thickness;
        public SurfaceMaterial Material;
        public bool Climbable;
    }

    public struct HedgeDef
    {
        public bool Mirrored;     // set on the 180° copy: rasterised as an exact mirror image
        public float2 A, B;
        public float Height;
        public float Width;
        public float Density;   // 0..1
    }

    public struct VegetationPatch
    {
        public float2 Min, Max;
        public float Height;    // m
        public float Density;   // 0..1
    }

    public struct ForestDef
    {
        public bool Mirrored;     // set on the 180° copy: rasterised as an exact mirror image
        public float2 Center;
        public float Radius;
        public float TreesPerHectare;
        public float UndergrowthDensity;
        public uint Seed;
    }

    public struct RockDef
    {
        public float2 Center;
        public float Radius;
        public float Height;
    }

    public struct BoxDef // containers, crates stacks, fuel tanks, market stalls...
    {
        public float2 Min, Max;
        public float Height;
        public float BaseOffset;      // > 0 for floating slabs (tower platforms, bridges)
        public SurfaceMaterial Material;
        public bool WalkableTop;
        public bool Climbable;
        public bool SlabOnly;         // only a thin slab at the top (tower platform / bridge deck)
    }

    public struct HillDef
    {
        public float2 Center;
        public float2 Radius;         // elliptical
        public float Height;
        public float Sharpness;       // 1 = gaussian, >1 flatter top / steeper sides
    }

    public struct RoadDef
    {
        public float2 A, B;
        public float Width;
    }

    public struct WaterDef // canal / ponds: carved below the surrounding ground
    {
        public float2 Min, Max;
        public float BankDrop;        // ground lowered by this (m)
    }

    public struct FlattenDef
    {
        public float2 Min, Max;
        public float Height;
        public float Blend;
    }

    public struct LadderDef
    {
        public float2 Bottom;         // ground cell
        public float2 Top;            // platform cell
    }

    public struct ObjectiveDef
    {
        public string Name;
        public float2 Position;
        public float Radius;
        public float Value;
        public byte PreferUpperLevel;
    }

    public struct CrateDef
    {
        public TeamId Team;
        public float2 Position;
        public float Supply;
    }

    public struct SpawnZoneDef
    {
        public TeamId Team;
        public float2 Min, Max;
        public float FacingYaw;
    }

    public sealed class MapBlueprint
    {
        public string Name;
        public int Width = 1000, Depth = 1000;
        public float BaseHeight = 10f;
        public readonly List<HillDef> Hills = new List<HillDef>();
        public readonly List<FlattenDef> Flatten = new List<FlattenDef>();
        public readonly List<WaterDef> Water = new List<WaterDef>();
        public readonly List<RoadDef> Roads = new List<RoadDef>();
        public readonly List<VegetationPatch> Fields = new List<VegetationPatch>();
        public readonly List<ForestDef> Forests = new List<ForestDef>();
        public readonly List<HedgeDef> Hedges = new List<HedgeDef>();
        public readonly List<WallDef> Walls = new List<WallDef>();
        public readonly List<RockDef> Rocks = new List<RockDef>();
        public readonly List<BoxDef> Boxes = new List<BoxDef>();
        public readonly List<BuildingDef> Buildings = new List<BuildingDef>();
        public readonly List<LadderDef> Ladders = new List<LadderDef>();
        public readonly List<ObjectiveDef> Objectives = new List<ObjectiveDef>();
        public readonly List<CrateDef> Crates = new List<CrateDef>();
        public readonly List<SpawnZoneDef> SpawnZones = new List<SpawnZoneDef>();

        // ---- point-symmetric authoring helpers (180° rotation around the map centre) ----
        public float2 Mirror(float2 p) => new float2(Width - p.x, Depth - p.y);
        void MirrorRect(float2 min, float2 max, out float2 mMin, out float2 mMax)
        {
            mMin = new float2(Width - max.x, Depth - max.y);
            mMax = new float2(Width - min.x, Depth - min.y);
        }
        static Side Opposite(Side s) => (Side)(((int)s + 2) % 4);

        public void AddHillPair(HillDef h) { Hills.Add(h); h.Center = Mirror(h.Center); Hills.Add(h); }
        public void AddRoadPair(RoadDef r) { Roads.Add(r); r.A = Mirror(r.A); r.B = Mirror(r.B); Roads.Add(r); }
        public void AddFieldPair(VegetationPatch v) { Fields.Add(v); MirrorRect(v.Min, v.Max, out v.Min, out v.Max); Fields.Add(v); }
        public void AddForestPair(ForestDef f) { Forests.Add(f); f.Center = Mirror(f.Center); f.Mirrored = true; Forests.Add(f); }
        public void AddHedgePair(HedgeDef h) { Hedges.Add(h); h.A = Mirror(h.A); h.B = Mirror(h.B); h.Mirrored = true; Hedges.Add(h); }
        public void AddWallPair(WallDef w) { Walls.Add(w); w.A = Mirror(w.A); w.B = Mirror(w.B); w.Mirrored = true; Walls.Add(w); }
        public void AddRockPair(RockDef r) { Rocks.Add(r); r.Center = Mirror(r.Center); Rocks.Add(r); }
        public void AddBoxPair(BoxDef b) { Boxes.Add(b); MirrorRect(b.Min, b.Max, out b.Min, out b.Max); Boxes.Add(b); }
        public void AddFlattenPair(FlattenDef f) { Flatten.Add(f); MirrorRect(f.Min, f.Max, out f.Min, out f.Max); Flatten.Add(f); }
        public void AddWaterPair(WaterDef w) { Water.Add(w); MirrorRect(w.Min, w.Max, out w.Min, out w.Max); Water.Add(w); }
        public void AddLadderPair(LadderDef l) { Ladders.Add(l); l.Bottom = Mirror(l.Bottom); l.Top = Mirror(l.Top); Ladders.Add(l); }
        public void AddObjectivePair(ObjectiveDef o, string mirroredName)
        { Objectives.Add(o); o.Position = Mirror(o.Position); o.Name = mirroredName; Objectives.Add(o); }
        public void AddCratePair(CrateDef c)
        { Crates.Add(c); c.Position = Mirror(c.Position); c.Team = c.Team == TeamId.Blue ? TeamId.Red : TeamId.Blue; Crates.Add(c); }

        public void AddBuildingPair(BuildingDef b, string mirroredName)
        {
            Buildings.Add(b);
            var m = new BuildingDef
            {
                Name = mirroredName, Storeys = b.Storeys, StoreyHeight = b.StoreyHeight, Material = b.Material,
                RoofAccessible = b.RoofAccessible, LadderSide = Opposite(b.LadderSide), Ruined = b.Ruined,
                Mirrored = true,
            };
            b.PairSeed = (uint)(b.Name ?? "building").GetHashCode() | 1u;
            m.PairSeed = b.PairSeed;
            MirrorRect(b.Min, b.Max, out m.Min, out m.Max);
            float sizeX = b.Max.x - b.Min.x, sizeZ = b.Max.y - b.Min.y;
            m.LadderOffset = (b.LadderSide == Side.North || b.LadderSide == Side.South ? sizeX : sizeZ) - b.LadderOffset;
            m.StairsAt = Mirror(b.StairsAt);
            foreach (var o in b.Openings)
            {
                var mo = o;
                mo.Side = Opposite(o.Side);
                float len = (o.Side == Side.North || o.Side == Side.South) ? sizeX : sizeZ;
                mo.Offset = len - o.Offset - o.Width;
                m.Openings.Add(mo);
            }
            Buildings.Add(m);
        }
    }
}
