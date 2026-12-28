using System;

namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// A formal garden by the sea, ordered by water. From the terrace the road falls into a channel whose walls can be driven, runs
        /// round the great basin in a half-open pipe and leaps over a canal into the hedges. Steps of water lead down to the quay. The
        /// centre of the channel and the steps are wet, and wet tyres decide how the next bend goes.
        /// </summary>
        private static TrackInfo WaterGarden()
        {
            return new TrackInfo
            {
                Id = "water-garden", Name = "Water Garden", Tagline = "Channels, basins and wet tyres by the sea", Difficulty = 2, Grounds = true, Theme = 6, Seed = 57, Accent = 0x12C4B0, Accent2 = 0xFF8A3C, Surfaces = new[] { "Asphalt", "Water", "Grass" },
                Design = b =>
                {
                    var g = b.Stadium(335, 252, Vista.Bay); b.Venue.Sea(180, 64).Put(Side.Bowl, 306, 48).Put(Side.Stand, 212, 306).Put(Side.Open, 112, 212).Lift(306, 20, 10).Lift(227, 280, 19, 16).Lift(118, 184, -1); b.Venue.Rest = Side.Bank;
                    // terrace in the north, garden in the west, quay in the south; the channel lies lowest
                    g.Level(Area.Round(-120, 172, 430, 124, 40), 10, 60).Level(Area.Round(-146, -30, 272, 160, 40), (x, z) => 0.5 + 4 * DM.Smooth((-34 - x) / 150), 40).Level(Area.Round(165, -200, 290, 74, 20), -1, 34).Level(Area.Round(-226, -170, 176, 130, 40), 4, 40)
                        .Level(Area.Blob(96, 104, 176, 70, 268, 60, 296, -36, 246, -126, 130, -128, 60, -96, 40, 10), -3, 44);
                    // the west end of the garden is a bowl of lawn: it carries the cars round and sets them down on the stairs
                    g.Change((x, z, h) => { double dx = x + 186, dz = z + 90, d = Math.Sqrt(dx * dx + dz * dz), a = DM.Clamp01((d - 60) / 70), side = DM.Smooth((-dx + 46) / 120) * DM.Smooth((140 - dz) / 44); return h + 25 * a * a * side; });
                    // half way round the basin the channel falls over a weir
                    g.Change((x, z, h) => { double dx = x - 150, dz = z + 22, d = Math.Sqrt(dx * dx + dz * dz), a = DM.Atan2(dx, dz) * DM.RAD2DEG; return a < 4 || a > 96 ? h : h + 5.0 * DM.Smooth((a - 4) / 54) * (1 - DM.Smooth((a - 64) / 26)) * DM.Smooth((d - 62) / 24) * DM.Smooth((172 - d) / 40); });
                    g.Pond(Area.Round(150, -22, 120, 84, 42), -3.6, 1.5, 10, 0.3, 0.4); g.Pond(Area.Box(24, -62, 24, 130), -1.8, 1.5, 4, 0.2, 0.9);
                    // the water stairs: three basins, each a car's height below the last
                    for (int i = 0; i < 3; i++) { double x = -116 + i * 50, y = 2.7 - i * 1.5; g.Level(Area.Box(x, -197, 44, 58), y, 6); g.Pond(Area.Box(x, -197, 40, 34), y - 0.05, 0.16, 1, 0.04, 0.3); }
                    g.Paint(Area.Round(-170, 170, 330, 116, 30), Surf.Asphalt, true); g.Paint(Area.Round(170, -200, 260, 66, 16), Surf.Asphalt, true);

                    var wet = new[] { new LaneDef(Surf.Asphalt, 1), new LaneDef(Surf.Wet, 0.8), new LaneDef(Surf.Asphalt, 1) }; var pipe = EdgeDef.Quarter(9, 62, 1.5, Surf.Asphalt);
                    var r = b.Road("main", new V3(-276, 10, 158), 90); r.Speed(220).Width(20).Now().Land().Edges(EdgeDef.None).Follow().Straight(18).Start().Straight(40);
                    r.Course().To(-172, 168, 1).Do(q => q.Mark("a")).To(-96, 150, 1).Do(q => q.Mark("b")).To(-20, 168, 1).Do(q => q.Mark("c")).To(46, 152, 2).To(104, 108, 2).Do(q => q.CP().Wide(30, 29).Lanes(wet).Width(22).Edges(pipe).Follow(0).Tip("Water takes your grip: the walls are dry", 10)).To(150, 66, 2)
                        .To(214, 44, 2).Lean(12).To(262, -28, 2).To(222, -98, 2).To(150, -114, 2).Lean(0).Do(q => q.CP().Edges(EdgeDef.None).Surface(Surf.Asphalt).Width(20).Follow(0).Tip("Aim at the gap in the hedge before you jump", 30)).To(94, -90, 2).End();
                    r.Free().Slope(8, 200).Straight(18).Leap(250, 175); r.Trace().Width(26).Course().To(-72, -24, 2).Do(q => q.Mark("d").CP().Wide(30, 16)).To(-140, 8, 2).Do(q => q.Mark("e")).To(-200, 19, 2).Tip("The lawn rises: let it turn you", 20).To(-274, -24, 3).To(-293, -104, 3).To(-256, -176, 3).To(-196, -200, 2).To(-146, -201, 2).Do(q => q.Mark("stairs").CP().Wide(38).Tip("Down the steps straight: wet tyres slide"))
                        .To(0, -197, 2).Do(q => q.Mark("quay").Land().Surface(Surf.Asphalt).Width(20).CP().Wide(30)).To(66, -206, 2).Do(q => q.Mark("g")).To(156, -190, 2).Do(q => q.Mark("h")).To(222, -200, 2).Do(q => q.Finish().Wide(30)).To(280, -178).End();
                    b.Route("main", (r, 18, r.Length));
                    g.With(s =>
                    {
                        s.By(r, "a", 0, 10, (x, z, w) => s.Planter(x, z, 5)); s.By(r, "b", 0, -10, (x, z, w) => s.Planter(x, z, 5)); s.By(r, "c", 0, 10, (x, z, w) => s.Planter(x, z, 5)); s.Planter(-240, 196, 3); s.Planter(-240, 128, 3); s.Planter(-60, 206, 3); s.Planter(-130, 206, 3);
                        s.Spire(150, -22, 46, 90, 9); s.Aqueduct(-20, -146, 250, -146, 11, 15);
                        // hedges: a gate where the flight ends, and one more at the inside of the bowl's mouth
                        s.By(r, "d", 0, -17, (x, z, w) => s.Hedge(x + 14, z, x - 16, z + 1)); s.By(r, "d", 0, 17, (x, z, w) => s.Hedge(x + 14, z, x - 16, z + 14)); s.By(r, "e", 0, -13, (x, z, w) => s.Hedge(x + 14, z - 6, x - 16, z + 1));
                        s.Planter(-150, -92, 7, Plant.Pine, 10); s.Planter(-176, -70, 4); s.Planter(-184, -112, 4); s.Planter(-116, -112, 4); s.Alley(Plant.Cypress, -200, 46, -60, 46, 15, 9); s.Alley(Plant.Palm, 40, -232, 240, -232, 22, 9);
                        s.By(r, "g", 0, -10, (x, z, w) => s.Planter(x, z, 5, Plant.Palm, 9)); s.By(r, "h", 0, 10, (x, z, w) => s.Planter(x, z, 5, Plant.Palm, 9)); s.Arch(222, -200, 98, 76, 30);
                    });
                }
            };
        }
    }
}
