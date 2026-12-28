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
                    // The land is the coast itself: a headland a hundred metres high, a lagoon at its foot, a spit of sand between that and the sea.
                    EdgeDef low = Low(), wall = Wall(Surf.Asphalt, 5), dune = Berm(Surf.Dirt); LaneDef road = new LaneDef(Surf.Asphalt, 1), paved = new LaneDef(Surf.Asphalt, 1, true);
                    var g = b.Country(); g.Beach = 3.2;
                    b.Open.Sea = Area.Blob(-478, 150, -486, 300, -480, 450, -462, 640, -410, 770, -290, 850, -120, 880, 110, 900, 340, 935, 540, 990, 900, 1250, 1500, 2200, 1500, 4500, -4500, 4500, -4500, -4500, 300, -4500, 250, -1500, 60, -600, -120, -270, -270, -160, -400, -60, -462, 50)
                        .Plus(Area.Blob(-330, 548, -240, 552, -150, 505, -60, 468, 30, 452, 62, 392, 18, 312, -70, 264, -190, 238, -300, 236, -366, 264, -370, 340, -350, 440));
                    var r = b.Road("a", new V3(46, 108.8, -18), 0);
                    r.Speed(200).Width(18).Now().Edges(low).Straight(24).Start().Straight(18).Slope(-9, 180).Straight(26).Boost(-20, 0);

                    // Swell: every bend lies in a dip, every change of direction on a crest. Turned over the top, the car slides wide.
                    r.Mark("swell").Tip("Turn in the dips, not over the crests").Speed(220).Turn(76, 68, 5, 6).Slope(-8, 160).Turn(-62, 64, 5, 6).CP().Wide(30).Slope(-8, 160).Turn(50, 72, 5, 2).Slope(-3, 210);

                    // Terraces: old vineyard steps that fan out round the hill. The turn belongs on the ground before each edge.
                    r.Mark("terraces").Speed(230).Width(20).Straight(46);
                    for (int i = 0; i < 5; i++) { r.Turn(-12, 100, 0, -3).Gap(1, -2.4, 0, -3).Straight(28); if (i == 1) r.CP().Wide(30).Launch(200); }

                    // Cove: the first great wall. It carries the speed of the hill round the bay.
                    r.Mark("cove").Tip("The wall carries your speed round the bay", 20).Speed(265).Width(18).Slope(-5, 220).Straight(20).Boost(-4, 0).CP().Wide(38, 18).Edges(low, wall).Straight(24).Turn(-135, 90, 4, -1.6).Fold(low, low).CP().Wide(30).Launch(210);

                    // Village: the street, the fountain on the square, and a gate that is on the left because the next bend goes right.
                    r.Mark("village").Speed(240).Width(16).Slope(2, 300).Straight(40).Lanes(paved).Mark("street").Turn(16, 170, 0, 1).Turn(-16, 170, 0, 0).Width(30).Mark("square").Straight(52).Width(18).Mark("gate").Straight(24).Lanes(road).Slope(-3, 220);

                    // Shelf: no slope to lean on, only the edge and the sea. It closes: brake late, turn late.
                    r.Mark("shelf").Tip("This bend closes: brake late, turn late").Speed(220).CP().Wide(30).Compound(6, -4, 36, 26, 140, 44, 76);

                    // Down to the beach over the edge of the dunes.
                    r.Mark("dune").Speed(250).Slope(-9, 200).Straight(30).CP().Wide(30).Jump(240, 170, 0.62, 1.5, 0.45, -13).Surface(Surf.Dirt).Width(22).Slope(-13, 300).Straight(16).Slope(0, 200);
                    r.Speed(225).Edges(low, dune).Turn(-110, 104, 6, 0).Fold(low, low);

                    // Surf: the spit of sand. Water, boats and soft sand; a dry line exists, and it is not much wider than the car.
                    r.Mark("surf").Tip("Water, boats, soft sand: find the dry line", 10).Speed(240).Width(26).Straight(14).CP().Wide(38); double k = r.Length;
                    r.Pool(6, 26, -1.8, 13).Pool(92, 26, -13, 1.4).Pool(178, 24, -13, 13).Straight(176).Straight(36);
                    b.Dinghy(r, k + 66, -4.4, 8, 0x1F78C8); b.Dinghy(r, k + 152, 5.0, -10, 0xD8432B); b.Dinghy(r, k + 158, -7.5, 24, 0x2E9E6B);

                    // Promenade: back on asphalt, but the tyres are still wet.
                    r.Mark("promenade").Speed(215).Lanes(road).Width(18).CP().Wide(30, 20).Straight(26).Turn(-104, 72, 4, 0).Straight(44).Mark("finish").Finish().Wide(30).Straight(120);
                    b.Route("main", (r, 24, -1));

                    double S(string mark) => r.MarkS(mark);
                    b.Open.Drop(r, S("shelf") + 10, S("dune") + 20, -1, 4, 22); b.Open.Drop(r, S("surf") - 40, S("promenade") + 40, -1, 12, 34); b.Open.Drop(r, S("surf") - 40, S("promenade") + 60, 1, 12, 34);
                    g.Paint(Area.Beside(r, S("street") - 14, S("square"), -1, 0, 14), Surf.Asphalt, true, 35); g.Paint(Area.Beside(r, S("street") - 14, S("square"), 1, 0, 14), Surf.Asphalt, true, 35); g.Paint(Area.Beside(r, S("square"), S("gate") + 14, -1, 0, 16), Surf.Asphalt, true, 35); g.Paint(Area.Beside(r, S("square"), S("gate") + 14, 1, 0, 16), Surf.Asphalt, true, 35);
                    g.With(s =>
                    {
                        s.Houses(r, S("street") - 10, S("square") - 4, -1, 3.0, 1); s.Houses(r, S("street") - 10, S("square") - 4, 1, 3.0, 2); s.Houses(r, S("square") + 2, S("gate") + 12, -1, 8, 3); s.Houses(r, S("square") + 2, S("gate") + 12, 1, 8, 4);
                        s.By(r, "square", 30, 2, (x, z, yaw) => s.Fountain(x, z, 3.6, 4.4)); s.TownGate(r, S("gate") + 8, -10, 4); s.By(r, "gate", -10, 34, (x, z, yaw) => s.Campanile(x, z, 36, yaw));
                        s.By(r, "swell", -150, -62, (x, z, yaw) => s.Lighthouse(x, z, 40));
                        // the harbour front: palms on both sides, houses along the run-out
                        for (int i = 0; i < 9; i++) for (int e = -1; e <= 1; e += 2) s.By(r, "promenade", 150 + i * 24, e * 21, (x, z, yaw) => s.Plant(Plant.Palm, x, z, 9.5 + (i * 5 + e + 1) % 4));
                        s.Houses(r, S("finish") + 34, S("finish") + 118, 1, 17, 5); for (int i = 0; i < 7; i++) s.By(r, "surf", 20 + i * 42, i % 2 == 0 ? -34 : 33, (x, z, yaw) => s.Plant(Plant.Palm, x, z, 8 + i % 3 * 1.6));
                    });
                }
            };
        }
    }
}
