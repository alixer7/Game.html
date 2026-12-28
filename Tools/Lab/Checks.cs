using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Overcrest.Core;

namespace Overcrest.Lab
{
    /// <summary>Automated checks of the promises the game makes: repeatable physics, exact restarts, sane collisions.</summary>
    public static class Checks
    {
        static int _bad;
        static void Ok(bool c, string what) { Console.WriteLine((c ? "  ok    " : "  FAIL  ") + what); if (!c) _bad++; }

        public static int Run(string[] a)
        {
            var t = new TrackBuilder(Proving.Ground()).Build();
            var line = Optimiser.Improve(t, Line.Create(t, t.Routes[0]), 3, 1, null);
            Speed(t, line); Determinism(t, line); Restart(t, line); Respawn(t, line); Order(t); Noise(t); DM_(); Walls(); Rest(); LoopHold(); Fingers(); Records(); Tips(); Console.WriteLine("impacts"); Ok(Crash.Run(new[] { "quiet" }) == 0, "every requirement of the collision model (lab crash)");
            Console.WriteLine(_bad == 0 ? "all checks passed" : _bad + " checks FAILED");
            return _bad == 0 ? 0 : 1;
        }

        static void Speed(TrackData t, Line line)
        {
            var r = new RaceSim(t, new VehicleTuning(), SurfaceTable.Default()); var res = Driver.Run(r, line, new Driver(line)); for (int i = 0; i < 2; i++) Replay(r, res.Inputs, out _);
            var sw = Stopwatch.StartNew(); Replay(r, res.Inputs, out _); double us = sw.Elapsed.TotalMilliseconds * 1000 / res.Inputs.Count;
            Console.WriteLine("speed"); Ok(us < 120, $"{us:0.0} us per tick on real track geometry");
        }

        /// <summary>Settings survive an update that changes the tracks. Times and ghosts of the old tracks do not, everything newer does.</summary>
        static void Records()
        {
            Console.WriteLine("records");
            string dir = Path.Combine(Path.GetTempPath(), "overcrest-check-" + Environment.ProcessId);
            var host = new LabHost(dir);
            host.WriteFile("profile.txt", System.Text.Encoding.UTF8.GetBytes("version 1\nsensitivity 0.8\nmirror 1\nlook 3\nlastTrack crown\nrecord first-light 5 9 33.5@100 34.1@99\nsplits first-light 5 10 20\n"));
            host.WriteFile("ghost-first-light.bytes", new byte[] { 1, 2, 3 });
            var p = new Profile(host); p.Load();
            Ok(p.Set.Sensitivity == 0.8 && p.Set.Mirror && p.Set.Look == 3, "settings of an older version are kept");
            Ok(p.Records.Count == 0 && host.ReadFile("ghost-first-light.bytes") == null && p.Set.LastTrack == Campaign.Tracks[0].Id, "times and ghosts of its tracks are not");
            var r = p.For("kickoff"); r.Add(31.234, 200); r.Runs = 4; r.Splits = new[] { 5.5, 12.25 }; p.Set.LastTrack = "zenith"; p.Set.Tips = false; p.Save(); host.WriteFile("ghost-kickoff.bytes", new byte[] { 1 });
            var q = new Profile(host); q.Load(); var k = q.For("kickoff");
            Ok(k.Best == 31.234 && k.Runs == 4 && k.Splits.Length == 2 && k.Splits[1] == 12.25 && q.Set.LastTrack == "zenith" && !q.Set.Tips && q.Set.Mirror && host.ReadFile("ghost-kickoff.bytes") != null, "a profile of this version comes back unchanged");
            Directory.Delete(dir, true);
        }

        /// <summary>Every word of advice belongs to a place that the main route leads over, and has time to be read before the next one.</summary>
        static void Tips()
        {
            Console.WriteLine("tips"); int n = 0, lost = 0, long_ = 0; double close = 1e9; string where = "", bad = "";
            foreach (var info in Campaign.Tracks)
            {
                var t = new TrackBuilder(info).Build(); double last = -1e9;
                foreach (var tip in t.Tips) { n++; if (tip.Distance < 0) lost++; if (tip.Text.Length > 52) long_++; if (tip.Distance < 0 || tip.Text.Length > 52) bad += $"; {info.Id} '{tip.Text}' ({tip.Text.Length} letters, at {tip.Distance:0} m)"; double gap = tip.Distance - last; if (last > 0 && gap < close) { close = gap; where = info.Id + " '" + tip.Text + "'"; } last = tip.Distance; }
            }
            Ok(lost == 0 && long_ == 0, $"{n} tips, all of them on the road and short enough{bad}"); Ok(close > 120, $"the closest two are {close:0} m apart ({where})");
        }

