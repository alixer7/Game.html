using System;
using System.Globalization;
using System.Linq;
using Overcrest.Core;

namespace Overcrest.Lab
{
    /// <summary>
    /// coast TRACK CHECKPOINT KM/H [steer -1..1] [until metre] [every ticks]: full throttle from a checkpoint with the wheel held where it is. steer "f": the wheel
    /// follows the direction of the road, gently, like somebody who only looks ahead. Shows what the shape of a road does to a car by itself.
    /// </summary>
    public static class Coast
    {
        public static int Run(string[] a)
        {
            double Num(int i, double d) => a.Length > i ? double.Parse(a[i], CultureInfo.InvariantCulture) : d; var info = Report.Find(a[0]); var t = Report.Dress(info); var gates = t.Gates.Where(g => g.Kind == GateKind.Checkpoint).GroupBy(g => g.Group).Select(g => g.OrderBy(q => q.Progress).First()).OrderBy(g => g.Progress).ToList();
            bool follow = a.Length > 3 && a[3] == "f"; double steer = follow ? 0 : Num(3, 0), until = Num(4, 1e9); int every = (int)Num(5, 10); var race = Grade.Fresh(t); race.StartAt(gates[int.Parse(a[1]) - 1], Num(2, 200)); double low = 999; string C(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);
            for (int k = 0; k < 4000; k++)
            {
                ref var c = ref race.Car.S; var pos = race.Tracker.Position; var road = t.Routes[pos.Route].Legs[pos.Leg].Road; double s = pos.S; var n = road.Sample(Math.Min(s + (follow ? Math.Max(8, c.V.Length * 0.22) : 0), road.Length)); var here = road.Sample(s); V3 e = c.P - here.P; V3 f = new V3(V3.Dot(e, here.R), V3.Dot(e, here.U), 0);
                if (follow) { V3 v = c.V.Length > 5 ? c.V.Normalized : c.Q.Forward; steer = DM.Clamp(V3.Dot(n.T, V3.Cross(c.Q.Up, v)) * 2.2 - f.x * 0.012, -0.6, 0.6); }
                if (k % every == 0) Console.WriteLine(C($"{k * 0.01,5:0.00} s {race.Tracker.Position.Distance,6:0} m {c.Kmh,4:0} km/h  beside the middle {f.x,6:0.0} above {f.y,5:0.0}  up {c.Q.Up.y,5:0.00} wheels {c.Ground,4:0.0} slip {c.Slip * 57.3,5:0} steer {steer,5:0.00}"));
                var inp = new VehicleInput { Gas = true, Steer = (short)(steer * 32767) }; race.Step(inp); low = Math.Min(low, race.Car.S.Kmh);
                foreach (var h in race.Car.Events.Impacts) if (h.Speed > 2) Console.WriteLine(C($"        touches {h.Surface} at {h.Speed:0.0} m/s, beside the middle {V3.Dot(h.Point - here.P, here.R):0.0} above {V3.Dot(h.Point - here.P, here.U):0.0} along {V3.Dot(h.Point - here.P, here.T):0.0}, normal {V3.Dot(h.Normal, here.R):0.00} {V3.Dot(h.Normal, here.U):0.00} {V3.Dot(h.Normal, here.T):0.00}"));
                if (race.Respawns > 0 || race.Events.OutOfBounds) { Console.WriteLine(C($"lost at {race.Tracker.Position.Distance:0} m")); return 1; } if (race.Tracker.Position.Distance > until || race.Phase == RacePhase.Finished) break;
            }
            Console.WriteLine(C($"at {race.Tracker.Position.Distance:0} m after {race.Tick * 0.01:0.00} s, slowest {low:0} km/h")); return 0;
        }
    }
}
