using Unity.Mathematics;

namespace Attrition.Simulation
{
    public struct Projectile
    {
        public byte Active;
        public byte WeaponId;
        public byte Pellet;
        public TeamId Team;
        public int Shooter;
        public float3 Position;
        public float3 Velocity;
        public float3 Origin;
        public float Energy;          // damage factor remaining (reduced by cover penetration)
        public float Penetration;     // budget for cover penetration
        public float Traveled;
        public float MaxRange;
        public int Generation;
    }

    /// <summary>
    /// Firing, recoil, dispersion, sway and reload rules. One implementation for the player and for every AI soldier;
    /// the only difference is who decides when to pull the trigger and where the muzzle points.
    /// </summary>
    public static class WeaponRules
    {
        /// <summary>Can a round be fired right now (ammo, cycling, actions, readiness)?</summary>
        public static bool CanFire(in SoldierCombat c, in SoldierKinematics k, in SoldierHealth h, float time)
        {
            if (h.Alive == 0 || h.State == HealthState.Incapacitated) return false;
            if (c.Mag <= 0) return false;
            if (time < c.NextShotTime || time < c.ReadyTime) return false;
            if (c.Action != ActionState.None && c.Action != ActionState.Reloading) return false;
            if (c.Action == ActionState.Reloading) return false;
            if (k.Mode == MoveMode.Sprint || k.Traversal != TraversalType.None) return false;
            if (h.ArmFunction < 0.2f) return false;
            return true;
        }

        /// <summary>Consumes a round and applies recoil. Returns the delay until the next shot.</summary>
        public static void ConsumeShot(ref SoldierCombat c, in WeaponStats w, float time, float recoilControl, ref Random rng)
        {
            c.Mag--;
            c.ShotsFired++;
            float interval = 60f / math.max(w.RoundsPerMinute, 1f);
            if (w.FireMode == FireMode.Bolt || w.FireMode == FireMode.Pump) interval = math.max(interval, w.CycleTime);
            c.NextShotTime = time + interval;
            bool first = time - c.LastShotTime > 0.35f;
            c.ShotsInBurst = first ? 1 : c.ShotsInBurst + 1;
            c.LastShotTime = time;
            float kick = w.RecoilVertical * (first ? w.RecoilFirstShotMul : 1f) * (1f - recoilControl * 0.35f);
            c.RecoilPitch += kick * rng.NextFloat(0.85f, 1.15f);
            c.RecoilYaw += w.RecoilHorizontal * rng.NextFloat(-1f, 1f) * (1f - recoilControl * 0.3f);
            c.Heat = math.saturate(c.Heat + 0.035f + w.MuzzleSmoke * 0.02f);
        }

        /// <summary>Per-tick weapon state: recoil recovery, heat, ADS blend.</summary>
        public static void Update(ref SoldierCombat c, in WeaponStats w, bool wantAds, float dt)
        {
            float rec = w.RecoilRecovery * dt;
            c.RecoilPitch = MathX.MoveTowards(c.RecoilPitch, 0f, rec);
            c.RecoilYaw = MathX.MoveTowards(c.RecoilYaw, 0f, rec * 0.8f);
            c.Heat = math.max(0f, c.Heat - dt * 0.12f);
            float adsSpeed = 1f / math.max(w.AdsTime, 0.05f);
            c.Ads = math.saturate(c.Ads + (wantAds ? adsSpeed : -adsSpeed * 1.5f) * dt);
        }

        /// <summary>Mechanical + hip + movement dispersion cone (half angle, radians).</summary>
        public static float DispersionCone(in WeaponStats w, float ads, float speed, Stance stance, float runSpeed)
        {
            float deg = w.BaseSpreadMoa / 60f
                        + (1f - ads) * w.HipSpreadDeg
                        + math.saturate(speed / math.max(runSpeed, 0.1f)) * w.MoveSpreadDeg * (0.4f + 0.6f * ads);
            if (stance == Stance.Crouched) deg *= 0.85f;
            else if (stance == Stance.Prone) deg *= 0.7f;
            return math.radians(deg * 0.5f);
        }

