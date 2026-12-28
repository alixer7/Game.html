using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    /// <summary>
    /// One drivable sheet of ground: the open land, a terrace with walls, or a deck that floats above the rest. Sheets know their
    /// height everywhere, also beyond their own edge, so that the mesh can be cut exactly along it.
    /// </summary>
    public sealed class Sheet
    {
        /// <summary>Where it is. Null for the open land, which is everywhere else.</summary>
        public Area Area;
        /// <summary>Height before any road is carved into it.</summary>
        public Func<double, double, double> Base;
        public Surf Surface = Surf.Asphalt;
        /// <summary>Shown as the tiles of a platform.</summary>
        public bool Tiles;
        /// <summary>Direction of its pattern in degrees.</summary>
        public double Yaw;
        /// <summary>Above 0: a deck of this thickness with free space below. 0: solid down to the ground.</summary>
        public double Thick;
        public Mat Wall = Mat.Concrete;
        /// <summary>A coloured band along its upper edges.</summary>
        public bool Trim = true;

        internal readonly List<Ground.Run> Runs = new List<Ground.Run>();
        /// <summary>Earthwork right behind the end of a road that breaks off: which road, and whether it is its end or its start.</summary>
        internal Ground.Run Cut; internal bool CutEnd; internal Sheet Host;
        internal int Index;

        public Sheet Look(bool tiles, double yaw = 0) { Tiles = tiles; Yaw = yaw; return this; }
        public Sheet Walls(Mat m, bool trim = true) { Wall = m; Trim = trim; return this; }
    }

    /// <summary>A surface laid over part of the ground.</summary>
    public sealed class Paint
    {
        public Area Area; public Surf Surface; public bool Tiles; public double Yaw;
        /// <summary>No ground at all here: something else covers the place.</summary>
        public bool Void;
        /// <summary>Only on this sheet; null = on every solid one.</summary>
        public Sheet On;
        /// <summary>For the lanes of a road: which road and between which places, and the lane's share of the width.</summary>
        public Road Road; public double S0, S1, From, To = 1;
        /// <summary>For water: its level. Where the ground was raised above it later on, there is none.</summary>
        public double Level = double.NaN;
        internal const double Wet = 0.12;
    }

    /// <summary>Standing water: a basin in the land whose shore falls away evenly.</summary>
    public sealed class Pond { public Area Area; public double Level, Depth; /* the terrace that holds it, null = the land */ public Sheet On; }

    /// <summary>
    /// The land of a track as its designer forms it. Unlike the scenery around other tracks it is meant to be driven on: hills,
    /// terraces and basins are shaped first, then roads are carved into them with their banking and blend back into the slopes
    /// around, and every surface has an exact border. What the wheels feel and what the eye sees come from the same triangles.
    /// </summary>
    public sealed partial class Ground
    {
        public readonly TrackBuilder B;
        /// <summary>Edge of the smallest square of the mesh. Flat and evenly curved land uses squares up to eight times as long.</summary>
        public double Cell = 1.25;
        /// <summary>What the open land consists of.</summary>
        public Surf Surface { get { return Land.Surface; } set { Land.Surface = value; } }
        public readonly Sheet Land = new Sheet { Surface = Surf.Grass };
        /// <summary>In the order in which they lie on top of each other.</summary>
        public readonly List<Sheet> Sheets = new List<Sheet>();
        public readonly List<Paint> Paints = new List<Paint>();
        public readonly List<Pond> Ponds = new List<Pond>();
        /// <summary>Metres of land around the roads.</summary>
        public double Margin = 60;

        private sealed class Form { public double X0, Z0, X1, Z1; public Func<double, double, double, double> F; }
        private readonly List<Form> _forms = new List<Form>();
        private readonly Func<double, double, double> _shape;
        /// <summary>Applied after all other forms: ties the land to what surrounds it.</summary>
        public Func<double, double, double, double> Rim;

        /// <summary>shape gives the height of the untouched land at (x, z).</summary>
        /// <summary>What the scenery puts on the land: trees, rocks, landmarks, in the words of the track.</summary>
        public readonly List<Action<Scenery>> Works = new List<Action<Scenery>>();
        public Ground With(Action<Scenery> works) { Works.Add(works); return this; }

        public Ground(TrackBuilder b, Func<double, double, double> shape) { B = b; _shape = shape; Land.Base = Natural; Sheets.Add(Land); }

        // ---------------------------------------------------------------- forming the land

        private Ground Add(double x0, double z0, double x1, double z1, Func<double, double, double, double> f) { _forms.Add(new Form { X0 = x0, Z0 = z0, X1 = x1, Z1 = z1, F = f }); return this; }

        /// <summary>Any change of the height h at (x, z).</summary>
        public Ground Change(Func<double, double, double, double> f) { return Add(-1e9, -1e9, 1e9, 1e9, f); }

        /// <summary>A hill, or with a negative height a hollow. Its foot is an ellipse; top is the share of the radius that stays level.</summary>
        public Ground Hill(double x, double z, double rx, double rz, double height, double yaw = 0, double top = 0)
        {
            DM.SinCos(yaw * DM.DEG, out double s, out double c); double r = Math.Max(rx, rz);
            return Add(x - r, z - r, x + r, z + r, (px, pz, h) =>
            {
                double dx = px - x, dz = pz - z, u = (dx * c - dz * s) / rx, v = (dx * s + dz * c) / rz, q = Math.Sqrt(u * u + v * v);
                return q >= 1 ? h : h + height * (1 - DM.Smoother((q - top) / (1 - top)));
            });
        }

        /// <summary>A long ridge or, with a negative height, a valley between two points.</summary>
        public Ground Ridge(double x0, double z0, double x1, double z1, double halfWidth, double height, double top = 0)
        {
            double ex = x1 - x0, ez = z1 - z0, l2 = ex * ex + ez * ez; return Add(Math.Min(x0, x1) - halfWidth, Math.Min(z0, z1) - halfWidth, Math.Max(x0, x1) + halfWidth, Math.Max(z0, z1) + halfWidth, (px, pz, h) =>
            {
                double t = DM.Clamp01(((px - x0) * ex + (pz - z0) * ez) / l2), dx = px - x0 - ex * t, dz = pz - z0 - ez * t, q = Math.Sqrt(dx * dx + dz * dz) / halfWidth;
                return q >= 1 ? h : h + height * (1 - DM.Smoother((q - top) / (1 - top)));
            });
        }

        /// <summary>Draws the land inside an area to a height, or to a plane, with slopes of the given width around it.</summary>
        public Ground Level(Area a, double y, double slope) { return Level(a, (x, z) => y, slope); }
        public Ground Level(Area a, Func<double, double, double> y, double slope)
        {
            Box(a, slope, out double x0, out double z0, out double x1, out double z1);
            return Add(x0, z0, x1, z1, (x, z, h) => { double d = a.Outside(x, z); return d >= slope ? h : DM.Lerp(y(x, z), h, DM.Smooth(d / slope)); });
        }

        /// <summary>
        /// A pond. Its rim lies some centimetres above the water, the shore falls at 1 in 5 down to the depth. Shallow ones can be
        /// crossed at speed, in deep ones the race is over. on: the terrace whose floor holds it instead of the open land.
        /// </summary>
        public Pond Pond(Area a, double level, double depth, double around = 10, double rim = 0.25, double shore = 0.2, Sheet on = null)
        {
            Box(a, around, out double x0, out double z0, out double x1, out double z1);
            double Bed(double x, double z, double h) { double d = a.Outside(x, z); if (d >= around) return h; if (d > 0) return DM.Lerp(level + rim, h, DM.Smooth(d / around)); return level + rim - Math.Min(rim + depth, a.Depth(x, z) * shore); }
            if (on != null) { var floor = on.Base; on.Base = (x, z) => Bed(x, z, floor(x, z)); } else Add(x0, z0, x1, z1, Bed);
            var p = new Pond { Area = a.Grow(-rim / shore), Level = level, Depth = depth, On = on }; Ponds.Add(p); Paint(a.Grow(-(rim + 0.02) / shore), depth > 0.8 ? Surf.Deep : Surf.Water, on: on ?? Land).Level = level; return p;
        }

        private static void Box(Area a, double grow, out double x0, out double z0, out double x1, out double z1)
        {
            x0 = z0 = 1e9; x1 = z1 = -1e9; foreach (var p in a.Parts) { x0 = Math.Min(x0, p.X0 - grow); z0 = Math.Min(z0, p.Z0 - grow); x1 = Math.Max(x1, p.X1 + grow); z1 = Math.Max(z1, p.Z1 + grow); }
        }

        /// <summary>A plane through a point that climbs by so many degrees towards yaw.</summary>
        /// <summary>
        /// How far the ground has fallen d metres behind an edge when it falls like a car that leaves the edge at a speed: first along its
        /// flight, from a steepness in degrees on straight, and at last it runs out rounded, 'drop' metres below the edge. Fast cars touch
        /// down further along the straight part at nearly the same small angle.
        /// </summary>
        public static double Fall(double d, double kmh, double deg, double drop, double radius = 150)
        {
            if (d <= 0) return 0; double v = kmh / 3.6, g = 24.8, k = g / (2 * v * v), s = DM.Tan(deg * DM.DEG), at = s / (2 * k), y = d < at ? k * d * d : k * at * at + s * (d - at), w = Math.Min(s * s * radius * 0.5, drop * 0.5);
            return y < drop - w ? y : y > drop + w ? drop : y - DM.Sq(y - drop + w) / (4 * w);
        }

        public static Func<double, double, double> Plane(double x, double z, double y, double degrees, double yaw)
        {
            DM.SinCos(yaw * DM.DEG, out double s, out double c); double k = DM.Tan(degrees * DM.DEG); return (px, pz) => y + k * ((px - x) * s + (pz - z) * c);
        }

        // ---------------------------------------------------------------- built ground

        /// <summary>A terrace: solid, with walls wherever it stands above or below its surroundings.</summary>
        public Sheet Block(Area a, double y, Surf s = Surf.Asphalt) { return Block(a, (x, z) => y, s); }
        public Sheet Block(Area a, Func<double, double, double> y, Surf s = Surf.Asphalt) { var q = new Sheet { Area = a, Base = y, Surface = s }; Sheets.Add(q); return q; }
        /// <summary>A plate with free space below it.</summary>
        public Sheet Deck(Area a, double y, Surf s = Surf.Asphalt, double thick = 0.9) { return Deck(a, (x, z) => y, s, thick); }
        public Sheet Deck(Area a, Func<double, double, double> y, Surf s = Surf.Asphalt, double thick = 0.9) { var q = new Sheet { Area = a, Base = y, Surface = s, Thick = thick }; Sheets.Add(q); return q; }

        /// <summary>
        /// A ramp that begins level with the ground at (x, z) and climbs towards yaw. It bends upward over the first part and ends in
        /// a straight lip, from which cars fly.
        /// </summary>
        public Sheet Ramp(double x, double z, double y, double yaw, double width, double length, double height, Surf s = Surf.Asphalt, double curve = 0.6)
        {
            DM.SinCos(yaw * DM.DEG, out double sn, out double cs);
            return Block(Area.Box(x + sn * length * 0.5, z + cs * length * 0.5, width, length, yaw), (px, pz) =>
            {
                double u = ((px - x) * sn + (pz - z) * cs) / length, h = u <= 0 ? 0 : u < curve ? u * u / (2 * curve) : u - curve * 0.5; return y + height * h / (1 - curve * 0.5);
            }, s).Look(false, yaw);
        }

        /// <summary>Lays a surface over an area.</summary>
        public Paint Paint(Area a, Surf s, bool tiles = false, double yaw = 0, Sheet on = null) { var p = new Paint { Area = a, Surface = s, Tiles = tiles, Yaw = yaw, On = on }; Paints.Add(p); return p; }

        // ---------------------------------------------------------------- roads in the land

        /// <summary>A place on a run: middle, direction to the right, half widths, height and reach of the slope on both sides.</summary>
        internal struct Knot { public double S, X, Z, RX, RZ, WL, WR, YL, YR, BL, BR; }
        /// <summary>Whoever stands further from the middle of a few samples than the root of this is out of reach of all of them.</summary>
        internal struct Round { public double X, Z, Out; public const int Of = 8; }

        /// <summary>A stretch of road that is part of the ground, with samples for blending the land into it.</summary>
        internal sealed class Run
        {
            public Road Road; public double S0, S1; public Sheet Sheet;
            /// <summary>The ground breaks off at the beginning or the end, because the road goes on through the air or on a bridge.</summary>
            public bool BreakStart, BreakEnd;
            public Knot[] P; public Round[] B; public bool[] DL, DR; public double Step, X0, Z0, X1, Z1, Deep, Far; public RoadPlan.Line A, E; public double SlopeA, SlopeE;
        }

        /// <summary>A road that passes above the land; the land keeps below it.</summary>
        private struct Over { public double X, Z, RX, RZ, WL, WR, Y, Tilt, Room, Soft; }

        private readonly List<Over> _over = new List<Over>(); private Over[] _overs; private const double OverCell = 24; private readonly Dictionary<long, List<int>> _overMap = new Dictionary<long, List<int>>();
        /// <summary>Furthest distance at which a road still pulls the land towards it.</summary>
        private const double Reach = 84, Exact = 12;

        /// <summary>Height of the land before any road touches it.</summary>
        public double Natural(double x, double z)
        {
            double h = _shape != null ? _shape(x, z) : 0; for (int i = 0; i < _forms.Count; i++) { var f = _forms[i]; if (x >= f.X0 && x <= f.X1 && z >= f.Z0 && z <= f.Z1) h = f.F(x, z, h); }
            return Rim != null ? Rim(x, z, h) : h;
        }

        /// <summary>Height of the ground a road is laid over while it is being designed: land and terraces, but no other road.</summary>
        internal double Raw(double x, double z) { for (int i = Sheets.Count - 1; i > 0; i--) { var s = Sheets[i]; if (s.Thick <= 0 && s.Area.Has(x, z)) return s.Base(x, z); } return Natural(x, z); }

        internal V3 RawNormal(double x, double z, double e = 1.0) { return new V3(Raw(x - e, z) - Raw(x + e, z), 2 * e, Raw(x, z - e) - Raw(x, z + e)).Normalized; }
        /// <summary>The roads have been carved in; heights are final.</summary>
        public bool Ready { get; private set; }

        /// <summary>The uppermost solid sheet at a place.</summary>
        public Sheet Top(double x, double z) { for (int i = Sheets.Count - 1; i > 0; i--) { var s = Sheets[i]; if (s.Thick <= 0 && s.Area.Has(x, z)) return s; } return Land; }

        /// <summary>Height of the solid ground.</summary>
        public double At(double x, double z) { return Height(Top(x, z), x, z); }
        /// <summary>Like Top, but a plate with free space below it counts, too, when it lies at about the height asked for.</summary>
        public Sheet Near(double x, double z, double y) { for (int i = Sheets.Count - 1; i > 0; i--) { var s = Sheets[i]; if (s.Thick > 0 && s.Area.Has(x, z) && Math.Abs(Height(s, x, z) - y) < 5) return s; } return Top(x, z); }
        /// <summary>What wheels find on the ground at a place (not on a deck above it): paint, the terrace, the land or the floor of a pond.</summary>
        public Surf SurfaceAt(double x, double z)
        {
            var top = Top(x, z); var host = top.Host ?? top;
            for (int i = Paints.Count - 1; i >= 0; i--) { var p = Paints[i]; if ((p.On == null || p.On == host) && p.Area.Has(x, z) && (double.IsNaN(p.Level) || Height(top, x, z) < p.Level + Core.Paint.Wet)) return p.Surface; }
            if (host == Land && !double.IsNaN(Sea)) { double y = Height(Land, x, z); if (y < Sea - 0.5) return Surf.Deep; if (y < Sea - 0.06) return Surf.Water; if (y < Sea + Beach) return Surf.Sand; }
            return host.Surface;
        }
        public V3 NormalAt(double x, double z, double e = 0.4) { var s = Top(x, z); return new V3(Height(s, x - e, z) - Height(s, x + e, z), 2 * e, Height(s, x, z - e) - Height(s, x, z + e)).Normalized; }

        /// <summary>Height of one sheet, also outside its area.</summary>
        public double Height(Sheet s, double x, double z)
        {
            var host = s.Host ?? s; double h = host.Base(x, z); if (host == Land && _over.Count > 0) h = Below(x, z, h); return host.Runs.Count == 0 ? h : Carve(host, s, x, z, h);
        }

        private sealed class Scratch { public readonly RoadPlan.Spot[] Spots = new RoadPlan.Spot[12]; }
        [ThreadStatic] private static Scratch _scratch;

        private double Carve(Sheet host, Sheet self, double x, double z, double natural)
        {
            double sq = 0, sh = 0, sb = 0, sa = 0, ta = 0, near = 1e9; var tmp = _scratch ?? (_scratch = new Scratch());
            foreach (var r in host.Runs)
            {
                if (x < r.X0 || x > r.X1 || z < r.Z0 || z > r.Z1) continue; bool ext = self.Cut == r;
                // Past a break the last stretch of the road has no say, unless the earthwork behind the break itself is asked. The land
                // gives up the road half way under that earthwork, where nobody sees it, so that its own squares fit beyond the break.
                double from = r.S0, to = r.S1, past = (x - r.E.X) * r.E.FX + (z - r.E.Z) * r.E.FZ, before = -((x - r.A.X) * r.A.FX + (z - r.A.Z) * r.A.FZ);
                if (r.BreakEnd && past > (ext ? -1e-7 : -r.Deep * 0.5) && !(ext && self.CutEnd) && Near(r.E, x, z)) to = r.S1 - Reach - 6;
                if (r.BreakStart && before > (ext ? -1e-7 : -r.Deep * 0.5) && !(ext && !self.CutEnd) && Near(r.A, x, z)) from = r.S0 + Reach + 6;
                if (to <= from) continue; var at = r.P; int n = at.Length;
                for (int b = 0; b < r.B.Length; b++)
                {
                    ref Round o = ref r.B[b]; double ox = x - o.X, oz = z - o.Z; if (ox * ox + oz * oz > o.Out) continue;
                    for (int i = b * Round.Of, end = Math.Min(n, i + Round.Of); i < end; i++)
                    {
                        ref Knot k = ref at[i]; if (k.S < from || k.S > to) continue; double dx = x - k.X, dz = z - k.Z; if (dx * dx + dz * dz > (Reach + 40) * (Reach + 40)) continue;
                        double lat = DM.Clamp(dx * k.RX + dz * k.RZ, -k.WL, k.WR); dx -= k.RX * lat; dz -= k.RZ * lat; double d2 = dx * dx + dz * dz; if (d2 > Reach * Reach) continue;
                        double u = (lat + k.WL) / Math.Max(0.01, k.WL + k.WR), q = r.Step / ((d2 + 1) * (d2 + 1)); sq += q; sh += q * (k.YL + (k.YR - k.YL) * u); sb += q * (k.BL + (k.BR - k.BL) * u);
                    }
                }
                int c = r.Road.Plan.Collect(x, z, from, to, Exact + r.Far, tmp.Spots, 0);
                for (int i = 0; i < c; i++) { ref var p = ref tmp.Spots[i]; double over = p.Lat < 0 ? -p.Lat - p.WL : p.Lat - p.WR; double y = r.Road.GroundAt(p.S, p.Lat, over, out over); if (over >= Exact) continue; if (over > 0 && (p.Lat < 0 ? r.DL : r.DR)[(int)DM.Clamp((p.S - r.S0) / r.Step + 0.5, 0, n - 1)]) y -= Math.Min(0.25, over * 0.4); Take(y, over, ref sa, ref ta, ref near); }
                // the ends of the road
                if (past > 0 && to == r.S1) { double lat = (x - r.E.X) * r.E.RX + (z - r.E.Z) * r.E.RZ, side = lat < 0 ? -lat - r.E.WL : lat - r.E.WR, y = r.Road.GroundAt(r.S1, lat, side, out side), over = ext && self.CutEnd ? side : Math.Sqrt(past * past + DM.Sq(Math.Max(0, side))); if (over < Exact) Take(y + r.SlopeE * (ext && self.CutEnd ? past : Fade(past)), over, ref sa, ref ta, ref near); }
                if (before > 0 && from == r.S0) { double lat = (x - r.A.X) * r.A.RX + (z - r.A.Z) * r.A.RZ, side = lat < 0 ? -lat - r.A.WL : lat - r.A.WR, y = r.Road.GroundAt(r.S0, lat, side, out side), over = ext && !self.CutEnd ? side : Math.Sqrt(before * before + DM.Sq(Math.Max(0, side))); if (over < Exact) Take(y - r.SlopeA * (ext && !self.CutEnd ? before : Fade(before)), over, ref sa, ref ta, ref near); }
            }
            if (near <= 0) return ta / sa; if (sq <= 0) return natural;
            double far = DM.Pow(2 / DM.PI * sq, -1 / 3.0), t = sh / sq, dist = far;
            if (sa > 0) { double k = DM.Smooth((near - 2) / (Exact - 2)); t = DM.Lerp(ta / sa, t, k); dist = DM.Lerp(near, far, k); }
            // Slopes grow longer with the height they have to make up for, so that they stay drivable. Up to 4 metres means a wall.
            double blend = sb / sq, wide = Math.Min(Math.Max(blend, 2.3 * DM.Smooth((blend - 4) / 4) * Math.Abs(natural - t)), Reach - 8); return DM.Lerp(t, natural, DM.Smooth(dist / wide));
        }

        private static bool Near(in RoadPlan.Line l, double x, double z) { return Math.Abs((x - l.X) * l.RX + (z - l.Z) * l.RZ) < Reach + 30 && Math.Abs((x - l.X) * l.FX + (z - l.Z) * l.FZ) < Reach + 30; }
        private static double Fade(double d) { return 6 * (1 - DM.Exp(-d / 6)); }

        private static void Take(double h, double over, ref double sa, ref double ta, ref double near)
        {
            double a = over <= 0 ? 1 + over * over * 100 : DM.Pow(1 + over * over * 44, -1.5); sa += a; ta += a * h; if (over < near) near = over;
        }

        private double Below(double x, double z, double h)
        {
            int cx = (int)Math.Floor(x / OverCell), cz = (int)Math.Floor(z / OverCell); if (!_overMap.TryGetValue(((long)(cx + 100000) << 24) | (long)(cz + 100000), out var l)) return h; double top = 1e9, soft = 0.5; var overs = _overs; if (overs == null || overs.Length != _over.Count) _overs = overs = _over.ToArray();
            foreach (int k in l)
            {
                ref Over o = ref overs[k]; double dx = x - o.X, dz = z - o.Z, lat = DM.Clamp(dx * o.RX + dz * o.RZ, -o.WL, o.WR); dx -= o.RX * lat; dz -= o.RZ * lat; double e = Math.Sqrt(dx * dx + dz * dz), y = o.Y + o.Tilt * lat - o.Room + Math.Max(0, e - 1.5) * 0.9; if (y < top) { top = y; soft = o.Soft; }
            }
            if (top > 1e8) return h; double q = h - top; return q > soft ? top : q > -soft ? h - (q + soft) * (q + soft) / (4 * soft) : h;
        }

        // ---------------------------------------------------------------- once the roads are final

        /// <summary>Finds the roads that lie in the ground, prepares the slopes beside them and lays their lanes.</summary>
        public void Prepare(List<Road> roads)
        {
            foreach (var road in roads) road.Plan.At(0);
            var faults = new List<Sheet>();
            foreach (var road in roads)
            {
                for (int i = 0; i < road.Spans.Count; i++)
                {
                    if (road.SpanGap[i] || road.Spans[i].Body != BodyKind.Land && !road.Spans[i].Low) continue; int j = i; var on = road.Spans[i].On ?? Land;
                    while (j + 1 < road.Spans.Count && !road.SpanGap[j + 1] && (road.Spans[j + 1].Body == BodyKind.Land || road.Spans[j + 1].Low) && (road.Spans[j + 1].On ?? Land) == on) j++;
                    double s0 = road.Nodes[road.Spans[i].I0].S, s1 = road.Nodes[road.Spans[j].I1].S;
                    if (s1 - s0 > 0.5)
                    {
                        var r = Sampled(road, s0, s1, on); on.Runs.Add(r);
                        // Earth has to be piled up behind an edge in the open land; a roof simply ends, and keeps to the road until there.
                        r.BreakEnd = on == Land && j + 1 < road.Spans.Count && (road.SpanGap[j + 1] || road.Spans[j + 1].Body != BodyKind.Trace); r.BreakStart = on == Land && i > 0 && !road.SpanGap[i - 1] && road.Spans[i - 1].Body != BodyKind.Trace;
                        for (int k = i; k <= j; k++) { if (road.Spans[k].Low) Hollow(road, road.Spans[k], on); else Lanes(road, road.Spans[k], on); }
                    }
                    i = j;
                }
                Raised(road);
            }
            foreach (var s in Sheets) foreach (var r in s.Runs) { if (r.BreakEnd) faults.Add(Fault(r, true)); if (r.BreakStart) faults.Add(Fault(r, false)); }
            // Earthworks lie directly on the sheet they belong to.
            foreach (var f in faults) Sheets.Insert(Sheets.IndexOf(f.Host) + 1, f);
            for (int i = 0; i < Sheets.Count; i++) { Sheets[i].Index = i; Sheets[i].Area?.Prepare(); }
            foreach (var p in Paints) p.Area.Prepare(); foreach (var p in Ponds) p.Area.Prepare();
            Ready = true; foreach (var road in roads) road.LieOn(this);
        }

        private Run Sampled(Road road, double s0, double s1, Sheet on)
        {
            int n = Math.Max(2, (int)Math.Ceiling((s1 - s0) / 4) + 1);
            var r = new Run { Road = road, S0 = s0, S1 = s1, Sheet = on, P = new Knot[n], B = new Round[(n + Round.Of - 1) / Round.Of], DL = new bool[n], DR = new bool[n], Step = (s1 - s0) / (n - 1), X0 = 1e9, Z0 = 1e9, X1 = -1e9, Z1 = -1e9 };
            for (int i = 0; i < n; i++)
            {
                double s = s0 + (s1 - s0) * i / (n - 1); var l = road.Plan.At(s); var q = road.Sample(s); var k = new Knot { S = s, X = l.X, Z = l.Z, RX = l.RX, RZ = l.RZ, WL = l.WL, WR = l.WR, BL = q.BL, BR = q.BR };
                var sp = road.SpanAt(s, out _); r.DL[i] = sp.Left.Kind == EdgeKind.Quarter && !sp.Left.Earth; r.DR[i] = sp.Right.Kind == EdgeKind.Quarter && !sp.Right.Earth;
                k.YL = road.GroundAt(s, -l.WL, 0, out _); k.YR = road.GroundAt(s, l.WR, 0, out _); if (road.Rim(q, -1, out _, out double high, out double far)) { k.WL += far; k.YL = high; r.Far = Math.Max(r.Far, far); } if (road.Rim(q, 1, out _, out high, out far)) { k.WR += far; k.YR = high; r.Far = Math.Max(r.Far, far); }
                r.P[i] = k; double m = Math.Max(k.WL, k.WR) + Reach; r.X0 = Math.Min(r.X0, l.X - m); r.X1 = Math.Max(r.X1, l.X + m); r.Z0 = Math.Min(r.Z0, l.Z - m); r.Z1 = Math.Max(r.Z1, l.Z + m);
            }
            for (int b = 0; b < r.B.Length; b++)
            {
                int i0 = b * Round.Of, i1 = Math.Min(n, i0 + Round.Of); var o = new Round(); double reach = 0; for (int i = i0; i < i1; i++) { o.X += r.P[i].X / (i1 - i0); o.Z += r.P[i].Z / (i1 - i0); }
                for (int i = i0; i < i1; i++) { ref Knot k = ref r.P[i]; reach = Math.Max(reach, Math.Sqrt(DM.Sq(k.X - o.X) + DM.Sq(k.Z - o.Z)) + Math.Max(Math.Abs(k.WL), Math.Abs(k.WR))); } o.Out = DM.Sq(Reach + reach + 0.01); r.B[b] = o;
            }
            r.Deep = Math.Min(Cell * 4.5, (s1 - s0) * 0.45); r.A = road.Plan.At(s0); r.E = road.Plan.At(s1); double Rise(double s) { V3 t = road.Sample(s).T; return t.y / Math.Max(0.05, Math.Sqrt(t.x * t.x + t.z * t.z)); } r.SlopeA = Rise(s0); r.SlopeE = Rise(s1); return r;
        }

        /// <summary>Takes the ground away where the banks of earth beside a road stand on it.</summary>
        private void Hollow(Road road, Span sp, Sheet on)
        {
            for (int side = -1; side <= 1; side += 2) if ((side < 0 ? sp.Left : sp.Right).Earth) Paints.Add(new Paint { Area = Area.Slope(road, road.Nodes[sp.I0].S, road.Nodes[sp.I1].S, side, 0.24, -0.25), Void = true, On = on });
        }

        private void Lanes(Road road, Span sp, Sheet on)
        {
            if (sp.Bare) return; double s0 = road.Nodes[sp.I0].S, s1 = road.Nodes[sp.I1].S, total = 0, acc = 0; foreach (var l in sp.Lanes) total += l.Share;
            // Beside a wall that curves up the lane reaches a little under it, so that no other ground shows in the seam.
            double seamL = sp.Left.Kind == EdgeKind.Quarter ? 0.3 : 0, seamR = sp.Right.Kind == EdgeKind.Quarter ? 0.3 : 0;
            foreach (var l in sp.Lanes)
            {
                double f0 = acc / total; acc += l.Share; double f1 = acc / total; var last = Paints.Count > 0 ? Paints[Paints.Count - 1] : null;
                if (sp.Lanes.Length == 1 && seamL + seamR == 0 && last != null && last.Road == road && last.From == 0 && last.To == 1 && last.On == on && last.Surface == l.Surface && last.Tiles == l.Tiles && Math.Abs(last.S1 - s0) < 0.01) { last.S1 = s1; last.Area = Area.Lane(road, last.S0, s1, 0, 1); continue; }
                Paints.Add(new Paint { Area = Area.Lane(road, s0, s1, f0, f1, f0 == 0 ? seamL : 0, f1 > 0.9999 ? seamR : 0), Surface = l.Surface, Tiles = l.Tiles, On = on, Road = road, S0 = s0, S1 = s1, From = f0, To = f1 });
            }
            Hollow(road, sp, on);
            foreach (var z in road.Zones)
            {
                if (z.Hole || z.S0 < s0 - 0.01 || z.S0 >= s1 - 0.01) continue; var mid = road.Sample((z.S0 + z.S1) * 0.5); double w = mid.WL + mid.WR, a = DM.Clamp01((z.X0 + mid.WL) / w), b = DM.Clamp01((z.X1 + mid.WL) / w);
                Paints.Add(new Paint { Area = Area.Lane(road, z.S0, z.S1, a, b), Surface = z.Surface, Tiles = z.Tiles, On = on, Road = road, S0 = z.S0, S1 = z.S1, From = a, To = b });
            }
        }

        /// <summary>The strip of ground behind a break, wide enough to take in both slopes beside the road.</summary>
        private Sheet Fault(Run r, bool end)
        {
            var l = end ? r.E : r.A; double k = end ? 1 : -1; var s = new Sheet { Host = r.Sheet, Cut = r, CutEnd = end, Surface = r.Sheet.Surface, Yaw = r.Sheet.Yaw, Wall = r.Sheet.Wall, Trim = r.Sheet.Trim };
            double Wide(double side, double w) { for (double u = w + Reach; u > w; u -= 2) { double x = l.X + l.RX * side * u, z = l.Z + l.RZ * side * u; if (Math.Abs(Height(s, x, z) - Height(r.Sheet, x + l.FX * k * 1e-4, z + l.FZ * k * 1e-4)) > 0.01) return u + 2; } return w + 1; }
            double a = Wide(-1, l.WL), b = Wide(1, l.WR), deep = r.Deep; double[] P(double lat, double back) { return new[] { l.X + l.RX * lat - l.FX * k * back, l.Z + l.RZ * lat - l.FZ * k * back }; }
            var c = new List<double>(); c.AddRange(P(-a, 0)); c.AddRange(P(b, 0)); c.AddRange(P(b, deep)); c.AddRange(P(-a, deep)); s.Area = Area.Poly(c.ToArray()); s.Area.Prepare(); return s;
        }

        /// <summary>Notes where bridges and flight paths are, so that the land keeps below them.</summary>
        private void Raised(Road road)
        {
            for (int i = 0; i < road.Spans.Count; i++)
            {
                var sp = road.Spans[i]; if (road.SpanGap[i] || sp.Body == BodyKind.Land || sp.Body == BodyKind.Trace || sp.Low) continue; double last = -1e9;
                // Where the road goes over from the ground onto the bridge the land comes up to it, so that no wheel falls into a notch.
                bool Joins(int k) => k >= 0 && k < road.Spans.Count && !road.SpanGap[k] && (road.Spans[k].Body == BodyKind.Land || road.Spans[k].Body == BodyKind.Trace || road.Spans[k].Low);
                double sa = Joins(i - 1) ? road.Nodes[sp.I0].S : -1e9, sb = Joins(i + 1) ? road.Nodes[sp.I1].S : 1e9; double Off(double s) => 0.03 + 0.97 * DM.Smooth(Math.Min(s - sa, sb - s) / 6);
                for (int k = sp.I0; k <= sp.I1; k++) { var n = road.Nodes[k]; if (n.S - last < 1.8 && k != sp.I1) continue; last = n.S; if (n.U.y < 0.15) continue; double f = Math.Max(0.05, Math.Sqrt(n.R.x * n.R.x + n.R.z * n.R.z)); Note(new Over { X = n.P.x, Z = n.P.z, RX = n.R.x / f, RZ = n.R.z / f, WL = n.WL * f + 0.6, WR = n.WR * f + 0.6, Y = n.P.y + Math.Min(0, road.LowestAt(n)) * Off(n.S), Tilt = n.R.y / f, Room = 0.30 * Off(n.S) + 0.01, Soft = 0.5 * Off(n.S) }); }
            }
            // The land keeps below the path of the slowest car that is meant to make a leap, from the very edge of the lip on: a hill that reaches
            // a hand's breadth above it there would throw every car that is not fast enough to clear it.
            foreach (var j in road.Jumps)
            {
                var a = road.Sample(j.S0); var end = road.Sample(j.S1); V3 p = j.Lip, v = a.T * (j.MinKmh / 3.6); double along = 0.7, whole = Math.Max(4, V3.Dot(end.P - j.Lip, a.T)), done = 0;
                for (int n = 0; n < 400 && along < whole; n++)
                {
                    road.B.Ballistic(p, v, (along - done) / Math.Max(8, v.Length), out p, out v); done = along; double left = whole - along; V3 right = V3.Cross(V3.Up, v.Normalized).Normalized;
                    Note(new Over { X = p.x, Z = p.z, RX = right.x, RZ = right.z, WL = DM.Lerp(a.WL, end.WL, along / whole) + 2, WR = DM.Lerp(a.WR, end.WR, along / whole) + 2, Y = p.y, Tilt = 0, Room = 0.5 + 1.7 * DM.Smooth(Math.Min(along / 9, left / 12)), Soft = 0.25 }); along += along < 6 ? 1.5 : 3;
                }
            }
        }

        private void Note(in Over o)
        {
            int k = _over.Count; _over.Add(o); double m = Math.Max(o.WL, o.WR) + 22; int x0 = (int)Math.Floor((o.X - m) / OverCell), x1 = (int)Math.Floor((o.X + m) / OverCell), z0 = (int)Math.Floor((o.Z - m) / OverCell), z1 = (int)Math.Floor((o.Z + m) / OverCell);
            for (int i = x0; i <= x1; i++) for (int j = z0; j <= z1; j++) { long key = ((long)(i + 100000) << 24) | (long)(j + 100000); if (!_overMap.TryGetValue(key, out var l)) _overMap[key] = l = new List<int>(); l.Add(k); }
        }
    }
}
