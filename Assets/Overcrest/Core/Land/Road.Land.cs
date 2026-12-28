using System;

namespace Overcrest.Core
{
    /// <summary>
    /// Roads that belong to the land. They take their height and their cross slope from it, or shape it with the usual segments;
    /// either way the ground itself is the surface that cars drive on.
    /// </summary>
    public sealed partial class Road
    {
        private RoadPlan _plan; private int _planned = -1;
        /// <summary>The road seen from above.</summary>
        public RoadPlan Plan
        {
            get { Settle(); if (_plan == null || _planned != Nodes.Count) { _plan = new RoadPlan(this); _planned = Nodes.Count; } return _plan; }
        }

        private Sheet _on; private bool _bare, _follow; private double _camber = 1, _soft = 0.05, _sink0, _sink1, _sinkS, _sinkL = 1;
        /// <summary>Roll of the land under a road that follows it, on top of the bank its segments ask for.</summary>
        private double _tilt;
        /// <summary>The node at which a run ended and the bank of its own that the road had there, without the tilt of the land: the next run goes on with that.</summary>
        private int _seam = -1; private double _seamRoll;

        /// <summary>
        /// The road from here on is part of the ground. The land is carved to its lanes, which are painted onto it, and blends back
        /// into its own shape over the distance set by Blend. on: the terrace it runs on; null = the open land.
        /// </summary>
        public Road Land(Sheet on = null) { if (_follow && (on != _on || _body == BodyKind.Trace)) Settle(); _on = on; _bare = false; return Body(BodyKind.Land); }
        /// <summary>The road shapes the ground, but what lies there already stays visible: a grass track in a meadow, for instance.</summary>
        public Road Bare(bool bare = true) { _bare = bare; _dirty = true; return this; }
        /// <summary>
        /// Only a guide over open ground: nothing is built and nothing is painted, everybody chooses a line within the width.
        /// </summary>
        public Road Trace() { _on = null; return Body(BodyKind.Trace).Edges(EdgeDef.None).Follow(); }
        /// <summary>
        /// Metres over which the land beside the road returns to its own shape; more where the difference in height is large, unless the
        /// distance is 4 metres or less, which means that a wall is wanted.
        /// </summary>
        public Road Blend(double left, double right) { _next.BL = left; _next.BR = right; return this; }
        public Road Blend(double both) { return Blend(both, both); }

        /// <summary>
        /// From here on the land gives the height. Segments only set the direction, and their bank comes on top of the cross
        /// slope of the land, of which the road takes the share 'camber'. soft: seconds of travel over which bumps are evened out.
        /// </summary>
        public Road Follow(double camber = 1, double soft = 0.05)
        {
            if (B.Ground == null) throw new InvalidOperationException($"{B.Info.Id}/{Name}: there is no land to follow");
            Settle(); if (!_follow) { _tilt = _roll; _roll = 0; _seam = Nodes.Count - 1; _seamRoll = 0; } _follow = true; _camber = camber; _soft = soft; return this;
        }
        /// <summary>
        /// From here on a road that follows the land lies deeper than it by so many metres, like a lane ploughed through snow; negative: on
        /// a low dam. over: metres of road for the change. How steep the sides are follows from Blend.
        /// </summary>
        public Road Sink(double depth, double over = 40) { Settle(); double now = Here.Sink; _sink0 = now; _sink1 = depth; _sinkS = _s; _sinkL = Math.Max(1, over); return this; }
        /// <summary>The road sets its own height again.</summary>
        public Road Free() { Settle(); _follow = false; Absolute(); return this; }
        private void Own() { if (_follow) throw new InvalidOperationException($"{B.Info.Id}/{Name}: at {_s:0} the road still follows the land; it needs Free() before it can climb by itself"); }
        private void Absolute() { _roll += _tilt; _tilt = 0; }

