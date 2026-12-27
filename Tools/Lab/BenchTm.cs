using System;
using System.Collections.Generic;
using Overcrest.Core;

namespace Overcrest.Lab
{
    /// <summary>
    /// "lab bench tm": our car measured the way the car of the campaign was measured from the replays (Docs/Driving.md), both side by
    /// side. Figures: acceleration without the share of the slope, lateral acceleration, angle between nose and path.
    /// </summary>
    static class BenchTm
    {
        // Medians from 119 replays of the 25 tracks. Speeds in km/h are the middle of a 50 km/h step. NaN: too few samples.
        const double X = double.NaN;
        static readonly double[] At = { 75, 125, 175, 225, 275, 325, 375, 425, 475, 550, 650 };
        sealed class Ref { public string Name; public Surf S; public double[] Straight, LockLat, LockAcc, LockSlip, SlideLat, SlideAcc, SlideSlip; }
        static readonly Ref[] Refs =
        {
            new Ref { Name = "road", S = Surf.Asphalt, Straight = new double[] { 15.7, 10.7, 10.2, 6.8, 6.8, 6.8, 6.8, 5.0, 5.3, 4.4, 4.2 }, LockLat = new double[] { 26, 51, 64, 69, 74, 79, 89, 97, 104, 119, 94 }, LockAcc = new double[] { 14.8, 9.5, 9.4, 5.7, 5.9, 5.9, 5.9, 4.3, 4.3, 4.6, 4.5 },
                LockSlip = new double[] { 1, 1, 0.9, 0.7, 0.6, 0.5, 0.5, 0.5, 0.5, 0.5, 0.5 }, SlideLat = new double[] { X, 73, 93, 99, 98, 99, 97, X, X, X, X }, SlideAcc = new double[] { X, -12.4, -13.5, -14.2, -10.1, -12.3, -8.3, X, X, X, X }, SlideSlip = new double[] { X, 13.5, 12.8, 14.2, 11.5, 11.9, 9.5, X, X, X, X } },
            new Ref { Name = "dirt", S = Surf.Dirt, Straight = new double[] { 14.2, 8.9, 9.2, 6.1, 6.6, 6.3, X, 7.9, X, 4.0, 4.8 }, LockLat = new double[] { X, 33, 43, 51, 54, 60, 62, X, X, 64, 61 }, LockAcc = new double[] { X, 1.6, -2.2, -3.2, -3.5, -5.1, -4.2, X, X, -9.6, -1.0 }, LockSlip = new double[] { X, X, 15.7, 14.5, 15.6, 14.7, 13.9, X, X, 10.7, 9.3 } },
            new Ref { Name = "grass", S = Surf.Grass, Straight = new double[] { 14.3, 10.5, 8.6, 5.8, 6.6, X, X, X, X, X, X }, LockLat = new double[] { X, 27, 48, 51, 53, 60, 71, X, X, X, X }, LockAcc = new double[] { X, -10.5, -0.6, -0.7, -3.4, -4.4, -12.7, X, X, X, X }, LockSlip = new double[] { X, 19.4, 14, 13.3, 15.5, 14.6, 18.9, X, X, X, X } },
            new Ref { Name = "plastic", S = Surf.Polymer, Straight = new double[] { X, 11.8, 10.8, 7.0, 4.6, 7.0, 7.4, 9.0, X, 9.3, X }, LockLat = new double[] { X, 22, 26, 38, 51, 53, 54, 48, X, X, X }, LockAcc = new double[] { X, -10.6, -7.9, -0.9, -2.2, -5.7, -3.3, -7.2, X, X, X }, LockSlip = new double[] { X, 28, X, 18.4, 13.8, 13.2, 13.6, X, X, X, X } },
            new Ref { Name = "ice", S = Surf.Ice, Straight = new double[] { X, 7.8, 6.7, 2.8, 2.4, 0.4, 2.9, 0.6, X, X, X }, LockLat = new double[] { X, X, 28.8, 14.3, 17.9, 24.5, 19.2, X, X, X, X }, LockAcc = new double[] { X, X, 1.6, 1.1, 1.0, -0.1, -0.6, X, X, X, X }, LockSlip = new double[] { X, X, 87, 54, 63, 75, 60, X, X, X, X } },
        };

        static (double lat, double acc, double slip, double roll) Hold(CollisionWorld w, double kmh, double steer, bool thrown)
        {
            var c = Bench.Car(w, kmh / 3.6); if (thrown) { for (int i = 0; i < 10; i++) c.Step(new VehicleInput(steer, true, false)); for (int i = 0; i < 12; i++) c.Step(new VehicleInput(steer, true, true)); }
            for (int i = 0; i < 40; i++) c.Step(new VehicleInput(steer, true, false));
            // Measured over half a second, at whatever speed the car has by then.
            double v0 = c.S.Speed, turned = 0, slip = 0, roll = 0; V3 d = c.S.V.Normalized; const int N = 50;
            for (int i = 0; i < N; i++) { c.Step(new VehicleInput(steer, true, false)); V3 e = c.S.V.Normalized; turned += DM.Acos(DM.Clamp(V3.Dot(d, e), -1, 1)); d = e; slip += Math.Abs(c.S.Slip) * 57.3 / N; roll += DM.Asin(DM.Clamp(c.S.Q.Right.y, -1, 1)) * 57.3 / N; }
            return (turned / (N * 0.01) * 0.5 * (v0 + c.S.Speed), (c.S.Speed - v0) / (N * 0.01), slip, roll);
        }

