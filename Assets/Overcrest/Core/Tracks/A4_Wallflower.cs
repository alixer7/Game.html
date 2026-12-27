namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// Walls instead of floor. First they help, then they are the wider half of the road, and in the great bend they are
        /// all that is left of it.
        /// </summary>
        private static TrackInfo Wallflower()
        {
            return new TrackInfo
            {
                Id = "wallflower", Name = "Wallflower", Tagline = "The floor is optional", Difficulty = 3, Theme = 8, Seed = 404, Accent = 0xFF2F7E, Accent2 = 0x2FE6FF, Above = 9,
                Surfaces = new[] { "Asphalt", "Dirt", "Magnet" },
                Design = b =>
                {
                    EdgeDef low = Low(), glass = EdgeDef.Glass, side = EdgeDef.Quarter(6, 82, 3, Surf.Asphalt).Look(true).With(EdgeKind.Glass, 1.6);
                    LaneDef tech = new LaneDef(Surf.Asphalt, 1, true), road = new LaneDef(Surf.Asphalt, 1), mag = new LaneDef(Surf.Mag, 1);
                    var r = b.Road("a", new V3(0, 52, 0), 0);
                    r.Speed(230).Body(BodyKind.Deck).Lanes(tech).Width(15).Now().Edges(glass).Straight(24).Start().Straight(20).Boost(0).Slope(-9, 190).Straight(24).Slope(-1, 240);
                    // Most of the floor is missing on the left. What is left is narrow, but the wall beside it is part of the road.
                    r.Mark("first wall").Tip("The wall beside you is road, too", 20).Edges(glass, side).Straight(30).Hole(0, 40, -7.5, 2.5).Straight(56);
                    // Then the inside of the bend is missing as well.
                    r.Mark("wall bend").Speed(250).Edges(low, side).Hole(34, 56, -7.5, -1).Turn(-100, 62, 0, -1).CP().Launch(210);
                    // A trough with the floor missing: left wall or right wall, and the next hole wants the other one.
                    r.Mark("swing").Tip("Swing from wall to wall, past the holes", 20).Speed(260).Width(12).Edges(side, side).Straight(26).Hole(0, 34, -2, 6).Hole(82, 34, -6, 2).Hole(164, 34, -2, 6).Straight(204);
                    // No wall here: brake, and for a bend that keeps tightening. Clay lets the car slide in early.
                    r.Mark("clay bend").Body(BodyKind.Slab).Lanes(road).Speed(180).Width(19).Edges(low, glass).Straight(40).Surface(Surf.Dirt).Edges(Low(Surf.Dirt), glass).Compound(0, -2, 34, -70, 84, -118, 40).CP().Launch(150);
                    // Magnet road, upside down under the start.
                    r.Mark("ceiling").Tip("Magnet road holds the car at any speed", 30).Speed(230).Body(BodyKind.Deck).Lanes(mag).Width(16).Edges(glass).Straight(20).Boost(0).Pivot(0).Slope(-1, 300).Bank(180, 110).Hole(20, 26, -8, 0.8).Hole(84, 26, -0.8, 8).Straight(128).Bank(0, 110).CP().Launch(230);
                    // The floor ends. The wall does not.
                    r.Mark("no floor").Tip("The floor ends: stay fast and ride the wall", 34).Speed(290).Lanes(tech).Width(14).Edges(low, EdgeDef.Quarter(8, 84, 5, Surf.Asphalt).Look(true).With(EdgeKind.Glass, 1.6)).Boost(6).Straight(34).Hole(30, 150, -7, 5.6).Turn(-224, 72, 0, -1.5).CP().Launch(240);
                    r.Mark("last jump").Lanes(road).Body(BodyKind.Slab).Speed(260).Width(16).Edges(glass).Straight(32).Slope(3, 260).Jump(320, 190, 0.5, 2, 0.45, -5).Straight(34);
                    // Choose a wall. The right one is nearer, the left one is where the next bend begins.
                    r.Mark("chute").Body(BodyKind.Deck).Lanes(tech).Width(13).Edges(side, side).Slope(0, 260).Straight(38).Hole(0, 46, -4.6, 4.6).Straight(62).CP().Launch(230);
                    r.Mark("last wall").Edges(side, low).Straight(16).Hole(36, 58, 1.9, 6.5).Turn(124, 62, 0, 0).Straight(30).Finish().Straight(90);
                    b.Route("main", (r, 24, -1));
                }
            };
        }
    }
}
