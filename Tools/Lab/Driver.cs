using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Overcrest.Core;

namespace Overcrest.Lab
{
    public sealed class Corner { public int I0, I1, Apex, Sign; public bool Drift; public double Scale = 1, Lead = 0.2; }

    /// <summary>A drivable line along one route: stations every couple of metres with lateral offsets, corners and target speeds.</summary>
    public sealed class Line
    {
        public const double Step = 2.0; public const int Ctl = 6;
        public Route Route; public TrackData T0;
        public Road[] R; public double[] S, D, X, Lo, Hi, V, K, VG, VD, Bias; public V3[] P, T, U, Rt; public bool[] Gap; public Surf[] Sf; public int[] CornerAt;
        public List<Corner> Corners = new List<Corner>(); public List<(int i0, int i1, int lanes, Zone patch, bool good)> Multi = new List<(int, int, int, Zone, bool)>(); public int[] Pick; public int N; public VehicleTuning Tune; public SurfaceParams[] Surf;

        /// <summary>Limits the elastic band respects where the ground beside the road can be driven on: how far it goes there by itself. Corrections may go further, up to Lo and Hi.</summary>
        double[] A, B;
        /// <summary>Metres of open land beside the road that a new line may use from the beginning.</summary>
        public double Shoulder;

        /// <summary>How far from the middle one can drive to one side over open land: until a step, a steep slope or water.</summary>
        static double Field(TrackData t, Road r, double s, in RNode n, int side, double from, double most)
        {
            var g = t.Ground; double f = Math.Max(1e-6, Math.Sqrt(n.R.x * n.R.x + n.R.z * n.R.z)), rx = n.R.x / f * side, rz = n.R.z / f * side; if (n.Kh * side > 1e-4) most = Math.Min(most, 0.72 / (n.Kh * side)); const double Go = 1.25; double x = from, last = g.At(n.P.x + rx * x, n.P.z + rz * x);
            while (x + Go < most + 1.6) { double px = n.P.x + rx * (x + Go), pz = n.P.z + rz * (x + Go), h = g.At(px, pz); if (Math.Abs(h - last) > 0.62 || g.SurfaceAt(px, pz) == Overcrest.Core.Surf.Deep) break; x += Go; last = h; }
            return x < from + Go ? from - 1.3 : x - 1.6;
        }

        /// <summary>How far from the middle a road is free, up to its own edge: a house may stand on it. What a deck carries overhead does not count.</summary>
        public static double Inside(TrackData t, Road r, double s, in RNode n, int side)
        {
            double w = side < 0 ? n.WL : n.WR; if (t.Ground == null || n.U.y < 0.7) return w; var g = t.Ground;
            for (double x = 0; x <= w; x += 1)
            {
                var p = r.At(s, side * x).p; var top = g.Top(p.x, p.z); double h = g.Height(top, p.x, p.z); if (h > p.y + 0.62 && !(top.Thick > 0 && h - top.Thick > p.y + 2.5)) return Math.Max(0, x - 1);
            }
            return w;
        }

        public static Line Create(TrackData t, Route route, int[] pick = null, int[] sides = null, double shoulder = 0, int[] take = null)
        {
            var l = new Line { Route = route, T0 = t, Tune = new VehicleTuning(), Surf = SurfaceTable.Default(), Shoulder = shoulder }; var soft = new List<(double a, double b)>();
            var rr = new List<Road>(); var ss = new List<double>(); var gp = new List<bool>(); var lo = new List<double>(); var hi = new List<double>();
            foreach (var leg in route.Legs)
            {
                int n = Math.Max(1, (int)Math.Round((leg.S1 - leg.S0) / Step));
                for (int i = 0; i < n; i++)
                {
                    double s = leg.S0 + (leg.S1 - leg.S0) * i / n; var node = leg.Road.Sample(s); leg.Road.SpanAt(s, out bool gap);
                    rr.Add(leg.Road); ss.Add(s); gp.Add(gap); var sp = leg.Road.SpanAt(s, out _);
                    double Keep(in EdgeDef e, double up) => e.Kind == EdgeKind.Wall || e.Kind == EdgeKind.Rail || e.Kind == EdgeKind.Glass ? DM.Lerp(1.3, 2.1, DM.Clamp01(up)) : e.Kind == EdgeKind.Open ? 1.6 : 1.3;
                    // A slope beside the lane may be driven on, almost up to its rim.
                    double Reach(in EdgeDef e, double w, double q, double k, double up) => e.Kind == EdgeKind.Quarter && sp.Tunnel <= 0 ? w + Math.Max(-1.3, q * k * e.Slope - (e.Rim == EdgeKind.Wall || e.Rim == EdgeKind.Rail || e.Rim == EdgeKind.Glass ? 1.9 : 1.5)) : Math.Max(0.2, w - Keep(e, up));
                    double rl = Reach(sp.Left, node.WL, node.QL, node.KL, node.HL), rr0 = Reach(sp.Right, node.WR, node.QR, node.KR, node.HR), al = rl, ar = rr0;
                    if (node.Open && !gap && t.Ground != null)
                    {
                        bool guide = sp.Body == BodyKind.Trace; bool Free(in EdgeDef e) => e.Kind == EdgeKind.None || e.Kind == EdgeKind.Open || e.Kind == EdgeKind.Curb;
                        // A guide over open land has no road: all of its width has to be looked at.
                        if (guide) { rl = Field(t, leg.Road, s, node, -1, 0, node.WL + 16); rr0 = Field(t, leg.Road, s, node, 1, 0, node.WR + 16); al = Math.Min(rl, node.WL - 1.3); ar = Math.Min(rr0, node.WR - 1.3); }
                        else if (Inside(t, leg.Road, s, node, -1) < node.WL - 0.5 || Inside(t, leg.Road, s, node, 1) < node.WR - 0.5) { rl = al = Math.Max(0.2, Math.Min(rl, Inside(t, leg.Road, s, node, -1) - 1.8)); rr0 = ar = Math.Max(0.2, Math.Min(rr0, Inside(t, leg.Road, s, node, 1) - 1.8)); }
                        else { if (Free(sp.Left)) { rl = Math.Max(rl, Field(t, leg.Road, s, node, -1, node.WL, node.WL + 28)); al = Math.Min(rl, al + shoulder); } if (Free(sp.Right)) { rr0 = Math.Max(rr0, Field(t, leg.Road, s, node, 1, node.WR, node.WR + 28)); ar = Math.Min(rr0, ar + shoulder); } }
                    }
                    lo.Add(-rl); hi.Add(rr0); soft.Add((-al, ar));
                }
            }
            l.N = rr.Count; l.R = rr.ToArray(); l.S = ss.ToArray(); l.Gap = gp.ToArray(); l.Lo = lo.ToArray(); l.Hi = hi.ToArray(); int m = l.N; l.A = soft.Select(q => q.a).ToArray(); l.B = soft.Select(q => q.b).ToArray();
            l.X = new double[m]; l.P = new V3[m]; l.T = new V3[m]; l.U = new V3[m]; l.Rt = new V3[m]; l.V = new double[m]; l.K = new double[m]; l.D = new double[m]; l.VG = new double[m]; l.VD = new double[m]; l.Sf = new Surf[m]; l.CornerAt = new int[m]; l.Bias = new double[m / Ctl + 2];
            l.FindGates(); l.PickLanes(pick); l.Bowls(); l.Place(); l.Pads(take); l.Steady(); l.Smooth(); l.Flights(); l.Dodge(sides); l.Smooth(); l.FindCorners(); l.Speeds(1); return l;
        }

        /// <summary>Station and group of every checkpoint on this route, so that a run that misses one is recognised at once.</summary>
        public List<(int at, int group)> Checks = new List<(int, int)>();
        void FindGates()
        {
            foreach (var g in T0.Gates)
            {
                if (g.Kind != GateKind.Checkpoint) continue; int bi = -1; double bd = 1e9; for (int i = 0; i < N; i++) if (R[i] == g.Road && Math.Abs(S[i] - g.S) < bd) { bd = Math.Abs(S[i] - g.S); bi = i; }
                if (bd < 3) Checks.Add((bi, g.Group));
            }
        }

        /// <summary>Where lanes of different surfaces run side by side the line commits to one of them. -1 leaves it free.</summary>
        void PickLanes(int[] pick)
        {
            for (int i = 0; i < N; i++)
            {
                int c(int k) => R[k].SpanAt(S[k], out _).Lanes.Length; if (Gap[i] || c(i) < 2) continue; int a = i; while (i + 1 < N && !Gap[i + 1] && c(i + 1) > 1) i++; Multi.Add((a, i, c(a), null, false));
            }
            // A patch of better ground is one more lane; a patch of worse ground can be passed on either side.
            double Grip(Surf f) => Surf[(int)f].SlideLat.Eval(50) + Surf[(int)f].GripLat.Eval(50);
            foreach (var road in R.Distinct().ToArray()) foreach (var z in road.Zones)
            {
                if (z.Hole || z.S1 - z.S0 < 8) continue; int a = -1, b = -1; for (int i = 0; i < N; i++) if (R[i] == road && !Gap[i] && S[i] >= z.S0 && S[i] <= z.S1) { if (a < 0) a = i; b = i; } if (b < a + 2) continue;
                var under = road.SpanAt(S[a], out _).Lanes[0].Surface; if (under == z.Surface) continue; bool good = Grip(z.Surface) > Grip(under); Multi.Add((a, b, good ? 1 : 2, z, good));
            }
            Pick = pick != null && pick.Length == Multi.Count ? pick : Multi.Select(m => { if (m.patch != null) return m.good ? 0 : -1; var la = R[m.i0].SpanAt(S[m.i0], out _).Lanes; int b = 0; for (int k = 1; k < la.Length; k++) if (Surf[(int)la[k].Surface].SlideLat.Eval(50) + Surf[(int)la[k].Surface].GripLat.Eval(50) > Surf[(int)la[b].Surface].SlideLat.Eval(50) + Surf[(int)la[b].Surface].GripLat.Eval(50)) b = k; return b; }).ToArray();
            for (int m = 0; m < Multi.Count; m++)
            {
                if (Pick[m] < 0) continue;
                for (int i = Multi[m].i0; i <= Multi[m].i1; i++)
                {
                    if (Multi[m].patch != null)
                    {
                        var z = Multi[m].patch; double a0 = Lo[i], b0 = Hi[i]; if (Multi[m].good) { a0 = Math.Max(a0, z.X0 + 1.0); b0 = Math.Min(b0, z.X1 - 1.0); } else { var e = R[i].Sample(S[i]); if (Pick[m] == 0) b0 = Math.Min(b0, Math.Max(-e.WL, z.X0) - 0.9); else a0 = Math.Max(a0, Math.Min(e.WR, z.X1) + 0.9); }
                        if (b0 < a0) { if (Multi[m].good) a0 = b0 = (a0 + b0) * 0.5; else continue; } Lo[i] = a0; Hi[i] = b0; X[i] = (a0 + b0) * 0.5; continue;
                    }
                    var n = R[i].Sample(S[i]); var la = R[i].SpanAt(S[i], out _).Lanes; double tot = la.Sum(q => q.Share), a = la.Take(Pick[m]).Sum(q => q.Share) / tot, b = a + la[Math.Min(Pick[m], la.Length - 1)].Share / tot, w = n.WL + n.WR;
                    double lo = Math.Max(Lo[i], -n.WL + w * a + 0.9), hi = Math.Min(Hi[i], -n.WL + w * b - 0.9); if (hi < lo) lo = hi = (lo + hi) * 0.5; Lo[i] = lo; Hi[i] = hi; X[i] = (lo + hi) * 0.5;
                }
            }
        }

