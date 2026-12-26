namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// The final exam. Every section asks for something an earlier track taught, but never in the same order twice and
        /// always with the exit of the last one still in the steering.
        /// </summary>
        private static TrackInfo Crown()
        {
            return new TrackInfo
            {
                Id = "crown", Name = "Crown", Tagline = "Everything at once", Difficulty = 5, Theme = 5, Seed = 67,
                Surfaces = new[] { "Asphalt", "Dirt", "Ice", "Mag-steel", "Polymer" },
                Design = b =>
                {
                    var r = b.Road("a", new V3(0, 124, 0), 0);
                    EdgeDef rail = EdgeDef.Rail, wall = EdgeDef.Wall(1.1);
                    // Rooftop: three corners, each one set up by the last.
                    r.Speed(170).Width(16).Now().Edges(rail).Straight(24).Start().Straight(50).Boost(-22, 0).Turn(64, 40, 8, -3).Turn(-128, 27, 11, -4, 0, 0.26).Straight(18).Turn(104, 34, 11, -4).Straight(14).CP();
                    // Quarry: dirt hairpin inside a quarter pipe. Tight and slow below, wide and fast on the wall.
                    r.Mark("quarry").Speed(230).Surface(Surf.Dirt).Edges(EdgeDef.Quarter(7, 62, 1.5, Surf.Dirt), rail).Deploy(0, 0).Now().Width(19).Deploy(1, 0).Straight(26).Turn(172, 44, 5, -4, 0, 0.24).Deploy(0, 0).Straight(26).CP();
                    // Jaws: two blocks on opposite sides. The line between them is a quick left-right flick.
                    r.Mark("jaws").Speed(250).Surface(Surf.Asphalt).Edges(wall).Width(17).Boost(8, 0).Straight(58);
                    b.Solid(new Pose(r.Cursor.p + r.Cursor.q.Up * 1.45 - r.Cursor.q.Right * 4.7, r.Cursor.q), new V3(3.6, 1.5, 0.7), Mat.Hazard, Surf.Bumper);
                    r.Straight(56); b.Solid(new Pose(r.Cursor.p + r.Cursor.q.Up * 1.45 + r.Cursor.q.Right * 4.7, r.Cursor.q), new V3(3.6, 1.5, 0.7), Mat.Hazard, Surf.Bumper);
                    // Leap with a turn in it: take off pointing at the landing, not along the road.
                    r.Mark("leap").Edges(rail).Straight(24).Turn(-62, 92, 14, 0).Slope(5, 230).Straight(10).CP().Launch(230).Width(21).Jump(275, 175, 0.9, 2.5, 0.45, -5, -9).Width(21).Slope(-14, 420).Straight(20).Slope(-4, 230);
                    // Silence: the engine is cut. Only the line and the slope carry the car.
                    r.Mark("silence").Speed(220).Width(16).Straight(12).Coast(-4, 0, 15).Slope(-9, 200).Turn(76, 78, 12, -8).Turn(-104, 66, 15, -6).Surface(Surf.Ice).Straight(28).Surface(Surf.Polymer).Hill(1.3, 22).Hill(-1.3, 22).Hill(1.3, 22).Hill(-1.3, 22).Surface(Surf.Asphalt).Slope(0, 200).Reset(4, 0, 15).Straight(12).CP();
                    // Magnetic wall, all the way round.
                    r.Mark("wall").Speed(330).Super(10, 0).Slope(3, 220).Straight(26).Surface(Surf.Mag).Turn(-184, 64, 78, 3, 0, 0.28, 0.42, 0.42).Surface(Surf.Asphalt).Straight(20).CP();
                    // Pillars on a narrow deck, left, right, left.
                    r.Mark("pillars").Speed(200).Width(11).Slope(0, 240).Straight(24);
                    for (int i = 0; i < 3; i++) { b.Bollard(r.At(r.Length, i % 2 == 0 ? -1.9 : 1.9), 0.8, 3.2, Mat.Hazard); r.Straight(34); }
                    // Plaza with a round pillar in the middle: either side, but decide early.
                    r.Mark("plaza").Edges(EdgeDef.Glass).Width(30).Straight(30).CP().Straight(26); b.Bollard(r.At(r.Length, 0), 2.4, 4.0, Mat.Hazard);
                    r.Straight(26).Width(16).Straight(26).Edges(rail);
                    // Eye of the needle: weave between the posts, or thread the 60 cm that are straight.
                    r.Mark("needle").Speed(240).Straight(20);
                    for (int i = 0; i < 4; i++) { b.Bollard(r.At(r.Length, i % 2 == 0 ? 1.78 : -1.78), 0.45, 2.6, Mat.PanelAccent); r.Straight(28); }
                    r.CP();
                    // The crown: a climbing spiral, long asphalt outside, short wet inside.
                    r.Mark("crown").Speed(260).Boost(4, 0).Straight(14).Width(20).Lanes(new LaneDef(Surf.Wet, 0.42), new LaneDef(Surf.Asphalt, 0.58)).Turn(-476, 56, 23, 6, 0, 0.1, 0.12, 0.12).Surface(Surf.Asphalt).Width(17).CP().Launch(200);
                    // Down the stairs and home.
                    r.Mark("descent").Speed(320).Super(4, 0, 13).Straight(16).Slope(2, 300).Jump(320, 200, 0.95, 2.5, 0.45, -8).Slope(-19, 520).Straight(20).Slope(0, 420).CP();
                    // One last hairpin at the end of the fastest straight, with the finish in plain sight across the infield.
                    r.Mark("last word").Speed(200).Width(20).Straight(64).Edges(rail, wall).Turn(-156, 37, 12, 0, 0, 0.26).Edges(rail).Width(17).Boost(16, -4).Straight(76).Mark("finish").Finish().Straight(130);
                    b.Route("main", (r, 24, -1));
                }
            };
        }
    }
}
