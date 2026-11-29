using Unity.Collections;
using Unity.Mathematics;

namespace Attrition.Simulation
{
    /// <summary>
    /// Zone-based wound model. A single bullet can kill instantly when it hits a vital zone; most hits instead create
    /// bleeding wounds, pain and loss of function that degrade the soldier until treated. Dead soldiers never return.
    /// Identical for player and AI, near and far.
    /// </summary>
    public static class MedicalModel
    {
        public const int Zones = (int)BodyZone.Count;

        struct ZoneProfile
        {
            public float Lethal, Bleed, Pain, Incap, Arterial, ArterialBleed;
        }

        static ZoneProfile Profile(BodyZone z)
        {
            switch (z)
            {
                case BodyZone.Head: return new ZoneProfile { Lethal = 0.86f, Bleed = 5f, Pain = 0.7f, Incap = 1.0f, Arterial = 0f, ArterialBleed = 0f };
                case BodyZone.Neck: return new ZoneProfile { Lethal = 0.45f, Bleed = 9f, Pain = 0.6f, Incap = 0.6f, Arterial = 0.5f, ArterialBleed = 22f };
                case BodyZone.Thorax: return new ZoneProfile { Lethal = 0.38f, Bleed = 8f, Pain = 0.55f, Incap = 0.4f, Arterial = 0.2f, ArterialBleed = 14f };
                case BodyZone.Abdomen: return new ZoneProfile { Lethal = 0.12f, Bleed = 6.5f, Pain = 0.55f, Incap = 0.3f, Arterial = 0.15f, ArterialBleed = 12f };
                case BodyZone.Pelvis: return new ZoneProfile { Lethal = 0.06f, Bleed = 6f, Pain = 0.5f, Incap = 0.35f, Arterial = 0.15f, ArterialBleed = 13f };
                case BodyZone.LeftArm:
                case BodyZone.RightArm: return new ZoneProfile { Lethal = 0f, Bleed = 2.5f, Pain = 0.35f, Incap = 0.04f, Arterial = 0.12f, ArterialBleed = 12f };
                default: return new ZoneProfile { Lethal = 0f, Bleed = 3.5f, Pain = 0.4f, Incap = 0.12f, Arterial = 0.14f, ArterialBleed = 16f };
            }
        }

        public static bool IsLimb(BodyZone z) => z >= BodyZone.LeftArm;

        public static SoldierHealth CreateHealthy(in MedicalConfig cfg, SquadRole role)
        {
            return new SoldierHealth
            {
                State = HealthState.Healthy, Alive = 1, Mobility = 1f, ArmFunction = 1f,
                Bandages = (byte)(role == SquadRole.Medic ? cfg.MedicBandages : cfg.DefaultBandages),
                Tourniquets = (byte)(role == SquadRole.Medic ? cfg.DefaultTourniquets + 2 : cfg.DefaultTourniquets),
                Morphine = (byte)(role == SquadRole.Medic ? cfg.DefaultMorphine + 2 : cfg.DefaultMorphine),
                ArmorFront = 1f, ArmorBack = 1f, TreatedBy = -1, LastAttackerId = -1, DeathTime = -1f, DownTime = -1f,
            };
        }

        public struct HitResult
        {
            public byte Killed;
            public byte Incapacitated;
            public byte ArmorStopped;
            public float Severity;
        }

