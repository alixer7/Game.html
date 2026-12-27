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
            hit.Tri = tri; hit.N = Static.SmoothNormal(tri, u, v); hit.FaceN = Static.FaceNormal(tri);
            if (Static.Bent[tri] != 0) t += Static.Bulge(tri, o + d * t, u, v, hit.FaceN) / Math.Min(-0.2, V3.Dot(d, hit.FaceN));
            hit.T = t; hit.P = o + d * t;
            hit.Surface = (Surf)Static.Surface[tri];
            return true;
        }

        /// <summary>Gathers the triangles the body could touch during the coming tick. Reused by every substep.</summary>
        public void Gather(in V3 min, in V3 max)
        {
            _count = Static.Query(min, max, _stack, _cand, 0); Borders = false;
            for (int i = 0; i < _count; i++)
            {
                ref Face f = ref _face[i];
                Static.Triangle(_cand[i], out f.A, out f.B, out f.C);
                f.N = V3.Cross(f.B - f.A, f.C - f.A).Normalized; f.D = V3.Dot(f.N, f.A);
                f.Min = V3.Min(f.A, V3.Min(f.B, f.C)); f.Max = V3.Max(f.A, V3.Max(f.B, f.C));
                f.Surface = Static.Surface[_cand[i]]; if (f.Surface == (byte)Surf.Barrier) Borders = true;
            }
        }

        public int CandidateCount { get { return _count; } }

        /// <summary>Is there a thin border or an obstacle among the gathered triangles?</summary>
        public bool Borders { get; private set; }

        /// <summary>
        /// The rim of a border inside the body, seen in a plane through it: where it is, and which way and how far the body has to go to be
        /// rid of it. N is the way the border faces, Along the direction of its rim.
        /// </summary>
        public struct Rim { public double A, B, PushA, PushB, Depth; public V3 N, Along; public bool Through; }

        private struct Piece { public double A0, B0, A1, B1; public V3 N, E0, E1; public int S0, S1; public bool Used; }
        private readonly Piece[] _piece = new Piece[48];
        private readonly int[] _chain = new int[48], _near = new int[96];
        private int _nears;

        /// <summary>Picks the borders within a box for the cuts that follow.</summary>
        public void NearBorders(in V3 min, in V3 max)
        {
            _nears = 0;
            for (int i = 0; i < _count && _nears < _near.Length; i++)
            {
                ref Face t = ref _face[i]; if (t.Surface != (byte)Surf.Barrier) continue;
                if (t.Max.x < min.x || t.Min.x > max.x || t.Max.y < min.y || t.Min.y > max.y || t.Max.z < min.z || t.Min.z > max.z) continue;
                _near[_nears++] = i;
            }
        }

        /// <summary>
        /// Looks for borders in the plane through o spanned by a and b, inside the rectangle a0 to a1, b0 to b1 that the body covers there.
        /// Spheres leave gaps that a thin fence can slip into; this finds it wherever it is. A border whose rim ends inside the body came
        /// in through one of the four sides and leaves the same way. One that has no end in here stands right through the body.
        /// </summary>
        public int Cut(in V3 o, in V3 a, in V3 b, double a0, double a1, double b0, double b1, Rim[] into)
        {
            if (_nears == 0) return 0;
            V3 m = V3.Cross(a, b); double md = V3.Dot(m, o); int n = 0, count = 0;
            for (int i = 0; i < _nears && n < _piece.Length; i++)
            {
                ref Face t = ref _face[_near[i]]; if (Math.Abs(V3.Dot(t.N, m)) > 0.9) continue;
                double da = V3.Dot(m, t.A) - md, db = V3.Dot(m, t.B) - md, dc = V3.Dot(m, t.C) - md; bool pa = da > 0, pb = db > 0, pc = dc > 0;
                if (pa == pb && pb == pc) continue;
                // The corner that is alone on its side of the plane, and the two edges that leave it.
                V3 e, g, ee, ge;
                if (pb == pc) { ee = t.B - t.A; ge = t.C - t.A; e = t.A + ee * (da / (da - db)) - o; g = t.A + ge * (da / (da - dc)) - o; }
                else if (pa == pc) { ee = t.A - t.B; ge = t.C - t.B; e = t.B + ee * (db / (db - da)) - o; g = t.B + ge * (db / (db - dc)) - o; }
                else { ee = t.A - t.C; ge = t.B - t.C; e = t.C + ee * (dc / (dc - da)) - o; g = t.C + ge * (dc / (dc - db)) - o; }
                var p = new Piece { E0 = ee, E1 = ge, A0 = V3.Dot(e, a), B0 = V3.Dot(e, b), A1 = V3.Dot(g, a), B1 = V3.Dot(g, b), N = t.N };
                if (Clip(ref p, a0, a1, b0, b1)) _piece[n++] = p;
            }
            // Pieces that meet at an end belong to the same border. An end that meets nothing is its rim.
            for (int first = 0; first < n && count < into.Length; first++)
            {
                if (_piece[first].Used) continue; _piece[first].Used = true; int from = 0, to = 1, side = 0, sides = 0; bool tip = false; _chain[0] = first; double ta = 0, tb = 0; V3 along = V3.Zero;
                while (from < to)
                {
                    Piece p = _piece[_chain[from++]];
                    for (int end = 0; end < 2; end++)
                    {
                        double x = end == 0 ? p.A0 : p.A1, y = end == 0 ? p.B0 : p.B1; int cut = end == 0 ? p.S0 : p.S1; if (cut > 0) { side = cut; sides++; continue; }
                        bool meets = false;
                        for (int k = 0; k < n; k++)
                        {
                            if (k == _chain[from - 1]) continue; ref Piece q = ref _piece[k]; if (Math.Abs(x - q.A0) + Math.Abs(y - q.B0) > 0.004 && Math.Abs(x - q.A1) + Math.Abs(y - q.B1) > 0.004) continue;
                            meets = true; if (!q.Used) { q.Used = true; _chain[to++] = k; }
                        }
                        if (!meets) { tip = true; ta = x; tb = y; along = end == 0 ? p.E0 : p.E1; }
                    }
                }
                if (sides == 0) continue;
                var r = new Rim { A = ta, B = tb, N = _piece[first].N, Along = along };
                if (!tip) { ref Piece p = ref _piece[first]; r.Through = true; r.A = (p.A0 + p.A1) * 0.5; r.B = (p.B0 + p.B1) * 0.5; }
                else if (side == 1) { r.PushA = 1; r.Depth = ta - a0; }
                else if (side == 2) { r.PushA = -1; r.Depth = a1 - ta; }
                else if (side == 3) { r.PushB = 1; r.Depth = tb - b0; }
                else { r.PushB = -1; r.Depth = b1 - tb; }
                into[count++] = r;
            }
            return count;
        }

        /// <summary>Cuts a piece down to the rectangle and remembers which side each end was cut at: 1 and 2 across, 3 and 4 below and above, 0 not at all.</summary>
        private static bool Clip(ref Piece p, double a0, double a1, double b0, double b1)
        {
            double x = p.A0, y = p.B0, dx = p.A1 - x, dy = p.B1 - y, t0 = 0, t1 = 1;
            if (!Clip(-dx, x - a0, 1, ref t0, ref t1, ref p) || !Clip(dx, a1 - x, 2, ref t0, ref t1, ref p) || !Clip(-dy, y - b0, 3, ref t0, ref t1, ref p) || !Clip(dy, b1 - y, 4, ref t0, ref t1, ref p)) return false;
            p.A0 = x + dx * t0; p.B0 = y + dy * t0; p.A1 = x + dx * t1; p.B1 = y + dy * t1; return true;
        }

        private static bool Clip(double d, double q, int side, ref double t0, ref double t1, ref Piece p)
        {
            if (Math.Abs(d) < 1e-12) return q >= 0; double t = q / d;
            if (d < 0) { if (t > t1) return false; if (t > t0) { t0 = t; p.S0 = side; } } else { if (t < t0) return false; if (t < t1) { t1 = t; p.S1 = side; } }
            return true;
        }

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
            if (!behind) return any;
            // Seen from behind, but the other side of the same sheet is about as near: the centre stands in front of it, just out of touch.
            for (int i = 0; i < _count; i++)
            {
                ref Face t = ref _face[i]; double side = V3.Dot(c, t.N) - t.D;
                if (t.Surface == (byte)surf && side >= 0 && side < near + 0.12 && V3.Dot(t.N, face) < -0.7 && (c - CollisionMesh.ClosestPoint(c, t.A, t.B, t.C)).Length < near + 0.12) return false;
            }
            return true;
        }
    }
}
