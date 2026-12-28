using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    /// <summary>
    /// Turns bare roads into a place. Common track furniture is built here; every location adds its own land, buildings and
    /// plants in its part of the class.
    /// </summary>
    public sealed partial class Scenery : ITrackDresser
    {
        private readonly Theme _theme;
        private TrackBuilder _b; private TrackData _d; private MeshSet _m; private RoadField _field; private Terrain _land; private Rng _rng; private int _seed;

        public Scenery(Theme theme) { _theme = theme; }
        public Surf GroundSurface { get { return _theme.Ground; } }
        public C32 SignColour { get { return Accent; } }

        public void Dress(TrackBuilder b, TrackData d)
        {
            _b = b; _d = d; _m = b.Mesh; _seed = d.Info.Seed; _rng = new Rng(_seed); _field = new RoadField(b.Roads);
            var spec = Land();
            _land = new Terrain(spec, _field, d.Min, d.Max); d.Terrain = _land; d.Water = spec.Water; TrackBuilder.Step?.Invoke("land");
            if (d.Ground != null) { Field(d.Ground); if (b.Venue != null && b.Venue.Shaped) _land.Mesh(_m, null); } else _land.Mesh(_m, b.Collision); TrackBuilder.Step?.Invoke("land mesh");
            if (_theme.Id == 5) CityBlocks();
            Pads(); Gates(); CornerBoards(); WallRibs(7.5, Mat.PanelDark); Girders(8, Mat.Steel); if (_theme.Arena) Stilts(44); else if (_theme.Id == 4) Supports(84, SkyMast); else Supports(30, Pier);
            TrackBuilder.Step?.Invoke("furniture"); Places(); TrackBuilder.Step?.Invoke("place"); if (_theme.Env.Night > 0) { d.Glow = GlowMap.Bake(d, _land.At); TrackBuilder.Step?.Invoke("lanterns"); }
            if (d.Ground != null) d.KillY = d.Min.y - 40; else if (!double.IsNaN(spec.Water)) d.KillY = spec.Water - 1.2; else d.KillY = d.Min.y - 40;
        }

        /// <summary>Land that belongs to the track: meshed exactly, and driven on.</summary>
        private void Field(Ground g)
        {
            var w = _bowl; double r = 0; Func<double, double, bool> keep = null; double x0, z0, x1, z1;
            if (w != null) { x0 = w.X - w.A - 2; x1 = w.X + w.A + 2; z0 = w.Z - w.B - 2; z1 = w.Z + w.B + 2; r = 1 + 8 / Math.Min(w.A, w.B); keep = (x, z) => w.Reach(x, z) < r; }
            else { x0 = _d.Min.x - g.Margin; x1 = _d.Max.x + g.Margin; z0 = _d.Min.z - g.Margin; z1 = _d.Max.z + g.Margin; }
            g.Mesh(_m, _b.Collision, x0, z0, x1, z1, keep, null);
        }

        /// <summary>Height of the land, whichever kind it is.</summary>
        private double LandAt(double x, double z) { var g = _d.Ground; return g != null && g.Covers(x, z) ? g.At(x, z) : _land.At(x, z); }
        /// <summary>The same for something that stands at a height: on a plate, if one lies there.</summary>
        private double LandAt(double x, double z, double near) { var g = _d.Ground; return g != null && g.Covers(x, z) ? g.Height(g.Near(x, z, near), x, z) : _land.At(x, z); }
        private V3 LandNormal(double x, double z) { var g = _d.Ground; return g != null && g.Covers(x, z) ? g.NormalAt(x, z, 2) : _land.NormalAt(x, z); }

        /// <summary>Everything that belongs to one location only.</summary>
        private void Places()
        {
            switch (_theme.Id)
            {
                case 0: Coast(); break;
                case 1: Desert(); break;
                case 2: Alpine(); break;
                case 3: Harbor(); break;
                case 4: HighAir(); break;
                case 5: City(); break;
                default: Arena(); break;
            }
        }

        // ---------------------------------------------------------------- land

        private static double N01(double x, double z, double scale, int seed, int oct = 3) { return DM.Clamp01(Noise.Fbm(x / scale, z / scale, oct, seed) * 0.9 + 0.5); }

        private LandSpec Land()
        {
            switch (_theme.Id)
            {
                case 1: return MesaLand();
                case 2: return GlacierLand();
                case 3: return HarborLand();
                case 4: return CloudLand();
                case 5: return CityLand();
                case 0: return CoastLand();
                default: return ArenaLand();
            }
        }

        /// <summary>A headland that carries the road: meadows on top, white cliffs, a bay to the west and hills inland.</summary>
        private LandSpec CoastLand()
        {
            int sd = _seed; var min = _d.Min; var max = _d.Max; double cz = (min.z + max.z) * 0.5;
            Func<double, double> shore = z => min.x - 46 + 60 * Noise.Fbm(z / 260, 3.3, 3, sd) + 90 * DM.Exp(-DM.Sq((z - (min.z + (max.z - min.z) * 0.55)) / 150));
            return new LandSpec
            {
                Water = 0, Soft = 9,
                Height = (x, z, g, d) =>
                {
                    double follow = g - 4 - 15 * N01(x, z, 120, sd) * DM.Smooth((d - 2) / 30);
                    // hills roll inland and rise to a ridge
                    double inland = (x - shore(z)) / 900; double rise = DM.Smooth((inland - 0.75) / 1.6);
                    double hills = 14 + 44 * N01(x, z, 340, sd + 5, 4) + rise * (60 + 300 * Noise.Ridged(x / 1500, z / 1500, 5, sd + 9));
                    double k = DM.Exp(-DM.Sq(d / 95)); double land = DM.Lerp(hills, follow, k);
                    // coast: cliffs with a talus, then the shelf
                    double c = x - shore(z) + 22 * Noise.Fbm(x / 60, z / 60, 3, sd + 3); double edge = DM.Smooth((c + 26) / 44);
                    double shelf = -3.5 - 0.05 * Math.Max(0, -c) + 2.2 * Noise.Fbm(x / 40, z / 40, 2, sd + 4); shelf = Math.Max(shelf, -26);
                    double h = DM.Lerp(shelf, land, edge);
                    if (d > 60) { double isle = Noise.Fbm(x / 420, z / 420, 3, sd + 21); if (c < -260 && isle > 0.26) h = Math.Max(h, (isle - 0.26) * 420 * DM.Smooth((-c - 260) / 300)); }
                    return h;
                },
                Paint = (x, z, h, s, d) =>
                {
                    double beach = DM.Smooth((4.5 - h) / 3.0 + Noise.At(x / 18, z / 18, sd) * 0.4), dry = DM.Clamp01(Noise.Fbm(x / 70, z / 70, 3, sd + 7) * 1.4 + 0.25 + DM.Smooth((14 - d) / 12) * 0.35);
                    return new F4((float)dry, (float)beach, 0, 0);
                }
            };
        }

        private LandSpec MesaLand()
        {
            int sd = _seed;
            return new LandSpec
            {
                Cutting = 1.7, Cell = 7.5, Soft = 10,
                Height = (x, z, g, d) =>
                {
                    double follow = g - 3 - 13 * N01(x, z, 110, sd) * DM.Smooth((d - 2) / 24);
                    double dunes = 3.0 * Noise.Billow(x / 90, z / 90, 3, sd + 2);
                    double m = Noise.Fbm(x / 330, z / 330, 4, sd + 5), wall = DM.SmoothStep(0.10, 0.155, m);
                    double tall = 46 + 60 * N01(x, z, 260, sd + 8), step2 = DM.SmoothStep(0.24, 0.30, m) * 30;
                    double butte = wall * (tall + step2) * DM.Smooth((d - 26) / 60);
                    double farm = Noise.Fbm(x / 1500, z / 1500, 2, sd + 15) + 0.05 * Noise.Fbm(x / 300, z / 300, 2, sd + 16); double far = DM.SmoothStep(0.02, 0.16, farm) * 170 * DM.Smooth((d - 420) / 600) + DM.SmoothStep(0.2, 0.33, farm) * 120 * DM.Smooth((d - 420) / 600);
                    double floor = DM.Lerp(follow, g - 14, DM.Smooth((d - 40) / 160));
                    return floor + dunes + butte + far;
                },
                Paint = (x, z, h, s, d) => new F4((float)DM.Clamp01(Noise.Fbm(x / 80, z / 80, 3, sd + 7) * 1.5 + 0.35), (float)DM.Clamp01(DM.Smooth((s - 0.08) / 0.12) * 0.9 + DM.Smooth((10 - d) / 10) * 0.3), 0, 0)
            };
        }

        private LandSpec GlacierLand()
        {
            int sd = _seed;
            return new LandSpec
            {
                Cutting = 1.3, Cell = 8, Soft = 10, Rough = 0.6,
                Height = (x, z, g, d) =>
                {
                    double follow = g - 3.5 - 12 * N01(x, z, 100, sd) * DM.Smooth((d - 2) / 26);
                    double walls = DM.Smooth((d - 24) / 150) * (18 + 70 * N01(x, z, 240, sd + 5, 4));
                    double peaks = DM.Smooth((d - 90) / 900) * 640 * Noise.Ridged(x / 1150, z / 1150, 6, sd + 9) + DM.Smooth((d - 60) / 260) * (1 - DM.Smooth((d - 380) / 420)) * 60 * Noise.Ridged(x / 240, z / 240, 4, sd + 11);
                    return follow + walls + peaks + 1.6 * Noise.Fbm(x / 26, z / 26, 2, sd + 1);
                },
                Paint = (x, z, h, s, d) => new F4((float)DM.Clamp01(DM.Smooth((s - 0.12) / 0.12) * 0.7 + Noise.Fbm(x / 60, z / 60, 2, sd + 7) * 0.5 - 0.1), 0, 0, 0)
            };
        }

        private LandSpec CloudLand()
        {
            int sd = _seed; double y = _d.Min.y - 26;
            return new LandSpec
            {
                Material = Mat.Cloud, Cell = 13, Margin = 420, Far = 7000, Collide = false, Clear = 14, Cutting = 0.6,
                Height = (x, z, g, d) => y + 34 * Noise.Billow(x / 210, z / 210, 4, sd) + 26 * Noise.Fbm(x / 700, z / 700, 3, sd + 3) - 14 + DM.Smooth((d - 300) / 1500) * 40 * Noise.Fbm(x / 1500, z / 1500, 2, sd + 5),
                Paint = (x, z, h, s, d) => new F4((float)DM.Clamp01(1 - Noise.Billow(x / 210, z / 210, 4, sd) * 2.4), 0, 0, 0)
            };
        }

        private LandSpec CityLand()
        {
            double y = _d.Min.y - 12;
            return new LandSpec { Material = Mat.Street, Cell = 42, Margin = 420, Height = (x, z, g, d) => y, Collide = false, Paint = (x, z, h, s, d) => new F4(1, 1, 1, 1) };
        }
    }
}
