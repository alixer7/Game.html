namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// Paved terraces with basins in them, laid across a quilt of lawn, clay and plastic. The straight way is never there: every
        /// basin asks which side to pass, the short side is always the narrow one, and a terrace that tilts pulls the car towards
        /// the water. Beside the terraces the ground goes on; it is open to anyone who thinks a field is shorter than the road.
        /// </summary>
        private static TrackInfo Patchwork()
        {
            return new TrackInfo
            {
                Id = "patchwork", Name = "Patchwork", Tagline = "Mind the basins", Difficulty = 2, Theme = 6, Seed = 303, Accent = 0x8A4DFF, Accent2 = 0xFFC21F,
                Surfaces = new[] { "Asphalt", "Polymer", "Grass", "Dirt" },
                Design = b =>
                {
                    var g = b.Settle(300, 416, Vista.Hills, wave: 3);
                    // the quilt: fields of forty metres with a seam of lawn between them
                    for (int i = -6; i <= 6; i++) for (int j = -8; j <= 8; j++)
                    {
                        double x = i * 46, z = j * 46; if (System.Math.Abs(x * x * x) / 1.6e7 + System.Math.Abs(z * z * z) / 5.2e7 > 1) continue; int k = ((i * 7 + j * 13 + i * j * 5) % 11 + 11) % 11;
                        if (k < 3) g.Paint(Area.Box(x, z, 42, 42, 0), Surf.Dirt); else if (k < 5) g.Paint(Area.Box(x, z, 42, 42, 0), Surf.Polymer); else if (k < 8) g.Paint(Area.Box(x, z, 42, 42, 0), Surf.Grass, false, k * 30);
                    }
                    EdgeDef low = Low(), berm = Berm(), wall = Wall(); LaneDef tech = new LaneDef(Surf.Asphalt, 1, true), road = new LaneDef(Surf.Asphalt, 1), poly = new LaneDef(Surf.Polymer, 1), turf = new LaneDef(Surf.Grass, 1);
                    var r = b.Road("a", new V3(172, 36, -350), -60);
                    // One basin in the middle, with room on both sides. Left is the better way into the bend, right is wider.
                    r.Speed(220).Body(BodyKind.Deck).Lanes(tech).Width(24).Now().Edges(low).Straight(24).Start().Tip("Every basin has a short side and a wide side", 40).Straight(20).Boost(0).Slope(-9, 190).Width(30).Hole(62, 26, -7, 4).Straight(24).Slope(0, 260).Straight(42);
                    r.Mark("first bend").Lanes(road).Body(BodyKind.Slab).Width(22).Edges(berm, low).Compound(5, -4, 24, 50, 76, 50, 62).Fold(low, low).CP().Wide(26).Launch(170);
                    // Two tilted lawns with water on the lower side: aim uphill, and early, because grass forgives nothing late.
                    r.Mark("tilt").Tip("Grass turns late: aim uphill, and early", 30).Speed(230).Body(BodyKind.Deck).Lanes(turf).Width(30).Straight(8).Bank(-11, 30).Hole(6, 28, -15, -1.5).Turn(-16, 150, 11, -5).Bank(11, 46).Hole(6, 28, 1.5, 15).Turn(18, 140, 11, 4).Bank(0, 24);
                    r.Mark("gap").Lanes(tech).Width(26).Straight(8).Slope(4, 240).Mark("lip").Jump(235, 150, 0.7, 2.5, 0.45, -5).Straight(18).Slope(-1, 260).Straight(18).CP().Launch(180).Wide(36, 26);
                    // Plastic grips but does not slide: lift for this one, or run wide onto the slope. It falls and climbs on the way round.
                    r.Mark("ring").Tip("Plastic is fast, but slippery: steer early").Speed(220).Body(BodyKind.Slab).Lanes(poly).Width(30).Edges(Low(Surf.Polymer), Berm(Surf.Polymer)).Swell(-196, 80, 8, 0.24, -4, 4, -4, 5, 0).Fold(low, low).CP().Wide(26).Launch(160);
                    // Slalom between basins that overlap by five metres. The last one lies behind a crest: whoever comes fast flies over it.
                    r.Mark("checkers").Speed(250).Body(BodyKind.Deck).Lanes(tech).Width(30).Straight(28).Hole(4, 24, -15, 2).Hole(74, 24, -3, 15).Hole(137, 26, -15, 4).Straight(100).Slope(5, 190).Slope(-4, 50).Straight(42).Slope(0, 220);
                    r.Mark("sweep").Lanes(road).Width(18).Body(BodyKind.Slab).Boost(0).Straight(14).Edges(wall, low).Compound(6, -3, 26, 60, 84, 62, 68, 58, 82).Fold(low, low).Slope(0, 300).CP().Wide(26).Launch(210);
                    // The lawn lies exactly where one would brake. The asphalt beside it leads into the bend on the wrong side.
                    r.Mark("lawn").Body(BodyKind.Deck).Lanes(tech).Width(28).Straight(26).Patch(6, 74, -4, 14, Surf.Grass).Hill(3, 90);
                    r.Mark("hairpin").Lanes(road).Body(BodyKind.Slab).Speed(230).Width(24).Edges(low, berm).Compound(7, 0.5, 24, -58, 68, -84, 54, -58, 70).Fold(low, low).Slope(0, 260).CP().Wide(26).Launch(180);
                    // Two bridges across the last basin: the right one is where a good exit leads and six metres wide, the left one twice that.
                    r.Mark("bridges").Tip("Right bridge: narrow and fast. Left bridge: wide", 60).Speed(300).Body(BodyKind.Deck).Lanes(tech).Width(32).Boost(10, 6).Straight(100).Hole(0, 52, -16, -13).Hole(0, 52, 0, 5.5).Hole(0, 52, 11.5, 16).Straight(76).Finish().Wide(22, 26).Straight(100);
                    b.Route("main", (r, 24, -1));

                    b.Venue.Put(Side.Bowl, 330, 40).Put(Side.Stand, 66, 108).Put(Side.Pits, 156, 196).Put(Side.Bowl, 232, 292); b.Venue.Rest = Side.Bank;
                    g.With(s =>
                    {
                        // two rings on the leap, a tall blade in the middle of the quilt
                        var lip = r.Sample(r.MarkS("lip") + 18); double yaw = DM.Atan2(lip.T.x, lip.T.z) * DM.RAD2DEG; s.Ring(lip.P.x, lip.P.z, yaw, 24, 7.5, 2.4); s.Spire(-46, -92, 46, 30, 8);
                        // trees stand in the seams of the quilt
                        for (int i = -5; i <= 5; i++) for (int j = -7; j <= 7; j++) { double x = i * 46 + 23, z = j * 46 + 23; if (((i * 5 + j * 3) % 4 + 4) % 4 == 1 && s.Clear(x, z, 16)) s.Plant(Plant.Cypress, x, z, 10 + ((i * 3 + j) & 3), true); }
                        s.Grove(Plant.Pine, Area.Blob(-230, -300, -120, -350, -90, -290, -180, -230, -240, -200), 19, 8, 13); s.Alley(Plant.Bush, 60, -396, -60, -396, 12, 3);
                    });
                }
            };
        }
    }
}
