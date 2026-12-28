using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Overcrest.Core;

namespace Overcrest.Lab
{
    public static class Ext { public static V3 ToV3(this F3 f) => new V3(f.x, f.y, f.z); }

    /// <summary>Command line front end of the renderer.</summary>
    public static class Shots
    {
        public static string Root()
        {
            string env = Environment.GetEnvironmentVariable("OC_ROOT"); if (!string.IsNullOrEmpty(env)) return env; var d = new DirectoryInfo(AppContext.BaseDirectory); while (d != null && !Directory.Exists(Path.Combine(d.FullName, "Assets", "Overcrest"))) d = d.Parent; return d.FullName;
        }

        /// <summary>Camera on the road at distance s, back metres behind and up metres above, looking ahead.</summary>
        public static Cam Chase(Road r, double s, double back = 6.5, double up = 2.3, double look = 12, double x = 0, double fov = 66)
        {
            var at = r.At(Math.Max(0, s - back), x); var ah = r.At(Math.Min(r.Length, s + look), x);
            V3 eye = at.p + at.q.Up * up, tgt = ah.p + ah.q.Up * 1.0;
            return new Cam { Pose = new Pose(eye, Qd.Look((tgt - eye).Normalized, at.q.Up)), Fov = fov };
        }

        public static Cam Look(V3 eye, V3 tgt, double fov = 55) => new Cam { Pose = new Pose(eye, Qd.Look((tgt - eye).Normalized, V3.Up)), Fov = fov };

        /// <summary>shot track theme out.png WxH view... where view is s:DIST[:back:up:look:x:fov], r:ROAD:S or MARK+D:right,up,forward:AHEAD[:fov] or e:x,y,z:x,y,z[:fov]</summary>
        public static int Run(string[] a)
        {
            var info = Report.Find(a[0]); int theme = int.Parse(a[1]); string outp = a[2]; var wh = a[3].Split('x').Select(int.Parse).ToArray();
            var sw = Stopwatch.StartNew(); if (theme < 0) theme = info.Theme; var th = Theme.Get(theme, info.Accent, info.Accent2); var t = new TrackBuilder(info).Build(new Scenery(th)); long built = sw.ElapsedMilliseconds; var rend = new Rend(Root()); rend.Environment(th, t.Mesh.Parts.Count > 0 && t.Mesh.Parts[0].Light != null); rend.Glow(t.Glow); var draws = rend.Track(t, th); draws.AddRange(rend.Moving(t, th, rend.Time));
            Console.WriteLine($"build {built} ms, setup {sw.ElapsedMilliseconds} ms, {t.Mesh.TriangleCount} triangles in {draws.Count} parts: " + string.Join(" ", t.Mesh.Parts.GroupBy(p => p.Material).Select(g => (g.Key, n: g.Sum(p => p.Idx.Count / 3))).OrderByDescending(x => x.n).Take(9).Select(x => $"{x.Key} {x.n / 1000}k")));
            int k = 0;
            foreach (var v in a.Skip(4))
            {
                if (v == "x") continue;
                var f = v.Split(':'); Cam c;
                if (f[0] == "s") { double N(int i, double d) => f.Length > i && f[i] != "" ? double.Parse(f[i]) : d; c = Chase(t.Roads[0], N(1, 0), N(2, 6.5), N(3, 2.3), N(4, 12), N(5, 0), N(6, 66)); }
                else if (f[0] == "r")
                {
                    // r:ROAD:S:dx,dy,dz:AHEAD[:fov]  beside the road at S (right, up, forward), looking at the point AHEAD metres further on
                    var rd = f[1] == "" ? t.Roads[0] : t.Roads.First(q => q.Name == f[1]); double s0 = rd.Marks.TryGetValue(f[2].Split('+')[0], out double mk) ? mk + (f[2].Contains('+') ? double.Parse(f[2].Split('+')[1]) : 0) : double.Parse(f[2]);
                    var o = f[3].Split(',').Select(double.Parse).ToArray(); var n0 = rd.Sample(s0); V3 h = new V3(n0.T.x, 0, n0.T.z).Normalized, sd = V3.Cross(V3.Up, h); c = Look(n0.P + sd * o[0] + V3.Up * o[1] + h * o[2], rd.Sample(Math.Min(rd.Length, s0 + double.Parse(f[4]))).P, f.Length > 5 ? double.Parse(f[5]) : 60);
                }
                else { V3 P(string s) { var q = s.Split(',').Select(double.Parse).ToArray(); return new V3(q[0], q[1], q[2]); } c = Look(P(f[1]), P(f[2]), f.Length > 3 ? double.Parse(f[3]) : 55); }
                sw.Restart(); string path = a.Length > 5 ? outp.Replace(".png", $"_{k}.png") : outp; rend.Save(path, c, draws, wh[0], wh[1]); Console.WriteLine($"{path} {sw.ElapsedMilliseconds} ms, {rend.Triangles} triangles, {rend.Calls} calls: {rend.Most}"); k++;
            }
            return 0;
        }

        /// <summary>Stitches images into a grid with ffmpeg.</summary>
        public static void Sheet(string outp, int cols, string[] files, int w)
        {
            if (files.Length == 1) { System.IO.File.Copy(files[0], outp, true); return; }
            string inp = string.Join(" ", files.Select(f => $"-i \"{f}\"")); var sb = new System.Text.StringBuilder(); for (int i = 0; i < files.Length; i++) sb.Append($"[{i}]scale={w}:-1[v{i}];");
            string lay = string.Join("|", Enumerable.Range(0, files.Length).Select(i => (i % cols == 0 ? "0" : string.Join("+", Enumerable.Range(0, i % cols).Select(j => "w" + j))) + "_" + (i / cols == 0 ? "0" : string.Join("+", Enumerable.Range(0, i / cols).Select(j => "h" + j * cols)))));
            Images.Shell("ffmpeg", $"-v error -y {inp} -filter_complex \"{sb}{string.Concat(Enumerable.Range(0, files.Length).Select(i => $"[v{i}]"))}xstack=inputs={files.Length}:layout={lay}:fill=black\" -frames:v 1 \"{outp}\"");
        }
    }
}
