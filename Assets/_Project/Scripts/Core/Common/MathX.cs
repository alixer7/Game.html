using Unity.Mathematics;

namespace Attrition.Simulation
{
    /// <summary>Small Burst-friendly math helpers shared by every simulation system.</summary>
    public static class MathX
    {
        public const float PI = 3.14159265358979f;
        public const float TwoPI = 6.28318530717959f;
        public const float Deg2Rad = 0.0174532925199433f;
        public const float Rad2Deg = 57.2957795130823f;
        public const float Gravity = 9.81f;

        /// <summary>Unit direction on the XZ plane for a yaw angle (0 = +Z, positive = clockwise seen from above, towards +X).</summary>
        public static float2 YawToDir(float yaw) => new float2(math.sin(yaw), math.cos(yaw));

        public static float DirToYaw(float2 dir) => math.atan2(dir.x, dir.y);

        public static float3 YawPitchToDir(float yaw, float pitch)
        {
            float cp = math.cos(pitch);
            return new float3(math.sin(yaw) * cp, math.sin(pitch), math.cos(yaw) * cp);
        }

        /// <summary>Wraps an angle to [-PI, PI].</summary>
        public static float WrapAngle(float a)
        {
            a = (a + PI) % TwoPI;
            if (a < 0f) a += TwoPI;
            return a - PI;
        }

        public static float AngleDelta(float from, float to) => WrapAngle(to - from);

        /// <summary>Rotates <paramref name="current"/> towards <paramref name="target"/> by at most maxDelta radians.</summary>
        public static float RotateTowards(float current, float target, float maxDelta)
        {
            float d = AngleDelta(current, target);
            if (math.abs(d) <= maxDelta) return target;
            return WrapAngle(current + math.sign(d) * maxDelta);
        }

        public static float MoveTowards(float current, float target, float maxDelta)
        {
            float d = target - current;
            if (math.abs(d) <= maxDelta) return target;
            return current + math.sign(d) * maxDelta;
        }

        /// <summary>Frame-rate independent exponential approach (1 - e^(-rate*dt)).</summary>
        public static float Damp(float current, float target, float rate, float dt)
            => math.lerp(current, target, 1f - math.exp(-rate * dt));

        /// <summary>Approximately normal-distributed value (sum of 3 uniforms) in [-1, 1] scaled, mean 0, sd ~0.33*scale.</summary>
        public static float NextGaussianish(ref Random rng, float scale)
            => (rng.NextFloat() + rng.NextFloat() + rng.NextFloat() - 1.5f) * (scale / 1.5f);

        /// <summary>Hash for stable per-entity seeds (never returns 0, as Unity.Mathematics.Random requires).</summary>
        public static uint Hash(uint a, uint b)
        {
            uint h = a * 0x9E3779B1u ^ (b + 0x7F4A7C15u) * 0x85EBCA77u;
            h ^= h >> 15; h *= 0x2C1B3C6Du; h ^= h >> 12; h *= 0x297A2D39u; h ^= h >> 15;
            return h == 0 ? 1u : h;
        }

        /// <summary>Squared distance from point p to segment ab, also returning the segment parameter.</summary>
        public static float PointSegmentDistSq(float3 p, float3 a, float3 b, out float t)
        {
            float3 ab = b - a;
            float len2 = math.lengthsq(ab);
            t = len2 > 1e-8f ? math.saturate(math.dot(p - a, ab) / len2) : 0f;
            float3 c = a + ab * t;
            return math.distancesq(p, c);
        }

        /// <summary>Ray vs capsule (segment p0-p1, radius r). Returns hit distance along ray or -1.</summary>
        public static float RayCapsule(float3 ro, float3 rd, float3 p0, float3 p1, float r)
        {
            // Based on the closed form from Inigo Quilez (capsule intersection), rd must be normalized.
            float3 ba = p1 - p0;
            float3 oa = ro - p0;
            float baba = math.dot(ba, ba);
            float bard = math.dot(ba, rd);
            float baoa = math.dot(ba, oa);
            float rdoa = math.dot(rd, oa);
            float oaoa = math.dot(oa, oa);
            float a = baba - bard * bard;
            float b = baba * rdoa - baoa * bard;
            float c = baba * oaoa - baoa * baoa - r * r * baba;
            float h = b * b - a * c;
            if (h >= 0f && a > 1e-9f)
            {
                float t = (-b - math.sqrt(h)) / a;
                float y = baoa + t * bard;
                if (y > 0f && y < baba) return t;
                float3 oc = (y <= 0f) ? oa : ro - p1;
                b = math.dot(rd, oc);
                c = math.dot(oc, oc) - r * r;
                h = b * b - c;
                if (h > 0f) return -b - math.sqrt(h);
            }
            else if (a <= 1e-9f)
            {
                // Ray parallel to the capsule axis: test end spheres.
                float t0 = RaySphere(ro, rd, p0, r);
                float t1 = RaySphere(ro, rd, p1, r);
                if (t0 < 0f) return t1;
                if (t1 < 0f) return t0;
                return math.min(t0, t1);
            }
            return -1f;
        }

        public static float RaySphere(float3 ro, float3 rd, float3 center, float r)
        {
            float3 oc = ro - center;
            float b = math.dot(oc, rd);
            float c = math.dot(oc, oc) - r * r;
            float h = b * b - c;
            if (h < 0f) return -1f;
            float t = -b - math.sqrt(h);
            return t >= 0f ? t : (-b + math.sqrt(h) >= 0f ? 0f : -1f);
        }
    }
}
