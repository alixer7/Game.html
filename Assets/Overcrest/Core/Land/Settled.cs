using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    /// <summary>
    /// Land that grows around finished roads. The roads keep the shape and the heights they were designed with. Where nothing passes
    /// below them the ground comes up to them on both sides, their fences go and their slopes become banks of earth; where another
    /// road does, they are bridges. In between the land is the smoothest surface that joins them all.
    /// </summary>
    internal sealed class Settled
    {
        private const double Cell = 8, Soft = 7;
        private readonly TrackBuilder _b; private readonly double _floor, _far, _wave; private readonly bool _rails; private double[] _h, _deep; private int _nx, _nz; private double _x0, _z0;
        /// <summary>Set when there is no stadium: how the land runs out into the country.</summary>
        public OpenCountry Open;
        /// <summary>A city: whatever no road pulls down lies at street level.</summary>
        public bool Paved;
        public Settled(TrackBuilder b, double floor, double far, double wave, bool rails) { _b = b; _floor = floor; _far = far; _wave = wave; _rails = rails; }

        public double At(double x, double z)
        {
            if (Open == null || Open.Wild == null || Paved) return Smooth(x, z); double k = Open.Wildness(x, z, out double d); if (k <= 0) return Smooth(x, z); double w = Open.Wild(x, z, d); return k >= 1 ? w : DM.Lerp(Smooth(x, z), w, k);
        }

        /// <summary>The land that has settled around the roads, without the wild land beyond it.</summary>
        internal double Smooth(double x, double z)
        {
            if (Open == null) return Smooth(_h, x, z); double k = _deep == null ? 0 : Open.Sunk(x, z); return (k <= 0 ? Smooth(_h, x, z) : k >= 1 ? Deep(x, z) : DM.Lerp(Smooth(_h, x, z), Deep(x, z), k)) - Open.Fallen(x, z, out _);
        }
        private double Deep(double x, double z) { return Open.Floor(x, z, out double y) ? y : Smooth(_deep, x, z); }
        private double Smooth(double[] h, double x, double z)
        {
            if (h == null) return _floor; double u = DM.Clamp((x - _x0) / Cell, 1, _nx - 2.001), v = DM.Clamp((z - _z0) / Cell, 1, _nz - 2.001); int i = (int)u, j = (int)v; u -= i; v -= j;
            Weights(u, out double a0, out double a1, out double a2, out double a3); Weights(v, out double b0, out double b1, out double b2, out double b3);
            double Row(int r) { int k = r * _nx + i; return a0 * h[k - 1] + a1 * h[k] + a2 * h[k + 1] + a3 * h[k + 2]; } return b0 * Row(j - 1) + b1 * Row(j) + b2 * Row(j + 1) + b3 * Row(j + 2);
        }
        /// <summary>A cubic B-spline: the land has no crease anywhere.</summary>
        private static void Weights(double t, out double a, out double b, out double c, out double d) { double o = 1 - t; a = o * o * o / 6; b = (3 * t * t * t - 6 * t * t + 4) / 6; c = (-3 * t * t * t + 3 * t * t + 3 * t + 1) / 6; d = t * t * t / 6; }

        private struct Knot { public double X, Z, Y, W, S; public int Road; public bool Deep; }
        private enum Bed : byte { Bridge, Land, Low }

        public void Take(List<Road> roads)
        {
            // ---- every place of every road, in squares of 40 metres
            var knots = new List<Knot>(); var map = new Dictionary<long, List<int>>(); long Key(double x, double z) { return ((long)Math.Floor(x / 40) + 100000 << 24) | (long)Math.Floor(z / 40) + 100000; }
            for (int r = 0; r < roads.Count; r++)
            {
                var road = roads[r]; double last = -9;
                for (int k = 0; k < road.Spans.Count; k++)
                {
                    if (road.SpanGap[k]) continue; var sp = road.Spans[k];
                    for (int i = sp.I0; i <= sp.I1; i++)
                    {
                        var n = road.Nodes[i]; if (n.S - last < 2 && i < sp.I1) continue; last = n.S; double f = Math.Sqrt(n.R.x * n.R.x + n.R.z * n.R.z);
                        var q = new Knot { X = n.P.x, Z = n.P.z, Y = n.P.y, Deep = Open != null && Open.Below(n.P.x, n.P.z), W = Math.Max(n.WL + Slope(sp.Left, n.QL, n.KL), n.WR + Slope(sp.Right, n.QR, n.KR)) * Math.Max(0.25, f), S = n.S, Road = r }; long key = Key(q.X, q.Z); if (!map.TryGetValue(key, out var l)) map[key] = l = new List<int>(); l.Add(knots.Count); knots.Add(q);
                    }
                }
            }
            // Whether another road lies so far below and so near that no bank of earth fits in between, measured from the rims of its slopes.
            bool Over(int r, in RNode n, Span sp)
            {
                double f = Math.Max(0.25, Math.Sqrt(n.R.x * n.R.x + n.R.z * n.R.z)); Rim(sp.Left, n.QL, n.KL, out double la, out double lh); Rim(sp.Right, n.QR, n.KR, out double ra, out double rh); double wl = (n.WL + la) * f, wr = (n.WR + ra) * f, yl = n.P.y - n.R.y * (n.WL + la) + n.U.y * lh, yr = n.P.y + n.R.y * (n.WR + ra) + n.U.y * rh; bool deep = Open != null && Open.Below(n.P.x, n.P.z);
                for (int i = -2; i <= 2; i++) for (int j = -2; j <= 2; j++)
                {
                    if (!map.TryGetValue(Key(n.P.x + i * 40, n.P.z + j * 40), out var l)) continue;
                    foreach (int k in l)
                    {
                        var q = knots[k]; double dx = q.X - n.P.x, dz = q.Z - n.P.z, d = Math.Sqrt(dx * dx + dz * dz); if (q.Road == r && Math.Abs(q.S - n.S) < 1.35 * d + 8) continue; bool left = dx * n.R.x + dz * n.R.z < 0;
                        if (n.P.y - q.Y > 2.2 && d < Math.Max(n.WL, n.WR) * f + q.W + 3) return true; if (q.Deep != deep) continue; /* a wall of rock stands between the two */ double high = (left ? yl : yr) - q.Y; if (high > 2.2 && d < (left ? wl : wr) + q.W + 3 + 1.15 * (high - 2)) return true;
                    }
                }
                return false;
            }

            var pts = new List<V3>(); var share = new List<double>();
            for (int r = 0; r < roads.Count; r++)
            {
                // ---- which stretches lie on the ground
                var road = roads[r]; int count = road.Nodes.Count; var land = new bool[count];
                for (int k = 0; k < road.Spans.Count; k++)
                {
                    var sp = road.Spans[k]; if (road.SpanGap[k] || sp.Body != BodyKind.Slab && sp.Body != BodyKind.Deck || sp.Tunnel > 0 || sp.Carried) continue;
                    double steep = sp.Left.Kind == EdgeKind.Quarter && sp.Right.Kind == EdgeKind.Quarter ? 0.70 : 0.80; for (int i = sp.I0; i <= sp.I1; i++) { var n = road.Nodes[i]; if (n.U.y < steep || Math.Abs(n.T.y) > 0.5) continue; land[i] = !Over(r, n, sp); }
                }
                // A road that rolls right over leaves the ground and comes back to it nearly level: its edge would cut through the land otherwise.
                for (int i = 0; i < count; i++) if (Math.Abs(road.Nodes[i].R.y) > 0.9) { for (int j = i; j >= 0 && Math.Abs(road.Nodes[j].R.y) > 0.2; j--) land[j] = false; for (int j = i; j < count && Math.Abs(road.Nodes[j].R.y) > 0.2; j++) land[j] = false; }
                double S(int i) { return road.Nodes[i].S; } var wide = (bool[])land.Clone(); var air = new bool[count];
                for (int k = 0; k < road.Spans.Count; k++) if (road.SpanGap[k]) for (int i = road.Spans[k].I0; i <= road.Spans[k].I1; i++) air[i] = !land[i];
                for (int i = 0; i < count; i++) if (!land[i] && !air[i]) { for (int j = i; j >= 0 && S(i) - S(j) < 3; j--) wide[j] = false; for (int j = i; j < count && S(j) - S(i) < 3; j++) wide[j] = false; }
                for (int i = 0; i < count;) { int j = i; while (j < count && wide[j] == wide[i]) j++; if (wide[i] && S(j - 1) - S(i) < 24) for (int k = i; k < j; k++) wide[k] = false; i = j; }
                Bed Of(int i, Span sp)
                {
                    if (!wide[i] || !wide[i + 1]) return Bed.Bridge; double a = S(i), b = S(i + 1); if (sp.Body == BodyKind.Deck) return Bed.Low;
                    foreach (var q in road.Reliefs) if ((q.Kind == ReliefKind.Basin || q.Kind == ReliefKind.Teeth) && a < q.S1 + 2 && b > q.S0 - 2) return Bed.Low; return Bed.Land;
                }

                // ---- its spans, cut where the ground begins and ends
                var spans = new List<Span>(); var gaps = new List<bool>();
                for (int k = 0; k < road.Spans.Count; k++)
                {
                    var sp = road.Spans[k]; if (road.SpanGap[k] || sp.Body != BodyKind.Slab && sp.Body != BodyKind.Deck || sp.I1 <= sp.I0) { spans.Add(sp); gaps.Add(road.SpanGap[k]); continue; }
                    for (int i = sp.I0; i < sp.I1;)
                    {
                        var bed = Of(i, sp); int j = i + 1; while (j < sp.I1 && Of(j, sp) == bed) j++;
                        spans.Add(new Span { I0 = i, I1 = j, Lanes = sp.Lanes, Left = Edge(sp.Left, bed), Right = Edge(sp.Right, bed), Body = bed == Bed.Land ? BodyKind.Land : sp.Body, Low = bed == Bed.Low, Tunnel = sp.Tunnel, Style = sp.Style, On = sp.On, Bare = sp.Bare, Carried = sp.Carried }); gaps.Add(false); i = j;
                    }
                }
                road.Spans.Clear(); road.Spans.AddRange(spans); road.SpanGap.Clear(); road.SpanGap.AddRange(gaps);

                // ---- pools below the holes of its platforms
                foreach (var z in road.Zones)
                {
                    if (!z.Hole) continue; double m = (z.S0 + z.S1) * 0.5; int k = 0; while (k < spans.Count && !(spans[k].Low && road.Nodes[spans[k].I0].S <= m && road.Nodes[spans[k].I1].S >= m)) k++; if (k == spans.Count) continue;
                    double low = 1e9; for (int i = spans[k].I0; i <= spans[k].I1; i++) { var n = road.Nodes[i]; if (n.S > z.S0 - 4 && n.S < z.S1 + 4) for (int e = 0; e < 2; e++) low = Math.Min(low, n.Point(DM.Clamp(e == 0 ? z.X0 : z.X1, -n.WL, n.WR), 0).y); }
                    z.Pit = low - 1.7; var mid = road.Sample(m); double w = mid.WL + mid.WR; var a = Area.Lane(road, Math.Max(road.Nodes[spans[k].I0].S, z.S0 - 2.6), Math.Min(road.Nodes[spans[k].I1].S, z.S1 + 2.6), DM.Clamp01((z.X0 + mid.WL) / w), DM.Clamp01((z.X1 + mid.WL) / w), 2.6, 2.6);
                    _b.Ground.Ponds.Add(new Pond { Area = a, Level = z.Pit + 0.45, Depth = 0.45 }); _b.Ground.Paint(a, Surf.Deep, on: _b.Ground.Land);
                }

                // ---- what the land has to pass through
                for (int k = 0; k < spans.Count; k++)
                {
                    if (gaps[k] || spans[k].On != null || spans[k].Body != BodyKind.Land && !spans[k].Low) continue; double last = -9;
                    for (int i = spans[k].I0; i <= spans[k].I1; i++) { var n = road.Nodes[i]; double step = n.S - last; if (step < 5 && i < spans[k].I1) continue; last = n.S; step = Math.Min(step, 6); for (int side = -1; side <= 1; side++) { double x = side < 0 ? -n.WL : side > 0 ? n.WR : 0; V3 p = n.Point(x, road.HeightAt(n, x)); if (side != 0 && road.Rim(n, side, out double far, out double high)) { V3 o = new V3(n.R.x, 0, n.R.z).Normalized; p += o * (side * far); p.y = high; } pts.Add(p); share.Add(step / 3); } }
                }
            }

            // ---- the land itself: a mean of all that is near, and the floor of the stadium where nothing is
            var v = _b.Venue; double x1, z1; if (v != null) { _x0 = v.X - v.A - 24; _z0 = v.Z - v.B - 24; x1 = v.X + v.A + 24; z1 = v.Z + v.B + 24; }
            else { _x0 = _z0 = 1e9; x1 = z1 = -1e9; double m = Open.Reach + 24; foreach (var q in knots) { _x0 = Math.Min(_x0, q.X - m); _z0 = Math.Min(_z0, q.Z - m); x1 = Math.Max(x1, q.X + m); z1 = Math.Max(z1, q.Z + m); } }
            _nx = (int)Math.Ceiling((x1 - _x0) / Cell) + 1; _nz = (int)Math.Ceiling((z1 - _z0) / Cell) + 1; if (Open == null || !Open.Split) { _h = Mean(pts, share, _b.Venue != null || Paved); return; }
            var a0 = new List<V3>(); var a1 = new List<double>(); var b0 = new List<V3>(); var b1 = new List<double>(); for (int k = 0; k < pts.Count; k++) if (Open.Below(pts[k].x, pts[k].z)) { b0.Add(pts[k]); b1.Add(share[k]); } else { a0.Add(pts[k]); a1.Add(share[k]); }
            _h = Mean(a0, a1, _b.Venue != null || Paved); _deep = Mean(b0, b1, _b.Venue != null);
        }

        private double[] Mean(List<V3> pts, List<double> share, bool rest)
        {
            var v = _b.Venue; var h = new double[_nx * _nz]; double still = 2 / (_far * _far);
            var at = pts.ToArray(); var weight = share.ToArray();
            Rows.Run(_nz, j => { for (int i = 0; i < _nx; i++)
            {
                double x = _x0 + i * Cell, z = _z0 + j * Cell, sw = 0, sy = 0; for (int k = 0; k < at.Length; k++) { ref V3 p = ref at[k]; double dx = p.x - x, dz = p.z - z, d = dx * dx + dz * dz; if (d > 57600 && rest) continue; d += Soft * Soft; double w = weight[k] / (d * Math.Sqrt(d)); sw += w; sy += w * p.y; }
                double free = still / (sw + still), hills = _wave * (DM.Sin(x / 41 + _b.Info.Seed) * DM.Sin(z / 47 + 1.7) + 0.6 * DM.Sin((x + z) / 63 + 0.4 * _b.Info.Seed)); // without a stadium there is no floor to fall back to, only the hills
                h[j * _nx + i] = !rest ? (sw > 0 ? sy / sw : _floor) + free * hills : (sy + still * (_floor + hills)) / (sw + still);
            } });
            return h;
        }

        /// <summary>The upper end of a slope beside the lane: how far out and how high.</summary>
        private static void Rim(in EdgeDef e, double deploy, double part, out double far, out double high)
        {
            far = high = 0; if (e.Kind == EdgeKind.Quarter && deploy > 0.05 && part > 0.05) e.OnSlope(e.Slope * part, deploy, out far, out high, out _, out _);
        }

        /// <summary>How far a slope reaches beyond the lane.</summary>
        private static double Slope(in EdgeDef e, double deploy, double part) { return e.Kind == EdgeKind.Quarter && deploy > 0.05 && part > 0.05 ? e.SlopeReach * part : e.Kind == EdgeKind.None ? 0 : 0.8; }

        private EdgeDef Edge(EdgeDef e, Bed bed)
        {
            if (bed == Bed.Bridge) return e.Kind == EdgeKind.None || e.Kind == EdgeKind.Curb ? _rails ? EdgeDef.Rail : EdgeDef.Curb : e; if (e.Kind != EdgeKind.Quarter) return bed == Bed.Land ? EdgeDef.None : EdgeDef.Open;
            e.Earth = true; if (e.Rim != EdgeKind.Glass) { e.Rim = EdgeKind.Open; e.RimSize = 0; } return e;
        }
    }

    public sealed partial class TrackBuilder
    {
        private Settled _settled;
        /// <summary>
        /// A stadium whose land grows around the roads once they are finished: they keep their own heights, the ground comes to them.
        /// far: metres from any road at which the land is back at the floor. wave: height of the hills out there. rails: bridges have some.
        /// </summary>
        public Ground Settle(double halfX, double halfZ, Vista vista = Vista.None, double floor = 0, double square = 3, double far = 90, double wave = 2.5, bool rails = true)
        {
            var g = Stadium(halfX, halfZ, vista, floor, square, true); _settled = new Settled(this, floor, far, wave, rails); return g;
        }

        /// <summary>How the race's own land runs out into the country, null in a stadium.</summary>
        public OpenCountry Open { get; private set; }
        /// <summary>
        /// Open country: the land grows around the finished roads as in a stadium, but runs out into the location's own land instead of
        /// ending at a wall. near: metres beside every road that belong to it. far: metres over which they turn into the wild land.
        /// </summary>
        public Ground Country(double near = 34, double far = 46, double wave = 3, bool rails = true)
        {
            Open = new OpenCountry { Near = near, Far = far }; var s = _settled = new Settled(this, 0, 90, wave, rails) { Open = Open }; Open.Level = s.Smooth; return Shape((x, z) => _settled.At(x, z));
        }

        /// <summary>
        /// A city. The streets and squares lie at one level, and all of it can be driven on; cuttings follow the roads that run in them (see
        /// OpenCountry.Cut), and roofs are blocks. near: metres beside every road that are drawn with care.
        /// </summary>
        public Ground City(double near = 60)
        {
            Open = new OpenCountry { Near = near, Far = 20 }; var s = _settled = new Settled(this, 0, 60, 0, false) { Open = Open, Paved = true }; Open.Level = s.Smooth; return Shape((x, z) => _settled.At(x, z));
        }

        /// <summary>A port in open water: quays, piers and buildings are blocks and decks of the ground, and there is no land between them.</summary>
        public Ground Port(double bed = -4) { Open = new OpenCountry { Near = 0, Far = 0, Port = true, Level = (x, z) => bed }; var g = Shape((x, z) => bed); g.Afloat = true; return g; }
    }
}
