using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Overcrest.Core;

namespace Overcrest.Lab
{
    /// <summary>
    /// map TRACK OUT.png [metres per pixel] [x0 z0 x1 z1] : the track from above. Hill shading, a contour every 2 m (thick every 10), grounds in
    /// their colours, roads that stand on something outlined, gates, a number every 100 m, and the driven line coloured by speed.
    /// </summary>
    public static class MapPlan
    {
        static readonly int[][] Font = { new[] { 7, 5, 5, 5, 7 }, new[] { 2, 6, 2, 2, 7 }, new[] { 7, 1, 7, 4, 7 }, new[] { 7, 1, 7, 1, 7 }, new[] { 5, 5, 7, 1, 1 }, new[] { 7, 4, 7, 1, 7 }, new[] { 7, 4, 7, 5, 7 }, new[] { 7, 1, 1, 1, 1 }, new[] { 7, 5, 7, 5, 7 }, new[] { 7, 5, 7, 1, 7 } };

        static (double r, double g, double b) Ink(Surf f) => f switch
        {
            Surf.Grass => (0.42, 0.62, 0.28), Surf.Asphalt => (0.42, 0.43, 0.46), Surf.Curb => (0.8, 0.3, 0.3), Surf.Dirt => (0.62, 0.42, 0.26), Surf.Sand => (0.85, 0.75, 0.5), Surf.Snow => (0.93, 0.95, 0.98), Surf.Ice => (0.62, 0.82, 0.95), Surf.Wet => (0.3, 0.4, 0.5),
            Surf.Water => (0.35, 0.65, 0.85), Surf.Deep => (0.10, 0.40, 0.70), Surf.Polymer => (0.95, 0.55, 0.75), Surf.Mag => (0.5, 0.35, 0.8), Surf.Rock => (0.55, 0.5, 0.45), _ => (0.5, 0.55, 0.4)
        };

