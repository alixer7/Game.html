using Unity.Collections;
using Unity.Mathematics;

namespace Attrition.Simulation
{
    public struct BattleSetup
    {
        public TeamId PlayerTeam;
        public byte PlayerWeapon;      // chosen before the match (0..7)
        public bool HasPlayer;         // false for headless AI-vs-AI runs
        public uint Seed;
    }

    /// <summary>Builds a ready-to-run BattleWorld: static world data, flow fields, and 2 x 250 soldiers deployed in mirrored squads.</summary>
    public static class BattleFactory
    {
        public static BattleWorld Create(RasterizedMap raster, SimConfig config, BattleSetup setup, Allocator allocator)
        {
            var bp = raster.Blueprint;
            var w = new BattleWorld { Config = config };
            config.Battle.Seed = setup.Seed;
            w.Config = config;
            int perTeam = config.Battle.SoldiersPerTeam;
            int n = perTeam * 2;
            int squadSize = config.Battle.SquadSize;
            int squadsPerTeam = (perTeam + squadSize - 1) / squadSize;
            w.SoldierCount = n;
            w.SquadCount = squadsPerTeam * 2;

            // ---------------------------------------------------------------- static world
            w.Weapons = WeaponCatalog.CreateDefault(allocator);
            w.Map = raster.Map;
            w.Nav = NavGraphBuilder.Build(raster.Map, raster, allocator);
            w.Cover = CoverBuilder.Build(raster.Map, allocator);

            int objCount = bp.Objectives.Count, crateCount = bp.Crates.Count;
            int staticFields = objCount + crateCount;
            w.DynamicFieldStart = staticFields;
            w.Flow = new FlowFieldSet(staticFields + BattleWorld.DynamicFieldsPerTeam * 2, w.Nav.RegionCount, allocator);
            w.FlowHeap = new MinHeap(w.Nav.Edges.Length + w.Nav.RegionCount + 16, allocator);
            w.Objectives = new NativeArray<StrategicPoint>(objCount, allocator);
            for (int o = 0; o < objCount; o++)
            {
                var od = bp.Objectives[o];
                float3 pos = GroundPoint(raster.Map, od.Position);
                FlowFieldBuilder.Build(ref w.Flow, o, w.Nav, pos, od.Radius * 0.6f, od.PreferUpperLevel != 0 ? 1 : -1, ref w.FlowHeap);
                w.Objectives[o] = new StrategicPoint { Position = pos, Radius = od.Radius, Value = od.Value, PreferUpper = od.PreferUpperLevel, FlowField = (short)o };
                if (od.Name == "Base W") w.BaseObjectiveBlue = o;
                if (od.Name == "Base E") w.BaseObjectiveRed = o;
            }
            w.Crates = new NativeArray<SupplyCrate>(crateCount, allocator);
            for (int c = 0; c < crateCount; c++)
            {
                var cd = bp.Crates[c];
                float3 pos = GroundPoint(raster.Map, cd.Position);
                int field = objCount + c;
                FlowFieldBuilder.Build(ref w.Flow, field, w.Nav, pos, 3f, 0, ref w.FlowHeap);
                w.Crates[c] = new SupplyCrate { Position = pos, Team = cd.Team, Supply = cd.Supply, MaxSupply = cd.Supply, FlowField = (short)field };
            }

            // ---------------------------------------------------------------- tables
            w.Identity = new NativeArray<SoldierIdentity>(n, allocator);
            w.Kinematics = new NativeArray<SoldierKinematics>(n, allocator);
            w.Health = new NativeArray<SoldierHealth>(n, allocator);
            w.Wounds = new NativeArray<Wound>(n * MedicalModel.Zones, allocator);
            w.Stamina = new NativeArray<SoldierStamina>(n, allocator);
            w.Morale = new NativeArray<SoldierMorale>(n, allocator);
            w.Combat = new NativeArray<SoldierCombat>(n, allocator);
            w.Brain = new NativeArray<SoldierBrain>(n, allocator);
            w.NavState = new NativeArray<SoldierNav>(n, allocator);
            w.Paths = new NativeArray<PathPoint>(n * BattleWorld.MaxPathPoints, allocator);
            w.Contacts = new NativeArray<Contact>(n * BattleWorld.MaxContacts, allocator);
            w.Lod = new NativeArray<SoldierLod>(n, allocator);
            w.ShotRequests = new NativeArray<ShotRequest>(n * BattleWorld.MaxShotsPerTick, allocator);
            w.Interactions = new NativeArray<InteractionRequest>(n, allocator);
            w.Snapshot = new NativeArray<SoldierSnapshot>(n, allocator);
            w.SimTierSnapshot = new NativeArray<byte>(n, allocator);
            w.Render = new NativeArray<SoldierRenderState>(n, allocator);

            w.Grid = new SpatialGrid(bp.Width, bp.Depth, 20f, n, allocator); // 20 m divides the 1000 m map: mirrored cell boundaries
            w.GridScratch = new NativeArray<int>(w.Grid.Width * w.Grid.Depth, allocator);
            w.Squads = new NativeArray<SquadState>(w.SquadCount, allocator);
            w.SquadContacts = new NativeArray<SquadContact>(w.SquadCount * BattleWorld.SquadContactSlots, allocator);
            for (int q = 0; q < w.SquadContacts.Length; q++) w.SquadContacts[q] = new SquadContact { SoldierId = -1 };
            w.Teams = new NativeArray<TeamState>(2, allocator);
            w.SectorsX = (int)math.ceil(bp.Width / BattleWorld.SectorSize);
            w.SectorsZ = (int)math.ceil(bp.Depth / BattleWorld.SectorSize);
            w.Intel = new NativeArray<SectorIntel>(2 * w.SectorsX * w.SectorsZ, allocator);
            float noiseCell = config.Perception.NoiseCellSize;
            w.NoiseX = (int)math.ceil(bp.Width / noiseCell);
            w.NoiseZ = (int)math.ceil(bp.Depth / noiseCell);
            w.Noise = new NativeArray<NoiseCell>(2 * w.NoiseX * w.NoiseZ, allocator);
            for (int q = 0; q < w.Noise.Length; q++) w.Noise[q] = new NoiseCell { Source = -1, Time = -100f };
            w.Drops = new NativeArray<DroppedWeapon>(config.Battle.MaxDroppedWeapons, allocator);
            for (int q = 0; q < w.Drops.Length; q++) w.Drops[q] = new DroppedWeapon { ClaimedBy = -1, PreviousOwner = -1 };
            w.Projectiles = new NativeArray<Projectile>(config.Battle.MaxProjectiles, allocator);
            w.ProjectileCursor = new NativeArray<int>(2, allocator);
            w.Events = new NativeList<SimEvent>(4096, allocator);
            w.Match = new NativeArray<MatchState>(1, allocator);
            w.View = new NativeArray<ViewContext>(1, allocator);
            w.Player = new NativeArray<PlayerInput>(1, allocator);
            w.Timeline = new NativeArray<BattleStatsBucket>(720, allocator);
            w.PathScratch = new PathScratch(w.Nav.RegionCount, allocator);
            w.FlowRequests = new NativeArray<FlowRequest>(2 * BattleWorld.DynamicFieldsPerTeam, allocator);
            w.FlowState = new NativeArray<int>(3, allocator);
            w.FlowState[0] = -1;
            w.FlowScratch = new NativeArray<float>(w.Nav.RegionCount, allocator);

            // ---------------------------------------------------------------- squads & soldiers (mirrored pairs)
            var zoneBlue = FindZone(bp, TeamId.Blue);
            var rng = new Random(MathX.Hash(setup.Seed, 0xBA77u));
            for (int s = 0; s < squadsPerTeam; s++)
            {
                for (int t = 0; t < 2; t++)
                {
                    int sq = t * squadsPerTeam + s;
                    w.Squads[sq] = new SquadState
                    {
                        Team = (TeamId)t, Id = (short)sq, Order = SquadOrder.Deploy, Objective = -1, FlowField = -1, Leader = -1,
                        Facing = t == 0 ? new float2(1, 0) : new float2(-1, 0),
                    };
                }
            }
            int cols = 5;
            float2 zoneSize = zoneBlue.Max - zoneBlue.Min;
            int playerIndex = -1;
            for (int k = 0; k < perTeam; k++)
            {
                int s = k / squadSize, slot = k % squadSize;
                var skill = RandomSkill(ref rng);
                SquadRole role = RoleFor(slot);
                if (role == SquadRole.Marksman && s % 4 == 0) role = SquadRole.Sniper;
                ApplyRole(ref skill, role);
                byte weapon = WeaponFor(role, s, slot);
                uint visual = MathX.Hash(setup.Seed ^ 0x5EEDu, (uint)k);

                // squad block in the deployment zone, members in two loose rows
                int col = s % cols, row = s / cols;
                int rows = (squadsPerTeam + cols - 1) / cols;
                float2 blockCenter = zoneBlue.Min + new float2((row + 0.5f) / rows * zoneSize.x, (col + 0.5f) / cols * zoneSize.y);
                float2 offset = new float2((slot / 5) * 3.2f - 1.6f, (slot % 5) * 3.2f - 6.4f) + new float2(rng.NextFloat(-0.6f, 0.6f), rng.NextFloat(-0.6f, 0.6f));
                float2 p2 = blockCenter + offset;
                float3 pos = WalkablePoint(raster.Map, p2);
                for (int t = 0; t < 2; t++)
                {
                    int i = t * perTeam + k;
                    float3 p = t == 0 ? pos : WalkablePoint(raster.Map, bp.Mirror(pos.xz));
                    float yaw = t == 0 ? zoneBlue.FacingYaw : MathX.WrapAngle(zoneBlue.FacingYaw + MathX.PI);
                    var id = new SoldierIdentity { Id = i, Team = (TeamId)t, Squad = (short)(t * squadsPerTeam + s), SquadSlot = (byte)slot, Role = role, Skill = skill, VisualSeed = MathX.Hash(visual, (uint)t + 1) };
                    bool isPlayer = setup.HasPlayer && (TeamId)t == setup.PlayerTeam && k == 1;
                    byte wpn = isPlayer ? setup.PlayerWeapon : weapon;
                    if (isPlayer) { id.IsPlayer = 1; playerIndex = i; }
                    w.Identity[i] = id;
                    w.Kinematics[i] = new SoldierKinematics
                    {
                        Position = p, Yaw = yaw, AimYaw = yaw, Stance = Stance.Standing, TargetStance = Stance.Standing, StanceBlend = 1f,
                    };
                    w.Health[i] = MedicalModel.CreateHealthy(config.Medical, role);
                    var ws = w.Weapons[wpn];
                    var combat = new SoldierCombat { WeaponId = wpn, Mag = (short)ws.MagazineSize, Reserve = (short)ws.MaxReserve, ActionTarget = -1, LastShotTime = -100f };
                    w.Combat[i] = combat;
                    w.Stamina[i] = new SoldierStamina { Current = config.Stamina.Max, LoadKg = WeaponRules.CarriedLoad(ws, combat, config.Stamina) };
                    w.Morale[i] = MoraleModel.CreateDefault(skill);
                    float stagger = (i % 37) / 37f;
                    w.Brain[i] = new SoldierBrain
                    {
                        TargetId = -1, CoverId = -1, DesiredCoverId = -1, InteractId = -1, DesiredStance = Stance.Standing,
                        NextThink = 0.2f + stagger * 1.5f, NextPerceive = 0.1f + stagger,
                        TargetAcquiredTime = -100f, ReactionReadyTime = 0f,
                        Rng = new Random(MathX.Hash(setup.Seed, (uint)i * 2654435761u + 17u)),
                        LookDir = new float3(MathX.YawToDir(yaw).x, 0, MathX.YawToDir(yaw).y),
                        ProgressPos = p,
                    };
                    w.NavState[i] = new SoldierNav { FlowField = -1 };
                    w.Lod[i] = new SoldierLod { SimTier = 3, RenderTier = 4 };
                    for (int c = 0; c < BattleWorld.MaxContacts; c++) w.Contacts[i * BattleWorld.MaxContacts + c] = Contact.Empty;
                }
            }
            for (int s = 0; s < w.SquadCount; s++)
            {
                var sq = w.Squads[s];
                float3 sum = float3.zero; int cnt = 0;
                for (int i = 0; i < n; i++) if (w.Identity[i].Squad == s) { sum += w.Kinematics[i].Position; cnt++; }
                sq.Anchor = cnt > 0 ? sum / cnt : float3.zero;
                sq.Centroid = sq.Anchor;
                w.Squads[s] = sq;
            }
            w.Match[0] = new MatchState { PlayerSoldier = playerIndex, PlayerTeam = setup.PlayerTeam, PendingFlowField = -1 };
            var teams0 = new TeamState { Alive = perTeam, Able = perTeam, LastCommandTime = -100f };
            w.Teams[0] = teams0; w.Teams[1] = teams0;
            return w;
        }

