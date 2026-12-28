using System;

namespace Overcrest.Core
{
    public static partial class Campaign
    {
        // Small measures with which the land of the Open Grounds is written.

        private static double Far(double x, double z, double ox, double oz) { return Math.Sqrt(DM.Sq(x - ox) + DM.Sq(z - oz)); }
        /// <summary>Direction of a point seen from another one, 0 to 360 degrees clockwise from north.</summary>
        private static double Turn(double x, double z, double ox, double oz) { double a = DM.Atan2(x - ox, z - oz) * DM.RAD2DEG; return a < 0 ? a + 360 : a; }
        /// <summary>1 between two directions, 0 outside; half way at the directions themselves.</summary>
        private static double Between(double a, double from, double to, double soft) { while (to < from) to += 360; double m = ((a - (from + to) * 0.5) % 360 + 540) % 360 - 180; return DM.Smooth(((to - from) * 0.5 - Math.Abs(m)) / soft + 0.5); }
        /// <summary>A wave across a way: 1 at a distance, 0 half its length before and behind it.</summary>
        private static double Crest(double s, double at, double half) { double u = Math.Abs(s - at) / half; return u >= 1 ? 0 : 1 - DM.Smooth(u); }
        /// <summary>A wave over a range of directions: 1 at its middle, 0 so many degrees beside it.</summary>
        private static double Wave(double a, double at, double half) { double u = Math.Abs(((a - at) % 360 + 540) % 360 - 180) / half; return u >= 1 ? 0 : 1 - DM.Smooth(u); }
        /// <summary>
        /// Drop of a landing hill d metres behind a lip that rises with the slope up. Every speed comes down on it at about the same small
        /// angle: hit, as a slope. It reaches the drop after far metres.
        /// </summary>
        private static double Soft(double d, double up, double hit, double far, double drop) { double c = (drop - (hit - up) * far) / (far * far); return c * d * d + (hit - up) * d; }
        /// <summary>Metres along and to the right of an axis.</summary>
        private static void Axis(double x, double z, double ox, double oz, double yaw, out double along, out double side) { DM.SinCos(yaw * DM.DEG, out double s, out double c); along = (x - ox) * s + (z - oz) * c; side = (x - ox) * c - (z - oz) * s; }
    }
}
