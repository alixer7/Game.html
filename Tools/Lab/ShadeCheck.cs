using System;
using System.Collections.Generic;
using System.Linq;
using Overcrest.Core;

namespace Overcrest.Lab
{
    /// <summary>
    /// shade [track...]: is the ground still shaded where it was? Traces the light exactly, from points beside every road to the sun, against
    /// all triangles of the ground and against those that GroundShade has kept for the shadow maps.
    /// </summary>
    public static class ShadeCheck
    {
        sealed class Net
        {
            const double Cell = 6; readonly Dictionary<(int, int), List<int>> _cells = new Dictionary<(int, int), List<int>>(); readonly List<(V3 a, V3 b, V3 c, string who)> _tris = new List<(V3, V3, V3, string)>(); readonly V3 _u, _v, _s; public int Count => _tris.Count;
            public Net(V3 sun, IEnumerable<PackedMesh> meshes)
            {
                _s = sun; _u = V3.Cross(V3.Up, sun).Normalized; _v = V3.Cross(sun, _u);
                foreach (var m in meshes) for (int t = 0; t < m.Indices.Length; t += 3)
                {
                    ref var p = ref m.Vertices[m.Indices[t]]; ref var q = ref m.Vertices[m.Indices[t + 1]]; ref var r = ref m.Vertices[m.Indices[t + 2]]; V3 a = V(p.Position), b = V(q.Position), c = V(r.Position);
                    var n = V3.Cross(b - a, c - a); double side = n.x * (p.NormalX + q.NormalX + r.NormalX) + n.y * (p.NormalY + q.NormalY + r.NormalY) + n.z * (p.NormalZ + q.NormalZ + r.NormalZ); if (V3.Dot(n, sun) * (side < 0 ? -1 : 1) <= 0) continue;
                    int id = _tris.Count; _tris.Add((a, b, c, m.Material.ToString())); double u0 = Math.Min(U(a), Math.Min(U(b), U(c))), u1 = Math.Max(U(a), Math.Max(U(b), U(c))), v0 = Math.Min(W(a), Math.Min(W(b), W(c))), v1 = Math.Max(W(a), Math.Max(W(b), W(c)));
                    for (int i = (int)Math.Floor(u0 / Cell); i <= (int)Math.Floor(u1 / Cell); i++) for (int j = (int)Math.Floor(v0 / Cell); j <= (int)Math.Floor(v1 / Cell); j++) { if (!_cells.TryGetValue((i, j), out var l)) _cells[(i, j)] = l = new List<int>(); l.Add(id); }
                }
            }
            static V3 V(F3 f) => new V3(f.x, f.y, f.z); double U(V3 p) => V3.Dot(p, _u); double W(V3 p) => V3.Dot(p, _v);
            /// <summary>Distance to the nearest triangle between the point and the sun, 0 if there is none.</summary>
            public double Hit(V3 p, out string who, out V3 where)
            {
                who = null; where = default; double best = 0; if (!_cells.TryGetValue(((int)Math.Floor(U(p) / Cell), (int)Math.Floor(W(p) / Cell)), out var l)) return 0;
                foreach (int i in l)
                {
                    var t = _tris[i]; V3 e = t.b - t.a, f = t.c - t.a, h = V3.Cross(_s, f); double det = V3.Dot(e, h); if (Math.Abs(det) < 1e-12) continue; V3 o = p - t.a; double u = V3.Dot(o, h) / det; if (u < 0 || u > 1) continue; V3 q = V3.Cross(o, e); double v = V3.Dot(_s, q) / det; if (v < 0 || u + v > 1) continue;
                    double d = V3.Dot(f, q) / det; if (d > 0.25 && (best == 0 || d < best)) { best = d; who = t.who; where = p + _s * d; }
                }
                return best;
            }
        }

        public static int Run(string[] a)
        {
            foreach (var info in Campaign.Tracks.Where(t => a.Length == 0 || a.Contains(t.Id)))
            {
                var th = Theme.For(info); var d = new TrackBuilder(info).Build(new Scenery(th)); var all = MeshPacker.Pack(d.Mesh, m => th.Material(m).Transparent); int n0 = all.Count;
                bool Ground(PackedMesh m) { var k = th.Material(m.Material); return !m.Detail && k.CastShadows && !k.Transparent && (k.Shader == "Overcrest/Road" || k.Shader == "Overcrest/Terrain"); }
                V3 sun = th.Env.SunDir; var ground = all.Where(Ground).ToList(); var before = new Net(sun, ground); GroundShade.Split(all, th); var after = new Net(sun, all.Where(m => m.Shade == Shade.Only || m.Shade == Shade.Both && Ground(m)));
                var world = new CollisionWorld(d.Collision); int points = 0, dark = 0, lost = 0, gained = 0, near = 0; var told = new List<string>();
                if (a.Contains("where")) foreach (var road in d.Roads)
                {
                    // Where the middle of the road lies in the shade of the ground.
                    string line = "    " + road.Name + ":"; double from = -1; for (int i = 0; i < road.Nodes.Count; i++) { var nd = road.Nodes[i]; double h = after.Hit(nd.Point(0, 0.15), out _, out V3 at); if (h > 0 && from < 0) { from = nd.S; line += $" {nd.S:0}"; } if ((h == 0 || i == road.Nodes.Count - 1) && from >= 0) { from = -1; line += $"..{nd.S:0}"; } } Console.WriteLine(line);
                }
                foreach (var road in d.Roads) for (int i = 0; i < road.Nodes.Count; i += 3) foreach (double x in new[] { -18.0, -12, -7, -3, 0, 3, 7, 12, 18 })
                {
                    var nd = road.Nodes[i]; if (x < -nd.WL || x > nd.WR || !world.Raycast(nd.Point(x, 2.5), -nd.U, 5, out RayHit floor)) continue; V3 p = floor.P + nd.U * 0.1;
                    double h0 = before.Hit(p, out string w0, out V3 at), h1 = after.Hit(p, out _, out _); points++; if (h0 > 0) { dark++; if (h0 < 12) near++; } if (h0 > 0 != h1 > 0) { if (h0 > 0) lost++; else gained++; if (h0 > 0 && told.Count < 6) told.Add($"      {road.Name} s {nd.S:0} x {x:0}: shaded by {w0} {h0:0.0} m away at {at.x:0},{at.y:0.0},{at.z:0}"); }
                }
                Console.WriteLine($"{info.Id,-16} triangles facing the sun {before.Count / 1000.0,6:0.0} k, kept {after.Count / 1000.0,6:0.0} k; {points} points, {dark} in the shade of the ground ({near} of something nearer than 12 m), {lost} no longer, {gained} now"); foreach (string s in told) Console.WriteLine(s);
            }
            return 0;
        }
    }
}
