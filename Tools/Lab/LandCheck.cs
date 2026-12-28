using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Overcrest.Core;

namespace Overcrest.Lab
{
    /// <summary>landcheck TRACK : is the ground without gaps, does the mesh keep to its shape, and do wheels roll smoothly over it?</summary>
    public static class LandCheck
    {
        public static int Run(string[] a)
        {
            if (a[0] == "roll") return Roll(a.Length > 1 ? double.Parse(a[1]) : 250); var info = Report.Find(a[0]); var t = new TrackBuilder(info).Build(null); var g = t.Ground; if (g == null) { Console.WriteLine("no land"); return 1; }
            var set = new MeshSet(); var col = new CollisionMesh.Builder(); var v = info; double x0 = t.Min.x - 80, x1 = t.Max.x + 80, z0 = t.Min.z - 80, z1 = t.Max.z + 80; var sw = Stopwatch.StartNew();
            g.Mesh(set, col, x0, z0, x1, z1, null, null); long ms = sw.ElapsedMilliseconds; Console.WriteLine($"{info.Id}: ground {x1 - x0:0} x {z1 - z0:0} m in {ms} ms, {set.Parts.Sum(p => p.Idx.Count / 3)} triangles, {set.Parts.Sum(p => p.VertexCount)} vertices, {set.Parts.Count} parts, {col.Count} collision triangles");
            Console.WriteLine("  " + string.Join("  ", set.Parts.GroupBy(p => p.Material).OrderByDescending(p => p.Sum(q => q.Idx.Count)).Select(p => $"{p.Key} {p.Sum(q => q.Idx.Count / 3)}")));
            var mesh = col.Build(); int N = a.Length > 1 ? int.Parse(a[1]) : 400000, W = 4; var gaps = new List<string>[W]; var err = new List<double>[W]; var bad = new List<string>[W]; var tilt = new List<double>[W];
            var whole = Report.Dress(info);
            Parallel.For(0, W, k =>
            {
                var world = new CollisionWorld(mesh); var full = whole.NewWorld(); var r = new Rng(17 + k * 101); gaps[k] = new List<string>(); err[k] = new List<double>(); bad[k] = new List<string>(); tilt[k] = new List<double>();
                for (int i = 0; i < N / W; i++)
                {
                    double x = r.Range(x0 + 2, x1 - 2), z = r.Range(z0 + 2, z1 - 2); if (!world.Raycast(new V3(x, 400, z), -V3.Up, 900, out RayHit h)) { /* banks of earth belong to the road; a slit narrower than a wheel, as behind the rim of a steep wall, is no gap */ bool Has(double dx, double dz) => full.Raycast(new V3(x + dx, 400, z + dz), -V3.Up, 900, out _); if (!Has(0, 0) && !(Has(0.3, 0) && Has(-0.3, 0)) && !(Has(0, 0.3) && Has(0, -0.3))) gaps[k].Add($"({x:0.0}, {z:0.0})"); continue; }
                    var top = g.Top(x, z); double y = g.At(x, z); if (h.P.y > y + 0.5) { foreach (var s in g.Sheets) if (s.Thick > 0 && s.Area.Has(x, z)) { y = g.Height(s, x, z); break; } }
                    double e = h.P.y - y; if (Math.Abs(e) > 0.25) { double near = 1e9; foreach (var s in g.Sheets) if (s.Area != null) near = Math.Min(near, Math.Abs(s.Area.Outside(x, z) > 0 ? s.Area.Outside(x, z) : s.Area.Depth(x, z))); if (near < 0.05) continue; bad[k].Add($"({x:0.0}, {z:0.0}) {e:0.00} m, {near:0.00} m from an edge, {h.Surface}"); }
                    err[k].Add(Math.Abs(e)); tilt[k].Add(Math.Acos(Math.Min(1, V3.Dot(h.N, g.NormalAt(x, z)))) * DM.RAD2DEG);
                }
            });
            var all = err.SelectMany(q => q).OrderBy(q => q).ToArray(); var ti = tilt.SelectMany(q => q).OrderBy(q => q).ToArray(); double P(double[] q, double p) => q[(int)Math.Min(q.Length - 1, p * q.Length)];
            Console.WriteLine($"  gaps: {gaps.Sum(q => q.Count)} of {N} rays {string.Join(" ", gaps.SelectMany(q => q).Take(14))}"); Console.WriteLine($"  height error: half {P(all, 0.5) * 1000:0.0} mm, 99 % {P(all, 0.99) * 1000:0.0} mm, 99.9 % {P(all, 0.999) * 1000:0.0} mm, worst {all[^1] * 1000:0} mm; slope error: half {P(ti, 0.5):0.00}, 99 % {P(ti, 0.99):0.00}, 99.9 % {P(ti, 0.999):0.0} degrees");
            Console.WriteLine($"  more than 25 cm off: {bad.Sum(q => q.Count)}  {string.Join("  ", bad.SelectMany(q => q).Take(8))}");
            foreach (bool soft in new[] { true, false })
            {
                if (!soft) Array.Clear(mesh.Bent, 0, mesh.Bent.Length); string line = soft ? "  shake of the car on curved triangles:" : "  on flat triangles:                   ";
                foreach (double kmh in new[] { 150.0, 250, 350, 450 }) { Shake(g, mesh, kmh, x0, z0, x1, z1, out double rms, out double peak); line += $"  {kmh:0} km/h {rms:0.00} (peak {peak:0.0}) m/s2"; } Console.WriteLine(line);
            }
            return gaps.Sum(q => q.Count) == 0 ? 0 : 1;
        }

