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
        }

        private const double PieceLength = 36;
        private const double SideDrop = 0.85, Bottom = 1.35;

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
                case Surf.Wet: return Mat.Wet;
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
                if (sp.I1 <= sp.I0) continue;
                bool openStart = i == 0 || road.SpanGap[i - 1] || !SameBody(road.Spans[i - 1], sp);
                bool openEnd = i == road.Spans.Count - 1 || road.SpanGap[i + 1] || !SameBody(sp, road.Spans[i + 1]);
                Ends(road, i);
                BuildSpan(road, sp, openStart, openEnd, ground);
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
                    if (pe.Kind == EdgeKind.Quarter) width = pe.Size * pe.Angle * DM.DEG + pe.Extend;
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

        private static bool SameBody(Span a, Span b)
        {
            return a.Body == b.Body && a.Left.Same(b.Left) && a.Right.Same(b.Right) && (a.Tunnel > 0) == (b.Tunnel > 0);
        }

        private void BuildSpan(Road road, Span sp, bool capStart, bool capEnd, Surf ground)
        {
            var nodes = road.Nodes;
            // ------------------------------------------------ lanes
            double maxW = 0;
            for (int i = sp.I0; i <= sp.I1; i++) maxW = Math.Max(maxW, nodes[i].WL + nodes[i].WR);
            double total = 0;
            foreach (var l in sp.Lanes) total += l.Share;
            double acc = 0;
            for (int li = 0; li < sp.Lanes.Length; li++)
            {
                double f0 = acc / total; acc += sp.Lanes[li].Share; double f1 = acc / total;
                int cells = Math.Max(1, (int)Math.Round((f1 - f0) * maxW / 2.3));
                BuildLane(road, sp, sp.Lanes[li].Surface, f0, f1, cells);
            }

            // ------------------------------------------------ edges, sides, underside
            int count = sp.I1 - sp.I0 + 1;
            _bowl = false;
            for (int i = sp.I0; i <= sp.I1; i++) if (Math.Abs(nodes[i].Dish) > 0.05) { _bowl = true; break; }
            var sections = new List<Seg[]>(count);
            for (int i = sp.I0; i <= sp.I1; i++)
            {
                _segs.Clear();
                End(0, nodes[i].S, out _flL, out _hsL); End(1, nodes[i].S, out _flR, out _hsR);
                Outline(nodes[i], sp, ground);
                sections.Add(_segs.ToArray());
            }
            int strips = sections[0].Length;
            int a = 0;
            while (a < count - 1)
            {
                int b = a + 1;
                while (b < count - 1 && nodes[sp.I0 + b].S - nodes[sp.I0 + a].S < PieceLength) b++;
                V3 mid = nodes[sp.I0 + (a + b) / 2].P;
                for (int k = 0; k < strips; k++) Sweep(nodes, sp.I0, sections, k, a, b, mid);
                a = b;
            }
            if (capStart) Cap(nodes[sp.I0], sp, sections[0], true);
            if (capEnd) Cap(nodes[sp.I1], sp, sections[count - 1], false);
            Posts(road, sp);
        }

        // ---------------------------------------------------------------- lanes

        private static double LaneX(in RNode n, double f) { return -n.WL + (n.WL + n.WR) * f; }

        private void BuildLane(Road road, Span sp, Surf surf, double f0, double f1, int cells)
        {
            var nodes = road.Nodes;
            int count = sp.I1 - sp.I0 + 1, w = cells + 1;
            var pos = new V3[count * w]; var nrm = new V3[count * w];
            for (int i = 0; i < count; i++)
            {
                var n = nodes[sp.I0 + i];
                for (int j = 0; j < w; j++)
                {
                    double x = LaneX(n, f0 + (f1 - f0) * j / cells);
                    pos[i * w + j] = n.P + n.R * x + n.U * Road.DishAt(n, x);
                }
            }
            for (int i = 0; i < count; i++)
            {
                var n = nodes[sp.I0 + i];
                // Use neighbours outside the span too, so normals match across material changes.
                int ip = sp.I0 + i - 1, iq = sp.I0 + i + 1;
                bool hasP = ip >= 0 && n.S - nodes[ip].S > 1e-4 && n.S - nodes[ip].S < 8 && V3.Dot(nodes[ip].T, n.T) > 0.9;
                bool hasQ = iq < nodes.Count && nodes[iq].S - n.S > 1e-4 && nodes[iq].S - n.S < 8 && V3.Dot(nodes[iq].T, n.T) > 0.9;
                for (int j = 0; j < w; j++)
                {
                    double f = f0 + (f1 - f0) * j / cells, x = LaneX(n, f), e = 0.05;
                    V3 dx = (n.P + n.R * (x + e) + n.U * Road.DishAt(n, x + e)) - (n.P + n.R * (x - e) + n.U * Road.DishAt(n, x - e));
                    var a = hasP ? nodes[ip] : n; var b = hasQ ? nodes[iq] : n;
                    double xa = LaneX(a, f), xb = LaneX(b, f);
                    V3 ds = (b.P + b.R * xb + b.U * Road.DishAt(b, xb)) - (a.P + a.R * xa + a.U * Road.DishAt(a, xa));
                    if (ds.LengthSq < 1e-8) ds = n.T;
                    // Remove the sideways part caused by width changes; it does not tilt the surface.
                    V3 nn = V3.Cross(ds, dx).Normalized;
                    nrm[i * w + j] = V3.Dot(nn, n.U) > 0 ? nn : -nn;
                }
            }

            Mat mat = SurfaceMat(surf);
            int s0 = 0;
            while (s0 < count - 1)
            {
                int s1 = s0 + 1;
                while (s1 < count - 1 && nodes[sp.I0 + s1].S - nodes[sp.I0 + s0].S < PieceLength) s1++;
                _mesh.At(nodes[sp.I0 + (s0 + s1) / 2].P);
                var m = _mesh.Part(mat);
                int first = m.Pos.Count;
                for (int i = s0; i <= s1; i++)
                {
                    var n = nodes[sp.I0 + i];
                    double xl = LaneX(n, f0), xr = LaneX(n, f1);
                    for (int j = 0; j < w; j++)
                    {
                        double x = LaneX(n, f0 + (f1 - f0) * j / cells);
                        double half = Math.Max(1, (n.WL + n.WR) * 0.5);
                        // Rubbered line: where cars actually run, biased to the inside of the bend.
                        double line = DM.Clamp(n.Kh * 95, -0.62, 0.62) * half;
                        double wear = DM.Exp(-DM.Sq((x - line) / 2.6));
                        MeshSet.V(m, pos[i * w + j], nrm[i * w + j], n.R, -1f, x, n.S,
                            new F4((float)(x - xl), (float)(xr - x), (float)(xr - xl), (float)wear), MeshSet.White);
                    }
                }
                int rows = s1 - s0;
                for (int i = 0; i < rows; i++)
                    for (int j = 0; j < cells; j++)
                    {
                        int q = first + i * w + j;
                        MeshSet.T(m, q, q + w, q + w + 1); MeshSet.T(m, q, q + w + 1, q + 1);
                    }
                s0 = s1;
            }
            for (int i = 0; i < count - 1; i++)
                for (int j = 0; j < cells; j++)
                {
                    int q = i * w + j;
                    _col.Tri(pos[q], pos[q + w], pos[q + w + 1], nrm[q], nrm[q + w], nrm[q + w + 1], surf);
                    _col.Tri(pos[q], pos[q + w + 1], pos[q + 1], nrm[q], nrm[q + w + 1], nrm[q + 1], surf);
                }
        }

        // ---------------------------------------------------------------- outline

        private void Line(double x0, double y0, double x1, double y1, Mat m, Surf s = Surf.Wall, bool collide = false, double v0 = 0, bool visible = true)
        {
            _chain.Add(new Seg { x0 = x0, y0 = y0, x1 = x1, y1 = y1, Mat = m, Surf = s, Collide = collide, V0 = v0, Visible = visible });
        }

        /// <summary>
        /// Emits everything except the lanes. Each side is described once, outward from the lane edge, then mirrored for
        /// the left.
        /// </summary>
        private void Outline(in RNode n, Span sp, Surf ground)
        {
            double oxR, oyR, oxL, oyL;
            _chain.Clear();
            if (sp.Tunnel > 0) TunnelSide(sp, n.WR, out oxR, out oyR); else Side(sp.Right, sp, n.WR, n.QR, n.HR * _hsR, _flR, 1, ground, out oxR, out oyR);
            double slopeR = n.WR > 0.01 ? DM.Atan(2 * n.Dish / n.WR) : 0;
            AddChain(n.WR, n.Dish, slopeR, false, ref oxR, ref oyR);
            _chain.Clear();
            if (sp.Tunnel > 0) TunnelSide(sp, n.WL, out oxL, out oyL); else Side(sp.Left, sp, n.WL, n.QL, n.HL * _hsL, _flL, 0, ground, out oxL, out oyL);
            int leftStart = _segs.Count;
            double slopeL = n.WL > 0.01 ? DM.Atan(2 * n.Dish / n.WL) : 0;
            // Underside first so the outline stays in order.
            var left = new List<Seg>(_segs.Count);
            AddChain(n.WL, n.Dish, slopeL, true, ref oxL, ref oyL);
            if (sp.Body != BodyKind.Ground) Underside(sp, n, oxR, oyR, -oxL, oyL, n.WL + n.WR);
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

        /// <summary>One side of the road from the lane edge outward and down. ox, oy: where the underside starts.</summary>
        private void Side(in EdgeDef e, Span sp, double w, double deploy, double hScale, double flare, int side, Surf ground, out double ox, out double oy)
        {
            double o = 0, top = 0, lane = w;
            // Everything past the lane edge moves out with the mouth; the strip in between is drivable.
            w += flare; Surf mouth = sp.Lanes[side == 1 ? sp.Lanes.Length - 1 : 0].Surface;
            bool wide = _mouth[side] > 1.5; Mat mouthMat = wide ? SurfaceMat(mouth) : Mat.PanelDark; Surf mouthSurf = wide ? mouth : Surf.Curb;
            Mat groundMat = SurfaceMat(ground);
            switch (e.Kind)
            {
                case EdgeKind.None:
                    if (sp.Body == BodyKind.Ground) { ox = w; oy = 0; return; }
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
                {
                    double h = Math.Max(0.02, e.Size * hScale);
                    Line(lane, 0, w + 0.10, 0, mouthMat, mouthSurf, true);
                    Line(w + 0.10, 0, w + 0.10, h * 0.30, Mat.PanelDark, Surf.Barrier, true);
                    Line(w + 0.10, h * 0.30, w + 0.10, h - 0.05, Mat.PanelLight, Surf.Barrier, true, 0.3);
                    Line(w + 0.10, h - 0.05, w + 0.15, h, Mat.PanelAccent, Surf.Barrier, true);
                    Line(w + 0.15, h, w + 0.45, h, Mat.PanelAccent, Surf.Barrier, true, 0.07);
                    Line(w + 0.45, h, w + 0.50, h - 0.05, Mat.PanelAccent, Surf.Barrier, true, 0.4);
                    Line(w + 0.50, h - 0.05, w + 0.50, 0, Mat.PanelLight, Surf.Barrier, true);
                    o = 0.50; top = 0;
                    break;
                }
                case EdgeKind.Rail:
                {
                    double h = Math.Max(0.02, e.Size * hScale);
                    Line(lane, 0, w + 0.55, 0, mouthMat, mouthSurf, true);
                    // collision sheet, both ways
                    Line(w + 0.22, 0, w + 0.22, h, Mat.Steel, Surf.Barrier, true, 0, false);
                    Line(w + 0.24, h, w + 0.24, 0, Mat.Steel, Surf.Barrier, true, 0, false);
                    // two beams
                    Line(w + 0.16, 0.42 * h, w + 0.12, 0.50 * h, Mat.Steel);
                    Line(w + 0.12, 0.50 * h, w + 0.12, 0.60 * h, Mat.Steel);
                    Line(w + 0.12, 0.60 * h, w + 0.16, 0.68 * h, Mat.Steel);
                    Line(w + 0.24, 0.68 * h, w + 0.24, 0.42 * h, Mat.Steel);
                    Line(w + 0.16, 0.68 * h, w + 0.24, 0.68 * h, Mat.Steel);
                    Line(w + 0.14, 0.88 * h, w + 0.14, 0.98 * h, Mat.PanelAccent);
                    Line(w + 0.14, 0.98 * h, w + 0.26, 0.98 * h, Mat.PanelAccent);
                    Line(w + 0.26, 0.98 * h, w + 0.26, 0.88 * h, Mat.PanelAccent);
                    Line(w + 0.55, 0, w + 0.62, -0.07, Mat.PanelLight, Surf.Curb, true);
                    o = 0.62; top = -0.07;
                    break;
                }
                case EdgeKind.Glass:
                {
                    double h = Math.Max(0.02, e.Size * hScale), f = Math.Min(0.55, h * 0.4);
                    Line(lane, 0, w + 0.10, 0, mouthMat, mouthSurf, true);
                    Line(w + 0.10, 0, w + 0.10, f, Mat.PanelLight, Surf.Barrier, true);
                    Line(w + 0.10, f, w + 0.20, f, Mat.PanelLight, Surf.Barrier, false);
                    Line(w + 0.22, f, w + 0.22, h, Mat.Glass, Surf.Barrier, true);
                    Line(w + 0.24, h, w + 0.24, f, Mat.Glass, Surf.Barrier, true);
                    Line(w + 0.18, h, w + 0.18, h + 0.08, Mat.PanelAccent);
                    Line(w + 0.18, h + 0.08, w + 0.28, h + 0.08, Mat.PanelAccent);
                    Line(w + 0.28, h + 0.08, w + 0.28, h, Mat.PanelAccent);
                    Line(w + 0.26, f, w + 0.42, f, Mat.PanelLight);
                    Line(w + 0.42, f, w + 0.42, 0, Mat.PanelLight, Surf.Barrier, true);
                    o = 0.42; top = 0;
                    break;
                }
                case EdgeKind.Quarter:
                {
                    double A = e.Angle * DM.DEG, r = e.Size, arc = r * A, ext = e.Extend, q = Math.Max(deploy, 0.0005);
                    int cells = Math.Max(6, (int)Math.Ceiling(A / (7.5 * DM.DEG) - 1e-6));
                    int extCells = ext > 0.1 ? Math.Max(1, (int)Math.Round(ext / 2.0)) : 0;
                    double thick = 0.38;
                    var P = new List<V3>(); var Nn = new List<V3>();
                    for (int i = 0; i <= cells + extCells; i++)
                    {
                        double l = i <= cells ? arc * i / cells : arc + ext * (i - cells) / extCells;
                        double lc = Math.Min(l, arc), ph = lc / r * q, R = r / q;
                        DM.SinCos(ph, out double sn, out double cs);
                        double px = w + R * sn, py = R * (1 - cs);
                        if (l > arc) { px += (l - arc) * cs; py += (l - arc) * sn; }
                        P.Add(new V3(px, py, 0)); Nn.Add(new V3(-sn, cs, 0));
                    }
                    Mat sm = SurfaceMat(e.Surface);
                    double run = 0;
                    for (int i = 0; i + 1 < P.Count; i++)
                    {
                        _chain.Add(new Seg { x0 = P[i].x, y0 = P[i].y, x1 = P[i + 1].x, y1 = P[i + 1].y, nx0 = Nn[i].x, ny0 = Nn[i].y, nx1 = Nn[i + 1].x, ny1 = Nn[i + 1].y,
                            Mat = sm, Surf = e.Surface, Collide = true, V0 = run, Visible = true });
                        run += (P[i + 1] - P[i]).Length;
                    }
                    int last = P.Count - 1;
                    V3 lip = P[last] - Nn[last] * thick;
                    Line(P[last].x, P[last].y, lip.x, lip.y, Mat.PanelAccent, Surf.Curb, true);
                    for (int i = last; i > 0; i--)
                    {
                        V3 a = P[i] - Nn[i] * thick, b = P[i - 1] - Nn[i - 1] * thick;
                        _chain.Add(new Seg { x0 = a.x, y0 = a.y, x1 = b.x, y1 = b.y, nx0 = -Nn[i].x, ny0 = -Nn[i].y, nx1 = -Nn[i - 1].x, ny1 = -Nn[i - 1].y,
                            Mat = Mat.PanelLight, Surf = Surf.Wall, Collide = true, V0 = 0, Visible = true });
                    }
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

            if (sp.Body == BodyKind.Ground)
            {
                // Skirt that disappears into the terrain, plus a strip of verge.
                double x0 = w + o;
                Line(x0, top, x0, Math.Min(top, 0) - 0.06, Mat.Concrete, Surf.Curb, true);
                Line(x0, Math.Min(top, 0) - 0.06, x0 + 2.6, -0.42, groundMat, ground, true);
                Line(x0 + 2.6, -0.42, x0 + 4.0, -1.5, groundMat, ground, true, 2.6);
                ox = x0 + 4.0; oy = -1.5;
                return;
            }
            double sx = w + o;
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

        private void Underside(Span sp, in RNode n, double xr, double yr, double xl, double yl, double width)
        {
            Action<double, double, double, double, Mat> add = (x0, y0, x1, y1, m) =>
                _segs.Add(new Seg { x0 = x0, y0 = y0, x1 = x1, y1 = y1, Mat = m, Surf = Surf.Wall, Collide = true, Visible = true });
            bool thin = sp.Body == BodyKind.Thin;
            if (_bowl)
            {
                double depth = thin ? 0.30 : Bottom, px = xr, py = yr; const int K = 5;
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
            Line(w + 0.5 + t, h * 0.62 + t * 0.5, w + 0.5 + t, sp.Body == BodyKind.Ground ? -1.5 : -SideDrop, Mat.PanelLight, Surf.Wall, true);
            if (sp.Body == BodyKind.Ground) { ox = w + 0.5 + t; oy = -1.5; return; }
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

        private void Sweep(List<RNode> nodes, int i0, List<Seg[]> sec, int k, int a, int b, in V3 mid)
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
                    bool lane = g.Mat <= Mat.Mag;
                    if (lane)
                    {
                        // Ground and rideable walls reuse the road shaders: U across, V along.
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
                    else { _col.Tri(a0, a1, b1, g.Surf); _col.Tri(a0, b1, b0, g.Surf); }
                }
            }
        }

        /// <summary>Closes the end of a slab, including the ends of barriers, so an undershot jump hits something real.</summary>
        private void Cap(in RNode n, Span sp, Seg[] seg, bool start)
        {
            if (sp.Body == BodyKind.Ground && sp.Tunnel <= 0) { WallCaps(n, sp, start); return; }
            _pts.Clear();
            const int Cells = 8;
            for (int j = 0; j <= Cells; j++) { double x = LaneX(n, j / (double)Cells); _pts.Add(new V3(x, Road.DishAt(n, x), 0)); }
            End(0, n.S, out double fl, out _); End(1, n.S, out double fr, out _);
            double wr = n.WR + SideWidth(sp.Right) + fr, wl = n.WL + SideWidth(sp.Left) + fl;
            if (sp.Tunnel > 0) { wr = n.WR + 1.2; wl = n.WL + 1.2; }
            bool thin = sp.Body == BodyKind.Thin;
            double drop = thin ? 0.30 : SideDrop, bottom = thin ? 0.30 : Bottom;
            double g = Math.Min(2.4, (n.WL + n.WR) * 0.16);
            _pts.Add(new V3(wr, n.Dish, 0)); _pts.Add(new V3(wr, n.Dish - drop, 0));
            if (!thin)
            {
                _pts.Add(new V3(wr - 0.95, n.Dish - bottom, 0)); if (Math.Abs(n.Dish) > 0.05) _pts.Add(new V3(n.WR * 0.5, Road.DishAt(n, n.WR * 0.5) - bottom, 0)); _pts.Add(new V3(g, -bottom, 0)); _pts.Add(new V3(g * 0.78, -bottom - 1.15, 0));
                _pts.Add(new V3(-g * 0.78, -bottom - 1.15, 0)); _pts.Add(new V3(-g, -bottom, 0)); if (Math.Abs(n.Dish) > 0.05) _pts.Add(new V3(-n.WL * 0.5, Road.DishAt(n, -n.WL * 0.5) - bottom, 0)); _pts.Add(new V3(-wl + 0.95, n.Dish - bottom, 0));
            }
            _pts.Add(new V3(-wl, n.Dish - drop, 0)); _pts.Add(new V3(-wl, n.Dish, 0));
            V3 c = n.P + n.U * (thin ? -0.15 : -0.7);
            _mesh.At(n.P);
            for (int i = 0; i < _pts.Count; i++)
            {
                V3 a = n.Point(_pts[i].x, _pts[i].y), b = n.Point(_pts[(i + 1) % _pts.Count].x, _pts[(i + 1) % _pts.Count].y);
                // The outline runs clockwise seen from behind, so c-b-a faces forward and c-a-b faces back.
                if (start) { _mesh.Tri(Mat.PanelAccent, c, a, b, MeshSet.White); _col.Tri(c, a, b, Surf.Wall); }
                else { _mesh.Tri(Mat.PanelAccent, c, b, a, MeshSet.White); _col.Tri(c, b, a, Surf.Wall); }
            }
            WallCaps(n, sp, start);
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

        private void WallCaps(in RNode n, Span sp, bool start)
        {
            for (int side = 0; side < 2; side++)
            {
                var e = side == 0 ? sp.Left : sp.Right;
                double hs = side == 0 ? n.HL : n.HR, w = side == 0 ? n.WL : n.WR, sg = side == 0 ? -1 : 1;
                End(side, n.S, out double flare, out double share); w += flare; hs *= share;
                double x0, x1, h;
                if (sp.Tunnel > 0) { x0 = w + 0.5; x1 = w + 1.2; h = sp.Tunnel * 0.62; }
                else if (e.Kind == EdgeKind.Wall) { x0 = w + 0.10; x1 = w + 0.50; h = e.Size * hs; }
                else if (e.Kind == EdgeKind.Glass) { x0 = w + 0.10; x1 = w + 0.42; h = Math.Min(0.55, e.Size * hs * 0.4); }
                else if (e.Kind == EdgeKind.Rail) { x0 = w + 0.10; x1 = w + 0.28; h = e.Size * hs; }
                else continue;
                if (h < 0.05) continue;
                V3 a = n.Point(sg * x0, n.Dish), b = n.Point(sg * x0, n.Dish + h), c = n.Point(sg * x1, n.Dish + h), d = n.Point(sg * x1, n.Dish);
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
                if (sp.Tunnel > 0 || (e.Kind != EdgeKind.Rail && e.Kind != EdgeKind.Glass)) continue;
                double step = 4.0; double sg = side == 0 ? -1 : 1;
                int cnt = Math.Max(1, (int)Math.Round((s1 - s0) / step));
                for (int i = 0; i <= cnt; i++)
                {
                    double s = s0 + (s1 - s0) * i / cnt;
                    var n = road.Sample(s);
                    double hs = side == 0 ? n.HL : n.HR, w = side == 0 ? n.WL : n.WR;
                    End(side, n.S, out double flare, out double share); w += flare; hs *= share; double h = e.Size * hs;
                    if (h < 0.2) continue;
                    V3 basePt = n.Point(sg * (w + 0.30), n.Dish);
                    _mesh.At(basePt, true);
                    var pose = new Pose(basePt + n.U * (h * 0.5), n.Rotation);
                    _mesh.Box(e.Kind == EdgeKind.Rail ? Mat.Steel : Mat.PanelDark, pose, new V3(0.05, h * 0.5 + 0.04, 0.05), MeshSet.White, false);
                }
            }
        }
    }
}
