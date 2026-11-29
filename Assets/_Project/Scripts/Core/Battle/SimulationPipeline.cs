using Unity.Jobs;

namespace Attrition.Simulation
{
    /// <summary>
    /// The fixed-rate simulation tick as a chain of Burst jobs. Single-threaded jobs own every write to shared state
    /// (deterministic order); parallel jobs only write the record of the soldier they process.
    /// Used verbatim by the ECS system in Unity and by the headless runner.
    /// </summary>
    public static class SimulationPipeline
    {
        public static readonly string[] StageNames =
        {
            "PlayerSync", "Prepare+Grid", "LOD", "Perception", "Squad+Commander", "FlowFields", "Decision",
            "CoverClaim", "Pathfinding", "Action", "Interaction", "Combat", "Physiology", "MatchRules", "RenderSnapshot"
        };

        /// <summary>
        /// Optional per-stage callback for the headless profiler (jobs run synchronously there). Always null in Unity,
        /// where the Unity Profiler shows the real job timings.
        /// </summary>
        public static System.Action<int> HeadlessStageHook;

        static void Stage(int index, JobHandle h)
        {
            var hook = HeadlessStageHook;
            if (hook != null) { h.Complete(); hook(index); }
        }

        /// <summary>Fills the render snapshot from the initial state so presentation has valid data before the first tick.</summary>
        public static void PublishInitialSnapshot(ref BattleWorld w)
        {
            new RenderSnapshotJob
            {
                Time = 0f, Identity = w.Identity, Kin = w.Kinematics, Health = w.Health, Combat = w.Combat, Stamina = w.Stamina, Lod = w.Lod,
                StaminaMax = w.Config.Stamina.Max, Render = w.Render
            }.Run(w.SoldierCount);
        }

        public static JobHandle Schedule(ref BattleWorld w, float time, float dt, JobHandle deps)
        {
            int n = w.SoldierCount;
            var cfg = w.Config;
            var view = w.View[0];
            int player = w.Match[0].PlayerSoldier;

            var h = new PlayerSyncJob { W = w, Time = time, Dt = dt }.Schedule(deps);
            Stage(0, h);
            h = new PrepareTickJob { W = w }.Schedule(h);
            Stage(1, h);
            h = new LodJob
            {
                Cfg = cfg.Lod, Time = time, View = view, PlayerSoldier = player,
                Health = w.Health, Kin = w.Kinematics, Brain = w.Brain, PrevTiers = w.SimTierSnapshot, Lod = w.Lod
            }.Schedule(n, 64, h);
            Stage(2, h);
            h = new PerceptionJob
            {
                Config = cfg, Time = time, NoiseCellSize = cfg.Perception.NoiseCellSize, NoiseX = w.NoiseX, NoiseZ = w.NoiseZ,
                Identity = w.Identity, Kin = w.Kinematics, Health = w.Health, Combat = w.Combat, Morale = w.Morale, Lod = w.Lod,
                Weapons = w.Weapons, SquadContacts = w.SquadContacts, Noise = w.Noise, Map = w.Map, Grid = w.Grid,
                Brain = w.Brain, Contacts = w.Contacts
            }.Schedule(n, 8, h);
            Stage(3, h);
            h = new CommandJob { W = w, Time = time, Dt = dt }.Schedule(h);
            Stage(4, h);
            h = new IncrementalFlowJob
            {
                Nav = w.Nav, Flow = w.Flow, Heap = w.FlowHeap, Scratch = w.FlowScratch, Requests = w.FlowRequests, State = w.FlowState, Budget = 9000
            }.Schedule(h);
            Stage(5, h);
            h = new DecisionJob
            {
                Config = cfg, Time = time, SoldierCount = n,
                Identity = w.Identity, Kin = w.Kinematics, Health = w.Health, Stamina = w.Stamina, Morale = w.Morale, Combat = w.Combat,
                Lod = w.Lod, Contacts = w.Contacts, Wounds = w.Wounds, Weapons = w.Weapons, Squads = w.Squads, Drops = w.Drops,
                Crates = w.Crates, Snapshot = w.Snapshot, Match = w.Match, Map = w.Map, Grid = w.Grid, Cover = w.Cover, Flow = w.Flow,
                BaseFieldBlue = w.BaseObjectiveBlue, BaseFieldRed = w.BaseObjectiveRed,
                Brain = w.Brain, Nav = w.NavState
            }.Schedule(n, 8, h);
            Stage(6, h);
            h = new CoverClaimJob { W = w }.Schedule(h);
            Stage(7, h);
            h = new PathJob { W = w, Time = time }.Schedule(h);
            Stage(8, h);
            h = new ActionJob
            {
                Config = cfg, Time = time, Dt = dt,
                Identity = w.Identity, Snapshot = w.Snapshot, Weapons = w.Weapons, Contacts = w.Contacts, Drops = w.Drops, Crates = w.Crates,
                Paths = w.Paths, Map = w.Map, Nav = w.Nav, Flow = w.Flow, Grid = w.Grid,
                Kin = w.Kinematics, Health = w.Health, Wounds = w.Wounds, Stamina = w.Stamina, Morale = w.Morale, Combat = w.Combat,
                Brain = w.Brain, NavState = w.NavState, ShotRequests = w.ShotRequests, Interactions = w.Interactions
            }.Schedule(n, 16, h);
            Stage(9, h);
            h = new InteractionJob { W = w, Time = time }.Schedule(h);
            Stage(10, h);
            h = new CombatJob { W = w, Time = time, Dt = dt, NoiseCellSize = cfg.Perception.NoiseCellSize }.Schedule(h);
            Stage(11, h);
            h = new PhysiologyJob
            {
                Config = cfg, Time = time, Dt = dt, Identity = w.Identity, Kin = w.Kinematics, Combat = w.Combat, Brain = w.Brain,
                Snapshot = w.Snapshot, Teams = w.Teams, Cover = w.Cover, Grid = w.Grid,
                Health = w.Health, Wounds = w.Wounds, Stamina = w.Stamina, Morale = w.Morale
            }.Schedule(n, 32, h);
            Stage(12, h);
            h = new MatchRulesJob { W = w, Time = time }.Schedule(h);
            Stage(13, h);
            h = new RenderSnapshotJob
            {
                Time = time, Identity = w.Identity, Kin = w.Kinematics, Health = w.Health, Combat = w.Combat, Stamina = w.Stamina, Lod = w.Lod,
                StaminaMax = cfg.Stamina.Max, Render = w.Render
            }.Schedule(n, 64, h);
            Stage(14, h);
            return h;
        }
    }
}
