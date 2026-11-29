using UnityEngine;

namespace Attrition.Presentation
{
    /// <summary>
    /// Analytic two-bone IK (shoulder - elbow - wrist) with a pole target. Pure transform maths, no allocation:
    /// cheap enough for every visible near soldier and the first-person arms.
    /// </summary>
    public static class TwoBoneIK
    {
        public static void Solve(Transform upper, Transform lower, Transform end, Vector3 target, Vector3 pole, float weight)
        {
            if (weight <= 0.001f || upper == null || lower == null || end == null) return;
            Quaternion u0 = upper.rotation, l0 = lower.rotation;
            Vector3 a = upper.position, b = lower.position, c = end.position;
            float lab = (b - a).magnitude, lcb = (c - b).magnitude;
            if (lab < 1e-4f || lcb < 1e-4f) return;
            float lat = Mathf.Clamp((target - a).magnitude, Mathf.Abs(lab - lcb) + 1e-3f, lab + lcb - 1e-3f);

            // 1. elbow: open/close the interior angle so |wrist - shoulder| == |target - shoulder|
            Vector3 ba = a - b, bc = c - b;
            Vector3 bend = Vector3.Cross(ba, bc);
            if (bend.sqrMagnitude < 1e-8f) bend = Vector3.Cross(ba, pole - b);
            if (bend.sqrMagnitude < 1e-8f) bend = Vector3.Cross(ba, Vector3.up);
            float cur = Vector3.Angle(ba, bc);
            float want = Mathf.Acos(Mathf.Clamp((lab * lab + lcb * lcb - lat * lat) / (2f * lab * lcb), -1f, 1f)) * Mathf.Rad2Deg;
            lower.rotation = Quaternion.AngleAxis(want - cur, bend.normalized) * lower.rotation;

            // 2. swing the chain so the wrist lies on the shoulder -> target line
            c = end.position;
            upper.rotation = Quaternion.FromToRotation(c - a, target - a) * upper.rotation;

            // 3. twist around that line so the elbow points at the pole
            Vector3 n = (target - a).normalized;
            Vector3 eb = Vector3.ProjectOnPlane(lower.position - a, n);
            Vector3 ep = Vector3.ProjectOnPlane(pole - a, n);
            if (eb.sqrMagnitude > 1e-8f && ep.sqrMagnitude > 1e-8f)
                upper.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(eb, ep, n), n) * upper.rotation;

