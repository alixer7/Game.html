using System;

namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// A sundial as large as a valley. Two craters lie side by side, 22 metres deep, and on the saddle between them stands the needle.
        /// Everything is fast and wide here: down the start hill, over the rim, once round the western crater, between the legs of the
        /// needle in flight, round the eastern one, along the avenue of the hours and over the rim again. Then the road turns into the
        /// long shadow and follows it up to the foot of the needle, straight into the last light.
        /// </summary>
        private static TrackInfo LongShadow()
        {
            return new TrackInfo
            {
                Id = "long-shadow", Name = "Long Shadow", Tagline = "Round the great sundial, into the last light", Difficulty = 4, Grounds = true, Theme = 12, Seed = 207, Accent = 0xFF8A1F, Accent2 = 0x2FB6FF, Surfaces = new[] { "Asphalt", "Grass", "Dirt", "Wet" },
                Design = b =>
                {
                    var g = b.Stadium(500, 370, Vista.Terraces, 22); b.Venue.Put(Side.Stand, 140, 214).Put(Side.Bowl, 282, 356).Put(Side.Open, 36, 78).Lift(104, 136, 62, 14); b.Venue.Rest = Side.Bank;
                    // the two craters (west and east), the middle of the dial, and the circle of stones in the western one
                    const double WX = -240, WZ = -90, EX = 232, EZ = -3, GX = -38.4, GZ = -22.8, HX = -189.5, HZ = 17, Disc = 26;
                    // the northern half of the western crater hangs ten metres higher, so the road round it climbs towards the saddle
                    double West(double x, double z) { double d = Far(x, z, WX, WZ), t = 10 * Between(Turn(x, z, WX, WZ), 290, 112, 60); return 22 - t * DM.Smooth((d - 118) / 66) - (22 - t) * DM.Smooth((d - 165) / 86); }
                    // and where the flight through the needle comes down the eastern one starts high and falls away under the car
                    double East(double x, double z) { double d = Far(x, z, EX, EZ), t = 15 * Between(Turn(x, z, EX, EZ), 224, 330, 34); return (24 - t * DM.Smooth((d - 128) / 50)) * (1 - DM.Smooth((d - 178) / 84)); }
                    g.Change((x, z, h) => { double w = West(x, z), e = East(x, z); return h - Math.Sqrt(w * w + e * e); });
                    // the start hill and the terrace at its foot; they keep out of the eastern crater
                    double Rim(double x, double z, double h, double y) => DM.Lerp(h, Math.Max(h, y), DM.Smooth((Far(x, z, EX, EZ) - 224) / 40));
                    g.Change((x, z, h) => { double far = Area.Round(412, -230, 108, 88, 40).Outside(x, z); return far > 60 ? h : Rim(x, z, h, DM.Lerp(62, h, DM.Smooth(far / 60))); });
                    g.Change((x, z, h) => { Axis(x, z, 360, -238, 250, out double d, out double q); if (d < -8 || d > 250) return h; double y = 62 - 36 * DM.Smooth(d / 170); return DM.Lerp(h, Rim(x, z, h, y), DM.Smooth((78 - Math.Abs(q)) / 56) * DM.Smooth((250 - d) / 40)); });
                    // the way down from the table into the crater follows the flight of a fast car
                    g.Change((x, z, h) => { double d = -20 - x, q = z + 291; if (d < -6 || d > 230) return h; double y = 26 - Ground.Fall(d, 385, 14.5, 18); y = DM.Lerp(y, Math.Min(h, y), DM.Smooth((d - 110) / 50)); return DM.Lerp(h, y, DM.Smooth((58 - Math.Abs(q)) / 26) * DM.Smooth((d + 6) / 6)); });
                    var table = g.Block(Area.Poly(188, -322, 188, -268, -20, -262, -20, -322), 26, Surf.Asphalt).Look(true, 90);
                    // Low waves in both bends: the car gets light just where it needs its grip.
                    g.Change((x, z, h) => { double w = Far(x, z, WX, WZ), e = Far(x, z, EX, EZ); return h + 1.9 * Wave(Turn(x, z, WX, WZ), 248, 25) * DM.Smooth((w - 128) / 40) * DM.Smooth((252 - w) / 30) + 2.1 * (Wave(Turn(x, z, EX, EZ), 128, 25) + Wave(Turn(x, z, EX, EZ), 52, 24)) * DM.Smooth((e - 142) / 40) * DM.Smooth((265 - e) / 30); });
                    // shallow water along the inner side of the eastern bend: the short way costs grip
                    g.Paint(Area.Ring(EX, EZ, 160, 194, 74, 110), Surf.Water);
                    // the disc on the saddle, and the ramp in the shadow that leads up to it
                    g.Level(Area.Disc(GX, GZ, Disc), 19, 14);
                    g.Change((x, z, h) => { Axis(x, z, GX - Disc * 0.7071, GZ + Disc * 0.7071, 315, out double s, out double q); return s < -4 || s > 124 ? h : Math.Max(h, DM.Lerp(h, 19 - 0.105 * s + 0.105 * s * s / 248, DM.Smooth((42 - Math.Abs(q)) / 26) * DM.Smooth((s + 4) / 4) * DM.Smooth((124 - s) / 70))); });
                    // nothing sticks up behind it where a car has just taken off
                    g.Change((x, z, h) => { Axis(x, z, GX + Disc * 0.7071, GZ - Disc * 0.7071, 135, out double d, out double q); return d < -4 || d > 130 ? h : DM.Lerp(h, Math.Min(h, 19 - 0.0125 * Math.Max(0, d)), DM.Smooth((50 - Math.Abs(q)) / 26)); });
                    double Before(double x, double z, out double q) { Axis(x, z, GX - Disc * 0.866, GZ - Disc * 0.5, 240, out double d, out q); if (d < 85) return d; q = Far(x, z, HX, HZ) - 110; return 85 + 110 * (Turn(x, z, HX, HZ) - 150) * DM.DEG; }
                    g.Change((x, z, h) => { double s = Before(x, z, out double q); if (s < -4 || s > 268 || Far(x, z, HX, HZ) > 200 && s > 120) return h; double y = 19 - 0.14 * s + 0.14 * s * s / 540; return Math.Max(h, DM.Lerp(h, y, DM.Smooth((40 - Math.Abs(q)) / 25) * DM.Smooth((s + 4) / 4))); });
                    // a second, smaller bowl in the floor of the first, round the circle of stones
                    g.Change((x, z, h) => { double d = Far(x, z, HX, HZ); return h + 11 * DM.Smooth((d - 92) / 56) * Between(Turn(x, z, HX, HZ), 178, 262, 60) * DM.Smooth((190 - d) / 40); });

                    var r = b.Road("main", new V3(388, 62, -227), 250); r.Speed(240).Width(22).Now().Land().Edges(EdgeDef.None).Follow().Straight(14).Start().Straight(12);
                    r.Course().To(282, -266, 2).To(186, -297, 1).Do(q => q.Mark("gnomon").Land(table)).To(104, -294, 2).Do(q => q.Boost(66, -7, 6, 10).Tip("Thread the stones: the booster lies behind them")).To(-20, -291, 0.2).End(271);
                    r.Free().Leap(400, 280);
                    r.Land().Bare().Surface(Surf.Grass).Width(38).Follow().Course().To(-184, -287, 3).Do(q => q.CP().Wide(30, 28)).To(-240, -280, 3).Tip("Flat out: the crater's slope carries you", 20).To(-374, -224, 4).To(-430, -90, 3).Do(q => q.CP().Wide(26, 24).Bare(false).Surface(Surf.Dirt).Width(32)).To(-374, 44, 4).To(-240, 100, 3).Do(q => q.Surface(Surf.Asphalt).Width(24).Tip("Straight between the legs of the needle", 60)).To(-105.6, 44.4, 2).To(GX - Disc * 0.7071, GZ + Disc * 0.7071, 0.2).End(135);
                    r.Free().Leap(370, 260);
                    r.Land().Surface(Surf.Dirt).Width(34).Follow().Course().To(152, -192, 4).Do(q => q.CP().Wide(20)).To(232, -208, 4).Do(q => q.Boost(0, 10, 6, 9).Tip("The low line is short, the high line is fast", 30)).To(377, -148, 4).To(437, -3, 3).Do(q => q.CP().Wide(24, 26)).To(377, 142, 4).To(232, 202, 3).Do(q => q.Surface(Surf.Asphalt).Width(26)).To(136, 226, 3).Do(q => q.Mark("avenue")).To(-50, 276, 3).To(-174, 308, 3).Lean(13).To(-263, 271, 3).Do(q => q.CP().Wide(20)).To(-299, 186, 1).Lean(0).To(-299.5, 158, 0.2).End(180);
                    r.Free().Leap(370, 230);
                    r.Land().Bare().Surface(Surf.Grass).Width(36).Follow().Course().To(-299.5, 17, 2).Do(q => q.CP().Wide(26, 36).Bare(false).Surface(Surf.Asphalt).Width(24)).To(-267, -61, 3).To(-189.5, -93, 3).Tip("Follow the shadow to the finish").To(-134.5, -78.3, 2).To(GX - Disc * 0.866, GZ - Disc * 0.5, 1).To(GX, GZ, 0.5).Do(q => q.Finish(false).Wide(24, 25)).To(GX + Disc * 0.866, GZ + Disc * 0.5, 0.2).End(60);
                    r.Trace().Follow().Straight(110);
                    b.Route("main", (r, 14, r.Length));
                    g.With(s =>
                    {
                        s.Needle(GX, GZ, 118, 46, 7.5, 7.5, 97.5, 187.5, 277.5); s.Goal(GX + 4, GZ + 30.1, GX + 30.1, GZ - 4, 17);
                        // the hours: a stone before the booster, two in the avenue, the others on the rims of both craters
                        s.By(r, "gnomon", 20, -3.5, (x, z, w) => s.Stone(x, z, 4.6, 2.4, 13, w)); s.By(r, "gnomon", 94, 0.5, (x, z, w) => s.Stone(x, z, 4.6, 2.4, 15, w)); foreach (int e in new[] { -1, 1 }) { s.By(r, "avenue", 60, e * 17, (x, z, w) => s.Stone(x, z, 5.5, 2.4, 16, w)); s.By(r, "avenue", 170, e * 17, (x, z, w) => s.Stone(x, z, 5.5, 2.4, 16, w)); }
                        for (int i = 0; i < 10; i++) { DM.SinCos((i * 36 + 12) * DM.DEG, out double sn, out double cs); s.Stone(HX + sn * 42, HZ + cs * 42, 4.4, 2.2, 9.5, i * 36 + 12); }
                        for (int i = 0; i < 24; i++) { double a = i * 15; DM.SinCos(a * DM.DEG, out double sn, out double cs); foreach (var (x, z) in new[] { (WX, WZ), (EX, EZ) }) { double at = x < 0 ? 272 : 284, px = x + sn * at, pz = z + cs * at; if (b.Venue.Inside(px, pz) < 24 || Far(px, pz, x < 0 ? EX : WX, x < 0 ? EZ : WZ) < 270 || pz < -210 && px > -60 || !s.Clear(px, pz, 16)) continue; s.Stone(px, pz, 5, 2.4, 13, a); } }
                    });
                }
            };
        }
    }
}
