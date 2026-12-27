using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    /// <summary>
    /// The arena: a bowl around the whole track, fitted to it. Everything is swept or repeated along one closed convex curve,
    /// so that stands, gallery, roof, floodlights and pylons always line up, whatever the size.
    /// </summary>
    public sealed partial class Scenery
    {
        private sealed class Bowl
        {
            public double X, Z, A, B, N = 3.0, Floor, Tall = 1;
            public int K; public V3[] P, O, T; public double[] L; public double Total;
            /// <summary>Share of its height that the part being built has at each piece; null for all of it.</summary>
            public double[] Rise;
            /// <summary>Metres by which low walls follow the ground they stand on; null when everything is level.</summary>
            public double[] Lift;
            /// <summary>0 in the middle, 1 at the wall.</summary>
            public double Reach(double x, double z) { return DM.Pow(DM.Pow(Math.Abs(x - X) / A, N) + DM.Pow(Math.Abs(z - Z) / B, N), 1 / N); }
            /// <summary>A point beside piece i of the wall: metres outward and height above the floor.</summary>
            public V3 At(int i, double u, double y) { i = (i % K + K) % K; V3 q = P[i] + O[i] * u; q.y = Floor + (Lift == null ? 0 : Lift[i]) + y * Tall * (Rise == null ? 1 : Rise[i]); return q; }
            /// <summary>The same between two pieces.</summary>
            public V3 Mid(double i, double u, double y) { int k = (int)Math.Floor(i); return V3.Lerp(At(k, u, y), At(k + 1, u, y), i - k); }
            public V3 Out(double i) { int k = (int)Math.Floor(i); return V3.Lerp(O[(k % K + K) % K], O[((k + 1) % K + K) % K], i - k).Normalized; }
        }

        private Bowl _bowl;
        private const double WallTop = 3.1, TierA0 = 0.7, TierA1 = 29, TierAY0 = 3.0, TierAY1 = 17.5, TierB0 = 28.4, TierB1 = 60, TierBY0 = 25.3, TierBY1 = 49.5, RoofBack = 62.5, RoofFront = -17, RoofBackY = 58, RoofFrontY = 67;

        private Bowl MakeBowl()
        {
            const double Room = 34; V3 a = _d.Min, b = _d.Max; if (_b.Venue != null) { var v = _b.Venue; return Curve(new Bowl { X = v.X, Z = v.Z, A = v.A, B = v.B, N = v.N, Floor = v.Floor, Tall = v.Tall }); } var w = new Bowl { X = (a.x + b.x) * 0.5, Z = (a.z + b.z) * 0.5, Floor = Math.Round(a.y - _d.Info.Above, 2) };
            double hx = (b.x - a.x) * 0.5 + Room, hz = (b.z - a.z) * 0.5 + Room; w.A = Math.Max(Math.Max(hx, hz * 0.70), 190); w.B = Math.Max(Math.Max(hz, hx * 0.70), 190);
            // The corners of a layout decide how far the curve has to go out.
            double most = 0; foreach (var r in _d.Roads) foreach (var n in r.Nodes) most = Math.Max(most, DM.Pow(DM.Pow((Math.Abs(n.P.x - w.X) + Room) / w.A, w.N) + DM.Pow((Math.Abs(n.P.z - w.Z) + Room) / w.B, w.N), 1 / w.N));
            if (most > 1) { w.A *= most; w.B *= most; }
            w.Tall = DM.Clamp((b.y - w.Floor + 24) / 62, 1, 1.7); return Curve(w);
        }

        /// <summary>Divides the curve into pieces of equal length.</summary>
        private static Bowl Curve(Bowl w)
        {
            const int M = 7200; var q = new V3[M + 1]; var run = new double[M + 1];
            for (int i = 0; i <= M; i++) { DM.SinCos(i * DM.TAU / M, out double s, out double c); q[i] = new V3(w.X + w.A * Math.Sign(c) * DM.Pow(Math.Abs(c), 2 / w.N), 0, w.Z + w.B * Math.Sign(s) * DM.Pow(Math.Abs(s), 2 / w.N)); if (i > 0) run[i] = run[i - 1] + (q[i] - q[i - 1]).Length; }
            w.Total = run[M]; w.K = Math.Max(8, (int)Math.Round(w.Total / 8.4 / 12)) * 12; w.P = new V3[w.K]; w.O = new V3[w.K]; w.T = new V3[w.K]; w.L = new double[w.K + 1]; int at = 0;
            for (int i = 0; i < w.K; i++)
            {
                double l = w.L[i] = w.Total * i / w.K; while (run[at + 1] < l) at++; w.P[i] = V3.Lerp(q[at], q[at + 1], (l - run[at]) / Math.Max(1e-9, run[at + 1] - run[at]));
                double dx = w.P[i].x - w.X, dz = w.P[i].z - w.Z; w.O[i] = new V3(Math.Sign(dx) * DM.Pow(Math.Abs(dx) / w.A, w.N - 1) / w.A, 0, Math.Sign(dz) * DM.Pow(Math.Abs(dz) / w.B, w.N - 1) / w.B).Normalized; w.T[i] = V3.Cross(V3.Up, w.O[i]);
            }
            w.L[w.K] = w.Total; return w;
        }

        /// <summary>
        /// Sweeps a line of (outward, up) points around the bowl. The visible side is on the left of the line when outward is
        /// right: a line that climbs outwards shows its face to the middle.
        /// </summary>
        private void Sweep(Mat mat, double[] uy, Func<int, C32> colour = null, double us = 1, double vs = 1, int from = 0, int count = -1)
        {
            var w = _bowl; int n = uy.Length / 2; if (count < 0) count = w.K; var no = new F4(0, 0, 0, 0);
            for (int g = 0; g < count; g++)
            {
                int i = (from + g) % w.K, j = (i + 1) % w.K; _m.At(w.At(i, 0, 0)); var m = _m.Part(mat); C32 c = colour == null ? Kit.W : colour(i); double run = 0;
                for (int k = 0; k + 1 < n; k++)
                {
                    double du = uy[k * 2 + 2] - uy[k * 2], dy = (uy[k * 2 + 3] - uy[k * 2 + 1]) * w.Tall, l = Math.Sqrt(du * du + dy * dy); if (l < 1e-6) continue;
                    V3 p0 = w.At(i, uy[k * 2], uy[k * 2 + 1]), p1 = w.At(i, uy[k * 2 + 2], uy[k * 2 + 3]), p2 = w.At(j, uy[k * 2 + 2], uy[k * 2 + 3]), p3 = w.At(j, uy[k * 2], uy[k * 2 + 1]);
                    V3 n0 = w.O[i] * (-dy / l) + V3.Up * (du / l), n1 = w.O[j] * (-dy / l) + V3.Up * (du / l); float tw = V3.Dot(V3.Cross(n0, w.T[i]), p1 - p0) >= 0 ? 1f : -1f;
                    int a = MeshSet.V(m, p0, n0, w.T[i], tw, w.L[i] * us, run * vs, no, c), b = MeshSet.V(m, p1, n0, w.T[i], tw, w.L[i] * us, (run + l) * vs, no, c), d = MeshSet.V(m, p2, n1, w.T[j], tw, w.L[i + 1] * us, (run + l) * vs, no, c), e = MeshSet.V(m, p3, n1, w.T[j], tw, w.L[i + 1] * us, run * vs, no, c);
                    if (V3.Dot(V3.Cross(p1 - p0, p2 - p0), n0) > 0) { MeshSet.T(m, a, b, d); MeshSet.T(m, a, d, e); } else { MeshSet.T(m, a, d, b); MeshSet.T(m, a, e, d); }
                    run += l;
                }
            }
        }

        private static double[] Line(double u0, double y0, double u1, double y1, int n) { var l = new double[(n + 1) * 2]; for (int i = 0; i <= n; i++) { l[i * 2] = DM.Lerp(u0, u1, i / (double)n); l[i * 2 + 1] = DM.Lerp(y0, y1, i / (double)n); } return l; }

        private double RoofY(double u) { double t = DM.Clamp01((u - RoofFront) / (RoofBack - RoofFront)); return DM.Lerp(RoofFrontY, RoofBackY, t * t); }

        private void Arena()
        {
            if (_b.Venue != null && _b.Venue.Shaped) { Grounds(); return; }
            Great(0, _bowl.K, true); Hangings(); Infield(); Park();
        }

        /// <summary>The great bowl, or a part of it: wall with screens, two tiers, a gallery between them, the roof and its crown.</summary>
        private void Great(int from, int n, bool closed)
        {
            var w = _bowl;
            // ---- wall around the field with a band of screens, the service road at its foot
            Sweep(Mat.PanelDark, new[] { 0, -2.0, 0, 0.55 }, null, 1, 1, from, n); Sweep(Mat.PanelDark, new[] { 0.06, 0.5, 0.06, 2.75 }, null, 1, 1, from, n); Sweep(Mat.PanelLight, new[] { 0, 2.70, 0, WallTop, 0.9, WallTop }, null, 1, 1, from, n); Sweep(Mat.LightAccent, new[] { -0.05, 2.62, -0.05, 2.74 }, null, 1, 1, from, n);
            for (int i = from; i < from + n; i++)
            {
                V3 a = w.At(i, 0, 0.62), b = w.At(i, 0, 2.60), c = w.At(i + 1, 0, 2.60), d = w.At(i + 1, 0, 0.62); _m.At(a); Kit.Sheet(_m, Mat.Screen, a, b, c, d, Signs.Banner(i / 3 * 5 + (i / 3 & 1) * 3), Kit.W);
                _b.Collision.Quad(w.At(i, 0, -2), w.At(i, 0, WallTop), w.At(i + 1, 0, WallTop), w.At(i + 1, 0, -2), Surf.Barrier);
            }
            Sweep(Mat.Concrete, new[] { -12.5, 0.07, -0.0, 0.07 }, i => Kit.Grey(0.40), 1, 1, from, n); Sweep(Mat.PanelLight, new[] { -12.0, 0.10, -11.7, 0.10 }, null, 1, 1, from, n); Sweep(Mat.PanelLight, new[] { -1.4, 0.10, -1.1, 0.10 }, null, 1, 1, from, n); Sweep(Mat.LightAccent, new[] { -12.75, 0.12, -12.55, 0.12 }, null, 1, 1, from, n);

            // ---- stands
            int tiles = w.K / 3; double us = tiles * 25.6 / w.Total; Func<int, int, C32> fans = (i, k) => { int q = (i / 3 * 7 + k * 5) % 13; return q < 6 ? Accent : q < 9 ? Accent2 : q < 11 ? Kit.Grey(0.9) : Kit.Grey(0.25); };
            Sweep(Mat.Crowd, Line(TierA0, TierAY0, TierA1, TierAY1, 4), i => fans(i, 0), us, 1, from, n); Sweep(Mat.Concrete, new[] { TierA1, TierAY1, 33.5, TierAY1 }, null, 1, 1, from, n);
            Sweep(Mat.Facade, new[] { 33.5, TierAY1, 33.5, 23.6 }, i => Kit.Grey(0.75 + 0.25 * (i / 6 & 1)), 1, 1, from, n); Sweep(Mat.PanelDark, new[] { 34, 23.45, 27.6, 23.45 }, null, 1, 1, from, n); Sweep(Mat.LightWhite, new[] { 31.2, 23.40, 30.7, 23.40 }, null, 1, 1, from, n);
            Sweep(Mat.PanelLight, new[] { 27.6, 23.45, 27.6, 24.2 }, null, 1, 1, from, n); Sweep(Mat.LightAccent, new[] { 27.52, 24.18, 27.52, 24.34 }, null, 1, 1, from, n); Sweep(Mat.PanelDark, new[] { 27.6, 24.2, 27.6, 25.9, 28.0, 25.9 }, null, 1, 1, from, n);
            for (int i = from; i < from + n; i++) if ((i / 3) % 4 != 3) { V3 a = w.At(i, 27.52, 24.45), b = w.At(i, 27.52, 25.75), c = w.At(i + 1, 27.52, 25.75), d = w.At(i + 1, 27.52, 24.45); _m.At(a); Kit.Sheet(_m, Mat.Screen, a, b, c, d, Signs.Banner(i / 3 * 3 + 1), Kit.W); }
            Sweep(Mat.Crowd, Line(TierB0, TierBY0, TierB1, TierBY1, 4), i => fans(i, 1), us, 1, from, n); Sweep(Mat.PanelDark, new[] { TierB1, TierBY1, TierB1, 55.6 }, null, 1, 1, from, n); Sweep(Mat.LightWhite, new[] { 59.9, 54.2, 59.9, 54.7 }, null, 1, 1, from, n); Sweep(Mat.PanelLight, new[] { TierB1, 55.6, RoofBack, 58.2 }, null, 1, 1, from, n);
            for (int i = from + 1; i < from + n; i += 3) { Portal(i + 0.5, TierA0, TierAY0, TierA1, TierAY1, 0.52); if ((i / 3 & 1) == 0) Portal(i + 0.5, TierB0, TierBY0, TierB1, TierBY1, 0.40); }

            Roof(from, n, closed); Pylons(from, n, closed);
        }

        /// <summary>Mouth of a stairway in the slope of a stand.</summary>
        private void Portal(double i, double u0, double y0, double u1, double y1, double at)
        {
            var w = _bowl; double u = DM.Lerp(u0, u1, at), y = DM.Lerp(y0, y1, at), tan = (y1 - y0) / (u1 - u0), h = 2.9 / w.Tall, back = 2.9 / (tan * w.Tall); V3 o = w.Out(i), t = V3.Cross(V3.Up, o), p = w.Mid(i, u, y); _m.At(p);
            V3 l = t * -1.9, r = t * 1.9, up = V3.Up * 2.9, deep = o * back + up; C32 col = Kit.W;
            _m.Quad(Mat.PanelLight, p + l + up, p + l + deep, p + r + deep, p + r + up, col); _m.Quad(Mat.PanelLight, p + l + up - V3.Up * 0.45 - o * 0.02, p + l + up - o * 0.02, p + r + up - o * 0.02, p + r + up - V3.Up * 0.45 - o * 0.02, col);
            _m.Tri(Mat.PanelLight, p + l, p + l + deep, p + l + up, col); _m.Tri(Mat.PanelLight, p + r, p + r + up, p + r + deep, col); _m.Quad(Mat.PanelDark, p + l, p + l + up, p + r + up, p + r, Kit.Grey(0.5)); _m.Quad(Mat.LightWhite, p + l * 0.7 + V3.Up * 2.2 - o * 0.03, p + l * 0.7 + V3.Up * 2.38 - o * 0.03, p + r * 0.7 + V3.Up * 2.38 - o * 0.03, p + r * 0.7 + V3.Up * 2.2 - o * 0.03, col);
        }

        /// <summary>
        /// Membrane between ribs. Every bay is a cushion that bulges upwards; the ring beam at its edge carries the floodlights.
        /// </summary>
        private void Roof(int from, int n, bool closed)
        {
            var w = _bowl; const int Bay = 3, Cells = 9; var no = new F4(0, 0, 0, 0);
            V3 Q(int i, int k, double lift) { double u = DM.Lerp(RoofFront, RoofBack, k / (double)Cells), puff = 2.6 * DM.Sin(DM.PI * ((i % Bay) / (double)Bay)) * DM.Sin(DM.PI * DM.Clamp01(k / (double)Cells)); return w.At(i, u, RoofY(u)) + V3.Up * (puff + lift); }
            for (int i = from; i < from + n; i++)
            {
                _m.At(w.At(i, 0, 0)); var m = _m.Part(Mat.Fabric);
                for (int side = 0; side < 2; side++)
                {
                    int first = m.Pos.Count; double lift = side == 0 ? 0 : 0.35;
                    for (int e = 0; e < 2; e++) for (int k = 0; k <= Cells; k++)
                    {
                        int g = i + e, h0 = g % Bay == 0 && e == 0 ? g : g - 1; V3 p = Q(g, k, lift), ds = Q(g + (e == 0 || g % Bay != 0 ? 1 : 0), k, lift) - Q(g - (e == 1 || g % Bay != 0 ? 1 : 0), k, lift), du = Q(g, Math.Min(Cells, k + 1), lift) - Q(g, Math.Max(0, k - 1), lift);
                        V3 nn = V3.Cross(ds, du).Normalized; if (nn.y > 0 == (side == 0)) nn = nn * -1; MeshSet.V(m, p, nn, w.T[g % w.K], 1, w.L[i % w.K] + e * 8, k * 9, no, Kit.Grey(1.0));
                    }
                    for (int k = 0; k < Cells; k++)
                    {
                        int a = first + k, b = a + 1, c = a + Cells + 2, d = a + Cells + 1; V3 f = V3.Cross((V3)m.Pos[b] - (V3)m.Pos[a], (V3)m.Pos[c] - (V3)m.Pos[a]);
                        if (f.y > 0 == (side == 1)) { MeshSet.T(m, a, b, c); MeshSet.T(m, a, c, d); } else { MeshSet.T(m, a, c, b); MeshSet.T(m, a, d, c); }
                    }
                }
            }
            for (int i = from; i < from + n + (closed ? 0 : 1); i += Bay)
            {
                // rib under the membrane, from the back wall to the ring
                var c = new V3[7]; var s = new double[7 * 2]; for (int k = 0; k < 7; k++) { double u = DM.Lerp(RoofBack + 0.5, RoofFront, k / 6.0), d = DM.Lerp(3.4, 1.3, k / 6.0); c[k] = w.At(i, u, RoofY(u)) - V3.Up * (d * 0.5 + 0.05); s[k * 2] = 0.62; s[k * 2 + 1] = d; }
                _m.At(w.At(i, 0, 0)); Kit.Loft(_m, Mat.PanelLight, c, w.T[i % w.K], s, Kit.W); Kit.Loft(_m, Mat.PanelLight, new[] { w.At(i, TierB1 - 1, 40), w.At(i, TierB1 + 0.5, 57.5) }, w.T[i % w.K], new[] { 1.1, 1.6, 1.1, 2.6 }, Kit.W);
                _m.Beam(Mat.LightWhite, w.At(i, 40, RoofY(40)) - V3.Up * 2.95, w.At(i, -8, RoofY(-8)) - V3.Up * 1.62, V3.Up, 0.14, 0.06, Kit.W);
            }
            // ring beam
            Sweep(Mat.PanelLight, new[] { RoofFront + 0.4, 67.9, RoofFront - 0.7, 67.5, RoofFront - 1.5, 66.4, RoofFront - 1.3, 65.0, RoofFront - 0.2, 64.2, RoofFront + 1.6, 64.4 }.Reversed(), null, 1, 1, from, n); Sweep(Mat.PanelLight, new[] { RoofFront - 0.7, 67.5, RoofFront + 1.6, 67.6 }, null, 1, 1, from, n); Sweep(Mat.LightAccent, new[] { RoofFront - 1.62, 65.72, RoofFront - 1.66, 65.98 }, null, 1, 1, from, n);
            for (int i = from; i < from + n; i += Bay) for (int k = 0; k < 2; k++)
            {
                // floodlights: two banks per bay
                double at = i + 0.75 + k * 1.5; V3 o = w.Out(at), t = V3.Cross(V3.Up, o), p = w.Mid(at, RoofFront + 0.9, 63.2); V3 dir = (o * -0.62 - V3.Up * 0.78).Normalized; var q = new Pose(p, Qd.Look(dir, V3.Up)); _m.At(p);
                _m.Bevel(Mat.PanelDark, q, new V3(3.3, 0.85, 0.28), 0.08, Kit.W); for (int j = 0; j < 4; j++) _m.Quad(Mat.LightWhite, q.TransformPoint(new V3(3.05 - j * 1.55, -0.62, 0.30)), q.TransformPoint(new V3(3.05 - j * 1.55, 0.62, 0.30)), q.TransformPoint(new V3(1.68 - j * 1.55, 0.62, 0.30)), q.TransformPoint(new V3(1.68 - j * 1.55, -0.62, 0.30)), Kit.W);
                _m.Beam(Mat.PanelDark, p + o * 0.4 + t * 2, w.Mid(at + 0.25, RoofFront + 0.6, 64.6), t, 0.16, 0.16, Kit.W); _m.Beam(Mat.PanelDark, p + o * 0.4 - t * 2, w.Mid(at - 0.25, RoofFront + 0.6, 64.6), t, 0.16, 0.16, Kit.W);
                if (_theme.Env.Night > 0) _d.Lamps.Add(new Lamp { P = p + dir * 0.6, Dir = dir, Colour = new F4(900, 880, 850, 1), Cone = 58, Range = 900 });
            }
        }

        /// <summary>The crown: leaning blades above the roof that hold the ring with cables. The arena is recognised by them.</summary>
        private void Pylons(int from, int n, bool closed)
        {
            var w = _bowl;
            for (int q = from; q <= from + n; q++)
            {
                int i = q % w.K; bool end = !closed && (q == from || q == from + n); if (!end && (i % 12 != 6 || !closed && (q - from < 5 || from + n - q < 5))) continue; if (closed && q == from + n) continue;
                V3 o = w.O[i], t = w.T[i]; _m.At(w.At(i, 0, 0)); V3 P(double u, double y) { return w.At(i, u, y); }
                Kit.Loft(_m, Mat.PanelLight, new[] { P(60, 44), P(66, 62), P(74, 84), P(85, 108), P(90, 117) }, t, new[] { 3.4, 5.0, 3.2, 5.4, 2.6, 4.6, 1.5, 2.6, 0.9, 1.2 }, Kit.W); Kit.Loft(_m, Mat.PanelAccent, new[] { P(86.0, 109.9), P(90.4, 118.0) }, t, new[] { 1.62, 2.4, 1.0, 1.2 }, Kit.W);
                Kit.Loft(_m, Mat.LightAccent, new[] { P(63.1, 63), P(71.7, 85), P(83.6, 108), P(89.3, 117) }, t, new[] { 0.35, 0.2, 0.35, 0.2, 0.3, 0.2, 0.25, 0.2 }, Kit.W);
                for (int k = 0; k < 3; k++) for (int g = -1; g <= 1; g += 2) { double at = i + g * (1.2 + k * 1.9); _m.Beam(Mat.Steel, P(72 + k * 6.5, 80 + k * 14.5), w.Mid(at, RoofFront - 0.2, 67.7), V3.Up, 0.24, 0.24, Kit.W); }
            }
        }

        /// <summary>Four big screens under the roof and, when the air above the track is free, a scoreboard over the middle.</summary>
        private void Hangings()
        {
            var w = _bowl; int quarter = w.K / 4;
            for (int k = 0; k < 4; k++)
            {
                int i = k * quarter; V3 o = w.O[i], p = w.At(i, 6, 48.5); var q = Qd.Look((o * -1 - V3.Up * 0.16).Normalized, V3.Up); ScreenWall(new Pose(p, q), 50);
                for (int g = -1; g <= 1; g += 2) for (int j = 0; j < 2; j++) { V3 a = p + q.Right * (g * (9 + j * 13)) + q.Up * 9.4, b = w.At(i, 6, RoofY(6)) + q.Right * (g * (9 + j * 13)); _m.Beam(Mat.Steel, a, b, o, 0.3, 0.3, Kit.W); }
            }
            double y0 = w.Floor + 47 * w.Tall, size = 17; if (!_field.Clear(w.X, w.Z, size * 1.6, y0 - 9, y0 + 9, 0)) return; V3 c = new V3(w.X, y0, w.Z); double turn = w.A >= w.B ? 0 : DM.HALF_PI; _m.At(c);
            for (int k = 0; k < 4; k++)
            {
                var q = Qd.AxisAngle(V3.Up, turn + k * DM.HALF_PI) * Qd.AxisAngle(V3.Right, 0.13); ScreenWall(new Pose(c + q.Forward * (size + 0.8), q), size * 2);
            }
            _m.Lathe(Mat.PanelDark, new Pose(c, Qd.AxisAngle(V3.Up, turn + DM.HALF_PI * 0.5)), new[] { size * 1.36, 6.4, size * 1.36, 7.6, size * 1.1, 8.6, 2, 9.4 }, 4, Kit.W, true); _m.Lathe(Mat.PanelDark, new Pose(c, Qd.AxisAngle(V3.Up, turn + DM.HALF_PI * 0.5)), new[] { 0.1, -7.6, size * 1.18, -7.0, size * 1.22, -6.0 }, 4, Kit.W, true); _m.Lathe(Mat.LightAccent, new Pose(c, Qd.Identity), new[] { size * 0.7, -7.55, size * 0.72, -7.25 }, 32, Kit.W);
            for (int k = 0; k < 12; k++) { int i = k * w.K / 12; V3 o = w.O[i]; _m.Beam(Mat.Steel, c + V3.Up * 7.9 + new V3(o.x, 0, o.z) * (size * 0.95), w.At(i, RoofFront - 0.5, 67.2), V3.Up, 0.30, 0.30, Kit.W); }
        }

        /// <summary>A large screen: name on top, partners below. The pose's forward axis is the side people look at.</summary>
        private void ScreenWall(Pose p, double width)
        {
            double k = width / 50; V3 r = p.q.Right, u = p.q.Up; _m.At(p.p); _m.Bevel(Mat.PanelDark, new Pose(p.p - p.q.Forward * (0.7 * k), p.q), new V3(width * 0.5 + 0.7 * k, 9.3 * k, 0.6 * k), 0.12, Kit.W);
            void Show(double x, double y, double wide, double high, in Signs s, C32 tint) { V3 c = p.p - r * x + u * y, a = r * (wide * 0.5), b = u * (high * 0.5); Kit.Sheet(_m, Mat.Screen, c + a - b, c + a + b, c - a + b, c - a - b, s, tint); }
            Show(0, 5.4 * k, width - 1.0 * k, 6.0 * k, Signs.Name, Accent); int n = _rng.Range(0, 8); for (int i = 0; i < 4; i++) Show(((i & 1) - 0.5) * 24.6 * k, (i < 2 ? -0.9 : -6.0) * k - 0.0, 24.2 * k, 4.9 * k * 1.0, Signs.Banner(n + i * 3), Kit.W);
            _m.Box(Mat.LightAccent, new Pose(p.p - u * (9.0 * k) + p.q.Forward * 0.02, p.q), new V3(width * 0.5, 0.10 * k, 0.05), Kit.W, false);
        }

        // ---------------------------------------------------------------- the park inside

        private LandSpec ArenaLand()
        {
            if (_b.Venue != null && _b.Venue.Shaped) return Country();
            var w = _bowl = MakeBowl(); int sd = _seed; double floor = w.Floor, spare = Math.Max(w.A - (_d.Max.x - _d.Min.x) * 0.5, w.B - (_d.Max.z - _d.Min.z) * 0.5) + 14; bool snow = _theme.Env.Snow > 0;
            return new LandSpec
            {
                Material = snow ? Mat.Terrain : Mat.Lawn, Cell = 7, Margin = spare, Far = 1, Clear = 0.6, Cutting = 0.9, Soft = 7, Solid = 60,
                Height = (x, z, g, d) =>
                {
                    return floor;
                },
                Paint = (x, z, h, s, d) => new F4(0, (float)DM.Clamp01(Noise.Fbm(x / 36, z / 36, 2, sd + 63) + 0.4), 0, 0), Rings = (x, z) => (1 - w.Reach(x, z)) * Math.Min(w.A, w.B)
            };
        }

        private void Park()
        {
            var w = _bowl; int sd = _seed; double floor = w.Floor; bool snow = _theme.Env.Snow > 0; Func<double, double, bool> inside = (x, z) => w.Reach(x, z) < 1 - 17 / Math.Min(w.A, w.B);
            Func<double, double, double> grove = (x, z) => DM.Smooth((Noise.Fbm(x / 60, z / 60, 2, sd + 41) - 0.05) / 0.25);
            Scatter(12, 40, 8, 1, (x, z, h, s, d) => !inside(x, z) || Taken(x, z) ? 0 : 0.03 + 0.5 * grove(x, z), (p, d, r) =>
            {
                double h = r.Range(7.0, 12.5); if (!Room(p, h * 0.34, h)) { h = r.Range(4.2, 6.0); if (!Room(p, h * 0.34, h)) return; } _m.At(p);
                if (snow) Plants.Fir(_m, p, h, r, Quality(d)); else if (r.Chance(0.62)) Plants.StonePine(_m, p, h, r, Quality(d)); else Plants.Cypress(_m, p, h, r, Quality(d)); Trunk(p, 0.3, d);
            });
            if (!snow) Scatter(9, 30, 4, 3, (x, z, h, s, d) => !inside(x, z) || Taken(x, z) ? 0 : 0.03 + 0.22 * grove(x, z), (p, d, r) => { double h = r.Range(0.8, 1.9); if (!Room(p, h * 0.6, h)) return; _m.At(p); Plants.Bush(_m, p, h, r, r.Chance(0.75) ? 0 : 1, r.Range(0.5, 0.75)); });
            // low lamps along the service road
            for (int i = 0; i < w.K; i += 3) { V3 p = w.At(i, -13.6, 0); _m.At(p, true); Kit.Prism(_m, Mat.PanelDark, new Pose(p, Qd.Look(w.O[i], V3.Up)), 0.16, 0.16, 0.12, 0.12, 1.0, 0.03, Kit.W); _m.Box(Mat.LightWhite, new Pose(p + V3.Up * 1.05, Qd.Look(w.O[i], V3.Up)), new V3(0.13, 0.07, 0.13), Kit.W); }
        }
    }
}