            if (weight < 0.999f)
            {
                upper.rotation = Quaternion.Slerp(u0, upper.rotation, weight);
                lower.rotation = Quaternion.Slerp(l0, lower.rotation, weight);
            }
        }
    }

    /// <summary>
    /// One arm of a rig (humanoid soldier or first-person arms). The hand frame (finger direction, palm normal,
    /// palm centre) is measured from the bind pose at start-up, so hand orientation targets are expressed in
    /// anatomical terms ("fingers forward, palm facing left") and never depend on how a DCC tool oriented the bones.
    /// </summary>
    public sealed class ArmRig
    {
        public Transform Upper, Lower, Hand;
        public readonly Transform[][] Fingers = new Transform[5][]; // thumb, index, middle, ring, little: proximal->distal
        public bool IsRight;
        Vector3 _fingersLocal, _palmLocal, _palmCenterLocal;
        Quaternion _frameLocalInv;
        public bool Valid => Upper != null && Lower != null && Hand != null && _valid;
        bool _valid;
        Transform[] _restBones;
        Quaternion[] _restLocal;

        /// <summary>Remembers the current local rotations (bind pose) of the arm and finger bones.</summary>
        public void CaptureRest()
        {
            var list = new System.Collections.Generic.List<Transform> { Upper, Lower, Hand };
            foreach (var chain in Fingers) if (chain != null) foreach (var t in chain) if (t != null) list.Add(t);
            list.RemoveAll(t => t == null);
            _restBones = list.ToArray();
            _restLocal = new Quaternion[_restBones.Length];
            for (int i = 0; i < _restBones.Length; i++) _restLocal[i] = _restBones[i].localRotation;
        }

        /// <summary>Restores the captured pose. Rigs without an Animator (first-person arms) call this every frame so
        /// relative operations (finger curl) never accumulate.</summary>
        public void ResetToRest()
        {
            if (_restBones == null) return;
            for (int i = 0; i < _restBones.Length; i++) _restBones[i].localRotation = _restLocal[i];
        }

        /// <param name="indexBase">index finger proximal bone</param><param name="middleBase">middle proximal</param><param name="littleBase">little proximal</param>
        public void Capture(Transform indexBase, Transform middleBase, Transform littleBase)
        {
            _valid = false;
            if (Hand == null || middleBase == null || indexBase == null || littleBase == null) return;
            Vector3 fingers = (middleBase.position - Hand.position).normalized;
            Vector3 side = (indexBase.position - littleBase.position).normalized;
            Vector3 palm = (IsRight ? Vector3.Cross(fingers, side) : Vector3.Cross(side, fingers)).normalized;
            _fingersLocal = Hand.InverseTransformDirection(fingers);
            _palmLocal = Hand.InverseTransformDirection(palm);
            float handLen = (middleBase.position - Hand.position).magnitude;
            _palmCenterLocal = Hand.InverseTransformPoint(Hand.position + fingers * handLen * 0.62f + palm * 0.022f);
            _frameLocalInv = Quaternion.Inverse(Quaternion.LookRotation(_fingersLocal, _palmLocal));
            _valid = true;
        }

        /// <summary>World hand rotation that points the fingers along <paramref name="fingers"/> with the palm facing <paramref name="palmNormal"/>.</summary>
        public Quaternion HandRotation(Vector3 fingers, Vector3 palmNormal) => Quaternion.LookRotation(fingers, palmNormal) * _frameLocalInv;

        /// <summary>Places the palm centre on <paramref name="grip"/> with the given orientation (arm IK + hand rotation).</summary>
        public void Reach(Vector3 grip, Quaternion handRotation, Vector3 pole, float weight)
        {
            if (!Valid || weight <= 0.001f) return;
            Vector3 wrist = grip - handRotation * Vector3.Scale(_palmCenterLocal, Hand.lossyScale);
            TwoBoneIK.Solve(Upper, Lower, Hand, wrist, pole, weight);
            Hand.rotation = weight >= 0.999f ? handRotation : Quaternion.Slerp(Hand.rotation, handRotation, weight);
        }

        /// <summary>Curls the fingers around a grip (rotation about the knuckle hinge axis, measured per joint).</summary>
        public void Curl(float fingers, float thumb, float indexScale = 1f)
        {
            if (!Valid) return;
            Vector3 f = Hand.TransformDirection(_fingersLocal), p = Hand.TransformDirection(_palmLocal);
            // AngleAxis(a, cross(u, v)) turns u toward v: this hinge turns the finger direction toward the palm side.
            // The palm normal already encodes handedness, so the same hinge works for both hands.
            Vector3 hinge = Vector3.Cross(f, p).normalized;
            for (int d = 1; d < 5; d++)
            {
                var chain = Fingers[d];
                if (chain == null) continue;
                float amount = fingers * (d == 1 ? indexScale : 1f);
                for (int j = 0; j < chain.Length; j++)
                    if (chain[j] != null) chain[j].rotation = Quaternion.AngleAxis(amount * (j == 0 ? 0.85f : 1f), hinge) * chain[j].rotation;
            }
            var th = Fingers[0];
            if (th != null)
                for (int j = 1; j < th.Length; j++)
                    if (th[j] != null) th[j].rotation = Quaternion.AngleAxis(thumb, IsRight ? f : -f) * th[j].rotation;
        }

        public static ArmRig FromHumanoid(Animator animator, bool right)
        {
            var r = new ArmRig { IsRight = right };
            r.Upper = animator.GetBoneTransform(right ? HumanBodyBones.RightUpperArm : HumanBodyBones.LeftUpperArm);
            r.Lower = animator.GetBoneTransform(right ? HumanBodyBones.RightLowerArm : HumanBodyBones.LeftLowerArm);
            r.Hand = animator.GetBoneTransform(right ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
            HumanBodyBones[] first = right
                ? new[] { HumanBodyBones.RightThumbProximal, HumanBodyBones.RightIndexProximal, HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightRingProximal, HumanBodyBones.RightLittleProximal }
                : new[] { HumanBodyBones.LeftThumbProximal, HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftLittleProximal };
            for (int d = 0; d < 5; d++)
                r.Fingers[d] = new[] { animator.GetBoneTransform(first[d]), animator.GetBoneTransform(first[d] + 1), animator.GetBoneTransform(first[d] + 2) };
            r.Capture(r.Fingers[1][0], r.Fingers[2][0], r.Fingers[4][0]);
            return r;
        }

        /// <summary>3ds Max Biped naming (Rocketbox): "Bip01 R UpperArm", "Bip01 R Finger2", "Bip01 R Finger21"...</summary>
        public static ArmRig FromBiped(Transform root, bool right)
        {
            string s = right ? "R" : "L";
            var r = new ArmRig { IsRight = right };
            r.Upper = Find(root, $"Bip01 {s} UpperArm"); r.Lower = Find(root, $"Bip01 {s} Forearm"); r.Hand = Find(root, $"Bip01 {s} Hand");
            for (int d = 0; d < 5; d++)
                r.Fingers[d] = new[] { Find(root, $"Bip01 {s} Finger{d}"), Find(root, $"Bip01 {s} Finger{d}1"), Find(root, $"Bip01 {s} Finger{d}2") };
            r.Capture(r.Fingers[1][0], r.Fingers[2][0], r.Fingers[4][0]);
            return r;
        }

        public static Transform Find(Transform root, string name)
        {
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var t = Find(root.GetChild(i), name);
                if (t != null) return t;
            }
            return null;
        }
    }

    /// <summary>Critically damped spring (frame-rate independent) used by the procedural weapon motion.</summary>
    public struct Spring3
    {
        public Vector3 Value, Velocity;
        public void Step(Vector3 target, float frequency, float damping, float dt)
        {
            // semi-implicit Euler on x'' = w^2 (target - x) - 2 z w x'
            float w = 2f * Mathf.PI * frequency;
            int steps = Mathf.Clamp(Mathf.CeilToInt(dt / 0.008f), 1, 8);
            float h = dt / steps;
            for (int i = 0; i < steps; i++)
            {
                Velocity += (w * w * (target - Value) - 2f * damping * w * Velocity) * h;
                Value += Velocity * h;
            }
        }
        public void Impulse(Vector3 v) => Velocity += v;
    }
}
