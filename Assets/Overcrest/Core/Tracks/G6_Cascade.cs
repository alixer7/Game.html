using System;

namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// The way of the water. From a terrace 56 metres up a leap onto a steep meadow, through a green bowl and over the steps of a
        /// stone stair onto a roof that is itself a bowl, with an opening in its middle through which the water falls. Round it and down
        /// the great fall into the valley, about the lake, and back below the roof: the lower storey is the same bowl once more, driven
        /// the other way round, and leaves through a curtain of water.
        /// </summary>
        private static TrackInfo Cascade()
        {
            return new TrackInfo
            {
                Id = "cascade", Name = "Cascade", Tagline = "Fall with the water, finish behind it", Difficulty = 4, Grounds = true, Theme = 11, Seed = 206, Accent = 0x00B8A9, Accent2 = 0xFFB02E, Surfaces = new[] { "Asphalt", "Grass", "Dirt", "Wet" },
                Design = b =>
                {
                    var g = b.Stadium(400, 300, Vista.Hills); b.Venue.Put(Side.Rock, 286, 356).Put(Side.Stand, 356, 52).Put(Side.Bowl, 84, 172).Lift(290, 350, 56, 9).Lift(350, 52, 40, 10).Lift(184, 284, 19, 8); b.Venue.Rest = Side.Bank;
                    double Far(double x, double z, double ox, double oz) => Math.Sqrt(DM.Sq(x - ox) + DM.Sq(z - oz)); double Turn(double x, double z, double ox, double oz) { double a = DM.Atan2(x - ox, z - oz) * DM.RAD2DEG; return a < 0 ? a + 360 : a; }
                    double Between(double a, double from, double to, double soft) { double m = ((a - (from + to) * 0.5) % 360 + 540) % 360 - 180; return DM.Smooth(((to - from) * 0.5 - Math.Abs(m)) / soft + 0.5); }
                    void Axis(double x, double z, double ox, double oz, double yaw, out double d, out double side) { DM.SinCos(yaw * DM.DEG, out double s, out double c); d = (x - ox) * s + (z - oz) * c; side = (x - ox) * c - (z - oz) * s; }
                    const double CX = -108, CZ = -143; double Rise(double x, double z) { double d = Far(x, z, CX, CZ); return 11 * DM.Smooth((d - 50) / 46) * Between(Turn(x, z, CX, CZ), 152, 344, 84) * DM.Smooth((150 - d) / 42); }

                    // four levels: valley 0, hanging terrace 19, green bowl 28, upper terrace 56 with the start on a shelf of the rock
                    g.Level(Area.Poly(-20, -26, -20, -130, -33, -162, -15, -188, -6, -200, -6, -330, -440, -330, -440, 60, -40, 60), 19, 9); g.Level(Area.Round(66, 134, 270, 244, 96), 28, 36);
                    g.Level(Area.Blob(-420, 52, -300, 74, -196, 112, -124, 144, -84, 190, -84, 256, -120, 340, -420, 340), 56, 22); g.Level(Area.Blob(-330, 110, -300, 126, -286, 156, -306, 190, -420, 220, -420, 100), 63, 44);
                    g.Change((x, z, h) => { Axis(x, z, -101, 208, 78, out double d, out double q); return d < 0.2 ? h : DM.Lerp(h, 54.6 - Ground.Fall(d, 215, 20, 26.6), DM.Smooth((66 - Math.Abs(q)) / 30) * DM.Smooth((190 - d) / 40)); });
                    g.Change((x, z, h) => { double d = Far(x, z, 52, 131); return h + 14 * DM.Smooth((d - 72) / 72) * Between(Turn(x, z, 52, 131), 4, 172, 50) * DM.Smooth((196 - d) / 40); });

                    // the stair: three treads of stone beside a grass ramp
                    double Tread(double x, double z, double at, double y) { Axis(x, z, 88, 36, 245, out double d, out _); return y - (d - at) * 0.024; }
                    Area Step(double from, double to, double left, double right) { DM.SinCos(245 * DM.DEG, out double s, out double c); double m = (from + to) * 0.5, q = (left + right) * 0.5; return Area.Box(88 + s * m + c * q, 36 + c * m - s * q, right - left, to - from, 245); }
                    g.Level(Step(0, 186, -12, 40), (x, z) => { Axis(x, z, 88, 36, 245, out double d, out _); return DM.Lerp(28, 19, DM.Smooth(d / 176) * 0.4 + DM.Clamp01(d / 176) * 0.6); }, 20);

                    // the bowl in the terrace, the hall below it, and the slope of the great fall that leans against it
                    g.Change((x, z, h) => h + Rise(x, z)); g.Level(Area.Poly(20, -244, -206, -244, -206, -54, -20, -54, 74, -10, 118, 12, 150, -6, 190, -30, 190, -60, 60, -110, 20, -130), (x, z) => Rise(x, z), 7);
                    g.Change((x, z, h) => { Axis(x, z, -24, -175, 55, out double d, out double q); return d < -9 ? h : Math.Max(h, (17 - Ground.Fall(d, 268, 18, 17)) * DM.Smooth((35 - Math.Abs(q)) / 17) * DM.Smooth((d + 9) / 7)); });
                    g.Ridge(108, -214, 20, -216, 17, 4.5, 0.2);
                    // two swells in the dirt bend about the lake: the car gets light where it needs its grip
                    g.Change((x, z, h) => { double d = Far(x, z, 204, -144), a = Turn(x, z, 204, -144); if (d < 50 || d > 150) return h; double Swell(double at) { double u = Math.Abs(a - at) / 30; return u >= 1 ? 0 : 1 - DM.Smooth(u); } return h + 3.3 * (Swell(38) + Swell(118)) * DM.Smooth((d - 50) / 26) * DM.Smooth((150 - d) / 28); });
                    var top = Area.Poly(-20, -46, -20, -130, -33.2, -161.9, -14.8, -188.1, -6, -200, -6, -252, -214, -252, -214, -46); var roof = g.Deck(top.Less(Area.Disc(CX, CZ, 26)), (x, z) => 19 + Rise(x, z), Surf.Asphalt, 1.8).Look(true);
                    g.Block(Step(-6, 46, -34, 10), (x, z) => Tread(x, z, 0, 28.1), Surf.Asphalt).Look(true, 245); g.Block(Step(46, 108, -34, 10), (x, z) => Tread(x, z, 46, 25.0), Surf.Asphalt).Look(true, 245); g.Block(Area.Poly(4.5, -40.4, -14.1, -0.6, -70.3, -26.8, -61.4, -46, -20, -46, -20, -51.8), (x, z) => Tread(x, z, 108, 21.6), Surf.Asphalt).Look(true, 245);

                    g.Pond(Area.Round(172, -146, 150, 86, 40), -0.6, 2.4, 9, 0.3, 0.3); g.Pond(Area.Blob(10, -36, 60, -14, 108, 6, 116, -6, 70, -26, 20, -48), -0.6, 1.2, 5, 0.25, 0.3); g.Pond(Area.Disc(CX, CZ, 29), -0.5, 1.4, 5, 0.3, 0.2);
                    g.Paint(Area.Box(-12, -76, 16, 44), Surf.Water); g.Paint(Area.Poly(-6, -244, -206, -244, -206, -54, -20, -54), Surf.Wet, true); g.Paint(Area.Blob(-196, 120, -172, 136, -166, 206, -172, 214, -190, 214, -194, 206), Surf.Water); g.Paint(Area.Blob(-192, 226, -170, 226, -164, 290, -190, 290), Surf.Water);

                    var r = b.Road("main", new V3(-312, 63, 142), 36); r.Speed(220).Width(22).Now().Land().Edges(EdgeDef.None).Follow().Straight(16).Start().Straight(20);
                    r.Course().To(-252, 206, 2).Do(q => q.Trace()).To(-200, 220, 2).To(-150, 200, 1).Do(q => q.Bare(false).Land()).To(-101, 208, 0.2).End(78); r.Free().Leap(235, 165);
                    r.Land().Bare().Surface(Surf.Grass).Width(34).Follow().Course().To(4, 228, 4).Do(q => q.CP().Wide(22)).To(70, 230, 4).To(152, 128, 4).To(140, 76, 4).To(94, 41, 2).Do(q => q.Trace().Width(60).CP().Wide(30)).To(-74, -39, 2)
                        .Do(q => q.Bare(false).Land(roof).Surface(Surf.Asphalt).Width(24)).To(-146, -74, 2).To(-184, -143, 2).To(-146, -208, 2).Do(q => q.CP().Wide(18)).To(-84, -212, 2).To(-24, -175, 0.2).End(55);
                    r.Free().Leap(235, 160); r.Land().Surface(Surf.Dirt).Width(28).Follow().Course().To(98, -90, 3).Do(q => q.CP().Wide(20)).Lean(8).To(150, -60, 3).To(210, -50, 3).Do(q => q.Edges(EdgeDef.Quarter(8.5, 82, 4, Surf.Asphalt), EdgeDef.None)).To(298, -142, 3).To(212, -236, 3)
                        .Do(q => q.Edges(EdgeDef.None).Surface(Surf.Asphalt).Width(22)).To(130, -240, 3).Do(q => q.CP().Wide(18).Blend(3.5, 14)).Lean(0).To(0, -230, 2).To(-108, -220, 2).To(-185, -143, 2).Do(q => q.CP().Wide(18)).To(-108, -70, 2).To(-20, -74, 1).To(40, -58, 2).Do(q => q.Finish().Wide(18)).To(116, -20).End();
                    b.Route("main", (r, 16, r.Length));
                    g.With(s =>
                    {
                        for (int i = 0; i < 8; i++) { DM.SinCos((i * 45 + 22.5) * DM.DEG, out double sn, out double cs); s.Column(CX + sn * 41, CZ + cs * 41, 17.2 + Rise(CX + sn * 41, CZ + cs * 41), 1.6); }
                        foreach (var (x, z) in new[] { (-196.0, -64.0), (-196, -236), (-20, -236), (-30, -120) }) s.Column(x, z, 17.2 + Rise(x, z), 1.6);
                        for (int i = 0; i < 12; i++) { DM.SinCos(i * 30 * DM.DEG, out double s0, out double c0); DM.SinCos((i + 1) * 30 * DM.DEG, out double s1, out double c1); s.Fall(CX + s0 * 26, CZ + c0 * 26, CX + s1 * 26, CZ + c1 * 26, 19.1, -0.5, 1.6, false); }
                        var hall = Area.Poly(-6, -248, -210, -248, -210, -50, -20, -50, -20, -130, -30, -160, -12, -188); foreach (int n in new[] { 0, 1, 2 }) s.Halo(CX, CZ, 34 + n * 30, (x, z) => 17.2 + Rise(x, z), hall, 0.7, n * 7);
                        s.Tank(-25, -74, 5, 40, 19, 0.9); s.Fall(-20, -56, -20, -92, 19.8, 0.1, 2.6, false); s.Fall(26, -30, 56, -16, 24, -0.6, 3); s.Fall(70, -9, 96, 3, 27, -0.6, 3); s.Fall(-196, 112, -160, 132, 56, 19.3, 4, false);
                        s.Arch(-286, 176, 40, 44, 20, 4); s.Spire(172, -146, 40, 0, 7);
                        s.Grove(Plant.Pine, Area.Blob(20, 90, 50, 84, 78, 100, 82, 130, 54, 146, 24, 126), 13, 9, 13); s.Grove(Plant.Pine, Area.Blob(140, -98, 200, -94, 196, -84, 150, -82), 14, 8, 11);
                    });
                }
            };
        }
    }
}
