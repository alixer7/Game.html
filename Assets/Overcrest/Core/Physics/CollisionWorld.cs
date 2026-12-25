using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    public enum MoverKind : byte
    {
        /// <summary>Constant rotation about the local axis.</summary>
        Spin,
        /// <summary>Sinusoidal rotation about the local axis.</summary>
        Swing,
        /// <summary>Sinusoidal translation along the local axis.</summary>
        Slide,
        /// <summary>Translation that dwells at both ends, for gates and pistons.</summary>
        Piston
    }

    /// <summary>
    /// Kinematic obstacle. Its pose is a pure function of race time, so an obstacle is always in the same place at the
    /// same moment of every attempt.
    /// </summary>
    public sealed class Mover
    {
        public MoverKind Kind;
        public Pose Base;
        /// <summary>Axis in the local space of Base.</summary>
        public V3 Axis = V3.Up;
        /// <summary>Seconds per cycle.</summary>
        public double Period = 4;
        /// <summary>Phase offset in cycles.</summary>
        public double Phase;
        /// <summary>Radians for Swing, metres for Slide and Piston.</summary>
        public double Amplitude;
        public CollisionMesh Shape;
        /// <summary>Radius of the bounding sphere of the shape around the local origin.</summary>
        public double Radius;
        /// <summary>Which visual to draw.</summary>
        public int Visual;

        public Pose PoseAt(double time)
        {
            double c = time / Period + Phase;
            switch (Kind)
            {
                case MoverKind.Spin:
                    return new Pose(Base.p, (Base.q * Qd.AxisAngle(Axis, (c - Math.Floor(c)) * DM.TAU)).Normalized);
                case MoverKind.Swing:
                    return new Pose(Base.p, (Base.q * Qd.AxisAngle(Axis, DM.Sin(c * DM.TAU) * Amplitude)).Normalized);
                case MoverKind.Slide:
                    return new Pose(Base.p + Base.q * (Axis * (DM.Sin(c * DM.TAU) * Amplitude)), Base.q);
                default:
                {
                    double f = c - Math.Floor(c);
                    // 0..0.3 hold in, 0.3..0.5 out, 0.5..0.8 hold out, 0.8..1 back in.
                    double k = f < 0.3 ? 0 : f < 0.5 ? DM.Smooth((f - 0.3) / 0.2) : f < 0.8 ? 1 : 1 - DM.Smooth((f - 0.8) / 0.2);
                    return new Pose(Base.p + Base.q * (Axis * (k * Amplitude)), Base.q);
                }
            }
        }

        public void FinishShape()
        {
            double r = 0;
            for (int i = 0; i < Shape.V.Length; i += 3)
            {
                double x = Shape.V[i], y = Shape.V[i + 1], z = Shape.V[i + 2];
                r = Math.Max(r, x * x + y * y + z * z);
            }
            Radius = Math.Sqrt(r);
        }
    }

    /// <summary>Static track geometry plus moving obstacles, with allocation free queries for one simulation.</summary>
    public sealed class CollisionWorld
    {
        public readonly CollisionMesh Static;
        public readonly Mover[] Movers;

        private readonly Pose[] _pose;
        private readonly Pose[] _prev;
        private readonly bool[] _near;
        private double _dt = 0.01;
        private readonly int[] _stack = new int[128];
        private readonly int[] _cand = new int[512];
        private int _candStatic;
        // Plane, corners and bounds of every gathered triangle, in the space of its mesh.
        private struct Face { public V3 A, B, C, N, Min, Max; public double D; public int Mover; public byte Surface; }
        private readonly Face[] _face = new Face[512];
        private readonly int[] _candMoverStart;
        private int _candTotal;

        public CollisionWorld(CollisionMesh mesh, IList<Mover> movers)
        {
            Static = mesh;
            Movers = new Mover[movers == null ? 0 : movers.Count];
            for (int i = 0; i < Movers.Length; i++) Movers[i] = movers[i];
            _pose = new Pose[Movers.Length];
            _prev = new Pose[Movers.Length];
            _near = new bool[Movers.Length];
            _candMoverStart = new int[Movers.Length + 1];
        }

        public Pose MoverPose(int i) { return _pose[i]; }

        /// <summary>Moves the obstacles to their pose at the given race time; dt is used to derive surface velocities.</summary>
        public void SetTime(double time, double dt, in V3 focus)
        {
            _dt = dt;
            for (int i = 0; i < Movers.Length; i++)
            {
                double r = Movers[i].Radius + 12 + (Movers[i].Kind == MoverKind.Slide || Movers[i].Kind == MoverKind.Piston ? Math.Abs(Movers[i].Amplitude) : 0);
                _near[i] = (Movers[i].Base.p - focus).LengthSq < r * r;
                if (!_near[i]) continue;
                _prev[i] = Movers[i].PoseAt(time - dt);
                _pose[i] = Movers[i].PoseAt(time);
            }
        }

        private V3 MoverVelocity(int i, in V3 world)
        {
            V3 local = _pose[i].InverseTransformPoint(world);
            return (world - _prev[i].TransformPoint(local)) / _dt;
        }

        public bool Raycast(in V3 o, in V3 d, double maxT, out RayHit hit)
        {
            hit = default(RayHit);
            hit.Mover = -1;
            bool any = false;
            double best = maxT;
            if (Static.Raycast(o, d, best, _stack, out int tri, out double t, out double u, out double v))
            {
                any = true; best = t;
                hit.T = t; hit.P = o + d * t; hit.Tri = tri;
                hit.N = Static.SmoothNormal(tri, u, v);
                hit.FaceN = Static.FaceNormal(tri);
                hit.Surface = (Surf)Static.Surface[tri];
                hit.Vel = V3.Zero;
            }
            for (int i = 0; i < Movers.Length; i++)
            {
                if (!_near[i]) continue;
                V3 lo = _pose[i].InverseTransformPoint(o), ld = _pose[i].InverseTransformDir(d);
                var shape = Movers[i].Shape;
                if (shape.Raycast(lo, ld, best, _stack, out tri, out t, out u, out v))
                {
                    any = true; best = t;
                    hit.T = t; hit.P = o + d * t; hit.Tri = tri; hit.Mover = i;
                    hit.N = _pose[i].TransformDir(shape.SmoothNormal(tri, u, v));
                    hit.FaceN = _pose[i].TransformDir(shape.FaceNormal(tri));
                    hit.Surface = (Surf)shape.Surface[tri];
                    hit.Vel = MoverVelocity(i, hit.P);
                }
            }
            return any;
        }

        /// <summary>Gathers the triangles the body could touch during the coming tick. Reused by every substep.</summary>
        public void Gather(in V3 min, in V3 max)
        {
            _candStatic = Static.Query(min, max, _stack, _cand, 0);
            int n = _candStatic;
            V3 c = (min + max) * 0.5; double r = (max - min).Length * 0.5;
            for (int i = 0; i < Movers.Length; i++)
            {
                _candMoverStart[i] = n;
                if (!_near[i]) continue;
                V3 lc = _pose[i].InverseTransformPoint(c); V3 rr = new V3(r, r, r);
                n += Movers[i].Shape.Query(lc - rr, lc + rr, _stack, _cand, n);
            }
            _candMoverStart[Movers.Length] = n;
            _candTotal = n;
            int mi = -1;
            for (int i = 0; i < n; i++)
            {
                if (i >= _candStatic) { if (mi < 0) mi = 0; while (mi + 1 < Movers.Length && _candMoverStart[mi + 1] <= i) mi++; }
                var mesh = mi < 0 ? Static : Movers[mi].Shape;
                ref Face f = ref _face[i];
                mesh.Triangle(_cand[i], out f.A, out f.B, out f.C);
                f.N = V3.Cross(f.B - f.A, f.C - f.A).Normalized; f.D = V3.Dot(f.N, f.A);
                f.Min = V3.Min(f.A, V3.Min(f.B, f.C)); f.Max = V3.Max(f.A, V3.Max(f.B, f.C));
                f.Mover = mi; f.Surface = mesh.Surface[_cand[i]];
            }
        }

        public int CandidateCount { get { return _candTotal; } }

        /// <summary>
        /// Deepest contact between a sphere and the gathered triangles that is not already blocked by a normal in the
        /// ignore list. Only front sides collide, with up to one radius of recovery behind the surface.
        /// </summary>
        public bool SphereContact(in V3 c, double r, int skipCount, V3[] skip, out V3 n, out double depth, out V3 point, out Surf surf, out V3 vel, out int moverIndex)
        {
            n = V3.Zero; depth = 0; point = V3.Zero; surf = Surf.Wall; vel = V3.Zero; moverIndex = -1;
            bool any = false;
            int poseOf = -1; V3 lc = c;
            for (int i = 0; i < _candTotal; i++)
            {
                ref Face t = ref _face[i];
                int mi = t.Mover;
                if (mi != poseOf) { poseOf = mi; lc = mi < 0 ? c : _pose[mi].InverseTransformPoint(c); }
                V3 fn = t.N;
                double side = V3.Dot(lc, fn) - t.D;
                if (side > r || side < -r) continue;
                if (lc.x < t.Min.x - r || lc.x > t.Max.x + r || lc.y < t.Min.y - r || lc.y > t.Max.y + r || lc.z < t.Min.z - r || lc.z > t.Max.z + r) continue;
                V3 q = CollisionMesh.ClosestPoint(lc, t.A, t.B, t.C);
                V3 d = lc - q; double dist = d.Length;
                V3 cn; double pen;
                if (side >= 0)
                {
                    if (dist >= r) continue;
                    cn = dist > 1e-6 ? d / dist : fn;
                    pen = r - dist;
                    // Contacts from an edge must still push out of the front half space.
                    if (V3.Dot(cn, fn) < 0.02) continue;
                }
                else
                {
                    // Centre slipped behind the face: only accept when it is directly behind, then push fully out.
                    if (dist > -side + 1e-3) continue;
                    cn = fn; pen = r - side;
                }
                if (mi >= 0) cn = _pose[mi].TransformDir(cn);
                bool skipIt = false;
                for (int k = 0; k < skipCount; k++) if (V3.Dot(skip[k], cn) > 0.96) { skipIt = true; break; }
                if (skipIt || pen <= depth) continue;
                any = true; depth = pen; n = cn; surf = (Surf)t.Surface;
                point = mi >= 0 ? _pose[mi].TransformPoint(q) : q;
                moverIndex = mi;
            }
            if (any && moverIndex >= 0) vel = MoverVelocity(moverIndex, point);
            return any;
        }
    }
}