        /// <summary>The same drive with other lane choices: everything learnt outside the changed stretch is kept.</summary>
        public Line WithPick(int[] pick, int[] sides = null)
        {
            var l = Create(T0, Route, pick, sides ?? Sides, Shoulder, Take); l.Bias = (double[])Bias.Clone(); for (int m = 0; m < Multi.Count; m++) if (pick[m] != Pick[m]) for (int i = Multi[m].i0 / Ctl; i <= Multi[m].i1 / Ctl + 1 && i < l.Bias.Length; i++) l.Bias[i] = 0;
            foreach (var c in l.Corners) { Corner b = null; foreach (var q in Corners) if (q.Sign == c.Sign && Math.Abs(q.Apex - c.Apex) < 12 && (b == null || Math.Abs(q.Apex - c.Apex) < Math.Abs(b.Apex - c.Apex))) b = q; if (b != null) { c.Scale = b.Scale; c.Drift = b.Drift; c.Lead = b.Lead; } }
            l.Place(); l.Speeds(1); return l;
        }

        /// <summary>On which side this line passes what stands between two stations. Lines with different room do not count the same obstacles.</summary>
        int SideAt(int i0, int i1, int m, int or)
        {
            if (m < Blocks.Count && Blocks[m].i0 == i0 && Blocks[m].i1 == i1) return Sides[m]; int best = 0, side = or;
            for (int k = 0; k < Blocks.Count; k++) { int both = Math.Min(i1, Blocks[k].i1) - Math.Max(i0, Blocks[k].i0) + 1; if (both > best) { best = both; side = Sides[k]; } }
            return side;
        }

        /// <summary>Two drives over the same route in one: that of b between two stations, this one elsewhere.</summary>
        public Line Mix(Line b, int i0, int i1)
        {
            bool In(int i) => i >= i0 && i < i1; Line l;
            if (Pick.SequenceEqual(b.Pick) && Sides.SequenceEqual(b.Sides) && Take.SequenceEqual(b.Take) && Shoulder == b.Shoulder) l = Clone();
            else
            {
                var pk = (int[])Pick.Clone(); for (int m = 0; m < pk.Length; m++) if (In((Multi[m].i0 + Multi[m].i1) / 2)) pk[m] = b.Pick[m];
                var sd = (int[])Sides.Clone(); for (int m = 0; m < sd.Length; m++) if (In((Blocks[m].i0 + Blocks[m].i1) / 2)) sd[m] = b.SideAt(Blocks[m].i0, Blocks[m].i1, m, sd[m]);
                var tk = (int[])Take.Clone(); for (int m = 0; m < tk.Length; m++) if (In(Spots[m].at)) tk[m] = b.Take[m]; l = Create(T0, Route, pk, sd, Shoulder, tk);
            }
            // Lines that give the band different room start from different places: the way itself is what counts.
            for (int k = 0; k < l.Bias.Length; k++) { bool of = In(k * Ctl); l.Bias[k] = of ? b.Bias[k] : Bias[k]; if (of && Shoulder != b.Shoulder) { int i = Math.Min(N - 1, k * Ctl); l.Bias[k] = b.Off(i) - l.X[i]; } }
            foreach (var c in l.Corners)
            {
                Corner near = null; foreach (var q in (In(c.Apex) ? b : this).Corners) if (q.Sign == c.Sign && Math.Abs(q.Apex - c.Apex) < 12 && (near == null || Math.Abs(q.Apex - c.Apex) < Math.Abs(near.Apex - c.Apex))) near = q;
                if (near != null) { c.Scale = near.Scale; c.Drift = near.Drift; c.Lead = near.Lead; }
            }
            l.Place(); l.Speeds(1); return l;
        }

        public Line Clone()
        {
            var l = (Line)MemberwiseClone();
            l.X = (double[])X.Clone(); l.P = (V3[])P.Clone(); l.T = (V3[])T.Clone(); l.U = (V3[])U.Clone(); l.Rt = (V3[])Rt.Clone(); l.V = (double[])V.Clone(); l.K = (double[])K.Clone(); l.D = (double[])D.Clone(); l.VG = (double[])VG.Clone(); l.VD = (double[])VD.Clone(); l.Sf = (Surf[])Sf.Clone(); l.CornerAt = (int[])CornerAt.Clone(); l.Bias = (double[])Bias.Clone();
            l.Corners = Corners.Select(c => new Corner { I0 = c.I0, I1 = c.I1, Apex = c.Apex, Sign = c.Sign, Drift = c.Drift, Scale = c.Scale, Lead = c.Lead }).ToList(); return l;
        }

        /// <summary>Lateral offset including the optimiser's correction.</summary>
        public double Off(int i) { double f = i / (double)Ctl; int a = (int)f; double t = f - a; t = t * t * (3 - 2 * t); return DM.Clamp(X[i] + Bias[a] * (1 - t) + Bias[a + 1] * t, Lo[i], Hi[i]); }

        public void Place()
        {
            for (int i = 0; i < N; i++) { double x = Off(i); var p = R[i].At(S[i], x); P[i] = p.p; U[i] = p.q.Up; Rt[i] = p.q.Right; Sf[i] = SurfAt(i, x); }
            for (int i = 0; i < N; i++) { int a = Math.Max(0, i - 1), b = Math.Min(N - 1, i + 1); T[i] = (P[b] - P[a]).Normalized; }
            D[0] = 0; for (int i = 1; i < N; i++) D[i] = D[i - 1] + (P[i] - P[i - 1]).Length;
        }

        Surf SurfAt(int i, double x)
        {
            var node = R[i].Sample(S[i]); var sp = R[i].SpanAt(S[i], out _);
            if (node.Open && T0.Ground != null && (sp.Body == BodyKind.Trace || sp.Bare || x > node.WR + 0.2 || x < -node.WL - 0.2)) { var q = R[i].At(S[i], x).p; return T0.Ground.SurfaceAt(q.x, q.z); }
            foreach (var z in R[i].Zones) if (!z.Hole && S[i] >= z.S0 && S[i] <= z.S1 && x >= z.X0 && x <= z.X1) return z.Surface;
            if (x > node.WR + 0.3 && sp.Right.Kind == EdgeKind.Quarter) return sp.Right.Surface; if (x < -node.WL - 0.3 && sp.Left.Kind == EdgeKind.Quarter) return sp.Left.Surface;
            double tot = 0, acc = 0, f = (x + node.WL) / Math.Max(0.1, node.WL + node.WR); foreach (var la in sp.Lanes) tot += la.Share;
            foreach (var la in sp.Lanes) { acc += la.Share; if (f * tot <= acc) return la.Surface; } return sp.Lanes[sp.Lanes.Length - 1].Surface;
        }

        /// <summary>Where the boost pads of this route lie, and which of them the line is pinned to: a pad on the far side of a bend may cost more than it gives.</summary>
        public List<(int at, Pad pad)> Spots = new List<(int, Pad)>(); public int[] Take;

        /// <summary>The same drive with other pads: around a pad that is now left out, or taken, the line starts anew.</summary>
        public Line WithPads(int[] take)
        {
            var l = Create(T0, Route, Pick, Sides, Shoulder, take); l.Bias = (double[])Bias.Clone(); for (int m = 0; m < Spots.Count; m++) if (take[m] != Take[m]) for (int i = (Spots[m].at - 25) / Ctl; i <= (Spots[m].at + 25) / Ctl + 1; i++) if (i >= 0 && i < l.Bias.Length) l.Bias[i] = 0;
            foreach (var c in l.Corners) { Corner b = null; foreach (var q in Corners) if (q.Sign == c.Sign && Math.Abs(q.Apex - c.Apex) < 12 && (b == null || Math.Abs(q.Apex - c.Apex) < Math.Abs(b.Apex - c.Apex))) b = q; if (b != null) { c.Scale = b.Scale; c.Drift = b.Drift; c.Lead = b.Lead; } }
            l.Place(); l.Speeds(1); return l;
        }

        void Pads(int[] take)
        {
            foreach (var pad in T0.Pads)
            {
                if (pad.Gate) continue; int bi = -1; double bd = 1e9; for (int i = 0; i < N; i++) { double d = (R[i].Sample(S[i]).P - pad.Pose.p).LengthSq; if (d < bd) { bd = d; bi = i; } }
                if (bd > 400) continue; double x = V3.Dot(pad.Pose.p - R[bi].Sample(S[bi]).P, Rt[bi]); if (x < Lo[bi] - 2 || x > Hi[bi] + 2) continue; Spots.Add((bi, pad)); if (take != null && take.Length >= Spots.Count && take[Spots.Count - 1] == 0) continue;
                double hw = Math.Max(0.3, pad.HalfWidth - 0.4); int w = Math.Max(1, (int)(pad.HalfLength / Step)); for (int i = Math.Max(0, bi - w); i <= Math.Min(N - 1, bi + w); i++) { Lo[i] = DM.Clamp(x - hw, Lo[i], Hi[i]); Hi[i] = DM.Clamp(x + hw, Lo[i], Hi[i]); X[i] = DM.Clamp(X[i], Lo[i], Hi[i]); }
            }
            Take = Enumerable.Range(0, Spots.Count).Select(k => take != null && k < take.Length ? take[k] : 1).ToArray();
        }

        /// <summary>In a bowl the car settles where gravity balances the bend: up the outer wall. Starts the line there.</summary>
        void Bowls()
        {
            var x = new double[N]; bool any = false; const double v = 56;
            for (int i = 0; i < N; i++)
            {
                if (Gap[i]) continue; var n = R[i].Sample(S[i]); if (n.Dish < 1.2 || Math.Abs(n.U.y) < 0.3) continue; double w = n.WR; double k = 0, c = 0; for (int j = -5; j <= 5; j++) if (i + j >= 0 && i + j < N && R[i + j] == R[i]) { k += R[i + j].Sample(S[i + j]).Kh; c++; }
                x[i] = -DM.Clamp(w * w * v * v * (k / c) / (2 * n.Dish * Tune.Gravity), -(w - 2), w - 2); any = true;
            }
            if (!any) return; var y = new double[N];
            for (int i = 0; i < N; i++) { double a = 0, c = 0; for (int j = -8; j <= 8; j++) if (i + j >= 0 && i + j < N) { double g = 9 - Math.Abs(j); a += x[i + j] * g; c += g; } y[i] = a / c; }
            for (int i = 0; i < N; i++) if (x[i] != 0) { X[i] = DM.Clamp(y[i], Lo[i], Hi[i]); double l = Lo[i], h = Hi[i]; Lo[i] = DM.Clamp(X[i] - 2.6, l, h); Hi[i] = DM.Clamp(X[i] + 2.6, l, h); }
        }

