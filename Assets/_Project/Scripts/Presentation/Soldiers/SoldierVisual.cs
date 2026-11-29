using Attrition.Simulation;
using UnityEngine;

namespace Attrition.Presentation
{
    /// <summary>
    /// Pooled visual proxy of a soldier (render tiers 0 and 1). Holds no gameplay state: every frame it is driven
    /// from the interpolated simulation snapshot of whichever soldier it is currently bound to.
    ///
    /// Animator contract (controller authored in Unity): floats Speed, Strafe, AimPitch, StanceValue (0 stand,
    /// 1 crouch, 2 prone), Ads, Breath, Mobility; ints Action, Traversal, HealthState; triggers Fire, Hit, Die.
    /// Missing parameters are skipped, so simplified controllers (tier 1) work with the same component.
    /// </summary>
    public sealed class SoldierVisual : MonoBehaviour
    {
        public Animator Animator;
        public Renderer[] Renderers;
        public Transform WeaponSocket;
        public Transform MuzzlePoint;
        [Tooltip("Spine bone rotated for aim pitch when IK is enabled (tier 0)")] public Transform SpineBone;
        public bool UseAimIK = true;

        public int BoundSoldier { get; private set; } = -1;
        public byte Tier { get; set; }

        static readonly int SpeedId = Animator.StringToHash("Speed");
        static readonly int StrafeId = Animator.StringToHash("Strafe");
        static readonly int AimPitchId = Animator.StringToHash("AimPitch");
        static readonly int StanceId = Animator.StringToHash("StanceValue");
        static readonly int AdsId = Animator.StringToHash("Ads");
        static readonly int BreathId = Animator.StringToHash("Breath");
        static readonly int MobilityId = Animator.StringToHash("Mobility");
        static readonly int ActionId = Animator.StringToHash("Action");
        static readonly int TraversalId = Animator.StringToHash("Traversal");
        static readonly int HealthId = Animator.StringToHash("HealthState");
        static readonly int FireId = Animator.StringToHash("Fire");
        static readonly int HitId = Animator.StringToHash("Hit");
        static readonly int DieId = Animator.StringToHash("Die");

        int _paramMask;
        float _stanceValue;
        MaterialPropertyBlock _mpb;
        static readonly int TintId = Shader.PropertyToID("_TeamTint");
        static readonly int SeedId = Shader.PropertyToID("_VariationSeed");
        static readonly int FadeId = Shader.PropertyToID("_Fade");

        void Awake()
        {
            if (Animator == null) Animator = GetComponentInChildren<Animator>();
            if (Renderers == null || Renderers.Length == 0) Renderers = GetComponentsInChildren<Renderer>();
            _mpb = new MaterialPropertyBlock();
            if (Animator != null)
            {
                foreach (var p in Animator.parameters)
                {
                    int bit = BitFor(p.nameHash);
                    if (bit >= 0) _paramMask |= 1 << bit;
                }
            }
        }

        static int BitFor(int hash)
        {
            if (hash == SpeedId) return 0; if (hash == StrafeId) return 1; if (hash == AimPitchId) return 2;
            if (hash == StanceId) return 3; if (hash == AdsId) return 4; if (hash == BreathId) return 5;
            if (hash == MobilityId) return 6; if (hash == ActionId) return 7; if (hash == TraversalId) return 8;
            if (hash == HealthId) return 9; if (hash == FireId) return 10; if (hash == HitId) return 11; if (hash == DieId) return 12;
            return -1;
        }

        bool Has(int bit) => (_paramMask & (1 << bit)) != 0;

        public void Bind(int soldier, in SoldierRenderState s, Color tint)
        {
            BoundSoldier = soldier;
            _stanceValue = StanceValue(s.Stance, s.TargetStance, s.StanceBlend);
            _mpb.Clear();
            _mpb.SetColor(TintId, tint);
            _mpb.SetFloat(SeedId, (s.VisualSeed & 0xFFFF) / 65535f);
            _mpb.SetFloat(FadeId, 1f);
            for (int i = 0; i < Renderers.Length; i++) Renderers[i].SetPropertyBlock(_mpb);
            if (Animator != null)
            {
                Animator.cullingMode = Tier == 0 ? AnimatorCullingMode.CullUpdateTransforms : AnimatorCullingMode.CullCompletely;
                Animator.Rebind();
                Animator.Update(0f);
            }
            gameObject.SetActive(true);
        }

