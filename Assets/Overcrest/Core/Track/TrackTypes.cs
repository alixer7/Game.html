using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    /// <summary>Render material identifiers. The Unity layer and the offline renderer map these to real materials.</summary>
    public enum Mat : byte
    {
        Asphalt, Wet, Dirt, Grass, Sand, Snow, Ice, Polymer, Mag, Curb,
        Concrete, PanelLight, PanelDark, PanelAccent, Steel, Glass,
        LightAccent, LightWhite, Decal, Sign, Screen, Rubber, Pad, Hazard,
        Rock, Terrain, Foliage, Bark, Facade, Fabric, FoliageCard, Holo, Water, Cloud, Street, Corrugated, CarPaint, CarTrim, CarGlass, CarLight, CarDecal,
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
        /// <summary>The road surface curls up into a rideable wall.</summary>
        Quarter,
        /// <summary>Road laid on terrain: a strip of ground falls away from the edge.</summary>
        Shoulder
    }

    public enum BodyKind : byte { Slab, Ground, Thin }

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

        public static readonly EdgeDef Open = new EdgeDef { Kind = EdgeKind.Open };
        public static readonly EdgeDef None = new EdgeDef { Kind = EdgeKind.None };
        public static readonly EdgeDef Curb = new EdgeDef { Kind = EdgeKind.Curb };
        public static readonly EdgeDef Rail = new EdgeDef { Kind = EdgeKind.Rail, Size = 1.0 };
        public static readonly EdgeDef Glass = new EdgeDef { Kind = EdgeKind.Glass, Size = 2.4 };
        public static EdgeDef Wall(double h = 1.1) { return new EdgeDef { Kind = EdgeKind.Wall, Size = h }; }
        public static EdgeDef Quarter(double radius, double angle, double extend, Surf s) { return new EdgeDef { Kind = EdgeKind.Quarter, Size = radius, Angle = angle, Extend = extend, Surface = s }; }
        public static EdgeDef Shoulder(Surf s, double width = 3.0) { return new EdgeDef { Kind = EdgeKind.Shoulder, Extend = width, Surface = s }; }
        /// <summary>A flat kerb with open ground behind it: the inside of a corner that may be cut a little.</summary>
        public static EdgeDef Verge(Surf s, double width = 3.0, double kerb = 0.9) { return new EdgeDef { Kind = EdgeKind.Shoulder, Size = kerb, Extend = width, Surface = s }; }

        public bool Same(in EdgeDef o) { return Kind == o.Kind && Size == o.Size && Angle == o.Angle && Extend == o.Extend && Surface == o.Surface; }
    }

    /// <summary>One strip of road surface, sized relative to the other lanes.</summary>
    [Serializable]
    public struct LaneDef
    {
        public Surf Surface;
        public double Share;
        public LaneDef(Surf s, double share) { Surface = s; Share = share; }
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
        /// <summary>Signed curvature in the road plane (1/m, positive = right), for signs, wear and the driver.</summary>
        public double Kh;
        /// <summary>Curvature towards the road normal (1/m, positive = compression).</summary>
        public double Kv;

        public Qd Rotation { get { return Qd.FromAxes(R, U, T); } }
        public V3 Point(double x, double y) { return P + R * x + U * y; }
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
    }

    public enum GateKind : byte { Start, Checkpoint, Finish }

    public sealed class Gate
    {
        public GateKind Kind;
        /// <summary>Gates sharing a group count as the same checkpoint (parallel routes).</summary>
        public int Group;
        public Pose Pose;
        public double HalfWidth = 10, Height = 14;
        public Road Road;
        public double S;
        /// <summary>Distance along the reference route.</summary>
        public double Progress;
        /// <summary>Speed of a clean start from here (km/h). Has to be enough for whatever comes next.</summary>
        public double Launch;
        public bool Visual = true;
    }

    public enum PadKind : byte { Boost, Super, Coast, Reset }

    public sealed class Pad
    {
        public PadKind Kind;
        public Pose Pose;
        public double HalfWidth, HalfLength;
        /// <summary>Where it lies, for drawing it along the road surface.</summary>
        public Road Road; public double S, X;
    }

    /// <summary>Volume of moving air. Accelerates the car while it is inside.</summary>
    public sealed class WindZone
    {
        public Pose Pose;
        public V3 Half;
        public V3 Accel;
    }

    public enum ObstacleVisual : byte { Rotor, Hammer, GateBlock, Piston, Drum }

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
