using System;
using System.Collections.Generic;
using Overcrest.Core;

namespace Overcrest.Lab
{
    /// <summary>
    /// Crash tests on a flat pad: walls at every angle, pillars hit off centre, tail-first hits and drops. The printed
    /// table is for tuning; the limits at the end are the written requirements of the heavy, grounded collision model.
    /// </summary>
    public static class Crash
    {
        public struct Outcome
        {
            /// <summary>Largest speed against the original direction of travel, and speed along the wall 0.35 s after the hit (m/s).</summary>
            public double Back, Along;
            /// <summary>Largest heading change within a second (degrees), largest yaw rate (rad/s).</summary>
            public double Yaw, YawRate;
            /// <summary>Largest distance the body has moved away from the wall, largest rise of the body (m), worst tilt (degrees).</summary>
            public double Away, Rise, Tilt;
            public double Impact, AirTime, Kept;
            /// <summary>Largest tumbling rate about any axis (rad/s) and tilt a second after the hit.</summary>
            public double Tumble, EndTilt;
            public bool Through;
        }

        /// <summary>A pad with one obstacle. angle = between travel and wall, 90 is head-on.</summary>
        public static CollisionWorld Pad(double angle, Surf surf, double pillar = 0, double offset = 0)
        {
            var b = new CollisionMesh.Builder();
            b.Quad(new V3(-200, 0, -300), new V3(-200, 0, 500), new V3(400, 0, 500), new V3(400, 0, -300), Surf.Asphalt);
            if (pillar > 0)
            {
                const int n = 14;
                for (int i = 0; i < n; i++)
                {
                    double a0 = i * DM.TAU / n, a1 = (i + 1) * DM.TAU / n;
                    V3 p0 = new V3(offset + DM.Sin(a0) * pillar, 0, 60 + pillar + DM.Cos(a0) * pillar), p1 = new V3(offset + DM.Sin(a1) * pillar, 0, 60 + pillar + DM.Cos(a1) * pillar), up = new V3(0, 6, 0);
                    b.Quad(p0, p1, p1 + up, p0 + up, surf);
                }
            }
            else
            {
                // The wall passes through (offset, 60) and is turned so that a car travelling along +z meets it at the given angle.
                double a = angle * DM.DEG; V3 along = new V3(DM.Sin(a), 0, DM.Cos(a)) * 160, mid = new V3(offset, 0, 60), up = new V3(0, 4, 0);
                V3 p = mid - along, q = mid + along;
                // The front side faces the car.
                b.Quad(q, p, p + up, q + up, surf);
            }
            return new CollisionWorld(b.Build());
        }

        public static Outcome Hit(CollisionWorld w, double kmh, double heading = 0, bool gas = true, double steer = 0, double x = 0, V3 wall = default, Action<int, VehicleSim> watch = null)
        {
            var sim = new VehicleSim(w, new VehicleTuning(), SurfaceTable.Default());
            double v = kmh / 3.6; double run = Math.Max(3, v * 0.12);
            // Heading differs from travel for tail-out hits.
            sim.Reset(new Pose(new V3(x, sim.T.RideHeight, 60 - 3.2 - run), Qd.FromYawPitchRoll(heading, 0, 0)), 0);
            sim.S.V = new V3(0, 0, v);
            var o = new Outcome(); int hit = -1; o.Kept = 0; double yaw0 = 0; V3 at = V3.Zero; double ride = sim.T.RideHeight, air = 0;
            V3 n = wall.LengthSq > 0 ? wall.Normalized : new V3(0, 0, -1); V3 t = new V3(n.z, 0, -n.x); if (t.z < 0) t = t * -1;
            for (int i = 0; i < 260; i++)
            {
                double yaw = DM.Atan2(sim.S.Q.Forward.x, sim.S.Q.Forward.z) * 57.2957795;
                V3 before = sim.S.V;
                sim.Step(new VehicleInput(steer, gas, false));
                watch?.Invoke(i, sim);
                if (hit < 0) { foreach (var im in sim.Events.Impacts) if (im.Wall) { hit = i; yaw0 = yaw; at = sim.S.P; o.Impact = im.Speed; } if (hit < 0) continue; }
                int k = i - hit; if (k > 100) break;
                double y1 = DM.Atan2(sim.S.Q.Forward.x, sim.S.Q.Forward.z) * 57.2957795;
                double dy = y1 - yaw0; while (dy > 180) dy -= 360; while (dy < -180) dy += 360;
                o.Yaw = Math.Max(o.Yaw, Math.Abs(dy)); o.YawRate = Math.Max(o.YawRate, Math.Abs(sim.S.W.y));
                o.Back = Math.Max(o.Back, -sim.S.V.z); o.Away = Math.Max(o.Away, V3.Dot(sim.S.P - at, n));
                o.Rise = Math.Max(o.Rise, sim.S.P.y - ride); o.Tilt = Math.Max(o.Tilt, Math.Acos(Math.Min(1, sim.S.Q.Up.y)) * 57.2957795);
                if (sim.S.Airborne) air += 0.01;
                if (k == 35) { o.Along = V3.Dot(sim.S.V, t); o.Kept = sim.S.V.z / v; }
                if (V3.Dot(sim.S.P - at, n) < -4) o.Through = true;
            }
            o.AirTime = air; return o;
        }