        /// <summary>Applies a bullet hit. `energy` is the remaining wound energy (weapon damage x velocity loss x cover loss).</summary>
        public static HitResult ApplyHit(ref SoldierHealth h, NativeArray<Wound> wounds, int soldier, BodyZone zone, float energy,
            float penetration, bool fromFront, int attacker, float time, ref Random rng, in MedicalConfig cfg)
        {
            var res = new HitResult();
            if (h.Alive == 0) return res;
            h.LastHitTime = time;
            h.LastAttackerId = attacker;
            h.LastHitZone = zone;

            // ---- body armour (front / back plates over thorax and part of the abdomen)
            if (zone == BodyZone.Thorax || zone == BodyZone.Abdomen)
            {
                float coverage = zone == BodyZone.Thorax ? 0.75f : 0.3f;
                float integrity = fromFront ? h.ArmorFront : h.ArmorBack;
                if (integrity > 0.05f && rng.NextFloat() < coverage)
                {
                    float stopChance = integrity * math.saturate(1.15f - penetration * math.sqrt(math.max(energy, 0.05f)));
                    if (fromFront) h.ArmorFront = math.max(0f, h.ArmorFront - 0.3f);
                    else h.ArmorBack = math.max(0f, h.ArmorBack - 0.3f);
                    if (rng.NextFloat() < stopChance)
                    {
                        // blunt trauma only
                        h.Pain = math.min(2f, h.Pain + 0.18f * math.max(energy, 0.3f));
                        res.ArmorStopped = 1;
                        return res;
                    }
                    energy *= 0.7f;
                }
            }

            var p = Profile(zone);
            float e = math.clamp(energy, 0.15f, 2.2f);
            float lethalChance = math.saturate(p.Lethal * math.pow(math.min(e, 1.8f), 0.8f));
            if (rng.NextFloat() < lethalChance)
            {
                res.Killed = 1;
                Kill(ref h, time);
                return res;
            }

            float severity = math.saturate(e * rng.NextFloat(0.55f, 1.25f) * (IsLimb(zone) ? 0.8f : 1f));
            res.Severity = severity;
            int wi = soldier * Zones + (int)zone;
            var w = wounds[wi];
            w.Severity = math.saturate(w.Severity + severity);
            float bleed = p.Bleed * (0.55f + 0.9f * severity);
            if (w.Arterial == 0 && rng.NextFloat() < p.Arterial * (0.6f + 0.6f * e))
            {
                w.Arterial = 1;
                bleed += p.ArterialBleed;
            }
            w.Bleed += bleed;
            w.Treatment = 0; // a new hole opens any previous dressing
            wounds[wi] = w;

            h.Pain = math.min(2f, h.Pain + p.Pain * (0.5f + 0.6f * severity));
            if (rng.NextFloat() < p.Incap * math.clamp(e, 0.5f, 1.4f) * (0.5f + severity * 0.7f))
            {
                res.Incapacitated = (byte)(h.State != HealthState.Incapacitated ? 1 : 0);
                SetIncapacitated(ref h, time);
            }
            return res;
        }

        public static void Kill(ref SoldierHealth h, float time)
        {
            if (h.Alive == 0) return;
            h.Alive = 0;
            h.State = HealthState.Dead;
            h.DeathTime = time;
            h.BleedRate = 0f;
            h.TreatedBy = -1;
        }

        static void SetIncapacitated(ref SoldierHealth h, float time)
        {
            if (h.State == HealthState.Incapacitated || h.Alive == 0) return;
            h.State = HealthState.Incapacitated;
            h.DownTime = time;
            h.Stabilised = 0;
            h.StabiliseTimer = 0f;
        }