        /// <summary>Random fingers on a random frame rate: the game must see every press and every release once, in order.</summary>
        static void Fingers()
        {
            Console.WriteLine("fingers");
            var dice = new Random(11);
            var queue = new Phone.FingerQueue();
            var seen = new List<Finger>();
            int presses = 0, releases = 0, began = 0, ended = 0, wrong = 0, crowded = 0, longest = 0;
            var down = new bool[4];
            var last = new float[4];
            var shown = new bool[4];

            void Look()
            {
                queue.Take(seen, 1000);
                for (int id = 0; id < 4; id++)
                {
                    int n = seen.Count(f => f.Id == id);
                    if (n > 1) wrong++;
                    if (n == 0) { if (shown[id]) wrong++; continue; }
                    Finger f = seen.Find(k => k.Id == id);
                    if (f.Phase == TouchPhase.Began) { began++; if (shown[id]) wrong++; shown[id] = true; }
                    else if (!shown[id]) wrong++;
                    if (f.Phase == TouchPhase.Ended) { ended++; shown[id] = false; }
                }
            }

            for (int frame = 0; frame < 60000; frame++)
            {
                int events = dice.Next(4) == 0 ? dice.Next(12) : dice.Next(2);
                if (events > 3) crowded++;
                for (int i = 0; i < events; i++)
                {
                    int id = dice.Next(4);
                    float x = (float)dice.NextDouble() * 2000;
                    if (!down[id]) { queue.Add(id, x, 500, TouchPhase.Began); down[id] = true; presses++; }
                    else if (dice.Next(3) == 0) { queue.Add(id, x, 500, TouchPhase.Ended); down[id] = false; releases++; last[id] = x; }
                    else queue.Add(id, x, 500, TouchPhase.Held);
                }
                Look();
            }
            for (int id = 0; id < 4; id++) if (down[id]) { queue.Add(id, 1, 1, TouchPhase.Ended); releases++; }
            for (; ended < releases && longest < 40; longest++) Look();
            Ok(wrong == 0, $"60000 frames, {crowded} of them crowded: every finger comes, stays and goes in this order");
            Ok(began == presses && ended == releases, $"{presses} presses seen as {began}, {releases} releases as {ended}");

            // a tap that begins and ends between two frames
            queue = new Phone.FingerQueue();
            seen.Clear();
            queue.Add(7, 300, 200, TouchPhase.Began);
            queue.Add(7, 310, 210, TouchPhase.Ended);
            queue.Take(seen, 1000);
            bool first = seen.Count == 1 && seen[0].Phase == TouchPhase.Began && seen[0].X == 300 && seen[0].Y == 800;
            queue.Take(seen, 1000);
            bool second = seen.Count == 1 && seen[0].Phase == TouchPhase.Ended && seen[0].X == 310;
            queue.Take(seen, 1000);
            Ok(first && second && seen.Count == 0, "a tap within one frame is pressed in the first, released in the second, gone in the third");

            // events arrive on another thread while frames are taken
            queue = new Phone.FingerQueue();
            seen.Clear();
            const int Taps = 200000;
            int came = 0, went = 0;
            var thread = new System.Threading.Thread(() =>
            {
                for (int i = 0; i < Taps; i++) { queue.Add(i & 1, i, i, TouchPhase.Began); queue.Add(i & 1, i, i, TouchPhase.Ended); if (i % 50 == 0) System.Threading.Thread.Yield(); }
            });
            thread.IsBackground = true;
            thread.Start();
            void Count() { queue.Take(seen, 1000); foreach (Finger f in seen) { if (f.Phase == TouchPhase.Began) came++; if (f.Phase == TouchPhase.Ended) went++; } }
            while (thread.IsAlive && came < 2000) Count();
            Ok(came >= 2000 && went > 1900, $"a second thread may add events at any time ({came} came, {went} went)");
        }

        static ulong Replay(RaceSim r, List<VehicleInput> inputs, out double time)
        {
            r.Restart(true); ulong h = 1469598103934665603UL;
            foreach (var i in inputs) { r.Step(i); h = (h ^ r.Car.S.Hash()) * 1099511628211UL; }
            time = r.FinishTime; return h;
        }