        /// <summary>
        /// Jump onto the land. The slowest car that is meant to make it (min km/h) comes down where the road goes on, faster ones fly
        /// further along it. The ground between is left to the land, which keeps below the flight. deck: a bridge deck it leads to,
        /// if any; the solid ground is found without help.
        /// </summary>
        public Road Leap(double kmh, double min, double turnDeg = 0, Sheet deck = null)
        {
            Pose a = Cursor; V3 dir = a.q.Forward, p = a.p, v = dir * (min / 3.6), q = p, w = v; double time = 0; var g = B.Ground; double Floor(double x, double z) { return deck != null && deck.Area.Has(x, z) ? deck.Base(x, z) : g.Raw(x, z); } V3 Lies(double x, double z) { return new V3(Floor(x - 1, z) - Floor(x + 1, z), 2, Floor(x, z - 1) - Floor(x, z + 1)).Normalized; }
            void Down(ref V3 pos, ref V3 vel, ref double t) { double pace = vel.Length; for (int i = 0; i < 4000; i++) { B.Ballistic(pos, vel, 0.004, out V3 p1, out V3 v1); t += 0.004; double floor = Floor(p1.x, p1.z); bool below = p1.y <= floor && t > 0.1; pos = p1; vel = v1; if (!below) continue; if (floor - p1.y > 0.35) throw new InvalidOperationException($"{B.Info.Id}/{Name}: the leap at {_s:0} with {pace * 3.6:0} km/h from {a.p.x:0},{a.p.y:0.0},{a.p.z:0} ends at a wall at {p1.x:0},{p1.z:0}, {floor - p1.y:0.0} m below its edge"); return; } throw new InvalidOperationException($"{B.Info.Id}/{Name}: nothing to land on at {_s:0}"); }
            Down(ref p, ref v, ref time); double yaw = _yaw + turnDeg * DM.DEG; DM.SinCos(yaw, out double sy, out double cy); V3 n = Lies(p.x, p.z), f = V3.Reject(new V3(sy, 0, cy), n).Normalized;
            double pitch = DM.Asin(DM.Clamp(f.y, -1, 1)); V3 r0 = V3.Cross(V3.Up, f).Normalized, u0 = V3.Cross(f, r0); double roll = DM.Atan2(V3.Dot(n, r0), V3.Dot(n, u0));
            w = dir * (kmh / 3.6); double air = 0; Down(ref q, ref w, ref air); V3 m = Lies(q.x, q.z); p.y = Floor(p.x, p.z);
            var info = new JumpInfo { S0 = _s, Kmh = kmh, MinKmh = min, Air = air, Early = V3.Distance(p, q), Lip = a.p, Touch = q, TakeoffPitch = PitchDeg, LandPitch = pitch * DM.RAD2DEG, TouchSpeed = -V3.Dot(w, m) };
            Flight(a, new Pose(p, Qd.FromYawPitchRoll(yaw, pitch, roll)), dir * (kmh / 3.6)); info.S1 = _s; Jumps.Add(info);
            _p = p; _yaw = yaw; _pitch = pitch; _roll = 0; _tilt = roll; if (!_follow) Absolute(); return this;
        }

        /// <summary>The ground below a road: the terrace it belongs to, whose shape goes on beyond its edges, or whatever lies on top there.</summary>
        private double Under(Sheet on, double x, double z) { return on != null ? on.Base(x, z) : B.Ground.Raw(x, z); }

        /// <summary>Whether the road starts anew at a node because only a guide led there: then there is no height and no tilt it could join.</summary>
        private bool Guided(int node) { for (int k = 0; k < Spans.Count; k++) if (Spans[k].I1 == node && Spans[k].I0 < node && !SpanGap[k]) return Spans[k].Body == BodyKind.Trace; return false; }

