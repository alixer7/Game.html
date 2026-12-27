using System;

namespace Overcrest.Core
{
    /// <summary>Parts of buildings that cars drive over, through and around: skylights, columns, lamps under a ceiling, walls of glass.</summary>
    public sealed partial class Scenery
    {
        /// <summary>A round column from the ground up to a height above zero, with a padded foot. Belongs under a deck.</summary>
        public void Column(double x, double z, double top, double radius = 1.1)
        {
            V3 p = On(x, z); var o = new Pose(p, Qd.Identity); double h = top - p.y; _m.At(p); _m.Lathe(Mat.PanelLight, o, new[] { radius, -0.6, radius, h - 1.6, radius * 1.9, h }, 20, Kit.W); _m.Lathe(Mat.PanelAccent, o, new[] { radius + 0.18, -0.2, radius + 0.18, 1.3, radius, 1.42 }, 20, Kit.W);
            _m.Lathe(Mat.LightAccent, o, new[] { radius + 0.02, h - 1.9, radius + 0.06, h - 1.88, radius + 0.06, h - 1.72, radius + 0.02, h - 1.7 }, 20, Kit.W); Drum(p, radius + 0.18, 1, Math.Min(h, 6)); Around(x, z, radius + 0.2);
        }

        /// <summary>A glass roof light standing up from a terrace, lit from inside: something to steer around on top of a building.</summary>
        public void Skylight(double x, double z, double width, double depth, double height = 2.6, double yaw = 0)
        {
            V3 p = On(x, z); var q = Qd.AxisAngle(V3.Up, yaw * DM.DEG); V3 r = q * new V3(1, 0, 0), f = q * new V3(0, 0, 1); double w = width * 0.5, d = depth * 0.5, foot = 1.0, low = 0; _m.At(p);
            foreach (int a in new[] { -1, 1 }) foreach (int b in new[] { -1, 1 }) { V3 c = p + r * (w * a) + f * (d * b); low = Math.Min(low, LandAt(c.x, c.z) - p.y); }
            p += V3.Up * low; height -= low; foot -= low * 0.5; Kit.Prism(_m, Mat.PanelLight, new Pose(p - V3.Up * 0.3, q), w, d, w, d, foot + 0.3, 0.1, new C32(255, 255, 255, 255)); Kit.Prism(_m, Mat.LightAccent, new Pose(p + V3.Up * (foot - 0.34), q), w + 0.03, d + 0.03, w + 0.03, d + 0.03, 0.14, 0.01, new C32(255, 255, 255, 255));
            // a hipped roof of glass over a bright floor, with a rib every two metres
            bool along = depth >= width; double half = Math.Min(w, d), run = Math.Max(w, d) - half; V3 u = along ? f : r, v = along ? r : f, e = p + V3.Up * foot, top = p + V3.Up * height; half -= 0.25;
            V3 A = e - u * (run + half) - v * half, B = e + u * (run + half) - v * half, C = e + u * (run + half) + v * half, D = e - u * (run + half) + v * half, R0 = top - u * run, R1 = top + u * run; var white = new C32(255, 255, 255, 255);
            Facing(Mat.LightWhite, A + V3.Up * 0.05, B + V3.Up * 0.05, C + V3.Up * 0.05, D + V3.Up * 0.05, V3.Up, new C32(120, 120, 120, 255)); Facing(Mat.Glass, A, B, R1, R0, -v + V3.Up, white); Facing(Mat.Glass, C, D, R0, R1, v + V3.Up, white); Facing(Mat.Glass, D, A, R0, R0, -u + V3.Up, white); Facing(Mat.Glass, B, C, R1, R1, u + V3.Up, white);
            void Rib(V3 a, V3 b, double t) { V3 dir = (b - a).Normalized, side = V3.Cross(V3.Up, dir).Normalized * t, up = V3.Cross(dir, side).Normalized * t; Facing(Mat.PanelLight, a - side + up, b - side + up, b + side + up, a + side + up, up, white); Facing(Mat.PanelLight, a - side - up, b - side - up, b - side + up, a - side + up, -side, white); Facing(Mat.PanelLight, a + side - up, b + side - up, b + side + up, a + side + up, side, white); }
            int n = Math.Max(1, (int)Math.Round(run)); for (int i = 0; i <= n; i++) { V3 c = u * (run * (2.0 * i / n - 1)); Rib(e + c - v * half, top + c, 0.07); Rib(e + c + v * half, top + c, 0.07); } Rib(R0, R1, 0.11); foreach (var (a, b) in new[] { (A, R0), (D, R0), (B, R1), (C, R1) }) Rib(a, b, 0.10);
            Solid(new Pose(p + V3.Up * (height * 0.5), q), new V3(w, height * 0.5, d)); int m = Math.Max(1, (int)Math.Ceiling(Math.Max(width, depth) / Math.Min(width, depth) - 0.2)); for (int i = 0; i < m; i++) { V3 c = p + u * (Math.Max(width, depth) * ((i + 0.5) / m - 0.5)); Around(c.x, c.z, Math.Min(width, depth) * 0.62); }
        }

        /// <summary>Rows of lamps under a ceiling at a height above zero, seen from below.</summary>
        public void Lamps(double x0, double z0, double x1, double z1, double y, int rows, double wide = 0.5)
        {
            bool along = Math.Abs(x1 - x0) > Math.Abs(z1 - z0); _m.At(new V3((x0 + x1) * 0.5, y, (z0 + z1) * 0.5));
            for (int i = 0; i < rows; i++)
            {
                double t = (i + 0.5) / rows; V3 a = along ? new V3(x0, y, z0 + (z1 - z0) * t) : new V3(x0 + (x1 - x0) * t, y, z0), b = along ? new V3(x1, y, a.z) : new V3(a.x, y, z1), s = along ? new V3(0, 0, wide * 0.5) : new V3(wide * 0.5, 0, 0), d = V3.Up * 0.16; var c = new C32(255, 255, 255, 255);
                Facing(Mat.LightWhite, a - s - d, b - s - d, b + s - d, a + s - d, -V3.Up, c); Facing(Mat.PanelLight, a - s, b - s, b - s - d, a - s - d, -s, c); Facing(Mat.PanelLight, a + s, b + s, b + s - d, a + s - d, s, c);
            }
        }
    }
}