        static void Determinism(TrackData t, Line line)
        {
            Console.WriteLine("determinism");
            var r = new RaceSim(t, new VehicleTuning(), SurfaceTable.Default());
            var res = Driver.Run(r, line, new Driver(line));
            Ok(res.Finished, $"driver completes the proving ground ({res.Time:0.000} s, wall ticks {res.WallTicks}) {res.Why}");
            ulong h1 = Replay(r, res.Inputs, out double t1), h2 = Replay(r, res.Inputs, out double t2);
            Ok(h1 == h2 && t1 == t2, $"same instance replays bit for bit ({h1:x16})");
            var t2d = new TrackBuilder(Proving.Ground()).Build();
            var r2 = new RaceSim(t2d, new VehicleTuning(), SurfaceTable.Default());
            ulong h3 = Replay(r2, res.Inputs, out double t3);
            Ok(h3 == h1 && t3 == res.Time, "a freshly built track and simulation replay identically");
            var other = new Random(5); for (int i = 0; i < 400; i++) r2.Step(new VehicleInput(other.NextDouble() * 2 - 1, true, other.Next(5) == 0));
            Ok(Replay(r2, res.Inputs, out _) == h1, "a run is not affected by what was driven before it");
        }

        static void Restart(TrackData t, Line line)
        {
            Console.WriteLine("restart");
            var r = new RaceSim(t, new VehicleTuning(), SurfaceTable.Default());
            r.Restart(true); ulong a = r.Car.S.Hash();
            for (int i = 0; i < 700; i++) r.Step(new VehicleInput(0.2, true, false));
            var sw = Stopwatch.StartNew(); r.Restart(true); sw.Stop();
            Ok(r.Car.S.Hash() == a, $"state after restart equals the first start ({sw.Elapsed.TotalMilliseconds * 1000:0} us)");
            V3 p0 = r.Car.S.P;
            for (int i = 0; i < 200; i++) r.Step(new VehicleInput(0, false, false));
            Ok((r.Car.S.P - p0).Length < 0.02, $"car stands still on the grid without input ({(r.Car.S.P - p0).Length * 1000:0.0} mm)");
        }

        static void Respawn(TrackData t, Line line)
        {
            Console.WriteLine("respawn");
            var r = new RaceSim(t, new VehicleTuning(), SurfaceTable.Default());
            var d = new Driver(line); r.Restart(true); d.Reset(); double v = 0; int n = 0;
            while (r.CheckpointsHit == 0 && n++ < 6000) { r.Step(d.Drive(r.Car.S)); v = r.Car.S.Speed; }
            var at = t.Gates.First(g => g.Kind == GateKind.Checkpoint); double launch = at.Launch, crossing = v * 3.6; for (int i = 0; i < 40; i++) r.Step(new VehicleInput(1, true, false));
            int before = r.Respawns; r.Respawn(false);
            Ok(before == 0 && Math.Abs(r.Car.S.Kmh - Math.Max(crossing, launch)) < 0.05, $"flying respawn returns the crossing speed or the launch speed, whichever is higher (crossed at {crossing:0}, launch {launch:0}, back at {r.Car.S.Kmh:0} km/h)");
            V3 held = r.Car.S.P; int tk = r.Tick; for (int i = 0; i < RaceSim.RespawnHold - 1; i++) r.Step(new VehicleInput(0, true, false));
            Ok((r.Car.S.P - held).Length < 1e-9 && r.Tick == tk + RaceSim.RespawnHold - 1, "car is held while the clock runs");
            r.Respawn(true); double clean = r.Car.S.Kmh; V3 ahead = r.Car.S.Q.Forward, from = r.Car.S.P; for (int i = 0; i < RaceSim.RespawnHold + 30; i++) r.Step(new VehicleInput(0, true, false)); V3 way = r.Car.S.P - from; double aside = (way - ahead * V3.Dot(way, ahead)).Length;
            Ok(Math.Abs(clean - launch) < 0.05 && r.Car.S.Ground > 0.9 && r.Car.S.Kmh > launch && aside < 0.6, $"a clean start rolls off at the launch speed, straight and on its wheels ({clean:0} km/h, {r.Car.S.Kmh:0} after 0.3 s, {aside:0.00} m aside)");
        }