        /// <summary>Lays the provisional nodes of a run onto the land. s: their distances. Fills in how much the land rolls them.</summary>
        private double[] Lie(int i0, int n, double[] s)
        {
            var g = B.Ground; double sg = Math.Max(1.5, _raw[i0 + n - 1].Speed * _soft), step = Math.Min(1.5, sg * 0.5); int side = (int)Math.Ceiling(3 * sg / step), m = side * 2 + (int)Math.Ceiling((s[n - 1] - s[0]) / step) + 1;
            var h = new double[m]; var c = new double[m]; int at = 0;
            for (int i = 0; i < m; i++)
            {
                // Only the land under the road counts. Beyond its ends the slope it has there goes on, because a road may well end at an edge.
                double q = s[0] + (i - side) * step; Raw r; double wl, wr; if (q <= s[0] || q >= s[n - 1]) continue;
                else { while (at < n - 2 && s[at + 1] < q) at++; double t = DM.Clamp01((q - s[at]) / Math.Max(1e-9, s[at + 1] - s[at])); r = _raw[i0 + at]; var o = _raw[i0 + at + 1]; r.P = V3.Lerp(r.P, o.P, t); r.Yaw += (o.Yaw - r.Yaw) * t; r.Sink += (o.Sink - r.Sink) * t; wl = DM.Lerp(Nodes[i0 + at].WL, Nodes[i0 + at + 1].WL, t); wr = DM.Lerp(Nodes[i0 + at].WR, Nodes[i0 + at + 1].WR, t); }
                DM.SinCos(r.Yaw, out double sy, out double cy); wl *= 0.75; wr *= 0.75; double hl = Under(r.On, r.P.x - cy * wl, r.P.z + sy * wl), hr = Under(r.On, r.P.x + cy * wr, r.P.z - sy * wr), hc = Under(r.On, r.P.x, r.P.z), mid = hl + (hr - hl) * wl / Math.Max(0.1, wl + wr);
                h[i] = (hc + mid) * 0.5 - r.Sink; c[i] = -DM.Atan((hr - hl) / Math.Max(0.1, wl + wr));
            }
            Extend(h, s[0], s[n - 1]); Extend(c, s[0], s[n - 1]);
            void Extend(double[] a, double from, double to)
            {
                int i1 = side + 1, i2 = i1; while (i2 + 1 < m && s[0] + (i2 + 1 - side) * step < to) i2++; if (i2 <= i1) { double only = i1 < m ? a[i1] : 0; for (int i = 0; i < m; i++) a[i] = only; return; }
                double At(int i) { return a[Math.Max(i1, Math.Min(i2, i))]; }
                for (int i = i1 - 1; i >= 0; i--) a[i] = 2 * a[i1] - At(2 * i1 - i); for (int i = i2 + 1; i < m; i++) a[i] = 2 * a[i2] - At(2 * i2 - i);
            }
            double Soft(double[] a, double x) { double sum = 0, wt = 0; const int K = 9; for (int k = -K; k <= K; k++) { double d = k * 2.4 / K, w = DM.Exp(-0.5 * d * d), p = DM.Clamp((x + d * sg - s[0]) / step + side, 0, m - 1.001); int j = (int)p; sum += w * (a[j] + (a[j + 1] - a[j]) * (p - j)); wt += w; } return sum / wt; }
            double Rise(double x) { return (Soft(h, x + 0.5) - Soft(h, x - 0.5)); }
            bool free = i0 == 0 || Guided(i0); double c0 = 0, m0 = 0, t0 = 0, camber = _raw[i0 + n - 1].Camber;
            if (!free) { var nd = Nodes[i0]; Vec(Qd.Look(nd.T, nd.U), out _, out double pitch, out double roll); c0 = nd.P.y - Soft(h, s[0]); m0 = DM.Tan(pitch) - Rise(s[0]); t0 = roll - _raw[i0].Roll - Soft(c, s[0]) * camber; }
            double ease = Math.Max(Math.Max(18, _raw[i0].Speed * 0.45), Math.Abs(c0) * 14 + Math.Abs(m0) * 90); var tilt = new double[n];
            for (int i = 0; i < n; i++)
            {
                double x = s[i], t = DM.Clamp01((x - s[0]) / ease), a = 2 * t * t * t - 3 * t * t + 1, b = (t * t * t - 2 * t * t + t) * ease, a1 = (6 * t * t - 6 * t) / ease, b1 = 3 * t * t - 4 * t + 1; if (t >= 1) b1 = 0;
                var r = _raw[i0 + i]; r.P.y = Soft(h, x) + c0 * a + m0 * b; r.Pitch = DM.Atan(Rise(x) + c0 * a1 + m0 * b1); _raw[i0 + i] = r; tilt[i] = Soft(c, x) * camber + t0 * (1 - DM.Smooth(t));
            }
            return tilt;
        }

