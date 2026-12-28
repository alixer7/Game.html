using System;

namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// A winter sports ground. The start is the tower of a ski jump: down its run, off its table and onto a frozen lake, where the
        /// slide has to begin in the air. From the ice onto a ploughed road with tyres that are still cold, high up the ice slope below
        /// the stands, through a hollow in the snow and with a long leap over one's own way down to the lodge.
        /// </summary>
        private static TrackInfo WhiteHollow()
        {
            return new TrackInfo
            {
                Id = "white-hollow", Name = "White Hollow", Tagline = "Down the ski jump and out on the ice", Difficulty = 3, Grounds = true, Theme = 9, Seed = 118, Accent = 0xFF3355, Accent2 = 0x2C8DFF, Surfaces = new[] { "Ice", "Asphalt", "Snow" },
                Design = b =>
                {
                    var g = b.Stadium(372, 262, Vista.Peaks); b.Venue.Put(Side.Bowl, 318, 46).Put(Side.Stand, 150, 214).Put(Side.Open, 62, 128).Lift(316, 46, 22, 20).Lift(238, 296, 20, 20).Lift(83, 111, 18, 10); b.Venue.Rest = Side.Bank;
                    double Far(double x, double z, double ox, double oz) => Math.Sqrt(DM.Sq(x - ox) + DM.Sq(z - oz)); double Turn(double x, double z, double ox, double oz) { double a = DM.Atan2(x - ox, z - oz) * DM.RAD2DEG; return a < 0 ? a + 360 : a; }
                    double Between(double a, double from, double to, double soft) { double m = ((a - (from + to) * 0.5) % 360 + 540) % 360 - 180; return DM.Smooth(((to - from) * 0.5 - Math.Abs(m)) / soft + 0.5); }
                    // the ice slope below the great stand, and the hill with the landing of the ski jump
                    g.Change((x, z, h) => h + 22 * DM.Smooth((z - 72) / 142) * DM.Smooth((x + 256) / 80) * DM.Smooth((226 - x) / 80)); g.Change((x, z, h) => h + 16 * DM.Smooth((-138 - x) / 96) * DM.Smooth((140 - Math.Abs(z + 84)) / 70));
                    // the lake, its raised shore in the south east, the hollow in the snow
                    var lake = Area.Round(-20, -138, 330, 146, 70); g.Level(lake, -0.4, 22);
                    g.Change((x, z, h) => { double d = Far(x, z, 14, -22); return h + 8.5 * DM.Smooth((d - 92) / 46) * DM.Smooth((184 - d) / 44) * Between(Turn(x, z, 14, -22), 116, 200, 40); });
                    g.Change((x, z, h) => { double d = Far(x, z, -150, 45); return h + 13 * DM.Smooth((d - 66) / 62) * DM.Smooth((184 - d) / 50) * Between(Turn(x, z, -150, 45), 226, 330, 40); });
                    // the last hollow: whoever comes down too fast is carried round the bend by the bank of the stadium, which rises behind it
                    g.Change((x, z, h) => { double d = Far(x, z, 222, -46), back = DM.Smooth((x - 322) / 34) * DM.Smooth((152 - Math.Abs(z + 46)) / 62); return h + 18 * DM.Smooth((d - 77) / 54) * Math.Max(DM.Smooth((166 - d) / 36), back) * Between(Turn(x, z, 222, -46), 18, 172, 34); });
                    g.Paint(lake, Surf.Ice); g.Paint(Area.Ring(14, -22, 60, 142, 90, 200), Surf.Ice); g.Paint(Area.Ring(-42, 73, 92, 176, 300, 62), Surf.Ice);
                    // waves in the snow, the hill the ploughed road climbs, the ramp and its landing
                    g.Ridge(-192, 156, -164, 128, 22, 1.4); g.Ridge(-222, 128, -190, 98, 22, 1.5); g.Hill(166, 62, 92, 78, 5, 0); g.Hill(216, 20, 54, 64, 4.6, 78);

                    EdgeDef rim = EdgeDef.Wall(0.7);
                    var r = b.Road("main", new V3(-338, 47, -58), 100); r.Speed(200).Width(14).Now().Edges(rim).Straight(9).Start().Straight(5).Slope(-25, 62).Straight(26).Slope(-4, 105).Straight(6).Leap(205, 150);
                    r.Land().Surface(Surf.Snow).Width(26).Edges(EdgeDef.None).Follow().Course().To(-148, -92, 2).Do(q => q.Trace().Width(60).Tip("Turn the nose before the ice: it hardly steers")).To(-90, -106, 3).Do(q => q.CP().Wide(26)).To(-5, -128, 4).To(88, -106, 4).To(146, -38, 3)
                        .Do(q => q.Land().Surface(Surf.Asphalt).Width(20).Blend(7).Sink(0.9)).To(164, 8, 2).Do(q => q.CP().Wide(38).Tip("Icy tyres need time: brake early")).To(166, 52, 2).To(142, 98, 2).To(98, 128, 2).Do(q => q.Sink(0, 20).Trace().Width(48)).To(-42, 206, 4).Do(q => q.CP().Wide(30).Tip("Enter the ice slope high and let it turn you")).To(-146, 160, 4)
                        .Do(q => q.Land().Surface(Surf.Snow).Width(26).Blend(16)).To(-214, 108, 2).Tip("On snow, start the slide long before the bend").To(-241, 46, 3).To(-214, -20, 3).To(-150, -46, 2).Do(q => q.Surface(Surf.Asphalt).Width(20).Blend(7).Sink(0.8).CP().Wide(36, 26).Ahead(62)).To(-70, -38, 2).To(-10, -26, 2).Do(q => q.Sink(0, 24)).To(42, -14, 1).End(78);
                    r.Free().Slope(12, 110).Straight(27).Leap(255, 215); r.Land().Surface(Surf.Asphalt).Width(24).Follow().Course().Lean(9).To(222, 24, 2).Do(q => q.CP().Wide(20)).To(274, -4, 3).To(292, -52, 3).To(268, -104, 3).To(214, -124, 2).Do(q => q.Finish().Wide(18, 25)).To(150, -124).End(270);
                    b.Route("main", (r, 9, r.Length));
                    g.With(s =>
                    {
                        s.Rock(-62, -110, 6, 5, 30);
                        s.Grove(Plant.Fir, Area.Blob(-150, 60, -122, 66, -108, 44, -124, 16, -152, 18, -166, 40), 10, 9, 16); s.Grove(Plant.Fir, Area.Blob(204, 70, 232, 92, 224, 132, 196, 128, 188, 94), 11, 9, 16);
                        s.Spire(-352, -90, 44, 100, 8); s.Flags(-140, -20, -40, -10, 22, 9);
                    });
                }
            };
        }
    }
}
