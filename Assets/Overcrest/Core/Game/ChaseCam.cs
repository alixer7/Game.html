using System;

namespace Overcrest.Core
{
    /// <summary>What cameras, effects and sound need to know about a car at the moment a frame is drawn.</summary>
    public struct CarPoint
    {
        public V3 P, V, GroundN; public Qd Q; public double Speed, Slide, Ground, Slip, LongAcc, Steer, Boost, Slipdrive, Roughness; public bool Brake, Gas;

        public static CarPoint Between(in VehicleState a, in VehicleState b, double t, in VehicleInput input)
        {
            V3 v = V3.Lerp(a.V, b.V, t);
            return new CarPoint { P = V3.Lerp(a.P, b.P, t), V = v, Q = Qd.Slerp(a.Q, b.Q, t), GroundN = b.GroundN, Speed = v.Length, Slide = DM.Lerp(a.Slide, b.Slide, t), Ground = DM.Lerp(a.Ground, b.Ground, t), Slip = b.Slip, LongAcc = b.LongAcc, Steer = DM.Lerp(a.Steer, b.Steer, t), Boost = b.BoostTime, Slipdrive = b.Slipdrive, Roughness = b.Roughness, Brake = input.Brake, Gas = input.Gas };
        }

        public static CarPoint From(in GhostFrame f)
        {
            bool air = (f.Flags & GhostFlags.Air) != 0; return new CarPoint { P = f.P, V = f.V, Q = f.Q, GroundN = f.Q.Up, Speed = f.V.Length, Slide = (f.Flags & GhostFlags.Slide) != 0 ? 1 : 0, Ground = air ? 0 : 1, Steer = f.Steer, Boost = (f.Flags & GhostFlags.Boost) != 0 ? 0.2 : 0, Slipdrive = (f.Flags & GhostFlags.Slipdrive) != 0 ? 1 : 0, Brake = (f.Flags & GhostFlags.Brake) != 0, Gas = true };
        }
    }

    /// <summary>
    /// Racing camera. It looks where the car is going rather than where the nose points, keeps "up" with the road through
    /// loops and rolls, and expresses speed with distance and field of view instead of blur.
    /// </summary>
    public sealed class ChaseCam
    {
        public Pose Pose = Pose.Identity; public double Fov = 58;
        /// <summary>0 near, 1 far, 2 nose.</summary>
        public int Mode;
        private V3 _f = V3.Forward, _u = V3.Up; private double _dist, _fov, _lead, _dip, _dipV, _roll, _clear = 1, _trauma, _time, _air; private bool _set;

        public void Reset() { _set = false; }

        /// <summary>Jolts the camera: strength is roughly the speed lost in m/s.</summary>
        public void Jolt(double strength) { _trauma = Math.Min(1, _trauma + strength * 0.028); }
        public void Land(double speed) { _dipV -= Math.Min(speed, 22) * 0.16; Jolt(speed * 0.45); }

        private static V3 Turn(V3 from, V3 to, double k)
        {
            double d = DM.Clamp(V3.Dot(from, to), -1, 1); if (d > 0.999999) return to; if (d < -0.995) { V3 side = V3.Cross(from, Math.Abs(from.y) < 0.9 ? V3.Up : V3.Right).Normalized; return (from + side * 0.2).Normalized; }
            double a = DM.Acos(d) * k; V3 axis = V3.Cross(from, to).Normalized; return (Qd.AxisAngle(axis, a) * from).Normalized;
        }

