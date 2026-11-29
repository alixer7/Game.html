using Unity.Mathematics;

namespace Attrition.Simulation
{
    /// <summary>
    /// Stamina: any physical effort drains it (walking very slightly), recovery is gradual and depends on the activity
    /// (fast at rest, slow while walking, none while running). Load (weapon + gear), injuries and long-term fatigue all
    /// modulate it, and the result feeds movement speed, sprint/climb permission, aim sway and AI decisions.
    /// </summary>
    public static class StaminaModel
    {
        public static float ActivityDrain(MoveMode mode, Stance stance, in StaminaConfig c)
        {
            switch (mode)
            {
                case MoveMode.Walk: return c.DrainWalk;
                case MoveMode.Run: return c.DrainRun;
                case MoveMode.Sprint: return c.DrainSprint;
                case MoveMode.CrouchWalk: return c.DrainCrouchWalk;
                case MoveMode.Crawl: return c.DrainCrawl;
                case MoveMode.Traversal: return c.DrainClimb;
                default: return 0f;
            }
        }

        public static float ActivityRecovery(MoveMode mode, Stance stance, in StaminaConfig c)
        {
            switch (mode)
            {
                case MoveMode.Idle: return stance == Stance.Prone ? c.RecoverProne : stance == Stance.Crouched ? c.RecoverCrouchIdle : c.RecoverRest;
                case MoveMode.Walk: return c.RecoverWalk;
                case MoveMode.CrouchWalk: return c.RecoverWalk * 0.6f;
                default: return 0f;
            }
        }

        public static float LoadMultiplier(float loadKg, in StaminaConfig c) => 1f + math.max(0f, loadKg - c.ReferenceLoad) * c.LoadDrainPerKg * 4f
                                                                                     - math.max(0f, c.ReferenceLoad - loadKg) * c.LoadDrainPerKg * 2f;

        /// <summary>Maximum stamina available after injuries and accumulated fatigue.</summary>
        public static float EffectiveMax(in SoldierStamina s, in SoldierHealth h, in StaminaConfig c)
        {
            float bloodFactor = math.saturate(h.BloodLoss / 2000f);
            return c.Max * (1f - s.Fatigue * 0.35f) * (1f - bloodFactor * 0.5f) * (0.6f + 0.4f * h.Mobility);
        }

        public static void Update(ref SoldierStamina s, in SoldierKinematics k, in SoldierHealth h, float fitness, float dt, in StaminaConfig c)
        {
            float max = EffectiveMax(s, h, c);
            float drain = ActivityDrain(k.Mode, k.Stance, c) * LoadMultiplier(s.LoadKg, c) / math.max(fitness, 0.5f);
            drain *= 1f + (1f - h.Mobility) * 0.8f + math.saturate(h.BloodLoss / 2000f) * 0.6f;
            s.LastExertion = drain;
            if (drain > c.DrainWalk * 1.5f) s.TimeSinceEffort = 0f; else s.TimeSinceEffort += dt;

            float recovery = 0f;
            if (s.TimeSinceEffort >= c.RecoveryDelay || k.Mode == MoveMode.Walk || k.Mode == MoveMode.CrouchWalk)
            {
                float room = math.saturate(1f - s.Current / math.max(max, 1f));
                recovery = ActivityRecovery(k.Mode, k.Stance, c) * math.sqrt(room) * (1f - s.Fatigue * 0.5f) * fitness;
            }
            s.Current = math.clamp(s.Current + (recovery - drain) * dt, 0f, max);
            s.Fatigue = math.saturate(s.Fatigue + drain * dt * c.FatigueGain - (k.Mode == MoveMode.Idle ? c.FatigueRecovery * dt : 0f));

            // short-term breathlessness follows heavy effort quickly and settles in a few seconds
            float targetBreath = math.saturate(drain / c.DrainSprint) * 0.8f + math.saturate(1f - s.Current / 40f) * 0.6f;
            s.Breath = MathX.Damp(s.Breath, math.saturate(targetBreath), targetBreath > s.Breath ? 1.6f : 0.35f, dt);
        }

        public static void SpendOnce(ref SoldierStamina s, float cost, in StaminaConfig c)
        {
            s.Current = math.max(0f, s.Current - cost * LoadMultiplier(s.LoadKg, c));
            s.TimeSinceEffort = 0f;
        }

        public static bool CanSprint(in SoldierStamina s, in SoldierHealth h, in StaminaConfig c)
            => s.Current > c.SprintMinimum && h.Mobility > 0.65f && h.State < HealthState.SevereInjury;

        public static bool CanAfford(in SoldierStamina s, float cost) => s.Current >= cost * 0.6f;

        /// <summary>Movement speed multiplier from exhaustion.</summary>
        public static float SpeedFactor(in SoldierStamina s, in StaminaConfig c)
            => s.Current < c.ExhaustedThreshold ? math.lerp(0.78f, 1f, s.Current / c.ExhaustedThreshold) : 1f;
    }

