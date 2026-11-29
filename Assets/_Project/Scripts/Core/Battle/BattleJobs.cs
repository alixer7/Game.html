using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Attrition.Simulation
{
    /// <summary>Start of tick: read-only snapshot for parallel jobs + spatial grid rebuild.</summary>
    [BurstCompile]
    public struct PrepareTickJob : IJob
    {
        public BattleWorld W;

        public void Execute()
        {
            for (int i = 0; i < W.SoldierCount; i++)
            {
                var k = W.Kinematics[i];
                var h = W.Health[i];
                W.Snapshot[i] = new SoldierSnapshot
                {
                    Position = k.Position, Velocity = k.Velocity, Alive = h.Alive,
                    Incapacitated = (byte)(h.State == HealthState.Incapacitated ? 1 : 0),
                    Stance = BodyModel.EffectiveStance(k, h), Level = k.Level, Team = W.Identity[i].Team,
                    LastShotTime = W.Combat[i].LastShotTime,
                };
                W.SimTierSnapshot[i] = W.Lod[i].SimTier;
            }
            SpatialGridBuilder.Build(ref W.Grid, W.Kinematics, W.Health, W.GridScratch);
            W.Events.Clear();
        }
    }

    /// <summary>
    /// Player soldier: applies the human's movement / stance / aim (validated against max speed) and requests
    /// (reload, first aid, interactions) using exactly the same rules as AI soldiers.
    /// </summary>
    [BurstCompile]
    public struct PlayerSyncJob : IJob
    {
        public BattleWorld W;
        public float Time;
        public float Dt;

        public void Execute()
        {
            var m = W.Match[0];
            int i = m.PlayerSoldier;
            var input = W.Player[0];
            if (i < 0 || input.Active == 0) return;
            var h = W.Health[i];
            if (h.Alive == 0) return;
            var k = W.Kinematics[i];
            var c = W.Combat[i];
            var st = W.Stamina[i];
            var w = W.Weapons[c.WeaponId];

            if (h.State == HealthState.Incapacitated)
            {
                if (input.RequestHandOver != 0 && W.Config.Battle.AllowHandOverWhenIncapacitated)
                {
                    var b = W.Brain[i]; b.InteractId = -2; W.Brain[i] = b; // marker consumed by MatchRulesJob
                }
                W.Match[0] = m;
                return;
            }

            // movement validation: the controller is authoritative but cannot exceed physical limits
            float maxStep = (W.Config.Movement.SprintSpeed * 1.35f + 2f) * Dt + 0.25f;
            float3 delta = input.Position - k.Position;
            if (input.Traversal == TraversalType.None && math.length(delta.xz) > maxStep * 4f) delta = float3.zero; // reject teleports
            k.Position += delta;
            k.Velocity = input.Velocity;
            k.Speed = math.length(input.Velocity.xz);
            k.Yaw = input.Yaw; k.AimYaw = input.AimYaw; k.AimPitch = input.AimPitch;
            k.Level = input.Level;
            MoveMode mode = input.Mode;
            if (mode == MoveMode.Sprint && !StaminaModel.CanSprint(st, h, W.Config.Stamina)) mode = MoveMode.Run;
            k.Mode = mode;
            if (input.Traversal != TraversalType.None && k.Traversal == TraversalType.None)
            {
                float cost = input.Traversal == TraversalType.Vault ? W.Config.Stamina.CostVault :
                             input.Traversal == TraversalType.Climb ? W.Config.Stamina.CostClimb :
                             input.Traversal == TraversalType.Ladder ? W.Config.Stamina.CostLadder : 2f;
                StaminaModel.SpendOnce(ref st, cost, W.Config.Stamina);
            }
            k.Traversal = input.Traversal;
            if (input.Stance != k.TargetStance) { if (k.StanceBlend >= 1f) k.Stance = k.TargetStance; k.TargetStance = input.Stance; k.StanceBlend = 0f; }
            if (k.StanceBlend < 1f) { k.StanceBlend = math.min(1f, k.StanceBlend + Dt / W.Config.Movement.StanceChangeTime); if (k.StanceBlend >= 1f) k.Stance = k.TargetStance; }
            k.NoiseRadius = mode == MoveMode.Sprint ? 32f : mode == MoveMode.Run ? 18f : mode == MoveMode.Walk ? 8f : mode == MoveMode.CrouchWalk ? 4f : 0f;
            if (mode == MoveMode.Sprint) c.ReadyTime = math.max(c.ReadyTime, Time + w.SprintToFireTime);

            // requests
            if (c.Action == ActionState.None)
            {
                if (input.RequestReload != 0 && WeaponRules.CanReload(c, w))
                {
                    c.Action = ActionState.Reloading; c.ActionTimer = 0f; c.ActionDuration = WeaponRules.ReloadDuration(c, w, h.ArmFunction);
                }
                else if (input.RequestSelfAid != 0)
                {
                    var mc = W.Config.Medical;
                    ActionState a = input.RequestSelfAid == 2 ? ActionState.Tourniquet : input.RequestSelfAid == 3 ? ActionState.Morphine : ActionState.Bandaging;
                    float dur = a == ActionState.Tourniquet ? mc.TourniquetTime : a == ActionState.Morphine ? mc.MorphineTime : mc.BandageTime;
                    bool ok = a == ActionState.Morphine ? h.Morphine > 0 : (a == ActionState.Tourniquet ? h.Tourniquets > 0 : h.Bandages > 0);
                    if (ok) { c.Action = a; c.ActionTimer = 0f; c.ActionDuration = dur * (1f + (1f - h.ArmFunction)); }
                }
                else if (input.RequestInteract != 0) StartPlayerInteraction(i, ref c, k, h);
            }
            WeaponRules.Update(ref c, w, input.WantAds != 0 && k.Mode != MoveMode.Sprint, Dt);
            W.Kinematics[i] = k; W.Combat[i] = c; W.Stamina[i] = st;
            W.Match[0] = m;
            input.RequestReload = 0; input.RequestSelfAid = 0; input.RequestInteract = 0; input.RequestHandOver = 0;
            W.Player[0] = input;
        }

        void StartPlayerInteraction(int i, ref SoldierCombat c, in SoldierKinematics k, in SoldierHealth h)
        {
            var mc = W.Config.Medical;
            var team = W.Identity[i].Team;
            // 1) downed teammate within reach
            for (int j = 0; j < W.SoldierCount; j++)
            {
                if (j == i || W.Identity[j].Team != team) continue;
                var hj = W.Health[j];
                if (hj.Alive == 0 || hj.State != HealthState.Incapacitated || hj.Stabilised != 0) continue;
                if (math.distance(W.Kinematics[j].Position, k.Position) > 1.8f) continue;
                if (h.Bandages == 0 && h.Tourniquets == 0) break;
                c.Action = ActionState.TreatingOther; c.ActionTimer = 0f; c.ActionDuration = mc.BuddyAidTime; c.ActionTarget = j;
                hj.TreatedBy = i; W.Health[j] = hj;
                return;
            }
            // 2) team crate
            for (int cr = 0; cr < W.Crates.Length; cr++)
            {
                var crate = W.Crates[cr];
                if (crate.Team != team || math.distance(crate.Position.xz, k.Position.xz) > 2.6f || crate.Supply < 5f) continue;
                c.Action = ActionState.UsingCrate; c.ActionTimer = 0f; c.ActionDuration = 4f; c.ActionTarget = cr;
                return;
            }
            // 3) dropped weapon
            int best = -1; float bestD = 1.8f;
            for (int d = 0; d < W.Drops.Length; d++)
            {
                var dw = W.Drops[d];
                if (dw.Active == 0) continue;
                float dist = math.distance(dw.Position.xz, k.Position.xz);
                if (dist < bestD) { bestD = dist; best = d; }
            }
            if (best >= 0) { c.Action = ActionState.PickingUp; c.ActionTimer = 0f; c.ActionDuration = 1.1f; c.ActionTarget = best; }
        }
    }

    /// <summary>
    /// Adaptive Simulation LOD: priority from camera distance, frustum, projected size, optics zoom, importance to the
    /// player and performance pressure, with hysteresis + minimum dwell time. Soldiers fighting each other share the
    /// faster tier ("engagement coupling") so LOD can never favour one side of a firefight.
    /// </summary>
    [BurstCompile]
    public struct LodJob : IJobParallelFor
    {
        public LodConfig Cfg;
        public float Time;
        public ViewContext View;
        public int PlayerSoldier;
        [ReadOnly] public NativeArray<SoldierHealth> Health;
        [ReadOnly] public NativeArray<SoldierKinematics> Kin;
        [ReadOnly] public NativeArray<SoldierBrain> Brain;
        [ReadOnly] public NativeArray<byte> PrevTiers;
        public NativeArray<SoldierLod> Lod;

        public void Execute(int i)
        {
            var lod = Lod[i];
            if (Health[i].Alive == 0) { lod.SimTier = 3; lod.RenderTier = 4; Lod[i] = lod; return; }
            float3 p = Kin[i].Position + new float3(0, 1f, 0);
            float3 cam = View.Valid != 0 ? View.CameraPosition : (PlayerSoldier >= 0 ? Kin[PlayerSoldier].Position : p);
            float3 toS = p - cam;
            float d = math.length(toS);
            bool inFrustum = true;
            if (View.Valid != 0 && d > 2f)
            {
                float3 n = toS / d;
                float cosAngle = math.dot(n, View.CameraForward);
                float halfDiag = math.atan(math.tan(View.HalfFovY) * math.sqrt(1f + View.Aspect * View.Aspect));
                inFrustum = cosAngle > math.cos(math.min(halfDiag + 0.1f, 3.0f));
            }
            float zoom = math.max(View.Zoom, 1f);
            float effective = inFrustum ? d / zoom : d * Cfg.OffscreenDistanceMul;
            // importance: soldiers engaging the player or targeted by the player
            var b = Brain[i];
            if (PlayerSoldier >= 0 && (b.TargetId == PlayerSoldier || Brain[PlayerSoldier].TargetId == i)) effective *= 0.5f;
            effective *= 1f + View.PerfPressure * 0.35f;

            byte tier = Classify(effective, lod.SimTier, Time - lod.TierSince);
            // engagement coupling: share the faster tier with the current target
            if (b.TargetId >= 0 && b.TargetId < PrevTiers.Length) tier = (byte)math.min((int)tier, (int)PrevTiers[b.TargetId] + 0);
            if (tier != lod.SimTier) { lod.SimTier = tier; lod.TierSince = Time; }

            // render tier from projected size in pixels
            float screen = View.ScreenHeight > 0f ? View.ScreenHeight : 1080f;
            float halfFov = View.HalfFovY > 0f ? View.HalfFovY : 0.5f;
            float px = 1.8f / (2f * math.max(d, 0.5f) * math.tan(halfFov)) * screen * zoom;
            lod.ScreenSize = px;
            lod.CameraDistance = d;
            lod.InFrustum = (byte)(inFrustum ? 1 : 0);
            byte rt = px >= 140f ? (byte)0 : px >= 50f ? (byte)1 : px >= 14f ? (byte)2 : px >= 2.5f ? (byte)3 : (byte)4;
            if (!inFrustum && d > 25f) rt = 4;
            // hysteresis on render tier as well (avoid popping at boundaries)
            if (rt > lod.RenderTier && rt != 4 && px > RenderThreshold(lod.RenderTier) * 0.85f) rt = lod.RenderTier;
            lod.RenderTier = rt;
            Lod[i] = lod;
        }

        static float RenderThreshold(byte t) => t == 0 ? 140f : t == 1 ? 50f : t == 2 ? 14f : 2.5f;

        byte Classify(float d, byte current, float dwell)
        {
            byte raw = d < Cfg.Tier0Distance ? (byte)0 : d < Cfg.Tier1Distance ? (byte)1 : d < Cfg.Tier2Distance ? (byte)2 : (byte)3;
            if (raw < current) return raw; // promotions are immediate
            if (raw == current) return current;
            if (dwell < Cfg.MinTierDwell) return current;
            float limit = current == 0 ? Cfg.Tier0Distance : current == 1 ? Cfg.Tier1Distance : Cfg.Tier2Distance;
            return d > limit + Cfg.Hysteresis ? (byte)(current + 1) : current;
        }
    }

    /// <summary>Budgeted path requests (A* over nav regions), oldest requests first, cached flow fields elsewhere.</summary>
    [BurstCompile]
    public struct PathJob : IJob
    {
        public BattleWorld W;
        public float Time;

        public void Execute()
        {
            int budget = W.Config.Ai.PathRequestsPerTick;
            int n = W.SoldierCount;
            int start = W.Match[0].Tick * 37 % n; // rotate the scan start so nobody starves
            for (int k = 0; k < n && budget > 0; k++)
            {
                int i = (start + k) % n;
                var nav = W.NavState[i];
                if (nav.PathRequested == 0) continue;
                if (W.Health[i].Alive == 0) { nav.PathRequested = 0; W.NavState[i] = nav; continue; }
                budget--;
                var kin = W.Kinematics[i];
                int count = RegionPathfinder.FindPath(W.Nav, ref W.PathScratch, kin.Position, kin.Level, nav.PathGoal, nav.PathGoalLevel,
                    W.Config.Ai.PathNodeBudget, W.Paths, i * BattleWorld.MaxPathPoints, BattleWorld.MaxPathPoints, out byte partial);
                nav.PathRequested = 0;
                nav.LastRequestTime = Time;
                if (count == 0) { nav.PathFailed = 1; nav.PathLength = 0; }
                else { nav.PathFailed = 0; nav.PathLength = count; nav.PathIndex = 0; }
                W.NavState[i] = nav;
            }
        }
    }

    /// <summary>Resolves cover claims (two soldiers never share a cover point) deterministically.</summary>
    [BurstCompile]
    public struct CoverClaimJob : IJob
    {
        public BattleWorld W;

        public void Execute()
        {
            int first = (W.Match[0].Tick & 1) * (W.SoldierCount / 2); // alternate team priority each tick
            for (int k0 = 0; k0 < W.SoldierCount; k0++)
            {
                int i = (first + k0) % W.SoldierCount;
                var b = W.Brain[i];
                bool alive = W.Health[i].Alive != 0 && W.Health[i].State != HealthState.Incapacitated;
                if (!alive)
                {
                    if (b.CoverId >= 0 && W.Cover.Owner[b.CoverId] == i) W.Cover.Owner[b.CoverId] = -1;
                    if (b.DesiredCoverId >= 0 && W.Cover.Owner[b.DesiredCoverId] == i) W.Cover.Owner[b.DesiredCoverId] = -1;
                    b.CoverId = -1; b.DesiredCoverId = -1;
                    W.Brain[i] = b;
                    continue;
                }
                if (b.DesiredCoverId >= 0 && b.DesiredCoverId != b.CoverId)
                {
                    int owner = W.Cover.Owner[b.DesiredCoverId];
                    if (owner >= 0 && owner != i) { b.DesiredCoverId = -1; b.WakeRequested = 1; }
                    else
                    {
                        if (b.CoverId >= 0 && W.Cover.Owner[b.CoverId] == i) W.Cover.Owner[b.CoverId] = -1;
                        W.Cover.Owner[b.DesiredCoverId] = i;
                        b.CoverId = b.DesiredCoverId;
                    }
                }
                // leaving the cover point releases it
                if (b.CoverId >= 0 && b.HasMoveGoal == 0 && math.distance(W.Cover.Points[b.CoverId].Position, W.Kinematics[i].Position) > 4f)
                {
                    if (W.Cover.Owner[b.CoverId] == i) W.Cover.Owner[b.CoverId] = -1;
                    b.CoverId = -1;
                }
                W.Brain[i] = b;
            }
        }
    }

    /// <summary>Applies shared-resource interactions in soldier order: pickups, crates, buddy aid.</summary>
    [BurstCompile]
    public struct InteractionJob : IJob
    {
        public BattleWorld W;
        public float Time;

        public void Execute()
        {
            int first = (W.Match[0].Tick & 1) * (W.SoldierCount / 2); // alternate team priority each tick
            for (int k0 = 0; k0 < W.SoldierCount; k0++)
            {
                int i = (first + k0) % W.SoldierCount;
                var req = W.Interactions[i];
                if (req.Type == InteractionType.None) continue;
                W.Interactions[i] = default;
                switch (req.Type)
                {
                    case InteractionType.Pickup: Pickup(i, req.Target); break;
                    case InteractionType.UseCrate: UseCrate(i, req.Target); break;
                    case InteractionType.BuddyAidStart:
                    {
                        var p = W.Health[req.Target];
                        if (p.Alive != 0 && (p.TreatedBy < 0 || p.TreatedBy == i)) { p.TreatedBy = i; W.Health[req.Target] = p; }
                        else { var c = W.Combat[i]; c.Action = ActionState.None; W.Combat[i] = c; }
                        W.Events.Add(new SimEvent { Type = SimEventType.TreatmentStarted, A = i, B = req.Target, Position = W.Kinematics[req.Target].Position });
                        break;
                    }
                    case InteractionType.BuddyAidCancel:
                    {
                        if (req.Target < 0) break;
                        var p = W.Health[req.Target];
                        if (p.TreatedBy == i) { p.TreatedBy = -1; W.Health[req.Target] = p; }
                        break;
                    }
                    case InteractionType.BuddyAidComplete:
                    {
                        var p = W.Health[req.Target];
                        var medic = W.Health[i];
                        if (p.Alive != 0) MedicalModel.ApplyBuddyAid(ref p, ref medic, W.Wounds, req.Target, W.Config.Medical);
                        p.TreatedBy = -1;
                        W.Health[req.Target] = p; W.Health[i] = medic;
                        var b = W.Brain[i]; b.WakeRequested = 1; W.Brain[i] = b;
                        W.Events.Add(new SimEvent { Type = SimEventType.TreatmentFinished, A = i, B = req.Target, Position = W.Kinematics[req.Target].Position });
                        break;
                    }
                }
            }
        }

        void Pickup(int i, int dropId)
        {
            if (dropId < 0 || dropId >= W.Drops.Length) return;
            var d = W.Drops[dropId];
            var k = W.Kinematics[i];
            if (d.Active == 0 || math.distance(d.Position.xz, k.Position.xz) > 2.2f) return;
            var c = W.Combat[i];
            var b = W.Brain[i];
            b.WakeRequested = 1;
            if (d.WeaponId == c.WeaponId)
            {
                // same weapon: just strip the ammunition
                var w = W.Weapons[c.WeaponId];
                int take = math.min(d.Mag + d.Reserve, w.MaxReserve - c.Reserve);
                c.Reserve += (short)take;
                int rem = d.Mag + d.Reserve - take;
                d.Mag = 0; d.Reserve = (short)rem;
                if (rem <= 0) { d.Active = 0; W.Events.Add(new SimEvent { Type = SimEventType.WeaponDespawned, A = i, B = dropId, Position = d.Position, Param = d.WeaponId }); }
                W.Drops[dropId] = d;
            }
            else
            {
                // swap: our weapon goes on the ground with its current state and a fresh 60 s timer
                byte oldW = c.WeaponId; short oldMag = c.Mag, oldRes = c.Reserve;
                c.WeaponId = d.WeaponId; c.Mag = d.Mag; c.Reserve = d.Reserve;
                c.Ads = 0f; c.RecoilPitch = 0f; c.RecoilYaw = 0f;
                c.ReadyTime = Time + 0.6f;
                d.WeaponId = oldW; d.Mag = oldMag; d.Reserve = oldRes;
                d.DropTime = Time; d.DespawnTime = Time + W.Config.Battle.DroppedWeaponLifetime;
                d.Generation++; d.PreviousOwner = i; d.ClaimedBy = -1;
                if (oldMag + oldRes <= 0) d.Active = 0;
                W.Drops[dropId] = d;
                var st = W.Stamina[i];
                st.LoadKg = WeaponRules.CarriedLoad(W.Weapons[c.WeaponId], c, W.Config.Stamina);
                W.Stamina[i] = st;
            }
            W.Combat[i] = c; W.Brain[i] = b;
            W.Events.Add(new SimEvent { Type = SimEventType.WeaponPickedUp, A = i, B = dropId, Position = d.Position, Param = c.WeaponId });
        }

        void UseCrate(int i, int crateId)
        {
            if (crateId < 0 || crateId >= W.Crates.Length) return;
            var cr = W.Crates[crateId];
            var k = W.Kinematics[i];
            if (cr.Team != W.Identity[i].Team || math.distance(cr.Position.xz, k.Position.xz) > 3f) return;
            var c = W.Combat[i];
            var w = W.Weapons[c.WeaponId];
            var input = W.Player[0];
            bool player = W.Identity[i].IsPlayer != 0;
            if (player && input.RequestSwapWeaponFromCrate > 0 && cr.Supply >= 30f)
            {
                byte nw = (byte)(input.RequestSwapWeaponFromCrate - 1);
                if (nw < W.Weapons.Length) { c.WeaponId = nw; w = W.Weapons[nw]; c.Mag = 0; c.Reserve = 0; cr.Supply -= 30f; }
                input.RequestSwapWeaponFromCrate = 0; W.Player[0] = input;
            }
            int need = (w.MagazineSize - c.Mag) + (w.MaxReserve - c.Reserve);
            int afford = math.min(need, (int)cr.Supply);
            int toMag = math.min(w.MagazineSize - c.Mag, afford);
            c.Mag += (short)toMag;
            c.Reserve += (short)math.min(w.MaxReserve - c.Reserve, afford - toMag);
            cr.Supply -= afford;
            var h = W.Health[i];
            if (cr.Supply >= 10f && h.Bandages < 2) { h.Bandages = 2; cr.Supply -= 10f; }
            W.Health[i] = h;
            W.Crates[crateId] = cr;
            W.Combat[i] = c;
            var b = W.Brain[i]; b.WakeRequested = 1; W.Brain[i] = b;
            var st = W.Stamina[i]; st.LoadKg = WeaponRules.CarriedLoad(w, c, W.Config.Stamina); W.Stamina[i] = st;
            W.Events.Add(new SimEvent { Type = SimEventType.CrateUsed, A = i, B = crateId, Position = cr.Position, Value = afford });
        }
    }

    /// <summary>Physiology for everyone: bleeding/shock, stamina, psychology (own records only).</summary>
    [BurstCompile]
    public struct PhysiologyJob : IJobParallelFor
    {
        public SimConfig Config;
        public float Time;
        public float Dt;
        [ReadOnly] public NativeArray<SoldierIdentity> Identity;
        [ReadOnly] public NativeArray<SoldierKinematics> Kin;
        [ReadOnly] public NativeArray<SoldierCombat> Combat;
        [ReadOnly] public NativeArray<SoldierBrain> Brain;
        [ReadOnly] public NativeArray<SoldierSnapshot> Snapshot;
        [ReadOnly] public NativeArray<TeamState> Teams;
        public CoverDatabase Cover;
        public SpatialGrid Grid;
        public NativeArray<SoldierHealth> Health;
        [NativeDisableParallelForRestriction] public NativeArray<Wound> Wounds;
        public NativeArray<SoldierStamina> Stamina;
        public NativeArray<SoldierMorale> Morale;

        public void Execute(int i)
        {
            var h = Health[i];
            if (h.Alive == 0) return;
            var c = Combat[i];
            byte selfTreating = (byte)(c.Action == ActionState.Bandaging || c.Action == ActionState.Tourniquet || c.Action == ActionState.Morphine ? 1 : 0);
            MedicalModel.UpdatePhysiology(ref h, Wounds, i, Dt, Time, selfTreating, Config.Medical);
            Health[i] = h;
            if (h.Alive == 0) return;

            var k = Kin[i];
            var id = Identity[i];
            var st = Stamina[i];
            StaminaModel.Update(ref st, k, h, id.Skill.Fitness, Dt, Config.Stamina);
            Stamina[i] = st;

            // allies nearby (grid, snapshot positions)
            int allies = 0;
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
                        if (j == i || Snapshot[j].Team != id.Team || Snapshot[j].Incapacitated != 0) continue;
                        if (math.distancesq(Snapshot[j].Position, k.Position) < 900f) allies++;
                    }
                }
            var mine = Teams[(int)id.Team];
            var other = Teams[1 - (int)id.Team];
            float ratio = (float)math.max(mine.Able, 1) / math.max(other.Able, 1);
            var b = Brain[i];
            bool inCover = b.CoverId >= 0 && math.distancesq(Cover.Points[b.CoverId].Position, k.Position) < 2.5f;
            var m = Morale[i];
            MoraleModel.Update(ref m, h, st, id.Skill, inCover, allies, ratio, Time, Dt, Config.Morale);
            Morale[i] = m;
        }
    }

    /// <summary>
    /// End of tick bookkeeping: death side effects (weapon drop, events, morale shock for nearby allies, player
    /// control transfer), dropped weapon lifetime, team counters, victory and statistics.
    /// </summary>
    [BurstCompile]
    public struct MatchRulesJob : IJob
    {
        public BattleWorld W;
        public float Time;

        public void Execute()
        {
            var m = W.Match[0];
            int bucket = math.min((int)(Time / 10f), W.Timeline.Length - 1);
            for (int i = 0; i < W.SoldierCount; i++)
            {
                var h = W.Health[i];
                if (h.Alive != 0 && h.State == HealthState.Incapacitated && h.IncapNotified == 0)
                {
                    h.IncapNotified = 1;
                    W.Health[i] = h;
                    W.Events.Add(new SimEvent { Type = SimEventType.SoldierIncapacitated, A = i, B = h.LastAttackerId, Position = W.Kinematics[i].Position, Param = (byte)h.LastHitZone });
                }
                else if (h.Alive != 0 && h.State != HealthState.Incapacitated) { h.IncapNotified = 0; W.Health[i] = h; }
                if (h.Alive != 0 || h.DeathProcessed != 0) continue;
                h.DeathProcessed = 1;
                W.Health[i] = h;
                ProcessDeath(i, h, ref m, bucket);
            }

            // treatment ownership must always point to a soldier actually treating (medic may have been hit)
            for (int i = 0; i < W.SoldierCount; i++)
            {
                var h = W.Health[i];
                if (h.TreatedBy < 0) continue;
                int t = h.TreatedBy;
                var tc = W.Combat[t];
                bool valid = W.Health[t].Alive != 0 && W.Health[t].State != HealthState.Incapacitated
                             && tc.Action == ActionState.TreatingOther && tc.ActionTarget == i;
                if (!valid) { h.TreatedBy = -1; W.Health[i] = h; }
            }

            // player hand-over while incapacitated
            if (m.PlayerSoldier >= 0 && W.Brain[m.PlayerSoldier].InteractId == -2)
            {
                var b = W.Brain[m.PlayerSoldier]; b.InteractId = -1; W.Brain[m.PlayerSoldier] = b;
                TransferControl(ref m, m.PlayerSoldier);
            }

            // dropped weapons: 60 s after their owner fell (or after being swapped)
            for (int d = 0; d < W.Drops.Length; d++)
            {
                var dw = W.Drops[d];
                if (dw.Active == 0 || Time < dw.DespawnTime) continue;
                dw.Active = 0;
                W.Drops[d] = dw;
                W.Events.Add(new SimEvent { Type = SimEventType.WeaponDespawned, A = -1, B = d, Position = dw.Position, Param = dw.WeaponId });
            }

            // team counters
            for (int t = 0; t < 2; t++)
            {
                var ts = W.Teams[t];
                ts.Alive = 0; ts.Able = 0; ts.Incapacitated = 0; ts.AvgMorale = 0f;
                W.Teams[t] = ts;
            }
            for (int i = 0; i < W.SoldierCount; i++)
            {
                var h = W.Health[i];
                if (h.Alive == 0) continue;
                int t = (int)W.Identity[i].Team;
                var ts = W.Teams[t];
                ts.Alive++;
                if (h.State == HealthState.Incapacitated) ts.Incapacitated++; else { ts.Able++; ts.AvgMorale += W.Morale[i].Morale; }
                W.Teams[t] = ts;
            }
            for (int t = 0; t < 2; t++)
            {
                var ts = W.Teams[t];
                if (ts.Able > 0) ts.AvgMorale /= ts.Able;
                W.Teams[t] = ts;
            }
            if (m.Ended == 0)
            {
                bool blueDead = W.Teams[0].Alive == 0, redDead = W.Teams[1].Alive == 0;
                if (blueDead || redDead)
                {
                    m.Ended = 1;
                    m.EndTime = Time;
                    m.Winner = blueDead ? TeamId.Red : TeamId.Blue;
                    W.Events.Add(new SimEvent { Type = SimEventType.MatchEnded, A = (int)m.Winner, Value = Time });
                }
            }
            m.Time = Time;
            m.Tick++;
            W.Match[0] = m;
        }

        void ProcessDeath(int i, in SoldierHealth h, ref MatchState m, int bucket)
        {
            var k = W.Kinematics[i];
            var c = W.Combat[i];
            var id = W.Identity[i];
            m.TotalDeaths++;
            if (m.FirstDeathTime <= 0f) m.FirstDeathTime = Time;
            var tb = W.Timeline[bucket];
            if (id.Team == TeamId.Blue) tb.BlueDeaths++; else tb.RedDeaths++;
            W.Timeline[bucket] = tb;
            if (h.LastAttackerId >= 0)
            {
                int at = (int)W.Identity[h.LastAttackerId].Team;
                var ts = W.Teams[at]; ts.Kills++; W.Teams[at] = ts;
            }
            W.Events.Add(new SimEvent { Type = SimEventType.SoldierDied, A = i, B = h.LastAttackerId, Position = k.Position, Direction = new float3(MathX.YawToDir(k.AimYaw).x, 0, MathX.YawToDir(k.AimYaw).y), Param = (byte)h.LastHitZone, Param2 = c.WeaponId });

            // the weapon falls with its exact state
            if (c.Mag + c.Reserve > 0)
            {
                int slot = -1; float oldest = float.MaxValue; int oldestSlot = 0;
                for (int d = 0; d < W.Drops.Length; d++)
                {
                    var dw = W.Drops[d];
                    if (dw.Active == 0) { slot = d; break; }
                    if (dw.DropTime < oldest) { oldest = dw.DropTime; oldestSlot = d; }
                }
                if (slot < 0) slot = oldestSlot;
                var drop = W.Drops[slot];
                drop.Active = 1; drop.WeaponId = c.WeaponId; drop.Mag = c.Mag; drop.Reserve = c.Reserve;
                drop.Position = k.Position + new float3(MathX.YawToDir(k.AimYaw).x * 0.6f, 0.05f, MathX.YawToDir(k.AimYaw).y * 0.6f);
                drop.Position.y = W.Map.SampleSurface(drop.Position, k.Level) + 0.05f;
                drop.DropTime = Time; drop.DespawnTime = Time + W.Config.Battle.DroppedWeaponLifetime;
                drop.ClaimedBy = -1; drop.Generation++; drop.PreviousOwner = i;
                W.Drops[slot] = drop;
                W.Events.Add(new SimEvent { Type = SimEventType.WeaponDropped, A = i, B = slot, Position = drop.Position, Param = drop.WeaponId });
                c.Mag = 0; c.Reserve = 0;
                W.Combat[i] = c;
            }
            // anyone treating this soldier stops; this soldier stops treating others
            if (c.Action == ActionState.TreatingOther && c.ActionTarget >= 0)
            {
                var p = W.Health[c.ActionTarget];
                if (p.TreatedBy == i) { p.TreatedBy = -1; W.Health[c.ActionTarget] = p; }
            }
            // morale shock for nearby allies
            float r = W.Config.Morale.AllyDeathRadius;
            W.Grid.CellRange(k.Position.xz, r, out int x0, out int z0, out int x1, out int z1);
            for (int cz = z0; cz <= z1; cz++)
                for (int cx = x0; cx <= x1; cx++)
                {
                    int cell = cz * W.Grid.Width + cx;
                    for (int it = W.Grid.Start(cell); it < W.Grid.End(cell); it++)
                    {
                        int j = W.Grid.Items[it];
                        if (j == i || W.Identity[j].Team != id.Team || W.Health[j].Alive == 0) continue;
                        float d = math.distance(W.Kinematics[j].Position, k.Position);
                        if (d > r) continue;
                        var mo = W.Morale[j];
                        MoraleModel.OnAllyDied(ref mo, d, W.Identity[j].Skill, W.Config.Morale);
                        W.Morale[j] = mo;
                    }
                }
            if (m.PlayerSoldier == i) TransferControl(ref m, i);
        }

        /// <summary>Hands control to the nearest able teammate (tie: lowest id). Nothing about that soldier is reset.</summary>
        void TransferControl(ref MatchState m, int from)
        {
            var team = W.Identity[from].Team;
            float3 at = W.Kinematics[from].Position;
            int best = -1; float bestD = float.MaxValue;
            for (int j = 0; j < W.SoldierCount; j++)
            {
                if (j == from || W.Identity[j].Team != team) continue;
                var h = W.Health[j];
                if (h.Alive == 0 || h.State == HealthState.Incapacitated) continue;
                float d = math.distancesq(W.Kinematics[j].Position, at);
                if (d < bestD) { bestD = d; best = j; }
            }
            var idFrom = W.Identity[from]; idFrom.IsPlayer = 0; W.Identity[from] = idFrom;
            if (best < 0)
            {
                // nobody able left: fall back to an incapacitated survivor, else spectate
                for (int j = 0; j < W.SoldierCount; j++)
                    if (j != from && W.Identity[j].Team == team && W.Health[j].Alive != 0) { best = j; break; }
            }
            m.PlayerSoldier = best;
            m.TransferCount++;
            m.LastTransferTime = Time;
            if (best >= 0)
            {
                var id = W.Identity[best]; id.IsPlayer = 1; W.Identity[best] = id;
                var b = W.Brain[best]; b.HasMoveGoal = 0; W.Brain[best] = b;
                var nav = W.NavState[best]; nav.Mode = 0; nav.PathRequested = 0; W.NavState[best] = nav;
                var input = W.Player[0]; input.Active = 0; W.Player[0] = input; // presentation re-binds next frame
            }
            W.Events.Add(new SimEvent { Type = SimEventType.ControlTransferred, A = best, B = from, Position = best >= 0 ? W.Kinematics[best].Position : at });
        }
    }

    /// <summary>Writes the presentation snapshot (positions, animation-relevant state) for every soldier.</summary>
    [BurstCompile]
    public struct RenderSnapshotJob : IJobParallelFor
    {
        public float Time;
        [ReadOnly] public NativeArray<SoldierIdentity> Identity;
        [ReadOnly] public NativeArray<SoldierKinematics> Kin;
        [ReadOnly] public NativeArray<SoldierHealth> Health;
        [ReadOnly] public NativeArray<SoldierCombat> Combat;
        [ReadOnly] public NativeArray<SoldierStamina> Stamina;
        [ReadOnly] public NativeArray<SoldierLod> Lod;
        public float StaminaMax;
        public NativeArray<SoldierRenderState> Render;

        public void Execute(int i)
        {
            var k = Kin[i]; var h = Health[i]; var c = Combat[i]; var st = Stamina[i];
            Render[i] = new SoldierRenderState
            {
                Position = k.Position, Yaw = k.Yaw, AimYaw = k.AimYaw, AimPitch = k.AimPitch, Velocity = k.Velocity,
                Stance = k.Stance, StanceBlend = k.StanceBlend, TargetStance = k.TargetStance, Mode = k.Mode,
                Health = h.State, Team = Identity[i].Team, WeaponId = c.WeaponId, Action = c.Action,
                ActionProgress = c.ActionDuration > 0f ? math.saturate(c.ActionTimer / c.ActionDuration) : 0f,
                Traversal = k.Traversal, TraversalT = k.TraversalT, Level = k.Level, RenderTier = Lod[i].RenderTier,
                Ads = (byte)(c.Ads * 255f), Firing = (byte)(Time - c.LastShotTime < 0.05f ? 1 : 0),
                Stamina01 = st.Current / math.max(StaminaMax, 1f), Breath = st.Breath, Mobility = h.Mobility,
                VisualSeed = Identity[i].VisualSeed,
            };
        }
    }
}
