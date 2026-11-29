using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Attrition.Simulation
{
    public struct FireRequest
    {
        public float3 Origin;
        public float3 Direction;
        public float TimeSinceTick;
    }

    /// <summary>
    /// Copies of simulation state owned by presentation. Filled at the sync point when no simulation job is running,
    /// so rendering, UI and audio can read them during the whole frame while the next tick runs on worker threads.
    /// </summary>
    public sealed class BattleView
    {
        public NativeArray<SoldierRenderState> Previous;
        public NativeArray<SoldierRenderState> Current;
        public NativeArray<DroppedWeapon> Drops;
        public NativeArray<SoldierIdentity> Identity;    // squads can be merged during the battle
        public readonly List<SimEvent> Events = new List<SimEvent>(2048);
        public float PreviousTickTime, CurrentTickTime;
        public MatchState Match;
        public TeamState Blue, Red;
        public int PlayerSoldier = -1;
        public SoldierHealth PlayerHealth;
        public SoldierStamina PlayerStamina;
        public SoldierCombat PlayerCombat;
        public SoldierKinematics PlayerKinematics;
        public SoldierMorale PlayerMorale;
        public readonly Wound[] PlayerWounds = new Wound[(int)BodyZone.Count];
        public int Version;

        public BattleView(int soldiers, int drops)
        {
            Previous = new NativeArray<SoldierRenderState>(soldiers, Allocator.Persistent);
            Current = new NativeArray<SoldierRenderState>(soldiers, Allocator.Persistent);
            Drops = new NativeArray<DroppedWeapon>(drops, Allocator.Persistent);
            Identity = new NativeArray<SoldierIdentity>(soldiers, Allocator.Persistent);
        }

        /// <summary>Interpolation factor between the last two ticks for a presentation time.</summary>
        public float Alpha(float presentationSimTime)
        {
            float span = CurrentTickTime - PreviousTickTime;
            return span > 1e-5f ? math.saturate((presentationSimTime - PreviousTickTime) / span) : 1f;
        }

        public void Dispose()
        {
            if (Previous.IsCreated) Previous.Dispose();
            if (Current.IsCreated) Current.Dispose();
            if (Drops.IsCreated) Drops.Dispose();
            if (Identity.IsCreated) Identity.Dispose();
        }
    }

    /// <summary>
    /// The only door between presentation (main thread, every frame) and the simulation (fixed ticks, jobs).
    /// Sync() must be called when the previous tick's jobs are complete: it publishes a new BattleView and applies
    /// queued player input / fire requests. No other code may touch BattleWorld while a tick is in flight.
    /// </summary>
    public sealed class BattleBridge
    {
        public readonly BattleSession Session;
        public readonly BattleView View;
        public JobHandle InFlight;
        readonly List<FireRequest> _fire = new List<FireRequest>(8);
        PlayerInput _input;
        bool _hasInput;
        ViewContext _viewContext;
        bool _hasView;
        int _lastPublishedTick = -1;

        /// <summary>Raised on the main thread for every simulation event published at sync (VFX, audio, HUD).</summary>
        public event System.Action<SimEvent> OnEvent;

        public BattleBridge(BattleSession session)
        {
            Session = session;
            View = new BattleView(session.World.SoldierCount, session.World.Drops.Length);
        }

        // ------------------------------------------------------------------ called by presentation (any time)
        public void QueueInput(in PlayerInput input) { _input = input; _hasInput = true; }
        public void QueueView(in ViewContext view) { _viewContext = view; _hasView = true; }
        public void QueueFire(in FireRequest fire) { if (_fire.Count < 8) _fire.Add(fire); }

        // ------------------------------------------------------------------ called by the driver (ECS system or MonoBehaviour)
        /// <summary>Completes the in-flight tick, publishes snapshots/events and applies queued commands.</summary>
        public void Sync()
        {
            InFlight.Complete();
            InFlight = default;
            var w = Session.World;
            if (Session.TickIndex != _lastPublishedTick)
            {
                bool first = _lastPublishedTick < 0;
                _lastPublishedTick = Session.TickIndex;
                View.Previous.CopyFrom(first ? w.Render : View.Current);
                View.Current.CopyFrom(w.Render);
                View.Drops.CopyFrom(w.Drops);
                View.Identity.CopyFrom(w.Identity);
                View.PreviousTickTime = View.CurrentTickTime;
                View.CurrentTickTime = Session.SimTime;
                View.Events.Clear();
                for (int e = 0; e < w.Events.Length; e++) View.Events.Add(w.Events[e]);
                View.Version++;
                var handler = OnEvent;
                if (handler != null) for (int e = 0; e < View.Events.Count; e++) handler(View.Events[e]);
            }
            View.Match = w.Match[0];
            View.Blue = w.Teams[0];
            View.Red = w.Teams[1];
            int p = View.Match.PlayerSoldier;
            View.PlayerSoldier = p;
            if (p >= 0)
            {
                View.PlayerHealth = w.Health[p];
                View.PlayerStamina = w.Stamina[p];
                View.PlayerCombat = w.Combat[p];
                View.PlayerKinematics = w.Kinematics[p];
                View.PlayerMorale = w.Morale[p];
                for (int z = 0; z < View.PlayerWounds.Length; z++) View.PlayerWounds[z] = w.Wounds[p * (int)BodyZone.Count + z];
            }

            if (_hasView) { Session.SetView(_viewContext); _hasView = false; }
            if (_hasInput) { Session.SetPlayerInput(_input); _hasInput = false; }
            for (int f = 0; f < _fire.Count; f++)
            {
                var fr = _fire[f];
                Session.PlayerTryFire(fr.Origin, fr.Direction, fr.TimeSinceTick, out _);
            }
            _fire.Clear();
        }

        /// <summary>Schedules the next tick after Sync (the driver decides when, at the fixed rate).</summary>
        public void ScheduleTick(JobHandle deps = default)
        {
            InFlight = Session.ScheduleTick(JobHandle.CombineDependencies(deps, InFlight));
        }

        public void Dispose()
        {
            InFlight.Complete();
            View.Dispose();
        }
    }
}

namespace Attrition.Simulation
{
    /// <summary>
    /// Process-wide access to the active battle. Set by the presentation bootstrap, read by the ECS systems
    /// (Attrition.ECS) or by the fallback MonoBehaviour driver. Keeps Presentation independent of Unity.Entities.
    /// </summary>
    public static class BattleRuntime
    {
        public static BattleBridge Bridge;
        /// <summary>True when the ECS systems drive the simulation (set by Attrition.ECS on world creation).</summary>
        public static bool EcsDriverActive;
    }
}
