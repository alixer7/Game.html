using Attrition.Simulation;
using UnityEngine;

namespace Attrition.Presentation
{
    /// <summary>
    /// First-person camera: look input, ADS field of view, weapon sway (same physiological sway function the AI uses
    /// for its aim error), recoil kick that the player must control (only part of it recovers automatically),
    /// breathing and subtle head motion. No aim assistance of any kind.
    /// </summary>
    public sealed class PlayerCameraRig : MonoBehaviour
    {
        public Camera Camera;
        public Transform Pivot;              // eye pivot (child of the player body)
        public float BaseFieldOfView = 70f;
        public float MinPitch = -80f, MaxPitch = 80f;
        [Tooltip("Fraction of recoil that recovers on its own; the rest the player has to pull down.")]
        [Range(0f, 1f)] public float RecoilAutoRecovery = 0.55f;
        public float BobAmount = 0.035f;

        float _yaw, _pitch;
        float _recoilPitch, _recoilYaw;     // accumulated kick (deg)
        float _eyeHeight = 1.62f, _eyeTarget = 1.62f;
        float _swayT;
        float _bobPhase;
        Vector2 _sway;
        Spring3 _shake, _dip;
        float _downRoll, _travTilt;
        bool _wasGrounded = true;

        /// <summary>Camera kick of the player's own shot (visual only, scaled by the comfort setting).</summary>
        public void ShotShake(float amount)
        {
            float k = GameSettings.Current.CameraShake;
            _shake.Impulse(new Vector3(-amount * 9f, Random.Range(-1f, 1f) * amount * 4f, Random.Range(-1f, 1f) * amount * 6f) * k);
        }

        /// <summary>Flinch when the player is hit: the head is pushed away from the bullet.</summary>
        public void Flinch(Vector3 bulletDirWorld, float severity)
        {
            float k = Mathf.Lerp(0.4f, 1f, GameSettings.Current.CameraShake);
            Vector3 local = Quaternion.Inverse(transform.rotation) * bulletDirWorld;
            _shake.Impulse(new Vector3(-12f - local.z * 10f, local.x * 18f, -local.x * 25f) * severity * k);
        }

        /// <summary>Landing, stance changes: a short vertical dip of the eye.</summary>
        public void Dip(float metres) => _dip.Impulse(new Vector3(0f, -metres * 9f, 0f));

        public void SetGrounded(bool grounded, float fallSpeed)
        {
            if (grounded && !_wasGrounded && fallSpeed > 2f) Dip(Mathf.Clamp(fallSpeed * 0.012f, 0.02f, 0.12f));
            _wasGrounded = grounded;
        }

        /// <summary>Incapacitated: the camera lies on the ground (roll), traversal: slight forward tilt.</summary>
        public void SetBodyState(bool down, bool traversal, float dt)
        {
            _downRoll = Mathf.MoveTowards(_downRoll, down ? 1f : 0f, dt * 1.5f);
            _travTilt = Mathf.MoveTowards(_travTilt, traversal ? 1f : 0f, dt * 4f);
        }

        public float Yaw => _yaw + _recoilYaw;
        public float Pitch => Mathf.Clamp(_pitch + _recoilPitch, MinPitch, MaxPitch);
        /// <summary>Direction the muzzle points this frame (look + recoil + sway).</summary>
        public Vector3 AimDirection { get; private set; } = Vector3.forward;
        public Vector3 EyePosition => Pivot != null ? Pivot.position : transform.position + Vector3.up * _eyeHeight;

        public void SnapTo(float yawDeg, float pitchDeg)
        {
            _yaw = yawDeg; _pitch = pitchDeg; _recoilPitch = 0f; _recoilYaw = 0f;
        }

        public void AddLook(Vector2 deltaDeg)
        {
            _yaw += deltaDeg.x;
            _pitch = Mathf.Clamp(_pitch - deltaDeg.y, MinPitch, MaxPitch);
        }

        public void SetEyeHeight(float h, bool instant)
        {
            _eyeTarget = h;
            if (instant) _eyeHeight = h;
        }