        /// <summary>Lays guide lines onto the finished ground.</summary>
        internal void LieOn(Ground g)
        {
            bool any = false;
            for (int i = 0; i < Spans.Count; i++)
            {
                if (SpanGap[i]) continue; if (Spans[i].Body == BodyKind.Land || Spans[i].Body == BodyKind.Trace || Spans[i].Low) for (int k = Spans[i].I0; k <= Spans[i].I1; k++) { var n = Nodes[k]; n.Open = true; Nodes[k] = n; }
                if (Spans[i].Body != BodyKind.Trace) continue; any = true;
                for (int k = Spans[i].I0; k <= Spans[i].I1; k++) { var n = Nodes[k]; n.P.y = g.At(n.P.x, n.P.z); V3 up = g.NormalAt(n.P.x, n.P.z, 2.5); n.T = V3.Reject(new V3(n.T.x, 0, n.T.z), up).Normalized; n.R = V3.Cross(up, n.T).Normalized; n.U = V3.Cross(n.T, n.R); Nodes[k] = n; }
            }
            if (any) { _plan = null; Plan.At(0); }
        }

        /// <summary>Like Sample, but the centre line is a smooth curve through the nodes instead of a chain of straight pieces.</summary>
        internal RNode SampleSmooth(double s)
        {
            int i = NodeIndex(s); var n = Sample(s); if (Nodes.Count < 2) return n; var a = Nodes[i]; var b = Nodes[Math.Min(i + 1, Nodes.Count - 1)]; double d = b.S - a.S; if (d < 1e-6) return n;
            double len = V3.Distance(a.P, b.P); n.P = V3.Hermite(a.P, a.T * len, b.P, b.T * len, DM.Clamp01((s - a.S) / d)); return n;
        }

        private bool? _earth;
        /// <summary>Whether banks of earth stand beside this road anywhere.</summary>
        private bool Earthen { get { if (_earth == null) { bool any = false; foreach (var sp in Spans) any |= sp.Left.Earth || sp.Right.Earth || sp.Low; _earth = any; } return _earth.Value; } }

        /// <summary>A place on the slope beside the lane, a metres up from its edge: how far out from the middle and how high, both seen upright.</summary>
        private void Upright(in RNode n, in EdgeDef e, int side, double a, out double lat, out double y)
        {
            double w = side < 0 ? n.WL : n.WR; e.OnSlope(a, side < 0 ? n.QL : n.QR, out double ex, out double ey, out _, out _); DM.SinCos(EdgeTilt(n, side), out double sb, out double cb); double px = side * (w + ex * cb - ey * sb), py = HeightAt(n, side * w) + ex * sb + ey * cb;
            double f = Math.Max(0.05, Math.Sqrt(n.R.x * n.R.x + n.R.z * n.R.z)); lat = side * (px * f + py * (n.U.x * n.R.x + n.U.z * n.R.z) / f); y = n.P.y + n.R.y * px + n.U.y * py;
        }