        /// <summary>Keeps the line near the middle through loops and rolls, where drifting sideways only unsettles the car.</summary>
        void Steady()
        {
            for (int i = 0; i < N; i++)
            {
                if (Gap[i]) continue; var n = R[i].Sample(S[i]); var q = R[i].Sample(Math.Min(S[i] + 3, R[i].Length)); if (Math.Abs(V3.Dot(q.U - n.U, n.R)) / 3 < 0.03 || Math.Abs(n.Kv) < 1 / 120.0 && n.U.y > 0.4) continue;
                for (int j = Math.Max(0, i - 9); j <= Math.Min(N - 1, i + 9); j++) { double k = Math.Abs(j - i) / 9.0, w = 0.9 + 5 * k * k; Lo[j] = Math.Max(Lo[j], -w); Hi[j] = Math.Min(Hi[j], w); if (Lo[j] > Hi[j]) Lo[j] = Hi[j] = 0; X[j] = DM.Clamp(X[j], Lo[j], Hi[j]); }
            }
        }

        double Bend(int i, in V3 dir) { V3 t = R[i].Sample(S[i]).T; double a = Math.Atan2(t.x, t.z) - Math.Atan2(dir.x, dir.z); return Math.Abs(Math.IEEERemainder(a, DM.TAU)); }

        /// <summary>A car flies straight on: lines up the last metres before a lip with the place where it should land.</summary>
        void Flights()
        {
            for (int i = 1; i < N; i++)
            {
                if (!Gap[i] || Gap[i - 1]) continue; int e = i; while (e < N - 1 && Gap[e]) e++; int a = i, b = e; V3 dl = R[i - 1].Sample(S[i - 1]).T, dt = R[e].Sample(S[e]).T;
                while (a > 0 && a > i - 11 && !Gap[a - 1] && Bend(a - 1, dl) < 0.04) a--; while (b < N - 1 && b < e + 9 && !Gap[b + 1] && Bend(b + 1, dt) < 0.04) b++; double Mid(int q) { var m = R[q].Sample(S[q]); return DM.Clamp(X[q], -Math.Max(0, m.WL - 3), Math.Max(0, m.WR - 3)); } V3 A = R[a].At(S[a], Mid(a)).p, B = R[b].At(S[b], Mid(b)).p; V3 d = new V3(B.x - A.x, 0, B.z - A.z).Normalized, side = V3.Cross(V3.Up, d);
                for (int j = a; j <= b; j++)
                {
                    V3 c = R[j].Sample(S[j]).P, rt = Rt[j]; double q = V3.Dot(rt, side); if (Math.Abs(q) < 0.3) continue; double x = V3.Dot(A - c, side) / q; if (!Gap[j]) x = DM.Clamp(x, Lo[j], Hi[j]);
                    X[j] = x; Lo[j] = x - 0.05; Hi[j] = x + 0.05;
                }
                i = e;
            }
            Place();
        }

        /// <summary>Holes and obstacles on this route, first to last station, and the side on which this line passes each of them.</summary>
        public List<(int i0, int i1, Road road, Obstacle o, Zone z, Clump c)> Blocks = new List<(int, int, Road, Obstacle, Zone, Clump)>(); public int[] Sides;

        /// <summary>Things standing on open land so close together that no car fits between them. For every station from I0 on: how far they reach to the left and to the right.</summary>
        public sealed class Clump { public int I0; public double[] L, H; }
        const double Beside = 1.35;

        /// <summary>
        /// Trees, stones and planters near this route. What stands in the corridor is a choice between two sides; what stands beyond it only
        /// ends the room there.
        /// </summary>
        void FindClumps()
        {
            var all = new List<(double x, double y, double z, double at)>(); var g0 = T0.Ground; if (T0.Solids != null) for (int i = 0; i < T0.Solids.Count; i++) { var q = T0.Solids[i]; all.Add((q.x, q.y, q.z, T0.SolidFeet[i])); }
            // holes in terraces are passed on one side, too
            if (g0 != null) foreach (var sh in g0.Sheets) if (sh.Area != null) foreach (var q in sh.Area.Holes) all.Add((q.x, q.y, q.z, sh.Base(q.x, q.z)));
            if (all.Count == 0) return; int n = all.Count; var up = Enumerable.Range(0, n).ToArray(); int Root(int k) { while (up[k] != k) k = up[k] = up[up[k]]; return k; }
            for (int a = 0; a < n; a++) for (int b = a + 1; b < n; b++) { double dx = all[a].x - all[b].x, dz = all[a].z - all[b].z, r = all[a].y + all[b].y + 3.4; if (dx * dx + dz * dz < r * r) up[Root(a)] = Root(b); }
            foreach (var g in Enumerable.Range(0, n).GroupBy(Root))
            {
                // every passage of the route is a new meeting: collect the stations that lie abeam of a member
                var reach = new SortedDictionary<int, (double l, double h)>(); double x0 = g.Min(k => all[k].x) - 60, x1 = g.Max(k => all[k].x) + 60, z0 = g.Min(k => all[k].z) - 60, z1 = g.Max(k => all[k].z) + 60;
                for (int i = 0; i < N; i++)
                {
                    if (Gap[i] || P[i].x < x0 || P[i].x > x1 || P[i].z < z0 || P[i].z > z1) continue; var node = R[i].Sample(S[i]); if (!node.Open) continue; double tx = T[i].x, tz = T[i].z, tl = Math.Sqrt(tx * tx + tz * tz); if (tl < 0.3) continue; tx /= tl; tz /= tl;
                    foreach (int k in g)
                    {
                        double dx = all[k].x - node.P.x, dz = all[k].z - node.P.z, ahead = Math.Abs(dx * tx + dz * tz), side = dx * tz - dz * tx, r = all[k].y; if (ahead > r + 3.0 || Math.Abs(side) > 60 || Math.Abs(all[k].at - node.P.y) > 9) continue;
                        double w = ahead <= r ? r : r * 0.85; var had = reach.TryGetValue(i, out var q) ? q : (1e9, -1e9); reach[i] = (Math.Min(had.Item1, side - w), Math.Max(had.Item2, side + w));
                    }
                }
                foreach (var run in Split(reach.Keys.ToList()))
                {
                    int a = run.a, b = run.b; bool inside = false; for (int i = a; i <= b; i++) if (reach.TryGetValue(i, out var q)) { var node = R[i].Sample(S[i]); if (q.l - Beside < node.WR + 1 && q.h + Beside > -node.WL - 1) inside = true; }
                    if (!inside)
                    {
                        for (int i = a; i <= b; i++) { if (!reach.TryGetValue(i, out var q)) continue; if (q.l > 0) Hi[i] = Math.Max(Lo[i] + 0.2, Math.Min(Hi[i], q.l - Beside)); else Lo[i] = Math.Min(Hi[i] - 0.2, Math.Max(Lo[i], q.h + Beside)); }
                        continue;
                    }
                    var c = new Clump { I0 = a, L = new double[b - a + 1], H = new double[b - a + 1] }; double l = 0, h = 0; for (int i = a; i <= b; i++) { if (reach.TryGetValue(i, out var q)) (l, h) = q; c.L[i - a] = l; c.H[i - a] = h; } Blocks.Add((a, b, R[a], null, null, c));
                }
            }
            IEnumerable<(int a, int b)> Split(List<int> at) { for (int i = 0; i < at.Count;) { int j = i; while (j + 1 < at.Count && at[j + 1] - at[j] < 8) j++; yield return (at[i], at[j]); i = j + 1; } }
        }

        void FindBlocks()
        {
            void Take(Road r, double s0, double s1, Obstacle o, Zone z) { int a = -1, b = -1; for (int i = 0; i < N; i++) if (R[i] == r && S[i] > s0 && S[i] < s1) { if (a < 0) a = i; b = i; } if (a >= 0) Blocks.Add((a, b, r, o, z, null)); }
            foreach (var o in T0.Obstacles) Take(o.Road, o.S0 - 3.2, o.S1 + 3.2, o, null); foreach (var r in T0.Roads) foreach (var z in r.Zones) if (z.Hole || z.Surface == Overcrest.Core.Surf.Deep) Take(r, z.S0 - 3.5, z.S1 + 3.0, null, z);
            FindClumps(); Blocks.Sort((p, q) => p.i0 != q.i0 ? p.i0.CompareTo(q.i0) : p.i1.CompareTo(q.i1));
        }

        /// <summary>Goes around posts, obstacles and holes, on the side that is closer to the line unless told otherwise.</summary>
        public static bool Tell;
        void Dodge(int[] sides)
        {
            FindBlocks(); Sides = sides != null && sides.Length == Blocks.Count ? sides : new int[Blocks.Count];
            for (int k = 0; k < Blocks.Count; k++)
            {
                var q = Blocks[k]; double At(int i, int g)
                {
                    const double Car = 1.35; if (q.c != null) return g < 0 ? q.c.L[i - q.c.I0] - Beside : q.c.H[i - q.c.I0] + Beside; if (q.z != null) return g < 0 ? q.z.X0 - Car : q.z.X1 + Car;
                    double u = q.o.S1 > q.o.S0 ? DM.Clamp01((S[i] - q.o.S0) / (q.o.S1 - q.o.S0)) : 0; return DM.Lerp(q.o.X0, q.o.X1, u) + g * (q.o.R + Car);
                }
                if (Sides[k] == 0)
                {
                    // room on each side, and how far the line would have to move
                    double cl = 0, cr = 0; for (int i = q.i0; i <= q.i1; i++) { double a = At(i, -1), b = At(i, 1); cl += Math.Max(0, X[i] - a) + (a < Lo[i] ? 60 : 0); cr += Math.Max(0, b - X[i]) + (b > Hi[i] ? 60 : 0); }
                    Sides[k] = q.o != null && q.o.Side != 0 && Math.Min(cl, cr) < 60 && Math.Abs(cl - cr) < 60 * (q.i1 - q.i0 + 1) * 0.5 ? q.o.Side : cl < cr ? -1 : 1;
                }
                // Whatever was asked for: a side without any room is none, if there is room on the other. A hole in the road may also be flown over.
                int noL = 0, noR = 0; for (int i = q.i0; i <= q.i1; i++) { if (At(i, -1) < Lo[i]) noL++; if (At(i, 1) > Hi[i]) noR++; } int was = Sides[k]; if (q.z != null) { } else if (Sides[k] < 0 && noL > 2 && noR == 0) Sides[k] = 1; else if (Sides[k] > 0 && noR > 2 && noL == 0) Sides[k] = -1; if (Tell && was != Sides[k]) Console.WriteLine($"    side of block {k} at {R[q.i0].Name} {S[q.i0]:0}-{S[q.i1]:0} ({(q.o != null ? "obstacle" : q.z != null ? "hole" : "clump")}): {was} has no room at {(was < 0 ? noL : noR)} of {q.i1 - q.i0 + 1}, lane {R[q.i0].Sample(S[q.i0]).WL:0.0}/{R[q.i0].Sample(S[q.i0]).WR:0.0}, left {At(q.i0, -1):0.0} lo {Lo[q.i0]:0.0}, right {At(q.i0, 1):0.0} hi {Hi[q.i0]:0.0}");
                for (int i = q.i0; i <= q.i1; i++) { double x = At(i, Sides[k]); if (Sides[k] > 0) Lo[i] = Math.Min(Hi[i], Math.Max(Lo[i], x)); else Hi[i] = Math.Max(Lo[i], Math.Min(Hi[i], x)); X[i] = DM.Clamp(X[i], Lo[i], Hi[i]); }
            }
            foreach (var q in T0.Posts)
            {
                int bi = -1; double bd = 1e9; for (int i = 0; i < N; i++) { double d = (P[i] - q.Key).LengthSq; if (d < bd) { bd = d; bi = i; } }
                if (bd > 200 || Gap[bi]) continue; double x = V3.Dot(q.Key - R[bi].Sample(S[bi]).P, Rt[bi]), keep = q.Value + 1.25; bool right = X[bi] > x || X[bi] == x && Hi[bi] - x > x - Lo[bi]; int w = 2 + (int)(keep / Step);
                for (int i = Math.Max(0, bi - w); i <= Math.Min(N - 1, bi + w); i++) { if (right) Lo[i] = Math.Min(Hi[i], Math.Max(Lo[i], x + keep)); else Hi[i] = Math.Max(Lo[i], Math.Min(Hi[i], x - keep)); X[i] = DM.Clamp(X[i], Lo[i], Hi[i]); }
            }
            Place();
        }