        static SpawnZoneDef FindZone(MapBlueprint bp, TeamId team)
        {
            foreach (var z in bp.SpawnZones) if (z.Team == team) return z;
            return new SpawnZoneDef { Team = team, Min = new float2(20, 400), Max = new float2(120, 600) };
        }

        public static float3 GroundPoint(TacticalMap map, float2 p)
        {
            var w = WalkablePoint(map, p);
            return w;
        }

        /// <summary>Nearest walkable ground cell centre to p (spiral search).</summary>
        public static float3 WalkablePoint(TacticalMap map, float2 p)
        {
            int2 c = map.CellOf(p);
            for (int r = 0; r < 40; r++)
                for (int dz = -r; dz <= r; dz++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (math.abs(dx) != r && math.abs(dz) != r) continue;
                        int x = c.x + dx, z = c.y + dz;
                        if (!map.InBounds(x, z)) continue;
                        int i = map.Index(x, z);
                        if (!map.IsWalkable(i, 0) || map.IsWater(i)) continue;
                        return new float3(x + 0.5f, map.Ground(i), z + 0.5f);
                    }
            return new float3(p.x, 10f, p.y);
        }

        static SquadRole RoleFor(int slot)
        {
            switch (slot)
            {
                case 0: return SquadRole.Leader;
                case 3: return SquadRole.Medic;
                case 4: return SquadRole.Gunner;
                case 6: return SquadRole.Marksman;
                case 7: return SquadRole.Breacher;
                default: return SquadRole.Rifleman;
            }
        }

