using System;

namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// An evening in a park of pavilions whose roofs are the road: over the waves of the first, round the banked plastic of the
        /// second, between the planters of the third and across the lawn on the fourth. From there down onto the square, between the
        /// columns of the hall, along the glass wall and up the spiral of the museum for the last long flight. Whoever falls off a
        /// roof lands on the square and drives on.
        /// </summary>
        private static TrackInfo Promenade()
        {
            return new TrackInfo
            {
                Id = "promenade", Name = "Promenade", Tagline = "Over the roofs of an evening park", Difficulty = 3, Grounds = true, Theme = 10, Seed = 91, Accent = 0xFF4F6A, Accent2 = 0x2BC4FF, Surfaces = new[] { "Asphalt", "Plastic", "Grass" },
                Design = b =>
                {
                    var g = b.Stadium(322, 242, Vista.Bay); b.Venue.Sea(60, 40).Put(Side.Bowl, 220, 322).Put(Side.Pits, 150, 214).Put(Side.Open, 20, 104); b.Venue.Rest = Side.Bank;
                    double cx = 50, cz = -46; double Turn(double x, double z, double ox, double oz) { double a = DM.Atan2(x - ox, z - oz) * DM.RAD2DEG; return a < 0 ? a + 360 : a; } double Far(double x, double z, double ox, double oz) => Math.Sqrt(DM.Sq(x - ox) + DM.Sq(z - oz));
                    // where the two long flights end the ground falls away with the cars
                    g.Change((x, z, h) => { double d = 70 - x, hill = d < 0 ? 0 : 12.6 - (d < 28 ? 0.0046 * d * d : 3.6 + 0.2576 * (d - 28)); hill = hill > 4 ? hill : hill < -4 ? 0 : DM.Sq(hill + 4) / 16; return h + hill * DM.Smooth((44 - Math.Abs(z - 160)) / 22); }); g.Change((x, z, h) => h + 5.5 * DM.Smooth((z - 32) / 20) * DM.Smooth((118 - z) / 68) * DM.Smooth((34 - Math.Abs(x + 6)) / 14));
                    g.Pond(Area.Box(-108, 22, 14, 130), -0.7, 0.5, 3, 0.2, 0.9); g.Pond(Area.Round(-196, 88, 74, 60, 28), -0.5, 1.4, 6, 0.25, 0.4);
                    g.Paint(Area.Round(-176, -160, 200, 80, 14), Surf.Asphalt, true); g.Paint(Area.Round(-20, 4, 190, 56, 10), Surf.Asphalt, true); g.Paint(Area.Round(-100, 160, 110, 80, 10), Surf.Asphalt, true); g.Paint(Area.Ring(cx, cz, 0, 92, 0, 360), Surf.Asphalt, true);

                    // the first pavilion rises out of the square and lies in waves
                    var one = g.Block(Area.Box(-52, -162, 144, 56), (x, z) => 8 * DM.Smooth((x + 124) / 62) + (x < -60 ? 0 : 0.8 * (1 - DM.Cos((x + 60) / 64 * DM.TAU))), Surf.Asphalt).Look(true).Walls(Mat.Facade);
                    // the second is part of a ring, banked like a velodrome
                    var two = g.Block(Area.Ring(cx, cz, 92, 154, 84, 187), (x, z) => { double t = DM.Clamp01((187 - Turn(x, z, cx, cz)) / 103); return 6 + 4.6 * t + (Far(x, z, cx, cz) - 120) * 0.27 * DM.Smooth(t * 5) * DM.Smooth((1 - t) * 5); }, Surf.Polymer).Walls(Mat.Facade);
                    var three = g.Block(Area.Box(170, 28, 66, 98), (x, z) => 9.3 + 3.2 * DM.Smooth((z + 21) / 90), Surf.Asphalt).Look(true).Walls(Mat.Facade);
                    var four = g.Block(Area.Ring(94, 80, 40, 110, 0, 90).Plus(Area.Box(83, 155, 26, 70)), (x, z) => { double a = Turn(x, z, 94, 80); if (a > 180) a -= 360; double t = DM.Clamp01((90 - a) / 90); return 12.5 + 1.6 * t * t + (Far(x, z, 94, 80) - 80) * 0.23 * DM.Smooth(t * 5) * DM.Smooth((1 - t) * 4); }, Surf.Grass).Walls(Mat.Facade);
                    // the museum: a ramp round a glass drum, three quarters of a turn, then a gallery that points north
                    var spiral = g.Block(Area.Ring(cx, cz, 33, 80, 0, 270), (x, z) => { double a = Turn(x, z, cx, cz), t = a / 270; if (a > 315) t = 0; else if (a > 270) t = 1; return 22 * t + (Far(x, z, cx, cz) - 56) * 0.21 * DM.Smooth(t * 4) * DM.Smooth((1 - t) * 6); }, Surf.Asphalt).Walls(Mat.Facade);
                    var gallery = g.Block(Area.Poly(-30, -46, 17, -46, 17, -10, -30, -10), (x, z) => 22 + (z + 46) * 0.06, Surf.Asphalt).Look(true).Walls(Mat.Facade);
                    g.Block(Area.Disc(cx, cz, 33), 28, Surf.Asphalt).Look(true).Walls(Mat.Facade); g.Deck(Area.Box(-100, 160, 66, 84), 11, Surf.Asphalt, 1.2).Look(true);

                    var r = b.Road("main", new V3(-244, 0, -158), 90); r.Speed(220).Width(22).Now().Land().Edges(EdgeDef.None).Follow().Straight(18).Start().Straight(20);
                    r.Course().To(-172, -158, 1).Do(q => q.Mark("a")).To(-122, -160, 1).Do(q => q.Land(one).Tip("The roofs are road. So is the square below them")).To(-40, -163, 1).To(20, -165, 0.2).End(90);
                    r.Free().Leap(240, 150); r.Land(two).Surface(Surf.Polymer).Width(26).Follow().Course().To(74, -163, 2).Do(q => q.CP().Wide(18).Tip("Plastic is fast, but slippery: steer early", 10)).To(140, -128, 3).To(165, -74, 2).To(169.34, -33.46, 0.2).End(-6);
                    r.Free().Leap(260, 170); r.Land(three).Surface(Surf.Asphalt).Width(24).Follow().Course().To(170, 8, 1).To(172, 44, 1).To(174, 77, 1).Do(q => q.Land(four).Surface(Surf.Grass).Width(26)).To(150, 136, 3).Do(q => q.CP().Wide(20)).To(100, 159, 1).To(70, 160, 0.2).End(270);
                    r.Free().Leap(275, 185); r.Land().Surface(Surf.Asphalt).Width(26).Follow().Course().To(-76, 160, 2).To(-140, 160, 2).Do(q => q.CP().Wide(30, 20).Width(20).Edges(EdgeDef.None, EdgeDef.Quarter(8, 82, 5, Surf.Polymer)).Tip("The glass wall is road, too", 30)).To(-200, 162, 2).To(-274, 88, 3).To(-206, 14, 3).Do(q => q.Edges(EdgeDef.None)).To(-160, 5, 2).Do(q => q.CP().Wide(30)).To(-133, 3, 0.5).End(92); r.Free().Slope(4, 160).Straight(3).Leap(280, 200); r.Land().Width(24).Follow().Course().To(-30, 4, 2).To(50, 10, 1)
                        .Do(q => q.Land(spiral).Width(22)).To(90, -6, 2).To(106, -46, 2).To(90, -86, 2).To(50, -102, 2).To(10, -86, 2).To(-6, -46, 1).Do(q => q.Land(gallery).CP().Wide(21, 16)).To(-6, -10, 0.2).End(0);
                    r.Free().Leap(245, 160); r.Land().Width(24).Follow().Course().To(-6, 140, 1).Do(q => q.Finish().Wide(30)).To(-6, 206).End();
                    b.Route("main", (r, 18, r.Length));
                    g.With(s =>
                    {
                        s.Planter(-168, -161, 4.5, Plant.Pine, 9); s.Planter(-184, -140, 4.5, Plant.Pine, 9); s.Planter(-152, -180, 4.5, Plant.Pine, 9);
                        s.Skylight(-64, -156, 7, 14, 2.6, 0); s.Skylight(-12, -171, 7, 14, 2.6, 0); s.Skylight(-38, -184, 7, 7); s.Skylight(-38, -142, 7, 7);
                        s.Planter(171, 33, 4.2, Plant.Bush, 2); s.Planter(148, 62, 4.2, Plant.Bush, 2); s.Planter(193, 4, 4.2, Plant.Bush, 2);
                        foreach (double z in new[] { 124.0, 142, 160, 178, 196 }) s.Column(-76, z, 9.8); foreach (double z in new[] { 133.0, 151, 169, 187 }) s.Column(-124, z, 9.8); s.Lamps(-131, 120, -69, 200, 9.8, 6);
                        s.Spire(-196, 88, 34, 0, 7); s.Alley(Plant.Palm, -230, -122, -140, -122, 18, 9); s.Alley(Plant.Cypress, -20, 44, -98, 44, 13, 9); s.Alley(Plant.Cypress, 40, 44, 120, 44, 13, 9);
                        s.Tribune(-44, 104, 90, 50, 12); s.Flags(-240, -186, -140, -196, 20, 9);
                    });
                }
            };
        }
    }
}
