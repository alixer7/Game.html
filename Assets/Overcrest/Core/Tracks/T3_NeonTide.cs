namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// Docks at night. Wet asphalt grips until about 200 km/h and then quietly stops, so the track keeps asking for speeds
        /// on either side of that line. Halfway through it splits: over the containers or around them.
        /// </summary>
        private static TrackInfo NeonTide()
        {
            return new TrackInfo
            {
                Id = "neon-tide", Name = "Neon Tide", Tagline = "High road or low road", Difficulty = 3, Theme = 3, Seed = 37,
                Surfaces = new[] { "Wet asphalt", "Mag-steel", "Polymer" },
                Design = b =>
                {
                    var r = b.Road("a", new V3(0, 6, 0), 0);
                    // A street circuit: walls close by, kerbs on the inside of the bends, and water under everything that has no walls.
                    EdgeDef wall = EdgeDef.Wall(1.1), rail = EdgeDef.Rail, kerb = EdgeDef.Curb, none = EdgeDef.None;
                    // Dock lane and a street corner each way: brake in a straight line, wet asphalt punishes both at once.
                    r.Speed(150).Width(15).Now().Surface(Surf.Wet).Edges(rail).Body(BodyKind.Ground).Straight(24).Start().Width(18).Straight(78).Boost(-30, 0);
                    r.Mark("grid").Edges(wall).Turn(90, 25, 5, 0, 0, 0.2).Straight(30).Turn(-90, 30, 5, 0, 0, 0.2).Straight(14).CP();
                    // Crane wall: the road stands up on magnetic steel. Low is short, high keeps the speed.
                    r.Mark("crane wall").Speed(330).Body(BodyKind.Slab).Width(16).Boost(6, 0).Slope(4, 200).Straight(20).Surface(Surf.Mag).Edges(rail);
                    r.Turn(-158, 66, 74, 0, 0, 0.28, 0.42, 0.42).Surface(Surf.Wet).Straight(16).CP();
                    // Split. The road goes around the stacks with a pad on the way, the narrow line goes over them.
                    r.Mark("split").Speed(210).Body(BodyKind.Ground).Slope(-4, 240).Straight(20).Slope(-1, 240).Width(8, 16).Straight(30).Straight(14).Mark("fork").Width(8, 8).Now().Straight(8);
                    r.Edges(kerb, wall).Turn(-46, 88, 9, -1.5).Edges(wall, kerb).Turn(82, 82, 12, -1.5).Boost(-34, 3).Edges(kerb, wall).Turn(-36, 100, 8, 0).Edges(wall).Straight(20).Mark("merge").Width(8, 16).Now().Straight(16).Width(8, 8).Straight(46).CP();
                    r.Mark("quay").Speed(190).Edges(wall, kerb).Turn(70, 58, 8, 0);
                    // Pontoons: springy decks. Stay light on the steering, land straight, skip across.
                    r.Mark("pontoons").Speed(240).Body(BodyKind.Slab).Edges(rail).Surface(Surf.Polymer).Straight(14);
                    for (int i = 0; i < 4; i++) r.Hill(1.5, 22).Hill(-1.5, 22);
                    // Loop and roll.
                    r.Mark("loop").Speed(300).Surface(Surf.Asphalt).CP().Super(6, 0).Width(13).Straight(54).Loop(13.5, 25, 16).Mark("roll").Dish(1.4).Straight(20).Surface(Surf.Mag).Straight(14).Barrel(120, 9, 1).Width(17).Dish(0).Straight(30).Surface(Surf.Asphalt);
                    // Glass gallery: dry under the roof, flat out if the first bend is entered high.
                    r.Mark("gallery").Speed(330).Width(17).Edges(EdgeDef.Glass, rail).Turn(98, 118, 24, 4.5, 0, 0.25).CP().Surface(Surf.Wet).Tunnel(8).Straight(10).Turn(42, 135, 9, 5).Turn(-30, 160, 8, 5).Tunnel(0).Edges(rail);
                    // Onto the ship.
                    r.Mark("boarding").Speed(300).Surface(Surf.Asphalt).Boost(4, -3).Slope(6, 260).Straight(8).Jump(310, 245, 0.95, 2.5, 0.45, -2).Slope(-13, 420).Slope(0, 300).Mark("finish").Finish().Straight(110);

                    // High road: brake for the kink, then three gaps from box to box.
                    var top = b.Road("top", r.Attach(r.MarkS("fork"), 11.5));
                    top.Speed(150).Width(7).Now().Edges(rail).Surface(Surf.Asphalt).Straight(10).Slope(8, 130).Turn(-19, 84, 7, 8, 0, 0.3).Slope(0, 120).Straight(8).Turn(19, 84, 7, 0, 0, 0.3);
                    top.Edges(EdgeDef.Open).Straight(26).Boost(-16, 0).Gap(15, -1.5).Straight(27).Gap(18, -2.0).Straight(29).Gap(18, -2.0).Straight(20);
                    top.Edges(rail).To(r.Attach(r.MarkS("merge"), 12), 0.95);
                    b.Fork(r, r.MarkS("fork"), 1, top, Surf.Wet); b.Merge(r, r.MarkS("merge"), 1, top, Surf.Wet);
                    b.Route("low road", (r, 24, -1));
                    b.Route("high road", (r, 24, r.MarkS("fork")), (top, 0, -1), (r, r.MarkS("merge"), -1));
                }
            };
        }
    }
}
