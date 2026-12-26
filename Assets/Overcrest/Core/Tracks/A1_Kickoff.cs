namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// The arena's opening track. One idea: the painted slopes beside the road are part of the road. Whoever leans on them
        /// keeps the speed that others brake away. Every bend has one, and each asks a little more than the one before.
        /// </summary>
        private static TrackInfo Kickoff()
        {
            return new TrackInfo
            {
                Id = "kickoff", Name = "Kickoff", Tagline = "Lean on the slopes", Difficulty = 1, Theme = 6, Seed = 101, Accent = 0x10A6FF, Accent2 = 0xFF7A1F,
                Surfaces = new[] { "Asphalt", "Dirt" },
                Design = b =>
                {
                    EdgeDef low = Low(), berm = Berm(), clay = Berm(Surf.Dirt), wall = Wall();
                    var r = b.Road("a", new V3(0, 32, 0), 0);
                    // Start tower: down into the arena, fast at once.
                    r.Speed(220).Width(15).Now().Edges(low).Straight(24).Start().Tip("", 0, "slide").Straight(26).Boost(0).Slope(-9, 190).Straight(34).Slope(-1, 230);
                    // First bend: flat out for those who use the slope outside, a lift for all others.
                    r.Mark("first slope").Tip("Lean on the painted slope to keep your speed", 10).Edges(berm, low).Turn(104, 52, 4, 0).Fold(low, low).CP().Launch(190);
                    // The road drops away by the height of a car, then turns: land straight, turn late.
                    r.Mark("step").Slope(3, 200).Gap(7, -2.3, 0, -3).Straight(40).Slope(0, 260);
                    // Asphalt to brake on, clay to turn on. The clay slope then runs on beside the waves, right into the next bend.
                    r.Mark("clay bend").Tip("Steer and tap the brake to drift", 20, "brake").Speed(180).Edges(low, berm).Turn(-50, 56, 5, 0, 5, 0.3).Surface(Surf.Dirt).Edges(low, clay).Turn(-114, 44, 7, 0).CP().Launch(130);
                    // Washboard: across the waves on the direct line, or around them on the smooth strip beside the slope.
                    r.Mark("washboard").Tip("A smooth strip leads round the waves").Speed(200).Rollers(46, 4, 0.45, 18, -3.2, 5).Straight(126);
                    r.Turn(-128, 46, 6, -3).Fold(low, low).Surface(Surf.Asphalt).Straight(6).CP().Launch(170).Boost(8).Straight(40);
                    // The long wall: as high as a house, and at this speed it holds the car all the way round.
                    r.Mark("long wall").Tip("Do not brake: the wall holds you", 14).Speed(280).Width(13).Edges(wall, low).Straight(14).Turn(196, 54, 5, 4).Fold(EdgeDef.Glass, EdgeDef.Glass).CP().Launch(200);
                    // Platform with a hole: left is shorter, right has the better way out.
                    r.Mark("platform").Tip("Left is shorter, right has the better way out", 20).Speed(230).Body(BodyKind.Deck).Lanes(new LaneDef(Surf.Asphalt, 1, true)).Width(26).Hole(40, 28, -5, 5).Slope(6, 260).Straight(66).Slope(-2, 220).Straight(24);
                    r.Body(BodyKind.Slab).Lanes(new LaneDef(Surf.Asphalt, 1)).Width(15).Edges(wall, low).Turn(140, 50, 5, -7).Fold(low, low).CP().Launch(190);
                    // Last drop, under the clay, and the exam: the fastest bend of the track. Clay lies on the short way, and only the slope can hold a fast car.
                    r.Mark("last drop").Tip("Start over at any time", 0, "restart").Speed(300).Slope(-10, 240).Straight(84).Slope(0, 230).Straight(10);
                    r.Mark("exam").Tip("Only the slope holds a fast car here", 6).Edges(low, EdgeDef.Bank(54, 8, EdgeKind.Glass, 2.4)).Straight(6).Patch(72, 92, -7.5, -0.5, Surf.Dirt).Turn(-118, 74, 6, 1).Fold(EdgeDef.Glass, EdgeDef.Glass);
                    // And one leap to finish with: what the exam left in speed decides how long it is.
                    r.Mark("last leap").Straight(46).Slope(3, 260).Jump(335, 215, 0.45, 1.5, 0.45, -4).Width(20).Now().Edges(EdgeDef.Glass).Straight(88).Finish().Straight(100);
                    b.Route("main", (r, 24, -1));
                }
            };
        }
    }
}
