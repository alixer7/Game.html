using System;
using System.Diagnostics;
using Overcrest.Core;

namespace Overcrest.Lab
{
    /// <summary>Handling measurements on synthetic ground. These numbers feed corner and jump design.</summary>
    public static class Bench
    {
        public static CollisionWorld Plane(Surf s, double size = 6000, double cell = 100)
        {
            var b = new CollisionMesh.Builder();
            for (double x = -size; x < size; x += cell)
                for (double z = -size; z < size; z += cell)
                    b.Quad(new V3(x, 0, z), new V3(x, 0, z + cell), new V3(x + cell, 0, z + cell), new V3(x + cell, 0, z), s);
            return new CollisionWorld(b.Build());
        }

        public static VehicleSim Car(CollisionWorld w, double speed = 0)
        {
            var t = new VehicleTuning();
            var sim = new VehicleSim(w, t, SurfaceTable.Default());
            sim.Reset(new Pose(new V3(0, t.RideHeight, 0), Qd.Identity), speed);
            return sim;
        }

        public static int Run(string[] a)
        {
            if (a.Length > 0 && a[0] == "hold")
            {
                // bench hold SURFACE KMH: how a slide lives on after the throw, for several steering angles.
                var g = Plane(a.Length > 1 ? Enum.Parse<Surf>(a[1], true) : Surf.Asphalt); double v = a.Length > 2 ? double.Parse(a[2]) : 420;
                foreach (double st in new[] { 0.3, 0.4, 0.5, 0.55, 0.6, 0.7, 0.85, 1.0 })
                {
                    var c = Car(g, v / 3.6); for (int i = 0; i < 12; i++) c.Step(new VehicleInput(0.7, true, false)); for (int i = 0; i < 9; i++) c.Step(new VehicleInput(0.7, true, true)); Console.Write($"  {st:0.00}: ");
                    for (int k = 0; k < 12; k++) { V3 d0 = c.S.V.Normalized; for (int i = 0; i < 20; i++) c.Step(new VehicleInput(st, true, false)); double ang = DM.Acos(DM.Clamp(V3.Dot(d0, c.S.V.Normalized), -1, 1)); Console.Write($"{c.S.Slide:0.0}/{-c.S.Slip * 57.3:0.0}/R{(ang > 1e-4 ? c.S.Speed * 0.2 / ang : 9999):0}/{c.S.Kmh:0} "); }
                    Console.WriteLine();
                }
                return 0;
            }
            if (a.Length > 0 && a[0] == "tm") return BenchTm.Run();
            if (a.Length > 0 && a[0] == "pillar")
            {
                // bench pillar OFFSET KMH: what happens tick by tick after clipping a pillar of 1 m radius.
                double off = double.Parse(a[1]), v = double.Parse(a[2]); int n = 0;
                Crash.Hit(Crash.Pad(0, Surf.Barrier, 1.0, off), v, 0, true, 0, 0, default, (i, c) => { if (c.Events.Impacts.Count > 0 || n > 0) { if (n++ < 30) Console.WriteLine($"  {i}: {c.S.Kmh:0.0} km/h yaw {DM.Atan2(c.S.Q.Forward.x, c.S.Q.Forward.z) * 57.3:0.0} rate {c.S.W.y:0.00} travel {DM.Atan2(c.S.V.x, c.S.V.z) * 57.3:0.0} hold {c.S.WallHold:0.00} brush {c.S.Brush} shock {c.S.Shock:0.00} slide {c.S.Slide:0.00} x {c.S.P.x:0.00} z {c.S.P.z:0.0}  {string.Join(" ", c.Events.Impacts.ConvertAll(m => $"[{m.Speed:0.0} n {m.Normal.x:0.00},{m.Normal.z:0.00} at {m.Point.x:0.00},{m.Point.z:0.0}]"))}"); } });
                return 0;
            }
            if (a.Length > 0 && a[0] == "swing")
            {
                // bench swing SURFACE KMH: how a car goes into a slide at full lock, holds it and comes out of it again, every 0.2 s: angle, lateral m/s2, km/h.
                var g = Plane(a.Length > 1 ? Enum.Parse<Surf>(a[1], true) : Surf.Ice); double v = a.Length > 2 ? double.Parse(a[2]) : 300;
                foreach (double st in new[] { 0.25, 0.5, 1.0 })
                {
                    var c = Car(g, v / 3.6); Console.Write($"  {st:0.00}: ");
                    for (int k = 0; k < 22; k++) { V3 d0 = c.S.V.Normalized; double v0 = c.S.Speed; for (int i = 0; i < 20; i++) c.Step(new VehicleInput(k < 14 ? st : 0, true, false)); double ang = DM.Acos(DM.Clamp(V3.Dot(d0, c.S.V.Normalized), -1, 1)); Console.Write($"{(k == 14 ? "| " : "")}{-c.S.Slip * 57.3:0}/{ang / 0.2 * v0:0}/{c.S.Kmh:0} "); }
                    Console.WriteLine();
                }
                return 0;
            }
            if (a.Length > 0 && a[0] == "slide") return Slides(a.Length > 1 ? Enum.Parse<Surf>(a[1], true) : Surf.Asphalt);
            foreach (Surf s in new[] { Surf.Asphalt, Surf.Wet, Surf.Dirt, Surf.Grass, Surf.Snow, Surf.Ice, Surf.Polymer, Surf.Mag, Surf.Sand })
            {
                var w = Plane(s);
                Console.WriteLine($"=== {s}");
                Accel(w); Brake(w); Turn(w); Drift(w);
            }
            Perf();
            return 0;
        }