        /// <summary>
        /// cut TRACK x0 z0 x1 z1 [every] : a section through the finished track: every surface that a ray from above meets, from top to bottom,
        /// with its material and its slope along the line.
        /// </summary>
        public static int Cut(string[] a)
        {
            double D(int i) => double.Parse(a[i], System.Globalization.CultureInfo.InvariantCulture); var t = Report.Dress(Report.Find(a[0])); var w = t.NewWorld(); V3 p0 = new V3(D(1), 0, D(2)), p1 = new V3(D(3), 0, D(4)), dir = p1 - p0; double len = dir.Length, every = a.Length > 5 ? D(5) : len / 40; dir = dir.Normalized;
            for (double d = 0; d <= len + 1e-6; d += every)
            {
                V3 p = p0 + dir * d; string row = $"{d,6:0.0}  x {p.x,7:0.0} z {p.z,7:0.0} "; if (t.Ground != null) row += $"before the roads {t.Ground.Natural(p.x, p.z),7:0.00}, top {t.Ground.At(p.x, p.z),7:0.00} "; double y = 400;
                for (int k = 0; k < 5; k++) { if (!w.Raycast(new V3(p.x, y, p.z), -V3.Up, 900, out RayHit h)) break; V3 n = h.N; double slope = n.y > 0.01 ? -V3.Dot(n, dir) / n.y : 99; row += $"| {h.P.y,7:0.00} {h.Surface,-8} {Math.Atan(slope) * 57.3,4:0}\u00b0 "; y = h.P.y - 0.6; }
                Console.WriteLine(row);
            }
            return 0;
        }