        /// <summary>Drops the car flat or tilted and reports how often and how high it hops afterwards.</summary>
        public static (double hop, double settle, double deepest, int hops) Drop(double height, double kmh, double pitch = 0, double roll = 0)
        {
            var sim = new VehicleSim(Pad(90, Surf.Barrier, 0, 1000), new VehicleTuning(), SurfaceTable.Default());
            double ride = sim.T.RideHeight; sim.Reset(new Pose(new V3(-100, ride + height, -250), Qd.FromYawPitchRoll(0, pitch * DM.DEG, roll * DM.DEG)), 0); sim.S.V = new V3(0, 0, kmh / 3.6);
            bool down = false; double hop = 0, settle = 0, deep = 0; int hops = 0; bool air = true;
            for (int i = 0; i < 500; i++)
            {
                sim.Step(new VehicleInput(0, true, false)); double h = sim.S.P.y - ride; bool now = sim.S.Airborne;
                if (!now && !down) { down = true; settle = 0; }
                if (down) { settle += 0.01; if (h < deep) { deep = h; hop = 0; } else if (settle > 0.06) hop = Math.Max(hop, h); if (now && !air) hops++; }
                air = now; if (down && settle > 2) break;
            }
            // Time until the body stays within 2 cm of its ride height.
            sim.Reset(new Pose(new V3(-100, ride + height, -250), Qd.FromYawPitchRoll(0, pitch * DM.DEG, roll * DM.DEG)), 0); sim.S.V = new V3(0, 0, kmh / 3.6); down = false; int first = 0, last = 0;
            double rest = 0; { var q = new VehicleSim(sim.World, new VehicleTuning(), SurfaceTable.Default()); q.Reset(new Pose(new V3(-100, ride, -250), Qd.Identity), kmh / 3.6); for (int i = 0; i < 200; i++) q.Step(new VehicleInput(0, true, false)); rest = q.S.P.y; }
            for (int i = 0; i < 400; i++) { sim.Step(new VehicleInput(0, true, false)); if (!down && !sim.S.Airborne) { down = true; first = i; } if (down && Math.Abs(sim.S.P.y - rest) > 0.02) last = i; }
            return (hop, (last - first) * 0.01, deep, hops);
        }

