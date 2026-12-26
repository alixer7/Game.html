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
        public int Seed = 1;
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
        public List<Mover> Movers;
        public List<ObstacleVisual> MoverVisuals;
        public List<MeshSet> MoverMeshes;
        public List<Gate> Gates;
        public int CheckpointCount;
        public List<Pad> Pads;
        public List<WindZone> Winds;
        public List<Route> Routes;
        public List<Road> Roads;
        public List<KeyValuePair<V3, double>> Posts;
        public Pose Start;
        /// <summary>Below this height the car is out, no matter where.</summary>
        public double KillY;
        /// <summary>Water surface, NaN when there is none.</summary>
        public double Water = double.NaN;
        /// <summary>Lights that only the bake sees.</summary>
        public readonly List<Lamp> Lamps = new List<Lamp>();
        public Terrain Terrain;
        /// <summary>Things that move but never touch the car: rotors, boats, gondolas.</summary>
        public readonly List<Prop> Props = new List<Prop>();
        /// <summary>Tree crowns for the bake: centre, radii and how much light they swallow.</summary>
        public readonly List<Crown> Crowns = new List<Crown>();
        public V3 Min, Max;

        public CollisionWorld NewWorld() { return new CollisionWorld(Collision, Movers); }
    }

    /// <summary>A light source for the bake: a spot when Cone is below 180 degrees, otherwise a point.</summary>
    public struct Lamp
    {
        public V3 P, Dir;
        public F4 Colour;
        /// <summary>Half angle in degrees and the distance at which nothing is left.</summary>
        public double Cone, Range;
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
    public sealed class TrackBuilder
    {
        public double MaxStep = 2.4;
        public readonly TrackInfo Info;
        public readonly List<Road> Roads = new List<Road>();
        public readonly List<Gate> Gates = new List<Gate>();
        public readonly List<Pad> Pads = new List<Pad>();
        public readonly List<WindZone> Winds = new List<WindZone>();
        public readonly List<Route> Routes = new List<Route>();
        public readonly List<Mover> Movers = new List<Mover>();
        public readonly List<ObstacleVisual> MoverVisuals = new List<ObstacleVisual>();
        public readonly List<MeshSet> MoverMeshes = new List<MeshSet>();
        public readonly MeshSet Mesh = new MeshSet();
        public readonly CollisionMesh.Builder Collision = new CollisionMesh.Builder();
        /// <summary>Scenery placed by the track itself, run after the roads exist.</summary>
        public readonly List<Action> Late = new List<Action>();
        /// <summary>Upright things standing on a road, as position and radius, so that a driver can plan around them.</summary>
        public readonly List<KeyValuePair<V3, double>> Posts = new List<KeyValuePair<V3, double>>();

        private sealed class PadReq { public Road R; public PadKind K; public double S, X, W, L; }
        private readonly List<PadReq> _pads = new List<PadReq>();
        private readonly VehicleTuning _tune = new VehicleTuning();
        private int _group;

        /// <summary>Told the name of every finished step of building, for measurements.</summary>
        public static Action<string> Step;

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

        // ---------------------------------------------------------------- moving obstacles

        private Mover AddMover(Mover m, ObstacleVisual v, CollisionMesh.Builder shape, MeshSet mesh)
        {
            m.Shape = shape.Build(); m.Visual = Movers.Count; m.FinishShape();
            Movers.Add(m); MoverVisuals.Add(v); MoverMeshes.Add(mesh);
            return m;
        }

        /// <summary>Horizontal arms turning about the pose's up axis.</summary>
        public Mover Rotor(in Pose pose, int arms, double length, double height, double period, double phase = 0)
        {
            Posts.Add(new KeyValuePair<V3, double>(pose.p, 1.0));
            var col = new CollisionMesh.Builder(); var mesh = new MeshSet(); mesh.At(V3.Zero);
            mesh.Lathe(Mat.PanelDark, new Pose(new V3(0, -height, 0), Qd.Identity), new[] { 0.95, 0, 0.95, 0.25, 0.55, 0.5, 0.5, height + 0.55, 0.62, height + 0.62, 0.62, height + 0.9, 0.3, height + 1.0, 0, height + 1.0 }, 24, MeshSet.White);
            col.Box(new Pose(new V3(0, -height * 0.5 + 0.3, 0), Qd.Identity), new V3(0.5, height * 0.5 + 0.3, 0.5), Surf.Barrier);
            for (int i = 0; i < arms; i++)
            {
                Qd q = Qd.AxisAngle(V3.Up, i * DM.TAU / arms);
                var arm = new Pose(q * new V3(0, 0, length * 0.5), q);
                mesh.Bevel(Mat.Hazard, arm, new V3(0.26, 0.30, length * 0.5), 0.1, MeshSet.White);
                mesh.Bevel(Mat.Rubber, new Pose(q * new V3(0, 0, length), q), new V3(0.36, 0.42, 0.30), 0.14, MeshSet.White);
                mesh.Box(Mat.LightAccent, new Pose(q * new V3(0, 0.32, length * 0.55), q), new V3(0.05, 0.03, length * 0.38), MeshSet.White, false);
                col.Box(arm, new V3(0.28, 0.34, length * 0.5 + 0.25), Surf.Bumper);
            }
            return AddMover(new Mover { Kind = MoverKind.Spin, Base = pose, Axis = V3.Up, Period = period, Phase = phase }, ObstacleVisual.Rotor, col, mesh);
        }

        /// <summary>Pendulum hanging from the pose, swinging across the pose's right axis.</summary>
        public Mover Hammer(in Pose pose, double length, double headRadius, double angleDeg, double period, double phase = 0)
        {
            var col = new CollisionMesh.Builder(); var mesh = new MeshSet(); mesh.At(V3.Zero);
            mesh.Tube(Mat.Steel, V3.Zero, new V3(0, -length + headRadius * 0.6, 0), 0.22, 0.18, 14, MeshSet.White);
            mesh.Bevel(Mat.PanelDark, Pose.Identity, new V3(0.7, 0.45, 0.45), 0.12, MeshSet.White);
            var head = new Pose(new V3(0, -length, 0), Qd.AxisAngle(V3.Forward, DM.HALF_PI));
            double hw = headRadius * 0.95;
            mesh.Lathe(Mat.Hazard, new Pose(head.p - head.q.Up * hw, head.q), new[] { 0, 0, headRadius * 0.7, 0, headRadius * 0.9, 0.12, headRadius, 0.3, headRadius, hw * 2 - 0.3, headRadius * 0.9, hw * 2 - 0.12, headRadius * 0.7, hw * 2, 0, hw * 2 }, 28, MeshSet.White);
            mesh.Lathe(Mat.LightAccent, new Pose(head.p - head.q.Up * 0.12, head.q), new[] { headRadius * 1.01, 0, headRadius * 1.025, 0.02, headRadius * 1.025, 0.22, headRadius * 1.01, 0.24 }, 28, MeshSet.White);
            col.Box(new Pose(head.p, Qd.Identity), new V3(hw, headRadius * 0.93, headRadius * 0.93), Surf.Bumper);
            col.Box(new Pose(new V3(0, -length * 0.5, 0), Qd.Identity), new V3(0.2, length * 0.5, 0.2), Surf.Barrier);
            return AddMover(new Mover { Kind = MoverKind.Swing, Base = pose, Axis = V3.Forward, Period = period, Phase = phase, Amplitude = angleDeg * DM.DEG }, ObstacleVisual.Hammer, col, mesh);
        }

        /// <summary>Block that slides from side to side (or pushes out and retracts) across a road.</summary>
        public Mover Slider(in Pose pose, in V3 half, in V3 axis, double travel, double period, double phase = 0, bool piston = false)
        {
            var col = new CollisionMesh.Builder(); var mesh = new MeshSet(); mesh.At(V3.Zero);
            mesh.Bevel(Mat.Hazard, Pose.Identity, half, 0.14, MeshSet.White);
            mesh.Bevel(Mat.PanelDark, new Pose(new V3(0, -half.y + 0.16, 0), Qd.Identity), new V3(half.x + 0.06, 0.16, half.z + 0.06), 0.06, MeshSet.White);
            mesh.Box(Mat.LightAccent, new Pose(new V3(0, half.y * 0.45, 0), Qd.Identity), new V3(half.x + 0.012, 0.05, half.z + 0.012), MeshSet.White, false);
            col.Box(Pose.Identity, half, Surf.Bumper);
            return AddMover(new Mover { Kind = piston ? MoverKind.Piston : MoverKind.Slide, Base = pose, Axis = axis, Period = period, Phase = phase, Amplitude = travel }, ObstacleVisual.GateBlock, col, mesh);
        }

        // ---------------------------------------------------------------- finish

        public TrackData Build(ITrackDresser dresser = null)
        {
            Info.Design(this);
            foreach (var r in Roads) r.Finalise();
            Step?.Invoke("design");

            var data = new TrackData
            {
                Info = Info, Mesh = Mesh, Movers = Movers, MoverVisuals = MoverVisuals, MoverMeshes = MoverMeshes, Gates = Gates, Pads = Pads, Winds = Winds, Routes = Routes, Roads = Roads, Posts = Posts
            };

            foreach (var q in _pads)
            {
                Pads.Add(new Pad { Kind = q.K, Pose = q.R.At(q.S, q.X), HalfWidth = q.W * 0.5, HalfLength = q.L * 0.5, Road = q.R, S = q.S, X = q.X });
            }
            foreach (var g in Gates)
            {
                g.Pose = g.Road.At(g.S);
                if (g.Kind == GateKind.Start) data.Start = g.Pose;
            }
            FinishRoutes(data);

            Surf ground = dresser != null ? dresser.GroundSurface : Surf.Grass;
            var mesher = new RoadMesher(Mesh, Collision);
            foreach (var r in Roads) mesher.Build(r, ground);
            foreach (var a in Late) a();
            Step?.Invoke("roads");

            V3 min = new V3(1e9, 1e9, 1e9), max = new V3(-1e9, -1e9, -1e9);
            foreach (var r in Roads) foreach (var n in r.Nodes) { min = V3.Min(min, n.P); max = V3.Max(max, n.P); }
            data.Min = min; data.Max = max;
            data.KillY = min.y - 25;

            if (dresser != null) dresser.Dress(this, data);
            data.Collision = Collision.Build();
            Step?.Invoke("collision");
            return data;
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
            foreach (var g in Gates)
            {
                g.Progress = -1;
                foreach (var r in Routes)
                {
                    foreach (var l in r.Legs)
                        if (l.Road == g.Road && g.S >= l.S0 - 0.5 && g.S <= l.S1 + 0.5) { g.Progress = l.D0 + (g.S - l.S0) / Math.Max(1e-6, l.S1 - l.S0) * (l.D1 - l.D0); break; }
                    if (g.Progress >= 0) break;
                }
            }
            var groups = new HashSet<int>();
            foreach (var g in Gates) if (g.Kind == GateKind.Checkpoint) groups.Add(g.Group);
            d.CheckpointCount = groups.Count;
        }
    }

    /// <summary>Adds terrain, structure and scenery once the driving geometry is known.</summary>
    public interface ITrackDresser
    {
        Surf GroundSurface { get; }
        void Dress(TrackBuilder b, TrackData d);
    }
}
