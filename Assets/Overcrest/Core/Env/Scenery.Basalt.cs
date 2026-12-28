using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    /// <summary>
    /// Columns of cooled lava: broken off along the walls of terraces, standing in the water in bundles, as piers below a bridge.
    /// </summary>
    public sealed partial class Scenery
    {
        /// <summary>One six-sided column whose sides look towards yaw and every 60 degrees from there. from: for every side the height where it begins to show, null = from its foot.</summary>
        private void Shaft(double x, double z, double r, double low, double top, double yaw, int cell, double[] from = null)
        {
            if (top - low < 0.1) return; var m = _m.Part(Mat.Basalt); C32 col = Kit.W; var none = new F4(0, 0, 0, 0); double u0 = cell * 3.0 + 0.80, u1 = cell * 3.0 + 2.20; var c = new V3[6];
            for (int k = 0; k < 6; k++) { DM.SinCos((yaw + 60 * k + 30) * DM.DEG, out double s, out double q); c[k] = new V3(x + s * r, top, z + q * r); }
            for (int k = 0; k < 6; k++)
            {
                double y = from != null ? Math.Max(low, from[k]) : low; if (y > top - 0.05) continue; DM.SinCos((yaw + 60 * k) * DM.DEG, out double s, out double q); V3 n = new V3(s, 0, q), t = new V3(-q, 0, s), a = c[k], b = c[(k + 5) % 6];
                int i0 = MeshSet.V(m, new V3(a.x, y, a.z), n, t, 1, u0, y, none, col), i1 = MeshSet.V(m, a, n, t, 1, u0, top, none, col), i2 = MeshSet.V(m, b, n, t, 1, u1, top, none, col), i3 = MeshSet.V(m, new V3(b.x, y, b.z), n, t, 1, u1, y, none, col);
                MeshSet.T(m, i0, i1, i2); MeshSet.T(m, i0, i2, i3);
            }
            int first = -1; for (int k = 0; k < 6; k++) { V3 p = c[k]; int i = MeshSet.V(m, p, V3.Up, V3.Right, -1, cell * 3.0 + 1.5 + (p.x - x) / r * 0.6, top + (p.z - z) / r * 0.6, none, col); if (k == 0) first = i; }
            for (int k = 1; k < 5; k++) MeshSet.T(m, first, first + k, first + k + 1);
        }

        /// <summary>Broken columns in front of every wall of basalt. They reach half a metre out at most, so what a car hits is still the wall.</summary>
        private void Cliffs()
        {
            const double R = 1.5; int cell = 0;
            foreach (var sheet in _d.Ground.Sheets)
            {
                if (sheet.Wall != Mat.Basalt || sheet.Thick > 0 || sheet.Area == null) continue;
                foreach (var part in sheet.Area.Parts)
                {
                    int n = part.Edges.Length; if (part.Corners == null) continue;
                    for (int e = 0; e < n; e++)
                    {
                        if (part.Edges[e].Inner) continue; double ax = part.Corners[e * 2], az = part.Corners[e * 2 + 1], bx = part.Corners[(e + 1) % n * 2], bz = part.Corners[(e + 1) % n * 2 + 1], l = Math.Sqrt(DM.Sq(bx - ax) + DM.Sq(bz - az)); if (l < 1) continue;
                        double ox = (bz - az) / l, oz = -(bx - ax) / l, yaw = DM.Atan2(ox, oz) * DM.RAD2DEG; int k = Math.Max(1, (int)Math.Round(l / (R * 1.732))); var r = new Rng((int)(ax * 31 + az * 57) ^ _seed);
                        for (int i = 0; i < k; i++)
                        {
                            double t = (i + 0.5) / k, x = DM.Lerp(ax, bx, t), z = DM.Lerp(az, bz, t), edge = _d.Ground.Height(sheet, x - ox * 0.05, z - oz * 0.05), foot = LandAt(x + ox * 1.2, z + oz * 1.2); if (edge - foot < 1.2) continue;
                            double out_ = r.Range(0.08, 0.5) - R * 0.866, top = edge - 0.5 - Math.Min(edge - foot - 0.8, r.Next() < 0.55 ? r.Range(0, 0.7) : r.Range(0.7, 1) * r.Range(0, 0.6) * (edge - foot)); _m.At(new V3(x, edge, z)); Shaft(x + ox * out_, z + oz * out_, R, foot - 0.6, top, yaw, cell++);
                        }
                    }
                }
            }
        }

        /// <summary>
        /// A bundle of columns that stands by itself, highest in the middle, like the pipes of an organ. radius: of the whole bundle, r: of one
        /// column, steep: how much lower the outer ones are (0 = all alike). cars bounce off it as off a round tower.
        /// </summary>
        public void Pipes(double x, double z, double radius, double height, double r = 1.6, double steep = 0.65, double yaw = 25, double foot = double.NaN)
        {
            double low = LandAt(x, z), at = double.IsNaN(foot) ? low : foot; var rnd = new Rng((int)(x * 37 + z * 91) ^ _seed); double pitch = r * 1.7320508; int n = (int)Math.Ceiling(radius / pitch * 1.3) + 1; DM.SinCos(yaw * DM.DEG, out double su, out double cu); DM.SinCos((yaw + 60) * DM.DEG, out double sv, out double cv);
            var tops = new Dictionary<long, double>(); long Key(int u, int v) => ((long)(u + 1000) << 20) | (uint)(v + 1000);
            for (int u = -n; u <= n; u++) for (int v = -n; v <= n; v++)
                {
                    double px = (u * su + v * sv) * pitch, pz = (u * cu + v * cv) * pitch, d = Math.Sqrt(px * px + pz * pz) / radius; double h = rnd.Next(); if (d > 1 - r * 0.5 / radius) continue;
                    tops[Key(u, v)] = at + height * (1 - steep * DM.Pow(d, 1.5)) * (1 - (steep > 0 ? 0.16 : 0) * h) - (steep > 0 && d > 0.72 && h > 0.45 ? height * 0.30 * (h - 0.2) : 0);
                }
            int[] du = { 1, 0, -1, -1, 0, 1 }, dv = { 0, 1, 1, 0, -1, -1 }; var from = new double[6]; int cell = (int)(Math.Abs(x) * 7);
            foreach (var kv in tops)
            {
                int u = (int)(kv.Key >> 20) - 1000, v = (int)(uint)(kv.Key & 0xfffff) - 1000; double px = x + (u * su + v * sv) * pitch, pz = z + (u * cu + v * cv) * pitch, ground = LandAt(px, pz) - 1.0; for (int k = 0; k < 6; k++) from[k] = tops.TryGetValue(Key(u + du[k], v + dv[k]), out double o) ? o - 0.05 : ground;
                _m.At(new V3(px, kv.Value, pz)); Shaft(px, pz, r, ground, kv.Value, yaw, cell++, from);
            }
            Drum(new V3(x, low, z), radius * 0.94, 2, Math.Max(2, Math.Min(12, at - low + height * 0.5))); Around(x, z, radius + 0.5);
        }
    }
}
