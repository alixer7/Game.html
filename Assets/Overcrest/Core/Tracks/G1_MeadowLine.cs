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
                    var g = b.Stadium(350, 262);
                    // The terrace in the south-west, 12 m above the valley.
                    g.Level(Area.Round(-300, -85, 110, 150, 45), 12, 110);
                    // The southern meadow rises from the lake to the stands: whoever drifts wide is carried.
                    g.Change((x, z, h) => { double dx = x - 60, dz = z + 80, d = Math.Sqrt(dx * dx + dz * dz), a = DM.Clamp01((d - 100) / 110), side = DM.Smooth((-dz + 60) / 110) * DM.Smooth((x + 130) / 100); return h + 19 * a * a * (1.6 - 0.6 * a) * side; });
                    // The hill in the north-west with a level top; its long shoulder runs down to the east.
                    g.Hill(-150, 118, 160, 140, 25, 0, 0.3).Hill(-60, 178, 150, 80, 9, 12);
                    // The north-east corner leans on the stands as well.
                    g.Change((x, z, h) => { double dx = x - 195, dz = z - 95, d = Math.Sqrt(dx * dx + dz * dz), a = DM.Clamp01((d - 88) / 90), side = DM.Smooth((dx + dz + 30) / 110); return h + 15 * a * a * side; });
                    g.Pond(Area.Disc(60, -80, 82), -2.6, 1.6, 24);

                    var r = b.Road("main", new V3(-330, 0, -72), 96); r.Speed(200).Width(20).Now().Land().Edges(EdgeDef.None).Follow().Straight(18).Start().Straight(50);
                    r.Speed(260).Course().To(-170, -82).To(-100, -108).Do(q => q.Surface(Surf.Grass).Width(32)).To(-38, -149).To(19, -193).To(101, -193).To(164, -140).To(180, -80).Do(q => q.CP().Wide(26, 32).Surface(Surf.Asphalt).Width(20))
                        .To(152, -3).To(70, 38, 3).To(-40, 46).Do(q => q.CP().Wide(22)).To(-150, 36).To(-228, 78).To(-240, 142).To(-190, 195).To(-120, 203).Do(q => q.Mark("ring").CP().Wide(16).Surface(Surf.Grass).Width(34))
                        .To(-10, 186).To(80, 170, 3).Do(q => q.Surface(Surf.Asphalt).Width(20)).To(160, 190).To(235, 200).To(292, 150).Do(q => q.CP().Wide(24)).To(300, 80).To(292, 20).Do(q => q.Finish().Wide(18)).To(290, -40).End();
                    b.Route("main", (r, 18, r.Length));
                }
            };
        }
    }
}
