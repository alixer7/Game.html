using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Attrition.Simulation
{
    /// <summary>
    /// Low-level execution layer run every simulation tick for every living AI soldier (same rate for everyone, so
    /// movement, firing cadence and action timers are identical whatever the LOD tier): path / flow following with
    /// inertia and wall sliding, traversals (vault, climb, ladders, stairs), stances, aiming with human error,
    /// trigger discipline, reloads, first aid and interactions.
    /// </summary>
    [BurstCompile]
    public struct ActionJob : IJobParallelFor
    {
        public SimConfig Config;
        public float Time;
        public float Dt;

        [ReadOnly] public NativeArray<SoldierIdentity> Identity;
        [ReadOnly] public NativeArray<SoldierSnapshot> Snapshot;
        [ReadOnly] public NativeArray<WeaponStats> Weapons;
        [ReadOnly] public NativeArray<Contact> Contacts;
        [ReadOnly] public NativeArray<DroppedWeapon> Drops;
        [ReadOnly] public NativeArray<SupplyCrate> Crates;
        [ReadOnly] public NativeArray<PathPoint> Paths;
        public TacticalMap Map;
        public NavGraph Nav;
        public FlowFieldSet Flow;
        public SpatialGrid Grid;

        public NativeArray<SoldierKinematics> Kin;
        public NativeArray<SoldierHealth> Health;
        [NativeDisableParallelForRestriction] public NativeArray<Wound> Wounds;
        public NativeArray<SoldierStamina> Stamina;
        public NativeArray<SoldierMorale> Morale;
        public NativeArray<SoldierCombat> Combat;
        public NativeArray<SoldierBrain> Brain;
        public NativeArray<SoldierNav> NavState;
        [NativeDisableParallelForRestriction] public NativeArray<ShotRequest> ShotRequests;
        public NativeArray<InteractionRequest> Interactions;

        public void Execute(int i)
        {
            var h = Health[i];
            var k = Kin[i];
            if (h.Alive == 0)
            {
                k.Velocity = float3.zero; k.Speed = 0f; k.Mode = MoveMode.Idle;
                Kin[i] = k;
                return;
            }
            var id = Identity[i];
            var c = Combat[i];
            var b = Brain[i];
            var nav = NavState[i];
            var st = Stamina[i];
            var w = Weapons[c.WeaponId];
            Interactions[i] = default;

            if (h.State == HealthState.Incapacitated)
            {
                if (c.Action == ActionState.TreatingOther) Interactions[i] = new InteractionRequest { Type = InteractionType.BuddyAidCancel, Target = c.ActionTarget };
                c.Action = ActionState.None; c.Ads = 0f; c.TriggerHeld = 0;
                k.Velocity = float3.zero; k.Speed = 0f; k.Mode = MoveMode.Idle;
                k.Stance = Stance.Prone; k.TargetStance = Stance.Prone; k.StanceBlend = 1f; k.Traversal = TraversalType.None;
                k.NoiseRadius = 0f;
                Kin[i] = k; Combat[i] = c;
                return;
            }

            UpdateAction(i, ref c, ref h, ref k, w);

            if (id.IsPlayer != 0)
            {
                Kin[i] = k; Combat[i] = c; Health[i] = h;
                return;
            }

            if (k.Traversal != TraversalType.None)
            {
                AdvanceTraversal(ref k, ref c);
            }
            else
            {
                Move(i, ref k, ref b, ref nav, ref st, ref c, h, w);
            }
            UpdateStance(ref k, ref c, b, h);
            AimAndFire(i, ref k, ref b, ref c, h, w, id);
            StartActions(i, ref c, ref b, ref k, h, w);
            bool wantAds = (b.Intent == Intent.Engage || b.Intent == Intent.Suppress) && k.Speed < 2.2f && c.Action == ActionState.None;
            WeaponRules.Update(ref c, w, wantAds, Dt);

            Kin[i] = k; Combat[i] = c; Brain[i] = b; NavState[i] = nav; Stamina[i] = st; Health[i] = h;
        }

        // -------------------------------------------------------------------------------- actions
        void UpdateAction(int i, ref SoldierCombat c, ref SoldierHealth h, ref SoldierKinematics k, in WeaponStats w)
        {
            if (c.Action == ActionState.None) return;
            c.ActionTimer += Dt;
            if (c.ActionTimer < c.ActionDuration)
            {
                if (c.Action == ActionState.TreatingOther)
                {
                    int p = c.ActionTarget;
                    if (p < 0 || Snapshot[p].Alive == 0 || math.distance(Snapshot[p].Position, k.Position) > 2.2f)
                    {
                        Interactions[i] = new InteractionRequest { Type = InteractionType.BuddyAidCancel, Target = p };
                        c.Action = ActionState.None;
                    }
                }
                return;
            }
            switch (c.Action)
            {
                case ActionState.Reloading:
                    bool done = WeaponRules.CompleteReloadStep(ref c, w);
                    if (!done && w.ReloadPerShell != 0) { c.ActionTimer = 0f; c.ActionDuration = w.ReloadTimeTactical; return; }
                    c.ReadyTime = Time + 0.1f;
                    break;
                case ActionState.Bandaging:
                case ActionState.Tourniquet:
                case ActionState.Morphine:
                    MedicalModel.ApplySelfAid(ref h, Wounds, i, c.Action);
                    break;
                case ActionState.TreatingOther:
                    Interactions[i] = new InteractionRequest { Type = InteractionType.BuddyAidComplete, Target = c.ActionTarget };
                    break;
                case ActionState.UsingCrate:
                    Interactions[i] = new InteractionRequest { Type = InteractionType.UseCrate, Target = c.ActionTarget };
                    break;
                case ActionState.PickingUp:
                    Interactions[i] = new InteractionRequest { Type = InteractionType.Pickup, Target = c.ActionTarget };
                    break;
            }
            c.Action = ActionState.None;
            c.ActionTimer = 0f;
        }

        void StartActions(int i, ref SoldierCombat c, ref SoldierBrain b, ref SoldierKinematics k, in SoldierHealth h, in WeaponStats w)
        {
            if (c.Action != ActionState.None || k.Traversal != TraversalType.None) return;
            var mc = Config.Medical;
            bool reloadWanted = c.Mag == 0 || (b.Intent == Intent.Reload);
            if (reloadWanted && WeaponRules.CanReload(c, w))
            {
                c.Action = ActionState.Reloading; c.ActionTimer = 0f;
                c.ActionDuration = WeaponRules.ReloadDuration(c, w, h.ArmFunction);
                return;
            }
            if (k.Speed > 0.6f) return;
            switch (b.Intent)
            {
                case Intent.SelfAid:
                {
                    MedicalModel.WorstWound(Wounds, i, out bool tq);
                    float slow = 1f + (1f - h.ArmFunction);
                    if (tq && h.Tourniquets > 0) Begin(ref c, ActionState.Tourniquet, mc.TourniquetTime * slow, -1);
                    else if (h.Bandages > 0 && MedicalModel.UntreatedBleed(Wounds, i) > 0.6f) Begin(ref c, ActionState.Bandaging, mc.BandageTime * slow, -1);
                    else if (h.Morphine > 0 && h.Pain > 0.8f && h.MorphineLevel < 0.2f) Begin(ref c, ActionState.Morphine, mc.MorphineTime, -1);
                    else b.WakeRequested = 1;
                    break;
                }
                case Intent.BuddyAid:
                    if (b.InteractId >= 0 && math.distance(Snapshot[b.InteractId].Position, k.Position) < 1.7f)
                    {
                        float mul = Identity[i].Role == SquadRole.Medic ? mc.MedicSpeedMul : 1f;
                        Begin(ref c, ActionState.TreatingOther, mc.BuddyAidTime / mul, b.InteractId);
                        Interactions[i] = new InteractionRequest { Type = InteractionType.BuddyAidStart, Target = b.InteractId };
                    }
                    break;
                case Intent.Scavenge:
                    if (b.InteractId >= 0 && Drops[b.InteractId].Active != 0 && math.distance(Drops[b.InteractId].Position.xz, k.Position.xz) < 1.6f)
                        Begin(ref c, ActionState.PickingUp, 1.3f, b.InteractId);
                    break;
                case Intent.Resupply:
                    if (b.InteractId >= 0 && math.distance(Crates[b.InteractId].Position.xz, k.Position.xz) < 2.6f)
                        Begin(ref c, ActionState.UsingCrate, 4f, b.InteractId);
                    break;
            }
        }

        static void Begin(ref SoldierCombat c, ActionState a, float duration, int target)
        {
            c.Action = a; c.ActionTimer = 0f; c.ActionDuration = duration; c.ActionTarget = target;
        }

        // -------------------------------------------------------------------------------- movement
        void Move(int i, ref SoldierKinematics k, ref SoldierBrain b, ref SoldierNav nav, ref SoldierStamina st, ref SoldierCombat c,
            in SoldierHealth h, in WeaponStats w)
        {
            var mv = Config.Movement;
            bool stationaryAction = c.Action != ActionState.None && c.Action != ActionState.Reloading;
            float3 target = k.Position;
            bool moving = b.HasMoveGoal != 0 && !stationaryAction;

            if (moving)
            {
                if (nav.Mode == 1)
                {
                    int region = Nav.RegionAt(k.Position, k.Level);
                    if (region < 0) region = Nav.RegionNear(k.Position, k.Level);
                    if (Flow.Next(Nav, nav.FlowField, region, out NavEdge edge))
                    {
                        if (edge.Link != TraversalType.Walk && math.distance(k.Position.xz, edge.From.xz) < 0.9f)
                        {
                            int ts = TryStartTraversal(ref k, ref st, ref c, edge.ToPos, Nav.Regions[edge.To].Level, edge.Link, h);
                            if (ts > 0) return;
                            moving = false;
                            if (ts == 0) { b.ProgressTime = Time; b.ProgressPos = k.Position; } // catching breath, not stuck
                        }
                        target = edge.From;
                        // look one region ahead to smooth the path around crossing points
                        if (edge.Link == TraversalType.Walk && math.distance(k.Position.xz, edge.From.xz) < 1.6f)
                        {
                            if (Nav.Regions[edge.To].Level != k.Level) k.Level = Nav.Regions[edge.To].Level;
                            if (Flow.Next(Nav, nav.FlowField, edge.To, out NavEdge ahead) && ahead.Link == TraversalType.Walk) target = ahead.From;
                        }
                    }
                    else
                    {
                        if (math.distance(k.Position.xz, nav.FinalGoal.xz) < 2.5f) { Arrive(ref b, ref nav); moving = false; }
                        else
                        {
                            nav.Mode = 2; nav.PathRequested = 1; nav.PathLength = 0; nav.PathIndex = 0;
                            nav.PathGoal = nav.FinalGoal; nav.PathGoalLevel = b.MoveGoalLevel;
                            moving = false;
                        }
                    }
                }
                else if (nav.Mode == 2)
                {
                    if (nav.PathFailed != 0) { Arrive(ref b, ref nav); b.WakeRequested = 1; moving = false; }
                    else if (nav.PathRequested != 0 || nav.PathLength == 0) moving = false; // waiting for the path job
                    else
                    {
                        int pi = i * BattleWorld.MaxPathPoints + nav.PathIndex;
                        var p = Paths[pi];
                        if (p.Link != TraversalType.Walk)
                        {
                            nav.PathIndex++;
                            int ts = TryStartTraversal(ref k, ref st, ref c, p.Position, p.Level, p.Link, h);
                            if (ts > 0) return;
                            nav.PathIndex--; moving = false;
                            if (ts == 0) { b.ProgressTime = Time; b.ProgressPos = k.Position; }
                        }
                        else
                        {
                            target = p.Position;
                            bool last = nav.PathIndex == nav.PathLength - 1;
                            if (math.distance(k.Position.xz, p.Position.xz) < (last ? 0.6f : 1.0f))
                            {
                                if (p.Level != k.Level && math.abs(Map.SampleSurface(k.Position, p.Level) - k.Position.y) < 0.7f) k.Level = p.Level;
                                nav.PathIndex++;
                                if (nav.PathIndex >= nav.PathLength)
                                {
                                    if (math.distance(k.Position.xz, nav.FinalGoal.xz) < 3f) { Arrive(ref b, ref nav); moving = false; }
                                    else { nav.PathRequested = 1; nav.PathLength = 0; nav.PathIndex = 0; nav.PathGoal = nav.FinalGoal; moving = false; }
                                }
                                else target = Paths[pi + 1].Link == TraversalType.Walk ? Paths[pi + 1].Position : p.Position;
                            }
                        }
                    }
                }
                else moving = false;
            }

            // ---- desired speed
            MoveMode mode = moving ? b.DesiredMode : MoveMode.Idle;
            if (mode == MoveMode.Sprint && !StaminaModel.CanSprint(st, h, Config.Stamina)) mode = MoveMode.Run;
            // hysteresis: an exhausted soldier walks until he has recovered a little before jogging again
            if (mode == MoveMode.Run && (st.Current < 4f || (k.Mode != MoveMode.Run && st.Current < 14f))) mode = MoveMode.Walk;
            if (c.Action == ActionState.Reloading && mode == MoveMode.Sprint) mode = MoveMode.Run;
            if (h.Mobility < 0.3f && (mode == MoveMode.Run || mode == MoveMode.Sprint)) mode = MoveMode.Walk;
            bool water = (Map.FlagsAt(k.Position) & CellFlags.Water) != 0;
            if (moving && b.DesiredStance == Stance.Crouched && mode == MoveMode.Walk) mode = MoveMode.CrouchWalk;
            if (moving && b.DesiredStance == Stance.Prone && math.distance(k.Position.xz, b.MoveGoal.xz) < 5f && !water) mode = MoveMode.Crawl;
            if (moving && k.Stance == Stance.Prone && mode != MoveMode.Crawl && k.StanceBlend >= 1f && k.TargetStance == Stance.Prone)
            {
                // must stand up first
                k.TargetStance = Stance.Crouched; k.StanceBlend = 0f;
            }

            float speed = 0f;
            switch (mode)
            {
                case MoveMode.Walk: speed = Config.Movement.WalkSpeed; break;
                case MoveMode.Run: speed = Config.Movement.RunSpeed; break;
                case MoveMode.Sprint: speed = Config.Movement.SprintSpeed; break;
                case MoveMode.CrouchWalk: speed = Config.Movement.CrouchSpeed; break;
                case MoveMode.Crawl: speed = Config.Movement.CrawlSpeed; break;
            }
            ushort flags = Map.FlagsAt(k.Position);
            float terrain = water ? mv.WaterSpeedMul : ((flags & CellFlags.Rough) != 0 ? mv.RoughSpeedMul : 1f);
            speed *= w.MoveSpeedMul * h.Mobility * StaminaModel.SpeedFactor(st, Config.Stamina) * terrain;
            if (c.Ads > 0.5f) speed = math.min(speed, Config.Movement.WalkSpeed * 0.8f);
            if (c.Action == ActionState.Reloading) speed *= 0.75f;
            if (k.StanceBlend < 1f) speed *= 0.5f;

            // regions can be non-convex: route around walls on the fine grid when the straight line is blocked
            if (moving && !LocalSteering.LineWalkable(Map, k.Position, target, k.Level))
                target = LocalSteering.NextStep(Map, k.Position, target, k.Level);
            float2 dir = float2.zero;
            float2 toT = target.xz - k.Position.xz;
            float dist = math.length(toT);
            if (moving && dist > 0.05f) dir = toT / dist;
            // separation from nearby soldiers (snapshot positions, so the result does not depend on job order)
            float2 sep = float2.zero;
            if (moving)
            {
                float r = Config.Movement.SeparationRadius;
                int cell = Grid.CellIndex(k.Position);
                int cx = cell % Grid.Width, cz = cell / Grid.Width;
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = cx + dx, nz = cz + dz;
                        if (nx < 0 || nz < 0 || nx >= Grid.Width || nz >= Grid.Depth) continue;
                        int gc = nz * Grid.Width + nx;
                        for (int it = Grid.Start(gc); it < Grid.End(gc); it++)
                        {
                            int j = Grid.Items[it];
                            if (j == i) continue;
                            float2 off = k.Position.xz - Snapshot[j].Position.xz;
                            float d = math.length(off);
                            if (d < r && d > 0.001f) sep += off / d * (1f - d / r);
                        }
                    }
            }
            float2 desiredVel = dir * math.min(speed, dist / math.max(Dt, 1e-3f)) + sep * 1.2f;
            float2 vel = k.Velocity.xz;
            float accel = math.lengthsq(desiredVel) > math.lengthsq(vel) ? mv.Acceleration : mv.Deceleration;
            float2 dv = desiredVel - vel;
            float dvLen = math.length(dv);
            if (dvLen > accel * Dt) dv = dv / dvLen * accel * Dt;
            vel += dv;

            // ---- integrate with wall sliding on the 1 m walkability grid
            float3 pos = k.Position;
            float3 next = pos + new float3(vel.x, 0, vel.y) * Dt;
            if (!CanMove(pos, next, k.Level))
            {
                float3 nx = new float3(next.x, pos.y, pos.z), nz = new float3(pos.x, pos.y, next.z);
                if (CanMove(pos, nx, k.Level)) { next = nx; vel.y = 0; }
                else if (CanMove(pos, nz, k.Level)) { next = nz; vel.x = 0; }
                else { next = pos; vel = float2.zero; }
            }
            // keep a small clearance from cell faces so soldiers never sit exactly on a wall boundary
            next = KeepClearOfWalls(next, k.Level);
            next.y = Map.SampleSurface(next, k.Level);
            k.Position = next;
            k.Velocity = new float3(vel.x, 0, vel.y);
            k.Speed = math.length(vel);
            if (k.Speed > 0.4f)
            {
                float yawTarget = MathX.DirToYaw(vel / k.Speed);
                k.Yaw = MathX.RotateTowards(k.Yaw, yawTarget, math.radians(mv.TurnRateDeg) * Dt);
                k.LastMoveTime = Time;
            }
            k.Mode = k.Speed < 0.15f ? MoveMode.Idle : mode;
            if (k.Mode == MoveMode.Sprint) c.ReadyTime = math.max(c.ReadyTime, Time + w.SprintToFireTime);
            k.NoiseRadius = NoiseFor(k.Mode) * (water || (flags & CellFlags.Rough) != 0 ? 1.5f : 1f);

            // ---- stuck detection (replan, then give up so the decision layer picks something else)
            if (b.HasMoveGoal != 0 && !stationaryAction)
            {
                if (Time - b.ProgressTime > Config.Ai.StuckReplanTime)
                {
                    bool noProgress = math.distance(b.ProgressPos.xz, k.Position.xz) < 1f && nav.PathRequested == 0;
                    b.ProgressPos = k.Position; b.ProgressTime = Time;
                    if (noProgress)
                    {
                        b.StuckTimer += 1f;
                        if (b.StuckTimer >= 3f) { Arrive(ref b, ref nav); b.WakeRequested = 1; b.StuckTimer = 0f; }
                        else { nav.Mode = 2; nav.PathRequested = 1; nav.PathLength = 0; nav.PathIndex = 0; nav.PathGoal = nav.FinalGoal; nav.PathGoalLevel = b.MoveGoalLevel; }
                    }
                    else b.StuckTimer = 0f;
                }
            }
            else { b.ProgressPos = k.Position; b.ProgressTime = Time; }
        }

        float3 KeepClearOfWalls(float3 p, byte level)
        {
            const float margin = 0.18f;
            int cx = (int)math.floor(p.x), cz = (int)math.floor(p.z);
            float fx = p.x - cx, fz = p.z - cz;
            if (fx < margin && !Map.IsWalkable(cx - 1, cz, level)) p.x = cx + margin;
            else if (fx > 1f - margin && !Map.IsWalkable(cx + 1, cz, level)) p.x = cx + 1f - margin;
            if (fz < margin && !Map.IsWalkable(cx, cz - 1, level)) p.z = cz + margin;
            else if (fz > 1f - margin && !Map.IsWalkable(cx, cz + 1, level)) p.z = cz + 1f - margin;
            return p;
        }

        static float NoiseFor(MoveMode m)
        {
            switch (m)
            {
                case MoveMode.Sprint: return 32f;
                case MoveMode.Run: return 18f;
                case MoveMode.Walk: return 8f;
                case MoveMode.CrouchWalk: return 4f;
                case MoveMode.Crawl: return 3f;
                default: return 0f;
            }
        }

        bool CanMove(float3 from, float3 to, byte level)
        {
            int a = Map.IndexOf(from), bIdx = Map.IndexOf(to);
            if (bIdx < 0) return false;
            if (a == bIdx) return true;
            if (a < 0) return Map.IsWalkable(bIdx, level);
            return Map.CanStep(a, bIdx, level);
        }

        static void Arrive(ref SoldierBrain b, ref SoldierNav nav)
        {
            b.HasMoveGoal = 0;
            nav.Mode = 0;
            nav.PathRequested = 0;
            nav.PathLength = 0;
            if (b.DesiredCoverId >= 0) { b.CoverId = b.DesiredCoverId; }
        }

        /// <summary>1 = started, 0 = must rest first (not stuck), -1 = impossible (injuries) or not a traversal.</summary>
        int TryStartTraversal(ref SoldierKinematics k, ref SoldierStamina st, ref SoldierCombat c, float3 to, byte toLevel, TraversalType t, in SoldierHealth h)
        {
            var sc = Config.Stamina; var mv = Config.Movement;
            float cost = 0f, duration = 0f;
            switch (t)
            {
                case TraversalType.Vault: cost = sc.CostVault; duration = mv.VaultDuration; break;
                case TraversalType.Climb: cost = sc.CostClimb; duration = mv.ClimbDuration; break;
                case TraversalType.Ladder: cost = sc.CostLadder; duration = mv.LadderDuration; break;
                case TraversalType.Stairs: cost = 3f; duration = mv.StairsDuration; break;
                case TraversalType.Drop: cost = 2f; duration = mv.DropDuration; break;
                default: k.Level = toLevel; return -1;
            }
            if (h.Mobility < 0.25f) return -1;
            if (!StaminaModel.CanAfford(st, cost)) return 0; // rest first
            StaminaModel.SpendOnce(ref st, cost, sc);
            float slow = (1f + (1f - h.Mobility) * 1.2f) * (st.Current < sc.ExhaustedThreshold ? 1.3f : 1f);
            k.Traversal = t;
            k.TraversalT = 0f;
            k.TraversalDuration = duration * slow;
            k.TraversalFrom = k.Position;
            k.TraversalTo = to;
            k.TraversalToLevel = toLevel;
            k.Velocity = float3.zero;
            k.Speed = 0f;
            k.Mode = MoveMode.Traversal;
            k.TargetStance = Stance.Standing; k.Stance = Stance.Standing; k.StanceBlend = 1f;
            k.Yaw = MathX.DirToYaw(math.normalizesafe(to.xz - k.Position.xz, MathX.YawToDir(k.Yaw)));
            c.Ads = 0f;
            if (c.Action == ActionState.Reloading) { c.Action = ActionState.None; c.ActionTimer = 0f; }
            return 1;
        }

        void AdvanceTraversal(ref SoldierKinematics k, ref SoldierCombat c)
        {
            k.TraversalT += Dt / math.max(k.TraversalDuration, 0.05f);
            float t = math.saturate(k.TraversalT);
            float3 a = k.TraversalFrom, b = k.TraversalTo;
            float3 p;
            switch (k.Traversal)
            {
                case TraversalType.Vault:
                    p = math.lerp(a, b, t); p.y += math.sin(t * MathX.PI) * 0.7f; break;
                case TraversalType.Climb:
                case TraversalType.Ladder:
                    p = new float3(math.lerp(a.x, b.x, math.smoothstep(0.55f, 1f, t)), math.lerp(a.y, b.y, math.smoothstep(0f, 0.8f, t)), math.lerp(a.z, b.z, math.smoothstep(0.55f, 1f, t)));
                    break;
                case TraversalType.Drop:
                    p = new float3(math.lerp(a.x, b.x, math.smoothstep(0f, 0.5f, t)), math.lerp(a.y, b.y, t * t), math.lerp(a.z, b.z, math.smoothstep(0f, 0.5f, t)));
                    break;
                default:
                    p = math.lerp(a, b, t); break;
            }
            k.Position = p;
            k.NoiseRadius = 10f;
            if (k.TraversalT >= 1f)
            {
                k.Position = b;
                k.Level = k.TraversalToLevel;
                k.Traversal = TraversalType.None;
                k.Mode = MoveMode.Idle;
                c.ReadyTime = math.max(c.ReadyTime, Time + 0.35f);
            }
        }

        void UpdateStance(ref SoldierKinematics k, ref SoldierCombat c, in SoldierBrain b, in SoldierHealth h)
        {
            if (k.Traversal != TraversalType.None) return;
            Stance want = b.DesiredStance;
            switch (k.Mode)
            {
                case MoveMode.Run:
                case MoveMode.Sprint:
                case MoveMode.Walk: want = Stance.Standing; break;
                case MoveMode.CrouchWalk: want = Stance.Crouched; break;
                case MoveMode.Crawl: want = Stance.Prone; break;
            }
            if ((Map.FlagsAt(k.Position) & CellFlags.Water) != 0 && want == Stance.Prone) want = Stance.Crouched;
            if (want != k.TargetStance)
            {
                if (k.StanceBlend >= 1f) k.Stance = k.TargetStance;
                k.TargetStance = want;
                k.StanceBlend = 0f;
                c.ReadyTime = math.max(c.ReadyTime, Time + 0.2f);
            }
            if (k.StanceBlend < 1f)
            {
                float dur = Config.Movement.StanceChangeTime * (k.TargetStance == Stance.Prone || k.Stance == Stance.Prone ? 2.2f : 1f) * (1f + (1f - h.Mobility));
                k.StanceBlend = math.min(1f, k.StanceBlend + Dt / dur);
                if (k.StanceBlend >= 1f) k.Stance = k.TargetStance;
            }
        }

        // -------------------------------------------------------------------------------- aiming & trigger
        void AimAndFire(int i, ref SoldierKinematics k, ref SoldierBrain b, ref SoldierCombat c, in SoldierHealth h, in WeaponStats w, in SoldierIdentity id)
        {
            var skill = id.Skill;
            var morale = Morale[i];
            var st = Stamina[i];
            bool engage = b.Intent == Intent.Engage || b.Intent == Intent.Suppress;
            float3 aimPoint;
            bool hasAim = false;
            float targetRadius = 0.25f;
            if (engage && b.Intent == Intent.Engage && b.TargetId >= 0 && Snapshot[b.TargetId].Alive != 0)
            {
                int slot = ContactMemory.Find(Contacts, i * BattleWorld.MaxContacts, b.TargetId);
                float3 tp = b.TargetPos; float3 tv = float3.zero; float age = 0f;
                if (slot >= 0) { var ct = Contacts[slot]; tp = ct.Position; tv = ct.Velocity; age = math.min(Time - ct.LastSeen, 1.5f); }
                var ts = Snapshot[b.TargetId];
                float3 basePos = tp + tv * age;
                float dist = math.distance(basePos, k.Position);
                float flight = dist / math.max(w.MuzzleVelocity, 1f);
                float lead = 0.35f + 0.6f * skill.Marksmanship;
                aimPoint = basePos + tv * flight * lead;
                aimPoint.y += BodyModel.ChestHeight(ts.Stance);
                // compensate bullet drop for the (mis)estimated range
                float estFlight = flight * (1f + b.RangeEstimateError);
                aimPoint.y += 0.5f * MathX.Gravity * estFlight * estFlight;
                targetRadius = ts.Stance == Stance.Prone ? 0.15f : 0.25f;
                hasAim = true;
            }
            else if (engage && b.Intent == Intent.Suppress)
            {
                aimPoint = b.TargetPos + new float3(0, 0.8f, 0);
                targetRadius = 1.5f;
                hasAim = true;
            }
            else
            {
                float2 look = math.lengthsq(b.LookDir.xz) > 0.01f ? math.normalize(b.LookDir.xz) : MathX.YawToDir(k.Yaw);
                if (k.Speed > 1.5f) look = MathX.YawToDir(k.Yaw);
                aimPoint = k.Position + new float3(look.x, 1.4f, look.y) * 20f;
            }

            Stance stance = BodyModel.EffectiveStance(k, h);
            float3 eye = BodyModel.EyePosition(k, stance);
            float3 to = aimPoint - eye;
            float distXZ = math.max(math.length(to.xz), 0.1f);
            float wantYaw = MathX.DirToYaw(to.xz / distXZ);
            float wantPitch = math.atan2(to.y, distXZ);

            // human aim error: wandering offset, large right after acquiring a target, shrinking as the soldier settles
            float settle = 1f + 2.2f * math.exp(-(Time - b.TargetAcquiredTime) / 0.9f);
            float sd = math.radians(Config.Ai.AimErrorBaseDeg) * (1.45f - skill.Marksmanship) * MoraleModel.AimErrorFactor(morale)
                       * (1f + h.AimImpairment) * settle * (1f + k.Speed / 3f);
            sd += WeaponRules.SwayAmplitude(w, st, h, morale, stance, c.Ads, Config.Stamina);
            float tY = MathX.NextGaussianish(ref b.Rng, sd * 1.6f);
            float tP = MathX.NextGaussianish(ref b.Rng, sd * 1.1f);
            b.AimErrYaw = MathX.Damp(b.AimErrYaw, tY, 5f, Dt);
            b.AimErrPitch = MathX.Damp(b.AimErrPitch, tP, 5f, Dt);

            float turn = math.radians(Config.Ai.AimTurnRateDeg) * (0.7f + 0.6f * skill.Marksmanship) * (c.Ads > 0.5f ? 0.75f : 1f) / math.pow(math.max(w.Mass, 2f) / 3.5f, 0.35f);
            if (!hasAim) turn *= 0.5f;
            k.AimYaw = MathX.RotateTowards(k.AimYaw, wantYaw + b.AimErrYaw, turn * Dt);
            k.AimPitch = MathX.MoveTowards(k.AimPitch, math.clamp(wantPitch + b.AimErrPitch, -1.2f, 1.2f), turn * Dt);
            if (k.Speed < 0.4f) k.Yaw = MathX.RotateTowards(k.Yaw, k.AimYaw, math.radians(Config.Movement.TurnRateDeg) * Dt * 0.5f);

            if (!engage || !hasAim) { c.TriggerHeld = 0; return; }
            if (Time < b.ReactionReadyTime) return;

            // recoil the soldier does not fully compensate
            float comp = 0.3f + 0.5f * skill.RecoilControl;
            float muzzleYaw = k.AimYaw + math.radians(c.RecoilYaw) * (1f - comp);
            float muzzlePitch = k.AimPitch + math.radians(c.RecoilPitch) * (1f - comp);
            float errYaw = math.abs(MathX.AngleDelta(muzzleYaw, wantYaw));
            float errPitch = math.abs(muzzlePitch - wantPitch);
            float tolerance = math.max(targetRadius / distXZ * 2.2f, math.radians(0.4f)) * (b.Intent == Intent.Suppress ? 3f : 1f)
                              * (0.7f + (1f - skill.Discipline) * 0.8f);
            if (errYaw > tolerance * 2f || errPitch > tolerance * 2f) { c.TriggerHeld = 0; return; }

            // burst discipline
            if (b.BurstRemaining <= 0)
            {
                if (Time < b.NextBurstTime) return;
                b.BurstRemaining = BurstLength(w, distXZ, b.Intent == Intent.Suppress, id.Role, ref b.Rng);
            }
            int shots = 0;
            while (shots < BattleWorld.MaxShotsPerTick && c.PendingShots < BattleWorld.MaxShotsPerTick && b.BurstRemaining > 0
                   && WeaponRules.CanFire(c, k, h, Time))
            {
                if (w.FireMode != FireMode.Auto && c.RecoilPitch > w.RecoilVertical * 0.35f) break; // wait for the sights to settle
                WeaponRules.ConsumeShot(ref c, w, Time, skill.RecoilControl, ref b.Rng);
                float3 dir = MathX.YawPitchToDir(muzzleYaw, muzzlePitch);
                float cone = WeaponRules.DispersionCone(w, c.Ads, k.Speed, stance, Config.Movement.RunSpeed);
                dir = WeaponRules.Disperse(dir, cone, ref b.Rng);
                float2 f = MathX.YawToDir(k.AimYaw);
                float3 muzzle = eye + new float3(f.x * 0.45f, -0.12f, f.y * 0.45f);
                ShotRequests[i * BattleWorld.MaxShotsPerTick + c.PendingShots] = new ShotRequest { Origin = muzzle, Direction = dir, WeaponId = w.Id };
                c.PendingShots++;
                b.BurstRemaining--;
                shots++;
                // recompute muzzle after recoil for a second shot in the same tick
                muzzlePitch = k.AimPitch + math.radians(c.RecoilPitch) * (1f - comp);
            }
            c.TriggerHeld = (byte)(shots > 0 ? 1 : 0);
            if (b.BurstRemaining <= 0)
            {
                float pause = math.lerp(Config.Ai.BurstPauseMin, Config.Ai.BurstPauseMax, b.Rng.NextFloat()) * (1f + distXZ / 250f);
                if (b.Intent == Intent.Suppress && id.Role == SquadRole.Gunner) pause *= 0.6f;
                b.NextBurstTime = Time + pause;
            }
            if (c.Mag == 0) b.BurstRemaining = 0;
        }

        static int BurstLength(in WeaponStats w, float dist, bool suppress, SquadRole role, ref Random rng)
        {
            if (w.FireMode != FireMode.Auto) return dist < 40f ? 2 : 1;
            if (suppress) return role == SquadRole.Gunner ? rng.NextInt(6, 14) : rng.NextInt(3, 7);
            if (dist < 25f) return rng.NextInt(4, 9);
            if (dist < 80f) return rng.NextInt(3, 6);
            if (dist < 200f) return rng.NextInt(2, 4);
            return w.Class == WeaponClass.Lmg ? rng.NextInt(3, 7) : 1;
        }
    }
}
