using System;

namespace Overcrest.Core
{
    /// <summary>
    /// A stadium as a place that is there before the track: a closed curve of stands around land that belongs to the race. The
    /// track is designed into it, instead of a bowl being fitted around a finished road.
    /// </summary>
    public sealed class Venue
    {
        /// <summary>Middle, half axes along x and z, and how square the curve is (2 = ellipse, 4 = nearly a rectangle).</summary>
        public double X, Z, A = 300, B = 240, N = 3;
        /// <summary>Height of the field at the foot of the stands, and by how much stands and roof are stretched upwards.</summary>
        public double Floor, Tall = 1.2;

        /// <summary>0 in the middle, 1 at the wall.</summary>
        public double Reach(double x, double z) { return DM.Pow(DM.Pow(Math.Abs(x - X) / A, N) + DM.Pow(Math.Abs(z - Z) / B, N), 1 / N); }
        /// <summary>Metres to the wall, positive inside. Exact enough near the wall.</summary>
        public double Inside(double x, double z)
        {
            double r = Reach(x, z); if (r < 1e-6) return Math.Min(A, B); double dx = Math.Abs(x - X), dz = Math.Abs(z - Z), gx = DM.Pow(dx / A / r, N - 1) / A, gz = DM.Pow(dz / B / r, N - 1) / B; return (1 - r) / Math.Sqrt(gx * gx + gz * gz);
        }
    }

    public sealed partial class TrackBuilder
    {
        /// <summary>The stadium around the track, null when one is fitted to it afterwards.</summary>
        public Venue Venue { get; private set; }

        /// <summary>
        /// Opens a stadium of its own size and begins the land in it. The first metres inside the wall stay level for the service
        /// road, whatever is formed further in.
        /// </summary>
        public Ground Stadium(double halfX, double halfZ, double floor = 0, double square = 3, double tall = 1.2)
        {
            var v = Venue = new Venue { A = halfX, B = halfZ, Floor = floor, N = square, Tall = tall }; var g = Shape((x, z) => floor); g.Surface = Surf.Grass;
            g.Rim = (x, z, h) => { double d = v.Inside(x, z); return d >= 44 ? h : DM.Lerp(floor, h, DM.Smooth((d - 14) / 30)); }; return g;
        }
    }
}
