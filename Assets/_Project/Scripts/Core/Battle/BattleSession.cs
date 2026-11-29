using System;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Attrition.Simulation
{
    /// <summary>
    /// Managed facade around one battle: owns the rasterised map and the BattleWorld, advances fixed ticks and
    /// exposes the few main-thread entry points the presentation layer needs (player fire, view context, input).
    /// In Unity the ECS BattleSimulationSystem schedules <see cref="SimulationPipeline"/> on the same BattleWorld;
    /// headless tools call <see cref="TickImmediate"/>.
    /// </summary>
    public sealed class BattleSession : IDisposable
    {
        public static BattleSession Current { get; private set; }

        public RasterizedMap Raster { get; private set; }
        public BattleWorld World;
        public float Dt { get; private set; }
        public float SimTime { get; private set; }
        public int TickIndex { get; private set; }
        public bool Disposed { get; private set; }

        public MatchState Match => World.Match[0];

        public static BattleSession Create(MapBlueprint blueprint, SimConfig config, BattleSetup setup, Allocator allocator = Allocator.Persistent)
        {
            var raster = MapRasterizer.Rasterize(blueprint, allocator);
            var s = new BattleSession { Raster = raster };
            s.World = BattleFactory.Create(raster, config, setup, allocator);
            SimulationPipeline.PublishInitialSnapshot(ref s.World);
            s.Dt = 1f / math.max(config.Battle.TickRate, 1f);
            Current = s;
            return s;
        }

        /// <summary>Schedules one tick (Unity: called by the ECS system with its dependency).</summary>
        public JobHandle ScheduleTick(JobHandle deps)
        {
            TickIndex++;
            SimTime = TickIndex * Dt;
            return SimulationPipeline.Schedule(ref World, SimTime, Dt, deps);
        }

        public void TickImmediate()
        {
            ScheduleTick(default).Complete();
        }

        public void SetView(in ViewContext view) => World.View[0] = view;

        public void SetPlayerInput(in PlayerInput input)
        {
            var p = World.Player[0];
            var merged = input;
            // edge-triggered requests accumulate until the simulation consumes them
            merged.RequestReload |= p.RequestReload;
            merged.RequestInteract |= p.RequestInteract;
            merged.RequestHandOver |= p.RequestHandOver;
            if (merged.RequestSelfAid == 0) merged.RequestSelfAid = p.RequestSelfAid;
            if (merged.RequestSwapWeaponFromCrate == 0) merged.RequestSwapWeaponFromCrate = p.RequestSwapWeaponFromCrate;
            World.Player[0] = merged;
        }

        /// <summary>
        /// Fires the player's weapon right now (main thread, between ticks) using the shared WeaponRules.
        /// `direction` is the muzzle direction including sway/recoil the player sees. Returns the final dispersed
        /// direction for tracer/muzzle effects, or false if the weapon cannot fire.
        /// </summary>
        public bool PlayerTryFire(float3 origin, float3 direction, float timeSinceTick, out float3 shotDirection)
        {
            shotDirection = direction;
            var m = World.Match[0];
            int i = m.PlayerSoldier;
            if (i < 0 || m.Ended != 0) return false;
            var c = World.Combat[i];
            var k = World.Kinematics[i];
            var h = World.Health[i];
            float t = SimTime + timeSinceTick;
            if (c.PendingShots >= BattleWorld.MaxShotsPerTick || !WeaponRules.CanFire(c, k, h, t)) return false;
            var w = World.Weapons[c.WeaponId];
            var b = World.Brain[i];
            WeaponRules.ConsumeShot(ref c, w, t, 0f, ref b.Rng); // the human compensates recoil with the thumb
            Stance s = BodyModel.EffectiveStance(k, h);
            float cone = WeaponRules.DispersionCone(w, c.Ads, k.Speed, s, World.Config.Movement.RunSpeed);
            shotDirection = WeaponRules.Disperse(math.normalize(direction), cone, ref b.Rng);
            World.ShotRequests[i * BattleWorld.MaxShotsPerTick + c.PendingShots] = new ShotRequest { Origin = origin, Direction = shotDirection, WeaponId = w.Id };
            c.PendingShots++;
            World.Combat[i] = c;
            World.Brain[i] = b;
            return true;
        }

        public void Dispose()
        {
            if (Disposed) return;
            Disposed = true;
            World.Dispose(); // also disposes the TacticalMap owned by Raster
            if (Current == this) Current = null;
        }
    }
}