        /// <summary>
        /// Aim sway amplitude (radians): breathing, exhaustion, injuries, stress and weapon mass.
        /// The player sees this as scope/crosshair sway; the AI suffers it as aim noise.
        /// </summary>
        public static float SwayAmplitude(in WeaponStats w, in SoldierStamina st, in SoldierHealth h, in SoldierMorale m,
            Stance stance, float ads, in StaminaConfig sc)
        {
            float breath = 0.25f + st.Breath * 1.6f + math.saturate(1f - st.Current / 35f) * 0.8f;
            float injury = h.AimImpairment;
            float stress = m.Stress * 0.6f + m.Fear * 0.3f;
            float massK = 0.7f + w.Mass / 10f;
            float stanceK = stance == Stance.Prone ? 0.35f : stance == Stance.Crouched ? 0.7f : 1f;
            float deg = 0.12f * w.SwayScale * massK * stanceK * (breath + injury + stress) * (0.6f + 0.4f * ads);
            return math.radians(deg);
        }

        /// <summary>Applies the dispersion cone to an aim direction.</summary>
        public static float3 Disperse(float3 dir, float cone, ref Random rng)
        {
            float theta = cone * math.sqrt(rng.NextFloat());
            float phi = rng.NextFloat() * MathX.TwoPI;
            float3 up = math.abs(dir.y) < 0.95f ? new float3(0, 1, 0) : new float3(1, 0, 0);
            float3 right = math.normalize(math.cross(up, dir));
            float3 realUp = math.cross(dir, right);
            float t = math.tan(theta);
            return math.normalize(dir + right * (t * math.cos(phi)) + realUp * (t * math.sin(phi)));
        }

        public static Projectile CreateProjectile(in WeaponStats w, int shooter, TeamId team, float3 origin, float3 dir, byte pellet, int generation)
        {
            return new Projectile
            {
                Active = 1, WeaponId = w.Id, Pellet = pellet, Team = team, Shooter = shooter,
                Position = origin, Origin = origin, Velocity = dir * w.MuzzleVelocity,
                Energy = w.Damage, Penetration = w.Penetration * 1.6f, Traveled = 0f, MaxRange = w.MaxRange,
                Generation = generation,
            };
        }

        // ------------------------------------------------------------------ reload
        public static bool CanReload(in SoldierCombat c, in WeaponStats w)
            => c.Reserve > 0 && c.Mag < w.MagazineSize && c.Action == ActionState.None;

        public static float ReloadDuration(in SoldierCombat c, in WeaponStats w, float armFunction)
        {
            float t = w.ReloadPerShell != 0 ? w.ReloadTimeTactical : (c.Mag > 0 ? w.ReloadTimeTactical : w.ReloadTimeEmpty);
            return t * (1f + (1f - armFunction) * 1.2f);
        }

        /// <summary>Completes a reload step. Returns true when the reload is finished.</summary>
        public static bool CompleteReloadStep(ref SoldierCombat c, in WeaponStats w)
        {
            if (w.ReloadPerShell != 0)
            {
                if (c.Reserve > 0 && c.Mag < w.MagazineSize) { c.Mag++; c.Reserve--; }
                return c.Mag >= w.MagazineSize || c.Reserve <= 0;
            }
            int need = w.MagazineSize - c.Mag;
            int take = math.min(need, (int)c.Reserve);
            c.Mag += (short)take;
            c.Reserve -= (short)take;
            return true;
        }

        /// <summary>Total carried mass for stamina (weapon + ammo + base gear).</summary>
        public static float CarriedLoad(in WeaponStats w, in SoldierCombat c, in StaminaConfig sc)
            => sc.BaseLoad + w.Mass + c.Reserve * 0.012f;
    }
}
