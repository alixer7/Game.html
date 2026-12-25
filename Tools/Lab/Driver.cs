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
        public List<Corner> Corners = new List<Corner>(); public int N; public VehicleTuning Tune; public SurfaceParams[] Surf;

        public static Line Create(TrackData t, Route route, double margin = 1.5)
        {
            var l = new Line { Route = route, T0 = t, Tune = new VehicleTuning(), Surf = SurfaceTable.Default() };
            var rr = new List<Road>(); var ss = new List<double>(); var gp = new List<bool>(); var lo = new List<double>(); var hi = new List<double>();
            foreach (var leg in route.Legs)
            {
                int n = Math.Max(1, (int)Math.Round((leg.S1 - leg.S0) / Step));
                for (int i = 0; i < n; i++)
                {
                    double s = leg.S0 + (leg.S1 - leg.S0) * i / n; var node = leg.Road.Sample(s); leg.Road.SpanAt(s, out bool gap);
                    rr.Add(leg.Road); ss.Add(s); gp.Add(gap); lo.Add(-Math.Max(0.2, node.WL - margin)); hi.Add(Math.Max(0.2, node.WR - margin));
                }
            }
            l.N = rr.Count; l.R = rr.ToArray(); l.S = ss.ToArray(); l.Gap = gp.ToArray(); l.Lo = lo.ToArray(); l.Hi = hi.ToArray(); int m = l.N;
            l.X = new double[m]; l.P = new V3[m]; l.T = new V3[m]; l.U = new V3[m]; l.Rt = new V3[m]; l.V = new double[m]; l.K = new double[m]; l.D = new double[m]; l.VG = new double[m]; l.VD = new double[m]; l.Sf = new Surf[m]; l.CornerAt = new int[m]; l.Bias = new double[m / Ctl + 2];
            l.Bowls(); l.Place(); l.Pads(); l.Steady(); l.Smooth(); l.FindCorners(); l.Speeds(1); return l;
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
            var node = R[i].Sample(S[i]); var sp = R[i].SpanAt(S[i], out _); double tot = 0, acc = 0, f = (x + node.WL) / Math.Max(0.1, node.WL + node.WR); foreach (var la in sp.Lanes) tot += la.Share;
            foreach (var la in sp.Lanes) { acc += la.Share; if (f * tot <= acc) return la.Surface; } return sp.Lanes[sp.Lanes.Length - 1].Surface;
        }

        /// <summary>Boost pads are worth a detour: pins the line to every pad that lies on this route.</summary>
        void Pads()
        {
            foreach (var pad in T0.Pads)
            {
                if (pad.Kind == PadKind.Coast) continue; int bi = -1; double bd = 1e9; for (int i = 0; i < N; i++) { double d = (R[i].Sample(S[i]).P - pad.Pose.p).LengthSq; if (d < bd) { bd = d; bi = i; } }
                if (bd > 400) continue; double x = V3.Dot(pad.Pose.p - R[bi].Sample(S[bi]).P, Rt[bi]); if (x < Lo[bi] - 2 || x > Hi[bi] + 2) continue;
                double hw = Math.Max(0.3, pad.HalfWidth - 0.4); int w = Math.Max(1, (int)(pad.HalfLength / Step)); for (int i = Math.Max(0, bi - w); i <= Math.Min(N - 1, bi + w); i++) { Lo[i] = DM.Clamp(x - hw, Lo[i], Hi[i]); Hi[i] = DM.Clamp(x + hw, Lo[i], Hi[i]); X[i] = DM.Clamp(X[i], Lo[i], Hi[i]); }
            }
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
                if (Gap[i]) continue; var n = R[i].Sample(S[i]); var q = R[i].Sample(Math.Min(S[i] + 3, R[i].Length)); if (Math.Abs(V3.Dot(q.U - n.U, n.R)) / 3 < 0.03 || Math.Abs(n.Kv) < 1 / 120.0) continue;
                for (int j = Math.Max(0, i - 9); j <= Math.Min(N - 1, i + 9); j++) { double k = Math.Abs(j - i) / 9.0, w = 0.9 + 5 * k * k; Lo[j] = Math.Max(Lo[j], -w); Hi[j] = Math.Min(Hi[j], w); if (Lo[j] > Hi[j]) Lo[j] = Hi[j] = 0; X[j] = DM.Clamp(X[j], Lo[j], Hi[j]); }
            }
        }

        /// <summary>Elastic band: relaxes lateral offsets towards minimum curvature inside the road, coarse to fine.</summary>
        public void Smooth()
        {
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
        public void Speeds(double margin)
        {
            Curvature(); bool first = VG[0] == 0;
            for (int i = 0; i < N; i++)
            {
                var sp = Surf[(int)Sf[i]]; double kn = 0; { int a = Math.Max(0, i - 3), b = Math.Min(N - 1, i + 3); if (b > a + 1 && !Gap[a] && !Gap[b]) kn = V3.Dot(T[b] - T[a], U[i]) / Math.Max(1, D[b] - D[a]); }
                double kk = Math.Abs(K[i]) + 1e-6, m = margin * (CornerAt[i] >= 0 ? Corners[CornerAt[i]].Scale : 1), sg = Math.Sign(K[i]), bank = V3.Dot(new V3(0, -Tune.Gravity, 0), Rt[i]) * sg;
                double v = InvRadius(1.0 / kk * sp.Steer * m * 0.93), w = 90;
                for (int it = 0; it < 8; it++)
                {
                    double load = Tune.Gravity * U[i].y + v * v * kn + Math.Min(Tune.DownBase + Tune.DownSpeed * v * v, Tune.DownMax) + sp.Adhesion * 0.6, lf = DM.Clamp(Math.Sqrt(Math.Max(0.5, load) / Tune.Gravity) * 0.9, 0.25, 1.35);
                    double lat = Math.Max(3, (sp.Loose ? sp.SlideLat.Eval(v) * Math.Min(lf, 1.05) : sp.GripLat.Eval(v) * lf) * m + bank), vg = Math.Sqrt(lat / kk); if (vg < v) v = 0.5 * (v + vg);
                    double ls = Math.Max(3, sp.SlideLat.Eval(w) * m * 0.92 * Math.Min(lf, 1.08) + bank), vd = Math.Sqrt(ls / kk); w = 0.5 * (w + Math.Min(vd, 110));
                }
                VG[i] = Math.Max(v, 8); VD[i] = Math.Max(w, 8);
            }
            if (first) foreach (var c in Corners) c.Drift = VG[c.Apex] < 0.84 * VD[c.Apex] && VD[c.Apex] > 24 && VG[c.Apex] < 72;
            for (int i = 0; i < N; i++) V[i] = Gap[i] ? 300 : CornerAt[i] >= 0 && Corners[CornerAt[i]].Drift ? Math.Max(VD[i], VG[i]) : VG[i];
            for (int i = N - 2; i >= 0; i--)
            {
                // Brakes fade once the tyres are busy with cornering, and a slope helps or hurts.
                var sp = Surf[(int)Sf[i]]; double ds = D[i + 1] - D[i], use = DM.Clamp01(V[i + 1] * V[i + 1] * Math.Abs(K[i]) / (sp.Loose ? sp.SlideLat.Eval(V[i + 1]) : sp.GripLat.Eval(V[i + 1]) * 1.1)), b = sp.Brake * 0.85 * DM.Lerp(1, sp.Loose ? 0.4 : 0.6, DM.InvLerp(0.35, 0.95, use)) + Tune.Gravity * T[i].y + 1.5;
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
        public double Look = 0.17, LookSlide = 0.27, LookBase = 5.5, Kd = 0.12, SteerNoise = 0, Reaction = 0;
        readonly Line _l; int _i; int _kick; public double Skill = 1;
        public Driver(Line l) { _l = l; }
        public void Reset(int at = 0) { _i = at; _kick = 0; }
        public int Station => _i; public int Kick { get => _kick; set => _kick = value; }

        public VehicleInput Drive(in VehicleState s)
        {
            _i = _l.Nearest(s.P, _i); double v = s.Speed; var sp = _l.Surf[(int)_l.Sf[_i]];
            bool slide = s.Slide > 0.45 && v > 12; double ld = LookBase + v * (slide ? LookSlide : Look); int j = _i; while (j < _l.N - 1 && _l.D[j] - _l.D[_i] < ld) j++;
            V3 to = _l.P[j] - s.P, f = s.Q.Forward, u = s.Q.Up, vel = v > 6 ? s.V / v : f;
            V3 dir = slide ? vel : v > 6 ? V3.Lerp(f, vel, 0.35).Normalized : f;
            V3 flat = V3.Reject(to, u); double len = flat.Length; flat = flat.Normalized; dir = V3.Reject(dir, u).Normalized;
            double k = 2 * V3.Dot(V3.Cross(dir, flat), u) / Math.Max(4, len), steer;
            // corner coming up?
            int a = _i; while (a < _l.N - 1 && _l.D[a] - _l.D[_i] < v * 0.05) a++;
            int e = _i; int ci = -1; double lead = 0; for (; e < _l.N - 1 && _l.D[e] - _l.D[_i] < v * 0.35; e++) if (_l.CornerAt[e] >= 0 && _l.Corners[_l.CornerAt[e]].Drift) { ci = _l.CornerAt[e]; lead = (_l.D[e] - _l.D[_i]) / Math.Max(v, 5); break; }
            bool brake = false, gas = true; double target = _l.V[a];
            if (slide)
            {
                double cap = 1.2 * sp.SlideLat.Eval(v) * (sp.Loose ? 1 : 1.25), need = DM.Clamp(k * v * v, -cap, cap), vt = DM.Clamp(need / Math.Max(1, sp.SlideStiffness), -v * 0.95, v * 0.95), beta = DM.Asin(vt / v), maxB = sp.SlideAngle * DM.DEG * _l.Tune.DriftAngleScale.Eval(v); steer = beta / maxB;
                // damp towards the requested angle
                steer += (beta + s.Slip) * 0.25; if (v > target * 1.06 + 1) brake = true; else if (v > target * 1.03 + 0.5 && !sp.Loose) gas = false;
            }
            else
            {
                steer = k * _l.Tune.TurnRadius.Eval(v) / sp.Steer; steer -= Kd * (V3.Dot(s.W, u) - v * k) * 0.25;
                if (v > target * 1.02 + 0.3) { gas = false; if (v > target * 1.035 + 0.8) brake = true; }
            }
            if (_kick > 0) { _kick--; if (s.Slide < 0.6) { brake = true; gas = true; steer = Math.Sign(steer) * Math.Max(Math.Abs(steer), 0.62); } else _kick = 0; }
            else if (ci >= 0 && !slide && s.Ground > 0.8 && lead <= _l.Corners[ci].Lead && v > 18 && !sp.Loose)
            {
                var c = _l.Corners[ci]; int m = Math.Min(_l.N - 1, Math.Max(_i, Math.Min(c.Apex, _i + (int)(v * 0.22 / Line.Step))));
                if (v > _l.VG[m] * 1.03 && Math.Abs(_l.K[m]) > 1 / 140.0) { _kick = 14; steer = c.Sign * 0.7; brake = true; }
            }
            steer = DM.Clamp(steer, -1, 1); if (s.Airborne) { steer = 0; gas = true; brake = s.AirTicks > 6 && V3.Dot(s.W, s.W) > 0.05; }
            return new VehicleInput(steer, gas, brake);
        }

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
        sealed class Check { public RaceSim.Snapshot Race; public int Station, Kick, Tick; }
        sealed class Attempt { public bool Ok; public double Time = 1e9, Reach; public List<Check> Checks; public double[] At; }

        static Attempt Simulate(RaceSim race, Line line, Attempt from, int startCheck, double[] bound, double limit)
        {
            var d = new Driver(line); var r = new Attempt { Checks = new List<Check>(), At = new double[line.N] }; Array.Fill(r.At, 1e9);
            if (from != null && startCheck > 0) { for (int i = 0; i <= startCheck; i++) r.Checks.Add(from.Checks[i]); var c = from.Checks[startCheck]; race.Load(c.Race); d.Reset(c.Station); d.Kick = c.Kick; for (int i = 0; i <= c.Station; i++) r.At[i] = from.At[i]; }
            else { race.Restart(true); d.Reset(); }
            int last = d.Station, idle = 0;
            for (int i = 0; i < 16000; i++)
            {
                if (race.Tick % 60 == 0 && (r.Checks.Count == 0 || race.Tick > r.Checks[r.Checks.Count - 1].Tick)) r.Checks.Add(new Check { Race = race.Save(), Station = d.Station, Kick = d.Kick, Tick = race.Tick });
                race.Step(d.Drive(race.Car.S)); if (race.Phase == RacePhase.Finished) { r.Ok = true; r.Time = race.FinishTime; return r; }
                if (race.Respawns > 0 || race.Events.OutOfBounds) { r.Reach = d.Station; return r; }
                int st = d.Station; if (st > last) { for (int q = last + 1; q <= st; q++) r.At[q] = race.Tick * 0.01; last = st; idle = 0; if (bound != null && race.Tick * 0.01 > bound[st] + limit) { r.Reach = st; return r; } } else if (++idle > 250) { r.Reach = st; return r; }
            }
            return r;
        }

        /// <summary>Returns the improved line. Reports progress through log.</summary>
        public static Line Improve(TrackData t, Line start, double seconds, int seed, Action<string> log, bool drift = true, int threads = 4)
        {
            int th = Math.Max(1, Math.Min(threads, Environment.ProcessorCount)); var sims = Enumerable.Range(0, th).Select(_ => new RaceSim(t, new VehicleTuning(), SurfaceTable.Default())).ToArray();
var best = start.Clone(); best.Speeds(1); var cur = Simulate(sims[0], best, null, 0, null, 0);
            // First find any run that finishes: more careful everywhere, then slower only where it still goes wrong.
            if (!cur.Ok)
            {
                var tryScale = new[] { 0.92, 0.85, 0.78, 0.70, 0.62 }; var set = new (Line l, Attempt a)[tryScale.Length];
                Parallel.For(0, set.Length, new ParallelOptions { MaxDegreeOfParallelism = th }, i => { var l = start.Clone(); foreach (var c in l.Corners) c.Scale = tryScale[i]; l.Speeds(1); set[i] = (l, Simulate(new RaceSim(t, new VehicleTuning(), SurfaceTable.Default()), l, null, 0, null, 0)); });
                foreach (var q in set) if (q.a.Ok && (!cur.Ok || q.a.Time < cur.Time) || !cur.Ok && q.a.Reach > cur.Reach) { best = q.l; cur = q.a; }
            }
            var spare = cur.Ok ? null : Enumerable.Range(0, 4).Select(_ => new RaceSim(t, new VehicleTuning(), SurfaceTable.Default())).ToArray();
            for (int k = 0; k < 80 && !cur.Ok; k++)
            {
                var set = new (Line l, Attempt a)[4];
                Parallel.For(0, 4, new ParallelOptions { MaxDegreeOfParallelism = th }, i =>
                {
                    var g = new Random(seed * 7919 + k * 4 + i); var l = best.Clone(); int near = l.Corners.FindLastIndex(q => q.I0 <= cur.Reach + 4);
                    for (int back = 0; back < 3; back++) if (near - back >= 0) { var c = l.Corners[near - back]; if (g.NextDouble() < 0.75 - back * 0.2) c.Scale = DM.Clamp(c.Scale * (0.82 + 0.26 * g.NextDouble()), 0.35, 1.5); if (g.NextDouble() < 0.18) c.Drift = !c.Drift; }
                    int bi = Math.Max(0, (int)(cur.Reach / Line.Ctl) - g.Next(14)), span = 1 + g.Next(4); double amt = (g.NextDouble() * 2 - 1) * 4; for (int q = -span; q <= span; q++) if (bi + q >= 0 && bi + q < l.Bias.Length) l.Bias[bi + q] += amt * (1 - Math.Abs(q) / (span + 1.0)); l.Place();
                    l.Speeds(1); set[i] = (l, Simulate(spare[i], l, null, 0, null, 0));
                });
                foreach (var q in set) if (q.a.Ok || q.a.Reach > cur.Reach) { best = q.l; cur = q.a; if (cur.Ok) break; }
            }
            log?.Invoke($"start: {(cur.Ok ? cur.Time.ToString("0.000") : "does not finish, reached station " + cur.Reach + "/" + best.N)}"); if (!cur.Ok) return best;
            var sw = System.Diagnostics.Stopwatch.StartNew(); int tries = 0, wins = 0; var rngs = Enumerable.Range(0, th).Select(i => new Random(seed * 100 + i)).ToArray();
            while (sw.Elapsed.TotalSeconds < seconds)
            {
                var cand = new (Line l, Attempt a)[th]; double heat = Math.Max(0.12, 1 - sw.Elapsed.TotalSeconds / seconds);
                Parallel.For(0, th, w =>
                {
                    var g = rngs[w]; var l = best.Clone(); int lowest; double pick = g.NextDouble();
                    if (pick < 0.62 || l.Corners.Count == 0)
                    {
                        int c = g.Next(l.Bias.Length); int span = 1 + g.Next(4); double amt = (g.NextDouble() * 2 - 1) * 5 * heat; for (int q = -span; q <= span; q++) if (c + q >= 0 && c + q < l.Bias.Length) l.Bias[c + q] += amt * (1 - Math.Abs(q) / (span + 1.0)); l.Place(); lowest = Math.Max(0, (c - span - 1) * Line.Ctl);
                    }
                    else
                    {
                        var c = l.Corners[g.Next(l.Corners.Count)]; lowest = c.I0;
                        if (pick < 0.86) c.Scale = DM.Clamp(c.Scale * (1 + (g.NextDouble() * 2 - 1) * 0.16 * heat), 0.5, 1.8); else if (pick < 0.94) c.Lead = DM.Clamp(c.Lead + (g.NextDouble() * 2 - 1) * 0.12, 0, 0.34); else if (drift) c.Drift = !c.Drift;
                    }
                    l.Speeds(1);
                    // the change can affect braking well before it
                    int lo = Math.Max(0, lowest - 110), ck = 0; while (ck + 1 < cur.Checks.Count && cur.Checks[ck + 1].Station < lo) ck++;
                    cand[w] = (l, Simulate(sims[w], l, cur, ck, cur.At, 0.25));
                });
                foreach (var (l, a) in cand) { tries++; if (a.Ok && a.Time < cur.Time - 0.0005) { best = l; cur = a; wins++; break; } }
            }
            log?.Invoke($"best: {cur.Time:0.000} after {tries} tries, {wins} improvements"); return best;
        }
    }
}
