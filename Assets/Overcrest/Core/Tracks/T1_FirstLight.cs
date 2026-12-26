namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// The coast road, from the headland down to the surf. Its idea: the ground decides when the car can turn. In a dip it is
        /// pressed down and bites, on a crest it is light and runs wide, in the air it does not turn at all. Whoever steers where
        /// the car is heavy never has to brake up here.
        /// </summary>
        private static TrackInfo FirstLight()
        {
            return new TrackInfo
            {
                Id = "first-light", Name = "First Light", Tagline = "Turn where the car is heavy", Difficulty = 1, Theme = 0, Seed = 11,
                Surfaces = new[] { "Asphalt", "Dirt", "Grass", "Water" },
                Design = b =>
                {
                    EdgeDef rail = EdgeDef.Rail, glass = EdgeDef.Glass, grass = EdgeDef.Verge(Surf.Grass, 3.4), beach = EdgeDef.Shoulder(Surf.Sand, 5), low = Low(), wall = Wall(), dune = Berm(Surf.Dirt);
                    LaneDef road = new LaneDef(Surf.Asphalt, 1);
                    var r = b.Road("a", new V3(0, 104, 0), 0);
                    r.Speed(200).Width(16).Now().Body(BodyKind.Ground).Edges(rail).Straight(24).Start().Straight(18).Slope(-9, 180).Straight(26).Boost(-20, 0);

                    // Swell: every bend lies in a dip, every change of direction on a crest. Turned over the top, the car slides wide.
                    r.Mark("swell").Tip("Turn in the dips, not over the crests").Speed(205).Edges(rail, grass).Turn(76, 60, 5, 6).Slope(-8, 150).Edges(grass, rail).Turn(-62, 56, 5, 6).CP().Slope(-8, 150).Edges(rail, grass).Turn(50, 62, 5, 2).Slope(-3, 200);

                    // Terraces: old vineyard steps that fan out round the hill. The turn belongs on the ground before each edge.
                    r.Mark("terraces").Speed(215).Width(22).Edges(glass, glass).Straight(46);
                    LaneDef vine = new LaneDef(Surf.Grass, 0.24); r.Lanes(vine, new LaneDef(Surf.Asphalt, 0.52), vine);
                    for (int i = 0; i < 5; i++) { r.Turn(-12, 92, 0, -3).Gap(1, -2.4, 0, -3).Straight(26); if (i == 2) r.CP().Launch(190); }

                    // Cove: the first great wall. It carries the speed of the hill round the bay.
                    r.Mark("cove").Tip("The wall carries your speed round the bay", 20).Speed(255).Lanes(road).Width(14).Edges(low).Slope(-5, 220).Straight(20).Boost(-4, 0).Edges(low, wall).Straight(24).Turn(-135, 56, 4, -2).Fold(low, low).CP().Launch(210);

                    // Gate: it stands on the inside, so the wall has to be left early.
                    r.Mark("gate").Speed(235).Slope(5, 200).Straight(34); b.Narrow(r, r.Length - 4, 7.5, -2.4); r.Straight(20).Slope(-3, 190);

                    // Shelf: no slope to lean on, only a pane of glass and the sea. It closes: brake late, turn late.
                    r.Mark("shelf").Tip("This bend closes: brake late, turn late").Speed(215).Edges(glass, EdgeDef.Curb).Compound(7, -4, 34, 26, 120, 42, 54).Edges(rail);

                    // Down to the beach over the edge of the dunes.
                    r.Mark("dune").Speed(250).Slope(-9, 200).Straight(30).CP().Jump(240, 170, 0.62, 1.5, 0.45, -13).Surface(Surf.Dirt).Width(20).Slope(-13, 300).Straight(46).Slope(0, 200);
                    r.Speed(215).Edges(beach, dune).Turn(-110, 68, 5, 0).Fold(beach, beach);

                    // Surf: water, boats and soft sand. A dry line exists, and it is not much wider than the car.
                    r.Mark("surf").Tip("Water, boats, soft sand: find the dry line", 10).Speed(230).Width(26).Lanes(new LaneDef(Surf.Sand, 0.2), new LaneDef(Surf.Dirt, 0.6), new LaneDef(Surf.Sand, 0.2)).Edges(beach).Straight(14).CP(); double k = r.Length;
                    r.Pool(6, 26, -1.8, 13).Pool(92, 26, -13, 1.4).Pool(178, 24, -13, 13).Straight(176).Edges(beach, rail).Straight(36);
                    b.Dinghy(r, k + 66, -4.4, 8, 0x1F78C8); b.Dinghy(r, k + 152, 5.0, -10, 0xD8432B); b.Dinghy(r, k + 158, -7.5, 24, 0x2E9E6B);

                    // Promenade: back on asphalt, but the tyres are still wet.
                    r.Mark("promenade").Speed(195).Lanes(road).Width(16).Edges(EdgeDef.Curb, low).Straight(26).Turn(-104, 62, 4, 0).Edges(rail).Straight(44).Mark("finish").Finish().Straight(120);
                    b.Route("main", (r, 24, -1));
                }
            };
        }
    }
}