        /// <summary>Elastic band: relaxes lateral offsets towards minimum curvature inside the road, coarse to fine.</summary>
        public void Smooth()
        {
            // The band keeps to the road and its shoulder, unless somebody has moved the limits past it.
            var Lo = new double[N]; var Hi = new double[N]; for (int i = 0; i < N; i++) { Lo[i] = this.Lo[i] < A[i] ? Math.Min(A[i], this.Hi[i]) : this.Lo[i]; Hi[i] = this.Hi[i] > B[i] ? Math.Max(B[i], this.Lo[i]) : this.Hi[i]; if (Lo[i] > Hi[i]) Lo[i] = Hi[i] = (Lo[i] + Hi[i]) * 0.5; }
            foreach (int step in new[] { 24, 12, 6, 3, 1 })
            {
                int iters = step >= 6 ? 400 : 200;
                for (int it = 0; it < iters; it++)
                    for (int i = step; i < N - step; i++)
                    {
                        V3 mid = (P[i - step] + P[i + step]) * 0.5; double nx = DM.Clamp(X[i] + V3.Dot(mid - P[i], Rt[i]) * 0.5, Lo[i], Hi[i]);
                        if (nx != X[i]) { P[i] += Rt[i] * (nx - X[i]); X[i] = nx; }
                    }
                Place();
            }
        }

        /// <summary>
        /// Keeps further away from holes and blocks, as people do who do not trust their hands: by up to 'extra' metres, but never
        /// past the middle of what is left. Around them the elastic band finds a new way, elsewhere the line stays as it is.
        /// </summary>
        public void Respect(double extra, double early = 0, double edge = 0)
        {
            var g = Clone(); g.Lo = (double[])Lo.Clone(); g.Hi = (double[])Hi.Clone(); var free = new bool[N]; for (int i = 0; i < N; i++) g.X[i] = Off(i); Array.Clear(g.Bias, 0, g.Bias.Length);
            for (int k = 0; k < Blocks.Count; k++)
            {
                var q = Blocks[k];
                // On the right side already some metres before it, but at the earliest half way from the end of the hole before.
                int last = int.MinValue / 4; for (int j = 0; j < Blocks.Count; j++) if (Blocks[j].i1 < q.i0) last = Math.Max(last, Blocks[j].i1);
                int from = Math.Max(q.i0 - 1 - (int)(early / Step), Math.Min(q.i0 - 1, (last + q.i0) / 2)); double lo = Lo[q.i0], hi = Hi[q.i0];
                for (int i = Math.Max(0, from); i <= Math.Min(N - 1, q.i1 + 1); i++)
                {
                    bool here = i >= q.i0 - 1; double a = here ? Lo[i] : lo, b = here ? Hi[i] : hi, e = Math.Min(extra, (b - a) * 0.5);
                    if (Sides[k] > 0) g.Lo[i] = Math.Min(g.Hi[i], Math.Max(g.Lo[i], a + e)); else g.Hi[i] = Math.Max(g.Lo[i], Math.Min(g.Hi[i], b - e));
                }
                for (int i = Math.Max(0, q.i0 - 26); i <= Math.Min(N - 1, q.i1 + 26); i++) free[i] = true;
            }
            // The same for a road that simply ends at its side, the more so the faster it is.
            bool Open(in EdgeDef e) => e.Kind == EdgeKind.Open || e.Kind == EdgeKind.None || e.Kind == EdgeKind.Curb;
            for (int i = 0; edge > 0 && i < N; i++)
            {
                if (Gap[i]) continue; var sp = R[i].SpanAt(S[i], out _); var n = R[i].Sample(S[i]); double e = 1.05 + Math.Min(edge * (1 + V[i] / 60), (n.WL + n.WR) * 0.12), mid = (g.Lo[i] + g.Hi[i]) * 0.5; bool near = false;
                if (Open(sp.Left)) { double a = Math.Min(e - n.WL, mid); if (g.X[i] < a) near = true; g.Lo[i] = Math.Max(g.Lo[i], a); }
                if (Open(sp.Right)) { double b = Math.Max(n.WR - e, mid); if (g.X[i] > b) near = true; g.Hi[i] = Math.Min(g.Hi[i], b); }
                if (near) for (int j = Math.Max(0, i - 26); j <= Math.Min(N - 1, i + 26); j++) free[j] = true;
            }
            for (int i = 0; i < N; i++) if (free[i]) g.X[i] = DM.Clamp(g.X[i], g.Lo[i], g.Hi[i]); else g.Lo[i] = g.Hi[i] = g.X[i];
            g.Place(); g.Smooth(); for (int k = 0; k < Bias.Length; k++) { int i = Math.Min(N - 1, k * Ctl); if (free[i]) Bias[k] = g.X[i] - X[i]; }
            Place();
        }

        /// <summary>
        /// Takes back corrections that only make sense for the driver they were found for: a fast car with its look-ahead never reaches a
        /// target that lies 25 metres to the side for a moment. Away from holes and blocks the line crosses the road at `slope` at most.
        /// </summary>
        public void Calm(double slope)
        {
            int n = Bias.Length; var v = new double[n]; double most = slope * Ctl * Step; int At(int k) => Math.Min(N - 1, k * Ctl); for (int k = 0; k < n; k++) v[k] = Off(At(k)); double[] a = (double[])v.Clone(), b = (double[])v.Clone();
            for (int k = 1; k < n; k++) { a[k] = Math.Min(a[k], a[k - 1] + most); b[k] = Math.Max(b[k], b[k - 1] - most); }
            for (int k = n - 2; k >= 0; k--) { a[k] = Math.Min(a[k], a[k + 1] + most); b[k] = Math.Max(b[k], b[k + 1] - most); }
            for (int k = 0; k < n; k++) { int i = At(k); if (!Blocks.Any(q => i > q.i0 - 20 && i < q.i1 + 14)) Bias[k] += (a[k] + b[k]) * 0.5 - v[k]; }
            Place();
        }

        /// <summary>
        /// Moves the line through corner c up the slope outside it, by a share of what the slope offers. Only the middle of the
        /// bend is told where to run; the elastic band finds the way up and down again.
        /// </summary>
        public void RideSlope(int c, double share, int to = -1)
        {
            var q = Corners[c]; int end = Corners[Math.Max(c, to)].I1, far = 70, a = Math.Max(0, q.I0 - far), b = Math.Min(N - 1, end + far), n = end - q.I0, m0 = q.I0 + Math.Min(24, n / 6), m1 = end - Math.Min(24, n / 6);
            var g = Clone(); g.Lo = (double[])Lo.Clone(); g.Hi = (double[])Hi.Clone(); for (int i = 0; i < N; i++) { g.X[i] = Off(i); if (i < a || i > b) g.Lo[i] = g.Hi[i] = g.X[i]; } Array.Clear(g.Bias, 0, g.Bias.Length);
            for (int i = m0; i <= m1; i++)
            {
                var node = R[i].Sample(S[i]); double edge = q.Sign > 0 ? -node.WL : node.WR, lim = q.Sign > 0 ? Lo[i] : Hi[i], want = Math.Abs(lim) > Math.Abs(edge) ? edge + (lim - edge) * share : lim * 0.9;
                g.Lo[i] = Math.Max(g.Lo[i], want - 0.7); g.Hi[i] = Math.Min(g.Hi[i], want + 0.7); if (g.Lo[i] > g.Hi[i]) g.Lo[i] = g.Hi[i] = DM.Clamp(want, Lo[i], Hi[i]); g.X[i] = DM.Clamp(g.X[i], g.Lo[i], g.Hi[i]);
            }
            g.Place(); g.Smooth(); for (int k = a / Ctl; k <= b / Ctl + 1 && k < Bias.Length; k++) { int i = Math.Min(N - 1, k * Ctl); if (i >= a && i <= b) Bias[k] = g.X[i] - X[i]; }
            Place();
        }

        /// <summary>Bends of the road with a slope outside them that is steep enough to ride on: first and last station.</summary>
        public List<(int i0, int i1)> WallBends()
        {
            var list = new List<(int, int)>(); int i = 0;
            while (i < N)
            {
                double k0 = Gap[i] ? 0 : R[i].Sample(S[i]).Kh; if (Math.Abs(k0) < 1 / 170.0) { i++; continue; } int a = i; double turn = 0; bool wall = false;
                for (; i < N && !Gap[i]; i++) { var n = R[i].Sample(S[i]); if (n.Kh * k0 <= 0 || Math.Abs(n.Kh) < 1 / 170.0) break; turn += Math.Abs(n.Kh) * Step; var e = R[i].SpanAt(S[i], out _); var o = k0 > 0 ? e.Left : e.Right; wall |= o.Kind == EdgeKind.Quarter && o.Angle >= 38 && (k0 > 0 ? n.QL * n.KL : n.QR * n.KR) > 0.8; }
                if (turn > 0.3 && wall) list.Add((a, i - 1)); if (i == a) i++;
            }
            return list;
        }

        /// <summary>Takes a bend on the slope outside it, as high up as gravity and the bend balance at speed v.</summary>
        public void RideWall(int i0, int i1, double v)
        {
            int far = (int)(55 * Math.Max(1, v / 62)), a = Math.Max(0, i0 - far), b = Math.Min(N - 1, i1 + far); var g = Clone(); g.Lo = (double[])Lo.Clone(); g.Hi = (double[])Hi.Clone(); for (int i = 0; i < N; i++) { g.X[i] = Off(i); if (i < a || i > b) g.Lo[i] = g.Hi[i] = g.X[i]; } Array.Clear(g.Bias, 0, g.Bias.Length);
            for (int i = i0 + 6; i <= i1 - 6; i++) { double want = DM.Clamp(WallAt(i, i0, i1, v), Lo[i], Hi[i]); g.Lo[i] = Math.Max(Lo[i], want - 0.8); g.Hi[i] = Math.Min(Hi[i], want + 0.8); g.X[i] = want; }
            g.Place(); g.Smooth(); for (int k = a / Ctl; k <= b / Ctl + 1 && k < Bias.Length; k++) { int i = Math.Min(N - 1, k * Ctl); if (i >= a && i <= b) Bias[k] = g.X[i] - X[i]; }
            Place();
        }

