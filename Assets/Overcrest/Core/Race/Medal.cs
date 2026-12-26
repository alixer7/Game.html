using System;

namespace Overcrest.Core
{
    /// <summary>
    /// Medals of a track. The apex is the best run the development driver has ever managed; it is no medal but the last thing
    /// left to beat. The crest leaves some room below it, more on the first tracks than on the last, and the other medals follow
    /// from the crest time.
    /// </summary>
    public static class Medal
    {
        public const int None = 0, BronzeTier = 1, SilverTier = 2, GoldTier = 3, CrestTier = 4;
        public const string Apex = "Apex";
        public const double Gold = 1.06, Silver = 1.19, Bronze = 1.45;
        public static readonly string[] Names = { "No medal", "Bronze", "Silver", "Gold", "Crest" };
        public static readonly uint[] Colours = { 0x5B6675, 0xD08A54, 0xC9D3DD, 0xFFC93C, 0x35E0D0 };

        /// <summary>Crest time as a multiple of the apex: 1.081 on the easiest tracks, 1.045 on the hardest.</summary>
        public static double Crest(int difficulty) { return 1.09 - 0.009 * DM.Clamp(difficulty, 1, 5); }

        /// <summary>Medal times are full tenths so that they are easy to remember.</summary>
        public static double Time(double crest, double factor) { return Math.Ceiling(crest * factor * 10 - 1e-9) / 10; }
        public static double Time(double crest, int tier) { return tier == CrestTier ? Math.Ceiling(crest * 1000 - 1e-6) / 1000 : Time(crest, tier == GoldTier ? Gold : tier == SilverTier ? Silver : Bronze); }

        public static int For(double time, double crest) { if (time <= 0 || crest <= 0) return None; for (int t = CrestTier; t > None; t--) if (time <= Time(crest, t) + 1e-9) return t; return None; }
    }
}
