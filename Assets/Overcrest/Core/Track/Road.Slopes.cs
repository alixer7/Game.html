using System;

namespace Overcrest.Core
{
    /// <summary>
    /// How the slopes beside the road grow out of the ground, or out of one another, and how they come down again. Whoever
    /// rides one must never find nothing under the wheels, so every change happens along a stretch whose length follows from
    /// the speed the road is meant for.
    /// </summary>
    public sealed partial class Road
    {
        /// <summary>The slope of one side changing between two places along the road.</summary>
        private struct Change
        {
            public double S0, S1;
            /// <summary>Share of its width before and after.</summary>
            public double K0, K1;
            /// <summary>Length within which it stands up from level ground; 0 = it already stands.</summary>
            public double Rise;
            /// <summary>For a slope that comes down: the fence on its rim makes up for part of the lost height until the car is down.</summary>
            public EdgeDef Edge; public double Fence, Was;

            public void Apply(double s, ref double q, ref double k, ref double h)
            {
                if (S1 <= S0) return;
                double t = DM.Clamp01((s - S0) / (S1 - S0)); k = DM.Lerp(K0, K1, DM.Smooth(t)); if (Rise > 0) q = DM.Smooth(DM.Clamp01((s - S0) / Rise)); if (Fence <= 0) return;
                Edge.OnSlope(Edge.Slope * K0, 1, out _, out double y0, out _, out _); Edge.OnSlope(Edge.Slope * k, 1, out _, out double y, out _, out _);
                h = Was + Math.Min(y0 - y, 2.5) * (1 - DM.Smooth(DM.Clamp01(t * 2 - 1))) / Fence;
            }
        }
        private Change _changeL, _changeR;

        /// <summary>Metres within which a slope that begins on level ground stands up.</summary>
        public double RiseLength = 18;
        /// <summary>Widest strip of a slope that starts on, or sinks into, level ground.</summary>
        private const double Foot = 3.2;

        /// <summary>Raises (1) or flattens (0) the slopes beside the road over the next segment. They begin by themselves; end them with Fold.</summary>
        public Road Deploy(double left, double right) { _next.QL = left; _next.QR = right; _changeL = _changeR = default(Change); return this; }

        /// <summary>The slopes that the next Edges starts from level ground stand up that many metres further on: where another road leaves beside them.</summary>
        public Road Late(double left, double right) { _lateL = left; _lateR = right; return this; }
        private double _lateL, _lateR;

        /// <summary>Starts a slope: from level ground, or from the slope before it when that was lower.</summary>
        private void Begin(in EdgeDef was, in EdgeDef now, double late, ref double q0, ref double q1, ref double k0, ref double k1, ref Change c)
        {
            if (now.Kind != EdgeKind.Quarter) { q0 = q1 = 0; if (k0 != 1) _fresh = true; k0 = k1 = 1; c = default(Change); return; }
            bool stands = was.Kind == EdgeKind.Quarter && q1 > 0; if (stands && was.Same(now)) return;
            double from = Math.Min(now.Slope, stands ? was.Slope * k0 : Foot), share = from / now.Slope; if (was.Kind != EdgeKind.Quarter) q0 = 0;
            if (Math.Abs(k0 - share) > 1e-9) { k0 = share; _fresh = true; }
            q1 = k1 = 1; if (stands) late = 0; c = new Change { S0 = _s + late, S1 = _s + late + Math.Max(stands ? 0 : RiseLength, (now.Slope - from) * _kmh / 3.6 * 0.045), K0 = share, K1 = 1, Rise = stands ? 0 : RiseLength };
        }