        /// <summary>The place on the slope outside a bend where a car at speed v needs no grip.</summary>
        double WallAt(int i, int i0, int i1, double v)
        {
            double k = 0, c = 0; for (int j = Math.Max(i0, i - 8); j <= Math.Min(i1, i + 8); j++) { k += R[j].Sample(S[j]).Kh; c++; } k /= c; var n = R[i].Sample(S[i]); var sp = R[i].SpanAt(S[i], out _); bool left = k > 0; var e = left ? sp.Left : sp.Right; double w = left ? n.WL : n.WR, want = w * 0.9;
            if (e.Kind == EdgeKind.Quarter) { double side = v * v * Math.Abs(k) + Tune.Gravity * n.R.y * (left ? 1 : -1), down = Math.Max(1, Tune.Gravity * n.U.y); want = w + e.Size * Math.Min(DM.Atan2(side, down), e.Angle * DM.DEG); }
            return left ? -want : want;
        }

        /// <summary>The same line, but posts and holes in a bend are passed on the side where a car lies that takes the wall at speed v.</summary>
        public Line ForWall(int i0, int i1, double v)
        {
            var sd = (int[])Sides.Clone(); bool other = false;
            for (int k = 0; k < Blocks.Count; k++)
            {
                var q = Blocks[k]; int m = (q.i0 + q.i1) / 2; if (m < i0 || m > i1) continue; double at = q.c != null ? (q.c.L[m - q.c.I0] + q.c.H[m - q.c.I0]) * 0.5 : q.z != null ? (q.z.X0 + q.z.X1) * 0.5 : (q.o.X0 + q.o.X1) * 0.5;
                int side = WallAt(m, i0, i1, v) < at ? -1 : 1; if (side != sd[k]) { sd[k] = side; other = true; }
            }
            return other ? WithPick(Pick, sd) : Clone();
        }

        /// <summary>Long bends of the road itself: first and last station.</summary>
        public List<(int i0, int i1)> LongBends()
        {
            var list = new List<(int, int)>(); int i = 0;
            while (i < N)
            {
                double k0 = Gap[i] ? 0 : R[i].Sample(S[i]).Kh; if (Math.Abs(k0) < 1 / 200.0) { i++; continue; } int a = i; double turn = 0;
                for (; i < N && !Gap[i]; i++) { double k = R[i].Sample(S[i]).Kh; if (k * k0 <= 0 || Math.Abs(k) < 1 / 200.0) break; turn += Math.Abs(k) * Step; }
                if (turn > 1.0) list.Add((a, i - 1)); if (i == a) i++;
            }
            return list;
        }

        /// <summary>Takes a bend at an even distance from the middle of the road (share of the half width), as far as holes and obstacles let it.</summary>
        public void Ring(int i0, int i1, double share)
        {
            int far = 40, a = Math.Max(0, i0 - far), b = Math.Min(N - 1, i1 + far); var g = Clone(); g.Lo = (double[])Lo.Clone(); g.Hi = (double[])Hi.Clone(); for (int i = 0; i < N; i++) { g.X[i] = Off(i); if (i < a || i > b) g.Lo[i] = g.Hi[i] = g.X[i]; } Array.Clear(g.Bias, 0, g.Bias.Length);
            for (int i = i0 + 6; i <= i1 - 6; i++) { var n = R[i].Sample(S[i]); double want = DM.Clamp(share * (share < 0 ? n.WL : n.WR), Lo[i], Hi[i]); g.Lo[i] = Math.Max(Lo[i], want - 0.35); g.Hi[i] = Math.Min(Hi[i], want + 0.35); g.X[i] = want; }
            g.Place(); g.Smooth(); for (int k = a / Ctl; k <= b / Ctl + 1 && k < Bias.Length; k++) { int i = Math.Min(N - 1, k * Ctl); if (i >= a && i <= b) Bias[k] = g.X[i] - X[i]; }
            Place();
        }

        /// <summary>The planner may see one long bend as several corners. Returns the last one that bends the same way without a real straight in between.</summary>
        public int SameBend(int c) { int e = c; while (e + 1 < Corners.Count && Corners[e + 1].Sign * Corners[c].Sign > 0 && Corners[e + 1].I0 - Corners[e].I1 < 20) e++; return e; }

        double InvRadius(double r) { double lo = 2, hi = 280; for (int i = 0; i < 40; i++) { double m = (lo + hi) * 0.5; if (Tune.TurnRadius.Eval(m) < r) lo = m; else hi = m; } return lo; }

        void Curvature()
        {
            var k = new double[N];
            for (int i = 0; i < N; i++)
            {
                int w = 4, a = Math.Max(0, i - w), b = Math.Min(N - 1, i + w); V3 d = (P[b] - P[i]).Normalized - (P[i] - P[a]).Normalized; double ds = Math.Max(1, (D[b] - D[a]) * 0.5); k[i] = (i == 0 || i == N - 1) ? 0 : V3.Dot(d, Rt[i]) / ds;
            }
            for (int i = 0; i < N; i++) { double s = 0, c = 0; for (int j = -3; j <= 3; j++) if (i + j >= 0 && i + j < N) { s += k[i + j]; c++; } K[i] = s / c; }
        }

        public void FindCorners()
        {
            Curvature(); Corners.Clear(); int q = 0;
            while (q < N)
            {
                if (Math.Abs(K[q]) < 1 / 420.0) { CornerAt[q++] = -1; continue; }
                int a = q, sg = Math.Sign(K[q]); while (q < N && Math.Sign(K[q]) == sg && Math.Abs(K[q]) >= 1 / 420.0) q++;
                int ap = a; for (int i = a; i < q; i++) { if (Math.Abs(K[i]) > Math.Abs(K[ap])) ap = i; CornerAt[i] = Corners.Count; }
                Corners.Add(new Corner { I0 = a, I1 = q, Apex = ap, Sign = sg });
            }
        }

        /// <summary>Speed limits from steering radius and grip (or slide grip in drift corners), then braking distances back from each corner.</summary>
        /// <summary>Stretches where a careful driver may not slow down, such as the run-up to a jump.</summary>
        public bool[] Keep;

        /// <summary>Target speeds for every station. A margin below 1 takes the corners with that share of the grip.</summary>
        public void Speeds(double margin)
        {
            Curvature(); bool first = VG[0] == 0;
            for (int i = 0; i < N; i++)
            {
                var sp = Surf[(int)Sf[i]]; double kn = 0; { int a = Math.Max(0, i - 3), b = Math.Min(N - 1, i + 3); if (b > a + 1 && !Gap[a] && !Gap[b]) kn = V3.Dot(T[b] - T[a], U[i]) / Math.Max(1, D[b] - D[a]); }
                double kk = Math.Abs(K[i]) + 1e-6, m = (Keep != null && Keep[i] ? Math.Max(margin, 0.985) : margin) * (CornerAt[i] >= 0 ? Corners[CornerAt[i]].Scale : 1), sg = Math.Sign(K[i]), bank = V3.Dot(new V3(0, -Tune.Gravity, 0), Rt[i]) * sg;
                double v = InvRadius(1.0 / kk * sp.Steer * m * 0.93), w = 90;
                for (int it = 0; it < 8; it++)
                {
                    double load = Tune.Gravity * U[i].y + v * v * kn + Math.Min(Tune.DownBase + Tune.DownSpeed * v * v, Tune.DownMax) + sp.Adhesion * 0.6, lf = DM.Clamp(Math.Sqrt(Math.Max(0.5, load) / Tune.Gravity) * 0.9, 0.25, 1.35);
                    double lat = Math.Max(3, (sp.Loose ? sp.SlideLat.Eval(v) * Math.Min(lf, 1.05) : sp.GripLat.Eval(v) * lf) * m + bank), vg = Math.Sqrt(lat / kk); if (vg < v) v = 0.5 * (v + vg);
                    double fast = sp.SlipGain > 0 && !sp.Loose ? DM.InvLerp(sp.SlipFrom * 0.92, sp.SlipFrom * 1.04, w) : 0, ls = Math.Max(3, sp.SlideLat.Eval(w) * m * DM.Lerp(0.92 * Math.Min(lf, 1.08), Math.Min(lf / 0.9, 1.2), fast) + bank), vd = Math.Sqrt(ls / kk); w = 0.5 * (w + Math.Min(vd, 170));
                }
                VG[i] = Math.Max(v, 8); VD[i] = Math.Max(w, 8);
            }
            if (first) foreach (var c in Corners) c.Drift = VG[c.Apex] < 0.84 * VD[c.Apex] && VD[c.Apex] > 24 && VG[c.Apex] < 72;
            for (int i = 0; i < N; i++) V[i] = Gap[i] ? 300 : CornerAt[i] >= 0 && Corners[CornerAt[i]].Drift ? Math.Max(VD[i], VG[i]) : VG[i];
            for (int i = N - 2; i >= 0; i--)
            {
                // Brakes fade once the tyres are busy with cornering, and a slope helps or hurts.
                var sp = Surf[(int)Sf[i]]; double ds = D[i + 1] - D[i], use = DM.Clamp01(V[i + 1] * V[i + 1] * Math.Abs(K[i]) / (sp.Loose ? sp.SlideLat.Eval(V[i + 1]) : sp.GripLat.Eval(V[i + 1]) * 1.1)), b = (sp.Brake + Tune.BrakeSpeed * V[i + 1] * sp.Drive) * 0.85 * (sp.Loose ? DM.Lerp(1, sp.Brake < 18 ? 0.42 : 0.85, DM.InvLerp(0.35, 0.95, use)) : 1) + Tune.Gravity * T[i].y + (sp.Loose ? 1.5 : 2.5);
                if (Gap[i]) b = 0; V[i] = Math.Min(V[i], Math.Sqrt(V[i + 1] * V[i + 1] + 2 * Math.Max(0.3, b) * ds));
            }
        }

        public int Nearest(in V3 p, int from, int back = 4, int fwd = 40)
        {
            int best = from; double bd = 1e18; for (int i = Math.Max(0, from - back); i <= Math.Min(N - 1, from + fwd); i++) { double d = (P[i] - p).LengthSq; if (d < bd) { bd = d; best = i; } } return best;
        }
    }

    public sealed class RunResult
    {
        public bool Finished; public double Time; public double Dist; public int WallTicks; public double TopSpeed;
        public List<VehicleInput> Inputs = new List<VehicleInput>(); public double[] Splits; public string Why = ""; public List<VehicleState> Trace; public List<double> TraceDist; public double MaxOff; public int DriftTicks, AirTicks; public double WorstLanding;
    }

    /// <summary>Follows a line with pure pursuit. Grips where it can and throws the car into a drift where the line asks for more.</summary>
    public sealed class Driver
    {
        public double Look = 0.17, LookSlide = 0.27, LookBase = 5.5, Far = 1.5, Kd = 0.12, SteerNoise = 0, Reaction = 0;
        readonly Line _l; int _i; int _kick; public double Skill = 1;
        public Driver(Line l) { _l = l; }
        public void Reset(int at = 0) { _i = at; _kick = 0; }
        public int Station => _i; public int Kick { get => _kick; set => _kick = value; }

