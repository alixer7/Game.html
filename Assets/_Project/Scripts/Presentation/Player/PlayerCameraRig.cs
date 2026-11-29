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

            _eyeHeight = Mathf.MoveTowards(_eyeHeight, _eyeTarget, dt * 2.2f);
            _bobPhase += dt * Mathf.Lerp(0f, 9f, Mathf.Clamp01(speed / 5f));
            float limp = 1f + (1f - h.Mobility) * 1.5f;
            Vector3 bob = new Vector3(Mathf.Cos(_bobPhase * 0.5f) * BobAmount * 0.5f, Mathf.Abs(Mathf.Sin(_bobPhase)) * BobAmount * limp, 0f) * Mathf.Clamp01(speed / 3f) * (1f - ads * 0.8f);

            if (Pivot != null)
            {
                Pivot.localPosition = new Vector3(0f, _eyeHeight, 0f) + bob;
                Pivot.localRotation = Quaternion.Euler(Pitch + _sway.y, 0f, 0f);
                transform.localRotation = Quaternion.Euler(0f, Yaw + _sway.x, 0f);
            }
            AimDirection = Quaternion.Euler(Pitch + _sway.y, Yaw + _sway.x, 0f) * Vector3.forward;
            if (Camera != null)
            {
                float zoomFov = BaseFieldOfView / Mathf.Max(1f, w.OpticZoom);
                Camera.fieldOfView = Mathf.Lerp(BaseFieldOfView, zoomFov, ads);
            }
        }
    }
}
