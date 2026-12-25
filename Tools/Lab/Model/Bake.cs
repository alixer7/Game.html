using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Overcrest.Core;

namespace Overcrest.Lab
{
    /// <summary>Ambient shading for models: how much of the surroundings every vertex sees.</summary>
    public static class Bake
    {
        public static CollisionMesh Mesh(params (MeshSet m, Pose p)[] parts)
        {
            var b = new CollisionMesh.Builder(); foreach (var (m, p) in parts) foreach (var q in m.Parts) for (int i = 0; i < q.Idx.Count; i += 3) b.Tri(p.TransformPoint((V3)q.Pos[q.Idx[i]]), p.TransformPoint((V3)q.Pos[q.Idx[i + 1]]), p.TransformPoint((V3)q.Pos[q.Idx[i + 2]]), Surf.Barrier); return b.Build();
        }

        /// <summary>Even directions over a hemisphere, cosine weighted.</summary>
        public static V3[] Hemisphere(int n) { var d = new V3[n]; for (int i = 0; i < n; i++) { double u = (i + 0.5) / n, r = Math.Sqrt(u), a = i * 2.39996322973; d[i] = new V3(r * Math.Cos(a), Math.Sqrt(1 - u), r * Math.Sin(a)); } return d; }

        public static V3 Around(V3 n, V3 d, double spin) { V3 t = V3.Cross(Math.Abs(n.y) < 0.9 ? V3.Up : V3.Right, n).Normalized, b = V3.Cross(n, t); double s = Math.Sin(spin), c = Math.Cos(spin); double x = d.x * c - d.z * s, z = d.x * s + d.z * c; return t * x + n * d.y + b * z; }

        /// <summary>Writes occlusion into the vertex colour's alpha. ground is the height of the road below the model, NaN for none.</summary>
        public static void Ao(MeshSet m, CollisionMesh occ, double ground, double reach, int rays, double power = 1)
        {
            var dirs = Hemisphere(rays); foreach (var p in m.Parts)
            {
                Parallel.For(0, p.Pos.Count, () => new int[256], (i, st, stack) =>
                {
                    V3 n = (V3)p.Nrm[i], o = (V3)p.Pos[i] + n * 0.004; double open = 0; double spin = (i * 0.754877) % 1 * 6.2831853;
                    foreach (var d0 in dirs)
                    {
                        V3 d = Around(n, d0, spin); double v = 1; if (occ.Raycast(o, d, reach, stack, out int tri, out double t, out _, out _, false, true)) v = DM.Clamp01(t / reach) * 0.35;
                        if (!double.IsNaN(ground) && d.y < 0) { double g = (ground - o.y) / d.y; if (g > 0) { V3 h = o + d * g; double inside = Math.Max(Math.Abs(h.x) - 0.95, Math.Abs(h.z) - 2.1); v *= DM.Lerp(0.08, 1, DM.Smooth((inside + 0.15) / 0.9)); } }
                        open += v;
                    }
                    var c = p.Col[i]; p.Col[i] = new C32(c.r, c.g, c.b, (byte)Math.Round(255 * Math.Pow(DM.Clamp01(open / dirs.Length * 1.06), power))); return stack;
                }, _ => { });
            }
        }

        /// <summary>Removes triangles whose corners are all buried, then the vertices nobody uses.</summary>
        public static void Prune(MeshSet m, int dark)
        {
            foreach (var p in m.Parts)
            {
                var ix = new List<int>(); for (int i = 0; i < p.Idx.Count; i += 3) { int a = p.Idx[i], b = p.Idx[i + 1], c = p.Idx[i + 2]; if (p.Material != Mat.CarDecal && p.Col[a].a <= dark && p.Col[b].a <= dark && p.Col[c].a <= dark) continue; ix.Add(a); ix.Add(b); ix.Add(c); }
                var map = new int[p.Pos.Count]; Array.Fill(map, -1); int n = 0; foreach (int i in ix) if (map[i] < 0) map[i] = n++;
                void Pack<T>(List<T> l) { var q = new T[n]; for (int i = 0; i < map.Length; i++) if (map[i] >= 0) q[map[i]] = l[i]; l.Clear(); l.AddRange(q); }
                Pack(p.Pos); Pack(p.Nrm); Pack(p.Tan); Pack(p.Uv); Pack(p.Aux); Pack(p.Col); p.Idx.Clear(); p.Idx.AddRange(ix.Select(i => map[i]));
            }
        }

        public static void Car(CarModel c, int rays)
        {
            var parts = new List<(MeshSet, Pose)> { (c.Occluders, new Pose(new V3(0, -CarModel.Ride, 0), Qd.Identity)) }; for (int i = 0; i < 4; i++) parts.Add((i < 2 ? c.WheelF : c.WheelR, CarPose(i, 0, 0)));
            Ao(c.Body, Mesh(parts.ToArray()), -CarModel.Ride, 1.1, rays); foreach (var (part, from, count) in c.Keep) for (int i = from; i < from + count; i++) { var k = part.Col[i]; part.Col[i] = new C32(k.r, k.g, k.b, Math.Max(k.a, (byte)12)); } Prune(c.Body, 6); Ao(c.WheelF, Mesh((c.WheelF, Pose.Identity)), double.NaN, 0.25, rays); Ao(c.WheelR, Mesh((c.WheelR, Pose.Identity)), double.NaN, 0.25, rays); foreach (var h in new[] { c.HubF, c.HubR }) foreach (var p in h.Parts) for (int i = 0; i < p.Col.Count; i++) { var k = p.Col[i]; p.Col[i] = new C32(k.r, k.g, k.b, 120); }
        }

