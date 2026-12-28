using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    public enum RacePhase : byte { Countdown, Running, Finished }

    /// <summary>Where a car is relative to the track's routes.</summary>
    public struct TrackPosition
    {
        public int Route, Leg;
        public double S;
        /// <summary>Reference distance along the main route.</summary>
        public double Distance;
        public double Lateral, Height;
        /// <summary>
        /// Distance from what can be driven on, slopes and walls beside the lane included (m). Large values mean the car has left the
        /// track. On open land everything within TrackTracker.Belt of the route belongs to it.
        /// </summary>
        public double Off;
        /// <summary>Here the route leads over open land.</summary>
        public bool Open;
    }

    /// <summary>
    /// Follows a car along the routes with a local search, falling back to a wider one when the car takes a cut the
    /// routes do not describe.
    /// </summary>
    public sealed class TrackTracker
    {
        private readonly TrackData _t;
        private TrackPosition _pos;
        private int _since;

        /// <summary>How far from the route one may roam where it leads over open land (m).</summary>
        public const double Belt = 60;
        /// <summary>The part of the route the car can be on: from the last checkpoint it took to a bit past the next one.</summary>
        public double From = -1e9, To = 1e9;

        public TrackTracker(TrackData t) { _t = t; Reset(); }
        public TrackPosition Position { get { return _pos; } }

        public void Reset() { _pos = default(TrackPosition); if (_t.Routes.Count > 0 && _t.Routes[0].Legs.Count > 0) _pos.S = _t.Routes[0].Legs[0].S0; _since = 0; }

        /// <summary>The car is put down at a gate.</summary>
        public void Place(Gate g)
        {
            for (int ri = 0; ri < _t.Routes.Count; ri++) for (int li = 0; li < _t.Routes[ri].Legs.Count; li++) { var leg = _t.Routes[ri].Legs[li]; if (leg.Road != g.Road || g.S < leg.S0 - 0.01 || g.S > leg.S1 + 0.01) continue; _pos = default(TrackPosition); _pos.Route = ri; _pos.Leg = li; _pos.S = g.S; _pos.Distance = g.Progress; _since = 0; return; }
        }

        private static double Eval(Road r, int i, in V3 p, out double s, out double lat, out double h)
        {
            var a = r.Nodes[i]; var b = r.Nodes[i + 1];
            V3 d = b.P - a.P; double l2 = d.LengthSq;
            double t = l2 < 1e-9 ? 0 : DM.Clamp01(V3.Dot(p - a.P, d) / l2);
            V3 q = a.P + d * t; V3 off = p - q;
            s = a.S + (b.S - a.S) * t;
            V3 rr = V3.Lerp(a.R, b.R, t), uu = V3.Lerp(a.U, b.U, t);
            lat = V3.Dot(off, rr); h = V3.Dot(off, uu);
            double w = DM.Lerp(Math.Max(a.WL, a.WR), Math.Max(b.WL, b.WR), t);
            // Being above or beside the surface costs more than being anywhere on it.
            double side = Math.Max(0, Math.Abs(lat) - w);
            double vert = a.Open ? Math.Max(0, Math.Abs(h) - 3) * 0.5 : h < -1.5 ? -h * 3 : Math.Max(0, h - 1.0);
            double along = Math.Abs(V3.Dot(off, V3.Lerp(a.T, b.T, t)));
            return side + vert * 0.6 + along * (a.Open ? 1.2 : 2);
        }

        public void Update(in V3 p)
        {
            double best = 1e18; TrackPosition bp = _pos;
            _since++;
            // Local window on every route leg that contains the current road.
            for (int ri = 0; ri < _t.Routes.Count; ri++)
            {
                var route = _t.Routes[ri];
                for (int li = 0; li < route.Legs.Count; li++)
                {
                    var leg = route.Legs[li];
                    bool same = leg.Road == _t.Routes[_pos.Route].Legs[_pos.Leg].Road;
                    bool near = Math.Abs(leg.D0 - _pos.Distance) < 60 || Math.Abs(leg.D1 - _pos.Distance) < 60;
                    if (!same && !near) continue;
                    double c = same ? _pos.S : (Math.Abs(leg.D0 - _pos.Distance) < Math.Abs(leg.D1 - _pos.Distance) ? leg.S0 : leg.S1);
                    Search(ri, li, leg, Math.Max(leg.S0, c - 25), Math.Min(leg.S1, c + 45), p, ref best, ref bp);
                }
            }
            best = Beside(bp, best);
            if (best > 14 && _since >= 20)
            {
                _since = 0;
                for (int ri = 0; ri < _t.Routes.Count; ri++)
                    for (int li = 0; li < _t.Routes[ri].Legs.Count; li++)
                        Search(ri, li, _t.Routes[ri].Legs[li], _t.Routes[ri].Legs[li].S0, _t.Routes[ri].Legs[li].S1, p, ref best, ref bp);
            }
            bp.Open = _open; bp.Off = _open ? Math.Max(0, best - Belt) : best;
            _pos = bp;
        }

        /// <summary>
        /// Eval measures from the flat lane, which is all it takes to find the place along the road. Whoever rides a tall wall is
        /// far from the lane and still on the road, so the slope beside it counts as well.
        /// </summary>
        private double Beside(in TrackPosition at, double off)
        {
            if (off < 1.5) return off;
            var road = _t.Routes[at.Route].Legs[at.Leg].Road; var sp = road.SpanAt(at.S, out bool gap); if (gap || sp == null) return off;
            var n = road.Sample(at.S); bool right = at.Lateral > 0; var e = right ? sp.Right : sp.Left; double w = right ? n.WR : n.WL, q = right ? n.QR : n.QL, len = e.Slope * (right ? n.KR : n.KL), x0 = Math.Abs(at.Lateral) - w;
            if (e.Kind != EdgeKind.Quarter || q <= 0.01 || x0 <= 0) return off;
            double y0 = at.Height - road.HeightAt(n, right ? w : -w), near = 1e18;
            for (int i = 0; i <= 12; i++) { e.OnSlope(len * i / 12, q, out double x, out double y, out _, out _); near = Math.Min(near, DM.Sq(x0 - x) + DM.Sq(y0 - y)); }
            return Math.Min(off, Math.Max(0, Math.Sqrt(near) - 1.0));
        }

        private bool _open;

        private void Search(int ri, int li, RouteLeg leg, double s0, double s1, in V3 p, ref double best, ref TrackPosition bp)
        {
            // Never beyond the stretch between two checkpoints: where the route comes back close to itself, the car has not moved on.
            double per = (leg.S1 - leg.S0) / Math.Max(1e-6, leg.D1 - leg.D0); s0 = Math.Max(s0, leg.S0 + (From - leg.D0) * per); s1 = Math.Min(s1, leg.S0 + (To - leg.D0) * per);
            if (s1 <= s0) return;
            int i0 = leg.Road.NodeIndex(s0), i1 = Math.Min(leg.Road.NodeIndex(s1) + 1, leg.Road.Nodes.Count - 2);
            for (int i = i0; i <= i1; i++)
            {
                double c = Eval(leg.Road, i, p, out double s, out double lat, out double h);
                if (c < best - 1e-9)
                {
                    best = c; _open = leg.Road.Nodes[i].Open;
                    double k = (s - leg.S0) / Math.Max(1e-6, leg.S1 - leg.S0);
                    bp = new TrackPosition { Route = ri, Leg = li, S = s, Lateral = lat, Height = h, Distance = leg.D0 + (leg.D1 - leg.D0) * k };
                }
            }
        }
    }

    /// <summary>What happened to the race during the last tick.</summary>
    public sealed class RaceEvents
    {
        public bool Go, Checkpoint, Finished, Respawned, OutOfBounds, Released;
        /// <summary>A gate was crossed although an earlier checkpoint is still missing. It does not count.</summary>
        public bool Missed;
        public int CheckpointIndex;
        public double SplitTime;
        public void Clear() { Go = Checkpoint = Finished = Respawned = OutOfBounds = Released = Missed = false; }
    }

    /// <summary>
    /// Time trial rules on top of the vehicle simulation. All state lives in plain fields, so a restart is a handful of
    /// assignments and takes effect on the next tick.
    /// </summary>
    public sealed class RaceSim
    {
        /// <summary>Ticks the car is held at a checkpoint after a respawn. The clock keeps running.</summary>
        public const int RespawnHold = 70;
        /// <summary>Ticks between noticing that a car is lost and bringing it back.</summary>
        private const int LostHold = 40;
        /// <summary>A car this far off the road (see TrackPosition.Off) is not coming back.</summary>
        private const double LostOff = 18;
        /// <summary>So far (m) beside the posts of an open gate a car still takes it. A near miss would only annoy.</summary>
        public const double Give = 8;
        /// <summary>Ticks a car that is down (see Down) gets to come free.</summary>
        public const int DownTicks = 110;

        public readonly TrackData Track;
        public readonly VehicleSim Car;
        public readonly RaceEvents Events = new RaceEvents();
        public readonly TrackTracker Tracker;
        public readonly int CountdownTicks;

        public RacePhase Phase;
        /// <summary>Ticks since GO; negative during the countdown.</summary>
        public int Tick;
        public double FinishTime;
        public int CheckpointsHit;
        public readonly bool[] Hit;
        /// <summary>Race time at each checkpoint in the order they were taken.</summary>
        public readonly double[] Splits;
        public int Respawns;
        public int Hold;
        /// <summary>Ticks on open ground after which a car counts as lost. Enough to come back from a slip over the verge, not enough for a cut.</summary>
        private const int WildTicks = 80;
        /// <summary>Ticks in deep water.</summary>
        private const int DeepTicks = 30;
        /// <summary>Ticks that a car stands without an engine. It cannot drive on by itself.</summary>
        private const int DeadTicks = 60;
        private int _lost, _wild, _down, _deep, _dead;
        private bool _past;
        /// <summary>How far past the next checkpoint the tracker follows a car (m), and after how many metres the driver is told.</summary>
        private const double Beyond = 90, Tell = 25;

        private VehicleState _cpState;
        private Pose _cpPose;
        private double _cpLaunch;
        private bool _hasCp;
        // Respawns at the current checkpoint so far.
        private int _tries;
        private VehicleState _startState;

        public RaceSim(TrackData track, VehicleTuning tuning, SurfaceParams[] surfaces, int countdownTicks = 150)
        {
            Track = track; CountdownTicks = countdownTicks;
            Car = new VehicleSim(track.NewWorld(), tuning, surfaces);
            Tracker = new TrackTracker(track);
            Hit = new bool[Math.Max(1, track.CheckpointCount)];
            Splits = new double[Math.Max(1, track.CheckpointCount)];
            // Settle on the suspension once so every attempt starts from the same rested state.
            Car.Reset(new Pose(track.Start.p + track.Start.q.Up * tuning.RideHeight, track.Start.q), 0);
            for (int i = 0; i < 120; i++) Car.Step(new VehicleInput(0, false, true));
            _startState = Car.S;
            _startState.V = V3.Zero; _startState.W = V3.Zero; _startState.Tick = 0; _startState.Rpm = 0.2;
            Restart();
        }

        public double Time { get { return Phase == RacePhase.Finished ? FinishTime : Math.Max(0, Tick * VehicleSim.Dt); } }
        public bool CanRespawn { get { return Phase == RacePhase.Running; } }

        public void Restart(bool skipCountdown = false)
        {
            Car.S = _startState;
            Phase = RacePhase.Countdown; Tick = skipCountdown ? 0 : -CountdownTicks;
            if (skipCountdown) Phase = RacePhase.Running;
            FinishTime = 0; CheckpointsHit = 0; Respawns = 0; Hold = 0; _lost = 0; _wild = 0; _down = 0; _deep = 0; _dead = 0; _hasCp = false; _tries = 0;
            Array.Clear(Hit, 0, Hit.Length); Array.Clear(Splits, 0, Splits.Length);
            Tracker.Reset(); Window();
            Events.Clear(); Car.Events.Clear();
        }

        /// <summary>For tests and practice: as if the car had just come through a checkpoint, straight and in the middle, with this speed.</summary>
        public void StartAt(Gate gate, double kmh)
        {
            Restart(true); for (int i = 0; i < Track.Gates.Count; i++) { var g = Track.Gates[i]; if (g.Kind == GateKind.Checkpoint && g.Progress <= gate.Progress + 1 && !Hit[g.Group]) { Hit[g.Group] = true; CheckpointsHit++; } }
            VehicleState s = _startState; s.P = gate.Pose.p + gate.Pose.q.Up * Car.T.RideHeight; s.Q = gate.Pose.q; s.GroundN = gate.Pose.q.Up; s.V = gate.Pose.q.Forward * (kmh / 3.6); s.EngineCut = Silent(gate) ? 60 : 0; Car.S = s; Tracker.Place(gate); Window();
        }

        /// <summary>Has the engine been switched off on the way to this gate?</summary>
        private bool Silent(Gate gate)
        {
            foreach (var route in Track.Routes)
            {
                bool off = false;
                foreach (var leg in route.Legs)
                {
                    bool here = leg.Road == gate.Road && gate.S >= leg.S0 - 0.5 && gate.S <= leg.S1 + 0.5; double last = -1e9; bool any = false, cut = false;
                    foreach (var p in Track.Pads) if ((p.Kind == PadKind.Coast || p.Kind == PadKind.Reset) && p.Road == leg.Road && p.S >= leg.S0 && p.S <= (here ? gate.S : leg.S1) && p.S > last) { last = p.S; any = true; cut = p.Kind == PadKind.Coast; }
                    if (any) off = cut; if (here) return off;
                }
            }
            return false;
        }

        /// <summary>After the line the car looks after itself: it follows the road and stops within some 60 m.</summary>
        public VehicleInput PullUp()
        {
            var at = Tracker.Position; ref VehicleState c = ref Car.S; var legs = Track.Routes[Math.Min(at.Route, Track.Routes.Count - 1)].Legs; var road = legs[Math.Min(at.Leg, legs.Count - 1)].Road;
            var n = road.Sample(Math.Min(road.Length, at.S + 9 + c.Speed * 0.4)); V3 to = c.Q.InverseRotate(n.P - c.P); double want = to.z > 0.5 ? DM.Clamp(DM.Atan2(to.x, to.z) * 2.4, -1, 1) : 0;
            bool bend = Math.Abs(want) > 0.5 && c.Speed > 30; return new VehicleInput(bend ? want : DM.Clamp(want, -0.2, 0.2), false, !bend);
        }

        /// <summary>
        /// Back to the last checkpoint. The first time the car is handed back exactly as it came through. If that was a wild
        /// or slow pass, did not work out, or the player asks for it, the car gets a clean start instead: straight, in the middle
        /// of the road and rolling with the speed the next section needs. Without a checkpoint this is a restart.
        /// </summary>
        public void Respawn(bool clean)
        {
            if (Phase != RacePhase.Running) return;
            if (!_hasCp) { Restart(); return; }
            int tick = Car.S.Tick;
            if (clean || _tries > 0 || _cpState.Kmh < _cpLaunch || !Tidy(_cpState, _cpPose))
            {
                VehicleState s = _startState;
                s.P = _cpPose.p + _cpPose.q.Up * Car.T.RideHeight; s.Q = _cpPose.q; s.GroundN = _cpPose.q.Up;
                s.V = _cpPose.q.Forward * (_cpLaunch / 3.6); s.EngineCut = _cpState.EngineCut;
                Car.S = s;
            }
            else Car.S = _cpState;
            Car.S.Tick = tick;
            Hold = RespawnHold; Respawns++; _tries++; _lost = 0; _wild = 0; _down = 0; _deep = 0; _dead = 0; _past = false;
            Events.Respawned = true;
        }

        /// <summary>Tells the tracker which stretch of the route the car can be on.</summary>
        private void Window()
        {
            double from = -1e9, to = 1e9;
            for (int i = 0; i < Track.Gates.Count; i++) { var g = Track.Gates[i]; if (g.Kind != GateKind.Checkpoint) continue; if (Hit[g.Group]) from = Math.Max(from, g.Progress - 30); else to = Math.Min(to, g.Progress + Beyond); }
            Tracker.From = from; Tracker.To = to; _past = false;
        }

        /// <summary>Was the car on its wheels, heading down the road and not sliding across it?</summary>
        private static bool Tidy(in VehicleState s, in Pose gate)
        {
            return s.Ground > 0.5 && V3.Dot(s.Q.Up, gate.q.Up) > 0.9 && V3.Dot(s.Q.Forward, gate.q.Forward) > 0.87 && s.Speed > 8 && V3.Dot(s.V, gate.q.Forward) > 0.94 * s.Speed && V3.Dot(s.V, s.Q.Forward) > 0.88 * s.Speed;
        }

        /// <summary>
        /// Out of the driver's hands: on its roof, on its side, or with its belly on the edge of the road and the wheels of one side
        /// hanging over it. Such a car would slide on for ten seconds before it stands.
        /// </summary>
        public static bool Down(VehicleSim car)
        {
            ref VehicleState c = ref car.S; if (c.Speed < 9 && c.Ground <= 0 || c.Speed < 2.5 && c.Ground < 0.3) return true;
            return car.Touching && (c.Ground < 0.45 || !c.W0.Contact && !c.W2.Contact || !c.W1.Contact && !c.W3.Contact);
        }

        /// <summary>Nobody should have to wait for a long fall to end or push a car off its roof.</summary>
        private bool Lost()
        {
            ref VehicleState c = ref Car.S;
            return c.P.y < Track.KillY || Tracker.Position.Off > LostOff || _down > DownTicks || _wild > WildTicks || _deep > DeepTicks || _dead > DeadTicks;
        }

        /// <summary>Rolling over the open ground beside or below the track.</summary>
        public static bool OnLand(in VehicleState s) { return On(s, Surf.Wild) >= 3; }

        /// <summary>How many wheels stand on a surface.</summary>
        public static int On(in VehicleState s, Surf f)
        {
            int n = 0; if (s.W0.Contact && s.W0.Surface == f) n++; if (s.W1.Contact && s.W1.Surface == f) n++; if (s.W2.Contact && s.W2.Surface == f) n++; if (s.W3.Contact && s.W3.Surface == f) n++; return n;
        }

        public void Step(in VehicleInput input)
        {
            Events.Clear();
            Tick++;
            if (Phase == RacePhase.Countdown)
            {
                Car.Events.Clear();
                // Engine revs while waiting so the launch does not sound dead.
                Car.S.Rpm += ((input.Gas ? 0.62 : 0.2) - Car.S.Rpm) * 0.08;
                Car.S.Steer = DM.MoveTowards(Car.S.Steer, input.SteerF, 0.09);
                if (Tick >= 0) { Phase = RacePhase.Running; Tick = 0; Events.Go = true; Car.S.Steer = 0; }
                return;
            }
            if (Hold > 0)
            {
                Hold--; Car.Events.Clear();
                if (Hold == 0) Events.Released = true;
                return;
            }

            V3 before = Car.S.P;
            ApplyVolumes();
            if (Phase == RacePhase.Finished) { Car.Step(PullUp()); if (Car.S.Ground > 0) Car.S.V *= 1 - 0.9 * VehicleSim.Dt; } else Car.Step(input);
            Tracker.Update(Car.S.P);
            if (Phase == RacePhase.Finished) return;
            CheckGates(before, Car.S.P);

            if (Phase != RacePhase.Running) return;
            // On open land one can drive past a checkpoint. That is said at once, not only at the next one.
            if (!_past && Tracker.Position.Open && Tracker.Position.Distance > Tracker.To - Beyond + Tell) { _past = true; Events.Missed = true; }
            if (Car.S.Ground > 0) _wild = OnLand(Car.S) ? _wild + 1 : 0;
            _down = Down(Car) ? _down + 1 : Math.Max(0, _down - 3);
            _deep = On(Car.S, Surf.Deep) >= 2 ? _deep + 1 : Math.Max(0, _deep - 2);
            _dead = Car.S.EngineCut > 0 && Car.S.Speed < 2.5 ? _dead + 1 : 0;
            if (!Lost()) { _lost = 0; return; }
            if (_lost++ == 0) Events.OutOfBounds = true;
            if (_lost >= LostHold) Respawn(false);
        }

        private void ApplyVolumes()
        {
            V3 p = Car.S.P;
            for (int i = 0; i < Track.Pads.Count; i++)
            {
                var pad = Track.Pads[i];
                V3 l = pad.Pose.InverseTransformPoint(p);
                if (Math.Abs(l.z) > pad.HalfLength + 0.8 || (pad.Gate ? Math.Abs(l.x) > pad.Wide || l.y < -2 || l.y > pad.Top : Math.Abs(l.x) > pad.HalfWidth + 0.7 || l.y < -0.6 || l.y > 1.7)) continue;
                switch (pad.Kind)
                {
                    case PadKind.Boost: Car.Boost(false); break;
                    case PadKind.Super: Car.Boost(true); break;
                    case PadKind.Coast: Car.S.EngineCut = 60; break;
                    case PadKind.Reset: Car.S.EngineCut = 0; break;
                }
            }
            for (int i = 0; i < Track.Winds.Count; i++)
            {
                var w = Track.Winds[i];
                V3 l = w.Pose.InverseTransformPoint(p);
                double ax = Math.Abs(l.x) / w.Half.x, ay = Math.Abs(l.y) / w.Half.y, az = Math.Abs(l.z) / w.Half.z;
                double m = Math.Max(ax, Math.Max(ay, az));
                if (m < 1) Car.S.V += w.Accel * (VehicleSim.Dt * DM.Clamp01((1 - m) * 4));
            }
        }

        private void CheckGates(in V3 a, in V3 b)
        {
            for (int i = 0; i < Track.Gates.Count; i++)
            {
                var g = Track.Gates[i];
                if (g.Kind == GateKind.Start) continue;
                if (g.Kind == GateKind.Checkpoint && Hit[g.Group]) continue;
                V3 la = g.Pose.InverseTransformPoint(a), lb = g.Pose.InverseTransformPoint(b);
                if (!(la.z < 0 && lb.z >= 0)) continue;
                double f = la.z / (la.z - lb.z);
                double x = la.x + (lb.x - la.x) * f, y = la.y + (lb.y - la.y) * f;
                // Open gates stand on the land, which may rise and fall between their posts. The one that is due also counts for a car that just misses the post.
                double give = g.Left > 0 && !Skipped(g) ? Give : 1;
                if (g.Left > 0 ? x < -g.Left - give || x > g.Right + give || Math.Abs(y) > g.Top + 6 : Math.Abs(x) > g.Wide || y < -2.5 || y > g.Top) continue;
                double t = (Tick - 1 + f) * VehicleSim.Dt;
                // Checkpoints count in order, so recovering always leads back to a place before the one that is missing.
                if (Skipped(g)) { Events.Missed = true; continue; }
                if (g.Kind == GateKind.Finish && CheckpointsHit < Track.CheckpointCount) continue;
                if (g.Kind == GateKind.Checkpoint)
                {
                    Hit[g.Group] = true; Splits[CheckpointsHit] = t; CheckpointsHit++; Window();
                    _cpState = Car.S; _cpPose = g.Pose; _cpLaunch = g.Launch; _hasCp = true; _tries = 0;
                    Events.Checkpoint = true; Events.CheckpointIndex = CheckpointsHit - 1; Events.SplitTime = t;
                }
                else
                {
                    FinishTime = t; Phase = RacePhase.Finished; Events.Finished = true; Events.SplitTime = t;
                    return;
                }
            }
        }

        /// <summary>Is there a checkpoint before this gate that has not been taken?</summary>
        private bool Skipped(Gate gate)
        {
            for (int i = 0; i < Track.Gates.Count; i++)
            {
                var g = Track.Gates[i];
                if (g.Kind == GateKind.Checkpoint && g.Group != gate.Group && !Hit[g.Group] && g.Progress < gate.Progress - 5) return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- snapshots (used by the line optimiser)

        public sealed class Snapshot
        {
            public VehicleState Car, CpState; public Pose CpPose; public double CpLaunch; public bool HasCp;
            public RacePhase Phase; public int Tick, CheckpointsHit, Respawns, Hold, Lost, Wild, Down, Deep, Tries; public double Finish;
            public bool[] Hit; public double[] Splits;
        }

        public Snapshot Save()
        {
            return new Snapshot
            {
                Car = Car.S, CpState = _cpState, CpPose = _cpPose, CpLaunch = _cpLaunch, HasCp = _hasCp, Phase = Phase, Tick = Tick, CheckpointsHit = CheckpointsHit,
                Respawns = Respawns, Hold = Hold, Lost = _lost, Wild = _wild, Down = _down, Deep = _deep, Tries = _tries, Finish = FinishTime, Hit = (bool[])Hit.Clone(), Splits = (double[])Splits.Clone()
            };
        }

        public void Load(Snapshot s)
        {
            Car.S = s.Car; _cpState = s.CpState; _cpPose = s.CpPose; _cpLaunch = s.CpLaunch; _hasCp = s.HasCp; Phase = s.Phase; Tick = s.Tick; CheckpointsHit = s.CheckpointsHit;
            Respawns = s.Respawns; Hold = s.Hold; _lost = s.Lost; _wild = s.Wild; _down = s.Down; _deep = s.Deep; _tries = s.Tries; FinishTime = s.Finish;
            Array.Copy(s.Hit, Hit, Hit.Length); Array.Copy(s.Splits, Splits, Splits.Length); Window();
        }
    }
}
