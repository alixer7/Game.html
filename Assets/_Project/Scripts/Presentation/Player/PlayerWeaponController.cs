using Attrition.Simulation;
using Unity.Mathematics;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Attrition.Presentation
{
    /// <summary>
    /// Trigger handling for the player: fire modes (auto / semi / bolt / pump), local prediction of the weapon cycle
    /// for instant feedback (muzzle flash, kick, sound), and fire requests forwarded to the simulation, which applies
    /// the authoritative rules (ammo, cycle, dispersion) at the next sync. No aim assist, no bullet magnetism.
    /// </summary>
    public sealed class PlayerWeaponController : MonoBehaviour
    {
        public PlayerCameraRig CameraRig;
        public WeaponDefinition[] Definitions = new WeaponDefinition[WeaponCatalog.Count];
        public Transform ViewmodelRoot;
        public AudioSource LocalAudio;
        [Tooltip("Arms + weapon first-person rig. When present it replaces the legacy offset-only viewmodel.")]
        public FirstPersonViewmodel Viewmodel;

        BattleBridge _bridge;
        float _predictedNextShot;
        int _predictedMag = -1;
        int _lastVersion = -1;
        float _lastShotRealTime = -10f;
        GameObject _viewmodel;
        int _viewmodelWeapon = -1;
        WeaponDefinition _def;

        public int PredictedMag => _predictedMag;
        public event System.Action<Vector3, Vector3> OnLocalShot;

        public void Initialize(BattleBridge bridge) => _bridge = bridge;

        public void Tick(in PlayerInputState input, PlayerSoldierController body, float timeSinceTick)
        {
            if (_bridge == null || body.Soldier < 0) return;
            var view = _bridge.View;
            var combat = view.PlayerCombat;
            var world = _bridge.Session.World;
            var w = world.Weapons[combat.WeaponId];
            EnsureViewmodel(combat.WeaponId);

            // re-sync prediction whenever a fresh simulation snapshot arrives
            if (view.Version != _lastVersion)
            {
                _lastVersion = view.Version;
                _predictedMag = combat.Mag;
                _predictedNextShot = Mathf.Max(_predictedNextShot, combat.NextShotTime);
            }
            float simNow = view.CurrentTickTime + timeSinceTick;
            bool trigger = w.FireMode == FireMode.Auto ? input.FireHeld : input.FirePressed;
            if (!trigger) return;
            bool blocked = combat.Action != ActionState.None || body.InTraversal || body.Mode == MoveMode.Sprint
                           || view.PlayerHealth.State == HealthState.Incapacitated || simNow < combat.ReadyTime;
            if (blocked) return;
            if (_predictedMag <= 0)
            {
                if (input.FirePressed && _def != null && _def.EmptyClick != null && LocalAudio != null) LocalAudio.PlayOneShot(_def.EmptyClick);
                return;
            }
            if (simNow < _predictedNextShot) return;

            Vector3 origin = CameraRig.EyePosition + CameraRig.AimDirection * 0.45f + Vector3.down * 0.06f;
            Vector3 dir = CameraRig.AimDirection;
            _bridge.QueueFire(new FireRequest
            {
                Origin = new float3(origin.x, origin.y, origin.z),
                Direction = new float3(dir.x, dir.y, dir.z),
                TimeSinceTick = timeSinceTick,
            });
            float interval = 60f / Mathf.Max(w.RoundsPerMinute, 1f);
            if (w.FireMode == FireMode.Bolt || w.FireMode == FireMode.Pump) interval = Mathf.Max(interval, w.CycleTime);
            _predictedNextShot = simNow + interval;
            _predictedMag--;
            bool first = Time.time - _lastShotRealTime > 0.35f;
            _lastShotRealTime = Time.time;
            CameraRig.Kick(w, first);
            PlayLocalEffects(w, combat.Heat);
            OnLocalShot?.Invoke(origin, dir);
        }

        void EnsureViewmodel(int weaponId)
        {
            if (weaponId == _viewmodelWeapon) return;
            if (Viewmodel != null) { _viewmodelWeapon = weaponId; _def = weaponId < Definitions.Length ? Definitions[weaponId] : null; return; }
            _viewmodelWeapon = weaponId;
            _def = weaponId < Definitions.Length ? Definitions[weaponId] : null;
            if (_viewmodel != null) _viewmodel.SetActive(false);
            _viewmodel = null;
            if (_def != null && _def.FirstPersonPrefab != null && ViewmodelRoot != null)
            {
                // viewmodels are few (8): instantiate once and keep them cached as children
                var t = ViewmodelRoot.Find(_def.FirstPersonPrefab.name);
                _viewmodel = t != null ? t.gameObject : Instantiate(_def.FirstPersonPrefab, ViewmodelRoot);
                _viewmodel.name = _def.FirstPersonPrefab.name;
                _viewmodel.transform.localPosition = _def.ViewOffset;
                _viewmodel.SetActive(true);
            }
        }

        void PlayLocalEffects(in WeaponStats w, float heat)
        {
            if (Viewmodel != null) Viewmodel.OnShot(w, heat);
            if (_def == null) return;
            if (Viewmodel != null)
            {
                if (LocalAudio != null && _def.ShotNear != null && _def.ShotNear.Length > 0)
                    LocalAudio.PlayOneShot(_def.ShotNear[Random.Range(0, _def.ShotNear.Length)], GameSettings.Current.EffectsVolume * GameSettings.Current.MasterVolume);
                // tail: indoor (dense short reflections) or outdoor (slap-back from terrain / tree lines)
                var eye = CameraRig != null ? CameraRig.EyePosition : transform.position;
                bool indoor = (_bridge.Session.World.Map.FlagsAt(new float3(eye.x, eye.y, eye.z)) & CellFlags.Interior) != 0;
                var tail = indoor ? _def.ShotTailIndoor : _def.ShotTailOutdoor;
                if (LocalAudio != null && tail != null) LocalAudio.PlayOneShot(tail, 0.65f * GameSettings.Current.EffectsVolume * GameSettings.Current.MasterVolume);
                return;
            }
            if (_def.MuzzleFlash != null) _def.MuzzleFlash.Play(true);
            if (_def.ShellEject != null) _def.ShellEject.Play(true);
            if (_def.MuzzleSmoke != null && heat > _def.SmokeHeatThreshold) _def.MuzzleSmoke.Play(true);
            if (LocalAudio != null && _def.ShotNear != null && _def.ShotNear.Length > 0)
                LocalAudio.PlayOneShot(_def.ShotNear[Random.Range(0, _def.ShotNear.Length)]);
        }

        void LateUpdate()
        {
            // viewmodel follows ADS blend (offsets authored per weapon)
            if (Viewmodel != null || _viewmodel == null || _def == null || _bridge == null) return;
            float ads = _bridge.View.PlayerCombat.Ads;
            _viewmodel.transform.localPosition = Vector3.Lerp(_def.ViewOffset, _def.AdsOffset, ads);
        }
    }
}