        /// <summary>Checkpoints count in order, and a missing one is announced.</summary>
        static void Order(TrackData t)
        {
            Console.WriteLine("checkpoint order"); var gates = t.Gates.Where(g => g.Kind != GateKind.Start).OrderBy(g => g.Progress).ToList(); var r = new RaceSim(t, new VehicleTuning(), SurfaceTable.Default()); r.Restart(true);
            bool Cross(Gate g) { bool missed = false; for (int i = 0; i < 5; i++) r.Step(new VehicleInput(0, true, false)); Player.Place(r, g, 4); for (int i = 0; i < 25; i++) { r.Step(new VehicleInput(0, true, false)); missed |= r.Events.Missed; } return missed; }
            bool last = Cross(gates[gates.Count - 1]); Ok(last && r.Phase == RacePhase.Running, "the finish does not count without the checkpoints, and says so");
            // A car that is far from its route for 0.4 s is taken back: every wrong order gets a race of its own.
            r.Restart(true); bool second = Cross(gates[1]); Ok(second && r.CheckpointsHit == 0, "the second checkpoint does not count without the first"); r.Restart(true); bool first = Cross(gates[0]); Ok(!first && r.CheckpointsHit == 1, "the first one does"); for (int i = 1; i < gates.Count; i++) first |= Cross(gates[i]); Ok(!first && r.Phase == RacePhase.Finished, "all in order finish the race");
        }

        static void Noise(TrackData t)
        {
            Console.WriteLine("fuzz");
            var r = new RaceSim(t, new VehicleTuning(), SurfaceTable.Default()); var rnd = new Random(1); int bad = 0, falls = 0; double top = 0; int n = 0;
            var sw = Stopwatch.StartNew();
            for (int run = 0; run < 40; run++)
            {
                r.Restart(true); double st = 0; bool gas = true, brk = false;
                for (int i = 0; i < 2500; i++)
                {
                    if (rnd.Next(25) == 0) st = rnd.NextDouble() * 2 - 1; if (rnd.Next(60) == 0) gas = rnd.Next(5) != 0; if (rnd.Next(60) == 0) brk = rnd.Next(5) == 0;
                    r.Step(new VehicleInput(st, gas, brk)); n++;
                    var s = r.Car.S; top = Math.Max(top, s.Kmh);
                    if (r.Events.OutOfBounds) falls++;
                    if (!(s.P.Length < 1e6) || !(s.V.Length < 400) || !(s.W.Length < 80) || Math.Abs(s.Q.x * s.Q.x + s.Q.y * s.Q.y + s.Q.z * s.Q.z + s.Q.w * s.Q.w - 1) > 1e-6) { bad++; break; }
                }
            }
            Ok(bad == 0, $"random driving never breaks the state (top {top:0} km/h, {falls} respawns, {sw.Elapsed.TotalMilliseconds * 1000 / n:0.0} us per tick)");
        }

        static void DM_()
        {
            Console.WriteLine("maths"); double e1 = 0, e2 = 0, e3 = 0, e4 = 0; var r = new Random(3);
            for (int i = 0; i < 200000; i++)
            {
                double x = (r.NextDouble() - 0.5) * 60; DM.SinCos(x, out double s, out double c); e1 = Math.Max(e1, Math.Max(Math.Abs(s - Math.Sin(x)), Math.Abs(c - Math.Cos(x))));
                double y = (r.NextDouble() - 0.5) * 8, z = (r.NextDouble() - 0.5) * 8; e2 = Math.Max(e2, Math.Abs(DM.Atan2(y, z) - Math.Atan2(y, z)));
                e3 = Math.Max(e3, Math.Abs(DM.Exp(y) / Math.Exp(y) - 1)); double b = r.NextDouble() * 20 + 0.01; e4 = Math.Max(e4, Math.Abs(DM.Pow(b, z * 0.4) / Math.Pow(b, z * 0.4) - 1));
            }
            Ok(e1 < 1e-9 && e2 < 1e-9 && e3 < 1e-9 && e4 < 1e-9, $"own trigonometry matches the library (sin {e1:0.0e0}, atan2 {e2:0.0e0}, exp {e3:0.0e0}, pow {e4:0.0e0})");
            int wrong = 0; for (int i = 0; i < 400000; i++) { float f = BitConverter.Int32BitsToSingle(r.Next() ^ (r.Next(2) << 31)); if (i % 2 == 0) f = (float)((r.NextDouble() - 0.5) * Math.Pow(10, r.Next(-8, 5))); if (float.IsNaN(f) || Math.Abs(f) > 65500) continue; if (MeshPacker.Half(f) != BitConverter.HalfToUInt16Bits((Half)f)) wrong++; }
            Ok(wrong == 0, $"own half precision conversion matches the library ({wrong} differ)");
        }

