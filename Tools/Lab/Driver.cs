using System;
using System.Collections.Generic;
using Overcrest.Core;

namespace Overcrest.Lab
{
    /// <summary>A drivable line along one route: stations every couple of metres with lateral offsets and target speeds.</summary>
    public sealed class Line
    {
        public const double Step = 2.0;
        public Route Route;
        public Road[] R; public double[] S, D, X, Lo, Hi, V, K;
        public V3[] P, T, U, Rt; public bool[] Gap; public Surf[] Sf;
        public int N;
        public VehicleTuning Tune; public SurfaceParams[] Surf;

        public static Line Create(TrackData t, Route route, double margin = 1.5)
        {
            var l = new Line { Route = route, Tune = new VehicleTuning(), Surf = SurfaceTable.Default() };
            var rr = new List<Road>(); var ss = new List<double>(); var gp = new List<bool>(); var lo = new List<double>(); var hi = new List<double>(); var sf = new List<Surf>();
            foreach (var leg in route.Legs)
            {
                int n = Math.Max(1, (int)Math.Round((leg.S1 - leg.S0) / Step));
                for (int i = 0; i < n; i++)
                {
                    double s = leg.S0 + (leg.S1 - leg.S0) * i / n;
                    var node = leg.Road.Sample(s); var sp = leg.Road.SpanAt(s, out bool gap);
                    rr.Add(leg.Road); ss.Add(s); gp.Add(gap);
                    lo.Add(-Math.Max(0.2, node.WL - margin)); hi.Add(Math.Max(0.2, node.WR - margin));
                    double tot = 0, acc = 0, mid = 0.5; foreach (var la in sp.Lanes) tot += la.Share;
                    Surf f = sp.Lanes[0].Surface; foreach (var la in sp.Lanes) { if (mid * tot >= acc) f = la.Surface; acc += la.Share; }
                    sf.Add(f);
                }
            }
            l.N = rr.Count; l.R = rr.ToArray(); l.S = ss.ToArray(); l.Gap = gp.ToArray(); l.Lo = lo.ToArray(); l.Hi = hi.ToArray(); l.Sf = sf.ToArray();
            l.X = new double[l.N]; l.P = new V3[l.N]; l.T = new V3[l.N]; l.U = new V3[l.N]; l.Rt = new V3[l.N]; l.V = new double[l.N]; l.K = new double[l.N]; l.D = new double[l.N];
            l.Place(); l.Smooth(); return l;
        }

        public Line Clone()
        {
            var l = (Line)MemberwiseClone();
            l.X = (double[])X.Clone(); l.P = (V3[])P.Clone(); l.T = (V3[])T.Clone(); l.U = (V3[])U.Clone(); l.Rt = (V3[])Rt.Clone(); l.V = (double[])V.Clone(); l.K = (double[])K.Clone(); l.D = (double[])D.Clone();
            return l;
        }

        public void Place()
        {
            for (int i = 0; i < N; i++) { var p = R[i].At(S[i], X[i]); P[i] = p.p; U[i] = p.q.Up; Rt[i] = p.q.Right; }
            for (int i = 0; i < N; i++)
            {
                int a = Math.Max(0, i - 1), b = Math.Min(N - 1, i + 1);
                T[i] = (P[b] - P[a]).Normalized;
            }
            D[0] = 0; for (int i = 1; i < N; i++) D[i] = D[i - 1] + (P[i] - P[i - 1]).Length;
        }

        /// <summary>Elastic band: relaxes lateral offsets towards minimum curvature inside the road, coarse to fine.</summary>
        public void Smooth()
        {
            foreach (int step in new[] { 24, 12, 6, 3, 1 })
            {
                int iters = step >= 6 ? 400 : 200;
                for (int it = 0; it < iters; it++)
                {
                    for (int i = step; i < N - step; i++)
                    {
                        // move X[i] so that P[i] approaches the chord midpoint of its neighbours
                        V3 mid = (P[i - step] + P[i + step]) * 0.5;
                        double dx = V3.Dot(mid - P[i], Rt[i]);
                        // second difference of the bend itself keeps the spacing honest
                        double w = 0.5;
                        double nx = DM.Clamp(X[i] + dx * w, Lo[i], Hi[i]);
                        if (nx != X[i]) { P[i] += Rt[i] * (nx - X[i]); X[i] = nx; }
                    }
                }
                Place();
            }
        }

        double InvRadius(double r)
        {
            double lo = 2, hi = 280;
            for (int i = 0; i < 40; i++) { double m = (lo + hi) * 0.5; if (Tune.TurnRadius.Eval(m) < r) lo = m; else hi = m; }
            return lo;
        }