        /// <summary>landcheck roll KMH : one straight run over a smooth hill, tick by tick.</summary>
        public static int Roll(double kmh)
        {
            var info = new TrackInfo { Id = "roll", Name = "Roll", Theme = 6, Design = b => { var gr = b.Stadium(400, 400); gr.Hill(0, 0, 160, 160, 14); var rd = b.Road("main", new V3(-300, 0, -300), 0); rd.Land().Follow().Straight(20).Start().Straight(40).Finish().Straight(20); b.Route("main", (rd, 20, rd.Length)); } };
            var t = new TrackBuilder(info).Build(null); var g = t.Ground; var set = new MeshSet(); var col = new CollisionMesh.Builder(); g.Mesh(set, col, -390, -390, 390, 390, null, null); var mesh = col.Build(); Console.WriteLine($"{col.Count} triangles");
            for (int i = 0; i < mesh.Surface.Length; i++) if (mesh.Surface[i] == (byte)Surf.Grass) mesh.Surface[i] = (byte)Surf.Asphalt; var bent = (byte[])mesh.Bent.Clone();
            foreach (bool soft in new[] { true, false }) { if (!soft) Array.Clear(mesh.Bent, 0, mesh.Bent.Length); string line = soft ? "  shake on curved triangles:" : "  shake on flat triangles:  "; foreach (double v in new[] { 150.0, 250, 350, 450 }) { Shake(g, mesh, v, -200, -200, 200, 200, out double rms, out double peak); line += $"  {v:0} km/h {rms:0.00} (peak {peak:0.0}) m/s2"; } Console.WriteLine(line); } bent.CopyTo(mesh.Bent, 0);
            var sim = new VehicleSim(new CollisionWorld(mesh), new VehicleTuning(), SurfaceTable.Default()); double x = 10, z = -250; V3 f = V3.Forward; sim.Reset(new Pose(new V3(x, g.At(x, z) + sim.T.RideHeight, z), Qd.Look(f, V3.Up)), 0); sim.S.V = f * (kmh / 3.6); double last = 0;
            for (int i = 0; i < 300; i++) { sim.Step(new VehicleInput(0, true, false)); double a = (sim.S.V.y - last) * 100; last = sim.S.V.y; if (i % 4 == 0 && i > 60 && i < 260) Console.WriteLine($"{i,4} z {sim.S.P.z,7:0.0} h {sim.S.P.y - g.At(sim.S.P.x, sim.S.P.z),6:0.000} vy {sim.S.V.y,7:0.00} ay {a,7:0.0} air {sim.S.AirTicks} pitch {Math.Asin(sim.S.Q.Forward.y) * DM.RAD2DEG,6:0.00} comp {sim.S.W0.Length:0.000} {sim.S.W1.Length:0.000} {sim.S.W2.Length:0.000} {sim.S.W3.Length:0.000}"); }
            return 0;
        }

        /// <summary>Rolls straight across the land from many places. What is left of the vertical acceleration after a tenth of a second of averaging is shake.</summary>
        private static void Shake(Ground g, CollisionMesh mesh, double kmh, double x0, double z0, double x1, double z1, out double rms, out double peak)
        {
            var all = new List<double>[48];
            Parallel.For(0, all.Length, new ParallelOptions { MaxDegreeOfParallelism = 4 }, k =>
            {
                var r = new Rng(900 + k * 7); all[k] = new List<double>(); var sim = new VehicleSim(new CollisionWorld(mesh), new VehicleTuning(), SurfaceTable.Default()); double x = r.Range(DM.Lerp(x0, x1, 0.2), DM.Lerp(x0, x1, 0.8)), z = r.Range(DM.Lerp(z0, z1, 0.2), DM.Lerp(z0, z1, 0.8)), yaw = r.Range(0, DM.TAU);
                V3 up = g.NormalAt(x, z), f = V3.Reject(new V3(DM.Sin(yaw), 0, DM.Cos(yaw)), up).Normalized; sim.Reset(new Pose(new V3(x, g.At(x, z), z) + up * sim.T.RideHeight, Qd.Look(f, up)), 0); sim.S.V = f * (kmh / 3.6); var vy = new List<double>(); var ground = new List<bool>();
                for (int i = 0; i < 260; i++) { sim.Step(new VehicleInput(0, true, false)); vy.Add(sim.S.V.y); ground.Add(sim.S.AirTicks == 0); if (sim.S.P.x < x0 + 5 || sim.S.P.x > x1 - 5 || sim.S.P.z < z0 + 5 || sim.S.P.z > z1 - 5) break; }
                for (int i = 25; i + 6 < vy.Count; i++) { bool ok = true; for (int j = -7; j <= 5; j++) ok &= ground[i + j]; if (!ok) continue; double a = (vy[i] - vy[i - 1]) * 100, m = (vy[i + 5] - vy[i - 6]) * 100 / 11; all[k].Add(Math.Abs(a - m)); }
            });
            var q = all.SelectMany(v => v).OrderBy(v => v).ToArray(); rms = q.Length == 0 ? 0 : Math.Sqrt(q.Average(v => v * v)); peak = q.Length == 0 ? 0 : q[(int)(q.Length * 0.995)];
        }
    }
}
