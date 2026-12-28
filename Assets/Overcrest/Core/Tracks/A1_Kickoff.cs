namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// The arena's opening track. One idea: the painted slopes beside the road are part of the road. Whoever leans on them
        /// keeps the speed that others brake away. Every bend has one, set into a bank of earth, and each asks a little more than
        /// the one before. The way leads from a hill over the plateau into a valley that passes below its own first half.
        /// </summary>
        private static TrackInfo Kickoff()
        {
            return new TrackInfo
            {
                Id = "kickoff", Name = "Kickoff", Tagline = "Lean on the slopes", Difficulty = 1, Theme = 6, Seed = 101, Accent = 0x10A6FF, Accent2 = 0xFF7A1F,
                Surfaces = new[] { "Asphalt", "Dirt", "Grass" },
                Design = b =>
                {
                    var g = b.Settle(272, 378, Vista.Hills); EdgeDef low = Low(), berm = Berm().With(EdgeKind.Glass), clay = Berm(Surf.Dirt).With(EdgeKind.Glass), wall = Wall().With(EdgeKind.Glass);
                    var r = b.Road("a", new V3(-148, 27, -286), 0);
                    // Start hill: down onto the plateau, fast at once.
                    r.Speed(220).Width(22).Now().Edges(low).Straight(24).Start().Tip("", 0, "slide").Straight(24).Boost(0).Slope(-8, 190).Straight(22).Slope(-1, 230);
                    // First bend: opens late. Flat out for those who use the slope outside, a lift for all others.
                    r.Mark("first slope").Tip("Lean on the painted slope to keep your speed", 10).Width(24).Edges(berm, low).Compound(4, 0, 24, 50, 66, 58, 58).Fold(low, low).CP().Launch(190).Wide(24);
                    // The road drops away by the height of a car, then turns: land straight, turn late.
                    r.Mark("step").Slope(3, 200).Gap(8, -2.4, 0, -3).Straight(30).Slope(0, 260);
                    // Asphalt to brake on, clay to turn on. The clay slope then runs on beside the waves, right into the next bend.
                    r.Mark("clay bend").Tip("Steer and tap the brake to drift", 20, "brake").Speed(190).Edges(low, berm).Turn(-40, 84, 5, 0, 5, 0.3).Surface(Surf.Dirt).Edges(low, clay).Compound(9, 0, 24, -72, 74, -56, 64).CP().Launch(150).Wide(24);
                    // Washboard: across the waves on the direct line, or around them on the smooth strip beside the slope.
                    r.Mark("washboard").Tip("A smooth strip leads round the waves").Speed(210).Width(26).Rollers(40, 4, 0.45, 18, -8, 5).Straight(120);
                    r.Compound(8, -3, 26, -58, 72, -70, 86).Fold(low, low).Surface(Surf.Asphalt).Straight(6).CP().Launch(170).Wide(24).Boost(8).Straight(34);
                    // The long wall: as high as a house, and at this speed it holds the car all the way round. It dips under the start hill's bridge.
                    r.Mark("long wall").Tip("Do not brake: the wall holds you", 14).Speed(270).Width(18).Edges(wall, low).Straight(12).Compound(6, 3, 26, 80, 68, 112, 54).Fold(low, low).CP().Launch(200).Wide(24);
                    // Platform with a hole: left is shorter, right has the better way out.
                    r.Mark("platform").Tip("Left is shorter, right has the better way out", 20).Speed(230).Body(BodyKind.Deck).Lanes(new LaneDef(Surf.Asphalt, 1, true)).Width(36).Slope(0, 220).Hole(24, 28, -5, 7).Straight(34).Hill(5, 60).Straight(12);
                    r.Body(BodyKind.Slab).Lanes(new LaneDef(Surf.Asphalt, 1)).Width(22).Edges(wall, low).Compound(6, -8, 24, 70, 56, 70, 66).Fold(low, low).CP().Launch(190).Wide(24);
                    // Last drop, under the clay, and the exam: the fastest bend of the track. Clay lies on the short way, and only the slope can hold a fast car.
                    r.Mark("last drop").Tip("Start over at any time", 0, "restart").Speed(300).Straight(70).Slope(0, 230).Straight(4);
                    r.Mark("exam").Tip("Only the slope holds a fast car here", 6).Width(26).Edges(low, EdgeDef.Bank(54, 10, EdgeKind.Glass)).Patch(70, 96, -13, -3, Surf.Dirt).Compound(7, 0, 34, -84, 86, -90, 92).Fold(low, low);
                    // And one leap to finish with: what the exam left in speed decides how long it is.
                    r.Mark("last leap").Straight(34).Slope(4, 260).Mark("lip").Jump(335, 215, 0.45, 1.5, 0.45, -4).Width(26).Now().Straight(44).Slope(0, 300).Finish().Wide(30).Straight(90);
                    b.Route("main", (r, 24, -1));

                    b.Venue.Put(Side.Bowl, 318, 42).Put(Side.Stand, 60, 116).Put(Side.Pits, 196, 226).Put(Side.Bowl, 244, 300);
                    g.With(s =>
                    {
                        // the ring around the last leap: goal and landmark, seen from the start hill
                        var lip = r.Sample(r.MarkS("lip") + 16); double yaw = DM.Atan2(lip.T.x, lip.T.z) * DM.RAD2DEG; s.Ring(lip.P.x, lip.P.z, yaw, 26, 8.5, 2.6); s.Flags(lip.P.x - 60, lip.P.z - 20, lip.P.x - 110, lip.P.z + 80, 14);
                        s.Grove(Plant.Pine, Area.Blob(70, -330, 170, -290, 190, -190, 120, -200, 60, -260), 17, 8, 13); s.Grove(Plant.Pine, Area.Blob(-70, 140, 40, 150, 30, 205, -30, 268, -62, 290, -98, 230), 18, 8, 13); s.Grove(Plant.Bush, Area.Blob(20, -170, 110, -180, 130, -130, 40, -120), 12, 2, 3.4);
                        s.Alley(Plant.Cypress, -176, -326, -176, -236, 15, 11); s.Alley(Plant.Cypress, -108, -326, -108, -236, 15, 11); s.Tribune(4, -232, 325, 60, 8);
                    });
                }
            };
        }
    }
}
