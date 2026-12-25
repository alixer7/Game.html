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
            return new CollisionWorld(b.Build(), null);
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
                t += 0.01; c.Step(new VehicleInput(0, true, false), t);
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
                while (c.S.Kmh > 3 && t < 30) { t += 0.01; c.Step(new VehicleInput(0, false, true), t); }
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
                    for (int i = 0; i < 60; i++) { t += 0.01; c.Step(new VehicleInput(st, true, false), t); }
                    V3 d0 = c.S.V.Normalized; double sp0 = c.S.Speed; double L = 0;
                    for (int i = 0; i < 40; i++) { t += 0.01; V3 p = c.S.P; c.Step(new VehicleInput(st, true, false), t); L += (c.S.P - p).Length; }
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
                for (int i = 0; i < 12; i++) { t += 0.01; c.Step(new VehicleInput(1, true, false), t); }
                for (int i = 0; i < 12; i++) { t += 0.01; c.Step(new VehicleInput(1, true, true), t); }
                V3 d0 = c.S.V.Normalized; double sp0 = c.S.Speed; double L = 0; double turned = 0; V3 pd = d0; int n = 0;
                double maxB = 0;
                while (turned < 1.2 && n < 300)
                {
                    t += 0.01; V3 p = c.S.P; c.Step(new VehicleInput(1, true, false), t); L += (c.S.P - p).Length; n++;
                    V3 d = c.S.V.Normalized; turned += DM.Acos(DM.Clamp(V3.Dot(pd, d), -1, 1)); pd = d; maxB = Math.Max(maxB, -c.S.Slip * 57.3);
                }
                double sp1 = c.S.Speed; int rec = 0;
                while (c.S.Slide > 0.1 && rec < 200) { t += 0.01; c.Step(new VehicleInput(0, true, false), t); rec++; }
                Console.Write($"{v}:R{L / turned:0}/b{maxB:0}/{sp0 * 3.6:0}>{sp1 * 3.6:0}>{c.S.Kmh:0}/{n * 0.01:0.0}s+{rec * 0.01:0.00}  ");
            }
            Console.WriteLine();
        }

        static void Perf()
        {
            var w = Plane(Surf.Asphalt); var c = Car(w, 60);
            for (int i = 0; i < 2000; i++) c.Step(new VehicleInput(0.4, true, false), i * 0.01);
            var sw = Stopwatch.StartNew(); const int N = 40000;
            for (int i = 0; i < N; i++) c.Step(new VehicleInput(Math.Sin(i * 0.01), true, i % 200 < 10), i * 0.01);
            Console.WriteLine($"perf: {sw.Elapsed.TotalMilliseconds / N * 1000:0.0} us per tick");
        }
    }
}
