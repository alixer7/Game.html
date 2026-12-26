namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// Decks with pieces missing. The straight way is never there: every hole asks which side to pass, the short side is
        /// always the narrow one, and a deck that tilts pulls the car towards the hole.
        /// </summary>
        private static TrackInfo Patchwork()
        {
            return new TrackInfo
            {
                Id = "patchwork", Name = "Patchwork", Tagline = "Mind the gaps", Difficulty = 2, Theme = 6, Seed = 303, Accent = 0x8A4DFF, Accent2 = 0xFFC21F,
                Surfaces = new[] { "Asphalt", "Polymer", "Grass" },
                Design = b =>
                {
                    EdgeDef low = Low(), berm = Berm(), wall = Wall(), glass = EdgeDef.Glass; LaneDef tech = new LaneDef(Surf.Asphalt, 1, true), road = new LaneDef(Surf.Asphalt, 1), poly = new LaneDef(Surf.Polymer, 1), turf = new LaneDef(Surf.Grass, 1);
                    var r = b.Road("a", new V3(0, 42, 0), 0);
                    // One hole in the middle, with room on both sides. Left is the better way into the bend, right is wider.
                    r.Speed(220).Body(BodyKind.Deck).Lanes(tech).Width(18).Now().Edges(glass).Straight(24).Start().Tip("Every hole has a short side and a wide side", 40).Straight(20).Boost(0).Slope(-7, 190).Width(24).Hole(62, 24, -5, 3).Straight(24).Slope(0, 260).Straight(44);
                    r.Mark("first bend").Width(17).Edges(berm, low).Turn(112, 54, 4, 0).CP().Launch(170);
                    // Two tilted lawns with the floor missing on the lower side: aim uphill, and early, because grass forgives nothing late.
                    r.Mark("tilt").Tip("Grass turns late: aim uphill, and early", 30).Speed(220).Lanes(turf).Width(24).Edges(glass).Straight(20).Bank(-12, 30).Hole(8, 28, -12, -1.3).Straight(44).Bank(12, 56).Hole(8, 28, 1.3, 12).Straight(44).Bank(0, 28);
                    r.Mark("gap").Lanes(tech).Straight(26).Slope(4, 240).Jump(225, 150, 0.7, 2.5, 0.45, -5).Straight(20).CP().Launch(180);
                    // Polymer grips but does not slide: brake for this one, or run wide onto the slope.
                    r.Mark("ring").Tip("Plastic grips but does not drift: brake first").Speed(200).Lanes(poly).Width(22).Edges(Low(Surf.Polymer), Berm(Surf.Polymer)).Turn(-196, 46, 2, -2).CP().Launch(150);
                    // Slalom between holes that overlap by five metres.
                    r.Mark("checkers").Speed(240).Slope(0, 260).Lanes(tech).Width(24).Edges(glass).Straight(16).Hole(4, 22, -12, 2.5).Hole(70, 22, -2.5, 12).Hole(136, 22, -12, 2.5).Straight(178);
                    r.Mark("sweep").Lanes(road).Width(14).Body(BodyKind.Slab).Boost(0).Straight(16).Edges(low, wall).Turn(-190, 74, 5, -2.2).Slope(0, 300).CP().Launch(210);
                    // The lawn lies exactly where one would brake. The asphalt beside it leads into the bend on the wrong side.
                    r.Mark("lawn").Body(BodyKind.Deck).Lanes(tech).Width(22).Edges(glass).Straight(30).Patch(6, 74, -3, 11, Surf.Grass).Straight(84);
                    r.Mark("hairpin").Lanes(road).Body(BodyKind.Slab).Speed(210).Width(17).Edges(low, berm).Turn(-200, 46, 4, -4).Slope(0, 260).CP().Launch(170);
                    // Two bridges across the missing floor: the right one is where a good exit leads and five metres wide, the left one twice that.
                    r.Mark("bridges").Tip("Right bridge: narrow and fast. Left bridge: wide", 60).Speed(280).Body(BodyKind.Deck).Lanes(tech).Width(24).Edges(glass).Boost(10, 5).Straight(96).Hole(0, 44, -12, -10).Hole(0, 44, 0, 4.6).Hole(0, 44, 9.8, 12).Straight(70).Finish().Straight(90);
                    b.Route("main", (r, 24, -1));
                }
            };
        }
    }
}