        static TrackData Flat(Action<TrackBuilder> d) => new TrackBuilder(new TrackInfo { Id = "flat", Name = "flat", Design = d }).Build();

        static void Walls()
        {
            Console.WriteLine("walls");
            var t = Flat(b => { var r = b.Road("main", new V3(0, 10, 0), 0); r.Width(20).Now().Edges(EdgeDef.Wall()).Straight(20).Start().Straight(900).Finish().Straight(20); });
            foreach (double ang in new[] { 5.0, 15, 30, 60, 90 })
            {
                foreach (double kmh in new[] { 150.0, 300 })
                {
                    var car = new VehicleSim(t.NewWorld(), new VehicleTuning(), SurfaceTable.Default());
                    car.Reset(new Pose(new V3(0, 10 + car.T.RideHeight, 200), Qd.FromYawPitchRoll(ang * DM.DEG, 0, 0)), kmh / 3.6);
                    double vmin = 1e9; bool flip = false, outside = false; int k = 0;
                    for (int i = 0; i < 260; i++) { car.Step(new VehicleInput(0, true, false)); if (car.S.WallTicks > 0) k++; vmin = Math.Min(vmin, car.S.Kmh); if (car.S.Q.Up.y < 0.4) flip = true; if (Math.Abs(car.S.P.x) > 10.2) outside = true; }
                    double hd = DM.Atan2(car.S.V.x, car.S.V.z) * DM.RAD2DEG;
                    Ok(!flip && !outside && !(car.S.P.y < 9), $"{kmh:0} km/h into a wall at {ang:0} deg: lowest speed {vmin:0}, after 2.6 s {car.S.Kmh:0} km/h heading {hd:0}, contact ticks {k}");
                }
            }
        }

        static void Rest()
        {
            Console.WriteLine("slopes");
            foreach (double p in new[] { 10.0, 25, -25 })
            {
                var t = Flat(b => { var r = b.Road("main", new V3(0, 200, 0), 0, p); r.Width(20).Now().Straight(20).Start().Straight(400).Finish().Straight(20); });
                var car = new VehicleSim(t.NewWorld(), new VehicleTuning(), SurfaceTable.Default());
                var at = t.Roads[0].At(200); car.Reset(new Pose(at.p + at.q.Up * car.T.RideHeight, at.q), 0);
                for (int i = 0; i < 300; i++) car.Step(new VehicleInput(0, true, false));
                Ok(car.S.V.y * p > 0 && car.S.Kmh > 60, $"pulls away on {p:0} degrees ({car.S.Kmh:0} km/h after 3 s)");
                car.Reset(new Pose(at.p + at.q.Up * car.T.RideHeight, at.q), 0);
                for (int i = 0; i < 300; i++) car.Step(new VehicleInput(0, false, true));
                Ok(car.S.Kmh < 160, $"reverses on {p:0} degrees ({car.S.Kmh:0} km/h after 3 s)");
            }
        }

        static void LoopHold()
        {
            Console.WriteLine("loops");
            var t = Flat(b => { var r = b.Road("main", new V3(0, 10, 0), 0); r.Width(14).Now().Straight(20).Start().Straight(40).Loop(13, 40, 17).Straight(200).Finish().Straight(20); });
            double min = 0;
            for (double kmh = 120; kmh < 300; kmh += 10)
            {
                var r = new RaceSim(t, new VehicleTuning(), SurfaceTable.Default()); r.Restart(true);
                var line = Line.Create(t, t.Routes[0]);  var d = new Driver(line); d.Reset();
                r.Car.S.V = r.Car.S.Q.Forward * (kmh / 3.6); bool ok = false;
                for (int i = 0; i < 1500 && r.Respawns == 0; i++) { r.Step(d.Drive(r.Car.S)); if (r.Phase == RacePhase.Finished) { ok = true; break; } }
                if (ok) { min = kmh; break; }
            }
            Ok(min > 0 && min < 260, $"slowest entry that completes a 13 m loop under power: {min:0} km/h");
        }
    }
}
