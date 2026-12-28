using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    /// <summary>
    /// A road under construction. Calls advance a cursor and emit frames whose curvature is continuous, so the car never
    /// sees a kink the designer did not ask for. Angles are degrees, distances metres, speeds km/h.
    ///
    /// Shape setters (Width, Dish, Deploy, Barriers) are targets: the next segment eases towards them.
    /// Topology setters (Lanes, Edges, Body, Tunnel) take effect at the cursor.
    /// </summary>
    public sealed partial class Road
    {
        private struct Shape
        {
            public double WL, WR, Dish, QL, QR, HL, HR, KL, KR, BL, BR;
            public static Shape Lerp(in Shape a, in Shape b, double t)
            {
                return new Shape
                {
                    WL = a.WL + (b.WL - a.WL) * t, WR = a.WR + (b.WR - a.WR) * t, Dish = a.Dish + (b.Dish - a.Dish) * t,
                    QL = a.QL + (b.QL - a.QL) * t, QR = a.QR + (b.QR - a.QR) * t, HL = a.HL + (b.HL - a.HL) * t, HR = a.HR + (b.HR - a.HR) * t,
                    KL = a.KL + (b.KL - a.KL) * t, KR = a.KR + (b.KR - a.KR) * t, BL = a.BL + (b.BL - a.BL) * t, BR = a.BR + (b.BR - a.BR) * t
                };
            }
        }

        public sealed class JumpInfo
        {
            public double S0, S1, Kmh, Air, MinKmh, Early;
            public V3 Lip, Touch;
            public double TakeoffPitch, LandPitch;
            /// <summary>Speed into the surface at the nominal touchdown (m/s).</summary>
            public double TouchSpeed;
        }

        public readonly TrackBuilder B;
        public readonly string Name;
        public readonly NodeList Nodes = new NodeList();
        public readonly List<Span> Spans = new List<Span>();
        public readonly List<bool> SpanGap = new List<bool>();
        public readonly List<JumpInfo> Jumps = new List<JumpInfo>();
        public readonly Dictionary<string, double> Marks = new Dictionary<string, double>();
        public readonly List<Relief> Reliefs = new List<Relief>();
        public readonly List<Zone> Zones = new List<Zone>();

        private V3 _p;
        private double _yaw, _pitch, _roll, _s;
        private Shape _cur, _next;
        private LaneDef[] _lanes = { new LaneDef(Surf.Asphalt, 1) };
        private EdgeDef _left = EdgeDef.Curb, _right = EdgeDef.Curb;
        private BodyKind _body = BodyKind.Slab;
        private double _tunnel, _pivot = 1; private bool _carried;
        private int _style;
        // Nodes from _run on are still provisional: their roll is filtered and their height corrected by Settle.
        private struct Raw { public V3 P; public double Yaw, Pitch, Roll, Pivot, Sigma, Speed, Camber, Sink; public Sheet On; }
        private Raw Here { get { return new Raw { P = _p, Yaw = _yaw, Pitch = _pitch, Roll = _roll, Pivot = _pivot, Sigma = _sigma, Speed = _kmh / 3.6, Camber = _camber, Sink = DM.Lerp(_sink0, _sink1, DM.Smooth(DM.Clamp01((_s - _sinkS) / _sinkL))), On = _on }; } }
        private readonly List<Raw> _raw = new List<Raw>(1024);
        private int _run = -1;
        private double _sigma = 9.5, _kmh = 200;
        // _dirty: the next segment opens a new span. _fresh: that span starts on its own node instead of sharing the last one.
        private bool _dirty = true, _fresh = true;

        public Road(TrackBuilder b, string name, in V3 p, double yawDeg, double pitchDeg, double rollDeg)
        {
            B = b; Name = name; _p = p; _yaw = yawDeg * DM.DEG; _pitch = pitchDeg * DM.DEG; _roll = rollDeg * DM.DEG;
            _cur = new Shape { WL = 8, WR = 8, HL = 1, HR = 1, KL = 1, KR = 1, BL = 22, BR = 22 };
            _next = _cur;
        }

        // ---------------------------------------------------------------- cursor
        public V3 Position { get { Settle(); return _p; } }
        public double Heading { get { return _yaw * DM.RAD2DEG; } }
        public double PitchDeg { get { return _pitch * DM.RAD2DEG; } }
        public double RollDeg { get { return (_roll + _tilt) * DM.RAD2DEG; } }
        public double Length { get { return _s; } }
        public Pose Cursor { get { Settle(); return new Pose(_p, Qd.FromYawPitchRoll(_yaw, _pitch, _roll + _tilt)); } }

        // ---------------------------------------------------------------- shape targets
        public Road Width(double w) { _next.WL = _next.WR = w * 0.5; return this; }
        public Road Width(double left, double right) { _next.WL = left; _next.WR = right; return this; }
        public Road Dish(double h) { _next.Dish = h; return this; }
        public Road Barriers(double left, double right) { _next.HL = left; _next.HR = right; return this; }
        /// <summary>
        /// Which part of the road stays level when it banks: 1 = the inner edge (the outer edge climbs, nothing falls away under
        /// the car), 0 = the centre line.
        /// </summary>
        public Road Pivot(double k) { _pivot = k; return this; }
        /// <summary>
        /// Speed the following road is meant for. It sets how gently the road rolls in and out of banking, so that the outer
        /// edge never drops away faster than the car can follow.
        /// </summary>
        public Road Speed(double kmh) { _kmh = kmh; _sigma = kmh / 3.6 * 0.17; return this; }
        /// <summary>Applies all shape targets immediately instead of over the next segment.</summary>
        public Road Now() { _cur = _next; _dirty = true; _fresh = true; return this; }

        // ---------------------------------------------------------------- topology
        public Road Lanes(params LaneDef[] lanes) { _lanes = lanes; _dirty = true; return this; }
        public Road Surface(Surf s) { return Lanes(new LaneDef(s, 1)); }
        public Road Edges(in EdgeDef left, in EdgeDef right)
        {
            // A slope never ends at an edge: where the next one is lower, or there is none, it comes down first.
            if (Nodes.Count > 1 && (Sinks(_left, left, _next.QL, _next.KL) || Sinks(_right, right, _next.QR, _next.KR))) return Fold(left, right);
            return Set(left, right);
        }
        private Road Set(in EdgeDef left, in EdgeDef right)
        {
            Begin(_left, left, _lateL, ref _cur.QL, ref _next.QL, ref _cur.KL, ref _next.KL, ref _changeL);
            Begin(_right, right, _lateR, ref _cur.QR, ref _next.QR, ref _cur.KR, ref _next.KR, ref _changeR);
            _lateL = _lateR = 0; _left = left; _right = right; _dirty = true; return this;
        }
        public Road Edges(in EdgeDef both) { return Edges(both, both); }
        /// <summary>Changes the edges of a stretch that exists already, regardless of where its segments begin. Null keeps an edge.</summary>
        public Road Fence(double s0, double s1, EdgeDef? left, EdgeDef? right)
        {
            Settle();
            int a = Cut(s0), b = Cut(s1);
            for (int i = 0; i < Spans.Count; i++)
            {
                var sp = Spans[i];
                if (SpanGap[i] || sp.I0 < a || sp.I1 > b) continue;
                if (left.HasValue) sp.Left = left.Value;
                if (right.HasValue) sp.Right = right.Value;
            }
            _dirty = true;
            return this;
        }
        /// <summary>Makes sure a span begins at the node next to s.</summary>
        private int Cut(double s)
        {
            int n = NodeIndex(DM.Clamp(s, 0, _s)); if (n + 1 < Nodes.Count && Nodes[n + 1].S - s < s - Nodes[n].S) n++;
            for (int i = 0; i < Spans.Count; i++)
            {
                var o = Spans[i];
                if (SpanGap[i] || n <= o.I0 || n >= o.I1) continue;
                Spans.Insert(i + 1, new Span { I0 = n, I1 = o.I1, Lanes = o.Lanes, Left = o.Left, Right = o.Right, Body = o.Body, Tunnel = o.Tunnel, Style = o.Style, On = o.On, Bare = o.Bare, Carried = o.Carried });
                SpanGap.Insert(i + 1, false); o.I1 = n;
                break;
            }
            return n;
        }
        public Road Body(BodyKind b) { _body = b; _dirty = true; return this; }
        public Road Tunnel(double height) { _tunnel = height; _dirty = true; return this; }
        /// <summary>From here a building beside the road carries it: no supports are put under it.</summary>
        public Road Carried(bool on = true) { _carried = on; _dirty = true; return this; }
        public Road Style(int s) { _style = s; _dirty = true; return this; }
        public Road Mark(string name) { Marks[name] = _s; return this; }

        // ---------------------------------------------------------------- features
        public Road Start() { B.AddGate(this, GateKind.Start, _s, _cur.WL, _cur.WR); return this; }
        /// <summary>visual: false when the place gives the finish a form of its own (Scenery.Goal).</summary>
        public Road Finish(bool visual = true) { B.AddGate(this, GateKind.Finish, _s, _cur.WL, _cur.WR, -1, visual); return _body == BodyKind.Trace ? Wide(_cur.WL, _cur.WR) : this; }
        public Road CP(int group = -1, bool visual = true) { B.AddGate(this, GateKind.Checkpoint, _s, _cur.WL, _cur.WR, group, visual); Launch(_kmh * 0.6); B.Gates[B.Gates.Count - 1].Planned = _kmh; return _body == BodyKind.Trace ? Wide(_cur.WL, _cur.WR) : this; }
        /// <summary>Sets the posts of the last gate on the land, so far to either side.</summary>
        public Road Wide(double left, double right) { var g = B.Gates[B.Gates.Count - 1]; g.Left = left; g.Right = right; g.HalfWidth = Math.Max(left, right); return this; }
        public Road Wide(double both) { return Wide(both, both); }
        /// <summary>Moves the last checkpoint so many metres forward, into the bend or whatever else is built next.</summary>
        public Road Ahead(double metres) { B.Gates[B.Gates.Count - 1].S += metres; return this; }
        /// <summary>Speed (km/h) the last checkpoint gives to a car that starts from it.</summary>
        public Road Launch(double kmh) { B.Gates[B.Gates.Count - 1].Launch = kmh; return this; }
        /// <summary>Advice for the first runs. It appears two and a half seconds before this place.</summary>
        public Road Tip(string text, double ahead = 0, string icon = null) { B.Tips.Add(new Tip { Road = this, S = _s + ahead, Text = text, Icon = icon }); return this; }
        public Road Boost(double ahead = 0, double x = 0, double width = 5, double length = 9) { B.AddPad(this, PadKind.Boost, _s + ahead, x, width, length); return this; }
        public Road Super(double ahead = 0, double x = 0, double width = 5, double length = 9) { B.AddPad(this, PadKind.Super, _s + ahead, x, width, length); return this; }
        /// <summary>Gate across the road: behind it the engine is off, until a Reset gate turns it on again.</summary>
        public Road Coast(double ahead = 0) { B.AddPad(this, PadKind.Coast, _s + ahead, 0, 0, 6); return this; }
        /// <summary>Gate across the road: behind it the engine works again.</summary>
        public Road Reset(double ahead = 0) { B.AddPad(this, PadKind.Reset, _s + ahead, 0, 0, 6); return this; }

        // ---------------------------------------------------------------- texture of the road: uneven stretches, holes, patches
        // All of these describe road that is still to come, 'ahead' metres from the cursor, so that the mesh can follow them.

        private Road Add(Relief r) { Reliefs.Add(r); return this; }
        /// <summary>Waves across the road, all of them rising from the road level. A negative height makes dips.</summary>
        public Road Rollers(double ahead, int count, double height, double wave, double x0 = double.NaN, double x1 = double.NaN)
        {
            return Add(new Relief { Kind = ReliefKind.Rollers, S0 = _s + ahead, S1 = _s + ahead + count * wave, H = height, Wave = wave, X0 = x0, X1 = x1 });
        }
        /// <summary>A single hump or, with a negative height, a dip.</summary>
        public Road Hump(double ahead, double height, double length, double x0 = double.NaN, double x1 = double.NaN) { return Rollers(ahead, 1, height, length, x0, x1); }
        public Road Moguls(double ahead, int count, double height, double wave, double pitch, double x0 = double.NaN, double x1 = double.NaN) { return Add(new Relief { Kind = ReliefKind.Moguls, S0 = _s + ahead, S1 = _s + ahead + count * wave, H = height, Wave = wave, Pitch = pitch, X0 = x0, X1 = x1 }); }
        /// <summary>Tilts the road to the right and back to the left, count times. Height is that of the raised edge.</summary>
        public Road Twist(double ahead, int count, double height, double wave) { return Add(new Relief { Kind = ReliefKind.Twist, S0 = _s + ahead, S1 = _s + ahead + count * wave, H = height, Wave = wave }); }
        /// <summary>A long hump that follows the road at offset x and splits it into two lines.</summary>
        public Road Ridge(double ahead, double length, double x, double width, double height) { return Add(new Relief { Kind = ReliefKind.Ridge, S0 = _s + ahead, S1 = _s + ahead + length, H = height, Wave = length, X0 = x - width * 0.5, X1 = x + width * 0.5 }); }
        /// <summary>Ramps in a row, each ending in a drop.</summary>
        public Road Teeth(double ahead, int count, double height, double wave, double x0 = double.NaN, double x1 = double.NaN) { return Add(new Relief { Kind = ReliefKind.Teeth, S0 = _s + ahead, S1 = _s + ahead + count * wave, H = height, Wave = wave, X0 = x0, X1 = x1 }); }

        /// <summary>Missing road between the offsets x0 and x1. Needs BodyKind.Deck.</summary>
        public Road Hole(double ahead, double length, double x0, double x1) { Zones.Add(new Zone { Hole = true, S0 = _s + ahead, S1 = _s + ahead + length, X0 = x0, X1 = x1 }); return this; }
        /// <summary>Another surface between the offsets x0 and x1.</summary>
        public Road Patch(double ahead, double length, double x0, double x1, Surf surf, bool tiles = false) { Zones.Add(new Zone { S0 = _s + ahead, S1 = _s + ahead + length, X0 = x0, X1 = x1, Surface = surf, Tiles = tiles }); return this; }

        /// <summary>
        /// Water across the road, or between two offsets. A slow car sinks in and loses its speed, a fast one that goes straight
        /// skims across; both leave with wet tyres. Belongs on level road.
        /// </summary>
        public Road Pool(double ahead, double length, double x0 = double.NaN, double x1 = double.NaN, double depth = 0.17)
        {
            double wet = Relief.Dry * Relief.Shore, bank = double.IsNaN(x0) ? 0 : Math.Min(1.4, (x1 - x0) * 0.3) * Relief.Dry;
            Zones.Add(new Zone { S0 = _s + ahead + wet, S1 = _s + ahead + length - wet, X0 = double.IsNaN(x0) ? -99 : x0 + bank, X1 = double.IsNaN(x1) ? 99 : x1 - bank, Surface = Surf.Water });
            return Add(new Relief { Kind = ReliefKind.Basin, S0 = _s + ahead, S1 = _s + ahead + length, H = -depth, Wave = length, X0 = x0, X1 = x1 });
        }

        /// <summary>Rows of the mesh for a segment that starts at s0: evenly spaced, denser on uneven road, exact where a zone begins or ends.</summary>
        private List<double> Rows(double s0, double len, int n)
        {
            var hard = new List<double>(); double end = s0 + len;
            foreach (var z in Zones) { if (z.S0 > s0 + 0.02 && z.S0 < end - 0.02) hard.Add(z.S0); if (z.S1 > s0 + 0.02 && z.S1 < end - 0.02) hard.Add(z.S1); }
            foreach (var r in Reliefs)
            {
                if (r.S1 <= s0 || r.S0 >= end) continue;
                if (r.S0 > s0 + 0.02 && r.S0 < end - 0.02) hard.Add(r.S0); if (r.S1 > s0 + 0.02 && r.S1 < end - 0.02) hard.Add(r.S1);
                if (r.Kind == ReliefKind.Teeth) for (double q = r.S0 + r.Wave; q < r.S1 + 0.01; q += r.Wave) foreach (double o in new[] { -0.02, 0.05 }) if (q + o > s0 + 0.02 && q + o < end - 0.02) hard.Add(q + o);
            }
            var u = new List<double>(n);
            if (hard.Count == 0 && !Reliefs.Exists(r => r.S0 < end && r.S1 > s0)) { for (int i = 1; i <= n; i++) u.Add(i / (double)n); return u; }
            hard.Sort(); hard.Add(end); double a = s0, ds = len / n;
            foreach (double b in hard)
            {
                if (b - a < 0.015) continue;
                double h = ds, mid = (a + b) * 0.5; foreach (var r in Reliefs) if (r.S0 < mid && r.S1 > mid) h = Math.Min(h, r.Step);
                int k = Math.Max(1, (int)Math.Ceiling((b - a) / h - 1e-6)); for (int i = 1; i <= k; i++) u.Add((a + (b - a) * i / k - s0) / len);
                a = b;
            }
            u[u.Count - 1] = 1; return u;
        }

        // ---------------------------------------------------------------- segments

        /// <summary>Integral of a trapezoid that rises over e, holds, and falls over e. Maps 0..1 to 0..1.</summary>
        private static double Ease(double u, double e)
        {
            if (u <= 0) return 0; if (u >= 1) return 1;
            if (e < 1e-6) return u;
            double h = 1.0 / (1.0 - e);
            if (u < e) return h * u * u / (2 * e);
            if (u > 1 - e) { double w = 1 - u; return 1 - h * w * w / (2 * e); }
            return h * (u - e * 0.5);
        }

        public Road Straight(double len) { double y = _yaw, p = _pitch, r = _roll; Emit(len, u => y, u => p, u => r); return this; }

        /// <summary>
        /// Horizontal arc. radius is the tightest radius on the centre line; curvature eases in and out over the given
        /// fraction of the length. bank leans into the turn; exitBank is held at the end for chained corners.
        /// </summary>
        public Road Turn(double deg, double radius, double bank = 0, double pitch = double.NaN, double exitBank = 0,
                         double ease = 0.25, double bankIn = 0.35, double bankOut = 0.35)
        {
            double a = deg * DM.DEG, len = Math.Abs(a) * radius / (1 - ease);
            double y0 = _yaw, p0 = _pitch, r0 = _roll, sg = deg < 0 ? -1 : 1;
            double p1 = double.IsNaN(pitch) ? _pitch : pitch * DM.DEG;
            double rb = bank * DM.DEG * sg, r1 = exitBank * DM.DEG * sg;
            Emit(len, u => y0 + a * Ease(u, ease), u => p0 + (p1 - p0) * Ease(u, 0.45),
                 u => u < bankIn ? DM.Lerp(r0, rb, DM.Smooth(u / bankIn)) : u > 1 - bankOut ? DM.Lerp(r1, rb, DM.Smooth((1 - u) / bankOut)) : rb);
            return this;
        }

        /// <summary>
        /// One bend whose slope swings on the way: over crests and through dips without straightening, so that the tyres get light
        /// and heavy in turn while the car is cornering. The slopes (degrees) are reached one after the other at even distances.
        /// </summary>
        public Road Swell(double deg, double radius, double bank, double ease, params double[] slopes)
        { Own();
            double a = deg * DM.DEG, len = Math.Abs(a) * radius / (1 - ease), y0 = _yaw, p0 = _pitch, r0 = _roll, rb = bank * DM.DEG * (deg < 0 ? -1 : 1); int n = slopes.Length;
            Emit(len, u => y0 + a * Ease(u, ease),
                 u => { double q = DM.Clamp01(u) * n; int i = Math.Min(n - 1, (int)q); return DM.Lerp(i == 0 ? p0 : slopes[i - 1] * DM.DEG, slopes[i] * DM.DEG, DM.Smooth(q - i)); },
                 u => u < 0.25 ? DM.Lerp(r0, rb, DM.Smooth(u / 0.25)) : u > 0.75 ? DM.Lerp(0, rb, DM.Smooth((1 - u) / 0.25)) : rb);
            return this;
        }

        /// <summary>
        /// One corner made of several radii without straightening in between, e.g. a bend that tightens. pairs are degrees
        /// and radius; the sign of the first angle sets the direction for all.
        /// </summary>
        public Road Compound(double bank, double pitch, double easeLen, params double[] pairs) { return Compound((k, most) => bank * DM.DEG * k / most, pitch, easeLen, pairs); }

        /// <summary>
        /// The same, but banked at every point just as steeply as a car at this speed needs it to feel no pull sideways, up to a
        /// steepest bank. The bank then leads the bend: the road for ice and plastic, where tyres cannot make up for it.
        /// </summary>
        public Road Balanced(double kmh, double most, double pitch, double easeLen, params double[] pairs) { double v = kmh / 3.6; return Compound((k, _) => Math.Min(most * DM.DEG, DM.Atan2(v * v * k, 24.8)), pitch, easeLen, pairs); }

        private Road Compound(Func<double, double, double> bank, double pitch, double easeLen, double[] pairs)
        {
            int n = pairs.Length / 2; double sg = pairs[0] < 0 ? -1 : 1;
            // curvature knots: ramp in, hold each radius, ramp between, ramp out
            var ks = new List<double> { 0 }; var ss = new List<double> { 0 }; double s = 0, prev = 0, carry = 0;
            for (int i = 0; i < n; i++)
            {
                double ang = Math.Abs(pairs[i * 2]) * DM.DEG, k = 1 / pairs[i * 2 + 1];
                double inA = 0.5 * (prev + k) * easeLen; s += easeLen; ss.Add(s); ks.Add(k);
                double outA = i == n - 1 ? 0.5 * k * easeLen : 0;
                double hold = Math.Max(0.5, (ang - inA - outA - carry) / k); s += hold; ss.Add(s); ks.Add(k); prev = k; carry = 0;
            }
            s += easeLen; ss.Add(s); ks.Add(0);
            double len = s, y0 = _yaw, p0 = _pitch, r0 = _roll, p1 = double.IsNaN(pitch) ? _pitch : pitch * DM.DEG, kMax = 0; foreach (double k in ks) kMax = Math.Max(kMax, k);
            // integral of the piecewise linear curvature, smoothed at the knots by the emission step
            Func<double, double> yaw = u =>
            {
                double d = u * len, a = 0;
                for (int i = 0; i + 1 < ss.Count; i++)
                {
                    double l = ss[i + 1] - ss[i]; if (l <= 0) continue; double t = DM.Clamp(d - ss[i], 0, l); if (t <= 0) break;
                    a += ks[i] * t + (ks[i + 1] - ks[i]) * t * t / (2 * l);
                }
                return a * sg;
            };
            Func<double, double> curv = u => { double d = u * len; for (int i = 0; i + 1 < ss.Count; i++) if (d <= ss[i + 1]) { double l = ss[i + 1] - ss[i]; return l <= 0 ? ks[i] : ks[i] + (ks[i + 1] - ks[i]) * DM.Smooth((d - ss[i]) / l); } return 0; };
            Emit(len, u => y0 + yaw(u), u => p0 + (p1 - p0) * Ease(u, 0.45), u => r0 * (1 - DM.Smooth(DM.Clamp01(u * 4))) + sg * bank(curv(u), kMax));
            return this;
        }

        /// <summary>Vertical curve to an absolute slope (positive = climbing) at a minimum vertical radius.</summary>
        public Road Slope(double toDeg, double radius, double ease = 0.25)
        { Own();
            double p0 = _pitch, p1 = toDeg * DM.DEG, y = _yaw, r = _roll;
            double len = Math.Max(0.5, Math.Abs(p1 - p0) * radius / (1 - ease));
            Emit(len, u => y, u => p0 + (p1 - p0) * Ease(u, ease), u => r);
            return this;
        }

        /// <summary>S-shaped change of height that starts and ends at the current slope.</summary>
        public Road Hill(double rise, double len, double turnDeg = 0)
        { Own();
            double y0 = _yaw, p0 = _pitch, r = _roll, a = turnDeg * DM.DEG;
            Func<double, double> shape = u => { double k = u < 0.5 ? DM.Smoother(u * 2) : DM.Smoother((1 - u) * 2); return k; };
            double lo = -1.2, hi = 1.2;
            for (int it = 0; it < 50; it++)
            {
                double th = (lo + hi) * 0.5, sum = 0; const int N = 200;
                for (int i = 0; i < N; i++) sum += DM.Sin(p0 + th * shape((i + 0.5) / N));
                sum *= len / N;
                if (sum < rise + len * DM.Sin(p0)) lo = th; else hi = th;
            }
            double theta = (lo + hi) * 0.5;
            Emit(len, u => y0 + a * Ease(u, 0.3), u => p0 + theta * shape(u), u => r);
            return this;
        }

        /// <summary>Changes bank to an absolute roll angle (positive = right side down). May exceed 90 for inverted roads.</summary>
        public Road Bank(double toDeg, double len)
        {
            double y = _yaw, p = _pitch, r0 = _roll, r1 = toDeg * DM.DEG;
            Emit(len, u => y, u => p, u => DM.Lerp(r0, r1, DM.Smoother(u)));
            if (Math.Abs(_roll) > DM.PI + 1e-6)
            {
                Settle();
                while (_roll > DM.PI + 1e-6) _roll -= DM.TAU;
                while (_roll < -DM.PI - 1e-6) _roll += DM.TAU;
                Rebase();
            }
            return this;
        }

        /// <summary>
        /// Half loop followed by half a roll: the road climbs, comes back overhead and turns the right way up again, heading
        /// the other way.
        /// </summary>
        public Road Immelmann(double radius, double rollLen, double shift = 0, double exitPitch = 0)
        {
            double p0 = _pitch, y0 = _yaw, len = (DM.PI - p0) * radius * 1.18, a = shift;
            Emit(len, u => y0 + a * DM.DEG * u, u => p0 + (DM.PI + exitPitch * DM.DEG - p0) * Ease(u, 0.15), u => 0);
            double y1 = _yaw, p1 = _pitch;
            Emit(rollLen, u => y1, u => p1, u => DM.PI * DM.Smoother(u));
            Settle();
            _yaw = y1 + DM.PI; _pitch = DM.PI - p1; _roll = 0;
            Rebase();
            return this;
        }

        /// <summary>The cursor now describes the same frame with other angles; the last provisional node has to agree.</summary>
        private void Rebase()
        {
            if (_raw.Count == Nodes.Count && _raw.Count > 0) _raw[_raw.Count - 1] = Here;
        }

        /// <summary>General segment: turn, slope and roll together.</summary>
        public Road Arc(double len, double turnDeg, double pitchDeg, double rollDeg, double ease = 0.3)
        { Own();
            double y0 = _yaw, p0 = _pitch, r0 = _roll, a = turnDeg * DM.DEG, p1 = pitchDeg * DM.DEG, r1 = rollDeg * DM.DEG;
            Emit(len, u => y0 + a * Ease(u, ease), u => p0 + (p1 - p0) * Ease(u, 0.45), u => DM.Lerp(r0, r1, DM.Smoother(u)));
            return this;
        }

        /// <summary>
        /// A free ribbon in one piece: turn (against the direction in which it begins), slope and roll at equal steps of its length, the last
        /// value at its end, with a smooth curve through all of them. Where a road has to rise, turn and roll over at the same time every
        /// joint between simple pieces is felt; here there are none.
        /// </summary>
        public Road Ribbon(double len, double[] turnDeg, double[] pitchDeg, double[] rollDeg)
        { Own();
            double y0 = _yaw; var yaw = Curve(0, turnDeg); var pitch = Curve(_pitch * DM.RAD2DEG, pitchDeg); var roll = Curve(_roll * DM.RAD2DEG, rollDeg);
            Emit(len, u => y0 + yaw(u) * DM.DEG, u => pitch(u) * DM.DEG, u => roll(u) * DM.DEG); return this;
        }

        /// <summary>Smooth curve through values at equal steps of 0..1 that begins and ends level.</summary>
        private static Func<double, double> Curve(double first, double[] more)
        {
            int n = more.Length; var v = new double[n + 1]; v[0] = first; for (int i = 0; i < n; i++) v[i + 1] = more[i];
            // slopes from the condition that the curvature has no steps
            var c = new double[n + 1]; var m = new double[n + 1]; for (int i = 1; i < n; i++) { double d = 4 - c[i - 1]; c[i] = 1 / d; m[i] = (3 * (v[i + 1] - v[i - 1]) - m[i - 1]) / d; } for (int i = n - 1; i > 0; i--) m[i] -= c[i] * m[i + 1];
            return u => { double x = DM.Clamp01(u) * n; int i = Math.Min(n - 1, (int)x); double t = x - i, q = 1 - t; return v[i] * (1 + 2 * t) * q * q + m[i] * t * q * q + v[i + 1] * t * t * (3 - 2 * t) - m[i + 1] * t * t * q; };
        }

        /// <summary>Length of a loop from its beginning to the point where the road has turned by so many degrees (180 = top).</summary>
        public static double LoopAt(double top, double bottom, double degrees, double power = 2.2)
        {
            double sum = 0, d = DM.DEG * 0.5; int n = (int)Math.Round(degrees * 2);
            for (int i = 0; i < n; i++) sum += (top + (bottom - top) * DM.Pow((1 + DM.Cos((i + 0.5) * d)) * 0.5, power)) * d;
            return sum;
        }

        /// <summary>Half a loop: the road climbs and comes back overhead, upside down. It stays so until Bank turns it.</summary>
        public Road Rise(double top, double bottom, double shift = 0, double power = 2.2)
        {
            Settle();
            V3 p0 = _p; Qd q = Qd.FromYawPitchRoll(_yaw, _pitch, 0); V3 T0 = q.Forward, U0 = q.Up, R0 = q.Right; const int N = 360;
            var px = new double[N + 1]; var py = new double[N + 1]; var sl = new double[N + 1];
            for (int i = 1; i <= N; i++) { double th = (i - 0.5) * DM.PI / N, d = (top + (bottom - top) * DM.Pow((1 + DM.Cos(th)) * 0.5, power)) * DM.PI / N; px[i] = px[i - 1] + DM.Cos(th) * d; py[i] = py[i - 1] + DM.Sin(th) * d; sl[i] = sl[i - 1] + d; }
            double len = sl[N];
            void Find(double u, out int lo, out double t) { double s = u * len; lo = 0; int hi = N; while (hi - lo > 1) { int m = (lo + hi) >> 1; if (sl[m] <= s) lo = m; else hi = m; } t = (s - sl[lo]) / (sl[hi] - sl[lo]); }
            Func<double, V3> pos = u =>
            {
                Find(u, out int i, out double t); V3 p = p0 + T0 * (px[i] + (px[i + 1] - px[i]) * t) + U0 * (py[i] + (py[i + 1] - py[i]) * t) + R0 * (shift * DM.Smoother(DM.Clamp01(u)));
                return u > 1 ? p0 + T0 * (px[N] - (u - 1) * len) + U0 * py[N] + R0 * shift : p;
            };
            double y0 = _yaw, pi0 = _pitch;
            EmitCurve(pos, (u, t) => { Find(u, out int i, out double f); double th = (i + f) * DM.PI / N; return V3.Reject(U0 * DM.Cos(th) - T0 * DM.Sin(th), t).Normalized; }, (int)Math.Ceiling(len / Math.Min(0.7, Math.Sqrt(8 * 0.0025 * top)) - 1e-6));
            _yaw = y0 + DM.PI; _pitch = -pi0; _roll = DM.PI; Rebase();
            return this;
        }

        /// <summary>
        /// Vertical loop. The radius shrinks from bottom to top so the load on the car stays even, and the exit is moved
        /// sideways by shift so it clears the entry.
        /// </summary>
        public Road Loop(double top, double bottom, double shift, double power = 2.2)
        {
            Settle();
            V3 p0 = _p; Qd q = Qd.FromYawPitchRoll(_yaw, _pitch, 0);
            V3 T0 = q.Forward, U0 = q.Up, R0 = q.Right;
            const int N = 720;
            var px = new double[N + 1]; var py = new double[N + 1]; var sl = new double[N + 1];
            for (int i = 1; i <= N; i++)
            {
                double th = (i - 0.5) * DM.TAU / N;
                double r = top + (bottom - top) * DM.Pow((1 + DM.Cos(th)) * 0.5, power);
                double d = r * DM.TAU / N;
                px[i] = px[i - 1] + DM.Cos(th) * d; py[i] = py[i - 1] + DM.Sin(th) * d;
                sl[i] = sl[i - 1] + d;
            }
            double len = sl[N];
            Func<double, V3> pos = u =>
            {
                double s = u * len; int lo = 0, hi = N;
                while (hi - lo > 1) { int m = (lo + hi) >> 1; if (sl[m] <= s) lo = m; else hi = m; }
                double t = (s - sl[lo]) / (sl[hi] - sl[lo]);
                double x = px[lo] + (px[hi] - px[lo]) * t, y = py[lo] + (py[hi] - py[lo]) * t;
                return p0 + T0 * x + U0 * y + R0 * (shift * DM.Smoother(u));
            };
            double step = Math.Min(0.7, Math.Sqrt(8 * 0.0025 * top));
            EmitCurve(pos, (u, t) =>
            {
                double s = u * len; int lo = 0, hi = N;
                while (hi - lo > 1) { int m = (lo + hi) >> 1; if (sl[m] <= s) lo = m; else hi = m; }
                double th = (lo + (s - sl[lo]) / (sl[hi] - sl[lo])) * DM.TAU / N;
                V3 up = U0 * DM.Cos(th) - T0 * DM.Sin(th);
                return V3.Reject(up, t).Normalized;
            }, (int)Math.Ceiling(len / step - 1e-6));
            return this;
        }

        /// <summary>
        /// Barrel roll: the road winds once around an axis 'height' above it, so the car rides the inside of a cylinder.
        /// turns is signed; positive climbs the left wall first.
        /// </summary>
        public Road Barrel(double len, double height, double turns = 1)
        {
            Settle();
            V3 p0 = _p; Qd q = Qd.FromYawPitchRoll(_yaw, _pitch, 0);
            V3 T0 = q.Forward, U0 = q.Up, R0 = q.Right;
            Func<double, double> phi = u => turns * DM.TAU * Ease(u, 0.42);
            Func<double, V3> pos = u =>
            {
                DM.SinCos(phi(u), out double s, out double c);
                return p0 + T0 * (len * u) + U0 * (height - height * c) - R0 * (height * s);
            };
            EmitCurve(pos, (u, t) =>
            {
                DM.SinCos(phi(u), out double s, out double c);
                return V3.Reject(U0 * c + R0 * s, t).Normalized;
            }, (int)Math.Ceiling(len / 0.7 - 1e-6));
            return this;
        }

        /// <summary>Smooth connector to an exact frame. tension scales how far each end keeps its direction.</summary>
        public Road To(in Pose target, double tension = 1.0, double midBank = 0)
        {
            Pose a = Cursor, b = target;
            double dist = (b.p - a.p).Length;
            V3 m0 = a.q.Forward * (dist * tension), m1 = b.q.Forward * (dist * tension);
            V3 p0 = a.p, p1 = b.p;
            Vec(b.q, out double yaw1, out double pitch1, out double roll1);
            Absolute(); double r0 = _roll, r1 = roll1, mb = midBank * DM.DEG;
            // quintic with zero end curvature so joints stay smooth
            Func<double, V3> pos = u =>
            {
                double u2 = u * u, u3 = u2 * u, u4 = u3 * u, u5 = u4 * u;
                double h0 = 1 - 10 * u3 + 15 * u4 - 6 * u5, h1 = u - 6 * u3 + 8 * u4 - 3 * u5;
                double h4 = -4 * u3 + 7 * u4 - 3 * u5, h5 = 10 * u3 - 15 * u4 + 6 * u5;
                return p0 * h0 + m0 * h1 + m1 * h4 + p1 * h5;
            };
            double len = 0; V3 prev = p0;
            for (int i = 1; i <= 200; i++) { V3 c = pos(i / 200.0); len += (c - prev).Length; prev = c; }
            EmitCurve(pos, (u, t) =>
            {
                V3 r = V3.Cross(V3.Up, t).Normalized; V3 up = V3.Cross(t, r);
                double roll = DM.Lerp(r0, r1, DM.Smoother(u)) + mb * DM.Sin(DM.PI * DM.Smooth(u));
                return V3.RotateAbout(up, t, -roll);
            }, (int)Math.Ceiling(len / 1.0 - 1e-6));
            _p = p1; _yaw = yaw1; _pitch = pitch1; _roll = roll1;
            return this;
        }

        /// <summary>Lifts off here: no surface until the cursor has moved by the given amounts in the heading frame.</summary>
        public Road Gap(double forward, double up, double right = 0, double landPitchDeg = 0, double turnDeg = 0)
        {
            Pose a = Cursor;
            DM.SinCos(_yaw, out double s, out double c);
            V3 f = new V3(s, 0, c), r = new V3(c, 0, -s);
            V3 p1 = _p + f * forward + V3.Up * up + r * right;
            double y1 = _yaw + turnDeg * DM.DEG, pt = landPitchDeg * DM.DEG;
            Flight(a, new Pose(p1, Qd.FromYawPitchRoll(y1, pt, 0)));
            _p = p1; _yaw = y1; _pitch = pt; _roll = _tilt = 0;
            return this;
        }

        /// <summary>
        /// Jump solved from the car's own flight model. The landing surface begins just under the path of the slowest car
        /// that is meant to make it (min km/h, after 'air' seconds) and is tilted to that car's descent plus relief. Faster
        /// cars fly over the start and settle further down the ramp; the nominal touchdown is recorded for the design report.
        /// landPitch overrides the tilt.
        /// </summary>
        public Road Jump(double kmh, double min, double air, double relief = 2.5, double clearance = 0.45, double landPitch = double.NaN, double turnDeg = 0)
        {
            Pose a = Cursor;
            V3 dir = a.q.Forward;
            B.Ballistic(a.p, dir * (min / 3.6), air, out V3 pm, out V3 vm);
            V3 start = pm - V3.Up * clearance;
            double y1 = _yaw + turnDeg * DM.DEG;
            DM.SinCos(_yaw, out double sy, out double cy);
            V3 flat = new V3(sy, 0, cy);
            double pt = double.IsNaN(landPitch) ? DM.Atan2(vm.y, Math.Sqrt(vm.x * vm.x + vm.z * vm.z)) + relief * DM.DEG : landPitch * DM.DEG;
            FlightHit(a.p, dir * (kmh / 3.6), start, flat, pt, out V3 touch, out V3 vt, out double airNom);
            Qd q1 = Qd.FromYawPitchRoll(y1, pt, 0);
            var info = new JumpInfo
            {
                S0 = _s, Kmh = kmh, MinKmh = min, Air = airNom, Early = V3.Dot(touch - start, q1.Forward), Lip = a.p, Touch = touch, TakeoffPitch = PitchDeg, LandPitch = pt * DM.RAD2DEG,
                TouchSpeed = -V3.Dot(vt, q1.Up)
            };
            Flight(a, new Pose(start, q1), dir * (kmh / 3.6));
            info.S1 = _s;
            Jumps.Add(info);
            _p = start; _yaw = y1; _pitch = pt; _roll = _tilt = 0;
            return this;
        }

        /// <summary>Where a flight from p meets the plane that leaves 'start' at the given pitch.</summary>
        private void FlightHit(in V3 p, in V3 v, in V3 start, in V3 flat, double pitch, out V3 hit, out V3 vel, out double time)
        {
            double tan = DM.Tan(pitch); V3 a = p, b = v; time = 0;
            for (int i = 0; i < 3000; i++)
            {
                B.Ballistic(a, b, 0.004, out V3 a2, out V3 b2);
                a = a2; b = b2; time += 0.004;
                double along = V3.Dot(a - start, flat);
                if (along > 0 && a.y <= start.y + along * tan) break;
            }
            hit = a; vel = b;
        }

        // ---------------------------------------------------------------- emission

        private void Flight(in Pose a, in Pose b, V3 vel = default(V3))
        {
            Settle();
            if (Nodes.Count == 0) PushCursor();
            var span = new Span { I0 = Nodes.Count - 1, Lanes = _lanes, Left = _left, Right = _right, Body = _body, Tunnel = 0, Style = _style };
            double dist = (b.p - a.p).Length;
            V3 m0 = vel.LengthSq > 1 ? vel.Normalized * dist : a.q.Forward * dist, m1 = b.q.Forward * dist;
            int n = Math.Max(4, (int)Math.Ceiling(dist / 3 - 1e-6));
            V3 prev = a.p;
            for (int i = 1; i <= n; i++)
            {
                double u = i / (double)n;
                V3 p = V3.Hermite(a.p, m0, b.p, m1, u);
                Qd q = Qd.Slerp(a.q, b.q, u);
                _s += (p - prev).Length; prev = p;
                Push(p, q.Forward, q.Up, Shape.Lerp(_cur, _next, u));
            }
            span.I1 = Nodes.Count - 1;
            Spans.Add(span); SpanGap.Add(true);
            _cur = _next; _dirty = true; _fresh = true;
        }

        private static void Vec(in Qd q, out double yaw, out double pitch, out double roll)
        {
            V3 f = q.Forward, u = q.Up;
            yaw = DM.Atan2(f.x, f.z);
            pitch = DM.Asin(DM.Clamp(f.y, -1, 1));
            V3 r0 = V3.Cross(V3.Up, f).Normalized, u0 = V3.Cross(f, r0);
            roll = DM.Atan2(V3.Dot(u, r0), V3.Dot(u, u0));
        }

        private void Begin()
        {
            if (!_dirty && Spans.Count > 0) return;
            if (_fresh || Nodes.Count == 0) PushCursor();
            Spans.Add(new Span
            {
                I0 = Nodes.Count - 1, I1 = Nodes.Count - 1, Lanes = _lanes, Left = _left, Right = _right, Body = _body, Tunnel = _tunnel, Style = _style, On = _on, Bare = _bare, Carried = _carried
            });
            SpanGap.Add(false);
            _dirty = false; _fresh = false;
        }

        private void CloseSpan()
        {
            if (Spans.Count > 0 && !SpanGap[Spans.Count - 1]) Spans[Spans.Count - 1].I1 = Nodes.Count - 1;
        }

        private void PushCursor()
        {
            Qd q = Qd.FromYawPitchRoll(_yaw, _pitch, _roll + _tilt);
            Push(_p, q.Forward, q.Up, _cur);
        }

        private void Push(in V3 p, in V3 t, in V3 up, in Shape sh)
        {
            V3 r = V3.Cross(up, t).Normalized;
            V3 u = V3.Cross(t, r);
            Nodes.Add(new RNode
            {
                S = _s, P = p, T = t, U = u, R = r, WL = sh.WL, WR = sh.WR, Dish = sh.Dish, QL = sh.QL, QR = sh.QR, HL = sh.HL, HR = sh.HR, KL = sh.KL, KR = sh.KR, BL = sh.BL, BR = sh.BR
            });
        }

        /// <summary>How far the centre line rises when the road banks about its pivot.</summary>
        private static double BankLift(double roll, double half, double pivot)
        {
            // Past vertical the lift shrinks again, so an inverted road is level with where it started.
            double sr = DM.Sin(roll);
            return pivot * half * (Math.Sqrt(sr * sr + 0.01) - 0.1);
        }

        private void Emit(double len, Func<double, double> yaw, Func<double, double> pitch, Func<double, double> roll)
        {
            if (len <= 0.01) return;
            Begin(); if (_follow) pitch = u => 0;
            if (_run < 0) _run = Nodes.Count - 1;
            while (_raw.Count < Nodes.Count) _raw.Add(Here);
            double kv = 1e-6, kh = 1e-6, tw = 1e-6, rMin = 1e9, rMax = -1e9;
            const int Q = 64;
            for (int i = 0; i < Q; i++)
            {
                double u0 = i / (double)Q, u1 = (i + 1) / (double)Q, um = (u0 + u1) * 0.5, dl = len / Q, r = roll(um);
                double dy = Math.Abs(yaw(u1) - yaw(u0)) * Math.Abs(DM.Cos(pitch(um))) / dl, dp = Math.Abs(pitch(u1) - pitch(u0)) / dl, dr = Math.Abs(roll(u1) - roll(u0)) / dl;
                DM.SinCos(r, out double sr, out double cr); sr = Math.Abs(sr); cr = Math.Abs(cr); rMin = Math.Min(rMin, r); rMax = Math.Max(rMax, r);
                kv = Math.Max(kv, dp * cr + dy * sr); kh = Math.Max(kh, dy * cr + dp * sr); tw = Math.Max(tw, dr);
            }
            // The filter in Settle limits how fast the road can really roll, whatever this segment asks for.
            tw = Math.Max(Math.Min(tw, (rMax - rMin) / (2.5 * _sigma)), 0.12 / (2.5 * _sigma));
            double ds = Math.Min(B.MaxStep, Math.Min(Math.Sqrt(8 * 0.0015 / kv), Math.Sqrt(8 * 0.010 / kh)));
            ds = DM.Clamp(Math.Min(ds, 0.035 / tw), 0.4, B.MaxStep);
            int n = Math.Max(1, (int)Math.Ceiling(len / ds - 1e-6));
            const int Sub = 8; V3 p = _p; double s0 = _s, done = 0; Shape sh = _cur;
            foreach (double u in Rows(s0, len, n))
            {
                double du = (u - done) / Sub;
                for (int k = 0; k < Sub; k++)
                {
                    double um = done + (k + 0.5) * du;
                    DM.SinCos(yaw(um), out double sy, out double cy); DM.SinCos(pitch(um), out double sp, out double cp);
                    p += new V3(sy * cp, sp, cy * cp) * (len * du);
                }
                done = u;
                _yaw = yaw(u); _pitch = pitch(u); _roll = roll(u); _p = p; _s = s0 + len * u;
                Qd q = Qd.FromYawPitchRoll(_yaw, _pitch, _roll);
                _raw.Add(Here);
                sh = Shape.Lerp(_cur, _next, DM.Smooth(u));
                _changeL.Apply(_s, ref sh.QL, ref sh.KL, ref sh.HL); _changeR.Apply(_s, ref sh.QR, ref sh.KR, ref sh.HR);
                Push(_p, q.Forward, q.Up, sh);
            }
            _cur = _next; if (_changeL.S1 > _s + 1e-6) { _cur.QL = sh.QL; _cur.KL = sh.KL; _cur.HL = sh.HL; } else _changeL = default(Change); if (_changeR.S1 > _s + 1e-6) { _cur.QR = sh.QR; _cur.KR = sh.KR; _cur.HR = sh.HR; } else _changeR = default(Change);
            CloseSpan();
        }

        /// <summary>
        /// Turns the provisional nodes of the current run into final ones. The roll profile is filtered with a Gaussian whose
        /// width follows the design speed, the road is raised so that banking pivots about its inner edge, and frames are
        /// rebuilt from the result. Both ends of the run keep their exact roll, so whatever joins there still fits.
        /// </summary>
        private void Settle()
        {
            if (_run < 0) return;
            int i0 = _run, i1 = Nodes.Count - 1; _run = -1;
            if (i1 <= i0) { return; }
            int n = i1 - i0 + 1; if (_follow) { var a = _raw[i0]; var b = _raw[i0 + 1]; a.On = b.On; if (Guided(i0)) { a.Roll = b.Roll; a.Sink = b.Sink; } else if (_seam == i0) a.Roll = _seamRoll; _raw[i0] = a; }
            var s = new double[n]; var r = new double[n]; var o = new double[n]; var lift = new double[n]; double[] tilt = null;
            for (int i = 0; i < n; i++) { s[i] = Nodes[i0 + i].S; r[i] = _raw[i0 + i].Roll; }
            if (_follow) tilt = Lie(i0, n, s);
            double sa = s[0], sb = s[n - 1];
            Func<double, double> at = x =>
            {
                // odd reflection keeps the end values and their slope
                if (x < sa) return 2 * r[0] - Lookup(s, r, Math.Min(sb, 2 * sa - x));
                if (x > sb) return 2 * r[n - 1] - Lookup(s, r, Math.Max(sa, 2 * sb - x));
                return Lookup(s, r, x);
            };
            // The width of the filter follows the design speed, but only gradually, or the road would twist where the speed changes.
            var wide = new double[n]; for (int i = 0; i < n; i++) wide[i] = _raw[i0 + i].Sigma;
            for (int i = 1; i < n; i++) wide[i] = Math.Min(wide[i], wide[i - 1] + 0.12 * (s[i] - s[i - 1]));
            for (int i = n - 2; i >= 0; i--) wide[i] = Math.Min(wide[i], wide[i + 1] + 0.12 * (s[i + 1] - s[i]));
            for (int i = 0; i < n; i++)
            {
                double sg = wide[i], sum = 0, wt = 0; const int K = 14;
                for (int k = -K; k <= K; k++) { double d = k * 2.6 / K, w = DM.Exp(-0.5 * d * d); sum += w * at(s[i] + d * sg); wt += w; }
                o[i] = i == 0 || i == n - 1 ? r[i] : sum / wt;
            }
            for (int i = 0; i < n; i++) { var nd = Nodes[i0 + i]; lift[i] = BankLift(o[i], 0.5 * (nd.WL + nd.WR), _raw[i0 + i].Pivot); }
            double l0 = lift[0];
            for (int i = 0; i < n; i++)
            {
                var q = _raw[i0 + i]; q.P += V3.Up * (lift[i] - l0); q.Roll = o[i] + (tilt != null ? tilt[i] : 0); _raw[i0 + i] = q;
            }
            for (int i = 0; i < n; i++)
            {
                int a = i, b = i; while (a > 0 && s[i] - s[a] < 0.02) a--; while (b < n - 1 && s[b] - s[i] < 0.02) b++;
                var w = _raw[i0 + i]; double ds = s[b] - s[a], rise = ds > 1e-6 ? (lift[b] - lift[a]) / ds : 0;
                double pv = DM.Atan2(DM.Sin(w.Pitch) + rise, DM.Cos(w.Pitch));
                Qd rot = Qd.FromYawPitchRoll(w.Yaw, pv, w.Roll);
                var nd = Nodes[i0 + i];
                V3 t = rot.Forward, rr = V3.Cross(rot.Up, t).Normalized;
                nd.P = w.P; nd.T = t; nd.R = rr; nd.U = V3.Cross(t, rr);
                Nodes[i0 + i] = nd;
            }
            _p = _raw[i1].P; if (tilt != null) { _tilt = tilt[n - 1]; _pitch = _raw[i1].Pitch; _seam = i1; _seamRoll = o[n - 1]; }
        }

        private static double Lookup(double[] s, double[] r, double x)
        {
            int lo = 0, hi = s.Length - 1; if (x <= s[0]) return r[0]; if (x >= s[hi]) return r[hi];
            while (hi - lo > 1) { int m = (lo + hi) >> 1; if (s[m] <= x) lo = m; else hi = m; }
            double d = s[hi] - s[lo]; return d < 1e-9 ? r[hi] : r[lo] + (r[hi] - r[lo]) * (x - s[lo]) / d;
        }

        private void EmitCurve(Func<double, V3> pos, Func<double, V3, V3> up, int n)
        {
            Settle(); Absolute();
            Begin();
            V3 prev = _p; double e = 0.25 / n, whole = 0;
            { V3 a = _p; for (int i = 1; i <= n; i++) { V3 b = pos(i / (double)n); whole += (b - a).Length; a = b; } }
            foreach (double u in Rows(_s, whole, n))
            {
                V3 p = pos(u);
                V3 t = (pos(Math.Min(1, u + e)) - pos(u - e)).Normalized;
                _s += (p - prev).Length; prev = p;
                Push(p, t, up(u, t), Shape.Lerp(_cur, _next, DM.Smooth(u)));
            }
            _cur = _next; _p = prev;
            CloseSpan();
        }

        /// <summary>Computes curvature after all segments exist.</summary>
        public void Finalise()
        {
            Settle(); Check();
            for (int i = 0; i < Nodes.Count; i++)
            {
                int a = i, b = i;
                while (a > 0 && Nodes[i].S - Nodes[a].S < 0.05) a--;
                while (b < Nodes.Count - 1 && Nodes[b].S - Nodes[i].S < 0.05) b++;
                var n = Nodes[i];
                double ds = Nodes[b].S - Nodes[a].S;
                if (ds > 1e-6)
                {
                    V3 dt = (Nodes[b].T - Nodes[a].T) / ds;
                    n.Kh = V3.Dot(dt, n.R); n.Kv = V3.Dot(dt, n.U);
                }
                Nodes[i] = n;
            }
        }

        /// <summary>Design mistakes are cheaper to find here than on the track.</summary>
        private void Check()
        {
            foreach (var r in Reliefs) Within(r.S0, r.S1, r.Kind.ToString());
            foreach (var z in Zones)
            {
                Within(z.S0, z.S1, z.Hole ? "hole" : "patch");
                if (!z.Hole) continue;
                var sp = SpanAt((z.S0 + z.S1) * 0.5, out _);
                if (sp.Body != BodyKind.Deck || Math.Abs(Sample((z.S0 + z.S1) * 0.5).Dish) > 0.01) throw new InvalidOperationException($"{B.Info.Id}/{Name}: a hole at {z.S0:0} needs a flat deck");
            }
        }
        private void Within(double s0, double s1, string what)
        {
            if (s0 < 0 || s1 > _s + 0.01) throw new InvalidOperationException($"{B.Info.Id}/{Name}: {what} at {s0:0} to {s1:0} does not lie on the road (length {_s:0})");
            for (int i = 0; i < Spans.Count; i++) if (SpanGap[i] && Nodes[Spans[i].I0].S < s1 - 0.01 && Nodes[Spans[i].I1].S > s0 + 0.01) throw new InvalidOperationException($"{B.Info.Id}/{Name}: {what} at {s0:0} to {s1:0} runs into a jump");
        }

        // ---------------------------------------------------------------- queries

        public int NodeIndex(double s)
        {
            int lo = 0, hi = Nodes.Count - 1; var nodes = Nodes;
            while (hi - lo > 1) { int m = (lo + hi) >> 1; if (nodes[m].S <= s) lo = m; else hi = m; }
            return lo;
        }

        public RNode Sample(double s) { Sample(s, false, out RNode n); return n; }

        /// <summary>A place between two nodes. smooth: the centre line is a curve through the nodes instead of a chain of straight pieces.</summary>
        private void Sample(double s, bool smooth, out RNode n)
        {
            if (Nodes.Count == 1) { n = Nodes[0]; return; }
            int i = NodeIndex(s); ref RNode a = ref Nodes[i]; ref RNode b = ref Nodes[Math.Min(i + 1, Nodes.Count - 1)];
            double d = b.S - a.S, t = d < 1e-9 ? 0 : DM.Clamp01((s - a.S) / d);
            V3 tt = V3.Lerp(a.T, b.T, t).Normalized, uu = V3.Reject(V3.Lerp(a.U, b.U, t), tt).Normalized;
            n.S = a.S + d * t; n.T = tt; n.U = uu; n.R = V3.Cross(uu, tt);
            n.WL = DM.Lerp(a.WL, b.WL, t); n.WR = DM.Lerp(a.WR, b.WR, t); n.Dish = DM.Lerp(a.Dish, b.Dish, t);
            n.QL = DM.Lerp(a.QL, b.QL, t); n.QR = DM.Lerp(a.QR, b.QR, t); n.HL = DM.Lerp(a.HL, b.HL, t); n.HR = DM.Lerp(a.HR, b.HR, t);
            n.KL = DM.Lerp(a.KL, b.KL, t); n.KR = DM.Lerp(a.KR, b.KR, t); n.BL = DM.Lerp(a.BL, b.BL, t); n.BR = DM.Lerp(a.BR, b.BR, t);
            n.Kh = DM.Lerp(a.Kh, b.Kh, t); n.Kv = DM.Lerp(a.Kv, b.Kv, t); n.Open = a.Open && b.Open;
            if (!smooth || d < 1e-6) { n.P = V3.Lerp(a.P, b.P, t); return; }
            double len = V3.Distance(a.P, b.P); n.P = V3.Hermite(a.P, a.T * len, b.P, b.T * len, t);
        }

        public Span SpanAt(double s, out bool gap)
        {
            int n = NodeIndex(s);
            for (int i = 0; i < Spans.Count; i++)
                if (n >= Spans[i].I0 && n < Spans[i].I1) { gap = SpanGap[i]; return Spans[i]; }
            gap = Spans.Count > 0 && SpanGap[Spans.Count - 1];
            return Spans.Count > 0 ? Spans[Spans.Count - 1] : null;
        }

        /// <summary>Height of the cross-section above the centre line at lateral offset x.</summary>
        public static double DishAt(in RNode n, double x)
        {
            double w = x < 0 ? n.WL : n.WR;
            double k = w > 0.01 ? x / w : 0;
            return n.Dish * k * k;
        }

        /// <summary>Height of the surface above the centre line including everything uneven.</summary>
        public double HeightAt(in RNode n, double x)
        {
            double h = DishAt(n, x);
            for (int i = 0; i < Reliefs.Count; i++) { var r = Reliefs[i]; if (n.S > r.S0 && n.S < r.S1) h += r.At(n.S, x, n.WL, n.WR); }
            return h;
        }

        /// <summary>Height of the lowest point across the lanes.</summary>
        public double LowestAt(in RNode n)
        {
            if (!Uneven(n.S)) return Math.Min(0, n.Dish);
            double low = 1e9; for (int i = 0; i <= 32; i++) low = Math.Min(low, HeightAt(n, DM.Lerp(-n.WL, n.WR, i / 32.0))); return low;
        }
        /// <summary>Depth (negative) of the deepest dip across the lanes, 0 without one.</summary>
        public double DeepestAt(in RNode n)
        {
            if (!Uneven(n.S)) return 0;
            double low = 0; for (int i = 0; i <= 32; i++) { double x = DM.Lerp(-n.WL, n.WR, i / 32.0); low = Math.Min(low, HeightAt(n, x) - DishAt(n, x)); } return low;
        }

        /// <summary>How far a point is up a hump (or down a dip, negative) as a share of its height, for the lines painted there.</summary>
        public double Lift(in RNode n, double x)
        {
            double best = 0;
            for (int i = 0; i < Reliefs.Count; i++) { var r = Reliefs[i]; if (r.Kind == ReliefKind.Basin || n.S <= r.S0 || n.S >= r.S1) continue; double h = r.At(n.S, x, n.WL, n.WR), v = h / Math.Abs(r.H); if (Math.Abs(v) > Math.Abs(best)) best = v; }
            return DM.Clamp(best, -1, 1);
        }

        private bool Uneven(double s) { for (int i = 0; i < Reliefs.Count; i++) if (s > Reliefs[i].S0 && s < Reliefs[i].S1) return true; return false; }

        /// <summary>
        /// Pose on the road surface at lateral offset x, optionally lifted along the normal. Beyond the lane edge x runs on up
        /// the slope of a bank or quarter pipe, measured along its surface.
        /// </summary>
        public Pose At(double s, double x = 0, double lift = 0)
        {
            Settle();
            var n = Sample(s);
            double w = x < 0 ? n.WL : n.WR, sg = x < 0 ? -1 : 1, over = Math.Abs(x) - w;
            if (n.Open && over <= 0 && B.Ground.Ready) { var on = SpanAt(s, out bool no); if (!no && on.Body == BodyKind.Trace) return OnGround(n, x, lift); }
            if (over > 0)
            {
                var sp = SpanAt(s, out bool gap); var e = sp == null ? EdgeDef.Open : x < 0 ? sp.Left : sp.Right; if (!gap && sp != null && e.Kind != EdgeKind.Quarter && B.Ground != null && B.Ground.Ready && (sp.Body == BodyKind.Land || sp.Body == BodyKind.Trace || sp.Low)) return OnGround(n, x, lift);
                if (!gap && e.Kind == EdgeKind.Quarter && sp.Tunnel <= 0)
                {
                    e.OnSlope(Math.Min(over, e.Slope * (x < 0 ? n.KL : n.KR)), x < 0 ? n.QL : n.QR, out double ex, out double ey, out double nx, out double ny);
                    double b = EdgeTilt(n, sg), h = HeightAt(n, sg * w); DM.SinCos(b, out double sb, out double cb);
                    double px = w + ex * cb - ey * sb, py = h + ex * sb + ey * cb, mx = nx * cb - ny * sb, my = nx * sb + ny * cb;
                    V3 u1 = (n.R * (sg * mx) + n.U * my).Normalized;
                    return new Pose(n.P + n.R * (sg * px) + n.U * py + u1 * lift, Qd.Look(n.T, u1));
                }
            }
            double slope = w > 0.01 ? 2 * n.Dish * x / (w * w) : 0, climb = 0;
            if (Uneven(s))
            {
                slope = Math.Abs(x) < w - 0.1 ? (HeightAt(n, x + 0.1) - HeightAt(n, x - 0.1)) / 0.2 : sg * EdgeSlope(n, sg);
                var a = n; var b = n; a.S -= 0.1; b.S += 0.1; climb = (HeightAt(b, x) - HeightAt(a, x)) / 0.2;
            }
            V3 up = (n.U - n.R * slope - n.T * climb).Normalized;
            V3 p = n.P + n.R * x + n.U * HeightAt(n, x) + up * lift;
            return new Pose(p, Qd.Look((n.T + n.U * climb).Normalized, up));
        }

        /// <summary>Slope of the surface at the lane edge, positive where it rises outward.</summary>
        private double EdgeSlope(in RNode n, double side)
        {
            double w = side < 0 ? n.WL : n.WR; if (w < 0.3) return 0;
            return (HeightAt(n, side * w) - HeightAt(n, side * (w - 0.2))) / 0.2;
        }
        /// <summary>The same as an angle; everything beside the lane is built in this tilted frame.</summary>
        public double EdgeTilt(in RNode n, double side) { double w = side < 0 ? n.WL : n.WR; return DM.Atan(Uneven(n.S) ? EdgeSlope(n, side) : w > 0.01 ? 2 * n.Dish / w : 0); }

        /// <summary>
        /// Starts a new road at the end of this one, shifted sideways. Two of these side by side make a fork; give the
        /// touching edges EdgeDef.None until the roads have parted.
        /// </summary>
        public Road Branch(string name, double x, double width)
        {
            Pose c = Cursor;
            var r = B.Road(name, new Pose(c.p + c.q.Right * x, c.q));
            r.Width(width).Now(); r.Pivot(_pivot).Style(_style).Body(_body);
            return r;
        }

        /// <summary>Pose beside the start of another road, for merging into it.</summary>
        public static Pose Beside(in Pose p, double x) { return new Pose(p.p + p.q.Right * x, p.q); }

        /// <summary>Frame for attaching another road: offset sideways and optionally rotated.</summary>
        public Pose Attach(double s, double x, double turnDeg = 0)
        {
            Settle();
            var n = Sample(s);
            Qd q = Qd.FromAxes(n.R, n.U, n.T);
            if (turnDeg != 0) q = Qd.AxisAngle(n.U, turnDeg * DM.DEG) * q;
            return new Pose(n.P + n.R * x, q.Normalized);
        }

        public double MarkS(string name) { return Marks[name]; }
    }
}
