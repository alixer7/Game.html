using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    public sealed partial class Scenery
    {
        /// <summary>
        /// Walks a jittered grid over the area around the track and offers every point to the caller. want returns the
        /// chance (0..1) for a point from x, z, height, slope and distance to the road. It is asked from several threads.
        /// </summary>
        private void Scatter(double gap, double margin, double nearest, int seed, Func<double, double, double, double, double, double> want, Action<V3, double, Rng> place)
        {
            var r = new Rng(_seed * 7919 + seed); V3 a = _d.Min, b = _d.Max; int nx = (int)((b.x - a.x + margin * 2) / gap), nz = (int)((b.z - a.z + margin * 2) / gap); if (nx < 1 || nz < 1) return;

            // The dice are thrown one after the other, the questions to the land are answered in parallel, the planting keeps the order.
            var spots = new Spot[nx * nz];
            for (int j = 0; j < nz; j++) for (int i = 0; i < nx; i++) spots[j * nx + i] = new Spot { X = a.x - margin + (i + r.Next()) * gap, Z = a.z - margin + (j + r.Next()) * gap, Roll = r.Next(), Seed = r.Range(0, 1 << 28) };
            Rows.Run(nz, j =>
            {
                for (int i = 0; i < nx; i++)
                {
                    ref Spot p = ref spots[j * nx + i];
                    p.D = _field.Distance(p.X, p.Z, 200); if (p.D < nearest) continue;
                    p.H = LandAt(p.X, p.Z); if (!double.IsNaN(_land.Water) && p.H < _land.Water + 0.6) continue;
                    double up = LandNormal(p.X, p.Z).y; p.Taken = p.Roll < want(p.X, p.Z, p.H, 1 - up, p.D);
                    if (p.Taken && _b.Open != null)
                    {
                        // nothing stands on the very edge of a cliff: seen from afar the edge is cut off
                        double drop = 0; for (int e = 0; e < 4; e++) drop = Math.Max(drop, p.H - LandAt(p.X + (e < 2 ? 5 : -5), p.Z + ((e & 1) == 0 ? 5 : -5))); if (drop > 2.5 + 9 * Math.Sqrt(1 - up * up) / Math.Max(up, 0.2)) p.Taken = false;
                    }
                }
            });
            foreach (var p in spots) if (p.Taken) place(new V3(p.X, p.H, p.Z), p.D, new Rng(p.Seed));
        }

        private struct Spot { public double X, Z, Roll, D, H; public int Seed; public bool Taken; }

        private static double Quality(double d) { return d < 42 ? 1 : d < 110 ? 0.6 : 0.3; }

        private bool Room(in V3 p, double r, double h) { return _field.Clear(p.x, p.z, r, p.y - 1, p.y + h, 2.5); }

        private void Crowned(in V3 c, double r, double h, double density) { _d.Crowns.Add(new Crown { P = c, R = new V3(r, h, r), Density = density }); }

        private void Trunk(in V3 p, double r, double d) { if (d < 40) _b.Collision.Box(new Pose(p + V3.Up * 2, Qd.Identity), new V3(r, 2.5, r), Surf.Barrier); }

        /// <summary>Grass along the verge. Small, close to the car and therefore what the eye reads speed from.</summary>
        private void Verge(double step, double reach, double height, C32 a, C32 b, double wide, int seed, double thin = 0)
        {
            var r = new Rng(_seed * 31 + seed);
            foreach (var road in _d.Roads) for (double s = 3; s < road.Length; s += step) for (int side = -1; side <= 1; side += 2)
            {
                var e = EdgeAt(road, s, side > 0, out Span sp); if (sp == null) continue; var n = road.Sample(s); if (n.U.y < 0.8) continue;
                double off = Reach(e, sp) + 0.5 + r.Next() * r.Next() * reach, x = (side > 0 ? n.WR : -n.WL) + side * off; V3 q = n.Point(x, 0); double h = LandAt(q.x, q.z); if (q.y - h > 9 || h > q.y + 6) continue; if (!double.IsNaN(_land.Water) && h < _land.Water + 0.8) continue;
                if (Noise.Fbm(q.x / 22, q.z / 22, 2, _seed + seed) < thin + (r.Next() - 0.5) * 0.5) continue; if (_field.Distance(q.x, q.z, 3) < 0.45) continue; if (_d.Ground != null && _d.Ground.SurfaceAt(q.x, q.z) != _d.Ground.Surface) continue; V3 nn = LandNormal(q.x, q.z); if (nn.y < 0.75) continue;
                _m.At(q, true); Plants.Tuft(_m, new V3(q.x, h, q.z), height * r.Range(0.6, 1.35), r, r.Chance(wide), C32.Lerp(a, b, (float)r.Next()), V3.Lerp(V3.Up, nn, 0.5).Normalized);
            }
        }

        /// <summary>Rows of vines that follow a stretch of road on both sides, as far as the ground allows.</summary>
        private void Vineyard(Road road, double s0, double s1, int rows, int seed)
        {
            var r = new Rng(_seed * 31 + seed); const double Step = 2.6;
            for (int side = -1; side <= 1; side += 2) for (int k = 0; k < rows; k++) for (double s = s0 + r.Range(0, Step); s < s1; s += Step)
            {
                var n = road.Sample(s); double x = side * ((side < 0 ? n.WL : n.WR) + 6.8 + k * 3.2); V3 p = n.P + n.R * x, along = new V3(n.T.x, 0, n.T.z).Normalized; if (_field.Distance(p.x, p.z, 12) < 5.5 || LandNormal(p.x, p.z).y < 0.79) continue;
                p.y = LandAt(p.x, p.z); _m.At(p); Plants.Vine(_m, p, along, r.Range(1.15, 1.5), r);
            }
        }

        private void CoastNature()
        {
            int sd = _seed; double kept = Kept; var road = _d.Roads[0]; double v0 = road.MarkS("terraces") + 30, v1 = road.MarkS("cove") + 10; const int Rows = 10; var vines = new System.Collections.Generic.List<V3>(); for (double s = v0; s <= v1; s += 9) vines.Add(road.Sample(s).P);
            Func<double, double, bool> tilled = (x, z) => { foreach (var q in vines) if (DM.Sq(q.x - x) + DM.Sq(q.z - z) < DM.Sq(25 + Rows * 3.2)) return true; return false; };
            Func<double, double, double> grove = (x, z) => DM.Smooth((Noise.Fbm(x / 130, z / 130, 3, sd + 41) - 0.02) / 0.22);
            // umbrella pines in groves, spilling onto the slopes
            Scatter(11, 190, 7 + kept, 1, (x, z, h, s, d) => h < 3 || s > 0.3 || tilled(x, z) ? 0 : grove(x, z) * (d < 60 ? 0.42 : 0.5), (p, d, r) =>
            {
                double h = r.Range(7.5, 14.0); if (!Room(p, h * 0.34, h)) { h = r.Range(4.5, 6.5); if (!Room(p, h * 0.34, h)) return; } _m.At(p);
                Plants.StonePine(_m, p, h, r, Quality(d)); Trunk(p, 0.3, d); Crowned(p + V3.Up * (h * 0.86), h * 0.4, h * 0.17, 0.55);
            });
            // cypress rows near the start, single ones elsewhere
            Scatter(26, 150, 8 + kept, 2, (x, z, h, s, d) => h < 6 || s > 0.25 || tilled(x, z) ? 0 : 0.10 + 0.14 * (1 - grove(x, z)), (p, d, r) => { double h = r.Range(8, 14); if (!Room(p, 1.6, h)) return; _m.At(p); Plants.Cypress(_m, p, h, r, Quality(d)); Trunk(p, 0.35, d); Crowned(p + V3.Up * (h * 0.5), h * 0.09, h * 0.48, 1.2); });
            Scatter(8, 70 + kept, 3.2 + kept * 0.6, 3, (x, z, h, s, d) => h < 2 || s > 0.42 || tilled(x, z) ? 0 : 0.16 + 0.34 * DM.Smooth((Noise.Fbm(x / 45, z / 45, 2, sd + 43) - 0.05) / 0.2), (p, d, r) => { double h = r.Range(0.8, 2.3); if (!Room(p, h * 0.6, h)) return; _m.At(p); Plants.Bush(_m, p, h, r, r.Chance(0.72) ? 0 : 1, r.Range(0.42, 0.68), d < 40 ? 4 : 3); Crowned(p + V3.Up * (h * 0.45), h * 0.6, h * 0.5, 0.9); });
            // broken limestone on slopes and along the shore
            Scatter(15, 150, 5 + kept, 4, (x, z, h, s, d) => tilled(x, z) ? 0 : h < 5 ? 0.5 : DM.Smooth((s - 0.10) / 0.25) * 0.45, (p, d, r) => { double s = r.Range(0.5, 2.6) * (r.Chance(0.12) ? 2 : 1); if (!Room(p, s, s * 1.5)) return; _m.At(p); Kit.Rock(_m, p, new V3(s, s * r.Range(0.55, 0.95), s * r.Range(0.7, 1.2)), r.Range(1, 99999), C32.From(r.Range(0, 0.4), 0, 1, 0)); });
            Verge(0.85, 5.5, 0.55, C32.From(0.72, 0.78, 0.42, 1), C32.From(0.95, 0.86, 0.52, 1), 0.45, 11, -0.02);
            if (kept > 0) { Vines(road, v0 - 20, v1 + 40, 1, kept + 2, 9); Vines(road, v0 - 20, v1, -1, kept + 2, 9); } else Vineyard(road, v0, v1, Rows, 15);
        }
    }
}