        /// <summary>Per-tick physiology: bleeding, clotting, shock, pain, functional limits and derived state.</summary>
        public static bool UpdatePhysiology(ref SoldierHealth h, NativeArray<Wound> wounds, int soldier, float dt, float time,
            byte selfTreating, in MedicalConfig cfg)
        {
            if (h.Alive == 0) return false;
            float bleed = 0f, legLoss = 0f, armLoss = 0f;
            int baseIdx = soldier * Zones;
            bool anyWound = false;
            for (int z = 0; z < Zones; z++)
            {
                var w = wounds[baseIdx + z];
                if (w.Severity <= 0f && w.Bleed <= 0f) continue;
                anyWound = true;
                if (w.Treatment == 0 && w.Arterial == 0 && w.Severity < 0.6f)
                    w.Bleed = math.max(0f, w.Bleed - w.Bleed * cfg.NaturalClotRate * dt);
                float eff = w.Treatment == 2 ? 0f : (w.Treatment == 1 ? w.Bleed * (w.Arterial != 0 ? 0.35f : 0.08f) : w.Bleed);
                bleed += eff;
                BodyZone zone = (BodyZone)z;
                if (zone == BodyZone.LeftLeg || zone == BodyZone.RightLeg) legLoss += w.Severity * 0.5f + (w.Treatment == 2 ? 0.25f : 0f);
                else if (zone == BodyZone.Pelvis) legLoss += w.Severity * 0.6f;
                else if (zone == BodyZone.LeftArm || zone == BodyZone.RightArm) armLoss += w.Severity * 0.45f + (w.Treatment == 2 ? 0.2f : 0f);
                wounds[baseIdx + z] = w;
            }
            h.BleedRate = bleed;
            h.BloodLoss += bleed * dt;

            h.MorphineLevel = math.max(0f, h.MorphineLevel - dt / 140f);
            h.Pain = math.max(0f, h.Pain - cfg.PainDecayPerSec * dt);
            float effPain = h.Pain * (1f - h.MorphineLevel * cfg.MorphineStrength);
            float bloodFactor = math.saturate((h.BloodLoss - 600f) / (cfg.IncapacitationBloodLoss - 600f));

            h.Mobility = math.clamp((1f - legLoss) * (1f - bloodFactor * 0.35f), 0.12f, 1f);
            h.ArmFunction = math.clamp(1f - armLoss, 0.1f, 1f);
            h.AimImpairment = (1f - h.ArmFunction) * 1.6f + effPain * 0.55f + bloodFactor * 0.8f;
            h.Severity = bloodFactor * 0.6f + math.min(effPain, 1.5f) * 0.45f + (1f - h.Mobility) * 0.3f + (1f - h.ArmFunction) * 0.2f;

            if (h.BloodLoss >= cfg.LethalBloodLoss) { Kill(ref h, time); return true; }

            if (h.State == HealthState.Incapacitated)
            {
                if (h.Stabilised != 0)
                {
                    h.StabiliseTimer -= dt;
                    if (h.StabiliseTimer <= 0f)
                    {
                        if (h.BleedRate < 3f && h.BloodLoss < cfg.IncapacitationBloodLoss + 300f)
                        {
                            h.State = HealthState.SevereInjury; // conscious again, can move and fight poorly
                            h.Shock = 0f;
                            h.Pain = math.min(h.Pain, 0.9f);
                            h.BloodLoss = math.min(h.BloodLoss, cfg.IncapacitationBloodLoss - 100f); // fluids from the medic
                        }
                        else h.Stabilised = 0; // stabilisation failed: the soldier keeps deteriorating
                    }
                }
                else if (h.TreatedBy < 0)
                {
                    h.Shock += cfg.IncapacitatedDeteriorationPerSec * dt * (1f + bloodFactor);
                    if (h.Shock >= 1f) { Kill(ref h, time); return true; }
                }
                return false;
            }

            if (h.BloodLoss >= cfg.IncapacitationBloodLoss || effPain >= cfg.ShockPainThreshold)
            {
                SetIncapacitated(ref h, time);
                return false;
            }

            if (h.TreatedBy >= 0 || selfTreating != 0) h.State = HealthState.UnderTreatment;
            else if (h.Severity >= 0.65f) h.State = HealthState.SevereInjury;
            else if (h.Severity >= 0.33f) h.State = HealthState.ModerateInjury;
            else if (anyWound || h.Severity > 0.06f) h.State = HealthState.LightInjury;
            else h.State = HealthState.Healthy;
            return false;
        }

