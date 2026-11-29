using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Attrition.Simulation
{
    /// <summary>Situation summary every utility consideration reads (built once per think).</summary>
    public struct DecisionContext
    {
        public int Target;
        public float TargetDist;
        public float3 TargetPos;
        public int ThreatCount;
        public float ThreatLevel;          // 0..1+
        public float3 ThreatPos;           // weighted centre of known threats
        public float NearestThreatDist;
        public int LostContact;            // best recently lost / audio contact
        public float3 LostContactPos;
        public float LostContactAge;
        public float LostContactAccuracy;
        public float CoverQuality;         // current protection against the main threat
        public float Safety;               // 0 = in mortal danger, 1 = safe
        public float MagFrac, AmmoFrac;
        public float RangeSuit;
        public bool UnderFire;
        public float Bleed;
        public int BuddyId;
        public float BuddyDist;
        public int DropId;
        public float DropDist;
        public int CrateId;
        public float CrateDist;
        public float SlotDist;
        public float3 SlotPos;
    }

    /// <summary>
    /// Utility AI (top layer) choosing an Intent from weighted considerations; the chosen intent is translated into
    /// movement goals, stances and actions executed by <see cref="ActionJob"/> (bottom layer, a small HFSM).
    /// Runs at the soldier's LOD think rate, staggered, and immediately on important events (WakeRequested).
    /// </summary>
    [BurstCompile]
    public struct DecisionJob : IJobParallelFor
    {
        public SimConfig Config;
        public float Time;
        public int SoldierCount;

        [ReadOnly] public NativeArray<SoldierIdentity> Identity;
        [ReadOnly] public NativeArray<SoldierKinematics> Kin;
        [ReadOnly] public NativeArray<SoldierHealth> Health;
        [ReadOnly] public NativeArray<SoldierStamina> Stamina;
        [ReadOnly] public NativeArray<SoldierMorale> Morale;
        [ReadOnly] public NativeArray<SoldierCombat> Combat;
        [ReadOnly] public NativeArray<SoldierLod> Lod;
        [ReadOnly] public NativeArray<Contact> Contacts;
        [ReadOnly] public NativeArray<Wound> Wounds;
        [ReadOnly] public NativeArray<WeaponStats> Weapons;
        [ReadOnly] public NativeArray<SquadState> Squads;
        [ReadOnly] public NativeArray<DroppedWeapon> Drops;
        [ReadOnly] public NativeArray<SupplyCrate> Crates;
        [ReadOnly] public NativeArray<SoldierSnapshot> Snapshot;
        [ReadOnly] public NativeArray<MatchState> Match;
        public TacticalMap Map;
        public SpatialGrid Grid;
        public CoverDatabase Cover;
        public FlowFieldSet Flow;
        public int BaseFieldBlue, BaseFieldRed;

        public NativeArray<SoldierBrain> Brain;
        public NativeArray<SoldierNav> Nav;

        public void Execute(int i)
        {
            var h = Health[i];
            if (h.Alive == 0) return;
            var id = Identity[i];
            if (id.IsPlayer != 0) return;
            var brain = Brain[i];
            if (Time < brain.NextThink && brain.WakeRequested == 0) return;
            float interval = LodScheduling.Interval(Lod[i].SimTier, Config.Lod);
            brain.NextThink = Time + interval * brain.Rng.NextFloat(0.85f, 1.15f);
            brain.LastThink = Time;
            brain.WakeRequested = 0;
            var nav = Nav[i];

            if (h.State == HealthState.Incapacitated)
            {
                brain.Intent = Intent.None;
                brain.HasMoveGoal = 0;
                nav.Mode = 0;
                Brain[i] = brain; Nav[i] = nav;
                return;
            }

            var ctx = BuildContext(i, id, h, ref brain);
            var morale = Morale[i];
            var st = Stamina[i];
            var combat = Combat[i];
            var w = Weapons[combat.WeaponId];
            var skill = id.Skill;
            var squad = id.Squad >= 0 ? Squads[id.Squad] : default;
            var ai = Config.Ai;

            // forced psychological states
            if (morale.Pinned != 0)
            {
                Choose(ref brain, Intent.Pinned, 1f);
                ApplyIntent(i, ref brain, ref nav, ctx, id, h, combat, w);
                Brain[i] = brain; Nav[i] = nav;
                return;
            }

            float noise = (1f - skill.Decision) * 0.16f;
            float fear = morale.Fear, conf = morale.Confidence, supp = morale.Suppression;
            float best = -1f; Intent bestIntent = Intent.HoldPosition;

            // ---- Engage
            if (ctx.Target >= 0 && combat.Mag + combat.Reserve > 0)
            {
                float s = 0.55f + 0.25f * ctx.RangeSuit + 0.15f * conf - 0.32f * fear
                          - 0.3f * supp * (1f - ctx.CoverQuality) + 0.12f * ctx.CoverQuality;
                if (combat.Mag == 0) s -= 0.3f;
                Consider(ref best, ref bestIntent, Intent.Engage, s, brain, noise);
            }
            // ---- Suppress a recently lost / heard contact
            if (ctx.Target < 0 && ctx.LostContact >= 0 && ctx.LostContactAge < 6f && ctx.LostContactAccuracy > 0.35f && combat.Mag > 0 && ctx.AmmoFrac > 0.25f)
            {
                float roleBonus = id.Role == SquadRole.Gunner ? 0.25f : 0f;
                float s = 0.28f + roleBonus + 0.1f * skill.Discipline - fear * 0.2f + (ctx.LostContactAge < 2f ? 0.1f : 0f);
                if (ctx.TargetDist > w.MaxRange) s = 0f;
                Consider(ref best, ref bestIntent, Intent.Suppress, s, brain, noise);
            }
            // ---- Take cover
            if (ctx.ThreatCount > 0 && ctx.CoverQuality < 0.55f)
            {
                float s = 0.25f + 0.45f * math.saturate(ctx.ThreatLevel) * (1f - ctx.CoverQuality) + 0.3f * fear + 0.35f * supp + (ctx.UnderFire ? 0.2f : 0f);
                if (brain.CoverId >= 0 && ctx.CoverQuality > 0.15f && Time - brain.IntentStart < 6f) s -= 0.25f;
                if (ctx.Target >= 0 && ctx.RangeSuit > 0.5f && !ctx.UnderFire) s -= 0.15f;
                Consider(ref best, ref bestIntent, Intent.TakeCover, s, brain, noise);
            }
            // ---- Reload
            if (combat.Reserve > 0 && combat.Mag < w.MagazineSize)
            {
                float s = combat.Mag == 0 ? 0.95f : (ctx.MagFrac < 0.4f ? 0.2f + 0.55f * (1f - ctx.MagFrac) * ctx.Safety : 0.05f * ctx.Safety);
                Consider(ref best, ref bestIntent, Intent.Reload, s, brain, noise);
            }
            // ---- Self aid
            if (ctx.Bleed > 0.6f && (h.Bandages > 0 || h.Tourniquets > 0))
            {
                float s = (0.3f + math.min(ctx.Bleed / 10f, 0.6f) + h.Severity * 0.25f) * (0.45f + 0.55f * ctx.Safety);
                if (ctx.Bleed > 6f) s += 0.25f;
                Consider(ref best, ref bestIntent, Intent.SelfAid, s, brain, noise);
            }
            // ---- Buddy aid
            if (ctx.BuddyId >= 0)
            {
                float medic = id.Role == SquadRole.Medic ? 0.25f : 0f;
                float s = (0.32f + medic) * (0.35f + 0.65f * ctx.Safety) - h.Severity * 0.25f - fear * 0.15f + (ctx.BuddyDist < 6f ? 0.1f : 0f);
                Consider(ref best, ref bestIntent, Intent.BuddyAid, s, brain, noise);
            }
            // ---- Resupply / scavenge
            if (ctx.AmmoFrac < 0.3f)
            {
                if (ctx.DropId >= 0)
                    Consider(ref best, ref bestIntent, Intent.Scavenge, (0.3f + (0.3f - ctx.AmmoFrac) * 1.6f) * (0.4f + 0.6f * ctx.Safety) + (combat.Mag + combat.Reserve == 0 ? 0.3f : 0f), brain, noise);
                if (ctx.CrateId >= 0)
                    Consider(ref best, ref bestIntent, Intent.Resupply, (0.25f + (0.3f - ctx.AmmoFrac) * 1.5f) * (0.4f + 0.6f * ctx.Safety) + (combat.Mag + combat.Reserve == 0 ? 0.35f : 0f) - ctx.CrateDist / 1500f, brain, noise);
            }
            else if (ctx.DropId >= 0 && ctx.DropDist < 12f && ctx.Safety > 0.6f && ctx.AmmoFrac < 0.6f)
            {
                Consider(ref best, ref bestIntent, Intent.Scavenge, 0.2f, brain, noise);
            }
            // ---- Squad movement (advance to slot)
            if (ctx.SlotDist > 8f)
            {
                float orderBonus = squad.Order == SquadOrder.Assault ? 0.15f : squad.Order == SquadOrder.Sweep ? 0.12f : 0f;
                float s = 0.36f + 0.18f * conf + 0.15f * skill.Aggression + orderBonus - 0.38f * math.saturate(ctx.ThreatLevel) - 0.3f * fear;
                if (squad.Order == SquadOrder.FallBack) s += 0.2f;
                Consider(ref best, ref bestIntent, Intent.Advance, s, brain, noise);
            }
            // ---- Flank a contact that went quiet
            if (ctx.Target < 0 && ctx.LostContact >= 0 && ctx.LostContactAge > 3f && ctx.LostContactAge < 30f && ctx.LostContactAccuracy > 0.25f)
            {
                float d = math.distance(ctx.LostContactPos, Kin[i].Position);
                if (d > 30f && d < 220f)
                {
                    float s = 0.18f + 0.35f * skill.Aggression * conf - fear * 0.3f + (squad.Order == SquadOrder.Sweep ? 0.12f : 0f);
                    Consider(ref best, ref bestIntent, Intent.Flank, s, brain, noise);
                }
            }
            // ---- Investigate (heard, not seen)
            if (ctx.Target < 0 && ctx.LostContact >= 0 && ctx.LostContactAge < 25f)
            {
                float d = math.distance(ctx.LostContactPos, Kin[i].Position);
                if (d < 260f)
                {
                    float s = 0.26f + 0.2f * conf - 0.22f * fear + 0.1f * skill.Aggression + (squad.Order == SquadOrder.Sweep ? 0.22f : 0f)
                              + (squad.Order == SquadOrder.Assault ? 0.08f : 0f);
                    Consider(ref best, ref bestIntent, Intent.Investigate, s, brain, noise);
                }
            }
            // ---- Retreat
            {
                float s = -0.1f + fear * 0.6f + (h.Severity > 0.6f && ctx.ThreatCount > 0 ? 0.25f : 0f) - skill.Discipline * 0.15f
                          + (squad.Order == SquadOrder.FallBack ? 0.25f : 0f) + (combat.Mag + combat.Reserve == 0 && ctx.ThreatCount > 0 ? 0.3f : 0f);
                Consider(ref best, ref bestIntent, Intent.Retreat, s, brain, noise);
            }
            // ---- Hold (baseline)
            Consider(ref best, ref bestIntent, Intent.HoldPosition, 0.2f + 0.12f * ctx.CoverQuality + skill.Discipline * 0.08f, brain, noise);

            // minimum time in an intent unless something urgent changed
            if (bestIntent != brain.Intent && Time - brain.IntentStart < ai.MinIntentTime && !ctx.UnderFire && brain.Intent != Intent.None
                && IntentStillValid(brain.Intent, ctx, combat))
                bestIntent = brain.Intent;

            Choose(ref brain, bestIntent, best);
            ApplyIntent(i, ref brain, ref nav, ctx, id, h, combat, w);
            Brain[i] = brain;
            Nav[i] = nav;
        }

        void Consider(ref float best, ref Intent bestIntent, Intent intent, float score, in SoldierBrain brain, float noise)
        {
            var rng = brain.Rng; // copy: noise must not advance the stored generator inconsistently
            uint h = MathX.Hash((uint)intent * 7919u, (uint)(brain.LastThink * 1000f) ^ rng.state);
            float n = ((h & 0xFFFF) / 65535f * 2f - 1f) * noise;
            if (intent == brain.Intent) score += Config.Ai.CommitmentBonus;
            score += n;
            if (score > best) { best = score; bestIntent = intent; }
        }

        static bool IntentStillValid(Intent intent, in DecisionContext ctx, in SoldierCombat combat)
        {
            switch (intent)
            {
                case Intent.Engage: return ctx.Target >= 0 && combat.Mag + combat.Reserve > 0;
                case Intent.Suppress: return ctx.LostContact >= 0 && combat.Mag > 0;
                case Intent.BuddyAid: return ctx.BuddyId >= 0;
                case Intent.Scavenge: return ctx.DropId >= 0;
                case Intent.Resupply: return ctx.CrateId >= 0;
                case Intent.Flank:
                case Intent.Investigate: return ctx.LostContact >= 0;
                case Intent.Reload: return combat.Reserve > 0;
                default: return true;
            }
        }

        void Choose(ref SoldierBrain brain, Intent intent, float score)
        {
            if (intent != brain.Intent) { brain.Intent = intent; brain.IntentStart = Time; }
            brain.IntentScore = score;
        }

        DecisionContext BuildContext(int i, in SoldierIdentity id, in SoldierHealth h, ref SoldierBrain brain)
        {
            var ctx = new DecisionContext { Target = -1, LostContact = -1, BuddyId = -1, DropId = -1, CrateId = -1, NearestThreatDist = 9999f };
            var k = Kin[i];
            var combat = Combat[i];
            var w = Weapons[combat.WeaponId];
            int baseIdx = i * BattleWorld.MaxContacts;
            float3 threatSum = float3.zero; float threatW = 0f;
            float bestLost = 0f;
            for (int s = 0; s < BattleWorld.MaxContacts; s++)
            {
                var c = Contacts[baseIdx + s];
                if (c.SoldierId < 0) continue;
                float age = Time - c.LastSeen;
                float d = math.distance(c.Position, k.Position);
                bool immediate = c.Visible != 0 || (age < 6f && c.Accuracy >= 0.4f && d < 260f) || (age < 2.5f && c.Source == ContactSource.Damage);
                if (immediate)
                {
                    ctx.ThreatCount++;
                    ctx.ThreatLevel += c.Threat;
                    threatSum += c.Position * c.Threat; threatW += c.Threat;
                    ctx.NearestThreatDist = math.min(ctx.NearestThreatDist, d);
                }
                if (c.Visible == 0 && Health[c.SoldierId].State != HealthState.Incapacitated)
                {
                    float v = c.Accuracy * math.exp(-age / 15f) / (1f + d / 200f);
                    if (v > bestLost) { bestLost = v; ctx.LostContact = c.SoldierId; ctx.LostContactPos = c.Position; ctx.LostContactAge = age; ctx.LostContactAccuracy = c.Accuracy; }
                }
            }
            ctx.ThreatPos = threatW > 0f ? threatSum / threatW : k.Position;
            if (brain.TargetId >= 0 && Health[brain.TargetId].Alive != 0)
            {
                ctx.Target = brain.TargetId;
                ctx.TargetPos = brain.TargetPos;
                ctx.TargetDist = math.distance(brain.TargetPos, k.Position);
                ctx.RangeSuit = ctx.TargetDist <= w.EffectiveRange ? 1f : math.saturate(1f - (ctx.TargetDist - w.EffectiveRange) / math.max(w.MaxRange - w.EffectiveRange, 1f));
            }
            else if (ctx.LostContact >= 0) ctx.TargetDist = math.distance(ctx.LostContactPos, k.Position);

            if (brain.CoverId >= 0 && math.distance(Cover.Points[brain.CoverId].Position, k.Position) < 1.5f)
                ctx.CoverQuality = ctx.ThreatCount > 0 ? CoverDatabase.ProtectionAgainst(Cover.Points[brain.CoverId], ctx.ThreatPos) : 0.6f;
            if ((Map.FlagsAt(k.Position) & CellFlags.Interior) != 0) ctx.CoverQuality = math.max(ctx.CoverQuality, 0.35f);
            var m = Morale[i];
            ctx.UnderFire = Time - m.LastSuppressedTime < 2f || Time - h.LastHitTime < 3f;
            ctx.Safety = math.saturate(1f - math.saturate(ctx.ThreatLevel) * (1f - ctx.CoverQuality) - m.Suppression * 0.5f - (ctx.UnderFire ? 0.25f : 0f));
            ctx.MagFrac = (float)combat.Mag / math.max(1, w.MagazineSize);
            ctx.AmmoFrac = (float)(combat.Mag + combat.Reserve) / math.max(1, w.MagazineSize + w.MaxReserve);
            ctx.Bleed = MedicalModel.UntreatedBleed(Wounds, i);

            // squad slot
            if (id.Squad >= 0)
            {
                var sq = Squads[id.Squad];
                ctx.SlotPos = SquadSlots.SlotPosition(sq, id.SquadSlot, Config.Ai.SquadSlotSpacing);
                ctx.SlotDist = math.distance(ctx.SlotPos.xz, k.Position.xz);
            }

            // nearby downed / badly wounded ally (spatial grid)
            float buddyR = Config.Ai.BuddyAidSearchRadius;
            bool hasSupplies = h.Bandages > 0 || h.Tourniquets > 0;
            if (hasSupplies)
            {
                Grid.CellRange(k.Position.xz, buddyR, out int x0, out int z0, out int x1, out int z1);
                float bestD = buddyR;
                for (int cz = z0; cz <= z1; cz++)
                    for (int cx = x0; cx <= x1; cx++)
                    {
                        int cell = cz * Grid.Width + cx;
                        for (int it = Grid.Start(cell); it < Grid.End(cell); it++)
                        {
                            int j = Grid.Items[it];
                            if (j == i || Identity[j].Team != id.Team) continue;
                            var hj = Health[j];
                            bool needs = hj.State == HealthState.Incapacitated && hj.Stabilised == 0 && (hj.TreatedBy < 0 || hj.TreatedBy == i);
                            if (!needs) continue;
                            float d = math.distance(Snapshot[j].Position, k.Position);
                            if (d < bestD) { bestD = d; ctx.BuddyId = j; ctx.BuddyDist = d; }
                        }
                    }
            }

            // dropped weapons with ammunition nearby (linear scan of a small pool, bounded by capacity)
            float dropR = Config.Ai.ScavengeSearchRadius;
            float bestDrop = dropR;
            for (int d = 0; d < Drops.Length; d++)
            {
                var dw = Drops[d];
                if (dw.Active == 0 || (dw.ClaimedBy >= 0 && dw.ClaimedBy != i) || dw.Mag + dw.Reserve < 5) continue;
                float dist = math.distance(dw.Position, k.Position);
                if (dist < bestDrop) { bestDrop = dist; ctx.DropId = d; ctx.DropDist = dist; }
            }

            // own-team crate
            float bestCrate = Config.Ai.ResupplyMaxDistance;
            for (int c = 0; c < Crates.Length; c++)
            {
                var cr = Crates[c];
                if (cr.Team != id.Team || cr.Supply < 20f) continue;
                float dist = math.distance(cr.Position, k.Position);
                if (dist < bestCrate) { bestCrate = dist; ctx.CrateId = c; ctx.CrateDist = dist; }
            }
            return ctx;
        }

        void ApplyIntent(int i, ref SoldierBrain brain, ref SoldierNav nav, in DecisionContext ctx, in SoldierIdentity id,
            in SoldierHealth h, in SoldierCombat combat, in WeaponStats w)
        {
            var k = Kin[i];
            var squad = id.Squad >= 0 ? Squads[id.Squad] : default;
            var st = Stamina[i];
            bool canSprint = StaminaModel.CanSprint(st, h, Config.Stamina);
            bool threats = ctx.ThreatCount > 0;
            brain.InteractId = -1;
            brain.LookDir = threats ? new float3(math.normalizesafe(ctx.ThreatPos.xz - k.Position.xz), 0) : new float3(squad.Facing, 0);

            switch (brain.Intent)
            {
                case Intent.Engage:
                case Intent.Suppress:
                {
                    StopMoving(ref brain, ref nav);
                    float d = ctx.TargetDist;
                    bool lowCover = brain.CoverId >= 0 && Cover.Points[brain.CoverId].High == 0 && ctx.CoverQuality > 0.2f;
                    bool longRange = d > 120f;
                    bool heavy = w.Class == WeaponClass.Lmg || w.Class == WeaponClass.Sniper || w.Class == WeaponClass.Dmr;
                    if (lowCover) brain.DesiredStance = Stance.Crouched;
                    else if (ctx.CoverQuality < 0.2f && longRange && (heavy || Morale[i].Suppression > 0.3f)) brain.DesiredStance = Stance.Prone;
                    else if (d < 25f) brain.DesiredStance = Stance.Standing;
                    else brain.DesiredStance = Stance.Crouched;
                    if ((Map.FlagsAt(k.Position) & CellFlags.Water) != 0) brain.DesiredStance = Stance.Standing;
                    if (brain.Intent == Intent.Suppress) brain.TargetPos = ctx.LostContactPos;
                    break;
                }
                case Intent.TakeCover:
                {
                    int cp = FindCover(i, k, ctx.ThreatCount > 0 ? ctx.ThreatPos : k.Position + brain.LookDir * 50f, Config.Ai.CoverSearchRadius, ref brain);
                    if (cp >= 0)
                    {
                        brain.DesiredCoverId = cp;
                        var p = Cover.Points[cp];
                        SetGoal(ref brain, ref nav, p.Position, p.Level, canSprint ? MoveMode.Sprint : MoveMode.Run, -1);
                        brain.DesiredStance = Stance.Crouched;
                    }
                    else
                    {
                        // no cover around: get low
                        StopMoving(ref brain, ref nav);
                        brain.DesiredStance = Stance.Prone;
                    }
                    break;
                }
                case Intent.Reload:
                case Intent.HoldPosition:
                    StopMoving(ref brain, ref nav);
                    brain.DesiredStance = threats ? (brain.CoverId >= 0 && Cover.Points[brain.CoverId].High != 0 ? Stance.Standing : Stance.Crouched) : Stance.Crouched;
                    if (threats && ctx.CoverQuality < 0.2f && ctx.NearestThreatDist > 80f) brain.DesiredStance = Stance.Prone;
                    break;
                case Intent.SelfAid:
                    StopMoving(ref brain, ref nav);
                    brain.DesiredStance = threats ? Stance.Prone : Stance.Crouched;
                    break;
                case Intent.BuddyAid:
                {
                    brain.InteractId = ctx.BuddyId;
                    float3 pp = Snapshot[ctx.BuddyId].Position;
                    if (ctx.BuddyDist > 1.4f)
                        SetGoal(ref brain, ref nav, pp, Snapshot[ctx.BuddyId].Level, threats ? MoveMode.Run : MoveMode.Run, -1);
                    else StopMoving(ref brain, ref nav);
                    brain.DesiredStance = Stance.Crouched;
                    break;
                }
                case Intent.Scavenge:
                    brain.InteractId = ctx.DropId;
                    if (ctx.DropDist > 1.2f) SetGoal(ref brain, ref nav, Drops[ctx.DropId].Position, 0, MoveMode.Run, -1);
                    else StopMoving(ref brain, ref nav);
                    brain.DesiredStance = Stance.Crouched;
                    break;
                case Intent.Resupply:
                {
                    brain.InteractId = ctx.CrateId;
                    var cr = Crates[ctx.CrateId];
                    if (ctx.CrateDist > 2f) SetGoal(ref brain, ref nav, cr.Position, 0, canSprint && !threats ? MoveMode.Run : MoveMode.Run, cr.FlowField);
                    else StopMoving(ref brain, ref nav);
                    brain.DesiredStance = Stance.Standing;
                    break;
                }
                case Intent.Advance:
                {
                    float3 slot = ctx.SlotPos;
                    // prefer a cover point near the slot when the enemy is expected
                    int cp = -1;
                    if (ctx.SlotDist < 70f) cp = FindCover(i, new SoldierKinematics { Position = slot, Level = k.Level }, slot + new float3(squad.Facing.x, 0, squad.Facing.y) * 60f, 10f, ref brain);
                    MoveMode mode = threats ? MoveMode.Run : (st.Current > 30f ? MoveMode.Run : MoveMode.Walk);
                    if (threats && canSprint && ctx.Safety < 0.5f) mode = MoveMode.Sprint;
                    if (cp >= 0)
                    {
                        brain.DesiredCoverId = cp;
                        var p = Cover.Points[cp];
                        SetGoal(ref brain, ref nav, p.Position, p.Level, mode, ctx.SlotDist > 60f ? squad.FlowField : (short)-1);
                    }
                    else SetGoal(ref brain, ref nav, slot, squad.UpperLevel, mode, ctx.SlotDist > 60f ? squad.FlowField : (short)-1);
                    brain.DesiredStance = Stance.Standing;
                    break;
                }
                case Intent.Flank:
                {
                    float3 me = k.Position;
                    float2 toMe = math.normalizesafe(me.xz - ctx.LostContactPos.xz);
                    float side = (i & 1) == 0 ? 1f : -1f;
                    float ang = side * 1.1f;
                    float2 rot = new float2(toMe.x * math.cos(ang) - toMe.y * math.sin(ang), toMe.x * math.sin(ang) + toMe.y * math.cos(ang));
                    float dist = math.clamp(math.distance(me.xz, ctx.LostContactPos.xz) * 0.7f, 30f, 90f);
                    float3 goal = ctx.LostContactPos + new float3(rot.x, 0, rot.y) * dist;
                    int cp = FindCover(i, new SoldierKinematics { Position = goal, Level = 0 }, ctx.LostContactPos, 14f, ref brain);
                    if (cp >= 0) { brain.DesiredCoverId = cp; goal = Cover.Points[cp].Position; }
                    SetGoal(ref brain, ref nav, goal, 0, canSprint ? MoveMode.Run : MoveMode.CrouchWalk, -1);
                    brain.DesiredStance = Stance.Crouched;
                    break;
                }
                case Intent.Investigate:
                {
                    float3 me = k.Position;
                    // late in the battle (sweep) soldiers close in all the way instead of stopping half way
                    float closeIn = squad.Order == SquadOrder.Sweep || squad.Order == SquadOrder.Assault ? 0.85f : 0.55f;
                    float3 goal = math.lerp(me, ctx.LostContactPos, closeIn);
                    int cp = FindCover(i, new SoldierKinematics { Position = goal, Level = 0 }, ctx.LostContactPos, 14f, ref brain);
                    if (cp >= 0) { brain.DesiredCoverId = cp; goal = Cover.Points[cp].Position; }
                    SetGoal(ref brain, ref nav, goal, 0, math.distance(me, ctx.LostContactPos) > 80f ? MoveMode.Run : MoveMode.CrouchWalk, -1);
                    brain.DesiredStance = Stance.Crouched;
                    break;
                }
                case Intent.Retreat:
                {
                    // fall back towards the squad / own base, away from the threat
                    int baseField = id.Team == TeamId.Blue ? BaseFieldBlue : BaseFieldRed;
                    float3 away = k.Position + new float3(-brain.LookDir.x, 0, -brain.LookDir.z) * 40f;
                    int cp = FindCover(i, new SoldierKinematics { Position = away, Level = 0 }, ctx.ThreatPos, 16f, ref brain);
                    if (cp >= 0)
                    {
                        brain.DesiredCoverId = cp;
                        SetGoal(ref brain, ref nav, Cover.Points[cp].Position, Cover.Points[cp].Level, canSprint ? MoveMode.Sprint : MoveMode.Run, -1);
                    }
                    else SetGoal(ref brain, ref nav, Flow.Goal[baseField], 0, canSprint ? MoveMode.Sprint : MoveMode.Run, (short)baseField);
                    brain.DesiredStance = Stance.Standing;
                    break;
                }
                case Intent.Pinned:
                    StopMoving(ref brain, ref nav);
                    brain.DesiredStance = Stance.Prone;
                    break;
            }
        }

        void StopMoving(ref SoldierBrain brain, ref SoldierNav nav)
        {
            brain.HasMoveGoal = 0;
            brain.DesiredMode = MoveMode.Idle;
            nav.Mode = 0;
            nav.PathRequested = 0;
        }

        void SetGoal(ref SoldierBrain brain, ref SoldierNav nav, float3 goal, byte level, MoveMode mode, short flowField)
        {
            bool sameGoal = brain.HasMoveGoal != 0 && math.distancesq(brain.MoveGoal.xz, goal.xz) < 4f && brain.MoveGoalLevel == level;
            brain.MoveGoal = goal;
            brain.MoveGoalLevel = level;
            brain.HasMoveGoal = 1;
            brain.DesiredMode = mode;
            if (sameGoal && nav.Mode != 0 && nav.PathFailed == 0) return;
            nav.FinalGoal = goal;
            nav.PathFailed = 0;
            if (flowField >= 0 && Flow.Valid[flowField] != 0)
            {
                nav.Mode = 1;
                nav.FlowField = flowField;
                nav.PathRequested = 0;
            }
            else
            {
                nav.Mode = 2;
                nav.PathRequested = 1;
                nav.PathLength = 0;
                nav.PathIndex = 0;
                nav.PathGoal = goal;
                nav.PathGoalLevel = level;
            }
        }

        /// <summary>Best free cover point near `around` protecting against `threat` (angular test + line of sight confirmation).</summary>
        int FindCover(int i, in SoldierKinematics around, float3 threat, float radius, ref SoldierBrain brain)
        {
            Cover.CellRange(around.Position.xz, radius, out int x0, out int z0, out int x1, out int z1);
            int best = -1, second = -1, third = -1;
            float bs = -1f, ss = -1f, ts = -1f;
            float3 me = Kin[i].Position;
            for (int cz = z0; cz <= z1; cz++)
                for (int cx = x0; cx <= x1; cx++)
                {
                    int cell = cz * Cover.GridW + cx;
                    int end = Cover.CellStart[cell + 1];
                    for (int it = Cover.CellStart[cell]; it < end; it++)
                    {
                        int p = Cover.Items[it];
                        var cp = Cover.Points[p];
                        int owner = Cover.Owner[p];
                        if (owner >= 0 && owner != i) continue;
                        float d = math.distance(cp.Position.xz, around.Position.xz);
                        if (d > radius) continue;
                        float prot = CoverDatabase.ProtectionAgainst(cp, threat);
                        if (prot <= 0.05f) continue;
                        float travel = math.distance(cp.Position, me);
                        float score = prot - d / radius * 0.35f - travel / 120f + (cp.High != 0 ? 0.08f : 0f) + (owner == i ? 0.1f : 0f);
                        if (score > bs) { third = second; ts = ss; second = best; ss = bs; best = p; bs = score; }
                        else if (score > ss) { third = second; ts = ss; second = p; ss = score; }
                        else if (score > ts) { third = p; ts = score; }
                    }
                }
            // confirm with a line of sight test from the threat to a crouched head at the cover point
            for (int n = 0; n < 3; n++)
            {
                int p = n == 0 ? best : n == 1 ? second : third;
                if (p < 0) continue;
                var cp = Cover.Points[p];
                float3 head = cp.Position + new float3(0, cp.High != 0 ? 1.5f : 1.0f, 0);
                float3 eye = threat + new float3(0, 1.5f, 0);
                if (math.distance(threat, cp.Position) < 3f || Map.Visibility(eye, head, Config.Perception.VegetationOpacityPerMeter) <= 0.05f)
                    return p;
            }
            return best >= 0 && bs > 0.5f ? best : -1;
        }
    }

    public static class SquadSlots
    {
        /// <summary>Slot of a member around the squad anchor: a loose line facing the enemy with depth staggering.</summary>
        public static float3 SlotPosition(in SquadState sq, int slot, float spacing)
        {
            float2 f = math.lengthsq(sq.Facing) > 0.01f ? sq.Facing : new float2(1, 0);
            float2 right = new float2(f.y, -f.x);
            float lateral = (slot - 4.5f) * spacing;
            float depth = ((slot & 1) == 0 ? 0f : -6f) + (slot == 0 ? -4f : 0f);
            float2 p = sq.Anchor.xz + right * lateral + f * depth;
            return new float3(p.x, sq.Anchor.y, p.y);
        }
    }
}