        /// <summary>
        /// Ends the slopes beside the road. Their upper part comes down first, most of it already along the way out of the bend,
        /// where a car that rides high is led down by the rim. What is left becomes the lower slope that follows; without one it
        /// sinks into the road, and its border leads back to the lane.
        /// </summary>
        public Road Fold(in EdgeDef left, in EdgeDef right)
        {
            double v = _kmh / 3.6; EdgeDef a = _left, b = _right; Shape lane = _next; bool sa = a.Kind == EdgeKind.Quarter && _next.QL > 0, sb = b.Kind == EdgeKind.Quarter && _next.QR > 0;
            bool fa = sa && left.Kind != EdgeKind.Quarter, fb = sb && right.Kind != EdgeKind.Quarter;
            double wa = sa ? Math.Min(a.Slope, fa ? Foot : left.Slope) : 0, wb = sb ? Math.Min(b.Slope, fb ? Foot : right.Slope) : 0, drop = Math.Max(sa ? a.Slope - wa : 0, sb ? b.Slope - wb : 0);
            if (drop > 0.05)
            {
                double len = Math.Max(12, v * (0.20 + 0.055 * drop)), back = Math.Min(len * 0.65, Math.Min(sa ? Standing(false) : 1e9, sb ? Standing(true) : 1e9));
                if (sa) { _changeL = Down(a, wa, back, len, _next.HL); _next.KL = wa / a.Slope; }
                if (sb) { _changeR = Down(b, wb, back, len, _next.HR); _next.KR = wb / b.Slope; }
                for (int i = Nodes.Count - 1; i >= 0 && Nodes[i].S > _s - back; i--) { var n = Nodes[i]; _changeL.Apply(n.S, ref n.QL, ref n.KL, ref n.HL); _changeR.Apply(n.S, ref n.QR, ref n.KR, ref n.HR); Nodes[i] = n; }
                Go(len - back);
            }
            if (!fa && !fb) return Set(left, right);
            Set(fa ? a : left, fb ? b : right); if (fa) _next.QL = 0; if (fb) _next.QR = 0; Go(Math.Max(8, v * 0.16));
            Set(fa ? Border(a) : left, fb ? Border(b) : right); Width(lane.WL + (fa ? wa : 0), lane.WR + (fb ? wb : 0)); _cur.WL = _next.WL; _cur.WR = _next.WR; _fresh = true;
            Width(lane.WL, lane.WR); Go(Math.Max(12, Math.Max(fa ? wa : 0, fb ? wb : 0) * v * 0.085)); return Set(left, right);
        }

        /// <summary>The next metres of the course that is being laid, or straight on when there is none.</summary>
        private void Go(double len) { if (_go != null) _go(len); else Straight(len); }
        private Action<double> _go;

        private static bool Sinks(in EdgeDef was, in EdgeDef now, double q, double k) { return was.Kind == EdgeKind.Quarter && q > 0 && k > 0 && (now.Kind != EdgeKind.Quarter ? was.Angle >= 20 : now.Slope < was.Slope * k - 0.05); }

        private Change Down(in EdgeDef e, double to, double back, double len, double was)
        {
            bool fence = e.Rim == EdgeKind.Glass || e.Rim == EdgeKind.Wall || e.Rim == EdgeKind.Rail;
            return new Change { S0 = _s - back, S1 = _s - back + len, K0 = 1, K1 = to / e.Slope, Edge = e, Fence = fence ? e.FenceSize : 0, Was = was };
        }

        /// <summary>How far back the present slope of a side has stood at its full height.</summary>
        private double Standing(bool right)
        {
            double s = _s; var now = right ? _right : _left;
            for (int i = Spans.Count - 1; i >= 0 && !SpanGap[i] && (right ? Spans[i].Right : Spans[i].Left).Same(now); i--)
                for (int k = Spans[i].I1; k >= Spans[i].I0; k--) { var n = Nodes[k]; if ((right ? Math.Min(n.QR, n.KR) : Math.Min(n.QL, n.KL)) < 0.999) return _s - s; s = n.S; }
            return _s - s;
        }

        private static EdgeDef Border(in EdgeDef slope)
        {
            return slope.Rim == EdgeKind.Glass ? new EdgeDef { Kind = EdgeKind.Glass, Size = slope.RimSize > 0 ? slope.RimSize : 1.4 } : slope.Rim == EdgeKind.Wall ? EdgeDef.Wall(slope.RimSize > 0 ? slope.RimSize : 1.0) : EdgeDef.Rail;
        }
    }
}
