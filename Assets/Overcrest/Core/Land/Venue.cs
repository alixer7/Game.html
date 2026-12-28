using System;

namespace Overcrest.Core
{
    /// <summary>
    /// What rises behind the wall of a stadium: the great bowl under its roof, a single stand with a wing over it, a grass bank with
    /// people on it, the building with the garages, the cut face of a quarry with people on its ledges, or nothing but the country.
    /// </summary>
    public enum Side : byte { Bowl, Stand, Bank, Pits, Open, Rock }

    /// <summary>The country around a stadium.</summary>
    public enum Vista : byte { None, Hills, Terraces, Peaks, Bay }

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

        /// <summary>The country around it. None: the bowl is closed and hides everything.</summary>
        public Vista Vista;
        /// <summary>Side wherever nothing else is put.</summary>
        public Side Rest = Side.Bank;
        private readonly System.Collections.Generic.List<(double from, double to, Side side)> _sides = new System.Collections.Generic.List<(double, double, Side)>();
        /// <summary>For a bay: directions of open water (x: compass degrees, z: half its width).</summary>
        public readonly System.Collections.Generic.List<V3> Seaward = new System.Collections.Generic.List<V3>();
        public Venue Sea(double towards, double half) { Seaward.Add(new V3(towards, 0, half)); return this; }
        /// <summary>True when the ring is made of different sides.</summary>
        public bool Shaped { get { return Vista != Vista.None; } }

        /// <summary>Puts a side between two directions seen from the middle, clockwise in degrees: 0 = north, 90 = east.</summary>
        public Venue Put(Side side, double from, double to) { while (to < from) to += 360; _sides.Add((from, to, side)); return this; }
        private readonly System.Collections.Generic.List<(double from, double to, double y, double soft)> _lifts = new System.Collections.Generic.List<(double, double, double, double)>();
        /// <summary>Between two directions the stadium stands on higher ground: wall, stands and the land in front of them begin at y. soft: degrees over which it gets there.</summary>
        public Venue Lift(double from, double to, double y, double soft = 14) { while (to < from) to += 360; _lifts.Add((from, to, y, soft)); return this; }
        /// <summary>Height of the ground at the wall in the direction of a point.</summary>
        public double Foot(double x, double z)
        {
            double f = Floor; if (_lifts.Count == 0) return f; double a = Compass(x, z);
            foreach (var l in _lifts) { double mid = (l.from + l.to) * 0.5, m = Math.Abs(((a - mid) % 360 + 540) % 360 - 180) - (l.to - l.from) * 0.5; if (m < l.soft) f = DM.Lerp(l.y, f, DM.Smooth(m / l.soft)); }
            return f;
        }
        /// <summary>The direction of a point seen from the middle. The corners lie at 45, 135 ... whatever the proportions.</summary>
        public double Compass(double x, double z) { double a = DM.Atan2((x - X) / A, (z - Z) / B) * DM.RAD2DEG; return a < 0 ? a + 360 : a; }
        public Side SideAt(double x, double z)
        {
            double a = Compass(x, z); for (int i = _sides.Count - 1; i >= 0; i--) { double q = a; while (q < _sides[i].from) q += 360; if (q <= _sides[i].to) return _sides[i].side; } return Rest;
        }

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
        public Ground Stadium(double halfX, double halfZ, Vista vista = Vista.None, double floor = 0, double square = 3) { return Stadium(halfX, halfZ, vista, floor, square, false); }
        private Ground Stadium(double halfX, double halfZ, Vista vista, double floor, double square, bool settled)
        {
            var v = Venue = new Venue { A = halfX, B = halfZ, Floor = floor, N = square, Tall = 1.2, Vista = vista }; var g = settled ? Shape((x, z) => _settled.At(x, z)) : Shape((x, z) => floor); g.Surface = Info.Theme == Theme.Snowbound ? Surf.Snow : Surf.Grass;
            g.Rim = (x, z, h) => { double d = v.Inside(x, z); return d >= 44 ? h : DM.Lerp(v.Foot(x, z), h, DM.Smooth((d - 14) / 30)); }; return g;
        }
    }
}
