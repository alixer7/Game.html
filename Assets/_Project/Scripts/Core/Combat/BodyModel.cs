using Unity.Mathematics;

namespace Attrition.Simulation
{
    /// <summary>
    /// Analytic hit-zone model (capsules per stance, soldier-local space: x right, y up, z forward).
    /// Every bullet — fired by the player or by any AI at any distance — is tested against this same model,
    /// so hit results never depend on whether a soldier currently has a visual representation.
    /// The animated characters are authored to match these volumes (see ARCHITECTURE.md, "Hit zones").
    /// </summary>
    public static class BodyModel
    {
        public const int CapsuleCount = 11;

        public static void GetCapsule(Stance stance, int i, out float3 a, out float3 b, out float r, out BodyZone zone)
        {
            switch (stance)
            {
                case Stance.Crouched:
                    switch (i)
                    {
                        case 0: a = new float3(0, 1.12f, 0.12f); b = a; r = 0.115f; zone = BodyZone.Head; return;
                        case 1: a = new float3(0, 0.97f, 0.10f); b = new float3(0, 1.03f, 0.11f); r = 0.065f; zone = BodyZone.Neck; return;
                        case 2: a = new float3(0, 0.72f, 0.04f); b = new float3(0, 0.92f, 0.08f); r = 0.17f; zone = BodyZone.Thorax; return;
                        case 3: a = new float3(0, 0.55f, 0.02f); b = new float3(0, 0.70f, 0.03f); r = 0.15f; zone = BodyZone.Abdomen; return;
                        case 4: a = new float3(-0.09f, 0.47f, -0.02f); b = new float3(0.09f, 0.47f, -0.02f); r = 0.13f; zone = BodyZone.Pelvis; return;
                        case 5: a = new float3(-0.19f, 0.92f, 0.06f); b = new float3(-0.05f, 0.82f, 0.48f); r = 0.055f; zone = BodyZone.LeftArm; return;
                        case 6: a = new float3(0.19f, 0.92f, 0.06f); b = new float3(0.07f, 0.84f, 0.30f); r = 0.055f; zone = BodyZone.RightArm; return;
                        case 7: a = new float3(-0.11f, 0.45f, 0f); b = new float3(-0.13f, 0.50f, 0.42f); r = 0.085f; zone = BodyZone.LeftLeg; return;
                        case 8: a = new float3(-0.13f, 0.50f, 0.42f); b = new float3(-0.13f, 0.06f, 0.36f); r = 0.07f; zone = BodyZone.LeftLeg; return;
                        case 9: a = new float3(0.11f, 0.45f, 0f); b = new float3(0.15f, 0.30f, -0.30f); r = 0.085f; zone = BodyZone.RightLeg; return;
                        default: a = new float3(0.15f, 0.30f, -0.30f); b = new float3(0.15f, 0.06f, -0.38f); r = 0.07f; zone = BodyZone.RightLeg; return;
                    }
                case Stance.Prone:
                    switch (i)
                    {
                        case 0: a = new float3(0, 0.25f, 0.80f); b = a; r = 0.115f; zone = BodyZone.Head; return;
                        case 1: a = new float3(0, 0.20f, 0.62f); b = new float3(0, 0.22f, 0.68f); r = 0.065f; zone = BodyZone.Neck; return;
                        case 2: a = new float3(0, 0.18f, 0.25f); b = new float3(0, 0.18f, 0.52f); r = 0.16f; zone = BodyZone.Thorax; return;
                        case 3: a = new float3(0, 0.15f, 0.02f); b = new float3(0, 0.15f, 0.20f); r = 0.14f; zone = BodyZone.Abdomen; return;
                        case 4: a = new float3(-0.09f, 0.13f, -0.12f); b = new float3(0.09f, 0.13f, -0.12f); r = 0.12f; zone = BodyZone.Pelvis; return;
                        case 5: a = new float3(-0.20f, 0.18f, 0.50f); b = new float3(-0.06f, 0.22f, 0.95f); r = 0.055f; zone = BodyZone.LeftArm; return;
                        case 6: a = new float3(0.20f, 0.18f, 0.50f); b = new float3(0.08f, 0.20f, 0.75f); r = 0.055f; zone = BodyZone.RightArm; return;
                        case 7: a = new float3(-0.10f, 0.10f, -0.20f); b = new float3(-0.15f, 0.09f, -0.62f); r = 0.085f; zone = BodyZone.LeftLeg; return;
                        case 8: a = new float3(-0.15f, 0.09f, -0.62f); b = new float3(-0.20f, 0.08f, -1.05f); r = 0.07f; zone = BodyZone.LeftLeg; return;
                        case 9: a = new float3(0.10f, 0.10f, -0.20f); b = new float3(0.15f, 0.09f, -0.62f); r = 0.085f; zone = BodyZone.RightLeg; return;
                        default: a = new float3(0.15f, 0.09f, -0.62f); b = new float3(0.20f, 0.08f, -1.05f); r = 0.07f; zone = BodyZone.RightLeg; return;
                    }
                default: // standing
                    switch (i)
                    {
                        case 0: a = new float3(0, 1.63f, 0.04f); b = a; r = 0.115f; zone = BodyZone.Head; return;
                        case 1: a = new float3(0, 1.46f, 0.02f); b = new float3(0, 1.53f, 0.03f); r = 0.065f; zone = BodyZone.Neck; return;
                        case 2: a = new float3(0, 1.18f, 0f); b = new float3(0, 1.40f, 0f); r = 0.175f; zone = BodyZone.Thorax; return;
                        case 3: a = new float3(0, 0.98f, 0f); b = new float3(0, 1.14f, 0f); r = 0.15f; zone = BodyZone.Abdomen; return;
                        case 4: a = new float3(-0.09f, 0.88f, 0f); b = new float3(0.09f, 0.88f, 0f); r = 0.13f; zone = BodyZone.Pelvis; return;
                        case 5: a = new float3(-0.19f, 1.40f, 0f); b = new float3(-0.05f, 1.28f, 0.42f); r = 0.055f; zone = BodyZone.LeftArm; return;
                        case 6: a = new float3(0.19f, 1.40f, 0f); b = new float3(0.07f, 1.30f, 0.25f); r = 0.055f; zone = BodyZone.RightArm; return;
                        case 7: a = new float3(-0.10f, 0.86f, 0f); b = new float3(-0.11f, 0.48f, 0.02f); r = 0.085f; zone = BodyZone.LeftLeg; return;
                        case 8: a = new float3(-0.11f, 0.48f, 0.02f); b = new float3(-0.12f, 0.07f, 0f); r = 0.065f; zone = BodyZone.LeftLeg; return;
                        case 9: a = new float3(0.10f, 0.86f, 0f); b = new float3(0.11f, 0.48f, 0.02f); r = 0.085f; zone = BodyZone.RightLeg; return;
                        default: a = new float3(0.11f, 0.48f, 0.02f); b = new float3(0.12f, 0.07f, 0f); r = 0.065f; zone = BodyZone.RightLeg; return;
                    }
            }
        }

