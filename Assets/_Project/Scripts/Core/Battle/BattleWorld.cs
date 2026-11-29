using Unity.Collections;
using Unity.Mathematics;

namespace Attrition.Simulation
{
    /// <summary>
    /// The complete, authoritative state of a battle: static world data + one record per soldier in dense
    /// component tables (index == soldier id) + shared battle state. Unmanaged, so it can live inside an ECS
    /// singleton and be processed by Burst jobs; presentation only ever reads snapshots of it.
    /// </summary>
    public struct BattleWorld
    {
        public const int MaxContacts = 6;
        public const int MaxPathPoints = 24;
        public const int MaxShotsPerTick = 2;
        public const int SquadContactSlots = 8;
        public const float SectorSize = 100f;
        public const int DynamicFieldsPerTeam = 4;

        public SimConfig Config;
        public int SoldierCount;
        public int SquadCount;

        // ---- static world
        [ReadOnly] public NativeArray<WeaponStats> Weapons;   // static after load
        public TacticalMap Map;
        public NavGraph Nav;
        public FlowFieldSet Flow;
        public CoverDatabase Cover;
        public NativeArray<StrategicPoint> Objectives;
        public NativeArray<SupplyCrate> Crates;
        public int BaseObjectiveBlue, BaseObjectiveRed;
        public int DynamicFieldStart;     // first flow field index reserved for commanders

        // ---- soldier component tables
        public NativeArray<SoldierIdentity> Identity;
        public NativeArray<SoldierKinematics> Kinematics;
        public NativeArray<SoldierHealth> Health;
        public NativeArray<Wound> Wounds;                 // SoldierCount * BodyZone.Count
        public NativeArray<SoldierStamina> Stamina;
        public NativeArray<SoldierMorale> Morale;
        public NativeArray<SoldierCombat> Combat;
        public NativeArray<SoldierBrain> Brain;
        public NativeArray<SoldierNav> NavState;
        public NativeArray<PathPoint> Paths;              // SoldierCount * MaxPathPoints
        public NativeArray<Contact> Contacts;             // SoldierCount * MaxContacts
        public NativeArray<SoldierLod> Lod;
        public NativeArray<ShotRequest> ShotRequests;     // SoldierCount * MaxShotsPerTick
        public NativeArray<InteractionRequest> Interactions;

        // ---- per tick snapshots (read by parallel jobs instead of the live tables they write)
        public NativeArray<SoldierSnapshot> Snapshot;
        public NativeArray<byte> SimTierSnapshot;

        // ---- shared battle state
        public SpatialGrid Grid;
        public NativeArray<int> GridScratch;
        public NativeArray<SquadState> Squads;
        public NativeArray<SquadContact> SquadContacts;  // SquadCount * SquadContactSlots
        public NativeArray<TeamState> Teams;              // 2
        public NativeArray<SectorIntel> Intel;            // 2 * sectors
        public int SectorsX, SectorsZ;
        public NativeArray<NoiseCell> Noise;              // 2 * noise cells (layer = shooter team)
        public int NoiseX, NoiseZ;
        public NativeArray<DroppedWeapon> Drops;
        public NativeArray<Projectile> Projectiles;
        public NativeArray<int> ProjectileCursor;         // [0] next slot to try, [1] generation counter
        public NativeList<SimEvent> Events;
        public NativeArray<MatchState> Match;             // length 1
        public NativeArray<ViewContext> View;             // length 1
        public NativeArray<PlayerInput> Player;           // length 1
        public NativeArray<BattleStatsBucket> Timeline;   // 10 s buckets
        public NativeArray<SoldierRenderState> Render;

        // ---- scratch for single-threaded jobs
        public PathScratch PathScratch;
        public MinHeap FlowHeap;
        public NativeArray<FlowRequest> FlowRequests;     // commanders' dynamic flow field requests
        public NativeArray<int> FlowState;                // incremental builder state
        public NativeArray<float> FlowScratch;

        public void Dispose()
        {
            if (Weapons.IsCreated) Weapons.Dispose();
            Map.Dispose(); Nav.Dispose(); Flow.Dispose(); Cover.Dispose();
            if (Objectives.IsCreated) Objectives.Dispose();
            if (Crates.IsCreated) Crates.Dispose();
            if (Identity.IsCreated) Identity.Dispose();
            if (Kinematics.IsCreated) Kinematics.Dispose();
            if (Health.IsCreated) Health.Dispose();
            if (Wounds.IsCreated) Wounds.Dispose();
            if (Stamina.IsCreated) Stamina.Dispose();
            if (Morale.IsCreated) Morale.Dispose();
            if (Combat.IsCreated) Combat.Dispose();
            if (Brain.IsCreated) Brain.Dispose();
            if (NavState.IsCreated) NavState.Dispose();
            if (Paths.IsCreated) Paths.Dispose();
            if (Contacts.IsCreated) Contacts.Dispose();
            if (Lod.IsCreated) Lod.Dispose();
            if (ShotRequests.IsCreated) ShotRequests.Dispose();
            if (Interactions.IsCreated) Interactions.Dispose();
            if (Snapshot.IsCreated) Snapshot.Dispose();
            if (SimTierSnapshot.IsCreated) SimTierSnapshot.Dispose();
            Grid.Dispose();
            if (GridScratch.IsCreated) GridScratch.Dispose();
            if (Squads.IsCreated) Squads.Dispose();
            if (SquadContacts.IsCreated) SquadContacts.Dispose();
            if (Teams.IsCreated) Teams.Dispose();
            if (Intel.IsCreated) Intel.Dispose();
            if (Noise.IsCreated) Noise.Dispose();
            if (Drops.IsCreated) Drops.Dispose();
            if (Projectiles.IsCreated) Projectiles.Dispose();
            if (ProjectileCursor.IsCreated) ProjectileCursor.Dispose();
            if (Events.IsCreated) Events.Dispose();
            if (Match.IsCreated) Match.Dispose();
            if (View.IsCreated) View.Dispose();
            if (Player.IsCreated) Player.Dispose();
            if (Timeline.IsCreated) Timeline.Dispose();
            if (Render.IsCreated) Render.Dispose();
            PathScratch.Dispose();
            FlowHeap.Dispose();
            if (FlowRequests.IsCreated) FlowRequests.Dispose();
            if (FlowState.IsCreated) FlowState.Dispose();
            if (FlowScratch.IsCreated) FlowScratch.Dispose();
        }

        public int SectorIndex(float3 p)
        {
            int sx = math.clamp((int)(p.x / SectorSize), 0, SectorsX - 1);
            int sz = math.clamp((int)(p.z / SectorSize), 0, SectorsZ - 1);
            return sz * SectorsX + sx;
        }

        public int NoiseIndex(float3 p, float cellSize)
        {
            int nx = math.clamp((int)(p.x / cellSize), 0, NoiseX - 1);
            int nz = math.clamp((int)(p.z / cellSize), 0, NoiseZ - 1);
            return nz * NoiseX + nx;
        }

        public static TeamId Enemy(TeamId t) => t == TeamId.Blue ? TeamId.Red : TeamId.Blue;
    }
}
