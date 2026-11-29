using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Attrition.Simulation
{
    public static class ContactMemory
    {
        public static int Find(NativeArray<Contact> contacts, int baseIdx, int soldierId)
        {
            for (int k = 0; k < BattleWorld.MaxContacts; k++)
                if (contacts[baseIdx + k].SoldierId == soldierId) return baseIdx + k;
            return -1;
        }

        /// <summary>Finds the slot for `soldierId` or recycles the least valuable one.</summary>
        public static int FindOrAllocate(NativeArray<Contact> contacts, int baseIdx, int soldierId, float time)
        {
            int worst = baseIdx; float worstScore = float.MaxValue;
            for (int k = 0; k < BattleWorld.MaxContacts; k++)
            {
                var c = contacts[baseIdx + k];
                if (c.SoldierId == soldierId) return baseIdx + k;
                if (c.SoldierId < 0) { worst = baseIdx + k; worstScore = -1f; continue; }
                float score = c.Visible * 10f + c.Threat * 2f + c.Awareness - (time - c.LastSeen) * 0.05f;
                if (worstScore >= 0f && score < worstScore) { worstScore = score; worst = baseIdx + k; }
            }
            var fresh = Contact.Empty;
            fresh.SoldierId = soldierId;
            fresh.LastSeen = -1000f;
            contacts[worst] = fresh;
            return worst;
        }

        /// <summary>Adds a non-visual contact (sound, squad call-out, incoming fire). Never overrides better information.</summary>
        public static void Report(NativeArray<Contact> contacts, int baseIdx, int soldierId, float3 pos, float accuracy, ContactSource src, float time)
        {
            int slot = FindOrAllocate(contacts, baseIdx, soldierId, time);
            var c = contacts[slot];
            if (c.Visible != 0) return;
            bool better = accuracy >= c.Accuracy * 0.8f || time - c.LastSeen > 4f;
            if (!better) return;
            c.Position = pos;
            c.Accuracy = accuracy;
            c.LastSeen = time;
            c.Source = src;
            contacts[slot] = c;
        }
    }

    /// <summary>
    /// Visual + auditory perception with gradual detection (awareness accumulates over time depending on distance,
    /// stance, movement, muzzle flashes, vegetation and attention). No soldier ever knows anything it did not
    /// see, hear, get shot by, or receive from its squad over the radio.
    /// </summary>
    [BurstCompile]
    public struct PerceptionJob : IJobParallelFor
    {
        public SimConfig Config;
        public float Time;
        public float NoiseCellSize;
        public int NoiseX, NoiseZ;

        [ReadOnly] public NativeArray<SoldierIdentity> Identity;
        [ReadOnly] public NativeArray<SoldierKinematics> Kin;
        [ReadOnly] public NativeArray<SoldierHealth> Health;
        [ReadOnly] public NativeArray<SoldierCombat> Combat;
        [ReadOnly] public NativeArray<SoldierMorale> Morale;
        [ReadOnly] public NativeArray<SoldierLod> Lod;
        [ReadOnly] public NativeArray<WeaponStats> Weapons;
        [ReadOnly] public NativeArray<SquadContact> SquadContacts;
        [ReadOnly] public NativeArray<NoiseCell> Noise;
        public TacticalMap Map;
        public SpatialGrid Grid;

        public NativeArray<SoldierBrain> Brain;
        [NativeDisableParallelForRestriction] public NativeArray<Contact> Contacts;

        public void Execute(int i)
        {
            var brain = Brain[i];
            var h = Health[i];
            if (h.Alive == 0) return;
            bool forced = brain.WakeRequested != 0;
            if (Time < brain.NextPerceive && !forced) return;

            float interval = LodScheduling.Interval(Lod[i].SimTier, Config.Lod) * Config.Lod.PerceptionIntervalMul;
            float dt = math.clamp(Time - brain.LastPerceive, 0f, 2f);
            brain.LastPerceive = Time;
            brain.NextPerceive = Time + interval * brain.Rng.NextFloat(0.85f, 1.15f);

            int baseIdx = i * BattleWorld.MaxContacts;
            var me = Identity[i];
            var k = Kin[i];
            var pc = Config.Perception;

            // ---------------- forget / age contacts
            for (int s = 0; s < BattleWorld.MaxContacts; s++)
            {
                var c = Contacts[baseIdx + s];
                if (c.SoldierId < 0) continue;
                if (Health[c.SoldierId].Alive == 0 || Time - c.LastSeen > pc.ContactForgetTime)
                {
                    Contacts[baseIdx + s] = Contact.Empty;
                    continue;
                }
                c.Visible = 0;
                c.Accuracy *= math.exp(-dt / 12f);
                Contacts[baseIdx + s] = c;
            }

            if (h.State == HealthState.Incapacitated)
            {
                brain.TargetId = -1;
                Brain[i] = brain;
                return;
            }

            Stance myStance = BodyModel.EffectiveStance(k, h);
            float3 eye = BodyModel.EyePosition(k, myStance);
            var myWeapon = Weapons[Combat[i].WeaponId];
            float zoom = Combat[i].Ads > 0.8f ? myWeapon.OpticZoom : 1f;
            float range = (pc.MaxVisualRange + (zoom - 1f) * pc.OpticRangeBonusPerZoom) * math.lerp(0.85f, 1.15f, math.saturate(me.Skill.Awareness - 0.6f));
            float2 facing = MathX.YawToDir(k.AimYaw);
            float cosCentral = math.cos(math.radians(pc.CentralFovDeg * 0.5f));
            float cosPeripheral = math.cos(math.radians(pc.PeripheralFovDeg * 0.5f));
            var morale = Morale[i];

            // ---------------- gather candidates (spatial grid, cell-level frustum culling), keep the best few
            var cand = new NativeArray<int>(pc.MaxLosChecksPerUpdate, Allocator.Temp);
            var candScore = new NativeArray<float>(pc.MaxLosChecksPerUpdate, Allocator.Temp);
            int candCount = 0;
            Grid.CellRange(k.Position.xz, range, out int x0, out int z0, out int x1, out int z1);
            for (int cz = z0; cz <= z1; cz++)
                for (int cx = x0; cx <= x1; cx++)
                {
                    float2 cellCenter = new float2((cx + 0.5f) * Grid.CellSize, (cz + 0.5f) * Grid.CellSize);
                    float2 toCell = cellCenter - k.Position.xz;
                    float cellDist = math.length(toCell);
                    if (cellDist - Grid.CellSize * 0.75f > range) continue;
                    if (cellDist > Grid.CellSize * 1.5f && math.dot(toCell / cellDist, facing) < cosPeripheral - 0.35f) continue;
                    int cell = cz * Grid.Width + cx;
                    int end = Grid.End(cell);
                    for (int it = Grid.Start(cell); it < end; it++)
                    {
                        int j = Grid.Items[it];
                        if (j == i || Identity[j].Team == me.Team) continue;
                        var kj = Kin[j];
                        float2 d2 = kj.Position.xz - k.Position.xz;
                        float d = math.length(d2);
                        if (d > range) continue;
                        float cosA = d > 0.01f ? math.dot(d2 / d, facing) : 1f;
                        bool close = d < 6f;
                        // footsteps of moving enemies nearby are heard regardless of facing
                        if (d < pc.HearingRangeFootsteps && kj.NoiseRadius > d * 0.8f)
                            ContactMemory.Report(Contacts, baseIdx, j, kj.Position + new float3(brain.Rng.NextFloat(-1.5f, 1.5f), 0, brain.Rng.NextFloat(-1.5f, 1.5f)), 0.45f, ContactSource.Audio, Time);
                        if (cosA < cosPeripheral && !close) continue;
                        float score = 1f / (d + 8f);
                        int known = ContactMemory.Find(Contacts, baseIdx, j);
                        if (known >= 0) score += 0.5f + Contacts[known].Awareness * 0.5f;
                        if (Time - Combat[j].LastShotTime < 1.5f) score += 0.25f;
                        if (cosA >= cosCentral) score += 0.1f;
                        // insertion into the small top-K buffer
                        if (candCount < cand.Length) { cand[candCount] = j; candScore[candCount] = score; candCount++; }
                        else
                        {
                            int worst = 0;
                            for (int q = 1; q < candCount; q++) if (candScore[q] < candScore[worst]) worst = q;
                            if (score > candScore[worst]) { cand[worst] = j; candScore[worst] = score; }
                        }
                    }
                }

            // ---------------- visual detection on the best candidates
            for (int q = 0; q < candCount; q++)
            {
                int j = cand[q];
                var kj = Kin[j];
                var hj = Health[j];
                Stance ts = BodyModel.EffectiveStance(kj, hj);
                float3 chest = BodyModel.ChestPosition(kj, ts);
                float vis = Map.Visibility(eye, chest, pc.VegetationOpacityPerMeter);
                if (vis <= 0f)
                {
                    float3 head = BodyModel.EyePosition(kj, ts) + new float3(0, 0.05f, 0);
                    vis = Map.Visibility(eye, head, pc.VegetationOpacityPerMeter) * 0.55f; // only the head shows
                }
                int slot = ContactMemory.Find(Contacts, baseIdx, j);
                if (vis <= 0f)
                {
                    if (slot >= 0)
                    {
                        var c0 = Contacts[slot];
                        c0.Awareness = math.max(0f, c0.Awareness - pc.AwarenessDecay * dt);
                        Contacts[slot] = c0;
                    }
                    continue;
                }
                float2 d2 = kj.Position.xz - k.Position.xz;
                float d = math.max(math.length(d2), 0.5f);
                float cosA = math.dot(d2 / d, facing);
                float fov = cosA >= cosCentral ? 1f : (d < 6f ? 0.6f : pc.PeripheralFactor);
                if (cosA < cosPeripheral) fov = d < 6f ? 0.35f : 0f;
                if (fov <= 0f) continue;
                float stanceVis = ts == Stance.Standing ? 1f : ts == Stance.Crouched ? 0.6f : 0.28f;
                float moving = 1f + math.saturate(kj.Speed / 3.5f) * (pc.MovingVisibilityMul - 1f);
                float firing = Time - Combat[j].LastShotTime < 1.2f ? pc.FiringVisibilityMul : 1f;
                float effDist = d / math.max(zoom, 1f);
                float rangeFactor = math.pow(pc.DetectionRangeRef / math.max(effDist, pc.DetectionRangeRef), 1.3f);
                float attention = 1f;
                if (slot >= 0) attention += Contacts[slot].Accuracy * 1.5f;     // looking where we expect them
                if (morale.SuppressorId == j && Time - morale.LastSuppressedTime < 3f) attention += 1f;
                float rate = pc.BaseDetectionRate * me.Skill.Awareness * fov * stanceVis * moving * firing * vis * rangeFactor * attention
                             * (1f - morale.Stress * 0.3f);
                if (slot < 0)
                {
                    if (rate * dt < 0.02f) continue;
                    slot = ContactMemory.FindOrAllocate(Contacts, baseIdx, j, Time);
                }
                var c = Contacts[slot];
                c.Awareness = math.min(1f, c.Awareness + rate * dt);
                if (c.Awareness >= 1f)
                {
                    float err = d > 150f ? (d - 150f) * 0.01f : 0f;
                    c.Visible = 1;
                    c.Position = kj.Position + new float3(brain.Rng.NextFloat(-err, err), 0, brain.Rng.NextFloat(-err, err));
                    c.Velocity = kj.Velocity;
                    c.LastSeen = Time;
                    c.Accuracy = 1f;
                    c.Source = ContactSource.Visual;
                }
                Contacts[slot] = c;
            }
            cand.Dispose();
            candScore.Dispose();

            // ---------------- gunfire heard (noise map of the enemy team)
            int enemyLayer = (int)BattleWorld.Enemy(me.Team);
            float hearR = 700f;
            int nx0 = math.max(0, (int)((k.Position.x - hearR) / NoiseCellSize)), nx1 = math.min(NoiseX - 1, (int)((k.Position.x + hearR) / NoiseCellSize));
            int nz0 = math.max(0, (int)((k.Position.z - hearR) / NoiseCellSize)), nz1 = math.min(NoiseZ - 1, (int)((k.Position.z + hearR) / NoiseCellSize));
            float lastHeard = Time - math.max(dt, 0.05f) - 0.05f;
            for (int nz = nz0; nz <= nz1; nz++)
                for (int nx = nx0; nx <= nx1; nx++)
                {
                    var n = Noise[enemyLayer * NoiseX * NoiseZ + nz * NoiseX + nx];
                    if (n.Source < 0 || n.Time < lastHeard) continue;
                    float d = math.distance(n.Position, k.Position);
                    if (d > n.Radius) continue;
                    float errR = d * pc.AudioPositionErrorFrac;
                    float3 est = n.Position + new float3(brain.Rng.NextFloat(-errR, errR), 0, brain.Rng.NextFloat(-errR, errR));
                    ContactMemory.Report(Contacts, baseIdx, n.Source, est, math.saturate(0.6f - d / 1500f), ContactSource.Audio, Time);
                }

            // ---------------- incoming fire / wounds reveal the shooter's rough direction
            if (morale.SuppressorId >= 0 && morale.LastSuppressedTime > Time - dt - 0.1f)
            {
                float d = math.distance(morale.SuppressionSource, k.Position);
                float errR = d * 0.15f;
                ContactMemory.Report(Contacts, baseIdx, morale.SuppressorId,
                    morale.SuppressionSource + new float3(brain.Rng.NextFloat(-errR, errR), 0, brain.Rng.NextFloat(-errR, errR)), 0.4f, ContactSource.Suppression, Time);
            }
            if (h.LastAttackerId >= 0 && h.LastHitTime > Time - dt - 0.1f && Health[h.LastAttackerId].Alive != 0)
            {
                float3 ap = Kin[h.LastAttackerId].Position;
                float d = math.distance(ap, k.Position);
                float errR = d * 0.1f;
                ContactMemory.Report(Contacts, baseIdx, h.LastAttackerId, ap + new float3(brain.Rng.NextFloat(-errR, errR), 0, brain.Rng.NextFloat(-errR, errR)), 0.55f, ContactSource.Damage, Time);
            }

            // ---------------- squad radio (call-outs arrive with a delay)
            if (me.Squad >= 0)
            {
                int sb = me.Squad * BattleWorld.SquadContactSlots;
                for (int s = 0; s < BattleWorld.SquadContactSlots; s++)
                {
                    var sc = SquadContacts[sb + s];
                    if (sc.SoldierId < 0 || Time - sc.FirstReport < pc.SquadCalloutDelay || Time - sc.LastSeen > 20f) continue;
                    if (Health[sc.SoldierId].Alive == 0) continue;
                    ContactMemory.Report(Contacts, baseIdx, sc.SoldierId, sc.Position, sc.Accuracy * 0.7f, ContactSource.Squad, sc.LastSeen);
                }
            }

            // ---------------- threat assessment & primary target
            int best = -1; float bestScore = 0f;
            for (int s = 0; s < BattleWorld.MaxContacts; s++)
            {
                var c = Contacts[baseIdx + s];
                if (c.SoldierId < 0) continue;
                float d = math.distance(c.Position, k.Position);
                var hj = Health[c.SoldierId];
                float able = hj.State == HealthState.Incapacitated ? 0.05f : 1f;
                float wthreat = Weapons[Combat[c.SoldierId].WeaponId].EffectiveRange >= d ? 1f : 0.6f;
                c.Threat = able * wthreat * (c.Visible != 0 ? 1f : 0.35f + 0.4f * c.Accuracy) / (1f + d / 120f);
                Contacts[baseIdx + s] = c;
                if (c.Visible == 0 || able < 0.5f) continue;
                float suit = d <= myWeapon.EffectiveRange ? 1f : math.saturate(1f - (d - myWeapon.EffectiveRange) / math.max(myWeapon.MaxRange - myWeapon.EffectiveRange, 1f));
                float score = c.Threat * (0.4f + 0.6f * suit) + (c.SoldierId == brain.TargetId ? 0.15f : 0f);
                if (score > bestScore) { bestScore = score; best = c.SoldierId; }
            }
            if (best != brain.TargetId)
            {
                if (best >= 0)
                {
                    float reaction = me.Skill.ReactionTime * MoraleModel.ReactionFactor(morale);
                    // switching between already tracked targets is quicker than reacting to a surprise
                    bool wasKnown = brain.TargetId >= 0;
                    brain.ReactionReadyTime = Time + reaction * (wasKnown ? 0.5f : 1f);
                    brain.TargetAcquiredTime = Time;
                    brain.RangeEstimateError = brain.Rng.NextFloat(-0.15f, 0.15f) * (1.3f - me.Skill.Marksmanship);
                    brain.WakeRequested = 1; // re-think with the new information
                }
                brain.TargetId = best;
            }
            if (best >= 0)
            {
                int ts = ContactMemory.Find(Contacts, baseIdx, best);
                if (ts >= 0) brain.TargetPos = Contacts[ts].Position;
            }
            Brain[i] = brain;
        }
    }

    public static class LodScheduling
    {
        public static float Interval(byte tier, in LodConfig c)
        {
            switch (tier)
            {
                case 0: return c.Tier0Interval;
                case 1: return c.Tier1Interval;
                case 2: return c.Tier2Interval;
                default: return c.Tier3Interval;
            }
        }
    }
}