        static string F(double v, string f = "0.0") => double.IsNaN(v) ? "-" : v.ToString(f);

        static void Row(string name, Func<int, double> ours, double[] tm, string f = "0.0")
        {
            Console.Write($"  {name,-26}"); for (int i = 0; i < At.Length; i++) Console.Write($"{F(ours(i), f),6}|{(tm == null ? "" : F(tm[i], f)),-6}"); Console.WriteLine();
        }

        public static int Run()
        {
            Console.WriteLine($"  {"km/h        ours|campaign",-26}" + string.Join("", Array.ConvertAll(At, a => $"{a,6}|{"",-6}")));
            foreach (var r in Refs)
            {
                var w = Bench.Plane(r.S); Console.WriteLine($"== {r.Name}");
                var a = new (double lat, double acc, double slip, double roll)[At.Length]; var b = new (double lat, double acc, double slip, double roll)[At.Length]; var s = new (double lat, double acc, double slip, double roll)[At.Length];
                System.Threading.Tasks.Parallel.For(0, At.Length, i => { a[i] = Hold(w, At[i], 0, false); b[i] = Hold(w, At[i], 1, false); s[i] = Hold(w, At[i], 1, true); });
                Row("straight, m/s2", i => a[i].acc, r.Straight); Row("full lock, lateral m/s2", i => b[i].lat, r.LockLat, "0"); Row("   change of speed m/s2", i => b[i].acc, r.LockAcc); Row("   angle nose to path", i => b[i].slip, r.LockSlip);
                if (r.S == Surf.Asphalt) Row("   body roll, degrees", i => b[i].roll, null);
                Row("thrown, lateral m/s2", i => s[i].lat, r.SlideLat, "0"); Row("   change of speed m/s2", i => s[i].acc, r.SlideAcc); Row("   angle nose to path", i => s[i].slip, r.SlideSlip);
            }
            var road = Bench.Plane(Surf.Asphalt);
            Console.WriteLine("== turning in on road: share of the final turning rate every 0.05 s after full lock (campaign: .05 .19 .35 .52 .69 .79 .86 .92 .95 .98)");
            foreach (double v in new[] { 200.0, 300, 400 })
            {
                var c = Bench.Car(road, v / 3.6); for (int i = 0; i < 20; i++) c.Step(new VehicleInput(0, true, false)); var l = new List<double>(); V3 d = c.S.V.Normalized;
                for (int k = 0; k < 14; k++) { double t = 0; for (int i = 0; i < 5; i++) { c.Step(new VehicleInput(1, true, false)); V3 e = c.S.V.Normalized; t += DM.Acos(DM.Clamp(V3.Dot(d, e), -1, 1)); d = e; } l.Add(t); }
                Console.Write($"  {v}: "); for (int k = 0; k < 10; k++) Console.Write($"{l[k] / l[13]:0.00} "); d = c.S.V.Normalized; Console.Write("  letting go (campaign .84 .68 .50 .36 .27 .18): ");
                for (int k = 0; k < 6; k++) { double t = 0; for (int i = 0; i < 5; i++) { c.Step(new VehicleInput(0, true, false)); V3 e = c.S.V.Normalized; t += DM.Acos(DM.Clamp(V3.Dot(d, e), -1, 1)); d = e; } Console.Write($"{t / l[13]:0.00} "); }
                Console.WriteLine();
            }
            Console.WriteLine("== lifting (campaign: 1 + 0.30 per second of speed) and braking on road, m/s2");
            foreach (double v in new[] { 100.0, 200, 300, 400 })
            {
                var c = Bench.Car(road, v / 3.6); for (int i = 0; i < 10; i++) c.Step(new VehicleInput(0, false, false)); double v0 = c.S.Speed; for (int i = 0; i < 20; i++) c.Step(new VehicleInput(0, false, false)); double lift = (c.S.Speed - v0) / 0.2;
                c = Bench.Car(road, v / 3.6); for (int i = 0; i < 10; i++) c.Step(new VehicleInput(0, true, true)); v0 = c.S.Speed; for (int i = 0; i < 20; i++) c.Step(new VehicleInput(0, true, true));
                Console.Write($"  {v}: lift {lift:0.0} ({-1 - 0.3 * v / 3.6:0.0})  brake {(c.S.Speed - v0) / 0.2:0.0}  ");
            }
            Console.WriteLine();
            Console.WriteLine("== landing flat at 270 km/h: speed kept (campaign: 98.3 % at 12-20 m/s into the ground, 96.1 % above) and bounce");
            foreach (double h in new[] { 2.0, 4, 8, 12, 20 })
            {
                var c = Bench.Car(road, 75); c.S.P += V3.Up * h; double v0 = 75, into = 0, hop = 0; bool down = false; int air = 0;
                for (int i = 0; i < 300; i++) { double vy = c.S.V.y; c.Step(new VehicleInput(0, false, false)); if (!down && c.S.Ground > 0) { down = true; into = -vy; v0 = Math.Sqrt(c.S.V.x * c.S.V.x + c.S.V.z * c.S.V.z); air = 0; } if (down && c.S.Ground <= 0) air++; if (down) hop = Math.Max(hop, c.S.P.y - c.T.RideHeight); if (down && c.S.GroundTicks > 10 && air > 0) break; if (down && i > 200) break; }
                Console.Write($"  {h} m: {into:0} m/s in, hop {hop * 100:0} cm, {air * 0.01:0.00} s in the air again   ");
            }
            Console.WriteLine(); return 0;
        }
    }
}
