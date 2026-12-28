using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    /// <summary>Identity and targets of a track. Times are milliseconds.</summary>
    public sealed class TrackInfo
    {
        public string Id, Name, Tagline;
        /// <summary>1..5 for the menu.</summary>
        public int Difficulty = 1;
        public int Theme;
        /// <summary>Signature colours of the track (sRGB), 0 for those of its location.</summary>
        public uint Accent, Accent2;
        /// <summary>Metres between the arena's floor and the lowest road. More makes missing floors and open edges look as deep as they are.</summary>
        public double Above = 1.5;
        public int Seed = 1;
        /// <summary>Belongs to the series whose stadiums are landscapes to drive on.</summary>
        public bool Grounds;
        /// <summary>Medal times, best first: author, gold, silver, bronze.</summary>
        public int Author, Gold, Silver, Bronze;
        public string[] Surfaces = new string[0];
        public Action<TrackBuilder> Design;
    }

    /// <summary>Everything the game needs to race a track.</summary>
    public sealed class TrackData
    {
        public TrackInfo Info;
        public MeshSet Mesh;
        public CollisionMesh Collision;
        public List<Gate> Gates;
        public int CheckpointCount;
        public List<Pad> Pads;
        /// <summary>Words of advice for the first runs, in the order of the track.</summary>
        public List<Tip> Tips;
        public List<WindZone> Winds;
        public List<Route> Routes;
        public List<Road> Roads;
        public List<KeyValuePair<V3, double>> Posts;
        public List<Obstacle> Obstacles;
        public Pose Start;
        /// <summary>Below this height the car is out, no matter where.</summary>
        public double KillY;
        /// <summary>Water surface, NaN when there is none.</summary>
        public double Water = double.NaN;
        /// <summary>Lights that only the bake sees, and what they give at night (null = nothing).</summary>
        public readonly List<Lamp> Lamps = new List<Lamp>();
        public GlowMap Glow;
        public Terrain Terrain;
        /// <summary>Land that belongs to the track, null when the roads merely stand in scenery.</summary>
        public Venue Venue;
        public double WayError;
        public List<V3> Solids; public List<double> SolidFeet;
        public Ground Ground;
        /// <summary>Things that move but never touch the car: boats, gondolas, flags.</summary>
        public readonly List<Prop> Props = new List<Prop>();
        /// <summary>Tree crowns for the bake: centre, radii and how much light they swallow.</summary>
        public readonly List<Crown> Crowns = new List<Crown>();
        public V3 Min, Max;

        public CollisionWorld NewWorld() { return new CollisionWorld(Collision); }
    }

    /// <summary>
    /// A light source for the bake: a spot when Cone is below 180 degrees, otherwise a point. Its colour is the brightness close below
    /// it. The light fades more slowly than that of a real lamp, which gives wide, even pools.
    /// </summary>
    public struct Lamp
    {
        public Lamp(V3 p, V3 dir, F4 colour, double cone, double range, double foot = double.NaN) { P = p; Dir = dir; Colour = colour; Cone = cone; Range = range; Foot = foot; }
        public V3 P, Dir;
        public F4 Colour;
        /// <summary>Half angle in degrees and the distance at which nothing is left.</summary>
        public double Cone, Range;
        /// <summary>Height of the ground that it lights where there are several levels, NaN = the uppermost.</summary>
        public double Foot;
    }

    /// <summary>A mesh on a simple loop: it spins about an axis, swings along a line, or travels between two points.</summary>
    public sealed class Prop
    {
        public MeshSet Mesh;
        public Pose Base = Pose.Identity;
        public V3 Axis = V3.Up, Swing;
        /// <summary>Radians per second about Axis; seconds per swing; seconds per trip along Path.</summary>
        public double Spin, Period = 6, Phase, Trip;
        /// <summary>Points to travel through at constant speed and back to the first one.</summary>
        public V3[] Path;
        /// <summary>Points forward along the path.</summary>
        public bool Turns;

        public Pose At(double t)
        {
            Pose p = Base;
            if (Path != null && Path.Length > 1)
            {
                double len = 0; for (int i = 0; i < Path.Length; i++) len += V3.Distance(Path[i], Path[(i + 1) % Path.Length]);
                double d = (t / Trip + Phase) % 1.0; if (d < 0) d += 1; d *= len;
                for (int i = 0; i < Path.Length; i++) { V3 a = Path[i], b = Path[(i + 1) % Path.Length]; double l = V3.Distance(a, b); if (d <= l || i == Path.Length - 1) { double u = l > 0 ? DM.Clamp01(d / l) : 0; p.p = V3.Lerp(a, b, u); if (Turns) { V3 c = Path[(i + 2) % Path.Length], z = Path[(i + Path.Length - 1) % Path.Length]; V3 f0 = ((a - z).Normalized + (b - a).Normalized).Normalized, f1 = ((b - a).Normalized + (c - b).Normalized).Normalized; p.q = Qd.Look(V3.Lerp(f0, f1, DM.Smooth(u)).Normalized, V3.Up); } break; } d -= l; }
            }
            double w = (t / Period + Phase) * DM.TAU; p.p += Swing * DM.Sin(w);
            if (Spin != 0) p.q = p.q * Qd.AxisAngle(Axis, (t * Spin + Phase * DM.TAU) % DM.TAU);
            return p;
        }
    }

    public struct Crown { public V3 P, R; public double Density; }

    /// <summary>Entry point for track design code: owns roads, obstacles and markers and turns them into a TrackData.</summary>
    public sealed partial class TrackBuilder
    {
        public double MaxStep = 2.4;
        public readonly TrackInfo Info;
        public readonly List<Road> Roads = new List<Road>();
        public readonly List<Gate> Gates = new List<Gate>();
        /// <summary>Round things on open land that cars must go around: x, z and in y the radius.</summary>
        public readonly List<V3> Solids = new List<V3>();
        /// <summary>The height at which each of them stands: on the land, or on a roof above it.</summary>
        public readonly List<double> SolidFeet = new List<double>();
        /// <summary>How far the worst of the points of a Course lies off the road that was laid through them (m).</summary>
        public double WayError;
        public readonly List<Pad> Pads = new List<Pad>();
        public readonly List<Tip> Tips = new List<Tip>();
        public readonly List<WindZone> Winds = new List<WindZone>();
        public readonly List<Route> Routes = new List<Route>();
        public readonly MeshSet Mesh = new MeshSet();
        public readonly CollisionMesh.Builder Collision = new CollisionMesh.Builder();
        /// <summary>Scenery placed by the track itself, run after the roads exist.</summary>
        public readonly List<Action> Late = new List<Action>();
        /// <summary>Upright things standing on a road, as position and radius, so that a driver can plan around them.</summary>
        public readonly List<KeyValuePair<V3, double>> Posts = new List<KeyValuePair<V3, double>>();

        /// <summary>The land of the track, when it is meant to be driven on. Null for roads that stand in mere scenery.</summary>
        public Ground Ground { get; private set; }
        /// <summary>Begins the land. shape: its height at (x, z), before hills, terraces and basins are added.</summary>
        public Ground Shape(Func<double, double, double> shape = null) { return Ground = new Ground(this, shape); }

        private sealed class PadReq { public Road R; public PadKind K; public double S, X, W, L; }
        private readonly List<PadReq> _pads = new List<PadReq>();
        private readonly VehicleTuning _tune = new VehicleTuning();
        private int _group;

        /// <summary>Told the name of every finished step of building, for measurements.</summary>
        public static Action<string> Step;
        /// <summary>A step is done. A build that nobody waits for ends here.</summary>
        internal static void Passed(string name) { Rows.Check(); Step?.Invoke(name); }

        public TrackBuilder(TrackInfo info) { Info = info; }

        // ---------------------------------------------------------------- roads

        public Road Road(string name, in V3 p, double yaw, double pitch = 0, double roll = 0)
        {
            var r = new Road(this, name, p, yaw, pitch, roll);
            Roads.Add(r);
            return r;
        }

        public Road Road(string name, in Pose at)
        {
            V3 f = at.q.Forward, u = at.q.Up;
            double yaw = DM.Atan2(f.x, f.z), pitch = DM.Asin(DM.Clamp(f.y, -1, 1));
            V3 r0 = V3.Cross(V3.Up, f).Normalized, u0 = V3.Cross(f, r0);
            double roll = DM.Atan2(V3.Dot(u, r0), V3.Dot(u, u0));
            return Road(name, at.p, yaw * DM.RAD2DEG, pitch * DM.RAD2DEG, roll * DM.RAD2DEG);
        }

        /// <summary>Integrates free flight with the same gravity and drag as the vehicle simulation.</summary>
        public void Ballistic(in V3 p, in V3 v, double time, out V3 p1, out V3 v1)
        {
            V3 pp = p, vv = v; const double h = 0.002;
            int n = Math.Max(1, (int)Math.Round(time / h)); double dt = time / n;
            for (int i = 0; i < n; i++)
            {
                vv += new V3(0, -_tune.Gravity, 0) * dt - vv * (vv.Length * _tune.AeroDrag * dt);
                pp += vv * dt;
            }
            p1 = pp; v1 = vv;
        }

        public void AddGate(Road r, GateKind k, double s, double wl, double wr, int group = -1, bool visual = true)
        {
            if (k == GateKind.Checkpoint && group < 0) group = _group++;
            else if (k == GateKind.Checkpoint) _group = Math.Max(_group, group + 1);
            Gates.Add(new Gate { Kind = k, Road = r, S = s, HalfWidth = Math.Max(wl, wr) + 4, Group = group, Visual = visual });
        }

        /// <summary>
        /// Whoever starts anew at a checkpoint must be able to make the next leap. The run-up says how fast the car has to be sent off for that;
        /// a tenth of the engine's pull is left for a line that is not perfect. Without the engine, and before boosters across the whole road, the design decides.
        /// </summary>
        private void SendOff(Gate g)
        {
            const double Reach = 260, Step = 2; Road.JumpInfo leap = null; foreach (var j in g.Road.Jumps) if (j.S0 > g.S && j.S0 < g.S + Reach && (leap == null || j.S0 < leap.S0)) leap = j; if (leap == null) return;
            double last = -1; bool silent = false; foreach (var p in Pads) if (p.Road == g.Road && p.S < leap.S0) { if (p.Kind == PadKind.Coast || p.Kind == PadKind.Reset) { if (p.S > last) { last = p.S; silent = p.Kind == PadKind.Coast; } } else if (p.S > g.S && p.Gate) return; }
            if (silent) return; var ground = SurfaceTable.Default(); double need = leap.MinKmh * 1.07 / 3.6, v = need;
            for (double s = leap.S0 - Step * 0.5; s > g.S; s -= Step)
            {
                var n = g.Road.Sample(s); var sp = g.Road.SpanAt(s, out bool gap); double pull = v < 28 ? 18 : v < 56 ? 11.8 : v < 84 ? 7.3 : 6.4, on = sp != null && sp.Lanes != null && sp.Lanes.Length > 0 ? ground[(int)sp.Lanes[sp.Lanes.Length / 2].Surface].Drive : 0.9;
                double a = gap ? 0 : pull * on * 0.9 - 24 * n.T.y; v = Math.Sqrt(Math.Max(100, v * v - 2 * a * Step));
            }
            double kmh = Math.Ceiling(v * 3.6 / 5) * 5; if (kmh > g.Launch) g.Launch = kmh;
        }

        /// <summary>A gate counts for cars on the slopes and walls beside the lane as well.</summary>
        private static void Widen(Road road, double s, ref double wide, ref double top)
        {
            var n = road.Sample(s); var sp = road.SpanAt(s, out _); if (sp == null || sp.Tunnel > 0) return;
            for (int i = 0; i < 2; i++)
            {
                var e = i == 0 ? sp.Left : sp.Right; double w = i == 0 ? n.WL : n.WR, q = i == 0 ? n.QL : n.QR, k = i == 0 ? n.KL : n.KR; if (e.Kind != EdgeKind.Quarter || q <= 0) continue;
                for (int j = 1; j <= 6; j++) { e.OnSlope(e.Slope * k * j / 6, q, out double x, out double y, out _, out _); wide = Math.Max(wide, w + x + 2.5); top = Math.Max(top, y + 6); }
            }
        }

        public void AddPad(Road r, PadKind k, double s, double x, double w, double l)
        {
            _pads.Add(new PadReq { R = r, K = k, S = s, X = x, W = w, L = l });
        }

        /// <summary>Registers a way around the track as a list of road pieces.</summary>
        public Route Route(string name, params (Road road, double s0, double s1)[] legs)
        {
            var r = new Route { Name = name };
            foreach (var l in legs) r.Legs.Add(new RouteLeg { Road = l.road, S0 = l.s0, S1 = l.s1 < 0 ? l.road.Length : l.s1 });
            Routes.Add(r);
            return r;
        }

        /// <summary>
        /// Paves the wedge between two roads where they part or meet. side is -1 for the left edge and 1 for the right edge
        /// of the respective road.
        /// </summary>
        public void Gore(Road a, int sideA, double a0, double a1, Road c, int sideC, double c0, double c1, Surf surf)
        {
            Late.Add(() =>
            {
                int n = Math.Max(2, (int)Math.Ceiling(Math.Abs(a1 - a0) / 2.4 - 1e-6)); Mat m = RoadMesher.SurfaceMat(surf);
                V3 pa = V3.Zero, pc = V3.Zero, na = V3.Up, nc = V3.Up;
                for (int i = 0; i <= n; i++)
                {
                    double u = i / (double)n; double sa = a0 + (a1 - a0) * u, sc = c0 + (c1 - c0) * u;
                    var x = a.Sample(sa); var y = c.Sample(sc);
                    Pose qa = a.At(sa, sideA < 0 ? -x.WL : x.WR), qc = c.At(sc, sideC < 0 ? -y.WL : y.WR);
                    V3 ea = qa.p, ec = qc.p, ua = qa.q.Up, uc = qc.q.Up;
                    if (i > 0)
                    {
                        // wind so that the front faces up whichever side is which
                        bool flip = V3.Dot(V3.Cross(ea - pa, ec - pa), ua) < 0;
                        Mesh.At(ea);
                        if (!flip) { Mesh.Quad(m, pa, ea, ec, pc, MeshSet.White, u, u); Collision.Tri(pa, ea, ec, na, ua, uc, surf); Collision.Tri(pa, ec, pc, na, uc, nc, surf); }
                        else { Mesh.Quad(m, pc, ec, ea, pa, MeshSet.White, u, u); Collision.Tri(pc, ec, ea, nc, uc, ua, surf); Collision.Tri(pc, ea, pa, nc, ua, na, surf); }
                    }
                    pa = ea; pc = ec; na = ua; nc = uc;
                }
            });
        }

        /// <summary>
        /// The first metres after a branch leaves the main road at s: both facing edges stay open and the wedge between them is
        /// paved, so choosing a side late is still possible. It ends at a bumper, where there is room for two barriers.
        /// </summary>
        public void Fork(Road main, double s, int side, Road branch, Surf surf)
        {
            double l = Apart(main, s, 1, side, branch, 0);
            Facing(main, s, s + l, side); Facing(branch, 0, l, -side);
            Gore(main, side, s, s + l, branch, -side, 0, l, surf);
            Nose(main, s + l, side, branch, l);
        }

        /// <summary>The last metres before a branch joins the main road at s. See Fork.</summary>
        public void Merge(Road main, double s, int side, Road branch, Surf surf)
        {
            double e = branch.Length, l = Apart(main, s, -1, side, branch, e);
            Facing(main, s - l, s, side); Facing(branch, e - l, e, -side);
            Gore(main, side, s - l, s, branch, -side, e - l, e, surf);
            Nose(main, s - l, side, branch, e - l);
        }

        /// <summary>Distance from the point where two roads touch to where they are 3.4 m apart.</summary>
        private static double Apart(Road main, double s, int dir, int side, Road branch, double c)
        {
            for (double l = 4; l < 70; l += 0.5) if (Between(main, s + dir * l, side, branch, c + dir * l, out _) > 3.4) return l;
            return 70;
        }

        private static double Between(Road main, double s, int side, Road branch, double c, out Pose mid)
        {
            var x = main.Sample(s); var y = branch.Sample(c);
            Pose a = main.At(s, side < 0 ? -x.WL : x.WR), b = branch.At(c, side < 0 ? y.WR : -y.WL);
            mid = new Pose((a.p + b.p) * 0.5, a.q); return (a.p - b.p).Length;
        }

        private static void Facing(Road r, double s0, double s1, int side)
        {
            if (side < 0) r.Fence(s0, s1, EdgeDef.None, null); else r.Fence(s0, s1, null, EdgeDef.None);
        }

        private void Nose(Road main, double s, int side, Road branch, double c)
        {
            Between(main, s, side, branch, c, out Pose mid); Bollard(mid, 0.55, 1.1, Mat.PanelAccent);
        }

        // ---------------------------------------------------------------- solids

        /// <summary>Static block the car can hit or drive on.</summary>
        public void Solid(in Pose pose, in V3 half, Mat mat, Surf surf = Surf.Wall, double bevel = 0.08)
        {
            Mesh.At(pose.p);
            Mesh.Bevel(mat, pose, half, bevel, MeshSet.White);
            Collision.Box(pose, half, surf);
        }

        /// <summary>Upright post with a round collision shape.</summary>
        public void Bollard(in Pose pose, double radius, double height, Mat mat, Surf surf = Surf.Bumper)
        {
            Posts.Add(new KeyValuePair<V3, double>(pose.p, radius));
            Mesh.At(pose.p);
            Mesh.Lathe(mat, pose, new[] { radius * 1.18, 0, radius * 1.18, 0.12, radius, 0.2, radius, height - 0.18, radius * 0.86, height - 0.04, radius * 0.7, height, 0, height }, 20, MeshSet.White);
            Mesh.Lathe(Mat.LightAccent, new Pose(pose.p + pose.q.Up * (height * 0.68), pose.q), new[] { radius * 1.015, 0, radius * 1.03, 0.02, radius * 1.03, 0.14, radius * 1.015, 0.16 }, 20, MeshSet.White);
            const int N = 14;
            V3 up = pose.q.Up * height;
            for (int i = 0; i < N; i++)
            {
                DM.SinCos(i * DM.TAU / N, out double s0, out double c0); DM.SinCos((i + 1) * DM.TAU / N, out double s1, out double c1);
                V3 n0 = pose.q * new V3(c0, 0, s0), n1 = pose.q * new V3(c1, 0, s1);
                V3 a = pose.p + n0 * radius, b = pose.p + n1 * radius;
                Collision.Tri(a, a + up, b + up, n0, n0, n1, surf); Collision.Tri(a, b + up, b, n0, n1, n1, surf);
                V3 e1 = up, e2 = (b + up) - a;
                if (V3.Dot(V3.Cross(e1, e2), n0) < 0) { Collision.Tri(a, b + up, a + up, n0, n1, n0, surf); Collision.Tri(a, b, b + up, n0, n1, n1, surf); }
            }
        }

        /// <summary>
        /// Wedge standing on a road: rises from the surface over length to height, with sides and back. Used as a kicker
        /// or, with a long top, as a raised line.
        /// </summary>
        public void Kicker(Road r, double s, double x, double width, double length, double height, double top = 0, Surf surf = Surf.Asphalt)
        {
            Late.Add(() =>
            {
                Pose p = r.At(s, x);
                Mat m = RoadMesher.SurfaceMat(surf);
                const int N = 12; double hw = width * 0.5;
                Mesh.At(p.p);
                var part = Mesh.Part(m);
                V3 prevL = V3.Zero, prevR = V3.Zero, prevN = V3.Up; int prevIdx = -1;
                double run = 0;
                int total = N + (top > 0 ? 1 : 0);
                for (int i = 0; i <= total; i++)
                {
                    // concave entry, straight lip
                    double u = Math.Min(1, i / (double)N), z = i <= N ? u * length : length + top;
                    double k = 0.55; // share of the length spent curving
                    double h = u < k ? u * u / (2 * k) : u - k * 0.5; h /= 1 - k * 0.5; h *= height;
                    double sl = i > N ? 0 : (u < k ? u / k : 1) / (1 - k * 0.5) * height / length;
                    Pose q = r.At(s + z, x); V3 c = q.p + q.q.Up * (h + 0.004);
                    V3 n = (q.q.Up - q.q.Forward * sl).Normalized;
                    V3 L = c - q.q.Right * hw, R = c + q.q.Right * hw;
                    int a = MeshSet.V(part, L, n, q.q.Right, -1f, -hw, run, new F4(0.4f, (float)width, (float)width, 0), MeshSet.White);
                    MeshSet.V(part, R, n, q.q.Right, -1f, hw, run, new F4((float)width, 0.4f, (float)width, 0), MeshSet.White);
                    if (i > 0)
                    {
                        MeshSet.T(part, prevIdx, a, a + 1); MeshSet.T(part, prevIdx, a + 1, prevIdx + 1);
                        Collision.Tri(prevL, L, R, prevN, n, n, surf); Collision.Tri(prevL, R, prevR, prevN, n, prevN, surf);
                        Pose g0 = r.At(s + z - (i <= N ? length / N : top), x), g1 = q;
                        V3 l0 = g0.p - g0.q.Right * hw, l1 = g1.p - g1.q.Right * hw, r0 = g0.p + g0.q.Right * hw, r1 = g1.p + g1.q.Right * hw;
                        Mesh.Quad(Mat.Hazard, l1, L, prevL, l0, MeshSet.White); Collision.Quad(l1, L, prevL, l0, Surf.Wall);
                        Mesh.Quad(Mat.Hazard, r0, prevR, R, r1, MeshSet.White); Collision.Quad(r0, prevR, R, r1, Surf.Wall);
                    }
                    run += i < N ? length / N : top;
                    prevL = L; prevR = R; prevN = n; prevIdx = a;
                    if (i == total)
                    {
                        V3 bl = q.p - q.q.Right * hw, br = q.p + q.q.Right * hw;
                        Mesh.Quad(Mat.Hazard, br, R, L, bl, MeshSet.White); Collision.Quad(br, R, L, bl, Surf.Wall);
                    }
                }
            });
        }

        public void Wind(in Pose pose, in V3 half, in V3 accel) { Winds.Add(new WindZone { Pose = pose, Half = half, Accel = accel }); }

        // ---------------------------------------------------------------- finish

        public TrackData Build(ITrackDresser dresser = null)
        {
            Info.Design(this);
            foreach (var r in Roads) r.Finalise();
            _settled?.Take(Roads);
            Ground?.Prepare(Roads);
            Passed("design");

            var data = new TrackData
            {
                Info = Info, Mesh = Mesh, Gates = Gates, Pads = Pads, Tips = Tips, Winds = Winds, Routes = Routes, Roads = Roads, Posts = Posts, Obstacles = Obstacles, Ground = Ground, Venue = Venue, WayError = WayError, Solids = Solids, SolidFeet = SolidFeet
            };

            foreach (var q in _pads)
            {
                var p = new Pad { Kind = q.K, HalfWidth = q.W * 0.5, HalfLength = q.L * 0.5, Road = q.R, S = q.S, X = q.X };
                if (q.W <= 0) { var n = q.R.Sample(q.S); p.Gate = true; p.X = (n.WR - n.WL) * 0.5; p.HalfWidth = p.Wide = (n.WL + n.WR) * 0.5; p.Wide += 1.5; p.Top = 8; Widen(q.R, q.S, ref p.Wide, ref p.Top); }
                p.Pose = q.R.At(q.S, p.X); Pads.Add(p);
            }
            foreach (var g in Gates)
            {
                g.Pose = g.Road.At(g.S); g.Wide = g.HalfWidth; g.Top = g.Height; if (g.Left <= 0) Widen(g.Road, g.S, ref g.Wide, ref g.Top);
                if (g.Kind == GateKind.Start) data.Start = g.Pose; if (g.Kind == GateKind.Checkpoint) SendOff(g);
            }
            FinishRoutes(data);

            Surf ground = dresser != null ? dresser.GroundSurface : Surf.Grass;
            var mesher = new RoadMesher(Mesh, Collision) { Rugged = Info.Theme == 0 ? 1.3 : 0 };
            foreach (var r in Roads) mesher.Build(r, ground);
            if (dresser != null) Accent = dresser.SignColour;
            foreach (var a in Late) a();
            Passed("roads");

            V3 min = new V3(1e9, 1e9, 1e9), max = new V3(-1e9, -1e9, -1e9);
            foreach (var r in Roads) foreach (var n in r.Nodes) { min = V3.Min(min, n.P); max = V3.Max(max, n.P); }
            data.Min = min; data.Max = max;
            data.KillY = min.y - 25;

            if (dresser != null) dresser.Dress(this, data);
            data.Collision = Collision.Build();
            Passed("collision");
            return data;
        }

        /// <summary>Distance from the start of a place on a road, along the first route that leads over it. -1 if none does.</summary>
        private double Along(Road road, double s)
        {
            foreach (var r in Routes)
                foreach (var l in r.Legs)
                    if (l.Road == road && s >= l.S0 - 0.5 && s <= l.S1 + 0.5) return l.D0 + (s - l.S0) / Math.Max(1e-6, l.S1 - l.S0) * (l.D1 - l.D0);
            return -1;
        }

        private void FinishRoutes(TrackData d)
        {
            if (Routes.Count == 0 && Roads.Count > 0) Route("main", (Roads[0], 0, -1));
            // The reference route gets true distances. Other routes share the reference distance where they share road and
            // interpolate where they leave it.
            var main = Routes[0]; double acc = 0;
            foreach (var l in main.Legs) { l.D0 = acc; acc += l.S1 - l.S0; l.D1 = acc; }
            main.Length = acc;
            for (int i = 1; i < Routes.Count; i++)
            {
                var r = Routes[i]; int n = r.Legs.Count;
                foreach (var l in r.Legs)
                {
                    l.D0 = l.D1 = -1;
                    foreach (var m in main.Legs)
                        if (m.Road == l.Road)
                        {
                            if (l.S0 >= m.S0 - 1 && l.S0 <= m.S1 + 1) l.D0 = m.D0 + (l.S0 - m.S0);
                            if (l.S1 >= m.S0 - 1 && l.S1 <= m.S1 + 1) l.D1 = m.D0 + (l.S1 - m.S0);
                        }
                }
                for (int a = 0; a < n; a++)
                {
                    if (r.Legs[a].D0 >= 0) continue;
                    // run of unknown legs a..b-1 between known distances
                    int b = a; double len = 0;
                    while (b < n && r.Legs[b].D0 < 0) { len += r.Legs[b].S1 - r.Legs[b].S0; b++; }
                    double d0 = a > 0 ? r.Legs[a - 1].D1 : 0, d1 = b < n ? r.Legs[b].D0 : main.Length, run = 0;
                    for (int k = a; k < b; k++)
                    {
                        r.Legs[k].D0 = d0 + (d1 - d0) * run / len; run += r.Legs[k].S1 - r.Legs[k].S0;
                        r.Legs[k].D1 = d0 + (d1 - d0) * run / len;
                    }
                    a = b - 1;
                }
                r.Length = 0;
                foreach (var l in r.Legs) r.Length += l.S1 - l.S0;
            }
            foreach (var g in Gates) g.Progress = Along(g.Road, g.S);
            foreach (var t in Tips) t.Distance = Along(t.Road, t.S);
            Tips.Sort((x, y) => x.Distance.CompareTo(y.Distance));
            var groups = new HashSet<int>();
            foreach (var g in Gates) if (g.Kind == GateKind.Checkpoint) groups.Add(g.Group);
            d.CheckpointCount = groups.Count;
        }
    }

    /// <summary>Adds terrain, structure and scenery once the driving geometry is known.</summary>
    public interface ITrackDresser
    {
        Surf GroundSurface { get; }
        /// <summary>Colour of arrows on obstacles.</summary>
        C32 SignColour { get; }
        void Dress(TrackBuilder b, TrackData d);
    }
}
