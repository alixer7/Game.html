using System;
using System.Linq;
using Overcrest.Core;

namespace Overcrest.Lab
{
    /// <summary>
    /// gates [track...]: every checkpoint with the space it leaves and the space there is. On open land people pass beside a gate that is narrower than
    /// the ground they can drive on: "free" is how far a car could go to either side before water, a drop, a wall, a stone or a slope stops it.
    /// A star marks gates on open land that could be at least four metres wider and are narrower than 36.
    /// </summary>
    internal static class Gates
    {
        public static int Run(string[] a)
        {
            foreach (var info in Campaign.Tracks.Where(t => a.Length == 0 || a.Contains(t.Id)))
            {
                var t = Report.Dress(info); var w = t.NewWorld(); Console.WriteLine($"{info.Id}");
                foreach (var g in t.Gates.Where(q => q.Kind != GateKind.Start).OrderBy(q => q.Progress))
                {
                    double l = Free(w, g, -1), r = Free(w, g, 1); bool open = g.Left > 0, star = open && (g.Left < Math.Min(36, l - 4) || g.Right < Math.Min(36, r - 4));
                    Console.WriteLine($"  {(g.Kind == GateKind.Finish ? "finish" : "cp " + (g.Group + 1)),-7} {g.Road.Name,-6} s {g.S,6:0} d {g.Progress,6:0}  {(open ? $"open {g.Left,3:0} | {g.Right,3:0}" : $"road   {g.Wide,3:0}  ")}   free {l,3:0} | {r,3:0} {(star ? "*" : "")}  x {g.Pose.p.x,6:0} z {g.Pose.p.z,6:0}  {g.Planned:0} km/h, start {g.Launch:0}");
                }
                // a post of a wide gate may stand in the way of another part of the track: how near do the stored lines come to it?
                for (int k = 0; k < t.Routes.Count; k++)
                {
                    var line = Best.Load(t, info.Id, k, out _); if (line == null) continue; var run = Driver.Run(Grade.Fresh(t), line, new Driver(line), 150, true); var near = new System.Collections.Generic.Dictionary<string, (double far, double at)>();
                    for (int i = 0; i < run.Trace.Count; i++) foreach (var g in t.Gates) if (g.Left > 0) foreach (double x in new[] { -g.Left, g.Right })
                                {
                                    V3 q = g.Pose.p + g.Pose.q.Right * x - run.Trace[i].P; double far = Math.Sqrt(q.x * q.x + q.z * q.z); if (far > 7 || Math.Abs(q.y) > 5) continue;
                                    string id = $"{(g.Kind == GateKind.Finish ? "finish" : "cp " + (g.Group + 1))} {(x < 0 ? "left" : "right")} post"; if (!near.TryGetValue(id, out var was) || far < was.far) near[id] = (far, run.TraceDist[i]);
                                }
                    foreach (var n in near) Console.WriteLine($"  !! {n.Key}: the line passes {n.Value.far:0.0} m from it at {n.Value.at:0} m");
                }
            }
            return 0;
        }

        private static double Free(CollisionWorld w, Gate g, int side)
        {
            V3 right = g.Pose.q.Right * side, up = V3.Up; bool First(double x, double y, out RayHit h) => w.Raycast(g.Pose.p + right * x + up * (y + 3), -up, 7, out h);
            if (!First(0, 0, out RayHit last)) return 0; double y0 = last.P.y - g.Pose.p.y;
            for (int x = 1; x <= 60; x++)
            {
                double post = side < 0 ? g.Left : g.Right; if (post > 0 && Math.Abs(x - post) < 1.6) continue;
                if (!First(x, y0, out RayHit h) || h.Surface == Surf.Deep || h.Surface == Surf.Wild || h.Surface == Surf.Barrier || h.N.y < 0.75) return x - 1;
                V3 from = last.P + up * 0.9, to = h.P + up * 0.9, way = to - from; double len = way.Length; if (w.Raycast(from, way / len, len, out RayHit o) && o.FaceN.y < 0.6 && !(post > 0 && Math.Abs(x - post) < 4)) return x - 1;
                last = h; y0 = h.P.y - g.Pose.p.y;
            }
            return 60;
        }
    }
}
