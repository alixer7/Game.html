using System.Threading.Tasks;
using Attrition.Simulation;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace Attrition.Presentation
{
    /// <summary>
    /// Entry point of the battle scene. Shows the loadout menu, builds the simulation on a worker thread
    /// (map rasterisation, navigation graph, flow fields, 500 soldiers), then wires presentation systems to the
    /// BattleBridge and drives the per-frame player loop. The simulation itself is ticked by the ECS systems
    /// (Attrition.ECS); if no ECS world is running, a built-in fixed-step driver is used instead.
    /// </summary>
    public sealed class BattleBootstrap : MonoBehaviour
    {
        [Header("Configuration")]
        public BattleConfigAsset Config;
        public WeaponDefinition[] Weapons = new WeaponDefinition[WeaponCatalog.Count];

        [Header("Systems")]
        public LoadoutMenu Loadout;
        public SoldierPresentationManager Soldiers;
        public ImpactEffectsManager Effects;
        public BattleAudioDirector BattleAudio;
        public BattleHud Hud;
        public TouchControls Touch;
        public PlayerSoldierController PlayerBody;
        public PlayerCameraRig CameraRig;
        public PlayerWeaponController PlayerWeapon;
        public FirstPersonViewmodel Viewmodel;
        public PlayerFoley Foley;
        public DroppedWeaponPresenter Drops;
        public AdaptivePerformanceManager Performance;
        public WorldStreamingManager Streaming;

        [Header("Control transfer")]
        public float TransferDelay = 1.2f;

        BattleSession _session;
        BattleBridge _bridge;
        Task<BattleSession> _loading;
        float _loadStart;
        int _lastVersion = -1;
        float _lastVersionTime;
        int _possessed = -1;
        int _pendingPossess = -1;
        float _possessAt;
        double _accumulator;

        public bool Loading => _loading != null;
        public float LoadingElapsed => _loading != null ? Time.unscaledTime - _loadStart : 0f;
        public BattleBridge Bridge => _bridge;

        void Start()
        {
            if (Loadout != null) Loadout.Show(Weapons, Deploy);
            else Deploy(WeaponCatalog.AR5, TeamId.Blue);
        }

        public void Deploy(byte weapon, TeamId team)
        {
            var cfg = Config != null ? Config.Config : SimConfig.CreateDefault();
            for (int w = 0; w < Weapons.Length; w++)
                if (Weapons[w] != null && Weapons[w].OverrideStats) Debug.Log($"Weapon {w} uses overridden stats from {Weapons[w].name}");
            var setup = new BattleSetup { HasPlayer = true, PlayerTeam = team, PlayerWeapon = weapon, Seed = (uint)System.Environment.TickCount | 1u };
            _loadStart = Time.unscaledTime;
            // heavy, pure data work → worker thread; nothing in it touches UnityEngine objects
            _loading = Task.Run(() => BattleSession.Create(SarvanValleyMap.Create(), cfg, setup));
        }

        void FinishLoading()
        {
            _session = _loading.Result;
            _loading = null;
            ApplyWeaponOverrides(_session);
            _bridge = new BattleBridge(_session);
            BattleRuntime.Bridge = _bridge;
            _bridge.Sync(); // publish the initial state
            Soldiers?.Initialize(_bridge);
            Effects?.Initialize(_bridge);
            BattleAudio?.Initialize(_bridge);
            Hud?.Initialize(_bridge);
            Drops?.Initialize(_bridge);
            PlayerBody.Initialize(_bridge);
            PlayerWeapon.Initialize(_bridge);
            PlayerWeapon.OnLocalShot += (o, d) =>
            {
                int wid = _bridge.View.PlayerCombat.WeaponId;
                if (CameraRig != null) CameraRig.ShotShake(0.35f + _session.World.Weapons[wid].RecoilVertical * 0.08f);
                if (Foley != null) Foley.OnShotCycle(wid);
            };
            Foley?.Initialize(_bridge);
            _bridge.OnEvent += OnPlayerEvent;
            Possess(_bridge.View.PlayerSoldier);
            Debug.Log($"Battle ready in {Time.unscaledTime - _loadStart:F1}s: {_session.World.SoldierCount} soldiers, " +
                      $"{_session.World.Nav.RegionCount} nav regions, {_session.World.Cover.Count} cover points");
        }

        void ApplyWeaponOverrides(BattleSession s)
        {
            for (int w = 0; w < Weapons.Length && w < s.World.Weapons.Length; w++)
            {
                var def = Weapons[w];
                if (def == null || !def.OverrideStats) continue;
                var stats = def.Stats; stats.Id = (byte)w;
                s.World.Weapons[w] = stats;
            }
        }

        void OnPlayerEvent(SimEvent e)
        {
            if (_bridge == null || e.A != _bridge.View.PlayerSoldier || e.A < 0) return;
            if (e.Type == SimEventType.SoldierHit && CameraRig != null)
                CameraRig.Flinch(new Vector3(e.Direction.x, e.Direction.y, e.Direction.z), Mathf.Clamp(0.5f + e.Value * 0.01f, 0.5f, 1.5f));
        }

        void Possess(int soldier)
        {
            _possessed = soldier;
            _pendingPossess = -1;
            if (soldier < 0) return;
            PlayerBody.Possess(soldier);
            Soldiers?.SetPlayerSoldier(soldier);
        }

        void Update()
        {
            if (_loading != null)
            {
                if (_loading.IsFaulted) { Debug.LogException(_loading.Exception); _loading = null; return; }
                if (_loading.IsCompleted) FinishLoading();
                return;
            }
            if (_bridge == null) return;
            float dt = Time.deltaTime;

            if (!BattleRuntime.EcsDriverActive) StepFallbackDriver(dt);

            var view = _bridge.View;
            if (view.Version != _lastVersion) { _lastVersion = view.Version; _lastVersionTime = Time.time; }
            float sinceTick = Mathf.Min(Time.time - _lastVersionTime, 0.1f);
            Soldiers?.SetPresentationTime(view.PreviousTickTime + sinceTick);

            // control transfer after death: short death camera, then the next soldier (state untouched)
            if (view.PlayerSoldier != _possessed && _pendingPossess != view.PlayerSoldier)
            {
                _pendingPossess = view.PlayerSoldier;
                _possessAt = Time.time + TransferDelay;
                if (_pendingPossess >= 0 && Streaming != null)
                {
                    var p = view.Current[_pendingPossess].Position;
                    Streaming.Prewarm(new Vector3(p.x, p.y, p.z));
                }
            }
            if (_pendingPossess != -1 && _pendingPossess == view.PlayerSoldier && Time.time >= _possessAt) Possess(_pendingPossess);

            var input = Touch != null ? Touch.Collect(dt) : default;
            if (_possessed >= 0 && _pendingPossess == -1)
            {
                PlayerBody.Tick(input, dt);
                PlayerWeapon.Tick(input, PlayerBody, sinceTick);
                var w = _session.World.Weapons[view.PlayerCombat.WeaponId];
                CameraRig.Tick(w, view.PlayerStamina, view.PlayerHealth, view.PlayerMorale, PlayerBody.Stance, view.PlayerCombat.Ads,
                    PlayerBody.Speed, _session.World.Config.Stamina, dt);
                if (Touch != null) { Touch.AdsActive = view.PlayerCombat.Ads > 0.5f; Touch.ZoomFactor = w.OpticZoom; }
                var pk = view.Current[_possessed];
                bool down = view.PlayerHealth.State == HealthState.Incapacitated || view.PlayerHealth.State == HealthState.Dead;
                CameraRig.SetBodyState(down, PlayerBody.InTraversal, dt);
                CameraRig.SetGrounded(PlayerBody.IsGrounded, -PlayerBody.Velocity.y);
                Foley?.Tick(PlayerBody, dt);
                if (Viewmodel != null)
                {
                    var combat = view.PlayerCombat;
                    Viewmodel.SetInput(new ViewmodelInput
                    {
                        WeaponId = combat.WeaponId, Ads = combat.Ads, Action = combat.Action,
                        ActionProgress = combat.ActionDuration > 1e-3f ? Mathf.Clamp01(combat.ActionTimer / combat.ActionDuration) : 0f,
                        Mag = PlayerWeapon.PredictedMag >= 0 ? PlayerWeapon.PredictedMag : combat.Mag,
                        Velocity = PlayerBody.Velocity, Grounded = PlayerBody.IsGrounded, Mode = PlayerBody.Mode, Stance = PlayerBody.Stance,
                        Traversal = PlayerBody.Traversal, LookDelta = input.LookDelta, Breath = view.PlayerStamina.Breath,
                        Mobility = view.PlayerHealth.Mobility, Health = view.PlayerHealth.State, Team = pk.Team, Alive = !down,
                    });
                    if (Hud != null) Hud.ScopeView = Viewmodel.ScopeView;
                }
                float zoom = Mathf.Lerp(1f, w.OpticZoom, view.PlayerCombat.Ads);
                Effects?.SetZoom(zoom);
                Streaming?.SetZoom(zoom);
            }
            SendView();
        }

        void SendView()
        {
            var cam = CameraRig != null && CameraRig.Camera != null ? CameraRig.Camera : Camera.main;
            if (cam == null) return;
            var t = cam.transform;
            var w = _session.World.Weapons[_bridge.View.PlayerCombat.WeaponId];
            _bridge.QueueView(new ViewContext
            {
                Valid = 1,
                CameraPosition = new float3(t.position.x, t.position.y, t.position.z),
                CameraForward = new float3(t.forward.x, t.forward.y, t.forward.z),
                HalfFovY = cam.fieldOfView * 0.5f * Mathf.Deg2Rad,
                Aspect = cam.aspect,
                Zoom = Mathf.Lerp(1f, w.OpticZoom, _bridge.View.PlayerCombat.Ads),
                ScreenHeight = Screen.height,
                PerfPressure = Performance != null ? Performance.PerfPressure : 0f,
            });
        }

        /// <summary>Fixed-step driver used when the ECS world is not present (e.g. stripped test builds).</summary>
        void StepFallbackDriver(float dt)
        {
            float step = _session.Dt;
            _accumulator = System.Math.Min(_accumulator + dt, step * 2);
            int steps = 0;
            while (_accumulator >= step && steps < 2)
            {
                _bridge.Sync();
                _bridge.ScheduleTick();
                JobHandle.ScheduleBatchedJobs();
                _accumulator -= step;
                steps++;
            }
            if (steps == 0) _bridge.Sync();
        }

        void OnDestroy()
        {
            if (_bridge != null) { _bridge.OnEvent -= OnPlayerEvent; _bridge.Dispose(); BattleRuntime.Bridge = null; }
            _session?.Dispose();
        }
    }
}
