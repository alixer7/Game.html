using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    /// <summary>
    /// Sweeps road cross-sections along their frames. The same strips produce the render mesh and the collision mesh, so
    /// what the player sees is exactly what the car touches.
    ///
    /// Cross-sections are walked clockwise seen from behind (left to right over the top, down the right side, back
    /// underneath), which makes every strip's front side point outward.
    /// </summary>
    public sealed class RoadMesher
    {
        private struct Seg
        {
            public double x0, y0, x1, y1;
            /// <summary>Normals in the cross-section plane; zero means flat.</summary>
            public double nx0, ny0, nx1, ny1;
            public Mat Mat;
            public Surf Surf;
            public bool Collide;
            /// <summary>Render only when false, e.g. the invisible part of a rail.</summary>
            public bool Visible;
            public double V0;
            /// <summary>Total length of the slope this segment is part of, for paint along its edges.</summary>
            public double Slope;
        }

        private const double PieceLength = 36;
        private const double SideDrop = 0.85, Bottom = 1.35, DeckThick = 0.70;

        private readonly MeshSet _mesh;
        private readonly CollisionMesh.Builder _col;
        private readonly List<Seg> _segs = new List<Seg>(64);
        private readonly List<Seg> _chain = new List<Seg>(32);
        private readonly List<V3> _pts = new List<V3>();
        /// <summary>The span being built has a curved floor, so its underside has to follow the curve.</summary>
        private bool _bowl;
        /// <summary>Barrier ends of the span being built, left and right: how wide the mouth is and how long it takes to close.</summary>
        private readonly double[] _mouth = new double[2], _mouthLen = new double[2];
        private readonly bool[] _freeEnd = new bool[2];
        private double _s0, _s1, _flL, _flR, _hsL, _hsR;

        public RoadMesher(MeshSet mesh, CollisionMesh.Builder col) { _mesh = mesh; _col = col; }

        public static Mat SurfaceMat(Surf s)
        {
            switch (s)
            {
                case Surf.Asphalt: return Mat.Asphalt;
                case Surf.Wet: case Surf.Water: case Surf.Deep: return Mat.Wet;
                case Surf.Dirt: return Mat.Dirt;
                case Surf.Grass: return Mat.Grass;
                case Surf.Sand: return Mat.Sand;
                case Surf.Snow: return Mat.Snow;
                case Surf.Ice: return Mat.Ice;
                case Surf.Polymer: return Mat.Polymer;
                case Surf.Mag: return Mat.Mag;
                case Surf.Curb: return Mat.Curb;
                case Surf.Bumper: return Mat.Rubber;
                case Surf.Rock: return Mat.Rock;
                default: return Mat.Concrete;
            }
        }

        public void Build(Road road, Surf ground)
        {
            for (int i = 0; i < road.Spans.Count; i++)
            {
                if (road.SpanGap[i]) continue;
                var sp = road.Spans[i];
                if (sp.I1 <= sp.I0 || sp.Body == BodyKind.Trace) continue;
                bool openStart = i == 0 || road.SpanGap[i - 1] || !SameBody(road, road.Spans[i - 1], sp);
                bool openEnd = i == road.Spans.Count - 1 || road.SpanGap[i + 1] || !SameBody(road, sp, road.Spans[i + 1]);
                Ends(road, i);
                BuildSpan(road, sp, openStart, openEnd, ground);
                if (i + 1 < road.Spans.Count && road.SpanGap[i + 1]) Lip(road, sp);
            }
        }

        private static bool Barrier(in EdgeDef e) { return e.Kind == EdgeKind.Wall || e.Kind == EdgeKind.Rail || e.Kind == EdgeKind.Glass; }

        /// <summary>
        /// A barrier never starts as a blunt end next to the lane. It opens like a funnel: as wide as whatever drivable
        /// ground lies in front of it, low at first and closing towards the road.
        /// </summary>
        private void Ends(Road road, int i)
        {
            var sp = road.Spans[i];
            _s0 = road.Nodes[sp.I0].S; _s1 = road.Nodes[sp.I1].S;
            Span prev = i > 0 && !road.SpanGap[i - 1] ? road.Spans[i - 1] : null, next = i + 1 < road.Spans.Count && !road.SpanGap[i + 1] ? road.Spans[i + 1] : null;
            for (int side = 0; side < 2; side++)
            {
                _mouth[side] = 0; _mouthLen[side] = 0; _freeEnd[side] = false;
                var e = side == 0 ? sp.Left : sp.Right;
                if (!Barrier(e) || sp.Tunnel > 0) continue;
                bool same = false;
                double width = 0.9;
                if (prev != null)
                {
                    var pe = side == 0 ? prev.Left : prev.Right;
                    same = Barrier(pe) || prev.Tunnel > 0;
                    if (pe.Kind == EdgeKind.Quarter)
                    {
                        // What the slope covers beyond the new lane. A lane that has taken in the slope begins with its barrier in place.
                        var n0 = road.Nodes[prev.I1]; var n1 = road.Nodes[sp.I0];
                        pe.OnSlope(pe.Slope * (side == 0 ? n0.KL : n0.KR), side == 0 ? n0.QL : n0.QR, out double reach, out _, out _, out _); width = reach + (side == 0 ? n0.WL - n1.WL : n0.WR - n1.WR);
                        if (width < 0.4) same = true;
                    }
                    else if (pe.Kind == EdgeKind.Shoulder) width = pe.Size + Math.Max(1.0, pe.Extend);
                    else if (pe.Kind == EdgeKind.None) width = 0.15; // a fork: the other road is right there, and a bumper covers the end
                }
                if (!same) { _mouth[side] = width; _mouthLen[side] = Math.Min((_s1 - _s0) * 0.6, 10 + width * 3.2); }
                if (next != null) { var ne = side == 0 ? next.Left : next.Right; _freeEnd[side] = !Barrier(ne) && next.Tunnel <= 0; } else _freeEnd[side] = true;
            }
        }

        /// <summary>Sideways offset and height share of a barrier at distance s.</summary>
        private void End(int side, double s, out double flare, out double height)
        {
            flare = 0; height = 1;
            if (_mouthLen[side] > 0.5)
            {
                double t = DM.Clamp((s - _s0) / _mouthLen[side], 0, 1);
                flare = _mouth[side] * (1 - t) * (1 - t) * (1 + 0.5 * t); height = DM.Lerp(0.30, 1, DM.Smooth(DM.Clamp((s - _s0) / 9.0, 0, 1)));
            }
            if (_freeEnd[side]) height = Math.Min(height, DM.Lerp(0.30, 1, DM.Smooth(DM.Clamp((_s1 - s) / 7.0, 0, 1))));
        }

        /// <summary>Painted edge where the road stops and goes on further ahead or lower down. From inside a car a drop cannot be seen.</summary>
        private void Lip(Road road, Span sp)
        {
            const double Wide = 1.3; var b = road.Nodes[sp.I1]; if (b.S - road.Nodes[sp.I0].S < 4) return; var a = road.Sample(b.S - Wide); const int C = 10; _mesh.At(b.P); var m = _mesh.Part(Mat.Curb); int q = m.Pos.Count;
            for (int j = 0; j <= C; j++)
            {
                double t = j / (double)C, xa = DM.Lerp(-a.WL, a.WR, t), xb = DM.Lerp(-b.WL, b.WR, t); V3 p0 = a.P + a.R * xa + a.U * (road.HeightAt(a, xa) + 0.018), p1 = b.P + b.R * xb + b.U * (road.HeightAt(b, xb) + 0.018);
                MeshSet.V(m, p0, a.U, a.R, -1f, xa, 0, new F4(0, 0, (float)Wide, 0), MeshSet.White); MeshSet.V(m, p1, b.U, b.R, -1f, xb, Wide, new F4(0, 0, (float)Wide, 0), MeshSet.White);
            }
            for (int j = 0; j < C; j++) { int k = q + j * 2; MeshSet.T(m, k, k + 1, k + 3); MeshSet.T(m, k, k + 3, k + 2); }
        }

        private static bool SameBody(Road road, Span a, Span b)
        {
            var x = road.Nodes[a.I1]; var y = road.Nodes[b.I0];
            if (Math.Abs(x.WL - y.WL) > 0.05 || Math.Abs(x.WR - y.WR) > 0.05 || (x.P - y.P).LengthSq > 0.01) return false;
            return a.Body == b.Body && a.Left.Same(b.Left) && a.Right.Same(b.Right) && (a.Tunnel > 0) == (b.Tunnel > 0);
        }

        private void BuildSpan(Road road, Span sp, bool capStart, bool capEnd, Surf ground)
        {
            var nodes = road.Nodes;
            if (sp.Body != BodyKind.Land) Surface(road, sp);

            // ------------------------------------------------ edges, sides, underside
            int count = sp.I1 - sp.I0 + 1;
            _bowl = false;
            for (int i = sp.I0; i <= sp.I1; i++) if (Math.Abs(nodes[i].Dish) > 0.05) { _bowl = true; break; }
            var sections = new List<Seg[]>(count);
            for (int i = sp.I0; i <= sp.I1; i++)
            {
                _segs.Clear();
                End(0, nodes[i].S, out _flL, out _hsL); End(1, nodes[i].S, out _flR, out _hsR);
                Outline(road, nodes[i], sp, ground);
                sections.Add(_segs.ToArray());
            }
            int strips = sections[0].Length;
            int a = 0;
            while (a < count - 1)
            {
                int b = a + 1;
                while (b < count - 1 && nodes[sp.I0 + b].S - nodes[sp.I0 + a].S < PieceLength) b++;
                V3 mid = nodes[sp.I0 + (a + b) / 2].P;
                for (int k = 0; k < strips; k++) Sweep(road, nodes, sp.I0, sections, k, a, b, mid);
                a = b;
            }
            if (capStart) Cap(road, nodes[sp.I0], sp, sections[0], true);
            if (capEnd) Cap(road, nodes[sp.I1], sp, sections[count - 1], false);
            Posts(road, sp);
        }

        // ---------------------------------------------------------------- lanes

        private static double LaneX(in RNode n, double f) { return -n.WL + (n.WL + n.WR) * f; }

        /// <summary>
        /// One row of the surface mesh. Rails are the lines that neighbouring rows have in common and that a change of surface
        /// may follow: lane boundaries and the sides of zones. Everything between two rails is alike.
        /// </summary>
        private struct Knot { public double X, F; public int Rail; }
        private sealed class Row { public Knot[] K; public V3[] P, N; }

        /// <summary>A strip of one surface, for paint along its edges: a share of the road's width, or a zone at fixed offsets.</summary>
        private struct Strip
        {
            public bool Zone; public double A, B; public Mat Mat; public Surf Surf; public bool Hole;
            public double Left(in RNode n) { return Zone ? Math.Max(-n.WL, A) : LaneX(n, A); }
            public double Right(in RNode n) { return Zone ? Math.Min(n.WR, B) : LaneX(n, B); }
        }

        private void Surface(Road road, Span sp)
        {
            var nodes = road.Nodes; int count = sp.I1 - sp.I0 + 1;
            double maxW = 0; for (int i = sp.I0; i <= sp.I1; i++) maxW = Math.Max(maxW, nodes[i].WL + nodes[i].WR);
            double total = 0; foreach (var l in sp.Lanes) total += l.Share;
            // Lines that every row has: lane boundaries, and cells in between that follow the width.
            var fixedF = new List<Knot>(); double acc = 0;
            for (int li = 0; li < sp.Lanes.Length; li++)
            {
                double f0 = acc / total; acc += sp.Lanes[li].Share; double f1 = acc / total; int cells = Math.Max(1, (int)Math.Round((f1 - f0) * maxW / 2.3));
                fixedF.Add(new Knot { F = f0, Rail = li }); for (int j = 1; j < cells; j++) fixedF.Add(new Knot { F = f0 + (f1 - f0) * j / cells, Rail = -1 });
            }
            fixedF.Add(new Knot { F = 1, Rail = sp.Lanes.Length });
            double sa = nodes[sp.I0].S, sb = nodes[sp.I1].S;
            var zones = road.Zones.FindAll(z => z.S0 < sb - 0.01 && z.S1 > sa + 0.01); var reliefs = road.Reliefs.FindAll(r => r.S0 < sb && r.S1 > sa);

            var rows = new Row[count];
            for (int i = 0; i < count; i++)
            {
                var n = nodes[sp.I0 + i]; double w = n.WL + n.WR; var k = new List<Knot>(24);
                foreach (var q in fixedF) k.Add(new Knot { F = q.F, X = -n.WL + w * q.F, Rail = q.Rail });
                for (int z = 0; z < zones.Count; z++)
                {
                    var o = zones[z]; if (n.S < o.S0 - 0.01 || n.S > o.S1 + 0.01) continue;
                    Insert(k, n, o.X0, 100 + z * 2); Insert(k, n, o.X1, 101 + z * 2);
                }
                foreach (var r in reliefs)
                {
                    if (n.S < r.S0 - 0.01 || n.S > r.S1 + 0.01) continue;
                    if (r.Kind == ReliefKind.Moguls) { double d = r.Pitch / 6; for (double x = Math.Ceiling(-n.WL / d) * d; x < n.WR; x += d) Insert(k, n, x, -1); }
                    else if (!double.IsNaN(r.X0)) { int parts = r.Kind == ReliefKind.Ridge ? 8 : Math.Max(3, (int)Math.Ceiling(r.Flank / 0.47)); double m = (r.Kind == ReliefKind.Ridge ? r.X1 - r.X0 : r.Flank) / parts; for (int j = 0; j <= parts; j++) { Insert(k, n, r.X0 + m * j, -1); if (r.Kind != ReliefKind.Ridge) Insert(k, n, r.X1 - m * j, -1); } }
                }
                int edge = sp.Lanes.Length; k.Sort((p, q) => p.X != q.X ? p.X.CompareTo(q.X) : (p.Rail == edge ? 1 << 20 : p.Rail).CompareTo(q.Rail == edge ? 1 << 20 : q.Rail));
                // Soft lines give way to rails that run close to them.
                for (int j = k.Count - 2; j > 0; j--) if (k[j].Rail < 0 && (k[j].X - k[j - 1].X < 0.18 || k[j + 1].X - k[j].X < 0.18 && k[j + 1].Rail >= 0)) k.RemoveAt(j);
                rows[i] = new Row { K = k.ToArray() };
            }
            for (int i = 0; i < count; i++) Place(road, sp.I0 + i, rows[i]);

            int s0 = 0; var index = new Dictionary<long, int>();
            while (s0 < count - 1)
            {
                int s1 = s0 + 1; while (s1 < count - 1 && nodes[sp.I0 + s1].S - nodes[sp.I0 + s0].S < PieceLength) s1++;
                _mesh.At(nodes[sp.I0 + (s0 + s1) / 2].P); index.Clear();
                for (int i = s0; i < s1; i++) Strips(road, sp, rows, i, zones, index);
                s0 = s1;
            }
            foreach (var z in zones) if (z.Hole) Walls(road, sp, z);
            foreach (var r in reliefs) if (r.Kind == ReliefKind.Basin) Sheet(road, sp, r);
        }

        /// <summary>How far the shore of a pool wanders, in metres. Zero for the built basins of the arena.</summary>
        public double Rugged;

        /// <summary>The water in a basin. It runs in under its shores, so its edge is where the road comes out of it. aux.x is the depth, made larger for the shader, which was written for the sea.</summary>
        private void Sheet(Road road, Span sp, Relief r)
        {
            var nodes = road.Nodes; double y = r.H * Relief.Level; const double Scale = 22; int[] last = null; MeshPart m = null; double at = -1e9; _mesh.At(road.Sample((Math.Max(r.S0, nodes[sp.I0].S) + Math.Min(r.S1, nodes[sp.I1].S)) * 0.5).P);
            for (int i = sp.I0; i <= sp.I1; i++)
            {
                var n = nodes[i]; if (n.S < r.S0 - 0.01 || n.S > r.S1 + 0.01) continue; bool end = i == sp.I1 || nodes[i + 1].S > r.S1 + 0.01; if (last != null && !end && n.S - at < 2.2) continue;
                bool all = double.IsNaN(r.X0); double x0 = all ? -n.WL - Beach(sp.Left, n.QL, -r.H) : Math.Max(-n.WL, r.X0), x1 = all ? n.WR + Beach(sp.Right, n.QR, -r.H) : Math.Min(n.WR, r.X1); if (x1 - x0 < 0.5) { last = null; continue; }
                // out in the country water has no straight shore
                if (!all && Rugged > 0) { double k = Rugged * DM.Clamp01(Math.Min(n.S - r.S0, r.S1 - n.S) / 4); if (x0 > -n.WL + 0.01) x0 += k * (Noise.Fbm(n.S / 9, 3.7 + r.S0, 2, 5) + 0.25); if (x1 < n.WR - 0.01) x1 -= k * (Noise.Fbm(n.S / 9, 8.1 + r.S0, 2, 6) + 0.25); }
                const int C = 8; var row = new int[C + 1]; m = m ?? _mesh.Part(Mat.Pool);
                for (int j = 0; j <= C; j++)
                {
                    double x = DM.Lerp(x0, x1, j / (double)C), deep = x < -n.WL || x > n.WR ? 0 : y - (road.HeightAt(n, x) - Road.DishAt(n, x)); if (j == 0 || j == C) deep = 0; V3 p = n.P + n.R * x + n.U * (y + Road.DishAt(n, x));
                    row[j] = MeshSet.V(m, p, n.U, n.R, -1f, x, n.S, new F4((float)(deep * Scale), 0, 0, 0), MeshSet.White);
                }
                if (last != null) for (int j = 0; j < C; j++) { MeshSet.T(m, last[j], row[j], row[j + 1]); MeshSet.T(m, last[j], row[j + 1], last[j + 1]); }
                last = row; at = n.S;
            }
        }

        /// <summary>How far water of a certain depth reaches out onto the slope beside the lane.</summary>
        private static double Beach(in EdgeDef e, double deploy, double depth)
        {
            if (deploy < 0.5 || e.Kind != EdgeKind.Quarter) return 0; double h = depth * (1 - Relief.Level), lo = 0, hi = 3; // height rises with the distance: halve the range
            for (int i = 0; i < 12; i++) { double q = (lo + hi) * 0.5; e.OnSlope(q, deploy, out double x, out double y, out _, out _); if (y < h) lo = q; else hi = q; }
            e.OnSlope(lo, deploy, out double reach, out _, out _, out _); return reach;
        }

        private static void Insert(List<Knot> k, in RNode n, double x, int rail)
        {
            double w = n.WL + n.WR; x = DM.Clamp(x, -n.WL, n.WR);
            if (rail < 0 && (x < -n.WL + 0.05 || x > n.WR - 0.05)) return;
            k.Add(new Knot { X = x, F = (x + n.WL) / w, Rail = rail });
        }

        /// <summary>Points and smooth normals of one row.</summary>
        private static void Place(Road road, int i, Row row)
        {
            var nodes = road.Nodes; var n = nodes[i]; int c = row.K.Length; row.P = new V3[c]; row.N = new V3[c];
            // Use neighbours outside the span too, so normals match across material changes.
            int ip = i - 1, iq = i + 1;
            bool hasP = ip >= 0 && n.S - nodes[ip].S > 1e-4 && n.S - nodes[ip].S < 8 && V3.Dot(nodes[ip].T, n.T) > 0.9;
            bool hasQ = iq < nodes.Count && nodes[iq].S - n.S > 1e-4 && nodes[iq].S - n.S < 8 && V3.Dot(nodes[iq].T, n.T) > 0.9;
            for (int j = 0; j < c; j++)
            {
                double x = row.K[j].X, f = row.K[j].F, e = 0.05; row.P[j] = n.P + n.R * x + n.U * road.HeightAt(n, x);
                double xl = Math.Max(-n.WL, x - e), xr = Math.Min(n.WR, x + e);
                V3 dx = n.R * (xr - xl) + n.U * (road.HeightAt(n, xr) - road.HeightAt(n, xl));
                var a = hasP ? nodes[ip] : n; var b = hasQ ? nodes[iq] : n; double xa = LaneX(a, f), xb = LaneX(b, f);
                V3 pa = a.P + a.R * xa + a.U * road.HeightAt(a, xa), pb = b.P + b.R * xb + b.U * road.HeightAt(b, xb), ds = pb - pa;
                // At the lip of a ramp only the side that can be driven counts.
                if (hasP && hasQ) { bool down = Steep(row.P[j] - pa, n), up = Steep(pb - row.P[j], n); if (down != up) ds = down ? pb - row.P[j] : row.P[j] - pa; }
                if (ds.LengthSq < 1e-8) ds = n.T;
                V3 nn = V3.Cross(ds, dx).Normalized; row.N[j] = V3.Dot(nn, n.U) > 0 ? nn : -nn;
            }
        }
        private static bool Steep(in V3 d, in RNode n) { return Math.Abs(V3.Dot(d, n.U)) > Math.Abs(V3.Dot(d, n.T)) * 1.2; }

        /// <summary>What the surface is between two neighbouring rails.</summary>
        private Strip Kind(Span sp, double f, double x, double s, List<Zone> zones)
        {
            bool tide = false;
            for (int z = zones.Count - 1; z >= 0; z--)
            {
                var o = zones[z]; if (s < o.S0 || s > o.S1 || x < o.X0 || x > o.X1) continue;
                if (Rugged > 0 && o.Surface == Surf.Water) { tide = true; continue; } // the floor of a tidal pool is the ground around it
                return new Strip { Zone = true, Hole = o.Hole, A = o.X0, B = o.X1, Surf = o.Surface, Mat = o.Tiles ? Mat.Plate : SurfaceMat(o.Surface) };
            }
            double total = 0, acc = 0; foreach (var l in sp.Lanes) total += l.Share;
            for (int i = 0; ; i++)
            {
                double f0 = acc / total; acc += sp.Lanes[i].Share; double f1 = acc / total;
                if (f <= f1 || i == sp.Lanes.Length - 1) return new Strip { A = f0, B = f1, Surf = tide ? Surf.Water : sp.Lanes[i].Surface, Mat = sp.Lanes[i].Tiles ? Mat.Plate : SurfaceMat(sp.Lanes[i].Surface) };
            }
        }

        private void Strips(Road road, Span sp, Row[] rows, int i, List<Zone> zones, Dictionary<long, int> index)
        {
            var nodes = road.Nodes; var n0 = nodes[sp.I0 + i]; var n1 = nodes[sp.I0 + i + 1]; if (n1.S - n0.S < 1e-6) return;
            Row A = rows[i], B = rows[i + 1]; int a = 0, b = 0; double sm = (n0.S + n1.S) * 0.5;
            while (a < A.K.Length - 1)
            {
                // next rail that both rows have
                int a1 = a + 1, b1 = b + 1;
                for (; a1 < A.K.Length; a1++) if (A.K[a1].Rail >= 0) { int r = A.K[a1].Rail; b1 = b + 1; while (b1 < B.K.Length && B.K[b1].Rail != r) b1++; if (b1 < B.K.Length) break; }
                double f = 0.25 * (A.K[a].F + A.K[a1].F + B.K[b].F + B.K[b1].F), x = 0.25 * (A.K[a].X + A.K[a1].X + B.K[b].X + B.K[b1].X);
                bool open = A.K[a1].X - A.K[a].X > 1e-4 || B.K[b1].X - B.K[b].X > 1e-4;
                if (open)
                {
                    var k = Kind(sp, f, x, sm, zones);
                    if (sp.Body == BodyKind.Deck && !k.Hole) Below(road, n0, n1, A, B, a, a1, b, b1);
                    if (!k.Hole)
                    {
                        var m = _mesh.Part(k.Mat); int p = a, q = b;
                        while (p < a1 || q < b1)
                        {
                            bool stepA = q >= b1 || p < a1 && A.K[p + 1].F <= B.K[q + 1].F + 1e-9;
                            if (stepA) { Face(m, k, road, n0, n1, i, A, B, p, p + 1, q, true, index); p++; }
                            else { Face(m, k, road, n0, n1, i, A, B, q, q + 1, p, false, index); q++; }
                        }
                    }
                }
                a = a1; b = b1;
            }
        }

        /// <summary>One triangle: two knots of one row and one of the other.</summary>
        private void Face(MeshPart m, in Strip k, Road road, in RNode n0, in RNode n1, int i, Row A, Row B, int u, int v, int w, bool near, Dictionary<long, int> index)
        {
            Row R = near ? A : B, O = near ? B : A; int r = near ? i : i + 1, o = near ? i + 1 : i;
            var nr = near ? n0 : n1; var no = near ? n1 : n0;
            if ((R.P[u] - R.P[v]).LengthSq < 1e-9) return;
            int iu = Corner(m, k, road, nr, R, r, u, index), iv = Corner(m, k, road, nr, R, r, v, index), iw = Corner(m, k, road, no, O, o, w, index);
            if (near) { MeshSet.T(m, iu, iw, iv); _col.Tri(R.P[u], O.P[w], R.P[v], R.N[u], O.N[w], R.N[v], k.Surf); }
            else { MeshSet.T(m, iw, iu, iv); _col.Tri(O.P[w], R.P[u], R.P[v], O.N[w], R.N[u], R.N[v], k.Surf); }
        }

        private static int Corner(MeshPart m, in Strip k, Road road, in RNode n, Row row, int r, int j, Dictionary<long, int> index)
        {
            // The same point has other distances to the edges in a neighbouring strip, so the strip is part of its name.
            double xl = k.Left(n), xr = k.Right(n); long key = ((long)r << 40) | ((long)(uint)(int)(xl * 64 + 8192) & 0xffff) << 24 | (long)j << 8 | (long)k.Mat;
            if (index.TryGetValue(key, out int at)) return at;
            double x = row.K[j].X, half = Math.Max(1, (n.WL + n.WR) * 0.5);
            // Rubbered line: where cars actually run, biased to the inside of the bend.
            double line = DM.Clamp(n.Kh * 95, -0.62, 0.62) * half, wear = DM.Exp(-DM.Sq((x - line) / 2.6));
            at = MeshSet.V(m, row.P[j], row.N[j], n.R, -1f, x, n.S, new F4((float)Math.Max(0, x - xl), (float)Math.Max(0, xr - x), (float)(xr - xl), (float)wear), Contour(road, n, x));
            index[key] = at; return at;
        }

        /// <summary>Vertex colour from which the shader paints lines of equal height: height, up or down, steepness.</summary>
        internal static C32 Contour(Road road, in RNode n, double x)
        {
            double h = road.Lift(n, x); if (h == 0) return MeshSet.White;
            var a = n; var b = n; a.S -= 0.2; b.S += 0.2; double ds = (road.Lift(b, x) - road.Lift(a, x)) / 0.4, dx = (road.Lift(n, x + 0.2) - road.Lift(n, x - 0.2)) / 0.4;
            return new C32((byte)(255 - Math.Abs(h) * 255), (byte)(h > 0 ? 255 : 0), (byte)DM.Clamp(Math.Sqrt(ds * ds + dx * dx) * 510, 1, 254), 255);
        }

        /// <summary>Underside of a deck between two rails. It follows dips but not humps.</summary>
        private void Below(Road road, in RNode n0, in RNode n1, Row A, Row B, int a0, int a1, int b0, int b1)
        {
            V3 P(in RNode n, double x) { double d = Road.DishAt(n, x); return n.P + n.R * x + n.U * (Math.Min(d, road.HeightAt(n, x)) - DeckThick); }
            int c = Math.Abs(n0.Dish) > 0.05 || Math.Abs(n1.Dish) > 0.05 ? 4 : 1;
            for (int j = 0; j < c; j++)
            {
                double u = j / (double)c, v = (j + 1) / (double)c;
                double x0 = DM.Lerp(A.K[a0].X, A.K[a1].X, u), x1 = DM.Lerp(A.K[a0].X, A.K[a1].X, v), y0 = DM.Lerp(B.K[b0].X, B.K[b1].X, u), y1 = DM.Lerp(B.K[b0].X, B.K[b1].X, v);
                V3 p = P(n0, x0), q = P(n0, x1), r = P(n1, y1), t = P(n1, y0);
                _mesh.Quad(Mat.PanelDark, q, r, t, p, MeshSet.White, n0.S, x0); _col.Quad(q, r, t, p, Surf.Wall);
            }
        }

        /// <summary>The four sides of a hole, with a raised rim that shows it early.</summary>
        private void Walls(Road road, Span sp, Zone z)
        {
            const double Rise = 0.05, Band = 0.24; double sa = Math.Max(z.S0, road.Nodes[sp.I0].S), sb = Math.Min(z.S1, road.Nodes[sp.I1].S);
            int steps = Math.Max(1, (int)Math.Ceiling((sb - sa) / 2.4 - 1e-6)); _mesh.At(road.Sample((sa + sb) * 0.5).P);
            void Panel(in V3 a, in V3 b, in V3 ua, in V3 ub, in V3 outA, in V3 outB, bool rim)
            {
                // a to b runs so that the hole is on the right hand side
                V3 da = ua * DeckThick, db = ub * DeckThick; double light = 0.10;
                _mesh.Quad(Mat.PanelAccent, a - ua * light, a, b, b - ub * light, MeshSet.White); _mesh.Quad(Mat.LightAccent, a - ua * (light + 0.09), a - ua * light, b - ub * light, b - ub * (light + 0.09), MeshSet.White);
                _mesh.Quad(Mat.PanelDark, a - da, a - ua * (light + 0.09), b - ub * (light + 0.09), b - db, MeshSet.White); _col.Quad(a - da, a, b, b - db, Surf.Wall);
                if (!rim) return;
                V3 a1 = a + ua * Rise, b1 = b + ub * Rise, a2 = a - outA * Band, b2 = b - outB * Band, a3 = a - outA * (Band - 0.06) + ua * Rise, b3 = b - outB * (Band - 0.06) + ub * Rise;
                _mesh.Quad(Mat.PanelAccent, a, a1, b1, b, MeshSet.White); _mesh.Quad(Mat.PanelAccent, a1, a3, b3, b1, MeshSet.White); _mesh.Quad(Mat.PanelAccent, a3, a2, b2, b3, MeshSet.White);
                _col.Quad(a, a1, b1, b, Surf.Curb); _col.Quad(a1, a3, b3, b1, Surf.Curb); _col.Quad(a3, a2, b2, b3, Surf.Curb);
            }
            for (int i = 0; i < steps; i++)
            {
                double s0 = sa + (sb - sa) * i / steps, s1 = sa + (sb - sa) * (i + 1) / steps; var n = road.Sample(s0); var m = road.Sample(s1);
                V3 Q(in RNode k, double x) => k.P + k.R * x + k.U * road.HeightAt(k, x);
                double l0 = Math.Max(-n.WL, z.X0), l1 = Math.Max(-m.WL, z.X0), r0 = Math.Min(n.WR, z.X1), r1 = Math.Min(m.WR, z.X1);
                Panel(Q(n, l0), Q(m, l1), n.U, m.U, n.R, m.R, l0 > -n.WL + 0.1); Panel(Q(m, r1), Q(n, r0), m.U, n.U, -m.R, -n.R, r0 < n.WR - 0.1);
            }
            foreach (bool first in new[] { true, false })
            {
                double s = first ? z.S0 : z.S1; if (s < sa - 0.01 || s > sb + 0.01) continue;
                var n = road.Sample(s); double x0 = Math.Max(-n.WL, z.X0), x1 = Math.Min(n.WR, z.X1); int c = Math.Max(1, (int)Math.Round((x1 - x0) / 2.3));
                for (int j = 0; j < c; j++)
                {
                    double u = DM.Lerp(x0, x1, j / (double)c), v = DM.Lerp(x0, x1, (j + 1) / (double)c); V3 a = n.P + n.R * u + n.U * road.HeightAt(n, u), b = n.P + n.R * v + n.U * road.HeightAt(n, v);
                    if (first) Panel(b, a, n.U, n.U, n.T, n.T, true); else Panel(a, b, n.U, n.U, -n.T, -n.T, true);
                }
            }
        }

        // ---------------------------------------------------------------- outline

        /// <summary>How far the side that is being described climbs outward in the world.</summary>
        private double _level;
        /// <summary>How much further out than its rim the slope of that side reaches.</summary>
        private double _bulge;
        private static double Bulge(Road road, in RNode n, int side) { return road.Rim(n, side, out double far, out _, out double wide) ? wide - far : 0; }
        private void Line(double x0, double y0, double x1, double y1, Mat m, Surf s = Surf.Wall, bool collide = false, double v0 = 0, bool visible = true)
        {
            _chain.Add(new Seg { x0 = x0, y0 = y0, x1 = x1, y1 = y1, Mat = m, Surf = s, Collide = collide, V0 = v0, Visible = visible });
        }

        /// <summary>
        /// Emits everything except the lanes. Each side is described once, outward from the lane edge, then mirrored for
        /// the left.
        /// </summary>
        private void Outline(Road road, in RNode n, Span sp, Surf ground)
        {
            double oxR, oyR, oxL, oyL, roll = DM.Atan2(n.R.y, Math.Sqrt(n.R.x * n.R.x + n.R.z * n.R.z));
            _chain.Clear(); _level = road.EdgeTilt(n, 1) + roll; _bulge = Bulge(road, n, 1);
            if (sp.Tunnel > 0) TunnelSide(sp, n.WR, out oxR, out oyR); else Side(sp.Right, sp, n.WR, n.QR, n.KR, n.HR * _hsR, _flR, 1, ground, out oxR, out oyR);
            AddChain(n.WR, road.HeightAt(n, n.WR), road.EdgeTilt(n, 1), false, ref oxR, ref oyR);
            // The rims of uneven roads stand far above the valleys between them, but the body has to pass below the deepest one.
            bool hangs = sp.Body == BodyKind.Slab || sp.Body == BodyKind.Thin; double low = hangs ? road.LowestAt(n) - (sp.Body == BodyKind.Thin ? 0.30 : 1.05) : 0;
            if (hangs && oyR > low) { var g = _segs[_segs.Count - 1]; g.y1 = oyR = low; _segs[_segs.Count - 1] = g; }
            _chain.Clear(); _level = road.EdgeTilt(n, -1) - roll; _bulge = Bulge(road, n, -1);
            if (sp.Tunnel > 0) TunnelSide(sp, n.WL, out oxL, out oyL); else Side(sp.Left, sp, n.WL, n.QL, n.KL, n.HL * _hsL, _flL, 0, ground, out oxL, out oyL);
            int leftStart = _segs.Count;
                        // Underside first so the outline stays in order.
            var left = new List<Seg>(_segs.Count);
            AddChain(n.WL, road.HeightAt(n, -n.WL), road.EdgeTilt(n, -1), true, ref oxL, ref oyL);
            if (hangs && oyL > low) { var g = _segs[_segs.Count - 1]; g.y0 = oyL = low; _segs[_segs.Count - 1] = g; }
            if (!sp.Grounded && sp.Body != BodyKind.Deck) Underside(road, sp, n, oxR, oyR, -oxL, oyL, n.WL + n.WR);
            if (sp.Tunnel > 0) TunnelRoof(sp, n);
        }

        private void AddChain(double w, double dish, double slope, bool mirror, ref double ox, ref double oy)
        {
            DM.SinCos(slope, out double s, out double c);
            for (int i = 0; i < _chain.Count; i++)
            {
                var g = _chain[i];
                Seg o = g;
                double ax = g.x0 - w, bx = g.x1 - w;
                o.x0 = w + ax * c - g.y0 * s; o.y0 = dish + ax * s + g.y0 * c;
                o.x1 = w + bx * c - g.y1 * s; o.y1 = dish + bx * s + g.y1 * c;
                double n0x = g.nx0 * c - g.ny0 * s, n0y = g.nx0 * s + g.ny0 * c, n1x = g.nx1 * c - g.ny1 * s, n1y = g.nx1 * s + g.ny1 * c;
                if (!mirror) { o.nx0 = n0x; o.ny0 = n0y; o.nx1 = n1x; o.ny1 = n1y; _segs.Add(o); }
                else
                {
                    Seg m = o;
                    m.x0 = -o.x1; m.y0 = o.y1; m.x1 = -o.x0; m.y1 = o.y0;
                    m.nx0 = -n1x; m.ny0 = n1y; m.nx1 = -n0x; m.ny1 = n0y;
                    m.V0 = -g.V0 - 1000; // marks reversed V direction
                    _segs.Add(m);
                }
            }
            double exx = ox - w;
            double rx = w + exx * c - oy * s, ry = dish + exx * s + oy * c;
            ox = rx; oy = ry;
        }

        /// <summary>
        /// How far the fence on top of a slope leans over it, as an angle. An upright fence only takes the sideways part of the speed
        /// from a car that slides up a slope, and the rest carries it over the top. One that stands square to the slope stops it.
        /// </summary>
        private static double Lean(double nx, double ny) { return DM.Clamp(DM.Atan2(-nx, ny), 0, 50 * DM.DEG); }

        /// <summary>Turns everything that was added to the cross-section since a given point about x, y, inward.</summary>
        private void Tilt(int from, double x, double y, double lean)
        {
            DM.SinCos(lean, out double s, out double c);
            for (int i = from; i < _chain.Count; i++)
            {
                var g = _chain[i]; double ax = g.x0 - x, ay = g.y0 - y, bx = g.x1 - x, by = g.y1 - y, nx = g.nx0, ny = g.ny0, mx = g.nx1, my = g.ny1;
                g.x0 = x + ax * c - ay * s; g.y0 = y + ax * s + ay * c; g.x1 = x + bx * c - by * s; g.y1 = y + bx * s + by * c;
                g.nx0 = nx * c - ny * s; g.ny0 = nx * s + ny * c; g.nx1 = mx * c - my * s; g.ny1 = mx * s + my * c; _chain[i] = g;
            }
        }

        /// <summary>What a border is to the car, whatever it looks like: a thin sheet with a front and a back. Nobody comes to rest on top of it, and nothing gets caught in it.</summary>
        private void Sheet(double x, double y, double h)
        {
            Line(x, y, x, y + h, Mat.PanelLight, Surf.Barrier, true, 0, false);
            Line(x + 0.02, y + h, x + 0.02, y, Mat.PanelLight, Surf.Barrier, true, 0, false);
        }

        /// <summary>A barrier standing at x, y in the cross-section. Returns its width.</summary>
        private double Barrier(EdgeKind kind, double x, double y, double h)
        {
            switch (kind)
            {
                case EdgeKind.Wall:
                    Line(x + 0.10, y, x + 0.10, y + h * 0.30, Mat.PanelDark, Surf.Barrier, false);
                    Line(x + 0.10, y + h * 0.30, x + 0.10, y + h - 0.05, Mat.PanelLight, Surf.Barrier, false, 0.3);
                    Line(x + 0.10, y + h - 0.05, x + 0.15, y + h, Mat.PanelAccent, Surf.Barrier, false);
                    Line(x + 0.15, y + h, x + 0.45, y + h, Mat.PanelAccent, Surf.Barrier, false, 0.07);
                    Line(x + 0.45, y + h, x + 0.50, y + h - 0.05, Mat.PanelAccent, Surf.Barrier, false, 0.4);
                    Line(x + 0.50, y + h - 0.05, x + 0.50, y, Mat.PanelLight, Surf.Barrier, false);
                    Sheet(x + 0.10, y, h);
                    return 0.50;
                case EdgeKind.Rail:
                    Line(x + 0.10, y, x + 0.55, y, Mat.PanelDark, Surf.Curb, true);
                    Sheet(x + 0.12, y, h);
                    // two beams
                    Line(x + 0.16, y + 0.42 * h, x + 0.12, y + 0.50 * h, Mat.Steel);
                    Line(x + 0.12, y + 0.50 * h, x + 0.12, y + 0.60 * h, Mat.Steel);
                    Line(x + 0.12, y + 0.60 * h, x + 0.16, y + 0.68 * h, Mat.Steel);
                    Line(x + 0.24, y + 0.68 * h, x + 0.24, y + 0.42 * h, Mat.Steel);
                    Line(x + 0.16, y + 0.68 * h, x + 0.24, y + 0.68 * h, Mat.Steel);
                    Line(x + 0.14, y + 0.88 * h, x + 0.14, y + 0.98 * h, Mat.PanelAccent);
                    Line(x + 0.14, y + 0.98 * h, x + 0.26, y + 0.98 * h, Mat.PanelAccent);
                    Line(x + 0.26, y + 0.98 * h, x + 0.26, y + 0.88 * h, Mat.PanelAccent);
                    Line(x + 0.55, y, x + 0.62, y - 0.07, Mat.PanelLight, Surf.Curb, true);
                    return 0.62;
                case EdgeKind.Glass:
                {
                    double f = Math.Min(0.55, h * 0.4);
                    Line(x + 0.10, y, x + 0.10, y + f, Mat.PanelLight, Surf.Barrier, false);
                    Line(x + 0.10, y + f, x + 0.20, y + f, Mat.PanelLight, Surf.Barrier, false);
                    Line(x + 0.22, y + f, x + 0.22, y + h, Mat.Glass, Surf.Barrier, false);
                    Line(x + 0.24, y + h, x + 0.24, y + f, Mat.Glass, Surf.Barrier, false);
                    Line(x + 0.18, y + h, x + 0.18, y + h + 0.08, Mat.PanelAccent);
                    Line(x + 0.18, y + h + 0.08, x + 0.28, y + h + 0.08, Mat.PanelAccent);
                    Line(x + 0.28, y + h + 0.08, x + 0.28, y + h, Mat.PanelAccent);
                    Line(x + 0.26, y + f, x + 0.42, y + f, Mat.PanelLight);
                    Line(x + 0.42, y + f, x + 0.42, y, Mat.PanelLight, Surf.Barrier, false);
                    Sheet(x + 0.10, y, h);
                    return 0.42;
                }
                default: // a soft lip with a light in it
                    Line(x, y, x + 0.10, y + 0.10, Mat.PanelLight, Surf.Curb, true);
                    Line(x + 0.10, y + 0.10, x + 0.26, y + 0.12, Mat.LightAccent, Surf.Curb, true, 0.1);
                    Line(x + 0.26, y + 0.12, x + 0.36, y, Mat.PanelLight, Surf.Curb, true, 0.3);
                    return 0.36;
            }
        }

        /// <summary>One side of the road from the lane edge outward and down. ox, oy: where the underside starts.</summary>
        private void Side(in EdgeDef e, Span sp, double w, double deploy, double share, double hScale, double flare, int side, Surf ground, out double ox, out double oy)
        {
            double o = 0, top = 0, lane = w;
            // Everything past the lane edge moves out with the mouth; the strip in between is drivable.
            w += flare; Surf mouth = sp.Lanes[side == 1 ? sp.Lanes.Length - 1 : 0].Surface;
            bool wide = _mouth[side] > 1.5; Mat mouthMat = wide ? SurfaceMat(mouth) : Mat.PanelDark; Surf mouthSurf = wide ? mouth : Surf.Curb;
            Mat groundMat = SurfaceMat(ground);
            switch (e.Kind)
            {
                case EdgeKind.None:
                    if (sp.Grounded) { ox = w; oy = 0; return; }
                    Line(w, 0, w, -Bottom, Mat.PanelDark, Surf.Wall, false);
                    ox = w; oy = -Bottom;
                    return;
                case EdgeKind.Open:
                    Line(w, 0, w + 0.32, 0, Mat.PanelLight, Surf.Curb, true);
                    Line(w + 0.32, 0, w + 0.40, -0.07, Mat.PanelLight, Surf.Curb, true, 0.32);
                    o = 0.40; top = -0.07;
                    break;
                case EdgeKind.Curb:
                    Line(w, 0, w + 0.14, 0.055, Mat.Curb, Surf.Curb, true);
                    Line(w + 0.14, 0.055, w + 0.74, 0.065, Mat.Curb, Surf.Curb, true, 0.14);
                    Line(w + 0.74, 0.065, w + 0.82, -0.02, Mat.PanelLight, Surf.Curb, true);
                    o = 0.82; top = -0.02;
                    break;
                case EdgeKind.Wall:
                case EdgeKind.Rail:
                case EdgeKind.Glass:
                    Line(lane, 0, w + 0.10, 0, mouthMat, mouthSurf, true);
                    o = Barrier(e.Kind, w, 0, Math.Max(0.02, e.Size * hScale)); top = e.Kind == EdgeKind.Rail ? -0.07 : 0;
                    break;
                case EdgeKind.Quarter:
                {
                    double arc = e.Size * e.Angle * DM.DEG, ext = e.Extend, len = (arc + ext) * share;
                    int cells = Math.Max(e.Angle < 50 ? 3 : 6, (int)Math.Ceiling(e.Angle / 7.5 - 1e-6)), extCells = ext > 0.1 ? Math.Max(1, (int)Math.Round(ext / 2.0)) : 0;
                    const double thick = 0.38;
                    var P = new List<V3>(); var Nn = new List<V3>();
                    for (int i = 0; i <= cells + extCells; i++)
                    {
                        double l = i <= cells ? arc * i / cells : arc + ext * (i - cells) / extCells;
                        e.OnSlope(l * share, deploy, out double px, out double py, out double nx, out double ny);
                        P.Add(new V3(w + px, py, 0)); Nn.Add(new V3(nx, ny, 0));
                    }
                    Mat sm = e.Painted ? Mat.Bank : SurfaceMat(e.Surface);
                    double run = 0;
                    for (int i = 0; i + 1 < P.Count; i++)
                    {
                        // On the land the first part is drawn a finger's breadth higher than it is, so that it covers the seam in one clean line.
                        bool seam = sp.Body == BodyKind.Land && i == 0; double up = seam ? 0.035 : 0;
                        _chain.Add(new Seg { x0 = P[i].x - up, y0 = P[i].y + up, x1 = P[i + 1].x, y1 = P[i + 1].y, nx0 = Nn[i].x, ny0 = Nn[i].y, nx1 = Nn[i + 1].x, ny1 = Nn[i + 1].y,
                            Mat = sm, Surf = e.Surface, Collide = !seam, V0 = run, Visible = true, Slope = len });
                        if (seam) _chain.Add(new Seg { x0 = P[i].x, y0 = P[i].y, x1 = P[i + 1].x, y1 = P[i + 1].y, nx0 = Nn[i].x, ny0 = Nn[i].y, nx1 = Nn[i + 1].x, ny1 = Nn[i + 1].y, Mat = sm, Surf = e.Surface, Collide = true, V0 = run, Visible = false, Slope = len });
                        run += (P[i + 1] - P[i]).Length;
                    }
                    int last = P.Count - 1;
                    V3 rim = P[last], lip = rim - Nn[last] * thick;
                    // The face of a bank of earth ends in the ground behind it.
                    if (e.Earth)
                    {
                        // a ledge on top, under whose outer half the land begins; level in the world, whatever the tilt of the road
                        if (e.Rim != EdgeKind.Open)
                        {
                            int first = _chain.Count; double lean = Lean(Nn[last].x, Nn[last].y); DM.SinCos(lean, out double bs, out double bc); double thin = Barrier(e.Rim, rim.x, rim.y, Math.Max(0.02, (e.RimSize > 0 ? e.RimSize : 1.0) * hScale)); Tilt(first, rim.x, rim.y, lean); rim = new V3(rim.x + thin * bc, rim.y + thin * bs, 0);
                        }
                        DM.SinCos(-_level, out double ls, out double lc); double ledge = 0.55 + _bulge, lx = rim.x + ledge * lc, ly = rim.y + ledge * ls;
                        Line(rim.x, rim.y, lx, ly, Mat.PanelLight, Surf.Curb, true); Line(lx, ly, lx + 0.5 * ls, ly - 0.5 * lc, Mat.Concrete, Surf.Curb, true); ox = lx + 0.5 * ls; oy = ly - 0.5 * lc; return;
                    }
                    if (e.Rim != EdgeKind.Open)
                    {
                        int first = _chain.Count; double lean = e.Rim == EdgeKind.Curb ? 0 : Lean(Nn[last].x, Nn[last].y), down = e.Rim == EdgeKind.Rail ? -0.07 : 0; DM.SinCos(lean, out double ls, out double lc);
                        double h = e.RimSize > 0 ? e.RimSize : 1.0, out1 = Barrier(e.Rim, rim.x, rim.y, Math.Max(0.02, h * hScale)); if (e.Rim != EdgeKind.Curb) Line(rim.x, rim.y, rim.x + 0.10, rim.y, Mat.PanelLight, Surf.Curb, true);
                        Tilt(first, rim.x, rim.y, lean); rim = new V3(rim.x + out1 * lc - down * ls, rim.y + out1 * ls + down * lc, 0);
                    }
                    Line(rim.x, rim.y, lip.x, lip.y, Mat.PanelAccent, Surf.Curb, true);
                    for (int i = last; i > 0; i--)
                    {
                        V3 a = P[i] - Nn[i] * thick, b = P[i - 1] - Nn[i - 1] * thick, na = -Nn[i], nb = -Nn[i - 1]; bool trim = i == last && e.Angle >= 60;
                        _chain.Add(new Seg { x0 = a.x, y0 = a.y, x1 = b.x, y1 = b.y, nx0 = na.x, ny0 = na.y, nx1 = nb.x, ny1 = nb.y, Mat = Mat.PanelLight, Surf = Surf.Wall, Collide = true, V0 = 0, Visible = !trim });
                        if (!trim) continue;
                        // The back of a tall wall is seen from the stands and from the roads below: a painted band and a line of light under the rim.
                        V3 p1 = V3.Lerp(a, b, 0.20), p2 = V3.Lerp(a, b, 0.27);
                        _chain.Add(new Seg { x0 = a.x, y0 = a.y, x1 = p1.x, y1 = p1.y, nx0 = na.x, ny0 = na.y, nx1 = na.x, ny1 = na.y, Mat = Mat.PanelAccent, Surf = Surf.Wall, Visible = true });
                        _chain.Add(new Seg { x0 = p1.x, y0 = p1.y, x1 = p2.x, y1 = p2.y, nx0 = na.x, ny0 = na.y, nx1 = na.x, ny1 = na.y, Mat = Mat.LightAccent, Surf = Surf.Wall, Visible = true });
                        _chain.Add(new Seg { x0 = p2.x, y0 = p2.y, x1 = b.x, y1 = b.y, nx0 = na.x, ny0 = na.y, nx1 = nb.x, ny1 = nb.y, Mat = Mat.PanelLight, Surf = Surf.Wall, V0 = 0.5, Visible = true });
                    }
                    if (sp.Body == BodyKind.Deck) Line(w, -thick, w, -DeckThick, Mat.PanelDark, Surf.Wall, true);
                    ox = w; oy = -thick;
                    return;
                }
                case EdgeKind.Shoulder:
                {
                    if (e.Size > 0)
                    {
                        Line(w, 0, w + 0.12, 0.035, Mat.Curb, Surf.Curb, true);
                        Line(w + 0.12, 0.035, w + e.Size - 0.06, 0.04, Mat.Curb, Surf.Curb, true, 0.12);
                        Line(w + e.Size - 0.06, 0.04, w + e.Size, 0, Mat.PanelLight, Surf.Curb, true);
                        w += e.Size;
                    }
                    double x1 = w + Math.Max(1.0, e.Extend);
                    Line(w, 0, w + 0.5, -0.03, SurfaceMat(e.Surface), e.Surface, true);
                    Line(w + 0.5, -0.03, x1, -0.55, SurfaceMat(e.Surface), e.Surface, true, 0.5);
                    Line(x1, -0.55, x1 + 1.2, -1.6, SurfaceMat(e.Surface), e.Surface, true, x1 - w);
                    ox = x1 + 1.2; oy = -1.6;
                    return;
                }
            }

            if (sp.Body == BodyKind.Land) { Line(w + o, top, w + o, top - 0.4, Mat.Concrete, Surf.Curb, true); ox = w + o; oy = top - 0.4; return; }
            if (sp.Body == BodyKind.Ground)
            {
                // Skirt that disappears into the terrain, plus a strip of verge. Behind a fence it is open ground like the rest: no way round the track.
                double x0 = w + o; Surf verge = Barrier(e) ? Surf.Wild : ground;
                Line(x0, top, x0, Math.Min(top, 0) - 0.06, Mat.Concrete, Surf.Curb, true);
                Line(x0, Math.Min(top, 0) - 0.06, x0 + 2.6, -0.42, groundMat, verge, true);
                Line(x0 + 2.6, -0.42, x0 + 4.0, -1.5, groundMat, verge, true, 2.6);
                ox = x0 + 4.0; oy = -1.5;
                return;
            }
            double sx = w + o;
            if (sp.Body == BodyKind.Deck)
            {
                Line(sx, top, sx, -0.26, Mat.PanelAccent, Surf.Wall, true);
                Line(sx, -0.26, sx - 0.03, -0.29, Mat.PanelDark, Surf.Wall);
                Line(sx - 0.03, -0.29, sx - 0.03, -0.37, Mat.LightAccent, Surf.Wall);
                Line(sx - 0.03, -0.37, sx, -0.40, Mat.PanelDark, Surf.Wall);
                Line(sx, -0.40, sx, -DeckThick + 0.08, Mat.PanelLight, Surf.Wall, true, 0.4);
                Line(sx, -DeckThick + 0.08, sx - 0.10, -DeckThick, Mat.PanelLight, Surf.Wall, true);
                Line(sx - 0.10, -DeckThick, lane, -DeckThick, Mat.PanelDark, Surf.Wall, true);
                ox = lane; oy = -DeckThick;
                return;
            }
            if (sp.Body == BodyKind.Thin)
            {
                Line(sx, top, sx, -0.30, Mat.PanelLight, Surf.Wall, true);
                ox = sx; oy = -0.30;
                return;
            }
            Line(sx, top, sx, -0.44, Mat.PanelLight, Surf.Wall, true);
            Line(sx, -0.44, sx - 0.03, -0.47, Mat.PanelDark, Surf.Wall);
            Line(sx - 0.03, -0.47, sx - 0.03, -0.55, Mat.LightAccent, Surf.Wall);
            Line(sx - 0.03, -0.55, sx, -0.58, Mat.PanelDark, Surf.Wall);
            Line(sx, -0.58, sx, -SideDrop, Mat.PanelLight, Surf.Wall, true, 0.58);
            Line(sx, -SideDrop, sx - 0.95, -Bottom, Mat.PanelDark, Surf.Wall, true);
            ox = sx - 0.95; oy = -Bottom;
        }

        private void Underside(Road road, Span sp, in RNode n, double xr, double yr, double xl, double yl, double width)
        {
            Action<double, double, double, double, Mat> add = (x0, y0, x1, y1, m) =>
                _segs.Add(new Seg { x0 = x0, y0 = y0, x1 = x1, y1 = y1, Mat = m, Surf = Surf.Wall, Collide = true, Visible = true });
            bool thin = sp.Body == BodyKind.Thin;
            if (_bowl)
            {
                double depth = (thin ? 0.30 : Bottom) + Math.Max(0, -road.DeepestAt(n)), px = xr, py = yr; const int K = 5;
                double gw = thin ? 0 : Math.Min(2.4, width * 0.16);
                for (int i = 0; i < K; i++) { double x = DM.Lerp(n.WR * 0.86, gw, i / (double)(K - 1)), y = Road.DishAt(n, x) - depth; add(px, py, x, y, Mat.PanelDark); px = x; py = y; }
                if (!thin)
                {
                    add(px, py, gw * 0.78, -depth - 1.15, Mat.PanelLight); add(gw * 0.78, -depth - 1.15, -gw * 0.78, -depth - 1.15, Mat.PanelDark);
                    px = -gw; py = Road.DishAt(n, -gw) - depth; add(-gw * 0.78, -depth - 1.15, px, py, Mat.PanelLight);
                }
                for (int i = 1; i < K; i++) { double x = -DM.Lerp(gw, n.WL * 0.86, i / (double)(K - 1)), y = Road.DishAt(n, x) - depth; add(px, py, x, y, Mat.PanelDark); px = x; py = y; }
                add(px, py, xl, yl, Mat.PanelDark);
                return;
            }
            if (thin) { add(xr, yr, xl, yl, Mat.PanelDark); return; }
            double g = Math.Min(2.4, width * 0.16), yy = Math.Min(yr, yl), d = 1.15;
            double c = (xr + xl) * 0.5;
            add(xr, yr, c + g, yy, Mat.PanelDark);
            add(c + g, yy, c + g * 0.78, yy - d, Mat.PanelLight);
            add(c + g * 0.78, yy - d, c - g * 0.78, yy - d, Mat.PanelDark);
            add(c - g * 0.78, yy - d, c - g, yy, Mat.PanelLight);
            add(c - g, yy, xl, yl, Mat.PanelDark);
        }

        /// <summary>Tunnel wall: kerb, wall with a light band, then the chamfer towards the roof; the outer shell comes back down.</summary>
        private void TunnelSide(Span sp, double w, out double ox, out double oy)
        {
            double h = sp.Tunnel, t = 0.7;
            Line(w, 0, w, 0.22, Mat.Concrete, Surf.Barrier, true);
            Line(w, 0.22, w + 0.5, 0.22, Mat.Concrete, Surf.Curb, true);
            Line(w + 0.5, 0.22, w + 0.5, 1.15, Mat.PanelDark, Surf.Barrier, true);
            Line(w + 0.5, 1.15, w + 0.47, 1.20, Mat.PanelDark, Surf.Barrier);
            Line(w + 0.47, 1.20, w + 0.47, 1.34, Mat.LightAccent, Surf.Barrier);
            Line(w + 0.47, 1.34, w + 0.5, 1.39, Mat.PanelDark, Surf.Barrier);
            Line(w + 0.5, 1.15, w + 0.5, h * 0.62, Mat.PanelLight, Surf.Barrier, true, 0, true);
            Line(w + 0.5, h * 0.62, w * 0.66, h, Mat.PanelDark, Surf.Wall, true);
            // outer shell, from roof down
            Line(w * 0.66, h + t, w + 0.5 + t, h * 0.62 + t * 0.5, Mat.PanelLight, Surf.Wall, true);
            Line(w + 0.5 + t, h * 0.62 + t * 0.5, w + 0.5 + t, sp.Grounded ? -1.5 : -SideDrop, Mat.PanelLight, Surf.Wall, true);
            if (sp.Grounded) { ox = w + 0.5 + t; oy = -1.5; return; }
            Line(w + 0.5 + t, -SideDrop, w + 0.2, -Bottom, Mat.PanelDark, Surf.Wall, true);
            ox = w + 0.2; oy = -Bottom;
        }

        private void TunnelRoof(Span sp, in RNode n)
        {
            double h = sp.Tunnel, t = 0.7, xr = n.WR * 0.66, xl = -n.WL * 0.66, y = n.Dish + h;
            _segs.Add(new Seg { x0 = xr, y0 = y, x1 = xl, y1 = y, Mat = Mat.PanelDark, Surf = Surf.Wall, Collide = true, Visible = true });
            _segs.Add(new Seg { x0 = xl, y0 = y + t, x1 = xr, y1 = y + t, Mat = Mat.PanelLight, Surf = Surf.Wall, Collide = true, Visible = true });
        }

        // ---------------------------------------------------------------- sweeping

        private void Sweep(Road road, List<RNode> nodes, int i0, List<Seg[]> sec, int k, int a, int b, in V3 mid)
        {
            Seg first = sec[a][k];
            if (first.Visible)
            {
                bool detail = first.Mat == Mat.LightAccent && false;
                _mesh.At(mid, detail);
                var m = _mesh.Part(first.Mat);
                int baseIdx = m.Pos.Count;
                for (int i = a; i <= b; i++)
                {
                    var n = nodes[i0 + i]; var g = sec[i][k];
                    V3 p0 = n.P + n.R * g.x0 + n.U * g.y0, p1 = n.P + n.R * g.x1 + n.U * g.y1;
                    double dx = g.x1 - g.x0, dy = g.y1 - g.y0, l = Math.Sqrt(dx * dx + dy * dy);
                    V3 n0, n1;
                    if (g.nx0 != 0 || g.ny0 != 0) { n0 = (n.R * g.nx0 + n.U * g.ny0).Normalized; n1 = (n.R * g.nx1 + n.U * g.ny1).Normalized; }
                    else { V3 f = l > 1e-7 ? (n.R * (-dy / l) + n.U * (dx / l)) : n.U; n0 = n1 = f; }
                    bool rev = g.V0 < -500;
                    double v0 = rev ? -(g.V0 + 1000) + l : g.V0, v1 = rev ? v0 - l : v0 + l;
                    float w = rev ? -1f : 1f;
                    var aux = new F4((float)g.y0, (float)g.y1, (float)l, 0);
                    bool lane = g.Mat <= Mat.Plate;
                    if (lane && g.Slope > 0)
                    {
                        // Measured along the slope, so that the paint does not stretch where it gets steep. The last value tells
                        // the outside of a bend, where the arrows are.
                        double side = rev ? -1 : 1, half = rev ? n.WL : n.WR, turn = DM.Clamp(-n.Kh * side * 160, -1, 1); C32 tint = Contour(road, n, side * half);
                        MeshSet.V(m, p0, n0, n.R, -1f, side * (half + v0), n.S, new F4((float)v0, (float)(g.Slope - v0), (float)g.Slope, (float)turn), tint);
                        MeshSet.V(m, p1, n1, n.R, -1f, side * (half + v1), n.S, new F4((float)v1, (float)(g.Slope - v1), (float)g.Slope, (float)turn), tint);
                    }
                    else if (lane)
                    {
                        // Ground reuses the road shaders: U across, V along.
                        double wid = 100;
                        MeshSet.V(m, p0, n0, n.R, -1f, g.x0, n.S, new F4((float)wid, (float)wid, (float)(wid * 2), 0), MeshSet.White);
                        MeshSet.V(m, p1, n1, n.R, -1f, g.x1, n.S, new F4((float)wid, (float)wid, (float)(wid * 2), 0), MeshSet.White);
                    }
                    else
                    {
                        MeshSet.V(m, p0, n0, n.T, w, n.S, v0, aux, MeshSet.White);
                        MeshSet.V(m, p1, n1, n.T, w, n.S, v1, aux, MeshSet.White);
                    }
                }
                for (int i = 0; i < b - a; i++)
                {
                    int q = baseIdx + i * 2;
                    MeshSet.T(m, q, q + 2, q + 3); MeshSet.T(m, q, q + 3, q + 1);
                }
            }
            if (first.Collide)
            {
                for (int i = a; i < b; i++)
                {
                    var n = nodes[i0 + i]; var o = nodes[i0 + i + 1]; var g = sec[i][k]; var h = sec[i + 1][k];
                    V3 a0 = n.P + n.R * g.x0 + n.U * g.y0, b0 = n.P + n.R * g.x1 + n.U * g.y1;
                    V3 a1 = o.P + o.R * h.x0 + o.U * h.y0, b1 = o.P + o.R * h.x1 + o.U * h.y1;
                    if (g.nx0 != 0 || g.ny0 != 0)
                    {
                        V3 na0 = n.R * g.nx0 + n.U * g.ny0, nb0 = n.R * g.nx1 + n.U * g.ny1, na1 = o.R * h.nx0 + o.U * h.ny0, nb1 = o.R * h.nx1 + o.U * h.ny1;
                        _col.Tri(a0, a1, b1, na0, na1, nb1, g.Surf); _col.Tri(a0, b1, b0, na0, nb1, nb0, g.Surf);
                    }
                    else
                    {
                        // Split along the shorter diagonal: the two faces of a thin sheet stay together where it twists.
                        double d = (a0 - b1).LengthSq - (a1 - b0).LengthSq;
                        if (Math.Abs(d) < 1e-3 ? g.y0 <= g.y1 : d < 0) { _col.Tri(a0, a1, b1, g.Surf); _col.Tri(a0, b1, b0, g.Surf); }
                        else { _col.Tri(a0, a1, b0, g.Surf); _col.Tri(a1, b1, b0, g.Surf); }
                    }
                }
            }
        }

        /// <summary>Closes the end of a slab, including the ends of barriers, so an undershot jump hits something real.</summary>
        private void Cap(Road road, in RNode n, Span sp, Seg[] seg, bool start)
        {
            if (sp.Grounded && sp.Tunnel <= 0) { WallCaps(road, n, sp, start); return; }
            _pts.Clear();
            const int Cells = 8;
            for (int j = 0; j <= Cells; j++) { double x = LaneX(n, j / (double)Cells); _pts.Add(new V3(x, Road.DishAt(n, x), 0)); }
            End(0, n.S, out double fl, out _); End(1, n.S, out double fr, out _);
            double wr = n.WR + SideWidth(sp.Right) + fr, wl = n.WL + SideWidth(sp.Left) + fl;
            if (sp.Tunnel > 0) { wr = n.WR + 1.2; wl = n.WL + 1.2; }
            bool thin = sp.Body == BodyKind.Thin || sp.Body == BodyKind.Deck;
            double plate = sp.Body == BodyKind.Deck ? DeckThick : 0.30, drop = thin ? plate : SideDrop, bottom = thin ? plate : Bottom;
            double g = Math.Min(2.4, (n.WL + n.WR) * 0.16);
            _pts.Add(new V3(wr, n.Dish, 0)); _pts.Add(new V3(wr, n.Dish - drop, 0));
            if (!thin)
            {
                _pts.Add(new V3(wr - 0.95, n.Dish - bottom, 0)); if (Math.Abs(n.Dish) > 0.05) _pts.Add(new V3(n.WR * 0.5, Road.DishAt(n, n.WR * 0.5) - bottom, 0)); _pts.Add(new V3(g, -bottom, 0)); _pts.Add(new V3(g * 0.78, -bottom - 1.15, 0));
                _pts.Add(new V3(-g * 0.78, -bottom - 1.15, 0)); _pts.Add(new V3(-g, -bottom, 0)); if (Math.Abs(n.Dish) > 0.05) _pts.Add(new V3(-n.WL * 0.5, Road.DishAt(n, -n.WL * 0.5) - bottom, 0)); _pts.Add(new V3(-wl + 0.95, n.Dish - bottom, 0));
            }
            _pts.Add(new V3(-wl, n.Dish - drop, 0)); _pts.Add(new V3(-wl, n.Dish, 0));
            V3 c = n.P + n.U * (thin ? -0.5 * plate : -0.7);
            _mesh.At(n.P);
            for (int i = 0; i < _pts.Count; i++)
            {
                V3 a = n.Point(_pts[i].x, _pts[i].y), b = n.Point(_pts[(i + 1) % _pts.Count].x, _pts[(i + 1) % _pts.Count].y);
                // The outline runs clockwise seen from behind, so c-b-a faces forward and c-a-b faces back.
                if (start) { _mesh.Tri(Mat.PanelAccent, c, a, b, MeshSet.White); _col.Tri(c, a, b, Surf.Wall); }
                else { _mesh.Tri(Mat.PanelAccent, c, b, a, MeshSet.White); _col.Tri(c, b, a, Surf.Wall); }
            }
            WallCaps(road, n, sp, start);
        }

        private static double SideWidth(in EdgeDef e)
        {
            switch (e.Kind)
            {
                case EdgeKind.Open: return 0.40;
                case EdgeKind.Curb: return 0.82;
                case EdgeKind.Wall: return 0.50;
                case EdgeKind.Rail: return 0.62;
                case EdgeKind.Glass: return 0.42;
                default: return 0;
            }
        }

        /// <summary>Where the barrier of an edge stands: at the lane edge, or on the rim of the slope beside it.</summary>
        private static void Foot(Road road, in RNode n, int side, in EdgeDef e, ref double w, out double y, out double lean)
        {
            y = road.HeightAt(n, side == 0 ? -n.WL : n.WR); lean = 0; if (e.Kind != EdgeKind.Quarter) return;
            e.OnSlope(e.Slope * (side == 0 ? n.KL : n.KR), Math.Max(side == 0 ? n.QL : n.QR, 0.0005), out double x, out double up, out double nx, out double ny); w += x; y += up; if (e.Rim != EdgeKind.Curb) lean = Lean(nx, ny);
        }

        private void WallCaps(Road road, in RNode n, Span sp, bool start)
        {
            for (int side = 0; side < 2; side++)
            {
                var e = side == 0 ? sp.Left : sp.Right;
                double hs = side == 0 ? n.HL : n.HR, w = side == 0 ? n.WL : n.WR, sg = side == 0 ? -1 : 1;
                End(side, n.S, out double flare, out double share); w += flare; hs *= share; Foot(road, n, side, e, ref w, out double y, out double lean); DM.SinCos(sp.Tunnel > 0 ? 0 : lean, out double ls, out double lc);
                double x0, x1, h, size = e.FenceSize; var kind = e.Fence;
                if (sp.Tunnel > 0) { x0 = 0.5; x1 = 1.2; h = sp.Tunnel * 0.62; }
                else if (kind == EdgeKind.Wall) { x0 = 0.10; x1 = 0.50; h = size * hs; }
                else if (kind == EdgeKind.Glass) { x0 = 0.10; x1 = 0.42; h = Math.Min(0.55, size * hs * 0.4); }
                else if (kind == EdgeKind.Rail) { x0 = 0.10; x1 = 0.28; h = size * hs; }
                else continue;
                if (h < 0.05) continue;
                V3 a = n.Point(sg * (w + x0 * lc), y + x0 * ls), b = n.Point(sg * (w + x0 * lc - h * ls), y + x0 * ls + h * lc), c = n.Point(sg * (w + x1 * lc - h * ls), y + x1 * ls + h * lc), d = n.Point(sg * (w + x1 * lc), y + x1 * ls);
                bool flip = (side == 1) == start;
                _mesh.At(n.P);
                if (flip) { _mesh.Quad(Mat.Hazard, a, b, c, d, MeshSet.White); _col.Quad(a, b, c, d, Surf.Barrier); }
                else { _mesh.Quad(Mat.Hazard, d, c, b, a, MeshSet.White); _col.Quad(d, c, b, a, Surf.Barrier); }
            }
        }

        /// <summary>Repeating uprights for rails and glass.</summary>
        private void Posts(Road road, Span sp)
        {
            double s0 = road.Nodes[sp.I0].S, s1 = road.Nodes[sp.I1].S;
            for (int side = 0; side < 2; side++)
            {
                var e = side == 0 ? sp.Left : sp.Right;
                if (sp.Tunnel > 0 || (e.Fence != EdgeKind.Rail && e.Fence != EdgeKind.Glass)) continue;
                double step = 4.0; double sg = side == 0 ? -1 : 1;
                int cnt = Math.Max(1, (int)Math.Round((s1 - s0) / step));
                for (int i = 0; i <= cnt; i++)
                {
                    double s = s0 + (s1 - s0) * i / cnt;
                    var n = road.Sample(s);
                    double hs = side == 0 ? n.HL : n.HR, w = side == 0 ? n.WL : n.WR;
                    End(side, n.S, out double flare, out double share); w += flare; hs *= share; double h = e.FenceSize * hs;
                    if (h < 0.2) continue;
                    Foot(road, n, side, e, ref w, out double y, out double lean); DM.SinCos(lean, out double ls, out double lc);
                    V3 basePt = n.Point(sg * (w + 0.30 * lc), y + 0.30 * ls), up = n.R * (-sg * ls) + n.U * lc;
                    _mesh.At(basePt, true);
                    var pose = new Pose(basePt + up * (h * 0.5), Qd.Look(n.T, up));
                    _mesh.Box(e.Fence == EdgeKind.Rail ? Mat.Steel : Mat.PanelDark, pose, new V3(0.05, h * 0.5 + 0.04, 0.05), MeshSet.White, false);
                }
            }
        }
    }
}
