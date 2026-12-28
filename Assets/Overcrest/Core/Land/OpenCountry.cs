using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    /// <summary>
    /// Country without a stadium around it. Near the roads the land belongs to the race: it comes up to them on both sides and can
    /// be driven on. Further out it turns into the wild land of the location, with its cliffs, its rocks and its sea.
    /// </summary>
    public sealed class OpenCountry
    {
        /// <summary>Metres beside every road that are the race's own, and metres over which they turn into the wild land.</summary>
        public double Near = 34, Far = 46;
        /// <summary>A port: nothing but water around what the track builds itself.</summary>
        public bool Port;
        /// <summary>Height of the sea of clouds. Only the location above the clouds uses it; not given, it lies 36 metres below the lowest road.</summary>
        public double Clouds = double.NaN;
        /// <summary>So many metres at most the edge of the race's own land moves closer to a road here and there: spurs and coves instead of a parallel line.</summary>
        public double Ragged;
        /// <summary>Where the sea is, seen from above. Only locations with a shore use it.</summary>
        public Area Sea;

        private struct Brink { public Road Road; public double S0, S1, Near, Far; public int Side; }
        private readonly List<Brink> _brinks = new List<Brink>(); private const double Fade = 45;

        /// <summary>Height of the wild land at (x, z), so many metres away from the nearest road.</summary>
        internal Func<double, double, double, double> Wild;
        /// <summary>Metres from (x, z) to the nearest road, up to a limit.</summary>
        internal Func<double, double, double, double> Distance;

        /// <summary>Height of the land that has settled around the roads, canyons included, also far away from any road.</summary>
        internal Func<double, double, double> Level;
        private struct Rift { public Lattice Rim, Floor; public double Edge, Depth; public int Seed; public bool Built; }
        private struct Rise { public double X, Z, R, H; public int Seed; }
        private readonly List<Rift> _rifts = new List<Rift>(); private readonly List<Rise> _rises = new List<Rise>();

        /// <summary>
        /// A canyon. Roads inside the area form the land at its bottom, all others the land above; in between stand walls of rock with a
        /// ledge half way up. edge: metres from the rim to the foot of the wall.
        /// </summary>
        public OpenCountry Canyon(Area area, double edge = 17) { _rifts.Add(new Rift { Rim = new Lattice(area), Edge = edge, Seed = _rifts.Count * 7 + 3 }); return this; }
        /// <summary>A cutting that people have made, with plain slopes: a canal, a building pit, the way down to a station. edge: metres from its rim to the foot of the slope.</summary>
        public OpenCountry Cut(Area area, double edge) { _rifts.Add(new Rift { Rim = new Lattice(area, 2), Edge = edge, Built = true }); return this; }
        /// <summary>A cutting along a road whose floor lies level with the edges of the road all the way: beside a banked lane it lies low on the inside and high on the outside. beside: metres from the edges of the lane to the rim, edge: how many of them the slope takes.</summary>
        public OpenCountry Cut(Road road, double s0, double s1, double beside, double edge)
        {
            var area = Area.Along(road, s0, s1, beside, beside); double Bed(double x, double z) { if (!road.Plan.Nearest(x, z, s0, s1, 120, out RoadPlan.Spot p)) return road.Sample(s0).P.y; var n = road.Sample(DM.Clamp(p.S, s0, s1)); return n.P.y + n.R.y * DM.Clamp(p.Lat, -n.WL, n.WR); }
            _rifts.Add(new Rift { Rim = new Lattice(area, 2), Floor = new Lattice(area, 3, Bed), Edge = edge, Built = true }); return this;
        }
        /// <summary>Whether the floor of a cutting has been laid out at a place, and how high it lies.</summary>
        internal bool Floor(double x, double z, out double y) { foreach (var r in _rifts) if (r.Floor != null && r.Rim.At(x, z) < 0) { y = r.Floor.At(x, z); return true; } y = 0; return false; }
        /// <summary>A place where the land simply falls away by so many metres: a crevasse, a cirque below a ridge. No road runs at its bottom.</summary>
        public OpenCountry Chasm(Area area, double depth, double edge = 5) { _chasms.Add(new Rift { Rim = new Lattice(area), Edge = edge, Depth = depth, Seed = _chasms.Count * 9 + 4 }); return this; }
        private readonly List<Rift> _chasms = new List<Rift>();
        /// <summary>How deep the land lies below its surroundings at (x, z), and 0..1 how far down the wall that is.</summary>
        internal double Fallen(double x, double z, out double part)
        {
            part = 0; double most = 0; foreach (var r in _chasms)
            {
                double depth = -r.Rim.At(x, z); if (depth <= 0) continue; depth -= Math.Min(2, r.Edge * 0.1) * (1 + Noise.Fbm(x / 21, z / 21, 3, r.Seed)); double t = DM.Smooth(depth / r.Edge); if (t * r.Depth <= most) continue; most = t * r.Depth; part = t;
            }
            return most;
        }

        internal bool Split { get { return _rifts.Count > 0; } }
        /// <summary>Whether a place lies at the bottom of a canyon.</summary>
        internal bool Below(double x, double z) { foreach (var r in _rifts) if (r.Rim.At(x, z) < 0) return true; return false; }
        /// <summary>0 on the land above, 1 at the bottom of a canyon, and in between how far down its wall.</summary>
        internal double Sunk(double x, double z)
        {
            double most = 0; foreach (var r in _rifts)
            {
                double depth = -r.Rim.At(x, z); if (depth <= 0) continue; if (r.Built) { most = Math.Max(most, Slope(depth / r.Edge)); continue; } if (depth > r.Edge + 9) return 1; depth -= 1 + 2.5 * (1 + Noise.Fbm(x / 34, z / 34, 3, r.Seed)); double t = DM.Clamp01(depth / r.Edge);
                most = Math.Max(most, 0.46 * DM.Smooth(t / 0.36) + 0.10 * t + 0.44 * DM.Smooth((t - 0.60) / 0.40));
            }
            return most;
        }

        /// <summary>A plain slope from 0 to 1 with a rounded foot and rim.</summary>
        private static double Slope(double t) { const double E = 0.16; if (t <= 0) return 0; if (t >= 1) return 1; double k = 1 / (1 - E); return t < E ? k * t * t / (2 * E) : t > 1 - E ? 1 - k * (1 - t) * (1 - t) / (2 * E) : k * (t - E * 0.5); }

        /// <summary>A table mountain with steep walls out in the wild land.</summary>
        public OpenCountry Butte(double x, double z, double radius, double height) { _rises.Add(new Rise { X = x, Z = z, R = radius, H = height, Seed = _rises.Count * 5 + 11 }); return this; }
        internal double Buttes(double x, double z)
        {
            double most = 0; foreach (var r in _rises)
            {
                double dx = x - r.X, dz = z - r.Z, d = Math.Sqrt(dx * dx + dz * dz); if (d > r.R * 1.6) continue; double o = r.R * (1 + 0.42 * Noise.Fbm(x / (r.R * 0.9), z / (r.R * 0.9), 3, r.Seed)) - d; if (o <= -26) continue;
                most = Math.Max(most, r.H * (0.12 * DM.Smooth((o + 26) / 26) + 0.50 * DM.Smooth(o / 9) + 0.38 * DM.Smooth((o - r.R * 0.24) / 9)));
            }
            return most;
        }

        /// <summary>Metres from the outline of an area, negative inside, or any other value, worked out once in squares of a few metres: the land asks for it very often.</summary>
        private sealed class Lattice
        {
            private const double Around = 24; private readonly double Cell, _x0, _z0; private readonly int _nx, _nz; private readonly float[] _v;
            public Lattice(Area a, double cell = 4, Func<double, double, double> value = null)
            {
                value ??= (x, z) => Signed(a, x, z); Cell = cell; _x0 = _z0 = 1e9; double x1 = -1e9, z1 = -1e9; foreach (var p in a.Parts) { _x0 = Math.Min(_x0, p.X0 - Around); _z0 = Math.Min(_z0, p.Z0 - Around); x1 = Math.Max(x1, p.X1 + Around); z1 = Math.Max(z1, p.Z1 + Around); }
                _nx = (int)((x1 - _x0) / Cell) + 2; _nz = (int)((z1 - _z0) / Cell) + 2; _v = new float[_nx * _nz]; for (int j = 0; j < _nz; j++) for (int i = 0; i < _nx; i++) _v[j * _nx + i] = (float)value(_x0 + i * Cell, _z0 + j * Cell);
            }
            public double At(double x, double z)
            {
                double u = (x - _x0) / Cell, v = (z - _z0) / Cell; if (u < 0 || v < 0 || u >= _nx - 1 || v >= _nz - 1) return Around; int i = (int)u, j = (int)v, k = j * _nx + i; u -= i; v -= j;
                return (_v[k] * (1 - u) + _v[k + 1] * u) * (1 - v) + (_v[k + _nx] * (1 - u) + _v[k + _nx + 1] * u) * v;
            }
        }
        private static double Signed(Area a, double x, double z) { double best = 1e18; foreach (var p in a.Parts) best = Math.Min(best, p.At(x, z)); return best; }

        /// <summary>From here on no part of the land is the race's own any more, and nothing is driven on.</summary>
        public double Reach { get { return Near + Far + 8; } }

        /// <summary>
        /// Beside this stretch of road the race's own land ends after a few metres already: where the wild land lies deep below, that is
        /// a cliff. side: -1 left, 1 right.
        /// </summary>
        public OpenCountry Drop(Road road, double s0, double s1, int side, double near, double far) { _brinks.Add(new Brink { Road = road, S0 = s0, S1 = s1, Side = side, Near = near, Far = far }); return this; }

        /// <summary>
        /// Beside this stretch of road the race's own land goes on for so many metres, whatever lies there in the wild: room for a lake behind
        /// a dam, a terrace, a car park. near + far may not be more than what the country has.
        /// </summary>
        public OpenCountry Shelf(Road road, double s0, double s1, int side, double near, double far) { _shelves.Add(new Brink { Road = road, S0 = s0, S1 = s1, Side = side, Near = near, Far = far }); return this; }
        private readonly List<Brink> _shelves = new List<Brink>();

        /// <summary>0 on the race's own land, 1 in the wild.</summary>
        internal double Wildness(double x, double z, out double d)
        {
            d = Distance(x, z, Reach + 60); if (Ragged > 0 && d < Near + Far) d += Ragged * DM.Clamp01(0.5 + 1.1 * Noise.Fbm(x / 58, z / 58, 3, 19)); if (d >= Near + Far) return 1; double k = DM.Smooth((d - Near) / Far);
            foreach (var b in _shelves)
            {
                if (k <= 0 || !b.Road.Plan.Nearest(x, z, b.S0, b.S1, Reach + 30, out RoadPlan.Spot p)) continue; double over = b.Side * p.Lat - (b.Side < 0 ? p.WL : p.WR); if (over <= 0) continue;
                k = DM.Lerp(k, DM.Smooth((over - b.Near) / b.Far), DM.Smooth(Math.Min(p.S - b.S0, b.S1 - p.S) / 18));
            }
            foreach (var b in _brinks)
            {
                if (k >= 1 || !b.Road.Plan.Nearest(x, z, b.S0 - Fade, b.S1 + Fade, Reach + 30, out RoadPlan.Spot p)) continue; double over = b.Side * p.Lat - (b.Side < 0 ? p.WL : p.WR); if (over <= 0) continue;
                double t = DM.Smooth(Math.Min(p.S - b.S0 + Fade, b.S1 + Fade - p.S) / Fade); k = Math.Max(k, DM.Smooth((over - DM.Lerp(Near, b.Near, t)) / DM.Lerp(Far, b.Far, t)));
            }
            return k;
        }

        /// <summary>Metres from the shore, positive inland.</summary>
        public double Inland(double x, double z) { return Sea == null ? 1e6 : Signed(Sea, x, z); }
    }
}
