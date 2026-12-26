using System;

namespace Overcrest.Core
{
    /// <summary>
    /// The track as the car feels it: static triangles with allocation free queries for one simulation. Nothing in here
    /// ever moves, so equal input always gives an equal run.
    /// </summary>
    public sealed class CollisionWorld
    {
        public readonly CollisionMesh Static;

        private readonly int[] _stack = new int[128];
        private readonly int[] _cand = new int[1024];
        // Plane, corners and bounds of every gathered triangle.
        private struct Face { public V3 A, B, C, N, Min, Max; public double D; public byte Surface; }
        private readonly Face[] _face = new Face[1024];
        private int _count;

        public CollisionWorld(CollisionMesh mesh) { Static = mesh; }

        public bool Raycast(in V3 o, in V3 d, double maxT, out RayHit hit)
        {
            hit = default(RayHit);
            if (!Static.Raycast(o, d, maxT, _stack, out int tri, out double t, out double u, out double v)) return false;
            hit.T = t; hit.P = o + d * t; hit.Tri = tri;
            hit.N = Static.SmoothNormal(tri, u, v);
            hit.FaceN = Static.FaceNormal(tri);
            hit.Surface = (Surf)Static.Surface[tri];
            return true;
        }

        /// <summary>Gathers the triangles the body could touch during the coming tick. Reused by every substep.</summary>
        public void Gather(in V3 min, in V3 max)
        {
            _count = Static.Query(min, max, _stack, _cand, 0);
            for (int i = 0; i < _count; i++)
            {
                ref Face f = ref _face[i];
                Static.Triangle(_cand[i], out f.A, out f.B, out f.C);
                f.N = V3.Cross(f.B - f.A, f.C - f.A).Normalized; f.D = V3.Dot(f.N, f.A);
                f.Min = V3.Min(f.A, V3.Min(f.B, f.C)); f.Max = V3.Max(f.A, V3.Max(f.B, f.C));
                f.Surface = Static.Surface[_cand[i]];
            }
        }

        public int CandidateCount { get { return _count; } }

        /// <summary>
        /// Deepest contact between a sphere and the gathered triangles that the contacts found before do not already take
        /// care of. A point on or behind the plane of an earlier contact is out of reach once the sphere has been pushed out
        /// there; without this rule the seams inside a flat wall would act like steps and throw the car up.
        /// Only front sides collide. When a centre has slipped behind a surface, by up to one radius, it is pushed back out
        /// through the nearest face, but faces it is still in front of always come first: a rail is a thin sheet with two
        /// faces, and a car that leans on the near one is behind the far one all the time.
        /// </summary>
        public bool SphereContact(in V3 c, double r, int found, V3[] foundN, V3[] foundP, out V3 n, out double depth, out V3 point, out V3 face, out Surf surf)
        {
            n = V3.Zero; depth = 0; point = V3.Zero; face = V3.Up; surf = Surf.Wall;
            bool any = false, behind = false; double near = 1e9;
            for (int i = 0; i < _count; i++)
            {
                ref Face t = ref _face[i];
                double side = V3.Dot(c, t.N) - t.D;
                if (side > r || side < -r) continue;
                if (c.x < t.Min.x - r || c.x > t.Max.x + r || c.y < t.Min.y - r || c.y > t.Max.y + r || c.z < t.Min.z - r || c.z > t.Max.z + r) continue;
                V3 q = CollisionMesh.ClosestPoint(c, t.A, t.B, t.C);
                V3 d = c - q; double dist = d.Length;
                V3 cn; double pen; bool back = side < 0;
                if (!back)
                {
                    if (dist >= r) continue;
                    cn = dist > 1e-6 ? d / dist : t.N;
                    pen = r - dist;
                    // Contacts from an edge must still push out of the front half space.
                    if (V3.Dot(cn, t.N) < 0.02) continue;
                }
                else
                {
                    // Centre slipped behind the face: only accept when it is directly behind, then push fully out.
                    if (dist > -side + 1e-3) continue;
                    cn = t.N; pen = r - side;
                }
                if (any && (back ? !behind || -side >= near : !behind && pen <= depth)) continue;
                bool known = false;
                for (int k = 0; k < found; k++) if (V3.Dot(foundN[k], q - foundP[k]) < 0.002) { known = true; break; }
                if (known) continue;
                any = true; behind = back; if (back) near = -side; depth = pen; n = cn; surf = (Surf)t.Surface; point = q; face = t.N;
            }
            return any;
        }
    }
}