        /// <summary>Into a wall while airborne.</summary>
        public static Outcome Fly(double angle, double kmh)
        {
            var b = new CollisionMesh.Builder(); b.Quad(new V3(-200, 0, -300), new V3(-200, 0, 500), new V3(400, 0, 500), new V3(400, 0, -300), Surf.Asphalt);
            double a = angle * DM.DEG; V3 along = new V3(DM.Sin(a), 0, DM.Cos(a)) * 160, mid = new V3(0, 0, 60), up = new V3(0, 14, 0); b.Quad(mid + along, mid - along, mid - along + up, mid + along + up, Surf.Wall);
            var sim = new VehicleSim(new CollisionWorld(b.Build()), new VehicleTuning(), SurfaceTable.Default()); double v = kmh / 3.6; sim.Reset(new Pose(new V3(0, 5, 60 - 3.5 - v * 0.35), Qd.Identity), v); sim.S.V = new V3(0, 3, v); sim.S.Ground = 0;
            var o = new Outcome(); int hit = -1;
            for (int i = 0; i < 400; i++)
            {
                sim.Step(new VehicleInput(0, true, false)); if (hit < 0) { if (sim.S.WallTicks > 0) hit = i; else continue; } int k = i - hit; double tilt = Math.Acos(DM.Clamp(sim.S.Q.Up.y, -1, 1)) * 57.2957795; V3 w = sim.S.W;
                o.Yaw = Math.Max(o.Yaw, Math.Abs(DM.Atan2(sim.S.Q.Forward.x, sim.S.Q.Forward.z)) * 57.2957795); if (sim.S.Airborne) o.Tumble = Math.Max(o.Tumble, w.Length); o.Tilt = Math.Max(o.Tilt, tilt); if (k == 200) { o.EndTilt = tilt; break; }
            }
            return o;
        }

        /// <summary>Follows the outside wall of a bend without steering.</summary>
        public static Outcome Around(double radius, double kmh)
        {
            var b = new CollisionMesh.Builder(); b.Quad(new V3(-200, 0, -300), new V3(-200, 0, 500), new V3(400, 0, 500), new V3(400, 0, -300), Surf.Asphalt); V3 c = new V3(radius - 4, 0, 0), up = new V3(0, 1.1, 0); V3 At(double deg) => c + new V3(-DM.Cos(deg * DM.DEG), 0, DM.Sin(deg * DM.DEG)) * radius;
            for (int i = -10; i < 130; i += 2) { V3 p = At(i), q = At(i + 2); if (V3.Dot(V3.Cross(q - p, up), c - p) > 0) b.Quad(p, q, q + up, p + up, Surf.Barrier); else b.Quad(q, p, p + up, q + up, Surf.Barrier); }
            var sim = new VehicleSim(new CollisionWorld(b.Build()), new VehicleTuning(), SurfaceTable.Default()); double v = kmh / 3.6; sim.Reset(new Pose(new V3(0, sim.T.RideHeight, 0), Qd.Identity), v); var o = new Outcome();
            for (int i = 0; i < 700; i++)
            {
                sim.Step(new VehicleInput(0, true, false)); o.Tilt = Math.Max(o.Tilt, Math.Acos(DM.Clamp(sim.S.Q.Up.y, -1, 1)) * 57.2957795); foreach (var im in sim.Events.Impacts) if (im.Speed > 2) o.Impact++; o.YawRate = Math.Max(o.YawRate, Math.Abs(sim.S.W.y));
                V3 d = sim.S.P - c; double at = 180 - DM.Atan2(d.z, d.x) * 57.2957795; if (at > 100 && at < 200) break;
            }
            o.Kept = sim.S.Speed / v; return o;
        }

        /// <summary>A second on a tilted endless plane, no steering.</summary>
        public static (double drop, bool on) Hang(Surf surf, double roll, double kmh)
        {
            var b = new CollisionMesh.Builder(); var q = Qd.FromYawPitchRoll(0, 0, roll * DM.DEG); V3 u = q.Up, r = q.Right, f = q.Forward; V3 o = new V3(0, 100, 0);
            b.Quad(o - r * 90 - f * 50, o - r * 90 + f * 400, o + r * 90 + f * 400, o + r * 90 - f * 50, surf); var sim = new VehicleSim(new CollisionWorld(b.Build()), new VehicleTuning(), SurfaceTable.Default());
            sim.Reset(new Pose(o + u * sim.T.RideHeight, q), kmh / 3.6); double y = sim.S.P.y; for (int i = 0; i < 100; i++) sim.Step(new VehicleInput(0, true, false)); return (y - sim.S.P.y, sim.S.Ground > 0.5);
        }

