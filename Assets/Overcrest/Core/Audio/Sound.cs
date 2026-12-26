using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    public enum Loop { EngineLow, EngineMid, EngineHigh, Whine, Wind, Squeal, Gravel, Powder, Water, Scrape, Flame, Ambient, Count }
    public enum Hit { Beep, Go, Checkpoint, CheckpointLate, Finish, Medal, Record, Knock, Crash, Land, Shift, Boost, Super, Respawn, Restart, Click, Back, Tick, Cheer, Count }

    public struct Shot { public Hit Sound; public float Volume, Pitch; }

    /// <summary>
    /// Decides what is heard: volume and pitch of every loop and the one-off sounds of a frame. The engine layer only has to
    /// play them.
    /// </summary>
    public sealed class Sound
    {
        public readonly float[] Volume = new float[(int)Loop.Count], Pitch = new float[(int)Loop.Count];
        public readonly List<Shot> Shots = new List<Shot>();
        public float Music; public int Ambience = -1; public bool RaceMusic;
        private double _rpm, _load, _music; private readonly double[] _v = new double[(int)Loop.Count];
        /// <summary>Speeds at which the three engine recordings were made, as a share of the red line.</summary>
        public static readonly double[] Base = { 0.28, 0.58, 0.95 };

        public Sound() { for (int i = 0; i < Pitch.Length; i++) Pitch[i] = 1; }

        public void Play(Hit h, double volume = 1, double pitch = 1) { if (Shots.Count < 12) Shots.Add(new Shot { Sound = h, Volume = (float)volume, Pitch = (float)pitch }); }

        private void Set(Loop l, double volume, double pitch, double dt, double rate = 12) { int i = (int)l; _v[i] += (volume - _v[i]) * (1 - Math.Exp(-rate * dt)); if (_v[i] < 0.0005) _v[i] = 0; Volume[i] = (float)_v[i]; Pitch[i] = (float)DM.Clamp(pitch, 0.3, 3); }

        /// <summary>Call at the start of a frame; one-off sounds added afterwards are played at its end.</summary>
        public void Begin() { Shots.Clear(); }

        /// <summary>Sets every loop. race is null in the menu, quiet lowers the car while the game is paused.</summary>
        public void Frame(Race race, double dt, Settings s, bool quiet)
        {
            double fx = s.Master * s.Effects, en = s.Master * s.Engine; _music += (((race != null ? 0.75 : 1) * s.Master * s.Music * (quiet ? 0.5 : 1)) - _music) * (1 - Math.Exp(-dt * 2)); Music = (float)_music; RaceMusic = race != null;
            if (race == null || quiet) { for (int i = 0; i < (int)Loop.Count; i++) Set((Loop)i, i == (int)Loop.Ambient ? 0.25 * fx : 0, Pitch[i], dt, 8); if (race == null) _rpm = 0.2; return; }
            ref VehicleState c = ref race.Sim.Car.S; double v = c.Speed, g = c.Ground, slip = DM.Clamp01((c.Slide - 0.2) * 1.4) * DM.Clamp01((v - 7) / 12) * g; bool held = race.Sim.Hold > 0; Surf f = c.W2.Contact ? c.W2.Surface : c.W3.Contact ? c.W3.Surface : c.W0.Surface;
            _rpm += (DM.Clamp(c.Rpm, 0.12, 1.15) - _rpm) * (1 - Math.Exp(-dt * (c.Shift > 0 ? 30 : 16))); bool gas = race.Input.Gas && !race.Input.Brake && c.EngineCut <= 0 && !held; _load += ((gas ? 1 : 0.35) * (c.Shift > 0 ? 0.55 : 1) - _load) * (1 - Math.Exp(-dt * 18)); if (race.Sim.Phase == RacePhase.Finished) _load = Math.Min(_load, 0.35);
            // three recordings, crossfaded by revs so that none is ever stretched far from where it was made
            double a = 1 - DM.SmoothStep(0.34, 0.52, _rpm), h = DM.SmoothStep(0.62, 0.84, _rpm), m = Math.Max(0, 1 - a - h), vol = (0.30 + 0.55 * _load) * en;
            Set(Loop.EngineLow, Math.Sqrt(a) * vol, _rpm / Base[0], dt, 40); Set(Loop.EngineMid, Math.Sqrt(m) * vol, _rpm / Base[1], dt, 40); Set(Loop.EngineHigh, Math.Sqrt(h) * vol * 0.95, _rpm / Base[2], dt, 40); Set(Loop.Whine, DM.Clamp01((v - 25) / 90) * (0.10 + 0.16 * _load) * en, 0.55 + v / 95, dt, 20);
            Set(Loop.Wind, DM.Pow(DM.Clamp01((v - 12) / 110), 1.5) * 0.75 * fx * (g < 0.01 ? 1.2 : 1), 0.75 + v / 190, dt, 8);
            bool loose = f == Surf.Dirt || f == Surf.Sand || f == Surf.Grass || f == Surf.Wild || f == Surf.Rock, cold = f == Surf.Snow || f == Surf.Ice, wet = f == Surf.Wet || f == Surf.Water; double roll = DM.Clamp01(v / 35) * g; if (held) roll = slip = 0;
            Set(Loop.Squeal, loose || cold ? 0 : slip * (wet ? 0.25 : 0.62) * fx, 0.82 + 0.30 * DM.Clamp01(v / 80) + 0.10 * c.Slide, dt, 22); Set(Loop.Gravel, loose ? roll * (0.45 + 0.45 * slip) * fx : 0, 0.75 + v / 130, dt, 20); Set(Loop.Powder, cold ? roll * (0.30 + 0.45 * slip) * fx : 0, 0.8 + v / 150, dt, 20); Set(Loop.Water, roll * Math.Max(wet ? 0.45 : 0, c.Wet * 0.24) * fx, 0.8 + v / 150, dt, 14);
            Set(Loop.Scrape, c.WallTicks > 0 ? DM.Clamp01(v / 30) * 0.65 * fx : 0, 0.8 + v / 160, dt, 30); Set(Loop.Flame, (c.BoostTime > 0 ? 0.85 : c.Slipdrive * 0.45) * fx, 0.9 + 0.25 * c.Slipdrive, dt, c.BoostTime > 0 ? 40 : 6); Set(Loop.Ambient, 0.20 * fx, 1, dt, 2);
            // what has just happened
            var e = race.Now; if (e.Go) Play(Hit.Go, fx); if (e.Beep) Play(Hit.Beep, 0.7 * fx, 1); if (e.Checkpoint) Play(e.Behind ? Hit.CheckpointLate : Hit.Checkpoint, 0.85 * fx); if (e.Boost) Play(e.Super ? Hit.Super : Hit.Boost, 0.9 * fx); if (e.Shift) Play(Hit.Shift, 0.35 * en, 0.95 + 0.1 * _rpm);
            if (e.Land > 4) Play(Hit.Land, DM.Clamp01(e.Land / 18) * fx, 1.1 - DM.Clamp01(e.Land / 40)); if (e.Impact > 2.5) Play(e.Impact > 14 ? Hit.Crash : Hit.Knock, DM.Clamp01(0.25 + e.Impact / 26) * fx, 1.08 - DM.Clamp01(e.Impact / 60) * 0.3); if (e.Respawned) Play(Hit.Respawn, 0.7 * fx);
        }
    }
}