        static byte WeaponFor(SquadRole role, int squad, int slot)
        {
            switch (role)
            {
                case SquadRole.Leader: return WeaponCatalog.AR5;
                case SquadRole.Medic: return WeaponCatalog.CB4;
                case SquadRole.Gunner: return WeaponCatalog.LMG6;
                case SquadRole.Marksman: return WeaponCatalog.DMR8;
                case SquadRole.Sniper: return WeaponCatalog.SR3;
                case SquadRole.Breacher: return (squad & 1) == 0 ? WeaponCatalog.SG12 : WeaponCatalog.SMG9;
                default:
                    int k = (squad * 3 + slot) % 4;
                    return k == 0 ? WeaponCatalog.BR7 : k == 1 ? WeaponCatalog.CB4 : WeaponCatalog.AR5;
            }
        }

        static SkillProfile RandomSkill(ref Random rng)
        {
            return new SkillProfile
            {
                Marksmanship = math.clamp(0.15f + (rng.NextFloat() + rng.NextFloat() + rng.NextFloat()) / 3f * 0.8f, 0.1f, 0.95f),
                RecoilControl = math.clamp(0.2f + rng.NextFloat() * 0.7f, 0.1f, 0.95f),
                ReactionTime = math.lerp(0.24f, 0.7f, (rng.NextFloat() + rng.NextFloat()) * 0.5f),
                Awareness = math.lerp(0.7f, 1.3f, (rng.NextFloat() + rng.NextFloat()) * 0.5f),
                Decision = math.clamp(0.25f + rng.NextFloat() * 0.7f, 0.1f, 0.95f),
                Courage = math.clamp(0.2f + (rng.NextFloat() + rng.NextFloat()) * 0.38f, 0.05f, 0.98f),
                Discipline = math.clamp(0.25f + rng.NextFloat() * 0.7f, 0.1f, 0.95f),
                Fitness = math.lerp(0.88f, 1.12f, rng.NextFloat()),
                Aggression = math.clamp(0.15f + rng.NextFloat() * 0.7f, 0.05f, 0.95f),
            };
        }

        static void ApplyRole(ref SkillProfile s, SquadRole role)
        {
            switch (role)
            {
                case SquadRole.Leader: s.Decision = math.min(0.98f, s.Decision + 0.15f); s.Discipline = math.min(0.98f, s.Discipline + 0.1f); break;
                case SquadRole.Marksman:
                case SquadRole.Sniper: s.Marksmanship = math.min(0.98f, s.Marksmanship + 0.22f); s.Aggression *= 0.6f; break;
                case SquadRole.Gunner: s.RecoilControl = math.min(0.98f, s.RecoilControl + 0.15f); break;
                case SquadRole.Breacher: s.Aggression = math.min(0.98f, s.Aggression + 0.2f); break;
                case SquadRole.Medic: s.Aggression *= 0.7f; break;
            }
        }
    }
}