        /// <summary>Speed limits from steering radius and lateral grip, then braking distances back from each corner.</summary>
        public void Speeds(double margin, double brakeMargin = 0.85, double[] scale = null)
        {
            var k = new double[N];
            for (int i = 0; i < N; i++)
            {
                int w = 4, a = Math.Max(0, i - w), b = Math.Min(N - 1, i + w);
                V3 d = (P[b] - P[i]).Normalized - (P[i] - P[a]).Normalized;
                double ds = Math.Max(1, (D[b] - D[a]) * 0.5);
                k[i] = (i == 0 || i == N - 1) ? 0 : V3.Dot(d, Rt[i]) / ds;
            }
            for (int i = 0; i < N; i++)
            {
                double s = 0, c = 0; for (int j = -3; j <= 3; j++) if (i + j >= 0 && i + j < N) { s += k[i + j]; c++; }
                K[i] = s / c;
                var sp = Surf[(int)Sf[i]];
                double kk = Math.Abs(K[i]) + 1e-6, m = margin * (scale == null ? 1 : scale[i]);
                double v = InvRadius(1.0 / kk * sp.Steer * m * 0.93);
                double gl = -Tune.Gravity * Rt[i].y * Math.Sign(K[i]) * -1; // lateral help from bank
                gl = V3.Dot(new V3(0, -Tune.Gravity, 0), Rt[i]) * Math.Sign(K[i]);
                for (int it = 0; it < 6; it++)
                {
                    double lat = Math.Max(3, (sp.Loose ? Math.Max(sp.GripLat.Eval(v), sp.SlideLat.Eval(v)) : sp.GripLat.Eval(v)) * m + gl);
                    double vg = Math.Sqrt(lat / kk);
                    if (vg < v) v = 0.5 * (v + vg);
                }
                V[i] = Gap[i] ? 300 : Math.Max(v, 8);
            }
            for (int i = N - 2; i >= 0; i--)
            {
                double ds = D[i + 1] - D[i];
                double b = Gap[i] ? 0 : Surf[(int)Sf[i]].Brake * brakeMargin + 2;
                V[i] = Math.Min(V[i], Math.Sqrt(V[i + 1] * V[i + 1] + 2 * b * ds));
            }
        }

        public int Nearest(in V3 p, int from, int back = 4, int fwd = 40)
        {
            int best = from; double bd = 1e18;
            for (int i = Math.Max(0, from - back); i <= Math.Min(N - 1, from + fwd); i++) { double d = (P[i] - p).LengthSq; if (d < bd) { bd = d; best = i; } }
            return best;
        }
    }

    public sealed class RunResult
    {
        public bool Finished; public double Time; public double Dist; public int WallTicks; public double TopSpeed;
        public List<VehicleInput> Inputs = new List<VehicleInput>(); public double[] Splits; public string Why = "";
        public List<VehicleState> Trace; public double MaxOff;
    }

    public sealed class Driver
    {
        public double Look = 0.17, LookBase = 5.5, Kd = 0.12, Coast = 0.6;
        public bool AirBrake = false;
        readonly Line _l; int _i;
        double _prev;
        public Driver(Line l) { _l = l; }
        public void Reset() { _i = 0; _prev = 0; }
        public int Station => _i;

        public VehicleInput Drive(in VehicleState s)
        {
            _i = _l.Nearest(s.P, _i);
            double v = s.Speed;
            double ld = LookBase + v * Look;
            int j = _i; while (j < _l.N - 1 && _l.D[j] - _l.D[_i] < ld) j++;
            V3 to = _l.P[j] - s.P;
            V3 f = s.Q.Forward, u = s.Q.Up;
            V3 dir = v > 6 ? V3.Lerp(f, s.V / v, 0.35).Normalized : f;
            V3 flat = V3.Reject(to, u); double len = flat.Length; flat = flat.Normalized;
            double side = V3.Dot(V3.Cross(dir, flat), u);
            double k = 2 * side / Math.Max(4, len);
            var sp = _l.Surf[(int)_l.Sf[_i]];
            double steer = k * _l.Tune.TurnRadius.Eval(v) / sp.Steer;
            double yaw = V3.Dot(s.W, u);
            steer -= Kd * (yaw - v * k) * 0.25;
            steer = DM.Clamp(steer, -1, 1);
            if (s.Airborne) steer = 0;
            int a = _i; while (a < _l.N - 1 && _l.D[a] - _l.D[_i] < v * 0.05) a++;
            double target = _l.V[a];
            bool brake = false, gas = true;
            if (v > target * 1.02 + 0.3) { gas = false; if (v > target * 1.035 + 0.8) brake = true; }
            if (s.Airborne) { gas = true; brake = AirBrake && s.AirTicks > 5; }
            _prev = steer;
            return new VehicleInput(steer, gas, brake);
        }

        public static RunResult Run(RaceSim race, Line line, Driver d, double maxTime = 150, bool trace = false)
        {
            race.Restart(true); d.Reset();
            var r = new RunResult(); if (trace) r.Trace = new List<VehicleState>();
            double bestD = 0; int stuck = 0;
            int n = (int)(maxTime * 100);
            for (int i = 0; i < n; i++)
            {
                var inp = d.Drive(race.Car.S);
                r.Inputs.Add(inp); race.Step(inp);
                if (trace) r.Trace.Add(race.Car.S);
                if (race.Car.S.WallTicks > 0) r.WallTicks++;
                r.TopSpeed = Math.Max(r.TopSpeed, race.Car.S.Kmh);
                if (race.Phase == RacePhase.Finished) { r.Finished = true; r.Time = race.FinishTime; break; }
                if (race.Respawns > 0) { r.Why = "fell at " + bestD.ToString("0") + "m"; break; }
                double dd = race.Tracker.Position.Distance;
                r.MaxOff = Math.Max(r.MaxOff, race.Tracker.Position.Off);
                if (dd > bestD + 0.5) { bestD = dd; stuck = 0; } else if (++stuck > 350) { r.Why = "stuck at " + bestD.ToString("0") + "m"; break; }
            }
            if (!r.Finished && r.Why == "") r.Why = "timeout at " + bestD.ToString("0") + "m cps " + race.CheckpointsHit + "/" + race.Track.CheckpointCount;
            r.Dist = bestD; r.Splits = (double[])race.Splits.Clone();
            return r;
        }
    }
}
