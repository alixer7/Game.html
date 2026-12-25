using System;

namespace Overcrest.Core
{
    /// <summary>Gradient noise and its usual combinations.</summary>
    public static class Noise
    {
        private static uint Hash(int x, int y, int z)
        {
            unchecked
            {
                uint h = (uint)x * 0x8DA6B343u ^ (uint)y * 0xD8163841u ^ (uint)z * 0xCB1AB31Fu;
                h ^= h >> 15; h *= 0x2C1B3C6Du; h ^= h >> 12; h *= 0x297A2D39u; h ^= h >> 15; return h;
            }
        }

        public static double Value(int x, int y, int z = 0) { return Hash(x, y, z) * (1.0 / 4294967296.0); }

        private static double Grad(uint h, double x, double y)
        {
            switch (h & 7)
            {
                case 0: return x + y; case 1: return x - y; case 2: return -x + y; case 3: return -x - y;
                case 4: return 1.4142135623730951 * x; case 5: return -1.4142135623730951 * x; case 6: return 1.4142135623730951 * y; default: return -1.4142135623730951 * y;
            }
        }

        private static double Grad3(uint h, double x, double y, double z)
        {
            switch (h % 12)
            {
                case 0: return x + y; case 1: return -x + y; case 2: return x - y; case 3: return -x - y;
                case 4: return x + z; case 5: return -x + z; case 6: return x - z; case 7: return -x - z;
                case 8: return y + z; case 9: return -y + z; case 10: return y - z; default: return -y - z;
            }
        }

        /// <summary>About -1..1.</summary>
        public static double At(double x, double y, int seed = 0)
        {
            int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y); double u = x - xi, v = y - yi;
            double su = DM.Smoother(u), sv = DM.Smoother(v);
            double a = Grad(Hash(xi, yi, seed), u, v), b = Grad(Hash(xi + 1, yi, seed), u - 1, v), c = Grad(Hash(xi, yi + 1, seed), u, v - 1), d = Grad(Hash(xi + 1, yi + 1, seed), u - 1, v - 1);
            return DM.Lerp(DM.Lerp(a, b, su), DM.Lerp(c, d, su), sv) * 0.98;
        }

        public static double At3(double x, double y, double z, int seed = 0)
        {
            int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y), zi = (int)Math.Floor(z); double u = x - xi, v = y - yi, w = z - zi;
            double su = DM.Smoother(u), sv = DM.Smoother(v), sw = DM.Smoother(w);
            double c00 = DM.Lerp(Grad3(Hash(xi, yi, zi + seed * 131), u, v, w), Grad3(Hash(xi + 1, yi, zi + seed * 131), u - 1, v, w), su);
            double c10 = DM.Lerp(Grad3(Hash(xi, yi + 1, zi + seed * 131), u, v - 1, w), Grad3(Hash(xi + 1, yi + 1, zi + seed * 131), u - 1, v - 1, w), su);
            double c01 = DM.Lerp(Grad3(Hash(xi, yi, zi + 1 + seed * 131), u, v, w - 1), Grad3(Hash(xi + 1, yi, zi + 1 + seed * 131), u - 1, v, w - 1), su);
            double c11 = DM.Lerp(Grad3(Hash(xi, yi + 1, zi + 1 + seed * 131), u, v - 1, w - 1), Grad3(Hash(xi + 1, yi + 1, zi + 1 + seed * 131), u - 1, v - 1, w - 1), su);
            return DM.Lerp(DM.Lerp(c00, c10, sv), DM.Lerp(c01, c11, sv), sw);
        }

        public static double Fbm(double x, double y, int octaves, int seed = 0, double gain = 0.5)
        {
            double s = 0, a = 1, n = 0;
            for (int i = 0; i < octaves; i++) { s += a * At(x, y, seed + i * 17); n += a; a *= gain; double t = x * 1.6 + y * 1.2; y = -x * 1.2 + y * 1.6; x = t + 13.7; }
            return s / n;
        }

        /// <summary>Sharp crests, 0..1.</summary>
        public static double Ridged(double x, double y, int octaves, int seed = 0)
        {
            double s = 0, a = 1, n = 0, prev = 1;
            for (int i = 0; i < octaves; i++)
            {
                double v = 1 - Math.Abs(At(x, y, seed + i * 17)); v *= v; s += a * v * prev; n += a; prev = DM.Clamp(v * 1.6, 0, 1); a *= 0.5;
                double t = x * 1.6 + y * 1.2; y = -x * 1.2 + y * 1.6; x = t + 5.3;
            }
            return s / n;
        }

        /// <summary>Round tops and sharp valleys, 0..1. Clouds and dunes.</summary>
        public static double Billow(double x, double y, int octaves, int seed = 0)
        {
            double s = 0, a = 1, n = 0;
            for (int i = 0; i < octaves; i++) { s += a * Math.Abs(At(x, y, seed + i * 17)); n += a; a *= 0.5; double t = x * 1.6 + y * 1.2; y = -x * 1.2 + y * 1.6; x = t + 9.1; }
            return s / n * 1.6;
        }
    }
}
