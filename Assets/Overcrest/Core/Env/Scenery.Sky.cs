using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    /// <summary>
    /// Mountain tops above a sea of clouds, and what a designer places on them: the foot of a cable that leads into space, a dam between two
    /// summits, rings to fly through, airships at their masts.
    /// </summary>
    public sealed partial class Scenery
    {
        /// <summary>
        /// The foot of a cable that hangs down from space: four legs lean together over x, z, rings tie them, a clamp holds the cable, and a
        /// cabin is on its way up. foot: how far from the middle the legs stand; they are solid. yaw: bearing of the first of them.
        /// </summary>
        public void Tether(double x, double z, double foot, double height, double yaw = 45)
        {
            V3 p = On(x, z); var o = new Pose(p, Qd.Identity); const int N = 16, K = 40; double neck = 2.6 + foot * 0.05; _m.At(p);
            double Out(double t) { return neck + (foot - neck) * DM.Pow(1 - t, 2.3); }
            void Hoop(double r, double y, double wide, double tall) { _m.Lathe(Mat.PanelLight, o, new[] { r - wide, y - tall, r, y - tall * 0.6, r, y + tall * 0.6, r - wide, y + tall, r - wide - 0.4, y, r - wide, y - tall }, K, Kit.W, true); _m.Lathe(Mat.LightAccent, o, new[] { r + 0.03, y - tall * 0.16, r + 0.03, y + tall * 0.16 }, K, Kit.W, true); }
            for (int leg = 0; leg < 4; leg++)
            {
                DM.SinCos((yaw + leg * 90) * DM.DEG, out double s, out double c); V3 away = new V3(s, 0, c), side = new V3(c, 0, -s); V3 At(double t) { return p + away * Out(t) + V3.Up * (height * t); }
                for (int i = 0; i < N; i++)
                {
                    double t = (i + 0.5) / N, w = DM.Lerp(5.2, 2.0, DM.Smooth(t * 1.2)), h = DM.Lerp(3.0, 1.4, t); V3 a = At(i / (double)N), b = At((i + 1.0) / N), d = (b - a).Normalized * 0.12, back = V3.Cross(side, d).Normalized; if (V3.Dot(back, away) < 0) back = -back;
                    _m.Beam(Mat.PanelLight, a - d, b + d, back, w, h, Kit.W, 0.4); _m.Beam(Mat.PanelDark, a - d + back * (h * 0.5), b + d + back * (h * 0.5), back, w * 0.46, 0.14, Kit.W);
                    for (int e = -1; e <= 1; e += 2) _m.Beam(Mat.LightAccent, a + side * (e * w * 0.5), b + side * (e * w * 0.5), back, 0.10, h * 0.34, Kit.W);
                }
                V3 shoe = At(0); var turn = Qd.Look(away, V3.Up); Kit.Prism(_m, Mat.Concrete, new Pose(shoe - V3.Up * 0.4 + away * 0.6, turn), 4.4, 4.0, 3.2, 2.6, 3.0, 0.2, Kit.Grey(0.8)); Solid(new Pose(shoe + V3.Up * 1.2 + away * 0.6, turn), new V3(4.0, 1.5, 3.6)); Around(shoe.x, shoe.z, 5);
            }
            Hoop(Out(0.24) + 2.6, height * 0.24, 1.8, 1.0); Hoop(Out(0.48) + 2.4, height * 0.48, 1.6, 0.9); Hoop(Out(0.72) + 2.2, height * 0.72, 1.5, 0.8);
            // the clamp, and above it the cable: a dark line with a lamp every ninety metres, until the haze takes it
            _m.Lathe(Mat.PanelLight, o, new[] { neck + 1.0, height * 0.94, neck + 2.6, height * 0.97, neck + 2.6, height + 3, neck + 0.6, height + 7, 2.4, height + 9, 1.6, height + 15 }, K, Kit.W, true); _m.Lathe(Mat.LightAccent, o, new[] { neck + 2.65, height + 0.4, neck + 2.65, height + 1.6 }, K, Kit.W, true);
            _m.Lathe(Mat.PanelDark, o, new[] { 1.15, 0.2, 1.15, height + 10, 1.0, 700, 0.9, 3000 }, 10, Kit.W); _m.Lathe(Mat.PanelDark, o, new[] { 6.5, 0, 6.0, 1.6, 2.6, 2.8, 1.3, 6.5 }, 28, Kit.W); _m.Lathe(Mat.Holo, o, new[] { 6.1, 1.62, 5.2, 1.92 }, 28, Kit.W, true); Drum(p, 6.2, 1, 4);
            for (int i = 1; i <= 9; i++) { double y = height + 20 + i * 90; _m.Lathe(Mat.LightAccent, o, new[] { 1.2, y - 0.9, 1.75, y - 0.5, 1.75, y + 0.5, 1.2, y + 0.9 }, 10, Kit.W); }
            void Cabin(double y, double k) { _m.Lathe(Mat.PanelLight, o, new[] { 1.2, y - 9 * k, 3.4 * k, y - 7.6 * k, 5.4 * k, y - 4 * k, 5.6 * k, y - 1.4 * k }, 28, Kit.W); _m.Lathe(Mat.Facade, o, new[] { 5.45 * k, y - 1.4 * k, 5.45 * k, y + 2.6 * k }, 28, Kit.Grey(0.3)); _m.Lathe(Mat.PanelLight, o, new[] { 5.6 * k, y + 2.6 * k, 5.4 * k, y + 4.6 * k, 3.2 * k, y + 7.8 * k, 1.2, y + 9 * k }, 28, Kit.W); _m.Lathe(Mat.LightAccent, o, new[] { 5.64 * k, y - 1.75 * k, 5.64 * k, y - 1.45 * k }, 28, Kit.W, true); }
            Cabin(height + 62, 1.15); Cabin(height + 340, 1.3);
        }

        /// <summary>A great ring over a road, so many metres behind one of its marks. Skipped where another road would cut it.</summary>
        public void Hoop(Road road, string mark, double ahead, double radius) { SkyRing(road, road.MarkS(mark) + ahead, radius); }

        /// <summary>A tower with decks and gardens that stands in the clouds; height above its foot at the place's own ground.</summary>
        public void Spindle(double x, double z, double height, double radius) { SkyTower(On(x, z, -6), height, radius, new Rng((int)(x * 31 + z * 57) ^ _seed)); Around(x, z, radius * 1.4); }

        /// <summary>Pines, boulders and grass on every meadow, airships between the summits, and then what the track itself has ordered.</summary>
        private void Highland()
        {
            int sd = _seed; Func<double, double, double> wood = (x, z) => _b.Ground.SurfaceAt(x, z) != Surf.Grass ? 0 : DM.Smooth((Noise.Fbm(x / 120, z / 120, 3, sd + 41) + 0.04) / 0.24); double low = CloudTop + 8, kept = Kept * 0.5;
            Scatter(7.5, 150, 6 + kept, 1, (x, z, h, s, d) => s > 0.24 || h < low ? 0 : wood(x, z) * 0.55, (p, d, q) => { double h = q.Range(5, 13) * (q.Chance(0.2) ? 0.55 : 1); if (!Room(p, h * 0.25, h)) return; _m.At(p); if (q.Chance(0.62)) Plants.Fir(_m, p, h, q, Quality(d)); else Plants.StonePine(_m, p, h, q, Quality(d)); if (h > 5) Trunk(p, 0.33, d); Crowned(p + V3.Up * (h * 0.5), h * 0.2, h * 0.4, 0.8); });
            Scatter(15, 150, 5 + kept, 3, (x, z, h, s, d) => h < low || _b.Ground.SurfaceAt(x, z) != Surf.Grass ? 0 : 0.10 + DM.Smooth((s - 0.10) / 0.25) * 0.5, (p, d, q) => { double s = q.Range(0.6, 2.4) * (q.Chance(0.15) ? 2.2 : 1); if (!Room(p, s, s * 1.5)) return; _m.At(p); Kit.Rock(_m, p, new V3(s, s * q.Range(0.6, 1.0), s * q.Range(0.7, 1.2)), q.Range(1, 99999), C32.From(q.Range(0, 0.4), 0, 1, 0)); });
            Works();
            uint[] ca = { 0xFFA51F, 0x16C6E8, 0xF2F4F7, 0xE8432F }; var r = new Rng(sd + 3); for (int i = 0; i < 4; i++) { double z0 = _d.Min.z + (_d.Max.z - _d.Min.z) * (i + 0.3) / 4, x0 = i % 2 == 0 ? _d.Min.x - 190 : _d.Max.x + 210, y = CloudTop + r.Range(60, 150); Airship(new[] { new V3(x0, y, z0 - 260), new V3(x0 + 40, y + 12, z0 + 260), new V3(x0 + (i % 2 == 0 ? -300 : 300), y + 24, z0 + 200), new V3(x0 + (i % 2 == 0 ? -280 : 280), y + 8, z0 - 240) }, ca[i], i); }
        }
    }
}