        public static int Run(string[] a)
        {
            var info = Report.Find(a[0]); var t = Report.Dress(info); var g = t.Ground; double mpp = a.Length > 2 ? double.Parse(a[2]) : 0.6; var ven = t.Venue;
            double x0 = t.Min.x - 70, x1 = t.Max.x + 70, z0 = t.Min.z - 70, z1 = t.Max.z + 70; if (ven != null) { x0 = ven.X - ven.A - 8; x1 = ven.X + ven.A + 8; z0 = ven.Z - ven.B - 8; z1 = ven.Z + ven.B + 8; } if (a.Length > 6) { x0 = double.Parse(a[3]); z0 = double.Parse(a[4]); x1 = double.Parse(a[5]); z1 = double.Parse(a[6]); }
            int W = (int)((x1 - x0) / mpp), H = (int)((z1 - z0) / mpp); var px = new double[W * H * 3]; var hh = new double[(W + 1) * (H + 1)]; V3 sun = new V3(-0.5, 0.72, 0.48).Normalized; double lo = 1e9, hi = -1e9;
            if (g != null) Parallel.For(0, H + 1, j => { for (int i = 0; i <= W; i++) hh[j * (W + 1) + i] = g.At(x0 + i * mpp, z1 - j * mpp); }); foreach (double h in hh) { lo = Math.Min(lo, h); hi = Math.Max(hi, h); }
            void Set(int i, int j, double r, double q, double b, double k = 1) { if (i < 0 || j < 0 || i >= W || j >= H) return; int p = (j * W + i) * 3; px[p] = px[p] * (1 - k) + r * k; px[p + 1] = px[p + 1] * (1 - k) + q * k; px[p + 2] = px[p + 2] * (1 - k) + b * k; }
            Parallel.For(0, H, j =>
            {
                for (int i = 0; i < W; i++)
                {
                    double x = x0 + (i + 0.5) * mpp, z = z1 - (j + 0.5) * mpp; if (g == null) { Set(i, j, 0.78, 0.8, 0.76); continue; }
                    double h = hh[j * (W + 1) + i], hx = hh[j * (W + 1) + i + 1], hz = hh[(j + 1) * (W + 1) + i]; V3 n = new V3((h - hx) / mpp, 1, -(h - hz) / mpp).Normalized; double l = 0.25 + 1.05 * Math.Max(0, V3.Dot(n, sun)); var c = Ink(g.SurfaceAt(x, z)); double lift = 0.86 + 0.28 * (h - lo) / Math.Max(1, hi - lo);
                    double r = c.r * l * lift, q = c.g * l * lift, b = c.b * l * lift; if (Math.Floor(h / 2) != Math.Floor(hx / 2) || Math.Floor(h / 2) != Math.Floor(hz / 2)) { double k = Math.Floor(h / 10) != Math.Floor(hx / 10) || Math.Floor(h / 10) != Math.Floor(hz / 10) ? 0.5 : 0.82; r *= k; q *= k; b *= k; }
                    foreach (var s in g.Sheets) if (s.Thick > 0 && s.Area.Has(x, z)) { var d = Ink(s.Surface); r = r * 0.25 + d.r * 0.85; q = q * 0.25 + d.g * 0.85; b = b * 0.25 + d.b * 0.95; }
                    if (ven != null && ven.Reach(x, z) > 1) { r = q = b = 0.25; } Set(i, j, r, q, b);
                }
            });
            (int, int) At(double x, double z) => ((int)((x - x0) / mpp), (int)((z1 - z) / mpp));
            void Dot(double x, double z, double rad, double r, double q, double b, double k = 1) { var (ci, cj) = At(x, z); int n = (int)Math.Ceiling(rad); for (int j = -n; j <= n; j++) for (int i = -n; i <= n; i++) if (i * i + j * j <= rad * rad) Set(ci + i, cj + j, r, q, b, k); }
            void Text(double x, double z, string s, int size, double r, double q, double b) { var (ci, cj) = At(x, z); foreach (char ch in s) { if (ch >= '0' && ch <= '9') { var f = Font[ch - '0']; for (int y = -1; y <= 5; y++) for (int u = -1; u <= 3; u++) for (int k = 0; k < size * size; k++) Set(ci + u * size + k % size, cj + y * size + k / size, 1, 1, 1, 0.55); for (int y = 0; y < 5; y++) for (int u = 0; u < 3; u++) if ((f[y] >> (2 - u) & 1) != 0) for (int k = 0; k < size * size; k++) Set(ci + u * size + k % size, cj + y * size + k / size, r, q, b); } ci += 4 * size; } }
            foreach (var road in t.Roads)
                for (double s = 0; s <= road.Length; s += mpp * 0.8)
                {
                    var sp = road.SpanAt(s, out bool gap); var n = road.Sample(s); if (sp == null) continue; V3 l = n.Point(-n.WL, 0), r = n.Point(n.WR, 0);
                    if (gap) { if ((int)(s / 3) % 2 == 0) Dot(n.P.x, n.P.z, 0.8, 1, 1, 1); continue; }
                    if (!sp.Grounded) { int m = (int)((n.WL + n.WR) / mpp / 0.8); for (int k = 0; k <= m; k++) { V3 q = V3.Lerp(l, r, k / (double)m); var c = Ink(sp.Lanes[Math.Min(sp.Lanes.Length - 1, k * sp.Lanes.Length / (m + 1))].Surface); Dot(q.x, q.z, 0.8, c.r * 1.25, c.g * 1.25, c.b * 1.25); } Dot(l.x, l.z, 0.9, 0.1, 0.1, 0.1); Dot(r.x, r.z, 0.9, 0.1, 0.1, 0.1); }
                    else if (sp.Body == BodyKind.Trace) { if ((int)(s / 4) % 2 == 0) { Dot(l.x, l.z, 0.7, 1, 1, 1, 0.5); Dot(r.x, r.z, 0.7, 1, 1, 1, 0.5); } }
                    void Edge(in EdgeDef e, in V3 p, double q) { if (e.Kind == EdgeKind.Wall || e.Kind == EdgeKind.Rail || e.Kind == EdgeKind.Glass) Dot(p.x, p.z, 1.2, 0.85, 0.1, 0.1); else if (e.Kind == EdgeKind.Quarter && q > 0.3) Dot(p.x, p.z, 1.2, 0.2, 0.2, 0.9); }
                    Edge(sp.Left, l, n.QL); Edge(sp.Right, r, n.QR);
                }
            var line = Best.Load(t, info.Id, 0, out _) ?? Line.Create(t, t.Routes[0]); var run = Driver.Run(Grade.Fresh(t), line, new Driver(line), 150, true);
            for (int i = 0; i < line.N; i++) Dot(line.P[i].x, line.P[i].z, 0.5, 0, 0, 0, 0.35);
            if (run.Trace != null) foreach (var s in run.Trace) { double u = DM.Clamp01((s.Kmh - 80) / 320); Dot(s.P.x, s.P.z, 1.0, s.Airborne ? 1 : 1 - Math.Max(0, 1 - u * 2) * 0.9, s.Airborne ? 1 : Math.Max(0, 1 - Math.Abs(u - 0.45) * 1.8), s.Airborne ? 1 : u * 0.9); }
            foreach (var gate in t.Gates) { double l = gate.Left > 0 ? gate.Left : gate.Wide, r = gate.Left > 0 ? gate.Right : gate.Wide; for (double x = -l; x <= r; x += mpp * 0.7) { V3 p = gate.Pose.TransformPoint(new V3(x, 0, 0)); Dot(p.x, p.z, 1.3, gate.Kind == GateKind.Checkpoint ? 0 : 1, gate.Kind == GateKind.Finish ? 0 : 0.9, 1); } }
            foreach (var leg in t.Routes[0].Legs) for (double d = Math.Ceiling(leg.D0 / 100) * 100; d < leg.D1; d += 100) { var n = leg.Road.Sample(leg.S0 + (d - leg.D0)); Dot(n.P.x, n.P.z, 2.2, 0, 0, 0); Text(n.P.x + 4, n.P.z + 4, (d / 100).ToString("0"), 2, 0, 0, 0); }
            var o = new byte[W * H * 4]; for (int i = 0; i < W * H; i++) { for (int k = 0; k < 3; k++) o[i * 4 + k] = (byte)Math.Clamp(px[i * 3 + k] * 255, 0, 255); o[i * 4 + 3] = 255; } Images.SavePng(a[1], W, H, o);
            Console.WriteLine($"{info.Id}: {W} x {H} px, x {x0:0}..{x1:0}, z {z0:0}..{z1:0}, land {lo:0.0} to {hi:0.0} m; {t.Routes[0].Length:0} m, points missed by up to {t.WayError:0.0} m, {(run.Finished ? "first drive " + run.Time.ToString("0.00") + " s" : "drive ends: " + run.Why)}"); return 0;
        }
    }
}