        /// <summary>Steers by the bend of the lane and by the place in it instead of by a point ahead: in loops, or on level road too.</summary>
        public bool BySight, Always;

        public VehicleInput Drive(in VehicleState s)
        {
            _i = _l.Nearest(s.P, _i); double v = s.Speed; var sp = _l.Surf[(int)_l.Sf[_i]];
            bool slide = s.Slide > 0.45 && v > 12; // On a straight the eyes go further ahead: hands that correct every centimetre at 300 km/h begin to weave.
            double bend = 0; for (int q = _i; q < _l.N && _l.D[q] - _l.D[_i] < v * 0.6; q += 2) bend = Math.Max(bend, Math.Abs(_l.K[q]));
            double ld = LookBase + v * (slide ? LookSlide : Look) * (1 + Far * (1 - DM.Smooth(bend * v * v / 12))); int j = _i; while (j < _l.N - 1 && _l.D[j] - _l.D[_i] < ld) j++;
            V3 to = _l.P[j] - s.P, f = s.Q.Forward, u = s.Q.Up, vel = v > 6 ? s.V / v : f;
            V3 dir = slide ? vel : v > 6 ? V3.Lerp(f, vel, 0.35).Normalized : f;
            V3 flat = V3.Reject(to, u); double len = flat.Length; flat = flat.Normalized; dir = V3.Reject(dir, u).Normalized;
            double k = 2 * V3.Dot(V3.Cross(dir, flat), u) / Math.Max(4, len), steer;
            // In a loop the point ahead lies on the other side of the circle and says little about the way there. People follow the lane they see.
            if (BySight && !slide && _i > 4 && _i < _l.N - 12 && (Always && _l.U[_i].y > 0.85 && _l.U[_i + 8].y > 0.85 || V3.Dot(_l.U[_i - 4], _l.U[_i + 8]) < 0.92))
            {
                V3 P(int q) => _l.P[Math.Min(_l.N - 1, Math.Max(0, q))]; int m = _i + 3, w = _l.U[_i].y > 0.85 ? 4 : 2; V3 r0 = _l.Rt[_i], t0 = (P(_i + 1) - P(_i - 1)).Normalized; double lane = V3.Dot((P(m + w) - P(m)).Normalized - (P(m) - P(m - w)).Normalized, _l.Rt[Math.Min(_l.N - 1, m)]) / (w * Line.Step);
                double reach = LookBase + v * Look, off = V3.Dot(s.P - P(_i), r0), turn = V3.Dot(vel, r0) - V3.Dot(t0, r0); k = lane - 2 * (off + turn * reach) / (reach * reach);
            }
            // corner coming up?
            int a = _i; while (a < _l.N - 1 && _l.D[a] - _l.D[_i] < v * 0.05) a++;
            int e = _i; int ci = -1; double lead = 0; for (; e < _l.N - 1 && _l.D[e] - _l.D[_i] < v * 0.35; e++) if (_l.CornerAt[e] >= 0 && _l.Corners[_l.CornerAt[e]].Drift) { ci = _l.CornerAt[e]; lead = (_l.D[e] - _l.D[_i]) / Math.Max(v, 5); break; }
            bool brake = false, gas = true; double target = _l.V[a];
            if (slide)
            {
                double cap = 1.2 * sp.SlideLat.Eval(v) * (sp.Loose ? 1 : 1.25), need = DM.Clamp(k * v * v, -cap, cap), vt = DM.Clamp(need / Math.Max(0.2, sp.SlideStiffness), -v * 0.95, v * 0.95), beta = DM.Asin(vt / v), maxB = sp.SlideAngle.Eval(v) * DM.DEG; steer = beta / maxB;
                // damp towards the requested angle
                steer += (beta + s.Slip) * 0.25;
                // A fast slide on firm ground is steered with the lock: little of it runs wide, more of it runs tight.
                if (sp.SlipGain > 0 && !sp.Loose && v > sp.SlipFrom)
                {
                    double wide = _l.Tune.SwiftWide, tyres = k * v * v + _l.Tune.Gravity * _l.Rt[_i].y, share = Math.Abs(tyres) / (1.2 * sp.SlideLat.Eval(v)); if (share > 0.42) steer = Math.Sign(tyres) * DM.Clamp(share < 1 ? 0.30 + 0.55 * (share - wide) / (1 - wide) : 0.85 + (share - 1), 0.38, 1);
                } if (v > target * 1.06 + 1) brake = true; else if (v > target * 1.03 + 0.5 && !sp.Loose) gas = false;
                // Far too fast with no real bend here: let the tyres bite again, sliding wastes the brakes.
                if (sp.Loose && v > target * 1.10 + 2 && Math.Abs(k * v * v) < 0.45 * sp.SlideLat.Eval(v)) { gas = false; steer = DM.Clamp(steer, -0.2, 0.2); }
            }
            else
            {
                steer = k * _l.Tune.TurnRadius.Eval(v) / sp.Steer; steer -= Kd * (V3.Dot(s.W, u) - v * k) * 0.25;
                if (v > target * 1.02 + 0.3) { gas = false; if (v > target * 1.035 + 0.8) { brake = true; if (sp.Loose && Math.Abs(steer) < 0.45) steer = DM.Clamp(steer, -0.21, 0.21); } }
            }
            if (_kick > 0) { _kick--; if (s.Slide < 0.6) { brake = true; gas = true; steer = Math.Sign(steer) * Math.Max(Math.Abs(steer), 0.62); } else _kick = 0; }
            else if (ci >= 0 && !slide && s.Ground > 0.8 && lead <= _l.Corners[ci].Lead && v > 18 && !sp.Loose)
            {
                var c = _l.Corners[ci]; int m = Math.Min(_l.N - 1, Math.Max(_i, Math.Min(c.Apex, _i + (int)(v * 0.22 / Line.Step))));
                bool fast = v > sp.SlipFrom;
                if (fast ? Math.Abs(_l.K[m]) > 1 / 380.0 : v > _l.VG[m] * 1.03 && Math.Abs(_l.K[m]) > 1 / 140.0) { _kick = fast ? 7 : 14; steer = c.Sign * 0.7; brake = true; }
            }
            steer = DM.Clamp(steer, -1, 1); if (s.Airborne) { steer = 0; gas = true; brake = s.AirTicks > 6 && V3.Dot(s.W, s.W) > 0.05; }
            return new VehicleInput(steer, gas, brake);
        }

        /// <summary>Open ground beside the track.</summary>
        public static bool OnLand(in VehicleState s) => RaceSim.OnLand(s);

        public static RunResult Run(RaceSim race, Line line, Driver d, double maxTime = 150, bool trace = false)
        {
            race.Restart(true); d.Reset(); var r = new RunResult(); if (trace) { r.Trace = new List<VehicleState>(); r.TraceDist = new List<double>(); } double bestD = 0; int stuck = 0; int n = (int)(maxTime * 100);
            for (int i = 0; i < n; i++)
            {
                var inp = d.Drive(race.Car.S); r.Inputs.Add(inp); race.Step(inp); ref var s = ref race.Car.S; double dd = race.Tracker.Position.Distance;
                if (trace) { r.Trace.Add(s); r.TraceDist.Add(dd); }
                if (s.WallTicks > 0) r.WallTicks++; if (s.Slide > 0.5 && s.Ground > 0) r.DriftTicks++; if (s.Airborne) r.AirTicks++; if (race.Car.Events.Landed) r.WorstLanding = Math.Max(r.WorstLanding, race.Car.Events.LandSpeed);
                r.TopSpeed = Math.Max(r.TopSpeed, s.Kmh); if (race.Phase == RacePhase.Finished) { r.Finished = true; r.Time = race.FinishTime; break; }
                if (race.Respawns > 0 || race.Events.OutOfBounds) { r.Why = "fell at " + bestD.ToString("0") + "m"; break; }
                r.MaxOff = Math.Max(r.MaxOff, race.Tracker.Position.Off); if (dd > bestD + 0.5) { bestD = dd; stuck = 0; } else if (++stuck > 350) { r.Why = "stuck at " + bestD.ToString("0") + "m"; break; }
            }
            if (!r.Finished && r.Why == "") r.Why = "timeout at " + bestD.ToString("0") + "m cps " + race.CheckpointsHit + "/" + race.Track.CheckpointCount;
            r.Dist = bestD; r.Splits = (double[])race.Splits.Clone(); return r;
        }
    }

    /// <summary>
    /// Improves a line by trying small changes and keeping what is faster: where the car runs, how fast it takes each
    /// corner, whether it grips or slides and when the slide starts.
    /// </summary>
    public static class Optimiser
    {
        /// <summary>A short look while a track is being built: fewer joins, one round of questions.</summary>
        public static bool Quick;
        sealed class Check { public RaceSim.Snapshot Race; public int Station, Kick, Tick; }
        sealed class Attempt { public bool Ok; public double Time = 1e9, Reach; public List<Check> Checks; public double[] At; }

        /// <summary>Latest stored moment of a run that is still valid for a changed line: everything the driver could see by then is the same.</summary>
        static int Resume(Line a, Line b, Attempt run)
        {
            int d = 0; while (d < a.N && a.V[d] == b.V[d] && (a.P[d] - b.P[d]).LengthSq < 1e-18) d++;
            for (int c = 0; c < a.Corners.Count; c++) { var p = a.Corners[c]; var q = b.Corners[c]; if (p.Drift != q.Drift || p.Lead != q.Lead) { d = Math.Min(d, p.I0); break; } }
            int k = 0; while (k + 1 < run.Checks.Count && run.Checks[k + 1].Station < d - 45) k++; return k;
        }

        static Attempt Simulate(RaceSim race, Line line, Attempt from, int startCheck, double[] bound, double limit)
        {
            var d = new Driver(line); var r = new Attempt { Checks = new List<Check>(), At = new double[line.N] }; Array.Fill(r.At, 1e9);
            if (from != null && startCheck > 0) { for (int i = 0; i <= startCheck; i++) r.Checks.Add(from.Checks[i]); var c = from.Checks[startCheck]; race.Load(c.Race); d.Reset(c.Station); d.Kick = c.Kick; for (int i = 0; i <= c.Station; i++) r.At[i] = from.At[i]; }
            else { race.Restart(true); d.Reset(); }
            int last = d.Station, idle = 0, good = last, wild = 0;
            for (int i = 0; i < 16000; i++)
            {
                if (race.Tick % 60 == 0 && (r.Checks.Count == 0 || race.Tick > r.Checks[r.Checks.Count - 1].Tick)) r.Checks.Add(new Check { Race = race.Save(), Station = d.Station, Kick = d.Kick, Tick = race.Tick });
                race.Step(d.Drive(race.Car.S)); if (race.Phase == RacePhase.Finished) { r.Ok = true; r.Time = race.FinishTime; return r; }
                // Progress only counts while the car is still on the road.
                if (race.Car.S.Ground > 0 && (line.P[d.Station] - race.Car.S.P).LengthSq < 90) good = d.Station;
                if (race.Car.S.Ground > 0) wild = Driver.OnLand(race.Car.S) ? wild + 1 : 0; if (wild > 40 || race.Respawns > 0 || race.Events.OutOfBounds) { r.Reach = good; return r; }
                foreach (var g in line.Checks) if (d.Station > g.at + 14 && !race.Hit[g.group]) { r.Reach = Math.Min(good, g.at - 1); return r; }
                int st = d.Station; if (st > last) { for (int q = last + 1; q <= st; q++) r.At[q] = race.Tick * 0.01; last = st; idle = 0; if (bound != null && race.Tick * 0.01 > bound[st] + limit) { r.Reach = st; return r; } } else if (++idle > 250) { r.Reach = good; return r; }
            }
            return r;
        }

