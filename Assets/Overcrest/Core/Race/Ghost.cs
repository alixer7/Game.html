using System;
using System.Collections.Generic;
using System.IO;

namespace Overcrest.Core
{
    [Flags]
    public enum GhostFlags : byte { None = 0, Brake = 1, Boost = 2, Air = 4, Slide = 8, Slipdrive = 16, Cut = 32, Gas = 64 }

    /// <summary>One stored moment of a run.</summary>
    public struct GhostFrame
    {
        public V3 P, V; public Qd Q; public float Steer, Distance; public GhostFlags Flags; public byte L0, L1, L2, L3;
    }

    /// <summary>
    /// A recorded run. Stored as positions rather than inputs, so it replays the same on every processor and survives
    /// changes to the physics.
    /// </summary>
    public sealed class Ghost
    {
        /// <summary>Physics ticks between two frames (20 frames a second).</summary>
        public const int Every = 5;
        private const int Magic = 0x3148434F; // OCH1

        public string Track = "", Name = "";
        public int Look;
        public double Time;
        public double[] Splits = new double[0];
        public readonly List<GhostFrame> Frames = new List<GhostFrame>();

        public double Length { get { return Math.Max(0, (Frames.Count - 1) * Every * VehicleSim.Dt); } }

        /// <summary>The car at a race time. Before the start and after the end it stands on the first or last frame.</summary>
        public GhostFrame At(double time)
        {
            if (Frames.Count == 0) return default(GhostFrame);
            double f = time / (Every * VehicleSim.Dt); if (f <= 0) return Frames[0]; if (f >= Frames.Count - 1) return Frames[Frames.Count - 1];
            int i = (int)f; double t = f - i; var a = Frames[i]; var b = Frames[i + 1];
            if ((b.Flags & GhostFlags.Cut) != 0) return t < 0.5 ? a : b;
            // Cubic between frames: position and speed both continuous, so a ghost at 400 km/h glides instead of ticking.
            double h = Every * VehicleSim.Dt, t2 = t * t, t3 = t2 * t; var r = t < 0.5 ? a : b;
            r.P = a.P * (2 * t3 - 3 * t2 + 1) + a.V * (h * (t3 - 2 * t2 + t)) + b.P * (3 * t2 - 2 * t3) + b.V * (h * (t3 - t2));
            r.V = V3.Lerp(a.V, b.V, t); r.Q = Qd.Slerp(a.Q, b.Q, t); r.Steer = (float)DM.Lerp(a.Steer, b.Steer, t); r.Distance = (float)DM.Lerp(a.Distance, b.Distance, t);
            return r;
        }

        /// <summary>Race time at which this run had covered a distance. hint speeds up repeated questions.</summary>
        public double TimeAt(double distance, ref int hint)
        {
            int n = Frames.Count; if (n < 2) return 0; int i = Math.Max(0, Math.Min(n - 2, hint));
            while (i > 0 && Frames[i].Distance > distance) i--;
            while (i < n - 2 && Frames[i + 1].Distance < distance) i++;
            hint = i; double a = Frames[i].Distance, b = Frames[i + 1].Distance, t = b - a < 1e-3 ? 0 : DM.Clamp01((distance - a) / (b - a)); return (i + t) * Every * VehicleSim.Dt;
        }

        /// <summary>The same run at another pace: every moment takes this many times as long.</summary>
        public Ghost Stretched(double factor)
        {
            var g = new Ghost { Track = Track, Name = Name, Look = Look, Time = Time * factor, Splits = new double[Splits.Length] };
            for (int i = 0; i < Splits.Length; i++) g.Splits[i] = Splits[i] * factor;
            double dt = Every * VehicleSim.Dt;
            for (int i = 0; i * dt <= Length * factor + 1e-9; i++) { var f = At(i * dt / factor); f.V = f.V / factor; g.Frames.Add(f); }
            return g;
        }

        // ---------------------------------------------------------------- storage

        public byte[] Write()
        {
            using (var ms = new MemoryStream()) using (var w = new BinaryWriter(ms)) { Write(w); return ms.ToArray(); }
        }

        public void Write(BinaryWriter w)
        {
            w.Write(Magic); w.Write(Track); w.Write(Name); w.Write((byte)Look); w.Write(Time); w.Write((byte)Splits.Length); foreach (double s in Splits) w.Write((float)s);
            w.Write((ushort)Frames.Count);
            foreach (var f in Frames)
            {
                w.Write((float)f.P.x); w.Write((float)f.P.y); w.Write((float)f.P.z); w.Write(S(f.V.x * 100)); w.Write(S(f.V.y * 100)); w.Write(S(f.V.z * 100));
                double k = f.Q.w < 0 ? -32767 : 32767; w.Write(S(f.Q.x * k)); w.Write(S(f.Q.y * k)); w.Write(S(f.Q.z * k)); w.Write((sbyte)Math.Round(DM.Clamp(f.Steer, -1, 1) * 127)); w.Write((byte)f.Flags); w.Write(f.Distance); w.Write(f.L0); w.Write(f.L1); w.Write(f.L2); w.Write(f.L3);
            }
        }

