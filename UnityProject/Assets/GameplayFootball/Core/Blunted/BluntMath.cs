// Port of blunted2/src/base/math/bluntmath.{hpp,cpp}
// Original: written by bastiaan konings schuiling 2008 - 2014, public domain.
//
// PORTING RULES (see Core/PORTING_NOTES.md):
//  * Function names are kept identical to the C++ original (including lower-case ones)
//    so game code can be ported line-by-line with `using static BluntMath;`.
//  * libm overload rule (Android/libc++ semantics, see PORTING_NOTES.md):
//    an unqualified C++ call such as sin(x), sqrt(x), pow(x, y), atan2(y, x) whose arguments are
//    all float resolves to the FLOAT overload -> MathF.*. If any argument is double (e.g. Y / 2.0)
//    or an int exponent is used with pow (C++11 promotes pow(float, int) to double) -> Math.*.

using System;

namespace GameplayFootball.Blunted
{
    public static class BluntMath
    {
        // "you can never be too specific ;)"
        public const float pi = 3.1415926535897932384626433832795028841972f;

        public static float clamp(float value, float min, float max)
        {
            System.Diagnostics.Debug.Assert(max >= min);
            if (min > value) return min;
            if (max < value) return max;
            return value;
        }

        public static float NormalizedClamp(float value, float min, float max)
        {
            System.Diagnostics.Debug.Assert(max > min);
            float banana = clamp(value, min, max);
            banana = (banana - min) / (max - min);
            return banana;
        }

        public static float invsqrt(float fvalue)
        {
            return (float)(1.0 / MathF.Sqrt(fvalue));
        }

        public static bool sign(float n)
        {
            return n >= 0;
        }

        /// <summary>returns -1 or 1</summary>
        public static int signSide(float n)
        {
            return n >= 0 ? 1 : -1;
        }

        public static bool is_odd(int n)
        {
            return (n & 1) != 0;
        }

        public static int pot(int x)
        {
            int val = 1;
            while (val < x)
            {
                val *= 2;
            }
            return val;
        }

        public static float ModulateIntoRange(float min, float max, float value)
        {
            float step = max - min;
            float newValue = value;
            while (newValue < min) newValue += step;
            while (newValue > max) newValue -= step;
            return newValue;
        }

        /// <summary>make linear / into sined _/-</summary>
        public static float curve(float source, float bias = 1.0f)
        {
            return (MathF.Sin((source - 0.5f) * pi) * 0.5f + 0.5f) * bias +
                   source * (1.0f - bias);
        }

        // ------------------------------------------------------------------ random

        // The original uses a process-global boost::mt19937 wrapped in uniform_real<float>.
        // We keep a process-global generator too (behaviour), but make it seedable so
        // tests and replays can be deterministic.
        static readonly object randMutex = new object();
        static readonly MersenneTwister19937 rng = new MersenneTwister19937();

        public static void randomseed()
        {
            randomseed((uint)DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        }

        public static void randomseed(uint seed)
        {
            lock (randMutex) rng.Seed(seed);
        }

        public static float random(float min, float max)
        {
            float stretch = max - min;
            float value;
            lock (randMutex)
            {
                value = min + (rng.NextUniformReal01() * stretch);
            }
            return value;
        }

        // fastrandom: LCG, process global (not thread safe, just like the original)
        public static uint fastrandseed;
        public static uint max_uint = uint.MaxValue;

        public static void fastrandomseed()
        {
            fastrandseed = (uint)DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            max_uint = uint.MaxValue;
        }

        public static float fastrandom(float min, float max)
        {
            float range = max - min;
            float tmp = (fastrandseed / (max_uint * 1.0f)) * range + min;
            fastrandseed = unchecked(214013U * fastrandseed + 2531011U);
            return tmp;
        }
    }

    /// <summary>
    /// Bit-compatible port of boost::mt19937 + boost::uniform_real&lt;float&gt;(0, 1)
    /// (boost::random::detail::generate_uniform_real for an integral engine).
    /// </summary>
    public sealed class MersenneTwister19937
    {
        const int n = 624, m = 397;
        const uint matrixA = 0x9908b0dfU, upperMask = 0x80000000U, lowerMask = 0x7fffffffU;
        readonly uint[] state = new uint[n];
        int index;

        public MersenneTwister19937(uint seed = 5489U) { Seed(seed); }

        public void Seed(uint seed)
        {
            state[0] = seed;
            for (int i = 1; i < n; i++)
            {
                unchecked { state[i] = 1812433253U * (state[i - 1] ^ (state[i - 1] >> 30)) + (uint)i; }
            }
            index = n;
        }

        public uint NextUInt()
        {
            if (index >= n) Twist();
            uint y = state[index++];
            y ^= y >> 11;
            y ^= (y << 7) & 0x9d2c5680U;
            y ^= (y << 15) & 0xefc60000U;
            y ^= y >> 18;
            return y;
        }

        void Twist()
        {
            for (int i = 0; i < n; i++)
            {
                uint y = (state[i] & upperMask) | (state[(i + 1) % n] & lowerMask);
                uint v = state[(i + m) % n] ^ (y >> 1);
                if ((y & 1U) != 0) v ^= matrixA;
                state[i] = v;
            }
            index = 0;
        }

        /// <summary>uniform float in [0, 1), boost semantics (float arithmetic, reject == 1).</summary>
        public float NextUniformReal01()
        {
            const float min = 0.0f, max = 1.0f;
            for (;;)
            {
                float numerator = (float)NextUInt(); // eng() - eng.min(), min == 0
                float divisor = (float)uint.MaxValue + 1.0f; // (max - min) + 1
                float result = numerator / divisor * (max - min) + min;
                if (result < max) return result;
            }
        }
    }
}