        /// <summary>Index of the untreated wound with the highest effective bleeding (-1 if none). Arterial limb wounds need a tourniquet.</summary>
        public static int WorstWound(NativeArray<Wound> wounds, int soldier, out bool needsTourniquet)
        {
            needsTourniquet = false;
            int best = -1; float bestBleed = 0.25f;
            for (int z = 0; z < Zones; z++)
            {
                var w = wounds[soldier * Zones + z];
                if (w.Treatment != 0 || w.Bleed < bestBleed) continue;
                best = z; bestBleed = w.Bleed;
                needsTourniquet = w.Arterial != 0 && IsLimb((BodyZone)z);
            }
            return best;
        }

        public static float UntreatedBleed(NativeArray<Wound> wounds, int soldier)
        {
            float b = 0f;
            for (int z = 0; z < Zones; z++)
            {
                var w = wounds[soldier * Zones + z];
                if (w.Treatment == 0) b += w.Bleed;
            }
            return b;
        }

        /// <summary>Completes one self-aid action. Returns false if nothing was done (no supplies / no wound).</summary>
        public static bool ApplySelfAid(ref SoldierHealth h, NativeArray<Wound> wounds, int soldier, ActionState action)
        {
            if (action == ActionState.Morphine)
            {
                if (h.Morphine == 0) return false;
                h.Morphine--; h.MorphineLevel = 1f; return true;
            }
            int z = WorstWound(wounds, soldier, out bool tq);
            if (z < 0) return false;
            var w = wounds[soldier * Zones + z];
            if (action == ActionState.Tourniquet && tq && h.Tourniquets > 0)
            {
                h.Tourniquets--; w.Treatment = 2;
            }
            else if (h.Bandages > 0)
            {
                h.Bandages--; w.Treatment = 1;
            }
            else return false;
            wounds[soldier * Zones + z] = w;
            return true;
        }

        /// <summary>Buddy aid on a downed (or badly injured) soldier by `medic`. Consumes the medic's supplies.</summary>
        public static bool ApplyBuddyAid(ref SoldierHealth patient, ref SoldierHealth medic, NativeArray<Wound> wounds, int patientId, in MedicalConfig cfg)
        {
            if (patient.Alive == 0) return false;
            bool any = false;
            for (int z = 0; z < Zones; z++)
            {
                int wi = patientId * Zones + z;
                var w = wounds[wi];
                if (w.Treatment != 0 || w.Bleed < 0.2f) continue;
                if (w.Arterial != 0 && IsLimb((BodyZone)z) && medic.Tourniquets > 0) { medic.Tourniquets--; w.Treatment = 2; any = true; }
                else if (medic.Bandages > 0) { medic.Bandages--; w.Treatment = 1; any = true; }
                wounds[wi] = w;
            }
            if (medic.Morphine > 0 && patient.MorphineLevel < 0.3f && patient.Pain > 0.6f) { medic.Morphine--; patient.MorphineLevel = 1f; any = true; }
            float remaining = 0f;
            for (int z = 0; z < Zones; z++)
            {
                var w = wounds[patientId * Zones + z];
                remaining += w.Treatment == 2 ? 0f : (w.Treatment == 1 ? w.Bleed * (w.Arterial != 0 ? 0.35f : 0.08f) : w.Bleed);
            }
            if (patient.State == HealthState.Incapacitated && patient.BloodLoss < cfg.StabiliseMaxBloodLoss && remaining < 3f)
            {
                patient.Stabilised = 1;
                patient.StabiliseTimer = cfg.StabiliseRecoverTime;
                patient.Shock = math.max(0f, patient.Shock - 0.5f);
                any = true;
            }
            return any;
        }

        public static bool NeedsSelfAid(in SoldierHealth h, NativeArray<Wound> wounds, int soldier)
        {
            if (h.Alive == 0 || h.State == HealthState.Incapacitated) return false;
            return UntreatedBleed(wounds, soldier) > 0.6f && (h.Bandages > 0 || h.Tourniquets > 0);
        }
    }
}