        static void Accel(CollisionWorld w)
        {
            var c = Car(w); Console.Write("accel  "); int next = 100; double t = 0;
            for (int i = 0; i < 4500 && next <= 600; i++)
            {
                t += 0.01; c.Step(new VehicleInput(0, true, false));
                if (c.S.Kmh >= next) { Console.Write($"{next}:{t:0.00}s/{c.S.P.z:0}m  "); next += next < 400 ? 100 : 50; }
            }
            Console.WriteLine($" 45s={c.S.Kmh:0}km/h ride={c.S.P.y:0.000}");
        }

        static void Brake(CollisionWorld w)
        {
            Console.Write("brake  ");
            foreach (double v in new[] { 100, 200, 300, 400 })
            {
                var c = Car(w, v / 3.6); double t = 0; double z0 = c.S.P.z;
                while (c.S.Kmh > 3 && t < 30) { t += 0.01; c.Step(new VehicleInput(0, false, true)); }
                Console.Write($"{v}:{t:0.00}s/{c.S.P.z - z0:0}m  ");
            }
            Console.WriteLine();
        }

        // Steady full lock with throttle: radius, slip, speed loss.
        static void Turn(CollisionWorld w)
        {
            foreach (double st in new[] { 1.0, 0.5 })
            {
                Console.Write($"turn{st:0.0} ");
                foreach (double v in new[] { 60, 100, 150, 200, 250, 300, 350, 400, 450 })
                {
                    var c = Car(w, v / 3.6); double t = 0;
                    for (int i = 0; i < 60; i++) { t += 0.01; c.Step(new VehicleInput(st, true, false)); }
                    V3 d0 = c.S.V.Normalized; double sp0 = c.S.Speed; double L = 0;
                    for (int i = 0; i < 40; i++) { t += 0.01; V3 p = c.S.P; c.Step(new VehicleInput(st, true, false)); L += (c.S.P - p).Length; }
                    double ang = DM.Acos(DM.Clamp(V3.Dot(d0, c.S.V.Normalized), -1, 1));
                    Console.Write($"{v}:R{L / ang:0}/b{-c.S.Slip * 57.3:0}/s{c.S.Slide:0.0}/{(c.S.Speed - sp0) / 0.4:+0.0;-0.0}  ");
                }
                Console.WriteLine();
            }
        }

