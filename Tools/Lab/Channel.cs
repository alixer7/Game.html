using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Overcrest.Core;

namespace Overcrest.Lab
{
    /// <summary>
    /// channel [surface]: which shape of a channel with two walls lets a car through a bend by itself? Builds one bend in many shapes, sends cars through it
    /// that only look ahead or do not steer at all, and lists the shapes that carry all of them, calmest first.
    /// </summary>
    public static class Channel
    {
        private struct Shape { public double Floor, Radius, Angle, Bank, Ease, R; public bool Lead; public override string ToString() => FormattableString.Invariant($"floor {Floor,3:0.0} wall {Radius,2:0} m {Angle,2:0} deg  bank {(Lead ? "lead" : "with")} {Bank,2:0}  ease {Ease,3:0}  R {R,3:0}"); }

        private static TrackData Make(Shape q, Surf s, double deg)
        {
            return new TrackBuilder(new TrackInfo { Id = "channel", Name = "Channel", Design = b =>
            {
                var wall = EdgeDef.Quarter(q.Radius, q.Angle, 3, s).With(EdgeKind.Glass, 1.6); var r = b.Road("a", new V3(0, 90, 0), 0); r.Width(16).Now().Straight(10).Start().Straight(20).Slope(-4, 200).Straight(20).CP().Straight(10).Lanes(new LaneDef(s, 1)).Width(q.Floor).Edges(wall, wall).Straight(56);
                if (q.Lead) r.Balanced(250, q.Bank, -3, q.Ease, deg, q.R); else r.Compound(q.Bank, -3, q.Ease, deg, q.R);
                r.Straight(70).Finish().Straight(100); b.Route("main", (r, 10, r.Length));
            } }).Build();
        }

        /// <summary>Speed at the end, lowest speed on the way, share of the time without contact; NaN when the car does not get through.</summary>
        private static (double end, double low, double air) Send(TrackData t, double kmh, bool look)
        {
            var race = Grade.Fresh(t); race.StartAt(t.Gates.First(g => g.Kind == GateKind.Checkpoint), kmh); double steer = 0, low = 999; int air = 0, n = 0; var road = t.Roads[0];
            for (int k = 0; k < 3000; k++)
            {
                ref var c = ref race.Car.S; double s = race.Tracker.Position.S; if (look) { var a = road.Sample(Math.Min(s + Math.Max(8, c.V.Length * 0.22), road.Length)); V3 v = c.V.Length > 5 ? c.V.Normalized : c.Q.Forward; steer = DM.Clamp(V3.Dot(a.T, V3.Cross(c.Q.Up, v)) * 2.2, -0.6, 0.6); }
                race.Step(new VehicleInput(steer, true, false)); low = Math.Min(low, race.Car.S.Kmh); if (race.Car.S.Ground < 0.3) air++; n++;
                if (race.Phase == RacePhase.Finished) return (race.Car.S.Kmh, low, air / (double)n); if (race.Respawns > 0 || race.Events.OutOfBounds || low < 40) break;
            }
            return (double.NaN, low, 1);
        }

        public static int Run(string[] a)
        {
            var s = a.Length > 0 ? Enum.Parse<Surf>(a[0]) : Surf.Ice; double deg = a.Length > 1 ? double.Parse(a[1], CultureInfo.InvariantCulture) : 140; var all = new List<Shape>();
            foreach (double f in new[] { 2.6, 5, 9 }) foreach (double w in new[] { 6.0, 9, 13 }) foreach (double g in new[] { 70.0, 88 }) foreach (double e in new[] { 60.0, 100 }) foreach (double r in new[] { 85.0, 110 }) foreach (var (bank, lead) in new[] { (0.0, false), (24, false), (44, false), (24, true), (44, true) }) all.Add(new Shape { Floor = f, Radius = w, Angle = g, Ease = e, R = r, Bank = bank, Lead = lead });
            var res = new (int ok, double end, double low, double air)[all.Count]; var speeds = new[] { 180.0, 230, 280 };
            Parallel.For(0, all.Count, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i => { var t = Make(all[i], s, deg); foreach (double v in speeds) foreach (bool look in new[] { true, false }) { var q = Send(t, v, look); if (double.IsNaN(q.end)) continue; res[i].ok++; res[i].end += q.end - v; res[i].low += q.low - v; res[i].air += q.air; } });
            foreach (int i in Enumerable.Range(0, all.Count).OrderByDescending(i => res[i].ok).ThenBy(i => res[i].air / Math.Max(1, res[i].ok) * 100 - res[i].low / Math.Max(1, res[i].ok)).Take(a.Length > 2 ? int.Parse(a[2]) : 24)) { double n = Math.Max(1, res[i].ok); Console.WriteLine(FormattableString.Invariant($"{all[i]}   {res[i].ok}/6 through, speed {res[i].end / n,4:+0;-0} lowest {res[i].low / n,4:+0;-0} km/h, in the air {res[i].air / n * 100,3:0} %")); }
            return 0;
        }
    }
}
