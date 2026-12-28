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
            var spec = Land(); if (b.Open != null) Join(spec, b.Open, d.Ground);
            _land = new Terrain(spec, _field, d.Min, d.Max); d.Terrain = _land; d.Water = spec.Water; TrackBuilder.Step?.Invoke("land");
            if (d.Ground != null) { Field(d.Ground); if (b.Open != null) _land.Mesh(_m, b.Collision); else if (b.Venue != null && b.Venue.Shaped) _land.Mesh(_m, null); } else _land.Mesh(_m, b.Collision); if (Summits) new Terrain(CloudLand(), _field, d.Min, d.Max).Mesh(_m, null); TrackBuilder.Step?.Invoke("land mesh");
            if (_theme.Id == 5) CityBlocks();
            Pads(); Gates(); CornerBoards(); WallRibs(7.5, Mat.PanelDark); Girders(8, Mat.Steel); if (_theme.Arena) Stilts(44); else if (_theme.Id == 4) Supports(84, SkyMast); else Supports(30, Pier);
            TrackBuilder.Step?.Invoke("furniture"); Places(); TrackBuilder.Step?.Invoke("place"); if (_theme.Env.Night > 0) { d.Glow = GlowMap.Bake(d, b.Open != null && b.Open.Port ? new Func<double, double, double>(LandAt) : _land.At); TrackBuilder.Step?.Invoke("lanterns"); }
            if (d.Ground != null && (b.Open == null || double.IsNaN(spec.Water))) d.KillY = d.Min.y - 40; else if (!double.IsNaN(spec.Water)) d.KillY = spec.Water - 1.2; else d.KillY = d.Min.y - 40; if (Summits) d.KillY = CloudTop - 4;
        }

        /// <summary>
        /// Ties the race's own land and the wild land around it together. Both are drawn alike, and the squares of the one end exactly where
        /// those of the other begin.
        /// </summary>
        private void Join(LandSpec spec, OpenCountry open, Ground g)
        {
            spec.Cell = 5; spec.Margin = Math.Ceiling(spec.Margin / 10) * 10; spec.Soft = Math.Max(spec.Soft, open.Near * 0.8); spec.Solid = open.Reach + 50; g.Surface = _theme.Ground; g.LandMat = spec.Material; g.Seam = (int)Math.Round(spec.Cell / g.Cell); g.Sea = spec.Water;
            open.Distance = _field.Distance; spec.Ready = t => open.Wild = t.Wild; spec.Own = g.At; spec.Skip = g.Meshed;
        }

        /// <summary>Land that belongs to the track: meshed exactly, and driven on.</summary>
        private void Field(Ground g)
        {
            var w = _bowl; double r = 0; Func<double, double, bool> keep = null; double x0, z0, x1, z1;
            if (w != null) { x0 = w.X - w.A - 2; x1 = w.X + w.A + 2; z0 = w.Z - w.B - 2; z1 = w.Z + w.B + 2; r = 1 + 8 / Math.Min(w.A, w.B); keep = (x, z) => w.Reach(x, z) < r; }
            else { x0 = _d.Min.x - g.Margin; x1 = _d.Max.x + g.Margin; z0 = _d.Min.z - g.Margin; z1 = _d.Max.z + g.Margin; }
            LandLook look = null; var open = _b.Open; if (g.Afloat) g.Extent(20, ref x0, ref z0, ref x1, ref z1);
            else if (open != null)
            {
                double reach = open.Reach; x0 = _d.Min.x - reach - 20; x1 = _d.Max.x + reach + 20; z0 = _d.Min.z - reach - 20; z1 = _d.Max.z + reach + 20; keep = (x, z) => _field.Distance(x, z, reach + 40) < reach; var spec = _land.Spec; double sea = spec.Water;
                look = (double x, double z, double y, in V3 n, out F4 aux, out C32 colour) =>
                {
                    double dist = _field.Distance(x, z, 150); var w = spec.Paint != null ? spec.Paint(x, z, y, 1 - n.y, dist) : new F4(0, 0, 0, 0); if (spec.Soft > 0) w.w = spec.Verge(w, dist);
                    aux = new F4((float)(double.IsNaN(sea) ? 50 : y - sea), 0, 0, 0); colour = C32.From(w.x, w.y, w.z, w.w);
                };
            }
            g.Mesh(_m, _b.Collision, x0, z0, x1, z1, keep, look);
        }

        /// <summary>Height of the land, whichever kind it is.</summary>
        private double LandAt(double x, double z) { if (!double.IsNaN(_above)) return LandAt(x, z, _above); var g = _d.Ground; return g != null && g.Covers(x, z) && (_b.Open == null || g.Meshed(x, z)) ? g.At(x, z) : _land.At(x, z); }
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
                case 4: return Summits ? SummitLand() : CloudLand();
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
            var open = _b.Open; Func<double, double, double> ashore = open != null && open.Sea != null ? open.Inland : new Func<double, double, double>((x, z) => x - shore(z));
            return new LandSpec
            {
                Water = 0, Soft = 9,
                Height = (x, z, g, d) =>
                {
                    double follow = open != null ? g - 1 - 9 * N01(x, z, 120, sd) * DM.Smooth((d - open.Near) / 40) : g - 4 - 15 * N01(x, z, 120, sd) * DM.Smooth((d - 2) / 30);
                    // hills roll inland and rise to a ridge
                    double off = ashore(x, z), inland = off / 900; double rise = DM.Smooth((inland - 0.75) / 1.6);
                    double hills = 14 + 44 * N01(x, z, 340, sd + 5, 4) + rise * (60 + 300 * Noise.Ridged(x / 1500, z / 1500, 5, sd + 9));
                    double k = DM.Exp(-DM.Sq(d / (open != null ? 300 : 95))); double land = DM.Lerp(hills, follow, k);
                    // coast: cliffs with a talus, then the shelf
                    double c = off + 22 * Noise.Fbm(x / 60, z / 60, 3, sd + 3); double edge = DM.Smooth((c + 26) / 44);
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
            int sd = _seed; var open = _b.Open;
            return new LandSpec
            {
                Cutting = 1.7, Cell = 7.5, Soft = 10,
                Height = (x, z, g, d) =>
                {
                    if (open != null) return Badlands(open, x, z, d);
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

        /// <summary>Desert around a track in open country: the land it formed itself runs on into dunes, table mountains stand on it, canyons cut through it.</summary>
        private double Badlands(OpenCountry open, double x, double z, double d)
        {
            int sd = _seed; double level = open.Level(x, z), deep = open.Split ? open.Sunk(x, z) : 0, top = 1 - deep, off = DM.Smooth((d - open.Near) / 60), m = Noise.Fbm(x / 330, z / 330, 4, sd + 5);
            double butte = DM.SmoothStep(0.13, 0.17, m) * (40 + 60 * N01(x, z, 260, sd + 8) + DM.SmoothStep(0.25, 0.30, m) * 30) * DM.Smooth((d - open.Near - 30) / 60); butte = Math.Max(butte, open.Buttes(x, z));
            double farm = Noise.Fbm(x / 1500, z / 1500, 2, sd + 15) + 0.05 * Noise.Fbm(x / 300, z / 300, 2, sd + 16), far = DM.SmoothStep(0.02, 0.16, farm) * 170 * DM.Smooth((d - 420) / 600) + DM.SmoothStep(0.2, 0.33, farm) * 120 * DM.Smooth((d - 420) / 600);
            return level + (1.2 + 3.4 * off * top) * Noise.Billow(x / 90, z / 90, 3, sd + 2) - 1.5 * off - 5 * N01(x, z, 110, sd) * off * top + butte * top + far;
        }

        private LandSpec GlacierLand()
        {
            int sd = _seed; var open = _b.Open;
            return new LandSpec
            {
                Cutting = 1.3, Cell = 8, Soft = 10, Rough = 0.6,
                Height = (x, z, g, d) =>
                {
                    if (open != null) return Mountains(open, x, z, d);
                    double follow = g - 3.5 - 12 * N01(x, z, 100, sd) * DM.Smooth((d - 2) / 26);
                    double walls = DM.Smooth((d - 24) / 150) * (18 + 70 * N01(x, z, 240, sd + 5, 4));
                    double peaks = DM.Smooth((d - 90) / 900) * 640 * Noise.Ridged(x / 1150, z / 1150, 6, sd + 9) + DM.Smooth((d - 60) / 260) * (1 - DM.Smooth((d - 380) / 420)) * 60 * Noise.Ridged(x / 240, z / 240, 4, sd + 11);
                    return follow + walls + peaks + 1.6 * Noise.Fbm(x / 26, z / 26, 2, sd + 1);
                },
                Paint = (x, z, h, s, d) => { double ice = 0; if (open != null && open.Fallen(x, z, out ice) <= 0) ice = 0; return new F4((float)(DM.Clamp01(DM.Smooth((s - 0.12) / 0.12) * 0.7 + Noise.Fbm(x / 60, z / 60, 2, sd + 7) * 0.5 - 0.1) * (1 - ice)), (float)ice, 0, 0); }
            };
        }

        /// <summary>Mountains around a track in open country: slopes that rise from the snow it runs on, and peaks behind them.</summary>
        private double Mountains(OpenCountry open, double x, double z, double d)
        {
            int sd = _seed; double off = d - open.Near, walls = DM.Smooth(off / 170) * (14 + 62 * N01(x, z, 240, sd + 5, 4)), ribs = DM.Smooth((off - 30) / 260) * (1 - DM.Smooth((d - 380) / 420)) * 60 * Noise.Ridged(x / 240, z / 240, 4, sd + 11);
            return open.Level(x, z) + walls + ribs + DM.Smooth((off - 60) / 900) * 640 * Noise.Ridged(x / 1150, z / 1150, 6, sd + 9) + 1.6 * DM.Smooth(off / 30) * Noise.Fbm(x / 26, z / 26, 2, sd + 1);
        }

        private LandSpec CloudLand()
        {
            int sd = _seed; bool open = Summits; double y = open ? CloudTop - 18 : _d.Min.y - 26;
            var spec = new LandSpec
            {
                Material = Mat.Cloud, Cell = open ? 18 : 13, Margin = 420, Far = 7000, Collide = false, Clear = 14, Cutting = 0.6,
                Height = (x, z, g, d) =>
                {
                    double h = y + 34 * Noise.Billow(x / 210, z / 210, 4, sd) + 26 * Noise.Fbm(x / 700, z / 700, 3, sd + 3) - 14 + DM.Smooth((d - 300) / 1500) * 40 * Noise.Fbm(x / 1500, z / 1500, 2, sd + 5); if (!open) return h;
                    double under = CloudTop - h; return CloudTop - (under > 8 ? under : 64 / (16 - under)); // no billow reaches the lowest road
                },
                Paint = (x, z, h, s, d) => new F4((float)DM.Clamp01(1 - Noise.Billow(x / 210, z / 210, 4, sd) * 2.4), 0, 0, 0)
            };
            if (open) spec.Own = (x, z) => spec.Height(x, z, 0, 50); return spec; // clouds do not rise to meet a road
        }

        /// <summary>Whether this is the location above the clouds with real mountains in it.</summary>
        private bool Summits { get { return _theme.Id == 4 && _b.Open != null; } }
        private double CloudTop { get { return double.IsNaN(_b.Open.Clouds) ? _d.Min.y - 36 : _b.Open.Clouds; } }

        /// <summary>
        /// The tops of mountains that stand out of a sea of clouds. Around the race they are meadows with an edge; below it rock falls away
        /// into the white. Further out other summits rise, and on the horizon a range.
        /// </summary>
        private LandSpec SummitLand()
        {
            int sd = _seed; double top = CloudTop;
            return new LandSpec
            {
                Cell = 5, Soft = 10, Rough = 0.6, Far = 5200, Hidden = top - 34,
                Height = (x, z, g, d) =>
                {
                    double deep = top - 62 + 24 * Noise.Fbm(x / 90, z / 90, 3, sd + 2), m = Noise.Fbm(x / 300, z / 300, 4, sd + 5) - 0.10 * DM.Smooth((260 - d) / 160);
                    // lone summits: a plinth in the clouds, walls, a rounded top
                    double foot = DM.SmoothStep(0.05, 0.17, m), wall = DM.SmoothStep(0.13, 0.19, m), high = 34 + 96 * N01(x, z, 380, sd + 8) + 46 * DM.SmoothStep(0.19, 0.42, m);
                    double crag = Noise.Ridged(x / 96, z / 96, 3, sd + 6), lone = foot * (34 + 22 * crag) + wall * high * (0.62 + 0.62 * crag);
                    double range = DM.Smooth((d - 520) / 1500) * 940 * Noise.Ridged(x / 1250, z / 1250, 6, sd + 9);
                    return deep + Math.Max(lone * DM.Smooth((d - 70) / 60), range);
                },
                Paint = (x, z, h, s, d) =>
                {
                    double dry = DM.Clamp01(Noise.Fbm(x / 90, z / 90, 3, sd + 7) * 1.3 + 0.12 + DM.Smooth((h - top - 90) / 60) * 0.25), mist = DM.Smooth((top + 14 - h) / 20);
                    return new F4((float)(dry * (1 - 0.3 * mist)), 0, (float)(DM.Smooth((s - 0.10) / 0.16) * 0.8), 0);
                }
            };
        }

        private LandSpec CityLand()
        {
            double y = _d.Min.y - 12;
            return new LandSpec { Material = Mat.Street, Cell = 42, Margin = 420, Height = (x, z, g, d) => y, Collide = false, Paint = (x, z, h, s, d) => new F4(1, 1, 1, 1) };
        }
    }
}