        /// <summary>Falls onto its nose, tail, side or roof edge at speed.</summary>
        public static Outcome Land(double height, double kmh, double pitch, double roll)
        {
            var sim = new VehicleSim(Pad(90, Surf.Barrier, 0, 1000), new VehicleTuning(), SurfaceTable.Default()); double v = kmh / 3.6, ride = sim.T.RideHeight; sim.Reset(new Pose(new V3(-100, ride + height, -250), Qd.FromYawPitchRoll(0, pitch * DM.DEG, roll * DM.DEG)), 0); sim.S.V = new V3(0, 0, v); sim.S.Ground = 0;
            var o = new Outcome(); int hit = -1; bool low = false; double was = 1e9;
            for (int i = 0; i < 500; i++)
            {
                sim.Step(new VehicleInput(0, true, false)); double h = sim.S.P.y - ride, tilt = Math.Acos(DM.Clamp(sim.S.Q.Up.y, -1, 1)) * 57.2957795; if (hit < 0) { if (sim.Events.Impacts.Count > 0 || sim.S.Ground > 0) hit = i; else continue; }
                o.Tilt = Math.Max(o.Tilt, tilt); if (h > was) low = true; was = h; if (low) o.Rise = Math.Max(o.Rise, h); if (i - hit == 120) { o.EndTilt = tilt; o.Kept = sim.S.V.z / v; break; }
            }
            return o;
        }

