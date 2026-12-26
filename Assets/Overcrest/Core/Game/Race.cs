using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    /// <summary>A track that has been built and is ready to be shown and raced.</summary>
    public sealed class LoadedTrack
    {
        public TrackInfo Info; public Theme Theme; public TrackData Data; public RaceSim Sim; public CollisionWorld World;
        /// <summary>What there is to see, ready for the graphics card. The engine layer lets go of it after copying.</summary>
        public List<PackedMesh> Meshes; public List<MovingMesh> Moving = new List<MovingMesh>();
        /// <summary>True if the vertices carry baked light.</summary>
        public bool Baked;
        /// <summary>Crest, gold, silver, bronze and apex run, as far as they exist.</summary>
        public List<Ghost> Medals = new List<Ghost>();
        public double Crest { get { return Medals.Count > 0 ? Medals[0].Time : 0; } }
        public Ghost Apex { get { foreach (var g in Medals) if (g.Name == Medal.Apex) return g; return Medals.Count > 0 ? Medals[0] : null; } }

        /// <summary>The slow part of loading. Safe to run on any thread.</summary>
        public static LoadedTrack Build(TrackInfo info, byte[] medals)
        {
            var th = Theme.Get(info.Theme); var t = new TrackBuilder(info).Build(new Scenery(th)); var l = new LoadedTrack { Info = info, Theme = th, Data = t, World = new CollisionWorld(t.Collision, null) }; l.Sim = new RaceSim(t, new VehicleTuning(), SurfaceTable.Default()); TrackBuilder.Step?.Invoke("world");
            l.Meshes = MeshPacker.Pack(t.Mesh, m => th.Material(m).Transparent); t.Mesh = null; TrackBuilder.Step?.Invoke("packing");
            foreach (var p in t.Props) l.Moving.Add(new MovingMesh { Meshes = MeshPacker.Pack(p.Mesh, whole: true), At = p.At }); for (int i = 0; i < t.Movers.Count; i++) if (t.MoverMeshes[i] != null) l.Moving.Add(new MovingMesh { Meshes = MeshPacker.Pack(t.MoverMeshes[i], whole: true), At = t.Movers[i].PoseAt });
            if (medals != null) try { l.Medals = Ghost.ReadAll(medals); } catch (Exception) { l.Medals = new List<Ghost>(); } return l;
        }
    }

    /// <summary>What has happened since the last frame, however many ticks that was.</summary>
    public struct FrameEvents
    {
        public bool Go, Beep, Checkpoint, Behind, Finished, Respawned, Restarted, Boost, Super, Shift, DriftStart, OutOfBounds, Missed; public double Land, Impact; public int Index; public double Split, SplitDelta; public bool HasDelta;
    }

    public sealed class GhostCar { public Ghost Run; public CarPoint Point; public GhostFrame Frame; public bool Visible; public double Fade = 1, Spin; public int Look; }

    /// <summary>One visit to a track: any number of attempts, the ghosts, the camera and the effects.</summary>
    public sealed class Race
    {
        public readonly LoadedTrack Track; public readonly RaceSim Sim; public readonly CarFx Fx; public readonly ChaseCam Cam = new ChaseCam(); public readonly GhostCar[] Ghosts = { new GhostCar() };
        public CarPoint Car; public VehicleInput Input; public FrameEvents Now; public double Alpha; public Ghost Best, Reference; public double LiveDelta; public bool HasLive;
        /// <summary>What the reference stands for: a medal tier, or None for a run of the player and for the apex.</summary>
        public int ReferenceTier;
        /// <summary>Time since GO including the part of a tick that has not been simulated yet.</summary>
        public double Clock { get { return Sim.Phase == RacePhase.Finished ? Sim.FinishTime : Math.Max(0, (Sim.Tick - 1 + Alpha) * VehicleSim.Dt); } }
        /// <summary>The moment moving parts of the track are drawn at.</summary>
        public double SceneTime { get { return (Sim.Tick - 1 + Alpha) * VehicleSim.Dt; } }
        public Ghost Finished; public double SinceFinish; public readonly double[] Spin = new double[4]; public double Heat, Dive, Roll;

        private VehicleState _prev; private double _acc; private readonly GhostRecorder _rec = new GhostRecorder(); private int _hint; private readonly Settings _set; private bool _recorded, _missed; private double _astray;
        /// <summary>Off the road for a while or past a missed checkpoint: time to suggest going back.</summary>
        public bool Astray { get { return Sim.Phase == RacePhase.Running && (_missed || _astray > 1.5); } }
        /// <summary>When set, drives instead of the player, one decision per tick: demonstrations and tests.</summary>
        public Func<RaceSim, VehicleInput> Pilot;

        public Race(LoadedTrack t, Settings s) { Track = t; Sim = t.Sim; _set = s; Fx = new CarFx(t.Data, t.Theme); Cam.Mode = s.Camera; Restart(); }

        /// <summary>Chooses who to race against and whose splits to compare with.</summary>
        public void Rivals(Ghost best, int medal)
        {
            Best = best; Ghost next = null; int want = Math.Min(Medal.CrestTier, medal + 1); foreach (var g in Track.Medals) if (g.Name == Medal.Names[want]) next = g; if (next == null && Track.Medals.Count > 0) next = Track.Medals[0]; if (medal >= Medal.CrestTier && best != null) next = Track.Apex != null && best.Time > Track.Apex.Time ? Track.Apex : best;
            Ghost pick = _set.Ghost == GhostChoice.None ? null : _set.Ghost == GhostChoice.Best ? best ?? next : _set.Ghost == GhostChoice.Medal ? next : Track.Medals.Count > 0 ? Track.Medals[0] : best; Ghosts[0].Run = pick; Reference = pick ?? best ?? next; ReferenceTier = Reference != null && Track.Medals.Contains(Reference) ? Math.Max(0, Array.IndexOf(Medal.Names, Reference.Name)) : Medal.None;
        }

        public void Restart()
        {
            Sim.Restart(); _prev = Sim.Car.S; _acc = 0; Alpha = 1; Finished = null; SinceFinish = 0; _rec.Clear(); _recorded = false; Fx.Clear(); Cam.Reset(); _hint = 0; HasLive = false; Heat = 0; Now.Restarted = true; _missed = false; _astray = 0; Sample();
        }

        /// <summary>Back to the last checkpoint, or to the start if there is none.</summary>
        public void Respawn(bool standing)
        {
            if (Sim.Phase != RacePhase.Running) { if (Sim.Phase == RacePhase.Finished) Restart(); return; } if (Sim.CheckpointsHit == 0) { Restart(); return; } Sim.Respawn(standing); AfterRespawn();
        }
        private void AfterRespawn() { _prev = Sim.Car.S; Cam.Reset(); Fx.Marks.Lift(); Fx.Air.Clear(); Now.Respawned = true; _hint = 0; _missed = false; _astray = 0; }

        private void Sample() { Car = CarPoint.Between(_prev, Sim.Car.S, Alpha, Input); }

        /// <summary>Simulates up to the present. Call Begin of the frame's events first.</summary>
        public void Advance(double dt, VehicleInput input)
        {
            Input = input; _acc += Math.Min(dt, 0.1); int before = Sim.Tick;
            while (_acc >= VehicleSim.Dt)
            {
                _acc -= VehicleSim.Dt; if (Sim.Phase == RacePhase.Finished) Input = input = Sim.PullUp(); else if (Pilot != null) Input = input = Pilot(Sim); _prev = Sim.Car.S; var phase = Sim.Phase; int was = Sim.Respawns; Sim.Step(input);
                // Lost before the first checkpoint: the simulation has gone back to the start, everything else has to follow.
                if (phase == RacePhase.Running && Sim.Phase == RacePhase.Countdown) { Restart(); break; }
                _rec.Step(Sim, input); if (Sim.Respawns != was) AfterRespawn();
                if (Sim.Phase == RacePhase.Countdown) { if (Sim.Tick == -150 + 1 || Sim.Tick == -100 || Sim.Tick == -50) Now.Beep = true; } var e = Sim.Events; if (e.Go) Now.Go = true; if (e.OutOfBounds) Now.OutOfBounds = true; if (e.Missed) { Now.Missed = true; _missed = true; } else if (e.Checkpoint) _missed = false; if (e.Released) Now.Go = false;
                if (e.Checkpoint) { Now.Checkpoint = true; Now.Index = e.CheckpointIndex; Now.Split = e.SplitTime; Now.HasDelta = Reference != null && e.CheckpointIndex < Reference.Splits.Length; if (Now.HasDelta) { Now.SplitDelta = e.SplitTime - Reference.Splits[e.CheckpointIndex]; Now.Behind = Now.SplitDelta > 0; } }
                if (e.Finished) { Now.Finished = true; Now.Split = e.SplitTime; Cam.Jolt(0); foreach (var g in Track.Data.Gates) if (g.Kind == GateKind.Finish) Fx.Confetti(g.Pose, g.HalfWidth); }
                var c = Sim.Car.Events; if (Sim.Hold == 0) { Fx.Tick(Sim.Car.S, c, input); if (c.BoostStart) { Now.Boost = true; Now.Super |= c.SuperBoost; } if (c.ShiftUp) Now.Shift = true; if (c.DriftStart) Now.DriftStart = true; if (c.Landed) { Now.Land = Math.Max(Now.Land, c.LandSpeed); if (c.LandSpeed > 3) Cam.Land(c.LandSpeed); } foreach (var h in c.Impacts) { Now.Impact = Math.Max(Now.Impact, h.Speed); if (h.Speed > 2) Cam.Jolt(h.Speed); } }
                if (Sim.Phase == RacePhase.Finished) { SinceFinish += VehicleSim.Dt; if (!_recorded && SinceFinish > 0.32) { Commit(); } } Heat = DM.Clamp01(Heat + (input.Brake && Sim.Car.S.Speed > 15 && Sim.Car.S.Ground > 0 ? 0.9 : -0.45) * VehicleSim.Dt);
            }
            Alpha = _acc / VehicleSim.Dt; Sample(); _astray = Sim.Phase == RacePhase.Running && Sim.Hold == 0 && Sim.Tracker.Position.Off > 5 ? _astray + dt : 0;
            for (int i = 0; i < 4; i++) Spin[i] = (Spin[i] + (Sim.Phase == RacePhase.Countdown ? 0 : V3.Dot(Car.V, Car.Q.Forward) / 0.34 * dt)) % DM.TAU; if (Input.Brake && Car.Slide > 0.5) { }
            // body language on top of the suspension: small, but a car that does not lean looks like a toy
            double la = DM.Clamp(Sim.Car.S.LatAcc / 80, -1, 1) * Car.Ground, lo = DM.Clamp(Sim.Car.S.LongAcc / 45, -1, 1) * Car.Ground, k = 1 - Math.Exp(-dt * 9); Roll += (la * 0.030 - Roll) * k; Dive += (lo * 0.018 - Dive) * k;
            foreach (var g in Ghosts)
            {
                g.Visible = g.Run != null && Sim.Phase != RacePhase.Countdown || g.Run != null && Sim.Tick > -100; if (g.Run == null) continue; g.Frame = g.Run.At(Math.Max(0, Sim.Phase == RacePhase.Finished ? Sim.FinishTime + SinceFinish : Clock)); g.Point = CarPoint.From(g.Frame); g.Look = g.Run.Look; g.Spin = (g.Spin + g.Point.Speed / 0.34 * dt) % DM.TAU; double d = (g.Point.P - Car.P).Length; g.Fade = DM.Clamp01((d - 2.5) / 7) * 0.9 + 0.1 * DM.Clamp01((d - 1.2) / 2);
            }
            if (Reference != null && Sim.Phase == RacePhase.Running && Sim.Tick > 60 && Sim.Hold == 0 && Sim.Tracker.Position.Off < 5) { LiveDelta = Clock - Reference.TimeAt(Sim.Tracker.Position.Distance, ref _hint); HasLive = Math.Abs(LiveDelta) < 60; } else if (Sim.Phase != RacePhase.Running) HasLive = false;
        }

        /// <summary>Closes the recording of a finished run. Also called when the player restarts before it has run out.</summary>
        public void Commit() { if (_recorded || Sim.Phase != RacePhase.Finished) return; _recorded = true; Finished = _rec.Finish(Sim, Track.Info.Id, _set.Name, _set.Look); }

        /// <summary>Camera and effects for this frame.</summary>
        public void Look(double dt) { Cam.Mode = _set.Camera; Cam.Update(Car, dt, Track.World, _set.Shake); Fx.Frame(dt, Car, Cam.Pose, Track.World, Sim.Tracker.Position, Cam.Mode != 2, 0); }
    }
}
