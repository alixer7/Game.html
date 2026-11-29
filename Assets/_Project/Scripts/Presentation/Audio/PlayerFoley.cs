using Attrition.Simulation;
using Unity.Mathematics;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Attrition.Presentation
{
    /// <summary>
    /// Sounds of the player's own body and weapon handling: footsteps chosen by the surface under the feet (the
    /// simulation's tactical map material), synchronised with the stride, gear rustle while moving, landing thuds,
    /// and reload / bolt / pump / weapon-switch layers fired at the same moments as the first-person animation
    /// (thresholds of the simulation's action progress), so sound, animation and rules stay in sync.
    /// </summary>
    public sealed class PlayerFoley : MonoBehaviour
    {
        [System.Serializable]
        public sealed class SurfaceSteps { public SurfaceMaterial Material; public AudioClip[] Clips; }

        public AudioSource Source;              // 2D source on the camera
        public SurfaceSteps[] Steps;
        public AudioClip[] DefaultSteps, WaterSteps, Gear;
        public AudioClip[] Landing;
        public WeaponDefinition[] Definitions = new WeaponDefinition[WeaponCatalog.Count];

        BattleBridge _bridge;
        float _stride;
        int _lastWeapon = -1;
        ActionState _lastAction;
        float _lastProgress;
        bool _wasGrounded = true;
        int _shellCount;

        public void Initialize(BattleBridge bridge) => _bridge = bridge;

        public void Tick(PlayerSoldierController body, float dt)
        {
            if (_bridge == null || body == null || body.Soldier < 0 || Source == null) return;
            var s = GameSettings.Current;
            float vol = s.EffectsVolume * s.MasterVolume;
            var view = _bridge.View;

            // ---- footsteps: one per stride length travelled on the ground
            Vector3 v = body.Velocity; float speed = new Vector2(v.x, v.z).magnitude;
            if (body.IsGrounded && speed > 0.25f && !body.InTraversal)
            {
                float stride = body.Stance == Stance.Prone ? 0.9f : body.Stance == Stance.Crouched ? 0.6f : speed > 4.5f ? 1.05f : 0.78f;
                _stride += speed * dt;
                if (_stride >= stride)
                {
                    _stride = 0f;
                    float loud = body.Stance == Stance.Prone ? 0.25f : body.Stance == Stance.Crouched ? 0.45f : Mathf.Lerp(0.55f, 1f, speed / 5.5f);
                    PlayRandom(StepsFor(body.transform.position), loud * vol, 0.92f, 1.08f);
                    if (Gear != null && Gear.Length > 0 && Random.value < 0.35f + speed * 0.08f) PlayRandom(Gear, 0.25f * loud * vol, 0.9f, 1.1f);
                }
            }
            if (body.IsGrounded && !_wasGrounded && Mathf.Abs(body.Velocity.y) > 2.5f) PlayRandom(Landing != null && Landing.Length > 0 ? Landing : StepsFor(body.transform.position), vol, 0.85f, 0.95f);
            _wasGrounded = body.IsGrounded;

            // ---- weapon handling, synchronised with the first-person timelines
            var c = view.PlayerCombat;
            var def = c.WeaponId < Definitions.Length ? Definitions[c.WeaponId] : null;
            if (c.WeaponId != _lastWeapon) { if (_lastWeapon >= 0 && def != null) Play(def.Equip, 0.6f * vol); _lastWeapon = c.WeaponId; }
            float p = c.ActionDuration > 1e-3f ? Mathf.Clamp01(c.ActionTimer / c.ActionDuration) : 0f;
            if (def != null && c.Action == ActionState.Reloading)
            {
                if (_lastAction != ActionState.Reloading) { _lastProgress = 0f; _shellCount = 0; }
                switch (def.Reload)
                {
                    case ReloadStyle.Shells:
                        if (Crossed(0.72f, p) || (p < _lastProgress && _lastProgress < 0.72f)) Play(def.ShellIn != null ? def.ShellIn : def.MagIn, 0.8f * vol);
                        break;
                    case ReloadStyle.Rounds:
                        if (Crossed(0.08f, p)) Play(def.Charge, 0.8f * vol);
                        for (int k = 0; k < 4; k++) if (Crossed(0.2f + 0.15f * k + 0.08f, p)) Play(def.ShellIn != null ? def.ShellIn : def.MagIn, 0.7f * vol);
                        if (Crossed(0.9f, p)) Play(def.Charge, 0.8f * vol);
                        break;
                    default:
                        if (Crossed(0.26f, p)) Play(def.MagOut, 0.8f * vol);
                        if (Crossed(0.76f, p)) Play(def.MagIn, 0.9f * vol);
                        if (Crossed(0.86f, p) && c.Mag <= 0) Play(def.Charge, 0.85f * vol);
                        break;
                }
            }
            _lastAction = c.Action;
            _lastProgress = p;
        }

        /// <summary>Bolt / pump cycle after a shot (called by the weapon controller).</summary>
        public void OnShotCycle(int weaponId)
        {
            var def = weaponId < Definitions.Length ? Definitions[weaponId] : null;
            if (def == null || Source == null) return;
            var clip = def.Cycle == CycleStyle.Pump ? def.Pump : def.Cycle == CycleStyle.Bolt ? def.Charge : null;
            if (clip != null) StartCoroutine(Delayed(clip, def.Cycle == CycleStyle.Bolt ? 0.25f : 0.18f));
        }

        System.Collections.IEnumerator Delayed(AudioClip clip, float delay)
        {
            yield return new WaitForSeconds(delay);
            Play(clip, 0.8f * GameSettings.Current.EffectsVolume * GameSettings.Current.MasterVolume);
        }

        bool Crossed(float threshold, float p) => _lastProgress < threshold && p >= threshold;

        AudioClip[] StepsFor(Vector3 pos)
        {
            var map = _bridge.Session.World.Map;
            int idx = map.IndexOf(new float3(pos.x, pos.y, pos.z));
            if (idx < 0) return DefaultSteps;
            var cell = map.Cells[idx];
            if ((cell.Flags & CellFlags.Water) != 0 && WaterSteps != null && WaterSteps.Length > 0) return WaterSteps;
            // standing on a structure (floor, roof, container) uses its material, otherwise the ground material
            var mat = cell.HasSpan0 && pos.y > cell.S0Hi * TacticalMap.HeightScale - 0.3f ? cell.Material : cell.GroundMaterial;
            if (Steps != null) foreach (var s in Steps) if (s != null && s.Material == mat && s.Clips != null && s.Clips.Length > 0) return s.Clips;
            return DefaultSteps;
        }

        void PlayRandom(AudioClip[] clips, float volume, float p0, float p1)
        {
            if (clips == null || clips.Length == 0) return;
            Source.pitch = Random.Range(p0, p1);
            Source.PlayOneShot(clips[Random.Range(0, clips.Length)], volume);
        }

        void Play(AudioClip clip, float volume)
        {
            if (clip == null) return;
            Source.pitch = 1f;
            Source.PlayOneShot(clip, volume);
        }
    }
}
