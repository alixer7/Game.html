using Attrition.Simulation;
using Unity.Mathematics;
using UnityEngine;

namespace Attrition.Presentation
{
    /// <summary>
    /// First-person body of the controlled soldier. Physical movement uses a CharacterController against the scene
    /// geometry generated from the same blueprint as the simulation map; speeds, inertia, stamina gating, stance and
    /// traversals (vault, climb, ladder) follow the simulation's MovementConfig and tactical map so the player obeys
    /// exactly the same rules as AI soldiers. The resulting state is sent to the simulation every frame.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerSoldierController : MonoBehaviour
    {
        public PlayerCameraRig CameraRig;
        public float StandHeight = 1.8f, CrouchHeight = 1.2f, ProneHeight = 0.55f;
        public float JumpVelocity = 3.1f;

        CharacterController _cc;
        BattleBridge _bridge;
        int _soldier = -1;
        Vector3 _velocity;
        float _verticalVelocity;
        Stance _stance = Stance.Standing;
        MoveMode _mode;
        byte _level;
        float _yaw;
        // traversal
        TraversalType _traversal;
        float _travT, _travDuration;
        Vector3 _travFrom, _travTo;
        byte _travLevel;
        // edge-triggered requests to the simulation
        byte _reqReload, _reqInteract, _reqHeal, _reqHandOver;
        bool _sprintToggled;

        public int Soldier => _soldier;
        public Stance Stance => _stance;
        public MoveMode Mode => _mode;
        public bool InTraversal => _traversal != TraversalType.None;
        public float Speed => new Vector2(_velocity.x, _velocity.z).magnitude;
        public bool IsGrounded => _cc != null && _cc.isGrounded;
        public Vector3 Velocity => _velocity;
        public TraversalType Traversal => _traversal;

        void Awake() => _cc = GetComponent<CharacterController>();

        public void Initialize(BattleBridge bridge) => _bridge = bridge;

        /// <summary>Takes control of a soldier without resetting anything about it (position, stance, wounds...).</summary>
        public void Possess(int soldier)
        {
            _soldier = soldier;
            if (_bridge == null || soldier < 0) return;
            // read from the published snapshot: BattleWorld may be in use by the next tick's jobs
            var k = _bridge.View.Current[soldier];
            _cc.enabled = false;
            transform.position = new Vector3(k.Position.x, k.Position.y, k.Position.z);
            _cc.enabled = true;
            _yaw = k.AimYaw * Mathf.Rad2Deg;
            _stance = k.TargetStance;
            _level = k.Level;
            _velocity = new Vector3(k.Velocity.x, 0f, k.Velocity.z);
            _traversal = TraversalType.None;
            ApplyHeight(true);
            // simulation pitch is positive UP (MathX.YawPitchToDir); the camera rig uses Unity Euler X (positive DOWN)
            if (CameraRig != null) CameraRig.SnapTo(_yaw, -k.AimPitch * Mathf.Rad2Deg);
        }

        public void Tick(in PlayerInputState input, float dt)
        {
            if (_bridge == null || _soldier < 0) return;
            var view = _bridge.View;
            var world = _bridge.Session.World;
            var mc = world.Config.Movement;
            var sc = world.Config.Stamina;
            var health = view.PlayerHealth;
            var stamina = view.PlayerStamina;
            var combat = view.PlayerCombat;
            var weapon = world.Weapons[combat.WeaponId];
            bool incapacitated = health.State == HealthState.Incapacitated;

            if (CameraRig != null) { CameraRig.AddLook(input.LookDelta); _yaw = CameraRig.Yaw; }

            if (incapacitated)
            {
                _stance = Stance.Prone; _velocity = Vector3.zero; _mode = MoveMode.Idle;
                if (input.InteractPressed) _reqHandOver = 1;
                ApplyHeight(false);
                Send(world, combat, input);
                return;
            }

            // ---- stance changes (mutually exclusive buttons, standing up needs headroom)
            if (input.CrouchPressed) _stance = _stance == Stance.Crouched ? Stance.Standing : Stance.Crouched;
            if (input.PronePressed) _stance = _stance == Stance.Prone ? Stance.Crouched : Stance.Prone;
            if (input.SprintHeld) _sprintToggled = true;
            if (input.Move.sqrMagnitude < 0.04f) _sprintToggled = false;

            if (_traversal != TraversalType.None) { UpdateTraversal(dt); Send(world, combat, input); return; }

            // ---- desired speed from the same rules as the simulation
            float stick = Mathf.Clamp01(input.Move.magnitude);
            bool wantsSprint = _sprintToggled && input.Move.y > 0.5f && _stance != Stance.Prone && !input.AdsHeld;
            bool canSprint = StaminaModel.CanSprint(stamina, health, sc) && combat.Action != ActionState.Reloading;
            MoveMode mode = MoveMode.Idle;
            float speed = 0f;
            if (stick > 0.05f)
            {
                if (_stance == Stance.Prone) { mode = MoveMode.Crawl; speed = mc.CrawlSpeed; }
                else if (_stance == Stance.Crouched) { mode = MoveMode.CrouchWalk; speed = mc.CrouchSpeed; }
                else if (wantsSprint && canSprint) { mode = MoveMode.Sprint; speed = mc.SprintSpeed; _stance = Stance.Standing; }
                else if (stick > 0.7f && stamina.Current > 4f) { mode = MoveMode.Run; speed = mc.RunSpeed; }
                else { mode = MoveMode.Walk; speed = mc.WalkSpeed; }
                speed *= Mathf.Lerp(0.35f, 1f, stick);
            }
            int cell = world.Map.IndexOf(new float3(transform.position.x, transform.position.y, transform.position.z));
            ushort flags = cell >= 0 ? world.Map.Cells[cell].Flags : (ushort)0;
            float terrain = (flags & CellFlags.Water) != 0 ? mc.WaterSpeedMul : (flags & CellFlags.Rough) != 0 ? mc.RoughSpeedMul : 1f;
            speed *= weapon.MoveSpeedMul * health.Mobility * StaminaModel.SpeedFactor(stamina, sc) * terrain;
            if (combat.Ads > 0.5f) speed = Mathf.Min(speed, mc.WalkSpeed * 0.8f);
            if (combat.Action == ActionState.Reloading) speed *= 0.75f;
            bool stationaryAction = combat.Action != ActionState.None && combat.Action != ActionState.Reloading;
            if (stationaryAction) speed = 0f;
            _mode = mode;

            // ---- inertia (same acceleration model as AI soldiers)
            Quaternion rot = Quaternion.Euler(0f, _yaw, 0f);
            Vector3 wish = rot * new Vector3(input.Move.x, 0f, input.Move.y);
            if (wish.sqrMagnitude > 1f) wish.Normalize();
            Vector3 target = wish * speed;
            Vector3 horiz = new Vector3(_velocity.x, 0f, _velocity.z);
            float accel = target.sqrMagnitude > horiz.sqrMagnitude ? mc.Acceleration : mc.Deceleration;
            horiz = Vector3.MoveTowards(horiz, target, accel * dt);

            // ---- jump / vault / climb / ladder
            if (input.JumpPressed && TryStartTraversal(world, stamina, health)) { Send(world, combat, input); return; }
            if (_cc.isGrounded)
            {
                _verticalVelocity = -1f;
                if (input.JumpPressed && _stance == Stance.Standing && stamina.Current > sc.CostJump && health.Mobility > 0.6f)
                    _verticalVelocity = JumpVelocity * Mathf.Lerp(0.7f, 1f, health.Mobility);
            }
            else _verticalVelocity -= MathX.Gravity * dt;

            _velocity = new Vector3(horiz.x, _verticalVelocity, horiz.z);
            ApplyHeight(false);
            _cc.Move(_velocity * dt);
            UpdateLevel(world);
            Send(world, combat, input);
        }

        void ApplyHeight(bool instant)
        {
            float h = _stance == Stance.Standing ? StandHeight : _stance == Stance.Crouched ? CrouchHeight : ProneHeight;
            float cur = _cc.height;
            float next = instant ? h : Mathf.MoveTowards(cur, h, Time.deltaTime * 2.5f);
            _cc.height = next;
            _cc.center = new Vector3(0f, next * 0.5f, 0f);
            _cc.radius = _stance == Stance.Prone ? 0.25f : 0.3f;
            if (CameraRig != null) CameraRig.SetEyeHeight(BodyModel.EyeHeight(_stance), instant);
        }

        void UpdateLevel(in BattleWorld world)
        {
            var p = new float3(transform.position.x, transform.position.y, transform.position.z);
            int idx = world.Map.IndexOf(p);
            if (idx < 0) return;
            bool upper = world.Map.IsWalkable(idx, 1) && p.y >= world.Map.SurfaceHeight(idx, 1) - 0.5f;
            _level = (byte)(upper ? 1 : 0);
        }

        /// <summary>Contextual traversal using the simulation's map data: ladder, vault over low obstacles, climb onto/over higher ones.</summary>
        bool TryStartTraversal(in BattleWorld world, in SoldierStamina stamina, in SoldierHealth health)
        {
            var map = world.Map;
            var sc = world.Config.Stamina; var mc = world.Config.Movement;
            Vector3 fwd = Quaternion.Euler(0f, _yaw, 0f) * Vector3.forward;
            var p = new float3(transform.position.x, transform.position.y, transform.position.z);
            int here = map.IndexOf(p);
            if (here < 0 || health.Mobility < 0.25f) return false;
            // ladder: standing on a ladder cell
            if ((map.Cells[here].Flags & CellFlags.Ladder) != 0)
            {
                foreach (var l in _bridge.Session.Raster.Ladders)
                {
                    int2 c = map.CellOf(p);
                    bool atBottom = c.x == l.Bottom.x && c.y == l.Bottom.y && _level == 0;
                    bool atTop = c.x == l.Top.x && c.y == l.Top.y && _level == 1;
                    if (!atBottom && !atTop) continue;
                    if (!StaminaModel.CanAfford(stamina, sc.CostLadder)) return false;
                    var to = atBottom ? map.CellCenter(l.Top.x, l.Top.y, 1) : map.CellCenter(l.Bottom.x, l.Bottom.y, 0);
                    Begin(TraversalType.Ladder, new Vector3(to.x, to.y, to.z), (byte)(atBottom ? 1 : 0), mc.LadderDuration, health);
                    return true;
                }
            }
            // obstacle directly ahead (1 m) and landing cell beyond (2 m)
            float3 ahead = p + new float3(fwd.x, 0f, fwd.z) * 0.9f;
            float3 beyond = p + new float3(fwd.x, 0f, fwd.z) * 1.9f;
            int a = map.IndexOf(ahead), b = map.IndexOf(beyond);
            if (a < 0 || b < 0 || map.IsWalkable(a, _level)) return false;
            var cellA = map.Cells[a];
            float ground = map.SurfaceHeight(here, _level);
            float top = map.ObstacleTop(a);
            if ((cellA.Flags & CellFlags.Vaultable) != 0 && map.IsWalkable(b, 0))
            {
                if (!StaminaModel.CanAfford(stamina, sc.CostVault)) return false;
                var to = map.CellCenter(b % map.Width, b / map.Width, 0);
                Begin(TraversalType.Vault, new Vector3(to.x, to.y, to.z), 0, mc.VaultDuration, health);
                return true;
            }
            if ((cellA.Flags & CellFlags.Climbable) != 0 && top - ground <= 2.8f)
            {
                if (!StaminaModel.CanAfford(stamina, sc.CostClimb)) return false;
                if (map.IsWalkable(a, 1))
                {
                    var to = map.CellCenter(a % map.Width, a / map.Width, 1);
                    Begin(TraversalType.Climb, new Vector3(to.x, to.y, to.z), 1, mc.ClimbDuration, health);
                    return true;
                }
                if (map.IsWalkable(b, 0) && top - ground <= 2.5f)
                {
                    var to = map.CellCenter(b % map.Width, b / map.Width, 0);
                    Begin(TraversalType.Climb, new Vector3(to.x, to.y, to.z), 0, mc.ClimbDuration, health);
                    return true;
                }
            }
            return false;
        }

        void Begin(TraversalType t, Vector3 to, byte level, float duration, in SoldierHealth health)
        {
            _traversal = t; _travT = 0f;
            _travDuration = duration * (1f + (1f - health.Mobility) * 1.2f);
            _travFrom = transform.position; _travTo = to; _travLevel = level;
            _stance = Stance.Standing;
            _velocity = Vector3.zero;
            _cc.enabled = false; // scripted motion (collision-free like the simulation's traversal)
        }

        void UpdateTraversal(float dt)
        {
            _travT += dt / Mathf.Max(_travDuration, 0.05f);
            float t = Mathf.Clamp01(_travT);
            Vector3 p;
            if (_traversal == TraversalType.Vault)
            {
                p = Vector3.Lerp(_travFrom, _travTo, t); p.y += Mathf.Sin(t * Mathf.PI) * 0.7f;
            }
            else
            {
                float h = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.8f));
                float f = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.55f) / 0.45f));
                p = new Vector3(Mathf.Lerp(_travFrom.x, _travTo.x, f), Mathf.Lerp(_travFrom.y, _travTo.y, h), Mathf.Lerp(_travFrom.z, _travTo.z, f));
            }
            transform.position = p;
            if (_travT >= 1f)
            {
                transform.position = _travTo;
                _level = _travLevel;
                _traversal = TraversalType.None;
                _cc.enabled = true;
            }
        }

        public void RequestReload() => _reqReload = 1;
        public void RequestInteract() => _reqInteract = 1;
        public void RequestHeal(byte kind) => _reqHeal = kind;

        void Send(in BattleWorld world, in SoldierCombat combat, in PlayerInputState input)
        {
            if (input.ReloadPressed) _reqReload = 1;
            if (input.InteractPressed) _reqInteract = 1;
            if (input.HealPressed) _reqHeal = ChooseAid();
            var pos = transform.position;
            float aimPitch = CameraRig != null ? -CameraRig.Pitch * Mathf.Deg2Rad : 0f;   // to simulation convention (positive up)
            _bridge.QueueInput(new PlayerInput
            {
                Active = 1,
                Position = new float3(pos.x, pos.y, pos.z),
                Velocity = new float3(_velocity.x, 0f, _velocity.z),
                Yaw = _yaw * Mathf.Deg2Rad, AimYaw = _yaw * Mathf.Deg2Rad, AimPitch = aimPitch,
                Stance = _stance, Mode = _traversal != TraversalType.None ? MoveMode.Traversal : _mode, Level = _level,
                WantAds = (byte)(input.AdsHeld ? 1 : 0), Traversal = _traversal,
                RequestReload = _reqReload, RequestInteract = _reqInteract, RequestSelfAid = _reqHeal, RequestHandOver = _reqHandOver,
            });
            _reqReload = 0; _reqInteract = 0; _reqHeal = 0; _reqHandOver = 0;
        }

        /// <summary>Picks the most useful self-aid: tourniquet for arterial limb bleeding, else bandage, else morphine.</summary>
        byte ChooseAid()
        {
            var view = _bridge.View;
            bool arterialLimb = false, bleeding = false;
            for (int z = 0; z < view.PlayerWounds.Length; z++)
            {
                var w = view.PlayerWounds[z];
                if (w.Treatment != 0 || w.Bleed < 0.3f) continue;
                bleeding = true;
                if (w.Arterial != 0 && MedicalModel.IsLimb((BodyZone)z)) arterialLimb = true;
            }
            if (arterialLimb && view.PlayerHealth.Tourniquets > 0) return 2;
            if (bleeding && view.PlayerHealth.Bandages > 0) return 1;
            if (view.PlayerHealth.Pain > 0.6f && view.PlayerHealth.Morphine > 0) return 3;
            return 1;
        }
    }
}