        /// <summary>Where a wheel sits on a car standing on flat ground: 0 front left, 1 front right, 2 rear left, 3 rear right.</summary>
        public static Pose CarPose(int i, double steer, double spin)
        {
            bool left = (i & 1) == 0; V3 p = new V3(left ? -CarModel.WX : CarModel.WX, CarModel.R - CarModel.Ride, i < 2 ? CarModel.ZF : CarModel.ZR); var q = Qd.AxisAngle(V3.Up, (i < 2 ? steer : 0) + (left ? Math.PI : 0)) * Qd.AxisAngle(V3.Right, left ? -spin : spin); return new Pose(p, q);
        }
    }

    public static class CarShots
    {
        /// <summary>Draw list of a car standing at a pose.</summary>
        public static List<Draw> Car(Rend r, CarModel c, CarLook look, Theme th, Pose at, double steer = 0, double spin = 0.3, float brake = 0, float jet = 0)
        {
            var mats = look.Materials(th.Env); foreach (var m in mats.Values) { m.Set("_Lights", 1, 1, brake, jet); } var l = new List<Draw>(); void Add(MeshSet m, Pose p) { foreach (var d in r.Object(m, new Pose(at.TransformPoint(p.p), at.q * p.q), th)) { d.Mat = mats.TryGetValue(Of(r, m, d), out var q) ? q : d.Mat; l.Add(d); } }
            Add(c.Body, Pose.Identity); for (int i = 0; i < 4; i++) { var p = Bake.CarPose(i, steer, spin); Add(i < 2 ? c.WheelF : c.WheelR, p); Add(i < 2 ? c.HubF : c.HubR, Bake.CarPose(i, steer, 0)); } return l;
        }
        /// <summary>carfile: writes the model the game loads, a full and a light version.</summary>
        public static int Export(string[] a)
        {
            var l = new List<KeyValuePair<string, MeshSet>>(); for (int i = 0; i < 2; i++) { var c = new CarModel(i == 0 ? 2 : 1); Bake.Car(c, i == 0 ? 256 : 96); foreach (var (n, m) in new[] { ("body", c.Body), ("wheelF", c.WheelF), ("wheelR", c.WheelR), ("hubF", c.HubF), ("hubR", c.HubR) }) { l.Add(new KeyValuePair<string, MeshSet>(n + i, m)); Console.WriteLine($"{n}{i}: {m.TriangleCount} triangles, {m.VertexTotal} vertices"); } }
            string p = System.IO.Path.Combine(Shots.Root(), "Assets/Overcrest/Resources/Models/Car.bytes"); System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(p)); var b = ModelFile.Write(l); System.IO.File.WriteAllBytes(p, b); var back = CarMesh.Load(b); Console.WriteLine($"{p} {b.Length / 1024} kB, read back {back[0].Body.TriangleCount} triangles"); return 0;
        }

        static Mat Of(Rend r, MeshSet m, Draw d) => r.PartOf(d.Mesh);

        /// <summary>car out.png WxH theme look view... : the car on a plain floor. view: yaw,pitch,distance[,fov[,target height[,target z]]]</summary>
        public static int Run(string[] a)
        {
            var wh = a[1].Split('x').Select(int.Parse).ToArray(); var th = Theme.Get(int.Parse(a[2])); var look = CarLook.All[int.Parse(a[3])]; var sw = System.Diagnostics.Stopwatch.StartNew(); var car = new CarModel(2); Bake.Car(car, 96);
            Console.WriteLine($"car {car.Body.TriangleCount} body, {car.WheelF.TriangleCount} + {car.WheelR.TriangleCount} wheel triangles, {car.Body.VertexTotal} vertices, {sw.ElapsedMilliseconds} ms: " + string.Join(" ", car.Body.Parts.Select(p => p.Material + " " + p.Idx.Count / 3)));
            var r = new Rend(Shots.Root()); r.Environment(th, false); var floor = new MeshSet(); double y = -CarModel.Ride; for (int i = -4; i < 4; i++) for (int j = -4; j < 4; j++) floor.Quad(Mat.Concrete, new V3(i * 8, y, j * 8), new V3(i * 8, y, j * 8 + 8), new V3(i * 8 + 8, y, j * 8 + 8), new V3(i * 8 + 8, y, j * 8), Kit.Grey(0.35), i * 8, j * 8);
            var draws = r.Object(floor, Pose.Identity, th).ToList(); draws.AddRange(Car(r, car, look, th, Pose.Identity, 0.25, 0.3, a.Length > 4 && a[4] == "brake" ? 1 : 0)); int k = 0; var files = new List<string>();
            foreach (var v in a.Skip(4)) { if (v == "brake") continue; var f = v.Split(',').Select(double.Parse).ToArray(); double yaw = f[0] * DM.DEG, pt = f[1] * DM.DEG; V3 t = new V3(0, y + (f.Length > 4 ? f[4] : 0.5), f.Length > 5 ? f[5] : 0), e = t + new V3(Math.Sin(yaw) * Math.Cos(pt), Math.Sin(pt), Math.Cos(yaw) * Math.Cos(pt)) * f[2]; string p = a[0].Replace(".png", $"_{k++}.png"); files.Add(p); r.Save(p, Shots.Look(e, t, f.Length > 3 ? f[3] : 35), draws, wh[0], wh[1]); }
            Shots.Sheet(a[0], files.Count > 1 ? 2 : 1, files.ToArray(), files.Count > 1 ? 960 : wh[0]); return 0;
        }
    }
}