        /// <summary>Whether a run was clearly faster than the reference at a station.</summary>
        static bool Ahead(Attempt a, Attempt cur, int station) => station < a.At.Length && a.At[station] < cur.At[station] - 0.06;

        /// <summary>A change that brings more speed often spoils the next bend. Slows down where the run fails before the change is given up.</summary>
        static (Line, Attempt) Repair(RaceSim sim, Line l, Attempt a, Attempt cur, int keep, int tries)
        {
            for (int k = 0; k < tries && !a.Ok; k++)
            {
                int near = l.Corners.FindLastIndex(q => q.I0 <= a.Reach + 6); if (near < 0 || l.Corners[near].I1 <= keep) return (l, a); var n = l.Clone(); n.Corners[near].Scale *= k < 3 ? 0.93 : 0.86; if (near > 0 && l.Corners[near - 1].I0 > keep) n.Corners[near - 1].Scale *= 0.96;
                n.Speeds(1); int check = Resume(l, n, a); var b = Simulate(sim, n, check > 0 ? a : null, check, cur.At, 1.5); if (!b.Ok && b.Reach < keep) return (l, a); l = n; a = b;
            }
            return (l, a);
        }

        /// <summary>Takes over every stretch in which the other drive is faster and which fits into this one.</summary>
        static (Line, Attempt, int) Splice(RaceSim[] sims, Line best, Attempt cur, Line other, Attempt alt)
        {
            const int Cut = 14; int wins = 0;
            for (int round = 0; round < (Quick ? 2 : 6); round++)
            {
                var pairs = new List<(double gain, int a, int b)>(); double At(Attempt x, int i) => i <= 0 ? 0 : i >= best.N ? x.Time : x.At[i];
                for (int a = 0; a < best.N; a += Cut) for (int b = a + Cut * 2; b < best.N + Cut; b += Cut) { double g = At(cur, b) - At(cur, a) - (At(alt, b) - At(alt, a)); if (g > 0.012 && g < 100) pairs.Add((g / (1 + (b - a) * 0.002), a, Math.Min(b, best.N))); }
                pairs.Sort((p, q) => q.gain.CompareTo(p.gain)); var pick = new List<(double gain, int a, int b)>(); foreach (var p in pairs) { if (pick.Count >= (Quick ? 12 : 40)) break; if (!pick.Any(q => Math.Abs(q.a - p.a) + Math.Abs(q.b - p.b) <= Cut)) pick.Add(p); }
                if (pick.Count == 0) break; var made = new (Line l, Attempt r)[pick.Count]; var bb = best; var cc = cur;
                Parallel.For(0, sims.Length, w => { for (int i = w; i < pick.Count; i += sims.Length) { var l = bb.Mix(other, pick[i].a, pick[i].b); var r = Simulate(sims[w], l, null, 0, cc.At, 0.8); if (!r.Ok && Ahead(r, cc, Math.Min(pick[i].b, bb.N - 1))) (l, r) = Repair(sims[w], l, r, cc, pick[i].b, 5); made[i] = (l, r); } });
                bool better = false; foreach (var (l, r) in made) if (r.Ok && r.Time < cur.Time - 0.0005) { best = l; cur = r; better = true; } if (!better) break; wins++;
            }
            return (best, cur, wins);
        }

        /// <summary>
        /// Several searches side by side that hand each other their best stretches between rounds. One search alone soon sits
        /// in the first good solution it meets, and what it finds then depends on luck.
        /// </summary>
        public static Line Evolve(TrackData t, Line saved, double seconds, int seed, Action<string> log, int threads = 4, int rounds = 4, Route route = null)
        {
            threads = Math.Max(1, Math.Min(threads, Environment.ProcessorCount)); route = route ?? (saved != null ? saved.Route : t.Routes[0]); int n = Math.Max(2, threads); var sims = Enumerable.Range(0, n).Select(_ => new RaceSim(t, new VehicleTuning(), SurfaceTable.Default())).ToArray();
            int through = 0; Quick = seconds < 8; var chain = new Line[n]; var run = new Attempt[n]; bool land = t.Ground != null; for (int i = 0; i < n; i++) chain[i] = i == 0 && saved != null ? saved : Line.Create(t, route, null, null, land ? new[] { 0.0, 7, 16, 0 }[i % 4] : 0, i % 4 == 3 ? new int[64] : null); Line best = null; Attempt cur = null; var text = new List<string>();
            for (int r = 0; r < rounds; r++)
            {
                Parallel.For(0, n, new ParallelOptions { MaxDegreeOfParallelism = threads }, i => { chain[i] = Improve(t, chain[i], seconds / rounds * threads / n, seed + r * 977 + i * 131, null, true, 1, r == 0 || r == rounds / 2 && !Quick, (i + r) % n, n, () => through > 0); run[i] = Simulate(sims[i], chain[i], null, 0, null, 0); if (run[i].Ok) System.Threading.Interlocked.Increment(ref through); });
                var order = Enumerable.Range(0, n).OrderBy(i => run[i].Time).ToArray(); if (!run[order[0]].Ok) { log?.Invoke("  round " + (r + 1) + ": nobody finishes, best reaches station " + run.Max(x => x.Reach)); continue; }
                if (cur == null || run[order[0]].Time < cur.Time) { best = chain[order[0]]; cur = run[order[0]]; } double raw = cur.Time; int joins = 0;
                foreach (int i in order) if (run[i].Ok && chain[i] != best) { int w; (best, cur, w) = Splice(sims, best, cur, chain[i], run[i]); joins += w; }
                text.Add($"{string.Join(" ", order.Select(i => run[i].Ok ? run[i].Time.ToString("0.00") : "-"))} > {cur.Time:0.000}");
                // The best goes on, and so does whoever is not too far behind: other ideas are worth keeping for a while.
                bool last = r >= rounds - 2; for (int k = 0; k < n; k++) if (k == order[n - 1] || k == order[0] || last || !run[k].Ok) chain[k] = best; else { var (l, a, _) = Splice(sims, chain[k], run[k], best, cur); chain[k] = l; }
            }
            log?.Invoke("search: " + string.Join(" | ", text)); return best ?? chain[0];
        }

