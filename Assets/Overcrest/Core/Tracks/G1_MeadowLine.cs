using System;

namespace Overcrest.Core
{
    public static partial class Campaign
    {
        private static TrackInfo MeadowLine()
        {
            return new TrackInfo
            {
                Id = "meadow-line", Name = "Meadow Line", Tagline = "One long line over tilted meadows", Difficulty = 1, Grounds = true, Theme = 6, Seed = 41, Surfaces = new[] { "Asphalt", "Grass" },
                Design = b =>
                {
                    var g = b.Stadium(360, 270, Vista.Hills); b.Venue.Put(Side.Bowl, 222, 322).Put(Side.Open, 18, 64).Put(Side.Stand, 64, 116).Put(Side.Open, 116, 150).Lift(236, 316, 14);
                    // The terrace in the south-west, 14 m above the valley.
                    g.Level(Area.Round(-312, -80, 110, 150, 45), 14, 120);
                    // The southern meadow rises from the lake to the stands: whoever drifts wide is carried.
                    g.Change((x, z, h) => { double dx = x - 62, dz = z + 76, d = Math.Sqrt(dx * dx + dz * dz), a = DM.Clamp01((d - 92) / 110), side = DM.Smooth((-dz + 60) / 110) * DM.Smooth((x + 150) / 100) * DM.Smooth((300 - x) / 70); return h + 21 * a * a * (1.6 - 0.6 * a) * side; });
                    // The hill in the north-west with a level top; its long shoulder runs down to the east.
                    g.Hill(-150, 118, 165, 145, 29, 0, 0.3).Hill(-50, 182, 170, 80, 9, 12);
                    // Round its western side a shelf, and outside of the road the meadow stands up like the rim of a bowl: a wide line on the grass is slower, not lost.
                    g.Change((x, z, h) =>
                    {
                        double u = (x + 150) / 165, v = (z - 118) / 145, q = Math.Sqrt(u * u + v * v); if (q < 0.45 || q > 1.5) return h;
                        double d = 15 + 7 * DM.Smooth((q - 0.73) / 0.21) - 14 * DM.Smooth((q - 1) / 0.4) - 120 * Math.Max(0, 0.64 - q) - h; return h + DM.Smooth((-110 - x) / 80) * 0.5 * (d + Math.Sqrt(d * d + 4));
                    });
                    // Two waves roll down the meadow to the water. Slow cars feel them, fast ones get light on them in the middle of the bend.
                    g.Ridge(92, -160, 112, -262, 44, 1.7).Ridge(150, -78, 262, -70, 46, 1.8);
                    // The shoulder ends in two steps: here the car takes off.
                    g.Ridge(-52, 158, -52, 232, 30, 2.8).Ridge(52, 140, 64, 236, 36, 2.4);
                    // The north-east corner leans on the country road as well.
                    g.Change((x, z, h) => { double dx = x - 150, dz = z - 40, d = Math.Sqrt(dx * dx + dz * dz), a = DM.Clamp01((d - 100) / 100), side = DM.Smooth((dx + dz + 20) / 120); return h + 17 * a * a * side; });
                    // a low swell in the valley, where the groves stand
                    g.Hill(96, 40, 50, 64, 1.5, 30).Hill(-6, 78, 60, 44, 1.6, 10);
                    g.Pond(Area.Disc(62, -76, 74), -2.6, 1.6, 22);

                    var r = b.Road("main", new V3(-338, 0, -66), 96); r.Speed(200).Width(20).Now().Land().Edges(EdgeDef.None).Follow().Straight(18).Start().Tip("", 0, "slide").Straight(56);
                    r.Speed(270).Course().To(-170, -84).Tip("No rails here: the grass is road, too", 20).To(-92, -122).Do(q => q.Surface(Surf.Grass).Width(36)).To(-22, -178, 2).Tip("Stay off the brake: the rising meadow holds you").To(62, -213, 2).To(154, -180, 2).To(198, -96, 2).Do(q => q.CP().Wide(24, 34).Surface(Surf.Asphalt).Width(20).Tip("Steer and tap the brake to drift", 40, "brake"))
                        .To(184, -18, 3).To(130, 34, 2).Do(q => q.Mark("groves")).To(66, 38, 2).To(4, 26, 2).Do(q => q.CP().Wide(30).Tip("Start over at any time", 10, "restart")).To(-62, 16, 2).Do(q => q.Mark("foot").Follow(0)).Lean(8).To(-150, 13, 2).To(-224, 42, 2).To(-256, 114, 2).To(-224, 186, 2).To(-150, 214, 2).To(-122, 208).Lean(0).Do(q => q.Mark("ring").CP().Wide(17, 30).Surface(Surf.Grass).Width(34).Follow())
                        .To(-50, 190, 2).Tip("Straighten the car before it flies", 30).To(24, 204, 2).Do(q => q.Mark("down")).To(108, 178, 3).Do(q => q.Surface(Surf.Asphalt).Width(20)).To(200, 160, 3).To(262, 96, 3).Do(q => q.CP().Wide(30)).To(280, 10, 3).To(284, -14).Do(q => q.Finish().Wide(18)).To(286, -80).End();
                    b.Route("main", (r, 18, r.Length));
                    g.With(s =>
                    {
                        s.Ring(-118, 207, 96, 25, 9); s.Alley(Plant.Cypress, -330, -92, -214, -104, 14, 9); s.Alley(Plant.Cypress, -326, -40, -214, -52, 14, 9);
                        // the way through the valley winds between two groves
                        s.Grove(Plant.Pine, Area.Blob(126, 52, 108, 60, 84, 62, 82, 78, 110, 96, 146, 84), 13, 8, 12); s.Grove(Plant.Pine, Area.Blob(44, 16, 20, 4, 6, -12, 30, -18, 54, -2), 12, 7, 11); s.Grove(Plant.Pine, Area.Blob(-52, 68, -30, 58, 10, 56, 24, 80, -10, 100, -46, 92), 14, 8, 13);
                        s.Grove(Plant.Pine, Area.Round(-150, 112, 130, 100, 40), 17, 8, 13); s.Grove(Plant.Bush, Area.Blob(-60, -50, -30, 0, -90, 0, -110, -40), 9, 1, 2);
                        // down the shoulder: right of one group, left of the next
                        s.Grove(Plant.Cypress, Area.Blob(-40, 218, -16, 222, -10, 236, -44, 236), 9, 8, 11); s.Grove(Plant.Pine, Area.Blob(10, 166, 38, 164, 44, 148, 4, 146), 11, 8, 12);
                        s.Tribune(30, 126, 0, 60, 14); s.Arrows(-128, -96, 122, 3, 10, 13);
                    });
                }
            };
        }
    }
}