        public void Unbind()
        {
            BoundSoldier = -1;
            gameObject.SetActive(false);
        }

        public void SetFade(float fade)
        {
            _mpb.SetFloat(FadeId, fade);
            for (int i = 0; i < Renderers.Length; i++) Renderers[i].SetPropertyBlock(_mpb);
        }

        static float StanceValue(Stance from, Stance to, float blend) => Mathf.Lerp((int)from, (int)to, Mathf.Clamp01(blend));

        /// <summary>Applies an interpolated pose. `dt` drives animator smoothing; tier 1 animators update at a reduced rate.</summary>
        public void Apply(in SoldierRenderState a, in SoldierRenderState b, float alpha, float dt, bool firedThisTick)
        {
            Vector3 pos = Vector3.Lerp(ToV3(a.Position), ToV3(b.Position), alpha);
            float yaw = Mathf.LerpAngle(a.Yaw * Mathf.Rad2Deg, b.Yaw * Mathf.Rad2Deg, alpha);
            transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            if (Animator == null)
            {
                // placeholder mannequins (no rig): convey stance and death with the transform only
                bool lying = b.Health == HealthState.Dead || b.Health == HealthState.Incapacitated || b.Stance == Stance.Prone;
                if (lying) transform.rotation = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(90f, 0f, 0f);
                transform.localScale = new Vector3(1f, !lying && b.Stance == Stance.Crouched ? 0.7f : 1f, 1f);
                return;
            }

            Vector3 vel = Vector3.Lerp(ToV3(a.Velocity), ToV3(b.Velocity), alpha);
            Vector3 local = Quaternion.Inverse(transform.rotation) * vel;
            float targetStance = StanceValue(b.Stance, b.TargetStance, b.StanceBlend);
            _stanceValue = Mathf.MoveTowards(_stanceValue, targetStance, dt * 3f);
            if (Has(0)) Animator.SetFloat(SpeedId, local.z, 0.1f, dt);
            if (Has(1)) Animator.SetFloat(StrafeId, local.x, 0.1f, dt);
            _aimPitchDeg = Mathf.LerpAngle(a.AimPitch * Mathf.Rad2Deg, b.AimPitch * Mathf.Rad2Deg, alpha);
            if (Has(2)) Animator.SetFloat(AimPitchId, _aimPitchDeg);
            if (Has(3)) Animator.SetFloat(StanceId, _stanceValue);
            if (Has(4)) Animator.SetFloat(AdsId, b.Ads / 255f, 0.08f, dt);
            if (Has(5)) Animator.SetFloat(BreathId, b.Breath);
            if (Has(6)) Animator.SetFloat(MobilityId, b.Mobility);
            if (Has(7)) Animator.SetInteger(ActionId, (int)b.Action);
            if (Has(8)) Animator.SetInteger(TraversalId, (int)b.Traversal);
            if (Has(9)) Animator.SetInteger(HealthId, (int)b.Health);
            if (firedThisTick && Has(10)) Animator.SetTrigger(FireId);
        }

        public void PlayHit() { if (Animator != null && Has(11)) Animator.SetTrigger(HitId); }
        public void PlayDeath() { if (Animator != null && Has(12)) Animator.SetTrigger(DieId); }

        float _aimPitchDeg;

        void LateUpdate()
        {
            // procedural aim pitch on the spine after the animator (cheap substitute for full-body IK, tier 0 only)
            if (Tier != 0 || !UseAimIK || SpineBone == null || BoundSoldier < 0) return;
            SpineBone.rotation = Quaternion.AngleAxis(-_aimPitchDeg * 0.6f, transform.right) * SpineBone.rotation;
        }

        static Vector3 ToV3(Unity.Mathematics.float3 v) => new Vector3(v.x, v.y, v.z);
    }
}