        /// <summary>Recoil impulse for one shot, using the weapon's stats (identical numbers to the simulation).</summary>
        public void Kick(in WeaponStats w, bool firstShot)
        {
            float v = w.RecoilVertical * (firstShot ? w.RecoilFirstShotMul : 1f) * Random.Range(0.9f, 1.1f);
            _recoilPitch += v;
            _recoilYaw += w.RecoilHorizontal * Random.Range(-1f, 1f);
        }

        public void Tick(in WeaponStats w, in SoldierStamina st, in SoldierHealth h, in SoldierMorale m, Stance stance, float ads,
            float speed, in StaminaConfig sc, float dt)
        {
            // recoil: part of it settles back, the rest has already been converted into real aim change
            float rec = w.RecoilRecovery * dt;
            float recovered = Mathf.Min(Mathf.Abs(_recoilPitch), rec);
            _recoilPitch = Mathf.MoveTowards(_recoilPitch, 0f, rec);
            _pitch += recovered * (1f - RecoilAutoRecovery);   // unrecovered climb stays in the look angle
            _recoilYaw = Mathf.MoveTowards(_recoilYaw, 0f, rec * 0.8f);

            // sway from breathing / fatigue / injury / stress (Lissajous noise)
            float amp = WeaponRules.SwayAmplitude(w, st, h, m, stance, ads, sc) * Mathf.Rad2Deg;
            float freq = 0.55f + st.Breath * 0.9f;
            _swayT += dt * freq;
            _sway = new Vector2(Mathf.Sin(_swayT * 2.1f) + Mathf.PerlinNoise(_swayT, 0.3f) - 0.5f,
                                Mathf.Sin(_swayT * 1.3f + 1.7f) + Mathf.PerlinNoise(0.7f, _swayT) - 0.5f) * amp;

            var settings = GameSettings.Current;
            if (Mathf.Abs(_eyeHeight - _eyeTarget) > 0.25f) Dip(0.04f);
            _eyeHeight = Mathf.MoveTowards(_eyeHeight, _eyeTarget, dt * 2.2f);
            // footstep-synchronised head bob (stride length per stance), damped while aiming; limp adds asymmetry
            float stride = stance == Stance.Prone ? 0.55f : stance == Stance.Crouched ? 1.05f : speed > 4.5f ? 2.1f : 1.5f;
            _bobPhase += dt * speed / stride * Mathf.PI;
            float limp = 1f + (1f - h.Mobility) * 1.5f;
            float bobK = BobAmount * settings.HeadBob * Mathf.Clamp01(speed / 3f) * (1f - ads * 0.85f);
            float sb = Mathf.Sin(_bobPhase);
            Vector3 bob = new Vector3(Mathf.Cos(_bobPhase) * 0.5f, Mathf.Abs(sb) * (sb > 0f ? 1f : limp), 0f) * bobK;
            float bobRoll = Mathf.Cos(_bobPhase) * 0.6f * bobK / Mathf.Max(BobAmount, 1e-4f);
            _shake.Step(Vector3.zero, 6f, 0.45f, dt);
            _dip.Step(Vector3.zero, 3f, 0.6f, dt);
            float downDrop = _downRoll * (_eyeHeight - 0.18f);

            if (Pivot != null)
            {
                Pivot.localPosition = new Vector3(0f, _eyeHeight - downDrop, 0f) + bob + _dip.Value * 0.03f;
                Pivot.localRotation = Quaternion.Euler(Pitch + _sway.y + _shake.Value.x + _travTilt * 8f, _shake.Value.y, bobRoll + _shake.Value.z + _downRoll * 75f);
                transform.localRotation = Quaternion.Euler(0f, Yaw + _sway.x, 0f);
            }
            AimDirection = Quaternion.Euler(Pitch + _sway.y, Yaw + _sway.x, 0f) * Vector3.forward;
            if (Camera != null)
            {
                float baseFov = settings.FieldOfView > 30f ? settings.FieldOfView : BaseFieldOfView;
                // true optical zoom: tan(fov/2) scales with 1/magnification
                float zoomFov = 2f * Mathf.Atan(Mathf.Tan(baseFov * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1f, w.OpticZoom)) * Mathf.Rad2Deg;
                Camera.fieldOfView = Mathf.Lerp(baseFov, zoomFov, ads);
            }
        }
    }
}
