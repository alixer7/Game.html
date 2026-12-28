using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    /// <summary>
    /// Stadiums whose land belongs to the race. Their ring is made of different sides: a great bowl, single stands, grass banks
    /// with people on them, the building with the garages, or an open view into the country around.
    /// </summary>
    public sealed partial class Scenery
    {
        private bool Snowy { get { return _theme.Env.Snow > 0; } }
        private Mat Turf { get { return Snowy ? Mat.Snow : Mat.Lawn; } }

        private void Grounds()
        {
            var w = _bowl; var v = _b.Venue; int K = w.K; double size = Math.Max(w.A, w.B) * 2 + 40; _takenN = (int)Math.Ceiling(size / TakenCell); _taken = new bool[_takenN * _takenN]; _takenX = w.X - size * 0.5; _takenZ = w.Z - size * 0.5;
            var side = new Side[K]; for (int i = 0; i < K; i += 3) { V3 p = w.Mid(i + 1.5, 0, 0); side[i] = side[i + 1] = side[i + 2] = v.SideAt(p.x, p.z); }
            int start = 0; bool closed = true; for (int i = 0; i < K; i++) if (side[i] != side[(i + K - 1) % K]) { start = i; closed = false; break; }
            for (int g = 0; g < K;)
            {
                int i0 = (start + g) % K, n = 1; while (g + n < K && side[(i0 + n) % K] == side[i0]) n++; Side before = side[(i0 + K - 1) % K], after = side[(i0 + n) % K];
                // stands on a terrace begin at its height
                double keep = w.Floor, hi = -1e9, lo = 1e9; for (int k = 0; k <= n; k++) { V3 p = w.At(i0 + k, -1.5, 0); double h = LandAt(p.x, p.z); hi = Math.Max(hi, h); lo = Math.Min(lo, h); }
                if (side[i0] == Side.Open || side[i0] == Side.Bank)
                {
                    // low walls and banks run along the land, up and down
                    if (hi > keep + 0.3 || lo < keep - 0.3) { w.Lift = new double[K]; for (int i = 0; i < K; i++) { V3 p = w.At(i, -1.5, 0); p.y = LandAt(p.x, p.z); w.Lift[i] = p.y - keep; } }
                    hi = lo = keep;
                }
                if (side[i0] != Side.Rock && hi - lo < 0.5) w.Floor = hi;
                else if (side[i0] != Side.Rock) { w.Floor = hi; Socle(i0, n, lo - hi); for (int i = i0; i < i0 + n; i++) _b.Collision.Quad(w.At(i, 0, lo - hi - 2), w.At(i, 0, -1), w.At(i + 1, 0, -1), w.At(i + 1, 0, lo - hi - 2), Surf.Barrier); }
                switch (side[i0])
                {
                    case Side.Bowl: Great(i0, n, closed); if (!closed) GreatEnds(i0, n); Screens(i0, n); break;
                    case Side.Stand: SmallStand(i0, n); break;
                    case Side.Bank: LowWall(i0, n); Rise(i0, n, before == Side.Open, after == Side.Open); Bank(i0, n); w.Rise = null; break;
                    case Side.Pits: Garages(i0, n); break;
                    case Side.Rock: Quarry(i0, n); break;
                    default: LowWall(i0, n); Edge(i0, n); break;
                }
                w.Floor = keep; w.Lift = null; if (!closed) Corner(i0);
                g += n;
            }
            if (closed) Hangings();
            if (_d.Ground.Works.Count > 0) foreach (var f in _d.Ground.Works) f(this);
            Cliffs(); Woods(); BendFlags();
        }

        /// <summary>The building below a stand that begins high above the land: a plain foot, storeys of glass between piers, a light along the top.</summary>
        private void Socle(int from, int n, double low)
        {
            var w = _bowl; double foot = Math.Min(-1.6, low + 2.4); Sweep(Mat.Concrete, new[] { 0, low - 2, 0, foot }, null, 1, 1, from, n); Sweep(Mat.PanelLight, new[] { 0, foot, 0.5, foot + 0.02 }, null, 1, 1, from, n);
            if (foot < -3) Sweep(Mat.Facade, new[] { 0.5, foot, 0.5, -1.7 }, i => Kit.Grey(0.8 + 0.2 * (i / 3 & 1)), 1, 1, from, n); Sweep(Mat.PanelLight, new[] { 0.5, -1.72, -0.12, -1.7, -0.12, -0.9, 0, -0.9 }, null, 1, 1, from, n); Sweep(Mat.LightAccent, new[] { -0.17, -1.42, -0.17, -1.24 }, null, 1, 1, from, n);
            for (int g = 0; g <= n; g += 3)
            {
                int i = (from + g) % w.K; V3 p = w.At(i, -1.5, 0); double at = Math.Min(-2, LandAt(p.x, p.z) - w.Floor - 1.5); _m.At(w.At(i, 0, at)); _m.Beam(Mat.PanelLight, w.At(i, 0.1, at), w.At(i, 0.1, -1.7), w.T[i], 1.3, 0.9, Kit.W, 0.08);
                _m.Beam(Mat.LightAccent, w.At(i, -0.38, Math.Min(-1.9, at + 3.2)), w.At(i, -0.38, -1.9), w.T[i], 0.10, 0.04, Kit.W);
            }
        }

        /// <summary>Lets a bank run out into the country instead of ending in a wall.</summary>
        private void Rise(int from, int n, bool start, bool end)
        {
            var w = _bowl; if (!start && !end) return; w.Rise = new double[w.K]; for (int i = 0; i < w.K; i++) w.Rise[i] = 1;
            for (int g = 0; g <= n; g++) { double r = 1; if (start) r = Math.Min(r, DM.Smooth(g / 7.0)); if (end) r = Math.Min(r, DM.Smooth((n - g) / 7.0)); w.Rise[(from + g) % w.K] = Math.Max(0.02, r); }
        }

        /// <summary>A pillar where two sides meet.</summary>
        private void Corner(int i)
        {
            var w = _bowl; V3 p = w.At(i, 0.5, -1), q = w.At(i, -1.5, 0); p.y = Math.Max(p.y, LandAt(q.x, q.z) - 1); _m.At(p); Kit.Prism(_m, Mat.PanelLight, new Pose(p, Qd.Look(w.O[i], V3.Up)), 0.9, 0.9, 0.75, 0.75, 5.4, 0.12, Kit.W); Kit.Prism(_m, Mat.PanelAccent, new Pose(p + V3.Up * 5.4, Qd.Look(w.O[i], V3.Up)), 0.55, 0.55, 0.5, 0.5, 0.7, 0.08, Kit.W);
            Solid(new Pose(p + V3.Up * 3, Qd.Look(w.O[i], V3.Up)), new V3(0.75, 3, 0.75));
        }

        /// <summary>Upright wall across the ring: columns of (outward, bottom, top).</summary>
        private void Cap(int i, int sign, Mat mat, C32 col, params double[] ubt)
        {
            var w = _bowl; i = (i % w.K + w.K) % w.K; V3 n = w.T[i] * sign; _m.At(w.At(i, 0, 0));
            for (int k = 0; k + 5 < ubt.Length; k += 3) Facing(mat, w.At(i, ubt[k], ubt[k + 1]), w.At(i, ubt[k], ubt[k + 2]), w.At(i, ubt[k + 3], ubt[k + 5]), w.At(i, ubt[k + 3], ubt[k + 4]), n, col);
        }

        // ---------------------------------------------------------------- the great bowl, when it does not go all the way round

        private void GreatEnds(int from, int n)
        {
            var w = _bowl;
            for (int e = 0; e < 2; e++)
            {
                int i = from + (e == 0 ? 0 : n), sg = e == 0 ? 1 : -1; V3 t = w.T[i % w.K] * sg;
                Cap(i, sg, Mat.PanelLight, Kit.Grey(0.92), 0, -1, 3.1, 0.7, -1, 3.0, TierA1, -1, TierAY1, 33.5, -1, TierAY1, 33.5, -1, 23.45, 47, -1, 39.5, TierB1, -1, TierBY1, TierB1, -1, 55.6, RoofBack, -1, 58.2);
                Cap(i, sg, Mat.PanelLight, Kit.Grey(0.92), 27.6, 23.45, 25.9, 28.4, 23.45, 25.4, 33.5, 23.45, 29.3);
                // light along the steps, and glass in front of the gallery
                V3 P(double u, double y) { return w.At(i, u, y) + t * 0.06; }
                _m.At(P(20, 10)); _m.Beam(Mat.LightAccent, P(0.7, 2.6), P(TierA1, TierAY1 - 0.5), t, 0.5, 0.08, Kit.W); _m.Beam(Mat.LightAccent, P(28.4, 24.9), P(TierB1, TierBY1 - 0.5), t, 0.5, 0.08, Kit.W);
                for (int k = 0; k < 5; k++) _m.Quad(Mat.LightWhite, P(38 + k * 4.4, 3), P(38 + k * 4.4, 4.1 + k * 0.0), P(40.6 + k * 4.4, 4.1), P(40.6 + k * 4.4, 3), Kit.Grey(0.5));
            }
        }

        /// <summary>Big screens under the roof of a bowl that is open on one side.</summary>
        private void Screens(int from, int n)
        {
            if (n >= _bowl.K) return; var w = _bowl; int count = n > 60 ? 3 : n > 24 ? 2 : 1;
            for (int k = 0; k < count; k++)
            {
                int i = (from + n * (2 * k + 1) / (2 * count)) % w.K; V3 o = w.O[i], p = w.At(i, 6, 48.5); var q = Qd.Look((o * -1 - V3.Up * 0.16).Normalized, V3.Up); ScreenWall(new Pose(p, q), 50);
                for (int g = -1; g <= 1; g += 2) for (int j = 0; j < 2; j++) { V3 a = p + q.Right * (g * (9 + j * 13)) + q.Up * 9.4, b = w.At(i, 6, RoofY(6)) + q.Right * (g * (9 + j * 13)); _m.Beam(Mat.Steel, a, b, o, 0.3, 0.3, Kit.W); }
            }
        }

        // ---------------------------------------------------------------- single stand

        private void SmallStand(int from, int n)
        {
            var w = _bowl; int tiles = w.K / 3; double us = tiles * 25.6 / w.Total; Func<int, C32> fans = i => { int q = (i / 3 * 7) % 13; return q < 6 ? Accent : q < 9 ? Accent2 : q < 11 ? Kit.Grey(0.9) : Kit.Grey(0.25); };
            HighWall(from, n);
            Sweep(Mat.Crowd, Line(TierA0, TierAY0, TierA1, TierAY1, 4), fans, us, 1, from, n); Sweep(Mat.Concrete, new[] { TierA1, TierAY1, 34.0, TierAY1 }, null, 1, 1, from, n);
            Sweep(Mat.Facade, new[] { 34.0, TierAY1, 34.0, 24.5 }, i => Kit.Grey(0.75 + 0.25 * (i / 6 & 1)), 1, 1, from, n); Sweep(Mat.PanelLight, new[] { 34.0, 24.5, 34.0, 27.6 }, null, 1, 1, from, n); Sweep(Mat.LightAccent, new[] { 33.94, 24.42, 33.94, 24.62 }, null, 1, 1, from, n);
            // the wing: thin at the front, held by raking struts
            Sweep(Mat.PanelLight, new[] { 40, 27.2, 33, 28.4, 18, 30.6, 1.5, 33.6 }, null, 1, 1, from, n); Sweep(Mat.Fabric, new[] { 1.5, 34.0, 18, 31.6, 33, 29.6, 40, 28.2 }, null, 1, 1, from, n); Sweep(Mat.PanelLight, new[] { 1.5, 33.6, 1.5, 34.0 }, null, 1, 1, from, n); Sweep(Mat.LightAccent, new[] { 1.44, 33.68, 1.44, 33.92 }, null, 1, 1, from, n);
            Sweep(Mat.PanelLight, new[] { 40, 28.2, 40, 27.2 }, null, 1, 1, from, n); Sweep(Mat.Facade, new[] { 37.0, 27.6, 37.0, -1 }, i => Kit.Grey(0.8), 1, 1, from, n); Sweep(Mat.LightWhite, new[] { 12.0, 31.55, 11.4, 31.66 }, null, 1, 1, from, n);
            for (int g = 0; g <= n; g += 3)
            {
                int i = (from + g) % w.K; _m.At(w.At(i, 20, 0)); Kit.Loft(_m, Mat.PanelLight, new[] { w.At(i, 33.6, TierAY1), w.At(i, 29, 23.5), w.At(i, 16, 30.9) }, w.T[i], new[] { 0.7, 1.5, 0.6, 1.2, 0.4, 0.5 }, Kit.W); _m.Beam(Mat.Steel, w.At(i, 36.6, 27.5), w.At(i, 19, 34.6), w.T[i], 0.2, 0.2, Kit.W); _m.Beam(Mat.Steel, w.At(i, 19, 34.6), w.At(i, 5, 33.4), w.T[i], 0.2, 0.2, Kit.W); _m.Beam(Mat.PanelLight, w.At(i, 19, 30.6), w.At(i, 19, 35.2), w.T[i], 0.35, 0.35, Kit.W);
            }
            for (int g = 1; g < n; g += 3) Portal(from + g + 0.5, TierA0, TierAY0, TierA1, TierAY1, 0.52);
            for (int e = 0; e < 2; e++) { int i = from + (e == 0 ? 0 : n), sg = e == 0 ? 1 : -1; Cap(i, sg, Mat.PanelLight, Kit.Grey(0.92), 0, -1, 3.1, 0.7, -1, 3.0, TierA1, -1, TierAY1, 34, -1, TierAY1, 34, -1, 27.6, 37, -1, 27.6); V3 t = w.T[i % w.K] * (sg * 0.06); _m.Beam(Mat.LightAccent, w.At(i, 0.7, 2.6) + t, w.At(i, TierA1, TierAY1 - 0.5) + t, t, 0.5, 0.08, Kit.W); }
        }

        /// <summary>Wall with a band of screens in front of the stands. Tall enough to stop whatever comes.</summary>
        private void HighWall(int from, int n)
        {
            var w = _bowl; Sweep(Mat.PanelDark, new[] { 0, -2.0, 0, 0.55 }, null, 1, 1, from, n); Sweep(Mat.PanelDark, new[] { 0.06, 0.5, 0.06, 2.75 }, null, 1, 1, from, n); Sweep(Mat.PanelLight, new[] { 0, 2.70, 0, WallTop, 0.9, WallTop }, null, 1, 1, from, n); Sweep(Mat.LightAccent, new[] { -0.05, 2.62, -0.05, 2.74 }, null, 1, 1, from, n);
            for (int i = from; i < from + n; i++)
            {
                V3 a = w.At(i, 0, 0.62), b = w.At(i, 0, 2.60), c = w.At(i + 1, 0, 2.60), d = w.At(i + 1, 0, 0.62); _m.At(a); Kit.Sheet(_m, Mat.Screen, a, b, c, d, Signs.Banner(i / 3 * 5 + (i / 3 & 1) * 3), Kit.W);
                _b.Collision.Quad(w.At(i, 0, -2), w.At(i, 0, WallTop), w.At(i + 1, 0, WallTop), w.At(i + 1, 0, -2), Surf.Barrier);
            }
        }

        // ---------------------------------------------------------------- low sides

        private const double LowTop = 1.15;

        private void LowWall(int from, int n)
        {
            var w = _bowl; Sweep(Mat.PanelLight, new[] { 0, -2.0, 0, LowTop, 0.55, LowTop, 0.55, 0.0 }, null, 1, 1, from, n); Sweep(Mat.LightAccent, new[] { -0.05, 0.92, -0.05, 1.02 }, null, 1, 1, from, n);
            for (int i = from; i < from + n; i++)
            {
                if (i % 6 < 3) { V3 a = w.At(i, -0.04, 0.10), b = w.At(i, -0.04, 0.86), c = w.At(i + 1, -0.04, 0.86), d = w.At(i + 1, -0.04, 0.10); _m.At(a); Kit.Sheet(_m, Mat.Sign, a, b, c, d, Signs.Banner(i / 6 * 5 + 2), i / 6 % 3 == 0 ? Accent : i / 6 % 3 == 1 ? Kit.Grey(0.9) : Accent2); }
                _b.Collision.Quad(w.At(i, 0, -2), w.At(i, 0, LowTop), w.At(i + 1, 0, LowTop), w.At(i + 1, 0, -2), Surf.Barrier); _b.Collision.Quad(w.At(i, 0, LowTop), w.At(i, 0.55, LowTop), w.At(i + 1, 0.55, LowTop), w.At(i + 1, 0, LowTop), Surf.Barrier);
            }
        }

        /// <summary>Grass bank: two terraces with people, paths between them, trees and flags along the top.</summary>
        private void Bank(int from, int n)
        {
            var w = _bowl; int tiles = w.K / 3; double us = tiles * 25.6 / w.Total; Func<int, int, bool> lawn = (i, k) => (i + k * 4) % 9 >= 7; Func<int, C32> green = i => new C32(0, 90, 0, 255);
            Sweep(Turf, new[] { 0.55, 0.6, 7.0, 2.6 }, green, 1, 1, from, n); Sweep(Mat.Concrete, new[] { 7.0, 2.6, 9.2, 2.6 }, i => Kit.Grey(1.1), 1, 1, from, n); Sweep(Mat.Concrete, new[] { 17.0, 6.6, 19.2, 6.6 }, i => Kit.Grey(1.1), 1, 1, from, n);
            Sweep(Turf, new[] { 19.2, 6.6, 26.0, 9.4 }, green, 1, 1, from, n); Sweep(Mat.Concrete, new[] { 26.0, 9.4, 32.0, 9.4 }, i => Kit.Grey(1.25), 1, 1, from, n); Sweep(Turf, new[] { 32.0, 9.4, 58.0, -1.5 }, green, 1, 1, from, n);
            Sweep(Mat.PanelLight, new[] { 9.2, 2.6, 9.2, 3.0, 9.5, 3.0 }, null, 1, 1, from, n); Sweep(Mat.PanelLight, new[] { 26.0, 9.4, 26.0, 9.9, 26.35, 9.9 }, null, 1, 1, from, n);
            for (int g = 0; g < n; g++) { int i = (from + g) % w.K; if (lawn(i, 0)) Sweep(Turf, new[] { 9.5, 3.0, 17.0, 6.6 }, green, 1, 1, i, 1); else { int q = i / 3 * 7 % 13; C32 c = q < 6 ? Accent : q < 9 ? Accent2 : Kit.Grey(0.9); Sweep(Mat.Crowd, Line(9.5, 3.0, 17.0, 6.6, 1), j => c, us, 1, i, 1); } }
            var r = new Rng(_seed * 131 + from);
            for (int g = 0; g <= n; g++)
            {
                int i = (from + g) % w.K; double k = w.Rise == null ? 1 : w.Rise[i]; if (k < 0.6) { if (g % 2 == 0) { double h = r.Range(4, 7); V3 t = w.At(i, r.Range(14, 34), 0); t.y = w.Floor - 0.2 + DM.Clamp01(1) * (w.At(i, 24, 8.4).y - w.Floor) * 0.6; Tree(t, h, r, 0.4); } continue; }
                if (g % 3 == 1) { V3 t = w.At(i, 36.5 + r.Range(-1.0, 1.0), 7.4); Tree(t, r.Range(8, 13), r, 0.4); }
                if (g % 3 == 2) { V3 t = w.At(i, 43 + r.Range(-2.0, 2.0), 4.6); Tree(t, r.Range(8, 13), r, 0.3); }
                if (g % 4 == 0) Flag(w.At(i, 28.6, 9.4), w.T[i], 9.5, (g / 4) % 3 == 0 ? Accent2 : (g / 4) % 3 == 1 ? Accent : Kit.Grey(0.95));
            }
        }

        /// <summary>
        /// Sawn rock in blocks of different height. People stand on the ledges, trees grow along the top. The foot of the rock itself
        /// is the wall of the field.
        /// </summary>
        private void Quarry(int from, int n)
        {
            var w = _bowl; int tiles = w.K / 3; double us = tiles * 25.6 / w.Total; var r = new Rng(_seed * 149 + from); Func<int, C32> stone = i => new C32(0, 0, 255, 0); int g = 0;
            double keep = w.Floor;
            while (g < n)
            {
                int m = Math.Min(n - g, r.Range(3, 8)); if (n - g - m < 3) m = n - g; int i0 = (from + g) % w.K; double base_ = keep, low = keep; for (int k = 0; k <= m; k++) { V3 p = w.At(i0 + k, -1.5, 0); double h = LandAt(p.x, p.z); base_ = Math.Max(base_, h); low = Math.Min(low, h); } w.Floor = base_; double foot = low - base_ - 2;
                for (int i = i0; i < i0 + m; i++) _b.Collision.Quad(w.At(i, 0, foot), w.At(i, 0, 5), w.At(i + 1, 0, 5), w.At(i + 1, 0, foot), Surf.Barrier); double a = r.Range(6.0, 9.5), b = a + r.Range(8.5, 13.0), c = b + r.Range(9.0, 17.0), u1 = r.Range(8.0, 12.0), u2 = u1 + r.Range(8.0, 13.0); bool crowd = r.Chance(0.72); C32 col = r.Chance(0.5) ? Accent : r.Chance(0.5) ? Accent2 : Kit.Grey(0.9);
                Sweep(Mat.Terrain, new[] { 0, foot, 0.25, a }, stone, 1, 1, i0, m); Sweep(Mat.Terrain, new[] { 0.25, a, u1, a }, stone, 1, 1, i0, m); Sweep(Mat.Terrain, new[] { u1, a, u1 + 0.5, b }, stone, 1, 1, i0, m); Sweep(Mat.Terrain, new[] { u1 + 0.5, b, u2, b }, stone, 1, 1, i0, m);
                Sweep(Mat.Terrain, new[] { u2, b, u2 + 0.8, c }, stone, 1, 1, i0, m); Sweep(Mat.Terrain, new[] { u2 + 0.8, c, u2 + 26, c + 1.5, u2 + 60, c - 14 }, i => new C32(120, 40, 0, 0), 1, 1, i0, m);
                Sweep(Mat.LightAccent, new[] { -0.03, 1.02, -0.02, 1.16 }, null, 1, 1, i0, m); Sweep(Mat.PanelLight, new[] { 0.3, a, 0.3, a + 0.95, 0.42, a + 0.95 }, null, 1, 1, i0, m);
                if (crowd) { Sweep(Mat.Crowd, new[] { u1 - 6.4, a + 0.5, u1 - 0.6, a + 3.4 }, i => col, us, 1, i0, m); Sweep(Mat.PanelLight, new[] { u1 - 6.4, a, u1 - 6.4, a + 0.5 }, null, 1, 1, i0, m); }
                for (int e = 0; e < 2; e++)
                {
                    int i = i0 + (e == 0 ? 0 : m), sg = e == 0 ? 1 : -1; Cap(i, sg, Mat.Terrain, stone(0), 0, foot, foot, 0.25, foot, a, u1, foot, a, u1 + 0.5, foot, b, u2, foot, b, u2 + 0.8, foot, c, u2 + 26, foot, c + 1.5);
                }
                for (int k = 0; k < m; k++) { int i = (i0 + k) % w.K; if (r.Chance(0.55)) Tree(w.Mid(i + r.Next(), u2 + r.Range(4, 12), c), r.Range(6, 11), r, 0.4); if (r.Chance(0.4)) Tree(w.Mid(i + r.Next(), u2 + r.Range(13, 22), c), r.Range(7, 12), r, 0.3); if (!crowd && r.Chance(0.35)) { V3 p = w.Mid(i + r.Next(), r.Range(3, u1 - 2), a); _m.At(p); Kit.Rock(_m, p, new V3(1.6, 1.1, 1.3), i * 77 + 5, Kit.W, Mat.Terrain, 9, 0.2, 12); } }
                g += m; w.Floor = keep;
            }
        }

        /// <summary>Only the wall, flags behind it and the country beyond.</summary>
        private void Edge(int from, int n)
        {
            var w = _bowl; var r = new Rng(_seed * 137 + from);
            for (int g = 1; g < n; g++)
            {
                int i = (from + g) % w.K; if (g % 3 == 0) Flag(w.At(i, 3.2, -0.6), w.T[i], 9.5, (g / 3) % 2 == 0 ? Accent : Kit.Grey(0.95)); else if (r.Chance(0.35)) { V3 p = w.At(i, r.Range(5, 9), -0.4); _m.At(p); if (!Snowy) Plants.Bush(_m, p, r.Range(1.2, 2.0), r, 0, 0.6); }
            }
        }

        /// <summary>A mast with a long banner on it.</summary>
        private void Flag(in V3 foot, in V3 along, double h, C32 col)
        {
            _m.At(foot); _m.Tube(Mat.PanelLight, foot, foot + V3.Up * h, 0.09, 0.06, 6, Kit.W, false, true); V3 a = foot + V3.Up * (h - 0.25) + along * 0.12, d = V3.Up * -(h * 0.52), s = along * (h * 0.15);
            for (int k = 0; k < 2; k++) { V3 q = a + (k == 0 ? new V3(0, 0, 0) : new V3(along.z, 0, -along.x) * 0.02), e = q + s + d * 0.94, f = q + d; if (k == 0) _m.Quad(Mat.Fabric, q, q + s, e, f, col); else _m.Quad(Mat.Fabric, q, f, e, q + s, col); }
        }

        /// <summary>One tree of the kind that grows here. No trunk to hit: for places nobody can reach.</summary>
        private void Tree(in V3 p, double h, Rng r, double quality)
        {
            _m.At(p); if (Snowy) Plants.Fir(_m, p, h, r, quality); else if (r.Chance(0.6)) Plants.StonePine(_m, p, h, r, quality); else Plants.Cypress(_m, p, h * 1.1, r, quality);
        }

        // ---------------------------------------------------------------- garages

        private void Garages(int from, int n)
        {
            var w = _bowl; HighWall(from, n); const double F = 9.5, B = 27;
            Sweep(Mat.Concrete, new[] { 0.5, 0.05, F + 2, 0.05 }, i => Kit.Grey(0.75), 1, 1, from, n);
            Sweep(Mat.PanelLight, new[] { F, 4.4, F, 5.6 }, null, 1, 1, from, n); Sweep(Mat.LightAccent, new[] { F - 0.06, 4.46, F - 0.06, 4.66 }, null, 1, 1, from, n); Sweep(Mat.Concrete, new[] { F - 1.6, 5.6, F + 3.4, 5.6 }, i => Kit.Grey(1.2), 1, 1, from, n); Sweep(Mat.PanelLight, new[] { F, 5.2, F - 1.6, 5.2 }, null, 1, 1, from, n); Sweep(Mat.PanelLight, new[] { F - 1.6, 5.2, F - 1.6, 6.0 }, null, 1, 1, from, n);
            Sweep(Mat.Facade, new[] { F + 3.4, 5.6, F + 3.4, 12.4 }, i => Kit.Grey(0.9 + 0.2 * (i / 3 & 1)), 1, 1, from, n); Sweep(Mat.PanelLight, new[] { F + 3.4, 12.4, F + 3.4, 13.2, F + 6, 13.2 }, null, 1, 1, from, n); Sweep(Mat.Concrete, new[] { F + 6, 13.2, B, 13.2 }, i => Kit.Grey(1.2), 1, 1, from, n); Sweep(Mat.PanelLight, new[] { B, 13.2, B, -1 }, null, 1, 1, from, n);
            // a light roof over the terrace
            Sweep(Mat.PanelLight, new[] { B + 1.5, 17.0, F - 0.5, 18.2 }, null, 1, 1, from, n); Sweep(Mat.PanelLight, new[] { F - 0.5, 18.2, F - 0.5, 18.8 }, null, 1, 1, from, n); Sweep(Mat.Fabric, new[] { F - 0.5, 18.8, B + 1.5, 17.7 }, null, 1, 1, from, n); Sweep(Mat.LightAccent, new[] { F - 0.56, 18.36, F - 0.56, 18.62 }, null, 1, 1, from, n);
            for (int g = 0; g <= n; g++)
            {
                int i = (from + g) % w.K; V3 t = w.T[i], o = w.O[i]; _m.At(w.At(i, F, 0)); _m.Beam(Mat.PanelLight, w.At(i, F + 0.35, -0.5), w.At(i, F + 0.35, 4.6), t, 0.9, 0.8, Kit.W); if (g % 3 == 0) { _m.Beam(Mat.PanelLight, w.At(i, F + 4.5, 13.2), w.At(i, F + 2.5, 18.2), t, 0.3, 0.3, Kit.W); _m.Beam(Mat.PanelLight, w.At(i, B - 1, 13.2), w.At(i, B - 0.5, 17.1), t, 0.3, 0.3, Kit.W); }
                if (g == n) break; int q = (i * 7 + 3) % 5; C32 glow = Kit.Grey(q == 0 ? 0.12 : q < 3 ? 0.5 : 0.3);
                // open garage: floor, back wall and a lamp, or a closed shutter
                if (q == 4) Facing(Mat.Corrugated, w.At(i, F + 0.5, -0.2), w.At(i, F + 0.5, 4.5), w.At(i + 1, F + 0.5, 4.5), w.At(i + 1, F + 0.5, -0.2), -o, Kit.Grey(0.8));
                else { Facing(Mat.PanelLight, w.At(i, F + 7, 0), w.At(i, F + 7, 4.5), w.At(i + 1, F + 7, 4.5), w.At(i + 1, F + 7, 0), -o, Kit.Grey(0.55)); Facing(Mat.PanelDark, w.At(i, F + 0.4, 4.42), w.At(i, F + 7, 4.42), w.At(i + 1, F + 7, 4.42), w.At(i + 1, F + 0.4, 4.42), -V3.Up, Kit.W); Facing(Mat.Concrete, w.At(i, F, 0.05), w.At(i, F + 7, 0.05), w.At(i + 1, F + 7, 0.05), w.At(i + 1, F, 0.05), V3.Up, Kit.Grey(1.2)); _m.Quad(Mat.LightWhite, w.Mid(i + 0.2, F + 3, 4.36), w.Mid(i + 0.2, F + 3.5, 4.36), w.Mid(i + 0.8, F + 3.5, 4.36), w.Mid(i + 0.8, F + 3, 4.36), glow); Facing(Mat.LightWhite, w.Mid(i + 0.2, F + 3, 4.35), w.Mid(i + 0.2, F + 3.5, 4.35), w.Mid(i + 0.8, F + 3.5, 4.35), w.Mid(i + 0.8, F + 3, 4.35), -V3.Up, glow); }
                Kit.Sheet(_m, Mat.Screen, w.Mid(i + 0.12, F - 0.04, 4.72), w.Mid(i + 0.12, F - 0.04, 5.16), w.Mid(i + 0.88, F - 0.04, 5.16), w.Mid(i + 0.88, F - 0.04, 4.72), Signs.Banner(i * 3), Kit.W);
            }
            for (int e = 0; e < 2; e++) { int i = from + (e == 0 ? 0 : n), sg = e == 0 ? 1 : -1; Cap(i, sg, Mat.PanelLight, Kit.Grey(0.92), 0, -1, 3.1, 0.9, -1, 3.1); Cap(i, sg, Mat.PanelLight, Kit.Grey(0.92), F, -1, 5.6, F + 3.4, -1, 5.6, F + 3.4, -1, 13.2, B, -1, 13.2); }
            ControlTower(w.At(from + n / 2, 21, 0), w.O[(from + n / 2) % w.K], 34);
        }

        /// <summary>Where the race is watched from: a slender shaft with a glazed cabin.</summary>
        private void ControlTower(in V3 p, in V3 back, double h)
        {
            var q = Qd.Look(-back, V3.Up); _m.At(p); Kit.Prism(_m, Mat.PanelLight, new Pose(p, q), 3.2, 3.6, 2.4, 2.8, h - 8, 0.5, Kit.W); Kit.Prism(_m, Mat.PanelLight, new Pose(p + V3.Up * (h - 8), q), 2.6, 3.0, 5.6, 6.0, 1.8, 0.5, Kit.W); Kit.Prism(_m, Mat.Facade, new Pose(p + V3.Up * (h - 6.2), q), 5.6, 6.0, 6.2, 6.6, 4.2, 0.5, Kit.W);
            Kit.Prism(_m, Mat.PanelLight, new Pose(p + V3.Up * (h - 2.0), q), 6.8, 7.2, 6.4, 6.8, 1.1, 0.4, Kit.W); Kit.Prism(_m, Mat.PanelAccent, new Pose(p + V3.Up * (h - 0.9), q), 2.2, 2.6, 1.8, 2.2, 1.6, 0.3, Kit.W); _m.Tube(Mat.Steel, p + V3.Up * (h + 0.7), p + V3.Up * (h + 9), 0.16, 0.05, 6, Kit.W, false, true); _m.Box(Mat.LightAccent, new Pose(p + V3.Up * (h - 2.15), q), new V3(6.75, 0.10, 7.15), Kit.W);
            ScreenWall(new Pose(p - back * 4.4 + V3.Up * (h - 15), Qd.Look((-back - V3.Up * 0.1).Normalized, V3.Up)), 19);
        }

        // ---------------------------------------------------------------- the country around

        /// <summary>Metres outside the wall; negative inside.</summary>
        private double Beyond(double x, double z) { var v = _b.Venue; double r = v.Reach(x, z); return r < 1 ? -v.Inside(x, z) : (1 - 1 / r) * Math.Sqrt(DM.Sq(x - v.X) + DM.Sq(z - v.Z)); }

        private LandSpec Country()
        {
            var w = _bowl = MakeBowl(); var v = _b.Venue; int sd = _seed; double floor = w.Floor, mx = w.A - (_d.Max.x - _d.Min.x) * 0.5, mz = w.B - (_d.Max.z - _d.Min.z) * 0.5, room = Math.Max(Math.Abs(w.X - (_d.Min.x + _d.Max.x) * 0.5) + mx, Math.Abs(w.Z - (_d.Min.z + _d.Max.z) * 0.5) + mz) + 150;
            Func<double, double, double> wood = (x, z) => Wooded(x, z);
            var spec = new LandSpec { Cell = 9, Margin = room, Far = 1500, Collide = false, Skip = (x, z) => v.Reach(x, z) < 1 };
            // Canopies are part of the land from some distance on: a step of the height of the trees, painted like leaves.
            Func<double, double, double, double> canopy = (x, z, q) => q < 190 ? 0 : 9 * DM.Smooth((wood(x, z) - 0.42) / 0.10) * DM.Smooth((q - 190) / 60) * (0.8 + 0.5 * Noise.At(x / 13, z / 13, sd + 3));
            switch (v.Vista)
            {
                case Vista.Terraces:
                    spec.Height = (x, z, g, d) =>
                    {
                        double q = Beyond(x, z); if (q < 5) return floor - 1.5; double a = q + 26 * Noise.Fbm(x / 150, z / 150, 3, sd + 5) - 46, step = Math.Max(0, a) / 58, k = Math.Floor(step), f = step - k; if (step > 5) { k = 5; f = 0; }
                        return floor - 0.4 + 15.5 * (k + DM.Smooth((f - 0.78) / 0.16)) + DM.Smooth((q - 380) / 700) * 110 * Noise.Ridged(x / 700, z / 700, 5, sd + 9) + 1.2 * Noise.Fbm(x / 24, z / 24, 2, sd + 1);
                    }; break;
                case Vista.Peaks:
                    spec.Band = 24;
                    spec.Height = (x, z, g, d) =>
                    {
                        double q = Beyond(x, z); if (q < 5) return floor - 1.5; double wx = x + 150 * Noise.Fbm(x / 460, z / 460, 2, sd + 31), wz = z + 150 * Noise.Fbm(x / 460, z / 460, 2, sd + 37), c = Noise.Ridged(wx / 980, wz / 980, 6, sd + 9);
                        return floor - 0.4 + DM.Smooth((q - 30) / 260) * (6 + 40 * N01(x, z, 320, sd + 5, 4)) + DM.Smooth((q - 170) / 1000) * (760 * c * Math.Sqrt(c) + 60 * Noise.Ridged(x / 210, z / 210, 3, sd + 13) * c) + canopy(x, z, q);
                    }; break;
                case Vista.Bay:
                    spec.Water = floor - 5;
                    spec.Height = (x, z, g, d) =>
                    {
                        double q = Beyond(x, z); if (q < 5) return floor - 1.5; double c = v.Compass(x, z), sea = 1; foreach (var s in v.Seaward) { double m = Math.Abs(((c - s.x) % 360 + 540) % 360 - 180); sea = Math.Min(sea, DM.Smooth((m - s.z) / 26)); }
                        double hills = floor - 0.4 + DM.Smooth((q - 30) / 240) * (8 + 46 * N01(x, z, 380, sd + 5, 4)) + DM.Smooth((q - 260) / 900) * (30 + 210 * Noise.Ridged(x / 1300, z / 1300, 5, sd + 9)) + canopy(x, z, q), bed = floor - 0.6 - DM.Smooth((q - 12) / 70) * 15; double isle = Noise.Fbm(x / 420, z / 420, 3, sd + 21); if (q > 420 && isle > 0.2) bed = Math.Max(bed, floor - 12 + (isle - 0.2) * 320 * DM.Smooth((q - 420) / 300)); return DM.Lerp(bed, hills, sea);
                    }; break;
                default:
                    spec.Height = (x, z, g, d) => { double q = Beyond(x, z); if (q < 5) return floor - 1.5; return floor - 0.4 + DM.Smooth((q - 26) / 230) * (6 + 44 * N01(x, z, 330, sd + 5, 4)) + DM.Smooth((q - 200) / 900) * (170 * N01(x, z, 760, sd + 9, 4) + 90 * Noise.Ridged(x / 1500, z / 1500, 4, sd + 11)) + canopy(x, z, q); }; break;
            }
            spec.Paint = (x, z, h, s, d) => { double q = Beyond(x, z), leaf = Snowy ? 0 : DM.Smooth((wood(x, z) - 0.38) / 0.12) * DM.Smooth((q - 20) / 40); return new F4((float)(DM.Clamp01(Noise.Fbm(x / 80, z / 80, 3, sd + 7) * 1.4 + 0.35) * (1 - leaf)), (float)leaf, 0, 0); };
            return spec;
        }

        /// <summary>0..1: how much of a wood there is at a place outside.</summary>
        private double Wooded(double x, double z) { return DM.Smooth((Noise.Fbm(x / 210, z / 210, 3, _seed + 41) + 0.17) / 0.34); }

        private void Woods()
        {
            var v = _b.Venue; if (v.Vista == Vista.Terraces) return;
            Scatter(15, 330, 0, 1, (x, z, h, s, d) =>
            {
                double q = Beyond(x, z); if (q < 14 || q > 235) return 0; var at = v.SideAt(x, z); if (at == Side.Bank ? q < 60 : at != Side.Open && q < 190) return 0; double k = Wooded(x, z); return s > 0.34 ? 0 : k > 0.42 ? 0.72 : 0.035;
            }, (p, d, r) => Tree(p, r.Range(9, 15), r, Beyond(p.x, p.z) < 70 ? 0.35 : 0.2));
        }
    }
}
