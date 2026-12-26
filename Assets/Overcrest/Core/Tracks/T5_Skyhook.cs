namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// Flat out above the clouds. The bends are a little too tight for tyres that grip, and a shallow slide that is held all
        /// the way round pays for itself with thrust. Nothing here stops a car, everything costs speed that takes a kilometre to
        /// come back.
        /// </summary>
        private static TrackInfo Skyhook()
        {
            return new TrackInfo
            {
                Id = "skyhook", Name = "Skyhook", Tagline = "Never lift", Difficulty = 4, Theme = 4, Seed = 53,
                Surfaces = new[] { "Asphalt", "Magnet", "Grass", "Polymer" },
                Design = b =>
                {
                    EdgeDef rail = EdgeDef.Rail, glass = EdgeDef.Glass, low = Low(), kerb = EdgeDef.Curb, lean = EdgeDef.Bank(54, 9, EdgeKind.Glass, 2.4); LaneDef road = new LaneDef(Surf.Asphalt, 1), mag = new LaneDef(Surf.Mag, 1);
                    var r = b.Road("a", new V3(0, 262, 0), 0);
                    // Off the tower.
                    r.Speed(320).Width(18).Now().Edges(rail).Straight(24).Start().Straight(12).Slope(-26, 110).Straight(60).Super(-16, 0).Slope(0, 280);
                    // The lesson: one clean bend, too tight for tyres that grip at this speed. A tap of the brake, and then the slide is held to the end.
                    r.Mark("first slide").Tip("Tap the brake, then hold the slide: it adds speed").Speed(410).Width(22).Edges(low, low).Turn(-136, 176, 8, -1, 0, 0.14).CP().Launch(350);
                    // Humps, left and right in turn, along a gentle S. A car that takes one flies for almost a second and turns nothing.
                    r.Mark("humps").Tip("Slip past the humps: in the air you cannot steer", 30).Speed(420).Width(20).Edges(glass); for (int i = 0; i < 5; i++) r.Hump(24 + i * 80, 1.2, 46, i % 2 == 0 ? -0.6 : -16, i % 2 == 0 ? 16 : 0.6); r.Turn(20, 430, 3).Turn(-20, 430, 3);
                    r.Mark("loop").Width(15).Straight(46).Loop(24, 56, 26).CP().Launch(330).Straight(32);
                    // Wall: the road stands on its edge for half a circle. Pegs in it, low and high.
                    r.Mark("wall").Speed(470).Pivot(0).Lanes(mag).Edges(rail).Width(20).Boost(0, 0); double w = r.Length; r.Turn(176, 140, 78, -2, 0, 0.22, 0.3, 0.3).Pivot(1);
                    for (int i = 0; i < 4; i++) b.Pillar(r, w + 170 + i * 84, i % 2 == 0 ? 3.2 : -3.2, 1.0, 5, i % 2 == 0 ? -1 : 1);
                    // The gorge: the lip lies behind a bend. Who still slides there lands across the road.
                    r.Mark("gorge").Tip("Straighten up before the jump", 60).Lanes(road).Speed(460).Straight(20).CP().Launch(360).Super(0, 0, 13).Turn(37, 240, 9).Straight(62).Jump(480, 330, 0.85, 2.0, 0.45, -8, 5).Width(30).Now().Body(BodyKind.Deck).Lanes(new LaneDef(Surf.Asphalt, 1, true)).Straight(96).Slope(0, 700);
                    // Hanging gardens: lawn on the short way through an S, asphalt round it.
                    r.Mark("gardens").Speed(470).Patch(4, 84, -15, -3, Surf.Grass).Turn(-15, 320, 3, double.NaN, 0, 0.18).CP().Launch(400).Patch(24, 144, 3, 15, Surf.Grass).Turn(32, 300, 4, double.NaN, 0, 0.18).Patch(8, 84, -15, -3, Surf.Grass).Turn(-17, 300, 3, double.NaN, 0, 0.18);
                    // Needle: a ribbon in the wind, thirteen metres wide and without a border. It swings: tyres grow light and heavy in turn, and the lock has to follow.
                    r.Mark("needle").Speed(440).Body(BodyKind.Slab).Lanes(road).Width(13).Edges(kerb).Swell(164, 232, 9, 0.12, 3, -3, 3, -3, 0).CP().Launch(360);
                    r.Mark("corkscrew").Speed(430).Width(14).Edges(glass).Boost(0, 0).Straight(20).Dish(1).Barrel(270, 7, 1).Dish(0).Straight(20).CP().Launch(360);
                    // Hook: polymer. It closes, then snaps to the other side on asphalt.
                    r.Mark("hook").Speed(430).Width(20).Edges(lean, low).Surface(Surf.Polymer).Compound(6, -1, 60, 56, 215, 34, 165).Fold(low, low).Surface(Surf.Asphalt).Straight(30).Width(17).Edges(low, rail).Turn(-60, 150, 6, -1).CP().Launch(330);
                    r.Mark("run in").Speed(460).Edges(glass).Super(0, 0).Straight(36).Slope(-7, 600).Straight(16).Gap(4, -3.2, 0, -7).Width(22).Now().Straight(60).Slope(0, 520).Mark("finish").Finish().Straight(260);
                    b.Route("main", (r, 24, -1));
                }
            };
        }
    }
}
