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
                    var g = b.Stadium(360, 270, Vista.Hills); b.Venue.Put(Side.Bowl, 222, 322).Put(Side.Open, 18, 64).Put(Side.Stand, 64, 116).Put(Side.Open, 116, 150);
                    // The terrace in the south-west, 12 m above the valley.
                    g.Level(Area.Round(-312, -80, 110, 150, 45), 12, 120);
                    // The southern meadow rises from the lake to the stands: whoever drifts wide is carried.
                    g.Change((x, z, h) => { double dx = x - 62, dz = z + 76, d = Math.Sqrt(dx * dx + dz * dz), a = DM.Clamp01((d - 92) / 110), side = DM.Smooth((-dz + 60) / 110) * DM.Smooth((x + 150) / 100) * DM.Smooth((300 - x) / 70); return h + 21 * a * a * (1.6 - 0.6 * a) * side; });
                    // The hill in the north-west with a level top; its long shoulder runs down to the east.
                    g.Hill(-150, 118, 165, 145, 25, 0, 0.3).Hill(-50, 182, 170, 80, 9, 12);
                    // A last wave on the shoulder: here the car takes off.
                    g.Ridge(-52, 158, -52, 222, 30, 2.6);
                    // Two waves roll down the meadow to the water. Slow cars feel them, fast ones get light on them in the middle of the bend.
                    g.Ridge(92, -160, 112, -262, 44, 1.7).Ridge(150, -78, 262, -70, 46, 1.8);
                    // The north-east corner leans on the country road as well.
                    g.Change((x, z, h) => { double dx = x - 150, dz = z - 40, d = Math.Sqrt(dx * dx + dz * dz), a = DM.Clamp01((d - 100) / 100), side = DM.Smooth((dx + dz + 20) / 120); return h + 17 * a * a * side; });
                    g.Pond(Area.Disc(62, -76, 74), -2.6, 1.6, 22);

                    var r = b.Road("main", new V3(-338, 0, -66), 96); r.Speed(200).Width(20).Now().Land().Edges(EdgeDef.None).Follow().Straight(18).Start().Straight(56);
                    r.Speed(270).Course().To(-170, -84).To(-92, -122).Do(q => q.Surface(Surf.Grass).Width(36)).To(-22, -178, 2).To(62, -213, 2).To(154, -180, 2).To(198, -96, 2).Do(q => q.CP().Wide(24, 34).Surface(Surf.Asphalt).Width(22))
                        .To(174, 0, 3).To(92, 46, 3).To(-20, 42).Do(q => q.CP().Wide(24).Follow(0)).Lean(8).To(-140, 26, 2).To(-242, 78, 2).To(-250, 154, 2).To(-196, 206, 2).To(-122, 208).Lean(0).Do(q => q.Mark("ring").CP().Wide(17).Surface(Surf.Grass).Width(36).Follow())
                        .To(-10, 192).To(100, 182, 3).Do(q => q.Surface(Surf.Asphalt).Width(22)).To(196, 160, 3).To(262, 96, 3).Do(q => q.CP().Wide(24)).To(286, 18, 3).Do(q => q.Finish().Wide(18)).To(288, -50).End();
                    b.Route("main", (r, 18, r.Length));
                    g.With(s =>
                    {
                        s.Ring(-118, 207, 96, 25, 9); s.Alley(Plant.Cypress, -330, -92, -214, -104, 14, 9); s.Alley(Plant.Cypress, -326, -40, -214, -52, 14, 9);
                        s.Grove(Plant.Pine, Area.Round(-150, 112, 130, 100, 40), 17, 8, 13); s.Grove(Plant.Pine, Area.Blob(60, 60, 130, 70, 150, 110, 70, 130, 20, 100), 16, 8, 12); s.Grove(Plant.Bush, Area.Blob(-60, -50, -30, 0, -90, 0, -110, -40), 9, 1, 2);
                        s.Tribune(20, 128, 0, 60, 14); s.Arrows(-128, -96, 122, 3, 10, 13);
                    });
                }
            };
        }
    }
}