        /// <summary>
        /// Height of the ground beside and below the lane at a horizontal distance from the middle. over: metres beyond the lane edge.
        /// beyond: the same from the rim of a bank of earth, where there is one.
        /// </summary>
        internal double GroundAt(double s, double lat, double over, out double beyond)
        {
            var n = SampleSmooth(s); double f = Math.Max(0.05, Math.Sqrt(n.R.x * n.R.x + n.R.z * n.R.z)); int side = lat < 0 ? -1 : 1; beyond = over; bool gap = true; var sp = Earthen ? SpanAt(s, out gap) : null; if (gap) sp = null;
            if (over > 0 && sp != null)
            {
                var e = side < 0 ? sp.Left : sp.Right; double part = side < 0 ? n.KL : n.KR, up = side < 0 ? n.QL : n.QR;
                if (e.Earth && part > 0.02 && up > 0.02)
                {
                    double all = e.Slope * part, edge = (side < 0 ? n.WL : n.WR) * f, want = edge + over; Upright(n, e, side, all, out double rim, out double top); double most = all; bool leans = Bulges(n, e, side, all, ref rim, ref most); beyond = want - rim;
                    if (beyond < (leans ? -0.3 : 0)) { double lo = 0, hi = most; for (int i = 0; i < 11; i++) { double m = (lo + hi) * 0.5; Upright(n, e, side, m, out double x, out _); if (x < want) lo = m; else hi = m; } Upright(n, e, side, lo, out _, out double y); return y - Math.Min(0.25, over * 0.4); }
                    Upright(n, e, side, all - 0.2, out double x0, out double y0); double tan = DM.Clamp((top - y0) / Math.Max(0.01, rim - x0), 0, 0.84); if (e.Angle * up > 58) tan = 0; return top - 0.05 + tan * 2.4 * (1 - DM.Exp(-beyond / 2.4));
                }
            }
            double fall = 0; if (sp != null && sp.Low) { double w = (side < 0 ? n.WL : n.WR) * f - Math.Abs(lat), end = Math.Min(s - Nodes[sp.I0].S, Nodes[sp.I1].S - s); fall = (0.06 + 0.35 * DM.Clamp01(w / 1.3)) * (0.06 + 0.94 * DM.Smooth((end - 2) / 5)); double m = over > 0 ? 0.5 : 2.4; foreach (var z in Zones) if (z.Hole && s > z.S0 - m && s < z.S1 + m && lat / f > z.X0 - m && lat / f < z.X1 + m) return z.Pit; }
            if (over > 0) { double w = side < 0 ? -n.WL : n.WR, tan = DM.Tan(EdgeTilt(n, side)); return n.P.y + n.R.y * w + HeightAt(n, w) / Math.Max(0.2, n.U.y) + (n.R.y / f * side + tan) * 6 * (1 - DM.Exp(-over / 6)) - fall; }
            return n.P.y + n.R.y * lat / f + HeightAt(n, lat / f) / Math.Max(0.2, n.U.y) - fall;
        }

        /// <summary>The rim of a bank of earth beside the lane: metres beyond the lane edge and height. False when there is none.</summary>
        internal bool Rim(in RNode n, int side, out double far, out double high) { return Rim(n, side, out far, out high, out _); }

        /// <summary>wide: how far out the slope reaches at its widest. That is more than its rim where it leans back over the lane.</summary>
        internal bool Rim(in RNode n, int side, out double far, out double high, out double wide)
        {
            far = high = wide = 0; if (!Earthen) return false; var sp = SpanAt(n.S, out bool gap); if (gap || sp == null) return false; var e = side < 0 ? sp.Left : sp.Right; double part = side < 0 ? n.KL : n.KR; if (!e.Earth || part <= 0.02 || (side < 0 ? n.QL : n.QR) <= 0.02) return false;
            Upright(n, e, side, e.Slope * part, out double rim, out high); double edge = (side < 0 ? n.WL : n.WR) * Math.Sqrt(n.R.x * n.R.x + n.R.z * n.R.z); far = Math.Max(0, rim - edge);
            double most = e.Slope * part; Bulges(n, e, side, most, ref rim, ref most); wide = Math.Max(0, rim - edge); return true;
        }

        /// <summary>Does a slope lean back over the lane at its upper end? Then this finds its widest point: how far out, and how far up the slope.</summary>
        private bool Bulges(in RNode n, in EdgeDef e, int side, double all, ref double x, ref double at)
        {
            bool any = false; for (int i = 23; i > 5; i--) { Upright(n, e, side, all * i / 24, out double q, out _); if (q <= x) break; x = q; at = all * i / 24; any = true; } return any;
        }

        /// <summary>A place beside a road in the land: on the ground there, x horizontal metres from the middle.</summary>
        private Pose OnGround(in RNode n, double x, double lift)
        {
            double f = Math.Max(1e-6, Math.Sqrt(n.R.x * n.R.x + n.R.z * n.R.z)), px = n.P.x + n.R.x / f * x, pz = n.P.z + n.R.z / f * x; V3 up = B.Ground.NormalAt(px, pz); return new Pose(new V3(px, B.Ground.At(px, pz), pz) + up * lift, Qd.Look(V3.Reject(n.T, up).Normalized, up));
        }
    }
}