        /// <summary>Stance used for hit tests (target stance once a transition is half done; prone while incapacitated).</summary>
        public static Stance EffectiveStance(in SoldierKinematics k, in SoldierHealth h)
        {
            if (h.State == HealthState.Incapacitated) return Stance.Prone;
            if (k.Traversal != TraversalType.None) return Stance.Standing;
            return k.StanceBlend >= 0.5f ? k.TargetStance : k.Stance;
        }

        public static float EyeHeight(Stance s) => s == Stance.Standing ? 1.62f : s == Stance.Crouched ? 1.12f : 0.3f;
        public static float ChestHeight(Stance s) => s == Stance.Standing ? 1.3f : s == Stance.Crouched ? 0.85f : 0.2f;

        public static float3 EyePosition(in SoldierKinematics k, Stance s)
        {
            float3 p = k.Position;
            p.y += EyeHeight(s);
            if (s == Stance.Prone)
            {
                float2 f = MathX.YawToDir(k.AimYaw);
                p.x += f.x * 0.8f; p.z += f.y * 0.8f;
            }
            return p;
        }

        public static float3 ChestPosition(in SoldierKinematics k, Stance s)
        {
            float3 p = k.Position;
            p.y += ChestHeight(s);
            if (s == Stance.Prone)
            {
                float2 f = MathX.YawToDir(k.AimYaw);
                p.x += f.x * 0.4f; p.z += f.y * 0.4f;
            }
            return p;
        }

        /// <summary>Ray (normalized dir) vs soldier body. Returns distance along the ray or -1, and the zone hit.</summary>
        public static float Raycast(in SoldierKinematics k, Stance stance, float3 ro, float3 rd, float maxDist, out BodyZone zone)
        {
            zone = BodyZone.Thorax;
            // broad phase: bounding sphere
            float3 c = k.Position + new float3(0, stance == Stance.Standing ? 0.9f : stance == Stance.Crouched ? 0.6f : 0.2f, 0);
            float br = stance == Stance.Prone ? 1.25f : 1.0f;
            float3 oc = ro - c;
            float bproj = math.dot(oc, rd);
            float cc = math.dot(oc, oc) - br * br;
            if (cc > 0f && bproj > 0f) return -1f;
            if (bproj * bproj - cc < 0f) return -1f;

            float2 fwd = MathX.YawToDir(k.AimYaw);
            float3 F = new float3(fwd.x, 0, fwd.y);
            float3 R = new float3(fwd.y, 0, -fwd.x);
            float best = float.MaxValue;
            for (int i = 0; i < CapsuleCount; i++)
            {
                GetCapsule(stance, i, out float3 la, out float3 lb, out float r, out BodyZone z);
                float3 wa = k.Position + R * la.x + new float3(0, la.y, 0) + F * la.z;
                float3 wb = k.Position + R * lb.x + new float3(0, lb.y, 0) + F * lb.z;
                float t = MathX.RayCapsule(ro, rd, wa, wb, r);
                if (t >= 0f && t < best && t <= maxDist) { best = t; zone = z; }
            }
            return best == float.MaxValue ? -1f : best;
        }
    }
}