        /// <summary>Returns the improved line. Reports progress through log.</summary>
        public static Line Improve(TrackData t, Line start, double seconds, int seed, Action<string> log, bool drift = true, int threads = 4, bool probe = true, int part = 0, int parts = 1, Func<bool> enough = null)
        {
            int th = Math.Max(1, Math.Min(threads, Environment.ProcessorCount)); var sims = Enumerable.Range(0, th).Select(_ => new RaceSim(t, new VehicleTuning(), SurfaceTable.Default())).ToArray();
            var best = start.Clone(); best.Speeds(1); var cur = Simulate(sims[0], best, null, 0, null, 0);
            // First find any run that finishes. Slow down only where it goes wrong; being careful everywhere is the last resort.
            var spare = cur.Ok ? null : Enumerable.Range(0, 4).Select(_ => new RaceSim(t, new VehicleTuning(), SurfaceTable.Default())).ToArray(); double stuckAt = -1; int same = 0;
            for (int k = 0; k < 90 && !cur.Ok && !(k > 8 && enough != null && enough()); k++)
            {
                var set = new (Line l, Attempt a)[4]; if (cur.Reach > stuckAt + 3) { stuckAt = cur.Reach; same = 0; } else same++;
                Parallel.For(0, 4, new ParallelOptions { MaxDegreeOfParallelism = th }, i =>
                {
                    var g = new Random(seed * 7919 + k * 4 + i); var l = best.Clone(); int near = l.Corners.FindLastIndex(q => q.I0 <= cur.Reach + 4); int check = 0;
                    if (same < 6 && i < 3) { double f = i == 0 ? 0.94 : i == 1 ? 0.87 : 0.78; for (int back = 0; back < 2 + same / 2; back++) if (near - back >= 0) l.Corners[near - back].Scale = Math.Max(0.35, l.Corners[near - back].Scale * DM.Lerp(f, 1, back * 0.3)); }
                    else if (same > 0 && same % 12 == 11 && i == 0) foreach (var c in l.Corners) c.Scale *= 0.93;
                    else
                    {
                        for (int back = 0; back < 3; back++) if (near - back >= 0) { var c = l.Corners[near - back]; if (g.NextDouble() < 0.75 - back * 0.2) c.Scale = DM.Clamp(c.Scale * (0.82 + 0.26 * g.NextDouble()), 0.35, 1.5); if (g.NextDouble() < 0.18) c.Drift = !c.Drift; }
                        int bi = Math.Max(0, (int)(cur.Reach / Line.Ctl) - g.Next(14)), span = 1 + g.Next(4); double amt = (g.NextDouble() * 2 - 1) * 4; for (int q = -span; q <= span; q++) if (bi + q >= 0 && bi + q < l.Bias.Length) l.Bias[bi + q] += amt * (1 - Math.Abs(q) / (span + 1.0)); l.Place();
                    }
                    l.Speeds(1); if (cur.Checks != null) check = Resume(best, l, cur);
                    set[i] = (l, Simulate(spare[i], l, check > 0 ? cur : null, check, null, 0));
                });
                foreach (var q in set) if (q.a.Ok && !cur.Ok || q.a.Ok && q.a.Time < cur.Time || !cur.Ok && q.a.Reach > cur.Reach) { best = q.l; cur = q.a; }
            }
            log?.Invoke($"start: {(cur.Ok ? cur.Time.ToString("0.000") : "does not finish, reached station " + cur.Reach + "/" + best.N)}"); if (!cur.Ok) return best;
            var sw = System.Diagnostics.Stopwatch.StartNew(); int tries = 0, wins = 0;
            // The other side of every obstacle deserves one try. Several searches that later share their finds divide this work: every one takes its part.
            for (int m = 0; probe && m < best.Blocks.Count; m++)
            {
                if (m % parts != part) continue;
                var sd = (int[])best.Sides.Clone(); sd[m] = -sd[m]; var from = best; int i0 = best.Blocks[m].i0 - 40, i1 = best.Blocks[m].i1 + 25; var set = new (Line l, Attempt a)[3];
                Parallel.For(0, 3, new ParallelOptions { MaxDegreeOfParallelism = th }, i =>
                {
                    var l = from.WithPick(from.Pick, sd); for (int c = Math.Max(0, i0 / Line.Ctl); c <= i1 / Line.Ctl + 1 && c < l.Bias.Length; c++) l.Bias[c] = 0; l.Place(); foreach (var c in l.Corners) if (c.I1 >= i0 && c.I0 <= i1) c.Scale *= 1 - 0.08 * i; l.Speeds(1);
                    set[i] = (l, Simulate(new RaceSim(t, new VehicleTuning(), SurfaceTable.Default()), l, null, 0, cur.At, 1.5));
                });
                foreach (var q in set) if (q.a.Ok && q.a.Time < cur.Time) { best = q.l; cur = q.a; }
            }
            // Every boost pad once taken, once left alone.
            for (int m = 0; probe && m < best.Spots.Count; m++)
            {
                if (m % parts != part) continue; var tk = (int[])best.Take.Clone(); tk[m] = 1 - tk[m]; var from = best; int at = best.Spots[m].at; var set = new (Line l, Attempt a)[4];
                Parallel.For(0, 4, new ParallelOptions { MaxDegreeOfParallelism = th }, i => { var l = from.WithPads(tk); foreach (var c in l.Corners) if (c.I1 >= at - 30 && c.I0 <= at + 60) c.Scale = i == 3 ? 1.1 : c.Scale * (1 - 0.08 * i); l.Speeds(1); set[i] = (l, Simulate(new RaceSim(t, new VehicleTuning(), SurfaceTable.Default()), l, null, 0, cur.At, 1.5)); });
                foreach (var q in set) { tries++; if (q.a.Ok && q.a.Time < cur.Time) { best = q.l; cur = q.a; wins++; } }
            }
            // A slope outside a bend may carry more speed than the short way round. The band never finds it by itself.
            for (int c = 0; probe && c < best.Corners.Count; c++)
            {
                var q = best.Corners[c]; int e = best.SameBend(c), i1 = best.Corners[e].I1; double turn = 0; for (int i = q.I0; i < i1; i++) turn += Math.Abs(best.K[i]) * Line.Step; double room = 0; for (int i = q.I0; i < i1; i++) { var node = best.R[i].Sample(best.S[i]); room = Math.Max(room, q.Sign > 0 ? -best.Lo[i] - node.WL : best.Hi[i] - node.WR); }
                if (turn < 0.35 || room < 0.6 || c % parts != part) continue; var from = best; var set = new (Line l, Attempt a)[e > c ? 12 : 8];
                Parallel.For(0, set.Length, new ParallelOptions { MaxDegreeOfParallelism = th }, w =>
                {
                    // Eight tries for the bend as a whole, or four of them for its first corner alone.
                    bool whole = e == c || w < 8; int to = whole ? e : c; var l = from.Clone(); l.RideSlope(c, new[] { 0.25, 0.5, 0.75, 1.0 }[w % 4], to); for (int k = c; k <= to && k < l.Corners.Count; k++) { l.Corners[k].Drift = false; l.Corners[k].Scale = w < 4 || !whole ? 1.4 : 2.0; } l.Speeds(1); var sim = new RaceSim(t, new VehicleTuning(), SurfaceTable.Default()); var r = Simulate(sim, l, null, 0, cur.At, 1.5);
                    set[w] = r.Ok || !Ahead(r, cur, from.Corners[to].I1 + 20) ? (l, r) : Repair(sim, l, r, cur, from.Corners[to].I1, 9);
                });
                foreach (var (l, a) in set) { tries++; if (a.Ok && a.Time < cur.Time - 0.0005) { best = l; cur = a; wins++; } }
            }
            var walls = best.WallBends();
            for (int m = 0; probe && m < walls.Count; m++)
            {
                if (m % parts != part) continue; var (i0, i1) = walls[m]; var from = best; var set = new (Line l, Attempt a)[8]; double v0 = i0 > 14 && cur.At[i0 - 2] < 1e8 && cur.At[i0 - 2] > cur.At[i0 - 14] + 0.01 ? 12 * Line.Step / (cur.At[i0 - 2] - cur.At[i0 - 14]) : 62;
                Parallel.For(0, set.Length, new ParallelOptions { MaxDegreeOfParallelism = th }, w =>
                {
                    double v = v0 * new[] { 0.72, 0.86, 1.0, 1.14 }[w % 4]; var l = from.ForWall(i0, i1, v); l.RideWall(i0, i1, v); foreach (var c in l.Corners) if (c.I1 >= i0 - 8 && c.I0 <= i1) { c.Drift = false; c.Scale = w < 4 ? 1.5 : 2.4; } l.Speeds(1); var sim = new RaceSim(t, new VehicleTuning(), SurfaceTable.Default()); var r = Simulate(sim, l, null, 0, cur.At, 1.5);
                    set[w] = r.Ok || !Ahead(r, cur, i1 + 20) ? (l, r) : Repair(sim, l, r, cur, i1, 9);
                });
                foreach (var (l, a) in set) { tries++; if (a.Ok && a.Time < cur.Time - 0.0005) { best = l; cur = a; wins++; } }
            }
            // Even circles: where holes or obstacles stand in a long bend, the planner weaves from edge to edge, which costs more than it saves.
            var rings = best.LongBends();
            for (int m = 0; probe && m < rings.Count; m++)
            {
                if (m % parts != part) continue; var (i0, i1) = rings[m]; var from = best; var set = new (Line l, Attempt a)[12];
                Parallel.For(0, set.Length, new ParallelOptions { MaxDegreeOfParallelism = th }, w =>
                {
                    var l = from.Clone(); l.Ring(i0, i1, new[] { -0.6, -0.35, -0.1, 0.1, 0.35, 0.6 }[w % 6]); foreach (var c in l.Corners) if (c.I1 >= i0 - 8 && c.I0 <= i1) { c.Drift = false; c.Scale = w < 6 ? 1.0 : 1.12; } l.Speeds(1); var sim = new RaceSim(t, new VehicleTuning(), SurfaceTable.Default()); var r = Simulate(sim, l, null, 0, cur.At, 1.5);
                    set[w] = r.Ok || !Ahead(r, cur, i1 + 20) ? (l, r) : Repair(sim, l, r, cur, i1, 9);
                });
                foreach (var (l, a) in set) { tries++; if (a.Ok && a.Time < cur.Time - 0.0005) { best = l; cur = a; wins++; } }
            }
            for (int m = 0; probe && m < best.Multi.Count; m++) for (int p = -1; p < best.Multi[m].lanes; p++)
            {
                if (p == best.Pick[m] || m % parts != part) continue; var pk = (int[])best.Pick.Clone(); pk[m] = p; var set = new (Line l, Attempt a)[4]; var from = best;
                Parallel.For(0, 4, new ParallelOptions { MaxDegreeOfParallelism = th }, i => { var l = from.WithPick(pk); foreach (var c in l.Corners) if (c.I1 >= l.Multi[m].i0 && c.I0 <= l.Multi[m].i1) c.Scale *= 1 - 0.08 * i; l.Speeds(1); set[i] = (l, Simulate(new RaceSim(t, new VehicleTuning(), SurfaceTable.Default()), l, null, 0, cur.At, 1.5)); });
                foreach (var q in set) if (q.a.Ok && q.a.Time < cur.Time) { best = q.l; cur = q.a; }
            }
            // Grip or slide is a yes/no question per corner, so ask it once for every corner before fine tuning.
            // Fast bends have a third answer: a shallow slide that is held all the way round and pays with thrust. It needs its own speed.
            for (int c = 0; drift && probe && c < best.Corners.Count; c++)
            {
                var q = best.Corners[c]; var sp = best.Surf[(int)best.Sf[q.Apex]]; int e = best.SameBend(c); if (c % parts != part || sp.Loose || sp.SlipGain <= 0 || best.VD[q.Apex] < sp.SlipFrom * 0.96 || q.I1 - q.I0 < 40 / Line.Step) continue;
                var from = best; var set = new (Line l, Attempt a)[e > c ? 8 : 4];
                Parallel.For(0, set.Length, new ParallelOptions { MaxDegreeOfParallelism = th }, w =>
                {
                    int to = w < 4 ? c : e; var l = from.Clone(); for (int k = c; k <= to; k++) { l.Corners[k].Drift = true; l.Corners[k].Scale = new[] { 0.9, 1.0, 1.12, 1.25 }[w % 4]; } l.Speeds(1); var sim = new RaceSim(t, new VehicleTuning(), SurfaceTable.Default()); var r = Simulate(sim, l, null, 0, cur.At, 1.5);
                    set[w] = r.Ok || !Ahead(r, cur, from.Corners[to].I1) ? (l, r) : Repair(sim, l, r, cur, from.Corners[to].I1, 9);
                });
                foreach (var (l, a) in set) { tries++; if (a.Ok && a.Time < cur.Time - 0.0005) { best = l; cur = a; wins++; } }
            }
            if (drift && probe) for (int c0 = 0; c0 < best.Corners.Count; c0 += th)
            {
                var cand = new (Line l, Attempt a)[Math.Min(th, best.Corners.Count - c0)]; var bb = best; var cc = cur;
                Parallel.For(0, cand.Length, w =>
                {
                    var l = bb.Clone(); var c = l.Corners[c0 + w]; c.Drift = !c.Drift; l.Speeds(1); cand[w] = (l, Simulate(sims[w], l, cc, Resume(bb, l, cc), cc.At, 0.6));
                });
                foreach (var (l, a) in cand) { tries++; if (a.Ok && a.Time < cur.Time - 0.0005) { best = l; cur = a; wins++; } }
            } var rngs = Enumerable.Range(0, th).Select(i => new Random(seed * 100 + i)).ToArray();
            while (sw.Elapsed.TotalSeconds < seconds)
            {
                var cand = new (Line l, Attempt a)[th]; double heat = Math.Max(0.12, 1 - sw.Elapsed.TotalSeconds / seconds);
                Parallel.For(0, th, w =>
                {
                    var g = rngs[w]; var l = best.Clone(); double pick = g.NextDouble();
                    if (pick < 0.62 || l.Corners.Count == 0)
                    {
                        int c = g.Next(l.Bias.Length); int span = 1 + g.Next(4); double amt = (g.NextDouble() * 2 - 1) * 5 * heat; for (int q = -span; q <= span; q++) if (c + q >= 0 && c + q < l.Bias.Length) l.Bias[c + q] += amt * (1 - Math.Abs(q) / (span + 1.0)); l.Place();
                    }
                    else
                    {
                        var c = l.Corners[g.Next(l.Corners.Count)];
                        if (pick < 0.86) c.Scale = DM.Clamp(c.Scale * (1 + (g.NextDouble() * 2 - 1) * 0.16 * heat), 0.5, 2.6); else if (pick < 0.94) c.Lead = DM.Clamp(c.Lead + (g.NextDouble() * 2 - 1) * 0.12, 0, 0.34); else if (drift) c.Drift = !c.Drift;
                    }
                    l.Speeds(1);
                    cand[w] = (l, Simulate(sims[w], l, cur, Resume(best, l, cur), cur.At, 0.25));
                });
                foreach (var (l, a) in cand) { tries++; if (a.Ok && a.Time < cur.Time - 0.0005) { best = l; cur = a; wins++; break; } }
            }
            log?.Invoke($"best: {cur.Time:0.000} after {tries} tries, {wins} improvements" + (best.Multi.Count > 0 ? ", lanes " + string.Join(",", best.Pick) : "")); return best;
        }
    }
}
