using Attrition.Simulation;
using Unity.Entities;
using Unity.Jobs;

namespace Attrition.ECS
{
    /// <summary>
    /// ECS view of the running battle. The BattleWorld tables (soldier records, map, AI state) are the authoritative
    /// simulation data; this singleton makes them reachable from any ECS system (e.g. an Entities Graphics renderer
    /// for far soldiers, analytics, replays) without going through managed code.
    /// </summary>
    public struct BattleWorldSingleton : IComponentData
    {
        public BattleWorld World;
        public float SimTime;
        public int Tick;
    }

    /// <summary>
    /// Fixed-rate group for the battle simulation (30 Hz by default). A bounded rate manager runs at most
    /// <see cref="BoundedFixedRateManager.MaxStepsPerFrame"/> ticks per frame so a slow frame can never trigger a
    /// "spiral of death"; the simulation then runs slightly slower than real time instead of stalling the device.
    /// </summary>
    [UpdateInGroup(typeof(SimulationSystemGroup), OrderFirst = true)]
    public partial class BattleFixedStepGroup : ComponentSystemGroup
    {
        protected override void OnCreate()
        {
            base.OnCreate();
            RateManager = new BoundedFixedRateManager(1f / 30f, 2);
        }

        public void SetTickRate(float hz) => ((BoundedFixedRateManager)RateManager).Timestep = 1f / hz;
    }

    public sealed class BoundedFixedRateManager : IRateManager
    {
        public int MaxStepsPerFrame;
        double _accumulator;
        double _lastElapsed = -1;
        int _stepsThisFrame;
        public float Timestep { get; set; }

        public BoundedFixedRateManager(float step, int maxSteps)
        {
            Timestep = step;
            MaxStepsPerFrame = maxSteps;
        }

        public bool ShouldGroupUpdate(ComponentSystemGroup group)
        {
            double elapsed = group.World.Time.ElapsedTime;
            if (_lastElapsed != elapsed)
            {
                // new frame
                if (_lastElapsed >= 0) _accumulator += elapsed - _lastElapsed;
                _lastElapsed = elapsed;
                _stepsThisFrame = 0;
                double cap = Timestep * MaxStepsPerFrame;
                if (_accumulator > cap) _accumulator = cap;
            }
            if (_accumulator >= Timestep && _stepsThisFrame < MaxStepsPerFrame)
            {
                _accumulator -= Timestep;
                _stepsThisFrame++;
                return true;
            }
            return false;
        }
    }

    /// <summary>
    /// Sync point (start of the simulation group, every frame): completes the previous tick, publishes snapshots to
    /// presentation and applies queued player input. Runs before the fixed-step group schedules a new tick.
    /// </summary>
    [UpdateInGroup(typeof(SimulationSystemGroup), OrderFirst = true)]
    [UpdateBefore(typeof(BattleFixedStepGroup))]
    public partial class BattleSyncSystem : SystemBase
    {
        protected override void OnCreate() => BattleRuntime.EcsDriverActive = true;
        protected override void OnDestroy() => BattleRuntime.EcsDriverActive = false;

        protected override void OnUpdate()
        {
            var bridge = BattleRuntime.Bridge;
            if (bridge == null) return;
            bridge.Sync();
            var session = bridge.Session;
            if (!SystemAPI.HasSingleton<BattleWorldSingleton>())
                EntityManager.CreateSingleton(new BattleWorldSingleton { World = session.World });
            SystemAPI.SetSingleton(new BattleWorldSingleton { World = session.World, SimTime = session.SimTime, Tick = session.TickIndex });
        }
    }

    /// <summary>Schedules one simulation tick (the Burst job chain of SimulationPipeline) per fixed step.</summary>
    [UpdateInGroup(typeof(BattleFixedStepGroup))]
    public partial class BattleSimulationSystem : SystemBase
    {
        protected override void OnUpdate()
        {
            var bridge = BattleRuntime.Bridge;
            if (bridge == null) return;
            // A second fixed step in the same frame must wait for the first one (and nothing may read
            // BattleWorld while a tick is in flight).
            if (!bridge.InFlight.IsCompleted) bridge.Sync();
            if (bridge.View.Match.Ended != 0) return;
            bridge.ScheduleTick(Dependency);
            Dependency = bridge.InFlight;
        }
    }
}