        public static int Run(string[] a)
        {
            bool quiet = a.Length > 0 && a[0] == "quiet"; int bad = 0;
            void Need(bool ok, string what) { if (!ok) { bad++; Console.WriteLine("  FAIL " + what); } }
            double[] angles = { 90, 75, 60, 45, 30, 20, 10, 5, 3 }; int[] speeds = { 60, 120, 200, 300 };
            if (!quiet) Console.WriteLine("Wall hits, throttle held: speed back | along the wall after 0.35 s (km/h, share) | heading change, yaw rate | away | rise, tilt, time off the ground");
            foreach (var surf in new[] { Surf.Barrier, Surf.Wall })
                foreach (var angle in angles)
                    foreach (var kmh in speeds)
                    {
                        double r = angle * DM.DEG; V3 n = new V3(-DM.Cos(r), 0, DM.Sin(r)); if (n.z > 0) n = new V3(DM.Cos(r), 0, -DM.Sin(r));
                        var o = Hit(Pad(angle, surf), kmh, 0, true, 0, 0, n); double along0 = kmh * DM.Cos(r), vn = kmh / 3.6 * DM.Sin(r); double keep = o.Along * 3.6 / Math.Max(1, along0);
                        if (!quiet && surf == Surf.Barrier) Console.WriteLine($"{angle,3}° {kmh,3} km/h: back {o.Back * 3.6,5:0.0} | along {o.Along * 3.6,5:0} ({keep,4:0%}) | yaw {o.Yaw,5:0.0}° {o.YawRate,4:0.0} rad/s | away {o.Away,4:0.0} m | rise {o.Rise,4:0.00} m tilt {o.Tilt,4:0.0}° air {o.AirTime:0.00} s{(o.Through ? "  THROUGH" : "")}");
                        Need(!o.Through, $"{surf} {angle}° {kmh}: passed through the wall");
                        Need(o.Rise < 0.25 && o.Tilt < 12, $"{surf} {angle}° {kmh}: the car is thrown up ({o.Rise:0.00} m, {o.Tilt:0}°)");
                        if (angle >= 75) { Need(o.Yaw < 10, $"{surf} {angle}° {kmh}: a frontal hit turned the car by {o.Yaw:0}°"); }
                        if (angle == 90) { double share = o.Back / o.Impact; Need(share > 0.045 && share < 0.13, $"{surf} head-on {kmh}: rebound {share:0%} of the impact speed"); }
                        if (angle <= 10 && kmh >= 120) Need(keep > 0.88, $"{surf} {angle}° {kmh}: a glancing hit cost {1 - keep:0%}");
                        if (angle <= 20) Need(o.Yaw < angle + 6, $"{surf} {angle}° {kmh}: turned {o.Yaw:0}°, more than the wall asks for");
                        if (angle < 60) Need(o.Away < 0.6 + vn * 0.09, $"{surf} {angle}° {kmh}: thrown {o.Away:0.0} m away from the wall");
                        Need(o.YawRate < (vn < 8 ? 1.3 : 2.6), $"{surf} {angle}° {kmh}: yaw rate {o.YawRate:0.0} rad/s");
                    }
            if (!quiet) Console.WriteLine("Pillar of 1 m radius, hit off centre");
            foreach (var kmh in speeds) foreach (var off in new[] { 0.0, 0.5, 1.0, 1.5, 1.9 })
                {
                    var o = Hit(Pad(0, Surf.Barrier, 1.0, off), kmh, 0, true, 0, 0);
                    if (!quiet) Console.WriteLine($"offset {off:0.0} m {kmh,3} km/h: back {o.Back * 3.6,5:0.0} | kept {o.Kept,4:0%} | yaw {o.Yaw,5:0.0}° {o.YawRate,4:0.0} rad/s | rise {o.Rise,4:0.00} tilt {o.Tilt,4:0.0}° air {o.AirTime:0.00}");
                    Need(o.Rise < 0.3 && o.Tilt < 14, $"pillar {off} {kmh}: the car is thrown up ({o.Rise:0.00} m, {o.Tilt:0}°)");
                    if (off <= 0.5) Need(o.Yaw < 25, $"pillar {off} {kmh}: a nearly central hit turned the car by {o.Yaw:0}°");
                    Need(o.Yaw < 45, $"pillar {off} {kmh}: spun by {o.Yaw:0}°");
                    if (off >= 1.9 && kmh > 100) Need(o.Kept > 0.88, $"pillar {off} {kmh}: a touch cost {1 - o.Kept:0%}");
                    if (off <= 1.0) Need(o.Kept < 0.3, $"pillar {off} {kmh}: went through the pillar with {o.Kept:0%}");
                }
            if (!quiet) Console.WriteLine("Tail-out against a wall at 20 degrees: heading against travel");
            foreach (var kmh in new[] { 120, 200, 300 }) foreach (var h in new[] { -40.0, -20, 20, 40 })
                {
                    double r = 20 * DM.DEG; V3 n = new V3(DM.Cos(r), 0, -DM.Sin(r)); n = new V3(-Math.Abs(n.x), 0, n.z);
                    var o = Hit(Pad(20, Surf.Barrier), kmh, h * DM.DEG, true, 0, 0, n);
                    if (!quiet) Console.WriteLine($"heading {h,3}° {kmh,3} km/h: yaw {o.Yaw,5:0.0}° {o.YawRate,4:0.0} rad/s | away {o.Away,4:0.0} m | rise {o.Rise,4:0.00} tilt {o.Tilt,4:0.0}°");
                    Need(o.Yaw < 75, $"tail-out {h}° {kmh}: spun by {o.Yaw:0}°"); Need(o.Tilt < 14, $"tail-out {h}° {kmh}: tilt {o.Tilt:0}°");
                }
            if (!quiet) Console.WriteLine("Drops at 200 km/h: highest hop after touching down, time until calm, deepest point, number of hops");
            foreach (var d in new[] { (0.5, 0, 0), (1.5, 0, 0), (3, 0, 0), (6, 0, 0), (10, 0, 0), (3, 10, 0), (3, -10, 0), (3, 0, 15), (6, -8, 10) })
            {
                var o = Drop(d.Item1, 200, d.Item2, d.Item3); if (!quiet) Console.WriteLine($"{d.Item1,4} m pitch {d.Item2,3}° roll {d.Item3,2}°: hop {o.hop * 100,5:0} cm, calm after {o.settle:0.00} s, deepest {o.deepest * 100:0} cm, hops {o.hops}");
                Need(o.hop < 0.05 + d.Item1 * 0.035, $"drop {d}: hops {o.hop * 100:0} cm high"); Need(o.settle < 0.95, $"drop {d}: calm only after {o.settle:0.00} s");
            }
            if (!quiet) Console.WriteLine("Into a wall while flying, 4 m up, 0.35 s after take-off; and landing badly");
            foreach (var angle in new[] { 90.0, 60, 30, 15 }) foreach (var kmh in new[] { 120, 250 })
                {
                    var o = Fly(angle, kmh); if (!quiet) Console.WriteLine($"{angle,3}° {kmh,3} km/h: tumble {o.Tumble:0.0} rad/s, tilt {o.Tilt:0}° then {o.EndTilt:0}°, yaw {o.Yaw:0}°");
                    Need(o.Tumble < 2.6 && o.Tilt < 30 && o.EndTilt < 10, $"flying into a wall {angle}° {kmh}: tumble {o.Tumble:0.0} rad/s, tilt {o.Tilt:0}°, {o.EndTilt:0}° at the end");
                }
            foreach (var d in new[] { (3.0, 0.0, 0.0), (3, -10, 0), (3, -20, 0), (3, -30, 0), (3, -50, 0), (3, 20, 0), (3, 35, 0), (3, 0, 40), (3, 0, 65), (5, -25, 30) })
            {
                var o = Land(d.Item1, 200, d.Item2, d.Item3); o.Kept /= Land(d.Item1, 200, 0, 0).Kept; if (!quiet) Console.WriteLine($"landing from {d.Item1} m with pitch {d.Item2,3}° roll {d.Item3,2}°: tilt {o.Tilt:0}° then {o.EndTilt:0}° after 1.2 s, bounces {o.Rise * 100:0} cm, keeps {o.Kept:0%} of the speed of a flat landing"); if (Math.Abs(d.Item2) <= 10 && d.Item3 == 0) Need(o.Kept > 0.975, "a decent landing costs too much"); if (Math.Abs(d.Item2) >= 30) Need(o.Kept < 0.96 && o.Kept > 0.8, $"landing pitch {d.Item2}: keeps {o.Kept:0%}");
                Need(o.EndTilt < 12, $"landing pitch {d.Item2} roll {d.Item3}: still tilted {o.EndTilt:0}° after 1.2 s"); Need(o.Rise < (d.Item3 > 60 ? 0.55 : 0.35), $"landing pitch {d.Item2} roll {d.Item3}: bounces {o.Rise:0.00} m");
            }
            if (!quiet) Console.WriteLine("Pressed against the outside wall of a 70 m bend for 100 degrees, throttle held, no steering");
            foreach (var kmh in new[] { 160, 220, 280 })
            {
                var o = Around(70, kmh); if (!quiet) Console.WriteLine($"{kmh} km/h: leaves with {o.Kept * kmh:0} km/h, worst tilt {o.Tilt:0}°, hits {o.Impact:0}, highest yaw rate {o.YawRate:0.0}");
                Need(o.Kept < (kmh < 200 ? 0.96 : 0.93) && o.Kept > 0.45,  $"riding the wall at {kmh}: keeps {o.Kept:0%}"); Need(o.Tilt < 10, $"riding the wall at {kmh}: tilt {o.Tilt:0}°");
            }
            if (!quiet) Console.WriteLine("Driving along a vertical wall and under a ceiling: metres lost in a second, wheels still on it");
            foreach (var (surf, roll) in new[] { (Surf.Asphalt, 90.0), (Surf.Mag, 90), (Surf.Asphalt, 180), (Surf.Mag, 180) }) foreach (var kmh in new[] { 60, 100, 130, 160, 200, 260, 340, 380 })
                {
                    var (drop, on) = Hang(surf, roll, kmh); if (!quiet) Console.WriteLine($"{surf} {roll}° {kmh} km/h: {drop,5:0.0} m {(on ? "holds" : "falls")}");
                    if (surf == Surf.Mag) Need(on, $"{surf} {roll}° {kmh}: falls off"); else if (roll == 90) { if (kmh <= 60) Need(!on || drop > 2, "a slow car sticks to a wall"); if (kmh >= 160) Need(on && drop < 1.5, $"wall ride at {kmh}: falls {drop:0.0} m"); } else { if (kmh <= 260) Need(!on, $"ceiling at {kmh}: sticks"); if (kmh >= 380) Need(on, $"ceiling at {kmh}: falls"); }
                }
            Console.WriteLine(bad == 0 ? "crash tests: all requirements met" : $"crash tests: {bad} requirements missed"); return bad == 0 ? 0 : 1;
        }
    }
}
