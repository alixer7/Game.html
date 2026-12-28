using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    /// <summary>Render material identifiers. The Unity layer and the offline renderer map these to real materials.</summary>
    public enum Mat : byte
    {
        Asphalt, Wet, Dirt, Grass, Sand, Snow, Ice, Polymer, Mag,
        /// <summary>Painted slope beside a road, and the big tiles of a platform. The last two that use the road shader.</summary>
        Bank, Plate,
        Curb,
        Concrete, PanelLight, PanelDark, PanelAccent, Steel, Glass,
        LightAccent, LightWhite, Decal, Sign, Screen, Rubber, Pad, Hazard,
        Rock, Terrain, Foliage, Bark, Facade, Fabric, FoliageCard, Holo, Water, Cloud, Street, Corrugated, CarPaint, CarTrim, CarGlass, CarLight, CarDecal,
        /// <summary>Slope of a stand with its spectators, and the lawn of the arena.</summary>
        Crowd, Lawn,
        /// <summary>Water in a basin of the road, and water that falls.</summary>
        Pool, Fall,
        /// <summary>Columns of cooled lava.</summary>
        Basalt,
        Count
    }

    public enum EdgeKind : byte
    {
        /// <summary>Painted edge and slab side: nothing stops the car.</summary>
        Open,
        /// <summary>Another road continues here at the same height, so no edge is built at all.</summary>
        None,
        /// <summary>Low raised curb.</summary>
        Curb,
        /// <summary>Solid barrier.</summary>
        Wall,
        /// <summary>Posts and beams. Collides like a low wall, reads as light and fast.</summary>
        Rail,
        /// <summary>Tall transparent panels.</summary>
        Glass,
        /// <summary>The road surface curls up into a slope or a rideable wall, with or without something on its rim.</summary>
        Quarter,
        /// <summary>Road laid on terrain: a strip of ground falls away from the edge.</summary>
        Shoulder
    }

    public enum BodyKind : byte
    {
        /// <summary>Road with a girder underneath.</summary>
        Slab,
        /// <summary>Road that lies on the land.</summary>
        Ground,
        Thin,
        /// <summary>Flat plate, equally tidy from below. The only body that may have holes.</summary>
        Deck,
        /// <summary>The road is a painted part of the ground, which is shaped to it.</summary>
        Land,
        /// <summary>A way across open ground. Nothing is built.</summary>
        Trace
    }

    [Serializable]
    public struct EdgeDef
    {
        public EdgeKind Kind;
        /// <summary>Barrier height, quarter pipe radius, or width of the kerb in front of a shoulder.</summary>
        public double Size;
        /// <summary>Quarter pipe sweep in degrees.</summary>
        public double Angle;
        /// <summary>Straight extension above the quarter pipe (m), or shoulder width.</summary>
        public double Extend;
        public Surf Surface;
        /// <summary>What stands on the rim of a quarter pipe (Open = nothing) and how high it is.</summary>
        public EdgeKind Rim;
        public double RimSize;
        /// <summary>Shown in the colour of the track instead of the look of its surface.</summary>
        public bool Painted;
        /// <summary>A slope that is the face of a bank of earth: the land comes up to its rim from behind.</summary>
        public bool Earth;

        public static readonly EdgeDef Open = new EdgeDef { Kind = EdgeKind.Open };
        public static readonly EdgeDef None = new EdgeDef { Kind = EdgeKind.None };
        public static readonly EdgeDef Curb = new EdgeDef { Kind = EdgeKind.Curb };
        public static readonly EdgeDef Rail = new EdgeDef { Kind = EdgeKind.Rail, Size = 1.0 };
        public static readonly EdgeDef Glass = new EdgeDef { Kind = EdgeKind.Glass, Size = 2.4 };
        public static EdgeDef Wall(double h = 1.1) { return new EdgeDef { Kind = EdgeKind.Wall, Size = h }; }
        public static EdgeDef Quarter(double radius, double angle, double extend, Surf s) { return new EdgeDef { Kind = EdgeKind.Quarter, Size = radius, Angle = angle, Extend = extend, Surface = s }; }
        /// <summary>
        /// Painted slope that climbs from the lane edge to a border: outside of a bend it carries whoever trusts it, inside it
        /// upsets whoever cuts too far. Width is measured along the slope.
        /// </summary>
        public static EdgeDef Bank(double angle = 30, double width = 3.4, EdgeKind rim = EdgeKind.Curb, double rimSize = 0, Surf s = Surf.Asphalt, double radius = 5)
        {
            double arc = Math.Min(radius * angle * DM.DEG, width);
            return new EdgeDef { Kind = EdgeKind.Quarter, Size = arc / (angle * DM.DEG), Angle = angle, Extend = width - arc, Surface = s, Rim = rim, RimSize = rimSize, Painted = s == Surf.Asphalt };
        }
        public EdgeDef Look(bool painted) { var e = this; e.Painted = painted; return e; }
        public EdgeDef With(EdgeKind rim, double size = 0) { var e = this; e.Rim = rim; e.RimSize = size; return e; }
        public static EdgeDef Shoulder(Surf s, double width = 3.0) { return new EdgeDef { Kind = EdgeKind.Shoulder, Extend = width, Surface = s }; }
        /// <summary>A flat kerb with open ground behind it: the inside of a corner that may be cut a little.</summary>
        public static EdgeDef Verge(Surf s, double width = 3.0, double kerb = 0.9) { return new EdgeDef { Kind = EdgeKind.Shoulder, Size = kerb, Extend = width, Surface = s }; }

        public bool Same(in EdgeDef o)
        {
            return Kind == o.Kind && Size == o.Size && Angle == o.Angle && Extend == o.Extend && Surface == o.Surface && Rim == o.Rim && RimSize == o.RimSize && Painted == o.Painted && Earth == o.Earth;
        }

        /// <summary>Length of the slope from the lane edge to the rim.</summary>
        public double Slope { get { return Kind == EdgeKind.Quarter ? Size * Angle * DM.DEG + Extend : 0; } }

        /// <summary>
        /// Point and normal of a quarter pipe in the plane of the cross-section, a metres up the slope. x counts from the lane
        /// edge outward. deploy folds it flat.
        /// </summary>
        /// <summary>How far a fully raised slope reaches sideways beyond the lane, with whatever stands on its rim.</summary>
        public double SlopeReach { get { DM.SinCos(Angle * DM.DEG, out double s, out double c); return Size * s + Extend * c + (Rim == EdgeKind.Open ? 0.1 : Rim == EdgeKind.Curb ? 0.82 : 0.6); } }
        /// <summary>The barrier that stands beside the road, on the lane edge or on the rim of a slope.</summary>
        public EdgeKind Fence { get { return Kind == EdgeKind.Quarter ? Rim : Kind; } }
        public double FenceSize { get { return Kind == EdgeKind.Quarter ? (RimSize > 0 ? RimSize : 1.0) : Size; } }
        public void OnSlope(double a, double deploy, out double x, out double y, out double nx, out double ny)
        {
            double q = Math.Max(deploy, 0.0005), arc = Size * Angle * DM.DEG, l = Math.Min(a, arc), ph = l / Size * q, r = Size / q;
            DM.SinCos(ph, out double sn, out double cs);
            x = r * sn; y = r * (1 - cs);
            if (a > arc) { x += (a - arc) * cs; y += (a - arc) * sn; }
            nx = -sn; ny = cs;
        }
    }

    /// <summary>One strip of road surface, sized relative to the other lanes.</summary>
    [Serializable]
    public struct LaneDef
    {
        public Surf Surface;
        public double Share;
        /// <summary>Shown as the tiles of a platform. Only the look changes.</summary>
        public bool Tiles;
        public LaneDef(Surf s, double share, bool tiles = false) { Surface = s; Share = share; Tiles = tiles; }
    }

    /// <summary>A sample along a road: frame plus interpolated cross-section parameters.</summary>
    public struct RNode
    {
        public double S;
        public V3 P, T, U, R;
        public double WL, WR;
        /// <summary>Height of the road edges above the centre line (m). Positive = bowl.</summary>
        public double Dish;
        /// <summary>Deployment of the quarter pipe edges and barrier heights, 0..1.</summary>
        public double QL, QR, HL, HR;
        /// <summary>Share of the width of a slope that is there, measured from the lane up.</summary>
        public double KL, KR;
        /// <summary>Metres over which the land on either side returns to its own shape.</summary>
        public double BL, BR;
        /// <summary>Lies in the land: the ground beside the lane can be driven on.</summary>
        public bool Open;
        /// <summary>Signed curvature in the road plane (1/m, positive = right), for signs, wear and the driver.</summary>
        public double Kh;
        /// <summary>Curvature towards the road normal (1/m, positive = compression).</summary>
        public double Kv;

        public Qd Rotation { get { return Qd.FromAxes(R, U, T); } }
        public V3 Point(double x, double y) { return P + R * x + U * y; }
    }

    /// <summary>
    /// The nodes of a road. They are looked at in place: one of them has 216 bytes, and an ordinary list copies all of them each time
    /// somebody wants to know a single number.
    /// </summary>
    public sealed class NodeList
    {
        private RNode[] _n = new RNode[1024]; private int _count;
        public int Count { get { return _count; } }
        public ref RNode this[int i] { get { if ((uint)i >= (uint)_count) throw new ArgumentOutOfRangeException(nameof(i)); return ref _n[i]; } }
        public void Add(in RNode n) { if (_count == _n.Length) Array.Resize(ref _n, _count * 2); _n[_count++] = n; }
        public Walk GetEnumerator() { return new Walk(this); }

        public struct Walk
        {
            private readonly NodeList _l; private int _i;
            internal Walk(NodeList l) { _l = l; _i = -1; }
            public bool MoveNext() { return ++_i < _l._count; }
            public ref RNode Current { get { return ref _l._n[_i]; } }
        }
    }

    public enum ReliefKind : byte
    {
        /// <summary>Waves across the road.</summary>
        Rollers,
        /// <summary>Humps set like a chessboard, with a winding valley between them.</summary>
        Moguls,
        /// <summary>The road tilts to one side, then to the other.</summary>
        Twist,
        /// <summary>A long hump that runs along the road.</summary>
        Ridge,
        /// <summary>Short ramps, each ending in a drop.</summary>
        Teeth,
        /// <summary>A shallow basin with a flat floor, filled with water.</summary>
        Basin
    }

    /// <summary>Unevenness laid over a stretch of road.</summary>
    public sealed class Relief
    {
        public ReliefKind Kind;
        public double S0, S1;
        /// <summary>Height in metres, negative for dips; length of one wave.</summary>
        public double H, Wave;
        /// <summary>Sideways range, NaN = the whole road including its edges.</summary>
        public double X0 = double.NaN, X1 = double.NaN;
        /// <summary>Moguls: distance between neighbouring rows of humps.</summary>
        public double Pitch = 4;

        /// <summary>Longest step between two rows of the mesh that still shows the shape.</summary>
        public double Step { get { return Kind == ReliefKind.Ridge ? 2.4 : Kind == ReliefKind.Basin ? 1.1 : DM.Clamp(Wave / 16, 0.22, 1.6); } }
        /// <summary>Basins: length of the ramps at both ends, how far below the road the water stands (share of the depth), and the part of a ramp that is dry.</summary>
        public const double Shore = 5, Level = 0.20, Dry = 0.29;

        /// <summary>Width of the slope towards the free road beside a hump on part of the road. Tall humps need a wide one, or they roll the car over.</summary>
        public double Flank { get { return Math.Min(Kind == ReliefKind.Basin ? 1.4 : Math.Max(1.4, 3 * Math.Abs(H) - 0.5), (X1 - X0) * 0.3); } }

        public double At(double s, double x, double wl, double wr)
        {
            if (s <= S0 || s >= S1) return 0;
            double u = (s - S0) / Wave, n = (S1 - S0) / Wave, h;
            switch (Kind)
            {
                case ReliefKind.Rollers: h = 0.5 - 0.5 * DM.Cos(u * DM.TAU); break;
                case ReliefKind.Moguls: h = (0.5 - 0.5 * DM.Cos(u * DM.TAU) * DM.Cos(DM.PI * x / Pitch)) * Ends(u, n, 0.5); break;
                case ReliefKind.Twist: h = DM.Sin(u * DM.TAU) * (x < 0 ? x / Math.Max(1, wl) : x / Math.Max(1, wr)) * Ends(u, n, 0.5); break;
                case ReliefKind.Teeth:
                {
                    double t = u - Math.Floor(u); const double k = 0.45;
                    h = (t < k ? t * t / (2 * k) : t - k * 0.5) / (1 - k * 0.5);
                    break;
                }
                case ReliefKind.Basin: h = Ends(s - S0, S1 - S0, Shore); break;
                default:
                {
                    double c = (X0 + X1) * 0.5, d = DM.Clamp((x - c) / Math.Max(0.1, (X1 - X0) * 0.5), -1, 1);
                    return H * (0.5 + 0.5 * DM.Cos(d * DM.PI)) * Ends(s - S0, S1 - S0, 9);
                }
            }
            if (!double.IsNaN(X0))
            {
                double m = Flank;
                h *= DM.Smooth(DM.Clamp01((x - X0) / m)) * DM.Smooth(DM.Clamp01((X1 - x) / m));
            }
            return H * h;
        }

        private static double Ends(double u, double n, double over) { return DM.Smooth(DM.Clamp01(u / over)) * DM.Smooth(DM.Clamp01((n - u) / over)); }
    }

    /// <summary>A rectangle in the road that is missing or has another surface.</summary>
    public sealed class Zone
    {
        public bool Hole;
        public double S0, S1, X0, X1;
        /// <summary>Height of the ground below a hole in a platform that lies on the land.</summary>
        public double Pit;
        public Surf Surface;
        public bool Tiles;
    }

    public sealed class Span
    {
        public int I0, I1;
        public LaneDef[] Lanes;
        public EdgeDef Left, Right;
        public BodyKind Body;
        /// <summary>Interior height of a tunnel cover, 0 = open sky.</summary>
        public double Tunnel;
        public int Style;
        /// <summary>Roads in the ground: the terrace they run on, and whether their lanes are left unpainted.</summary>
        public Sheet On; public bool Bare;
        /// <summary>Held by a building beside it: the scenery puts no supports under it.</summary>
        public bool Carried;
        /// <summary>Built, but lying on the ground: the land comes up to its edges and stays just below it.</summary>
        public bool Low;
        /// <summary>Lies on or in the land, with no space below it.</summary>
        public bool Grounded { get { return Body == BodyKind.Ground || Body == BodyKind.Land || Body == BodyKind.Trace || Low; } }
    }

    public enum GateKind : byte { Start, Checkpoint, Finish }

    public sealed class Gate
    {
        public GateKind Kind;
        /// <summary>Gates sharing a group count as the same checkpoint (parallel routes).</summary>
        public int Group;
        public Pose Pose;
        public double HalfWidth = 10, Height = 14;
        /// <summary>The space in which a car takes the gate: everything one can drive on beside the lane, up to the rim of the walls.</summary>
        public double Wide = 14, Top = 14;
        /// <summary>A gate on open land: its posts stand on the ground, this far to either side of the route. 0 = as wide as the road.</summary>
        public double Left, Right;
        public Road Road;
        public double S;
        /// <summary>Distance along the reference route.</summary>
        public double Progress;
        /// <summary>Speed of a clean start from here (km/h). Has to be enough for whatever comes next. Where the engine is off it must not be more than that, or going back would pay.</summary>
        public double Launch;
        /// <summary>Speed the road was built for here (km/h).</summary>
        public double Planned;
        public bool Visual = true;
    }

    /// <summary>A word of advice at a place of the track, shown on the first runs. The icon says where: "slide", "brake" and "restart" stand beside the control they are about.</summary>
    public sealed class Tip
    {
        public Road Road; public double S, Distance; public string Text, Icon;
    }

    public enum PadKind : byte { Boost, Super, Coast, Reset }

    public sealed class Pad
    {
        public PadKind Kind;
        public Pose Pose;
        public double HalfWidth, HalfLength;
        /// <summary>Where it lies, for drawing it along the road surface.</summary>
        public Road Road; public double S, X;
        /// <summary>Works like a gate: across the whole road, up to the rim of its walls.</summary>
        public bool Gate; public double Wide, Top;
    }

    /// <summary>Volume of moving air. Accelerates the car while it is inside.</summary>
    public sealed class WindZone
    {
        public Pose Pose;
        public V3 Half;
        public V3 Accel;
    }

    public sealed class RouteLeg
    {
        public Road Road;
        public double S0, S1;
        /// <summary>Reference distance at S0 and S1.</summary>
        public double D0, D1;
    }

    /// <summary>An ordered way around the track. The first route is the reference for progress and splits.</summary>
    public sealed class Route
    {
        public string Name;
        public readonly List<RouteLeg> Legs = new List<RouteLeg>();
        public double Length;
    }
}
