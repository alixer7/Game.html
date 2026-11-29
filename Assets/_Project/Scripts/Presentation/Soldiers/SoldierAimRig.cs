using Attrition.Simulation;
using UnityEngine;

namespace Attrition.Presentation
{
    /// <summary>
    /// Procedural upper body of a third-person soldier, applied after the Animator (mocap locomotion) every frame:
    /// spine / head aim toward the simulated aim direction, the weapon shouldered along that direction (low ready
    /// when not engaging, port arms when sprinting, slung during traversal or treatment), both hands on the weapon
    /// with two-bone IK, fingers curled on the grips, reload and treatment hand timelines driven by the simulation's
    /// action progress, recoil and foot grounding on uneven terrain. Detail scales with the render tier and distance
    /// (Animation LOD): tier 1 skips fingers and feet.
    /// </summary>
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(Animator))]
    public sealed class SoldierAimRig : MonoBehaviour
    {
        public Transform WeaponHolder;
        public LayerMask GroundMask = ~0;
        public float FootRayHeight = 0.5f;

        // ---- inputs written by SoldierVisual each frame
        [System.NonSerialized] public float AimPitchDeg, AimYawOffsetDeg, Ads, ActionProgress, Speed, Breath;
        [System.NonSerialized] public ActionState Action;
        [System.NonSerialized] public TraversalType Traversal;
        [System.NonSerialized] public HealthState Health;
        [System.NonSerialized] public Stance Stance;
        [System.NonSerialized] public MoveMode Mode;
        [System.NonSerialized] public bool FullDetail, AnimatedThisFrame = true;

        Animator _anim;
        ArmRig _r, _l;
        Transform _hips, _spine, _chest, _upperChest, _neck, _head, _lThigh, _lCalf, _lFoot, _rThigh, _rCalf, _rFoot;
        WeaponModel _weapon;
        WeaponDefinition _def;
        float _recoil, _ready, _lastFire = -10f, _footL, _footR, _hipOffset;
        bool _valid;

        public WeaponModel Weapon => _weapon;

        void Awake()
        {
            _anim = GetComponent<Animator>();
            if (_anim == null || !_anim.isHuman) return;
            _r = ArmRig.FromHumanoid(_anim, true);
            _l = ArmRig.FromHumanoid(_anim, false);
            _hips = _anim.GetBoneTransform(HumanBodyBones.Hips);
            _spine = _anim.GetBoneTransform(HumanBodyBones.Spine);
            _chest = _anim.GetBoneTransform(HumanBodyBones.Chest);
            _upperChest = _anim.GetBoneTransform(HumanBodyBones.UpperChest);
            _neck = _anim.GetBoneTransform(HumanBodyBones.Neck);
            _head = _anim.GetBoneTransform(HumanBodyBones.Head);
            _lThigh = _anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg); _lCalf = _anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg); _lFoot = _anim.GetBoneTransform(HumanBodyBones.LeftFoot);
            _rThigh = _anim.GetBoneTransform(HumanBodyBones.RightUpperLeg); _rCalf = _anim.GetBoneTransform(HumanBodyBones.RightLowerLeg); _rFoot = _anim.GetBoneTransform(HumanBodyBones.RightFoot);
            _valid = _r.Valid && _l.Valid && _spine != null && _head != null;
            if (WeaponHolder == null)
            {
                WeaponHolder = new GameObject("WeaponHolder").transform;
                WeaponHolder.SetParent(transform, false);
            }
        }

        public void SetWeapon(WeaponModel model, WeaponDefinition def)
        {
            _weapon = model; _def = def;
            if (_weapon != null) { _weapon.Capture(); _weapon.SetMag(Vector3.zero, Quaternion.identity, true); _weapon.SetBolt(0f); }
        }

        public void OnFire()
        {
            _recoil = 1f; _lastFire = Time.time;
            if (_weapon != null && FullDetail) _weapon.PlayShot(false);
        }

        SkinnedMeshRenderer[] _skins;

        bool AnyVisible()
        {
            if (_skins == null) _skins = GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < _skins.Length; i++) if (_skins[i] != null && _skins[i].isVisible) return true;
            return false;
        }

        void LateUpdate()
        {
            // relative bone edits are only valid on top of a freshly evaluated pose (tier-1 animators skip frames,
            // culled animators do not write bones at all)
            if (!_valid || !AnimatedThisFrame || !AnyVisible()) return;
            float dt = Time.deltaTime;
            _recoil = Mathf.MoveTowards(_recoil, 0f, dt * 9f);
            bool down = Health == HealthState.Incapacitated || Health == HealthState.Dead;
            if (down) { if (_weapon != null && _weapon.gameObject.activeSelf) _weapon.gameObject.SetActive(false); return; }
            if (_weapon != null && !_weapon.gameObject.activeSelf) _weapon.gameObject.SetActive(true);

            // ---- spine / head aim (distributed so the torso, not just the neck, follows the weapon)
            float pitch = Mathf.Clamp(AimPitchDeg, -70f, 70f);
            float yaw = Mathf.Clamp(AimYawOffsetDeg, -70f, 70f);
            Vector3 right = transform.right, up = transform.up;
            float prone = Stance == Stance.Prone ? 1f : 0f;
            RotateBone(_spine, yaw * 0.2f, pitch * 0.18f * (1f - prone), up, right);
            RotateBone(_chest, yaw * 0.25f, pitch * 0.22f * (1f - prone), up, right);
            RotateBone(_upperChest, yaw * 0.25f, pitch * 0.25f * (1f - prone), up, right);
            RotateBone(_neck, yaw * 0.15f, pitch * (0.12f + prone * 0.35f), up, right);
            RotateBone(_head, yaw * 0.15f, pitch * (0.1f + prone * 0.3f), up, right);

            if (_weapon == null || _def == null) return;
            bool traversal = Traversal == TraversalType.Vault || Traversal == TraversalType.Climb || Traversal == TraversalType.Ladder || Traversal == TraversalType.Drop;
            bool treating = Action == ActionState.Bandaging || Action == ActionState.Tourniquet || Action == ActionState.Morphine || Action == ActionState.TreatingOther;

            // ---- weapon pose
            Quaternion aim = Quaternion.LookRotation(transform.forward, up);
            aim = Quaternion.AngleAxis(yaw, up) * Quaternion.AngleAxis(-pitch, right) * aim;
            bool engaged = Ads > 0.3f || Time.time - _lastFire < 2.5f;
            _ready = Mathf.MoveTowards(_ready, engaged ? 1f : 0f, dt * 3f);
            Quaternion carry = aim;
            if (Mode == MoveMode.Sprint) carry = aim * Quaternion.Euler(35f, -45f, 25f);              // port arms
            else carry = Quaternion.Slerp(aim * Quaternion.Euler(28f, -12f, 0f), aim, _ready);       // low ready -> shouldered
            if (traversal || treating) carry = Quaternion.LookRotation(-up * 0.8f + transform.forward * 0.3f, transform.forward); // slung / hanging
            carry *= Quaternion.Euler(-_recoil * 4f, 0f, 0f);

            Vector3 shoulder = _r.Upper.position;
            Vector3 pocket = shoulder + right * -0.06f + up * -0.02f + transform.forward * 0.02f;
            if (Stance == Stance.Prone) pocket = shoulder + right * -0.12f + transform.forward * 0.05f;
            Vector3 butt = _weapon.ButtLocal;
            Vector3 wpos = pocket - carry * butt - carry * Vector3.forward * (_recoil * 0.03f);
            if (traversal || treating) wpos = _r.Hand.position + up * 0.05f - carry * (_weapon.GripR != null ? _weapon.transform.InverseTransformPoint(_weapon.GripR.position) : Vector3.zero);
            _weapon.transform.SetPositionAndRotation(wpos, carry);

            // ---- hands
            var wt = _weapon.transform;
            Quaternion rRot = _r.HandRotation(wt.TransformDirection(_def.RightFingers.normalized), wt.TransformDirection(_def.RightPalm.normalized));
            Quaternion lRot = _l.HandRotation(wt.TransformDirection(_def.LeftFingers.normalized), wt.TransformDirection(_def.LeftPalm.normalized));
            Vector3 rTarget = _weapon.GripR != null ? _weapon.GripR.position : wt.position;
            Vector3 lTarget = _weapon.GripL != null ? _weapon.GripL.position : wt.position + wt.forward * 0.3f;
            float lWeight = traversal ? 0f : 1f;
            bool lFree = false;
            float p = Mathf.Clamp01(ActionProgress);
            if (Action == ActionState.Reloading && _def.Reload != ReloadStyle.Shells && _def.Reload != ReloadStyle.Rounds)
            {
                Vector3 mag = _weapon.SeatedMagWorld;
                Vector3 pouch = (_hips != null ? _hips.position : transform.position + up) + transform.forward * 0.12f - right * 0.12f + up * 0.12f;
                float toMag = Bump(p, 0.05f, 0.2f, 0.3f, 0.45f), toPouch = Bump(p, 0.35f, 0.5f, 0.55f, 0.75f), seat = Bump(p, 0.6f, 0.72f, 0.82f, 0.95f);
                lTarget = Vector3.Lerp(Vector3.Lerp(Vector3.Lerp(lTarget, mag, toMag), pouch, toPouch), mag, seat);
                bool inHand = (p > 0.22f && p < 0.5f) || (p > 0.58f && p < 0.8f);
                if (inHand) _weapon.SetMagWorld(lTarget, wt.rotation); else _weapon.SetMag(Vector3.zero, Quaternion.identity, p < 0.22f || p >= 0.8f);
                lFree = true;
            }
            else if (Action == ActionState.Reloading)
            {
                Vector3 port = _weapon.MagWell != null ? _weapon.MagWell.position : wt.position;
                Vector3 pouch = (_hips != null ? _hips.position : transform.position + up) + transform.forward * 0.15f - right * 0.1f + up * 0.1f;
                lTarget = Vector3.Lerp(pouch, port, Bump(Mathf.Repeat(p * 2f, 1f), 0.2f, 0.5f, 0.7f, 1f));
                lFree = true;
            }
            else if (treating)
            {
                Vector3 c = (_hips != null ? _hips.position : transform.position + up) + transform.forward * 0.25f + up * 0.05f;
                float a = p * Mathf.PI * 8f;
                lTarget = c - right * 0.06f;
                rTarget = c + right * 0.06f + (right * Mathf.Cos(a) + up * Mathf.Sin(a)) * 0.05f;
                lFree = true;
            }
            else if (Action == ActionState.UsingCrate || Action == ActionState.PickingUp)
            {
                lTarget = Vector3.Lerp(lTarget, transform.position + transform.forward * 0.5f + up * 0.35f, Bump(p, 0f, 0.3f, 0.7f, 1f));
                lFree = true;
            }
            else _weapon.SetMag(Vector3.zero, Quaternion.identity, true);

            if (!treating) _r.Reach(rTarget, rRot, _r.Upper.position - up * 0.35f + right * 0.3f - transform.forward * 0.1f, 1f);
            else _r.Reach(rTarget, _r.Hand.rotation, _r.Upper.position - up * 0.35f + right * 0.3f, 1f);
            _l.Reach(lTarget, lFree ? _l.Hand.rotation : lRot, _l.Upper.position - up * 0.4f - right * 0.3f, lWeight);

            if (FullDetail && AnimatedThisFrame)
            {
                _r.Curl(_def.RightCurl * 0.85f, 20f, _def.TriggerFingerCurl);
                if (!lFree) _l.Curl(_def.LeftCurl * 0.85f, 15f);
                GroundFeet(dt);
            }
        }

        static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }
        static float Bump(float p, float a, float b, float c, float d) => Smooth((p - a) / (b - a)) * (1f - Smooth((p - c) / (d - c)));

        static void RotateBone(Transform bone, float yawDeg, float pitchDeg, Vector3 up, Vector3 right)
        {
            if (bone == null) return;
            bone.rotation = Quaternion.AngleAxis(yawDeg, up) * Quaternion.AngleAxis(-pitchDeg, right) * bone.rotation;
        }

        /// <summary>Foot IK on uneven ground: raycast under each foot, lower the hips to the lower foot, re-solve the legs.</summary>
        void GroundFeet(float dt)
        {
            if (_lFoot == null || _rFoot == null || _hips == null || Stance == Stance.Prone || Traversal != TraversalType.None) return;
            float root = transform.position.y;
            float offL = FootOffset(_lFoot, root), offR = FootOffset(_rFoot, root);
            _footL = Mathf.Lerp(_footL, offL, 1f - Mathf.Exp(-dt * 12f));
            _footR = Mathf.Lerp(_footR, offR, 1f - Mathf.Exp(-dt * 12f));
            float hip = Mathf.Min(0f, Mathf.Min(_footL, _footR));
            _hipOffset = Mathf.Lerp(_hipOffset, hip, 1f - Mathf.Exp(-dt * 10f));
            if (Mathf.Abs(_hipOffset) < 0.002f && Mathf.Abs(_footL) < 0.002f && Mathf.Abs(_footR) < 0.002f) return;
            _hips.position += Vector3.up * _hipOffset;
            Vector3 fwd = transform.forward;
            Quaternion lRot = _lFoot.rotation, rRot = _rFoot.rotation;
            TwoBoneIK.Solve(_lThigh, _lCalf, _lFoot, _lFoot.position + Vector3.up * (_footL - _hipOffset), _lCalf.position + fwd, 1f);
            TwoBoneIK.Solve(_rThigh, _rCalf, _rFoot, _rFoot.position + Vector3.up * (_footR - _hipOffset), _rCalf.position + fwd, 1f);
            _lFoot.rotation = lRot; _rFoot.rotation = rRot;
        }

        float FootOffset(Transform foot, float rootY)
        {
            Vector3 p = foot.position;
            float ankle = p.y - rootY;  // animated ankle height above the root (keeps the stride lift)
            if (Physics.Raycast(new Vector3(p.x, rootY + FootRayHeight, p.z), Vector3.down, out var hit, FootRayHeight * 2.2f, GroundMask, QueryTriggerInteraction.Ignore))
                return Mathf.Clamp(hit.point.y - rootY, -0.3f, 0.3f) * Mathf.Clamp01(1f - ankle * 3f);
            return 0f;
        }
    }
}