        private static short S(double v) { return (short)Math.Round(DM.Clamp(v, -32767, 32767)); }

        public static Ghost Read(byte[] data) { using (var r = new BinaryReader(new MemoryStream(data))) return Read(r); }

        public static Ghost Read(BinaryReader r)
        {
            if (r.ReadInt32() != Magic) throw new InvalidDataException("not a ghost");
            var g = new Ghost { Track = r.ReadString(), Name = r.ReadString(), Look = r.ReadByte(), Time = r.ReadDouble() }; g.Splits = new double[r.ReadByte()]; for (int i = 0; i < g.Splits.Length; i++) g.Splits[i] = r.ReadSingle();
            int n = r.ReadUInt16();
            for (int i = 0; i < n; i++)
            {
                var f = new GhostFrame { P = new V3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()), V = new V3(r.ReadInt16() * 0.01, r.ReadInt16() * 0.01, r.ReadInt16() * 0.01) };
                double x = r.ReadInt16() / 32767.0, y = r.ReadInt16() / 32767.0, z = r.ReadInt16() / 32767.0; f.Q = new Qd(x, y, z, Math.Sqrt(Math.Max(0, 1 - x * x - y * y - z * z)));
                f.Steer = r.ReadSByte() / 127f; f.Flags = (GhostFlags)r.ReadByte(); f.Distance = r.ReadSingle(); f.L0 = r.ReadByte(); f.L1 = r.ReadByte(); f.L2 = r.ReadByte(); f.L3 = r.ReadByte(); g.Frames.Add(f);
            }
            return g;
        }

        /// <summary>Several runs in one file: how the medal ghosts of a track are shipped.</summary>
        public static byte[] WriteAll(IList<Ghost> l) { using (var ms = new MemoryStream()) using (var w = new BinaryWriter(ms)) { w.Write((byte)l.Count); foreach (var g in l) g.Write(w); return ms.ToArray(); } }
        public static List<Ghost> ReadAll(byte[] data) { using (var r = new BinaryReader(new MemoryStream(data))) { int n = r.ReadByte(); var l = new List<Ghost>(); for (int i = 0; i < n; i++) l.Add(Read(r)); return l; } }

        public static byte PackLength(double metres) { return (byte)Math.Round(DM.Clamp(metres / 0.4, 0, 1) * 255); }
        public static double UnpackLength(byte b) { return b * (0.4 / 255); }
    }

    /// <summary>Records the race that is being driven.</summary>
    public sealed class GhostRecorder
    {
        private Ghost _g = new Ghost();
        private bool _cut;

        public void Clear() { _g = new Ghost(); _cut = false; }

        /// <summary>Call after every race tick.</summary>
        public void Step(RaceSim r, in VehicleInput input)
        {
            if (r.Phase == RacePhase.Countdown) { if (_g.Frames.Count > 0) Clear(); return; }
            if (r.Tick == 0 && _g.Frames.Count > 0) Clear();
            if (r.Events.Respawned) _cut = true;
            if (r.Phase == RacePhase.Finished && r.Tick * VehicleSim.Dt > r.FinishTime + 0.3) return;
            if (r.Tick % Ghost.Every != 0) return;
            _g.Frames.Add(Frame(r, input, _cut)); _cut = false;
        }

        public static GhostFrame Frame(RaceSim r, in VehicleInput input, bool cut)
        {
            ref VehicleState s = ref r.Car.S; var f = GhostFlags.None;
            if (input.Brake) f |= GhostFlags.Brake; if (input.Gas) f |= GhostFlags.Gas; if (s.BoostTime > 0) f |= GhostFlags.Boost; if (s.Airborne) f |= GhostFlags.Air; if (s.Slide > 0.5) f |= GhostFlags.Slide; if (s.Slipdrive > 0.3) f |= GhostFlags.Slipdrive; if (cut) f |= GhostFlags.Cut;
            return new GhostFrame { P = s.P, V = r.Hold > 0 ? V3.Zero : s.V, Q = s.Q, Steer = (float)s.Steer, Distance = (float)r.Tracker.Position.Distance, Flags = f, L0 = Ghost.PackLength(s.W0.Length), L1 = Ghost.PackLength(s.W1.Length), L2 = Ghost.PackLength(s.W2.Length), L3 = Ghost.PackLength(s.W3.Length) };
        }

        /// <summary>The finished run, ready to store.</summary>
        public Ghost Finish(RaceSim r, string track, string name, int look)
        {
            var g = _g; g.Track = track; g.Name = name; g.Look = look; g.Time = r.FinishTime; g.Splits = new double[r.CheckpointsHit]; Array.Copy(r.Splits, g.Splits, r.CheckpointsHit); _g = new Ghost(); return g;
        }
    }
}