        public void Update(in CarPoint c, double dt, CollisionWorld world, double shake)
        {
            V3 nose = c.Q.Forward, up = c.Q.Up, vel = c.Speed > 4 ? c.V / c.Speed : nose; double along = V3.Dot(vel, nose), go = DM.Smooth(DM.InvLerp(4, 14, c.Speed)); bool air = c.Ground <= 0.01; _air = air ? _air + dt : 0; _time += dt;
            V3 path = along < -0.1 ? nose : V3.Lerp(nose, vel, (c.Slide > 0.3 ? 0.74 : 0.55) * go).Normalized, tu = air ? (up.y > -0.25 ? V3.Lerp(up, V3.Up, DM.Clamp01(_air * 1.4)).Normalized : up) : (c.GroundN.LengthSq > 0.5 ? c.GroundN : up);
            if (air) { path = vel; path.y *= 0.72; path = path.Normalized; }
            if (!_set) { _f = V3.Reject(path, tu).Normalized; _u = tu; _dist = 0; _fov = 0; _lead = 0; _dip = _dipV = _roll = 0; _clear = 1; _trauma = 0; _set = true; }
            double kf = 1 - Math.Exp(-dt * (air ? 4.5 : DM.Lerp(11, 7.5, c.Slide))), ku = 1 - Math.Exp(-dt * (air ? 2.6 : 10)); V3 was = _f; _f = Turn(_f, path, kf); _u = Turn(_u, tu, ku); _u = V3.Reject(_u, _f * 0.0 + V3.Zero).LengthSq > 0 ? _u : V3.Up;
            double yaw = dt > 1e-5 ? V3.Dot(V3.Cross(was, _f), _u) / dt : 0; _lead += (DM.Clamp(yaw * 0.13, -0.15, 0.15) - _lead) * (1 - Math.Exp(-dt * 4)); _roll += (DM.Clamp(-yaw * c.Speed * 0.0006, -0.035, 0.035) - _roll) * (1 - Math.Exp(-dt * 5));
            // distance: falls back under thrust, closes up under braking
            double pull = DM.Clamp(c.LongAcc * 0.020, -0.55, 1.15) + (c.Boost > 0 ? 0.45 : 0); _dist += (pull - _dist) * (1 - Math.Exp(-dt * 3.6)); double fast = DM.Smooth(DM.InvLerp(8, 108, c.Speed)); _fov += ((c.Boost > 0 ? 6 : 0) + c.Slipdrive * 4 - _fov) * (1 - Math.Exp(-dt * (c.Boost > 0 ? 9 : 2.6)));
            _dipV += (-_dip * 210 - _dipV * 21) * dt; _dip += _dipV * dt; _trauma = Math.Max(0, _trauma - dt * 2.3);
            Fov = DM.Lerp(55, 72, fast) + _fov; V3 dir = (Qd.AxisAngle(_u, _lead) * _f).Normalized; V3 eye, tgt, camUp = _u;
            if (Mode == 2)
            {
                eye = c.P + nose * 0.62 + up * 0.46; tgt = eye + (Qd.AxisAngle(up, _lead * 0.6) * nose) * 10 - up * 0.25; camUp = up; Fov += 8; _clear = 1;
            }
            else
            {
                double d = (Mode == 1 ? 8.6 : 6.3) + fast * 0.5 + _dist, h = Mode == 1 ? 3.15 : 2.2; V3 a = c.P + _u * 0.35; eye = a - _f * d + _u * (h - 0.35 + _dip * 0.6); tgt = c.P + dir * 9 + _u * ((Mode == 1 ? 0.15 : -0.42) + 0.36 * fast + _dip * 0.35);
                if (world != null)
                {
                    // Never look through walls, ceilings or the ground.
                    V3 from = c.P + _u * 0.95, to = eye - from; double l = to.Length, clear = 1; if (l > 0.1 && world.Raycast(from, to / l, l + 0.45, out RayHit hit)) clear = DM.Clamp((hit.T - 0.4) / l, 0.18, 1); _clear = clear < _clear ? clear : _clear + (clear - _clear) * (1 - Math.Exp(-dt * 3)); eye = from + to * _clear;
                }
            }
            double noise = _trauma * _trauma * 0.055 + DM.Clamp01(c.Roughness) * c.Ground * 0.0032 * DM.Clamp01(c.Speed / 30) + DM.Smooth(DM.InvLerp(75, 130, c.Speed)) * 0.0016 + (c.Boost > 0 ? 0.0022 : 0); noise *= shake;
            var q = Qd.Look((tgt - eye).Normalized, camUp); double t = _time; if (Mode != 2) q = q * Qd.AxisAngle(V3.Forward, _roll);
            q = q * Qd.AxisAngle(V3.Right, noise * (DM.Sin(t * 71) + 0.6 * DM.Sin(t * 113 + 1.3))) * Qd.AxisAngle(V3.Up, noise * 0.7 * (DM.Sin(t * 63 + 2.1) + 0.6 * DM.Sin(t * 97 + 0.4))) * Qd.AxisAngle(V3.Forward, noise * 0.9 * DM.Sin(t * 53 + 4.0)); Pose = new Pose(eye, q);
        }
    }

    /// <summary>Slow, wide shots of a track for the menu background and the moments before a race.</summary>
    public sealed class SceneCam
    {
        public Pose Pose = Pose.Identity; public double Fov = 50; /// <summary>0..1 through the current shot, for fades.</summary>
        public double Progress; public int Shot; private double _t; private const double Length = 7.5;

        public void Update(TrackData t, double dt) { _t += dt; if (_t > Length) { _t -= Length; Shot++; } Progress = _t / Length; Place(t, Shot, Progress, out Pose, out Fov); }
        public void Reset(int shot = 0) { _t = 0; Shot = shot; }

        /// <summary>Camera of one shot: beside and above the road, drifting forward, on whichever side has a clear view.</summary>
        public static void Place(TrackData t, int shot, double k, out Pose pose, out double fov)
        {
            var road = t.Roads[0]; double u = DM.Frac(0.11 + shot * 0.381966), s = 20 + u * (road.Length - 160); var w = new CollisionWorld(t.Collision, null); V3 best = V3.Zero, tgt = V3.Zero; double bestScore = -1; var a = road.Sample(s); var b = road.Sample(Math.Min(road.Length, s + 62));
            for (int i = 0; i < 6; i++)
            {
                double side = (i & 1) == 0 ? 1 : -1, off = 13 + 7 * (i >> 1), h = 5.5 + 5 * (i >> 1); V3 flat = new V3(a.R.x, 0, a.R.z).Normalized; if (flat.LengthSq < 0.5) flat = V3.Right; V3 e = a.P + flat * (side * off) + V3.Up * h, d = b.P + V3.Up * 1 - e; double l = d.Length, clear = w.Raycast(e, d / l, l, out RayHit hit) ? hit.T / l : 1; if (w.Raycast(e, V3.Up, 14, out _)) clear *= 0.4; if (w.Raycast(e + V3.Up * 0.1, -V3.Up, 2.5, out _)) clear *= 0.2; clear -= i * 0.02; if (clear > bestScore) { bestScore = clear; best = e; tgt = b.P + V3.Up * 1; }
            }
            V3 drift = (b.P - a.P).Normalized * ((k - 0.5) * 16); fov = 46; pose = new Pose(best + drift, Qd.Look((tgt + drift * 0.4 - best - drift).Normalized, V3.Up));
        }
    }
}