    /// <summary>
    /// Psychological state. Stress spikes with near misses and wounds, fear grows from stress, injuries and losses,
    /// confidence from kills, nearby friends and numerical superiority. Morale integrates both slowly.
    /// These variables change aim, reaction time and the weights of every AI decision.
    /// </summary>
    public static class MoraleModel
    {
        public static SoldierMorale CreateDefault(in SkillProfile skill)
        {
            return new SoldierMorale
            {
                Morale = 0.7f + skill.Courage * 0.2f,
                Confidence = 0.5f + skill.Courage * 0.2f,
                Fear = 0.05f,
                Focus = 0.85f,
                Stress = 0f,
                SuppressorId = -1,
                LastSuppressedTime = -100f,
            };
        }

        public static void Suppress(ref SoldierMorale m, float amount, float3 source, int shooter, float time, in SkillProfile skill, in MoraleConfig c)
        {
            float resist = 0.55f + 0.45f * (1f - skill.Courage * 0.6f - skill.Discipline * 0.3f);
            m.Suppression = math.saturate(m.Suppression + amount * resist);
            m.Stress = math.saturate(m.Stress + amount * c.SuppressionStress * 2.2f * resist);
            m.LastSuppressedTime = time;
            m.SuppressionSource = source;
            m.SuppressorId = shooter;
        }

        public static void OnWounded(ref SoldierMorale m, float severity, in SkillProfile skill, in MoraleConfig c)
        {
            m.Stress = math.saturate(m.Stress + c.DamageStress * (0.5f + severity));
            m.Fear = math.saturate(m.Fear + 0.2f * (1f - skill.Courage * 0.5f) * (0.5f + severity));
            m.Confidence = math.saturate(m.Confidence - 0.1f);
        }

        public static void OnAllyDied(ref SoldierMorale m, float distance, in SkillProfile skill, in MoraleConfig c)
        {
            float k = math.saturate(1f - distance / c.AllyDeathRadius);
            m.Stress = math.saturate(m.Stress + c.AllyDeathStress * k);
            m.Fear = math.saturate(m.Fear + 0.08f * k * (1f - skill.Courage * 0.5f));
            m.Morale = math.saturate(m.Morale - 0.035f * k);
        }

        public static void OnKill(ref SoldierMorale m, in MoraleConfig c)
        {
            m.Confidence = math.saturate(m.Confidence + c.KillConfidence);
            m.Morale = math.saturate(m.Morale + 0.03f);
            m.Fear = math.saturate(m.Fear - 0.05f);
        }

        /// <summary>Continuous update. `allies` = nearby able allies, `teamRatio` = own alive / enemy alive.</summary>
        public static void Update(ref SoldierMorale m, in SoldierHealth h, in SoldierStamina st, in SkillProfile skill,
            bool inCover, int alliesNear, float teamRatio, float time, float dt, in MoraleConfig c)
        {
            m.Suppression = math.max(0f, m.Suppression - dt * (inCover ? 0.45f : 0.3f));
            float decay = inCover ? c.StressDecayInCover : c.StressDecay;
            if (time - m.LastSuppressedTime < 2f) decay *= 0.25f;
            m.Stress = math.max(0f, m.Stress - decay * dt * (0.7f + skill.Discipline * 0.6f));

            float injuryFear = math.saturate(h.Severity) * 0.5f;
            float isolation = alliesNear <= 1 ? 0.15f : (alliesNear <= 3 ? 0.05f : -0.05f);
            float ratioTerm = math.clamp((1f - teamRatio) * 0.25f, -0.15f, 0.3f);
            float targetFear = math.saturate(m.Stress * c.FearFromStress + injuryFear + isolation + ratioTerm - skill.Courage * 0.25f);
            m.Fear = targetFear > m.Fear ? MathX.Damp(m.Fear, targetFear, 0.8f, dt) : math.max(targetFear, m.Fear - c.FearDecay * dt);

            float targetConf = math.saturate(0.45f + skill.Courage * 0.2f + math.min(alliesNear, 6) * 0.04f + math.clamp((teamRatio - 1f) * 0.3f, -0.25f, 0.25f) - m.Fear * 0.3f);
            m.Confidence = MathX.Damp(m.Confidence, targetConf, 0.08f, dt);

            m.Focus = math.saturate(1f - m.Stress * 0.45f - st.Breath * 0.25f - st.Fatigue * 0.25f - math.min(h.Pain, 1f) * 0.25f + skill.Discipline * 0.15f);

            float targetMorale = math.saturate(0.35f + m.Confidence * 0.5f - m.Fear * 0.45f + skill.Courage * 0.15f);
            m.Morale = MathX.Damp(m.Morale, targetMorale, 0.03f, dt);

            if (m.Pinned != 0 && time >= m.PinnedUntil) m.Pinned = 0;
            if (m.Panic > 0f) m.Panic = math.max(0f, m.Panic - dt);
        }

        /// <summary>Multiplier on aim error from the psychological state.</summary>
        public static float AimErrorFactor(in SoldierMorale m) => 1f + m.Stress * 0.9f + m.Fear * 0.5f + m.Suppression * 0.8f - (m.Focus - 0.8f) * 0.4f;

        /// <summary>Multiplier on reaction time.</summary>
        public static float ReactionFactor(in SoldierMorale m) => 1f + m.Stress * 0.45f + (1f - m.Focus) * 0.4f;
    }
}
