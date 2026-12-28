namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// A flood channel winds through a park, sunk into the lawn, with water where its floor should be. First its walls help,
        /// then they are the wider half of the road, and in the great bend they are all that is left of it. In between a ribbon of
        /// magnet road turns over above the lake.
        /// </summary>
        private static TrackInfo Wallflower()
        {
            return new TrackInfo
            {
                Id = "wallflower", Name = "Wallflower", Tagline = "The floor is optional", Difficulty = 3, Theme = 8, Seed = 404, Accent = 0xFF2F7E, Accent2 = 0x2FE6FF,
                Surfaces = new[] { "Asphalt", "Dirt", "Magnet" },
                Design = b =>
                {
                    var g = b.Settle(294, 360, Vista.Hills, wave: 3);
                    // the lake below the magnet ribbon
                    g.Pond(Area.Blob(-226, 128, -168, 132, -152, 60, -160, -20, -186, -52, -244, -40, -258, 40), 4, 1.8, 30);
                    EdgeDef low = Low(), side = EdgeDef.Quarter(6, 82, 3, Surf.Asphalt).Look(true).With(EdgeKind.Curb);
                    LaneDef tech = new LaneDef(Surf.Asphalt, 1, true), road = new LaneDef(Surf.Asphalt, 1), mag = new LaneDef(Surf.Mag, 1);
                    var r = b.Road("a", new V3(38, 28, -262), 40);
                    r.Speed(230).Body(BodyKind.Deck).Lanes(tech).Width(22).Now().Edges(low).Straight(24).Start().Straight(20).Boost(0).Slope(-8, 200).Straight(20).Slope(-1, 240);
                    // Most of the floor is missing on the left. What is left is narrow, but the wall beside it is part of the road.
                    r.Mark("first wall").Tip("The wall beside you is road, too", 20).Width(20).Edges(low, side).Straight(28).Hole(0, 40, -10, 3).Straight(52);
                    // Then the inside of the bend is missing as well.
                    r.Mark("wall bend").Speed(260).Hole(34, 60, -10, -2.5).Turn(-82, 72, 0, -1).CP().Launch(210);
                    // A trough with the floor missing: left wall or right wall, and the next hole wants the other one.
                    r.Mark("swing").Tip("Swing from wall to wall, past the water", 20).Speed(270).Width(16).Edges(side, side).Straight(24).Hole(4, 34, -8, 3).Hole(84, 34, -3, 8).Hole(164, 34, -8, 3).Turn(10, 380).Turn(-14, 300).Straight(40);
                    // No wall here: brake, and for a bend that keeps tightening. Clay lets the car slide in early.
                    r.Mark("clay bend").Fold(low, low).Body(BodyKind.Slab).Lanes(road).Speed(190).Width(24).Straight(16).Surface(Surf.Dirt).Compound(5, 0, 30, -48, 92, -68, 54).CP().Wide(26).Launch(150);
                    // Magnet road, upside down above the lake.
                    r.Mark("ceiling").Tip("Magnet road holds the car at any speed", 30).Speed(240).Body(BodyKind.Deck).Lanes(mag).Width(18).Boost(0).Slope(8, 150).Straight(26).Pivot(0).Slope(0, 240).Bank(180, 92).Hole(8, 24, -9, 1).Hole(58, 24, -1, 9).Arc(90, -30, 0, 180, 0.3).Bank(0, 92).Slope(-6, 200).Straight(10).Slope(0, 220).CP().Wide(26).Launch(230);
                    // The floor ends. The wall does not.
                    r.Mark("no floor").Tip("The floor ends: stay fast and ride the wall", 34).Speed(300).Lanes(tech).Width(18).Edges(low, EdgeDef.Quarter(8, 84, 5, Surf.Asphalt).Look(true).With(EdgeKind.Curb)).Boost(6).Straight(26).Hole(26, 160, -9, 7).Turn(-164, 80, 0, -0.5).CP().Wide(18, 26).Launch(240);
                    r.Mark("last jump").Fold(low, low).Lanes(road).Body(BodyKind.Slab).Speed(270).Width(20).Straight(10).Slope(3, 260).Mark("lip").Jump(320, 190, 0.5, 2, 0.45, -4).Straight(18);
                    // Choose a wall. The left one is nearer, the right one is where the last bend begins.
                    r.Mark("chute").Body(BodyKind.Deck).Lanes(tech).Width(17).Edges(side, side).Slope(0, 260).Straight(20).Hole(0, 40, -5.5, 5.5).Straight(46).CP().Launch(230);
                    r.Mark("last wall").Edges(low, side).Straight(10).Hole(30, 60, -8.5, -2.6).Turn(-156, 64, 0, 0).Fold(low, low).Straight(20).Finish().Wide(26, 17).Straight(90);
                    b.Route("main", (r, 24, -1));

                    b.Venue.Put(Side.Bowl, 30, 84).Put(Side.Stand, 250, 292).Put(Side.Pits, 158, 192).Put(Side.Bowl, 318, 350); b.Venue.Rest = Side.Bank;
                    g.With(s =>
                    {
                        // the park at night: lanterns round the lake and along the bends without a wall, a lit needle where all roads can see it
                        double c = r.MarkS("clay bend"), e = r.MarkS("ceiling"); s.Lanterns(r, c + 10, e - 10, 30, 4); s.Lanterns(r, 6, r.MarkS("first wall") - 10, 34, 4, true); foreach (var (x, z) in new[] { (-152.0, 122.0), (-138, 84), (-142, 40), (-146, 0), (-262, 100), (-272, 50), (-262, -6) }) s.Lantern(x, z);
                        s.Spire(62, 150, 48, 40, 8); s.Glow(new V3(62, 40, 150), 90, 1.2);
                        s.Grove(Plant.Cypress, Area.Blob(20, 60, 60, 40, 84, 90, 60, 130, 16, 110), 17, 9, 14); s.Grove(Plant.Pine, Area.Blob(-40, 306, 60, 300, 150, 250, 170, 200, 90, 250, -20, 270), 19, 8, 13); s.Grove(Plant.Pine, Area.Blob(110, -230, 190, -170, 230, -70, 190, -90, 120, -190), 19, 8, 13); s.Grove(Plant.Bush, Area.Blob(-110, -130, -50, -140, -40, -80, -100, -70), 12, 2, 3.4);
                        s.Alley(Plant.Cypress, 60, -276, 104, -224, 15, 11); s.Alley(Plant.Cypress, 16, -240, 60, -188, 15, 11);
                    });
                }
            };
        }
    }
}