        // Brake tap while turning, then hold steer: radius and loss of a drift.
        static void Drift(CollisionWorld w)
        {
            Console.Write("drift   ");
            foreach (double v in new[] { 80, 120, 160, 200, 250, 300, 350, 400 })
            {
                var c = Car(w, v / 3.6); double t = 0;
                for (int i = 0; i < 12; i++) { t += 0.01; c.Step(new VehicleInput(1, true, false)); }
                for (int i = 0; i < 12; i++) { t += 0.01; c.Step(new VehicleInput(1, true, true)); }
                V3 d0 = c.S.V.Normalized; double sp0 = c.S.Speed; double L = 0; double turned = 0; V3 pd = d0; int n = 0;
                double maxB = 0;
                while (turned < 1.2 && n < 300)
                {
                    t += 0.01; V3 p = c.S.P; c.Step(new VehicleInput(1, true, false)); L += (c.S.P - p).Length; n++;
                    V3 d = c.S.V.Normalized; turned += DM.Acos(DM.Clamp(V3.Dot(pd, d), -1, 1)); pd = d; maxB = Math.Max(maxB, -c.S.Slip * 57.3);
                }
                double sp1 = c.S.Speed; int rec = 0;
                while (c.S.Slide > 0.1 && rec < 200) { t += 0.01; c.Step(new VehicleInput(0, true, false)); rec++; }
                Console.Write($"{v}:R{L / turned:0}/b{maxB:0}/{sp0 * 3.6:0}>{sp1 * 3.6:0}>{c.S.Kmh:0}/{n * 0.01:0.0}s+{rec * 0.01:0.00}  ");
            }
            Console.WriteLine();
        }

        /// <summary>bench slide SURFACE: does a held slide pay? For every speed: the slide (thrown with a tap of the brake, then held with this much steering) against the grip bend of the same radius.</summary>
        static int Slides(Surf surf)
        {
            var w = Plane(surf);
            (double r, double acc, double slip, double drive) Hold(double v, double st, bool thrown)
            {
                var c = Car(w, v / 3.6); if (thrown) { for (int i = 0; i < 12; i++) c.Step(new VehicleInput(Math.Max(st, 0.6), true, false)); for (int i = 0; i < 10; i++) c.Step(new VehicleInput(Math.Max(st, 0.6), true, true)); }
                for (int i = 0; i < 60; i++) c.Step(new VehicleInput(st, true, false));
                double L = 0, turned = 0, sd = 0, slip = 0, v0 = c.S.Speed; V3 pd = c.S.V.Normalized; const int N = 150;
                for (int i = 0; i < N; i++) { V3 p = c.S.P; c.Step(new VehicleInput(st, true, false)); L += (c.S.P - p).Length; V3 d = c.S.V.Normalized; turned += DM.Acos(DM.Clamp(V3.Dot(pd, d), -1, 1)); pd = d; sd += c.S.Slipdrive / N; slip += -c.S.Slip * 57.3 / N; }
                return (turned > 1e-4 ? L / turned : 1e9, (c.S.Speed - v0) / (N * 0.01), slip, sd);
            }
            Console.WriteLine($"=== {surf}: slide held with this much steering: radius, slip, m/s2 | grip in the same radius: m/s2");
            foreach (double v in new[] { 160, 200, 250, 300, 340, 380, 420, 460, 500, 540, 580 })
            {
                Console.Write($"  {v}: ");
                foreach (double st in new[] { 0.2, 0.35, 0.5, 0.7, 1.0 })
                {
                    var a = Hold(v, st, true); double lo = 0.02, hi = 1; for (int i = 0; i < 14; i++) { double m = (lo + hi) / 2; if (Hold(v, m, false).r > a.r) lo = m; else hi = m; } var g = Hold(v, (lo + hi) / 2, false);
                    Console.Write($"{st:0.00}: R{a.r:0} {a.slip:0.0} deg d{a.drive:0.00} {a.acc:+0.0;-0.0} | {(g.r > a.r * 1.05 ? "no grip" : g.acc.ToString("+0.0;-0.0"))}   ");
                }
                Console.WriteLine();
            }
            return 0;
        }

        static void Perf()
        {
            var w = Plane(Surf.Asphalt); var c = Car(w, 60);
            for (int i = 0; i < 2000; i++) c.Step(new VehicleInput(0.4, true, false));
            var sw = Stopwatch.StartNew(); const int N = 40000;
            for (int i = 0; i < N; i++) c.Step(new VehicleInput(Math.Sin(i * 0.01), true, i % 200 < 10));
            Console.WriteLine($"perf: {sw.Elapsed.TotalMilliseconds / N * 1000:0.0} us per tick");
        }
    }
}
