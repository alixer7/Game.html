namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// A harbour at spring tide. The low road is flooded, the high road runs over the stacks and has gaps in it. Whoever climbs
        /// back over the docks at the end has to come down again, onto a ship.
        /// </summary>
        private static TrackInfo NeonTide()
        {
            return new TrackInfo
            {
                Id = "neon-tide", Name = "Neon Tide", Tagline = "High road or low road", Difficulty = 3, Theme = 3, Seed = 37, Above = 9,
                Surfaces = new[] { "Wet asphalt", "Mag-steel", "Polymer", "Water" },
                Design = b =>
                {
                    var r = b.Road("a", new V3(0, 6, 0), 0);
                    // A street circuit: walls close by, kerbs on the inside of the bends, and water under everything that has no walls.
                    EdgeDef wall = EdgeDef.Wall(1.1), rail = EdgeDef.Rail, kerb = EdgeDef.Curb, glass = EdgeDef.Glass;
                    // Dock lane and a street corner each way: brake in a straight line, wet asphalt punishes both at once.
                    r.Speed(150).Width(15).Now().Surface(Surf.Wet).Edges(rail).Body(BodyKind.Ground).Straight(24).Start().Width(18).Straight(92).Boost(-40, 0);
                    r.Mark("grid").Tip("Wet road: brake in a straight line").Edges(wall).Turn(94, 25, 5, 0, 0, 0.2).Straight(30).Turn(-86, 30, 5, 0, 0, 0.2).Straight(14).CP();
                    // Crane wall: the road stands up on magnetic steel. Low is short, high keeps the speed; two bollards stand between.
                    r.Mark("crane wall").Speed(330).Body(BodyKind.Slab).Width(16).Boost(6, 0).Slope(4, 200).Straight(24).Surface(Surf.Mag).Edges(rail); double crane = r.Length;
                    r.Turn(185, 62, 74, 0.8, 0, 0.28, 0.42, 0.42); foreach (double d in new[] { 104.0, 164 }) b.Pillar(r, crane + d, d < 120 ? -2.4 : 2.2, 0.8, 4.4);
                    r.Surface(Surf.Wet).Straight(12).CP();
                    // Split. The tide stands on the low road: dry is the long way round every pool. The high road stays up and dry.
                    r.Mark("split").Tip("Left: high, dry, narrow. Right: low and wet", 30).Speed(230).Width(16, 8).Straight(26).Straight(14).Mark("fork").Width(8, 8).Now().Straight(8);
                    r.Edges(glass, wall).Slope(-8, 200).Straight(20).Turn(-34, 88, 7, -7).Body(BodyKind.Ground).Slope(0, 200).Edges(glass, glass).Pool(30, 44, 0.6, 8).Turn(82, 80, 7, 0).Pool(-8, 34, -8, -0.8).Edges(wall, glass).Turn(-26, 100, 6, 0).Edges(wall).Straight(10).Mark("merge").Width(8, 16).Now().Straight(16).Width(8, 8).Straight(14).CP();
                    // Quay: a long slide on wet ground between walls; the bend closes, so the throttle has to wait.
                    r.Mark("quay").Speed(190).Edges(wall, kerb).Compound(7, 0, 28, 54, 82, 76, 46).Edges(glass).Width(16).Straight(46);
                    // Pontoons: springy decks. At the right speed the car skips from crest to crest.
                    r.Mark("pontoons").Tip("At the right speed you skip from crest to crest").Speed(240).Body(BodyKind.Slab).Surface(Surf.Polymer).Straight(14);
                    for (int i = 0; i < 3; i++) r.Hill(1.5, 22).Hill(-1.5, 22);
                    // Loop and roll.
                    r.Straight(18).Mark("loop").Speed(300).Surface(Surf.Asphalt).Straight(8).CP().Super(6, 0).Width(13).Straight(24).Edges(rail).Straight(32).Loop(13.5, 25, 16).Mark("roll").Dish(1).Straight(20).Surface(Surf.Mag).Straight(14).Barrel(156, 7, 1).Width(16).Dish(0).Straight(26).Surface(Surf.Asphalt);
                    // Spiral: up the outside of the tower, flat out for whoever keeps the car on the paint.
                    r.Mark("spiral").Speed(300).Edges(Wall(), Low()).Boost(-6, -3).Turn(165, 80, 6, 8.2, 0, 0.25).Fold(glass, glass).CP();
                    // Gantry: plates are missing on both sides, high above the docks.
                    r.Mark("gantry").Speed(280).Body(BodyKind.Deck).Lanes(new LaneDef(Surf.Asphalt, 1, true)).Slope(0, 240).Width(13).Straight(20).Hole(0, 26, -6.5, 0.9).Hole(56, 26, -0.9, 6.5).Straight(98);
                    r.Edges(glass, Low()).Compound(7, 0, 30, 34, 130, 46, 76).Edges(glass).CP();
                    // Boarding: over the pontoons and down onto the ship.
                    r.Mark("boarding").Speed(300).Body(BodyKind.Slab).Surface(Surf.Asphalt).Straight(40).Slope(3, 260).Straight(6).Jump(305, 220, 0.9, 2.5, 0.45, -5).Slope(-12, 420).Straight(24).Slope(0, 300).Mark("finish").Finish().Straight(110);

                    // High road: narrow, dry and straight, with three gaps from box to box.
                    var top = b.Road("top", r.Attach(r.MarkS("fork"), -11.5));
                    top.Speed(200).Width(7).Now().Edges(rail).Surface(Surf.Asphalt).Straight(12).Slope(5, 150).Straight(8).Slope(0, 150).Straight(6);
                    top.Edges(EdgeDef.Open).Straight(22).Gap(15, -1.5).Straight(27).Gap(18, -2.4).Straight(29).Gap(18, -3.0).Straight(16);
                    top.Edges(rail).To(r.Attach(r.MarkS("merge"), 12), 0.95);
                    b.Fork(r, r.MarkS("fork"), -1, top, Surf.Wet); b.Merge(r, r.MarkS("merge"), 1, top, Surf.Wet);
                    b.Route("low road", (r, 24, -1));
                    b.Route("high road", (r, 24, r.MarkS("fork")), (top, 0, -1), (r, r.MarkS("merge"), -1));
                }
            };
        }
    }
}
