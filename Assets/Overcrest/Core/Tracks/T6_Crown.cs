namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// The final exam above the city. Three roofs with three surfaces, a building site, a glass front that is driven on the
        /// wall, and a climb round the crown tower whose road has teeth. At its top the engine dies: from there to the finish
        /// there is only the height and the speed that the car brought along. The bridge behind the glass front shows early
        /// what that means.
        /// </summary>
        private static TrackInfo Crown()
        {
            return new TrackInfo
            {
                Id = "crown", Name = "Crown", Tagline = "Silence is speed", Difficulty = 5, Theme = 5, Seed = 67, Above = 9,
                Surfaces = new[] { "Asphalt", "Dirt", "Grass", "Magnet", "Water" },
                Design = b =>
                {
                    EdgeDef rail = EdgeDef.Rail, glass = EdgeDef.Glass, kerb = EdgeDef.Curb, low = Low(), wall = Wall(); LaneDef road = new LaneDef(Surf.Asphalt, 1), tech = new LaneDef(Surf.Asphalt, 1, true), mag = new LaneDef(Surf.Mag, 1);
                    var r = b.Road("a", new V3(0, 126, 0), 0);
                    // Rooftops. The bends end at the edge of the roof: a car that has not finished turning there lands sideways on the next surface.
                    // A skylight and the corner of a garden wall are where the short way would be, and every roof holds less than the one before.
                    r.Speed(190).Width(18).Now().Body(BodyKind.Deck).Edges(glass).Straight(24).Start().Boost(6, 0).Straight(40);
                    r.Mark("rooftops").Tip("Every roof grips less than the one before").Turn(34, 54, 4).Gap(13, -3.5, 0, -3);
                    r.Surface(Surf.Dirt).Straight(30).Slope(0, 300).Hole(28, 13, -9, -4.2).Turn(-61, 58, 0).Straight(10).Gap(12, -2.5, 0, -2.5);
                    r.Surface(Surf.Grass).Straight(30).Slope(0, 300); double ga = r.Length; r.Turn(40, 74, 0); b.Fin(r, ga + 14, 8.9, ga + 31, 5.8, 1.15, 0.6, -1); b.Fin(r, ga + 31, 5.8, ga + 46, 8.9, 1.15, 0.6, 0); r.Straight(16).CP().Launch(150);
                    // Site: down from the last roof into the clay pit. Pipes lie where the wide exit would lead.
                    r.Mark("site").Speed(200).Jump(205, 95, 0.55, 2, 0.45, -11).Surface(Surf.Dirt).Width(22).Now().Edges(glass).Straight(26).Slope(0, 130).Edges(glass, EdgeDef.Quarter(8, 70, 2, Surf.Dirt).With(EdgeKind.Glass, 1.6));
                    double si = r.Length; r.Turn(-165, 48, 0, -1); b.Pillar(r, si + 140, 4.2, 1.1, 5, -1); r.Fold(glass, glass).CP().Launch(130);
                    // Glass front: the windows stand open, low, high, low.
                    r.Mark("facade").Surface(Surf.Asphalt).Speed(240).Width(17).Straight(20).Boost(0, 0).Straight(12).Pivot(0).Slope(-3, 400).Straight(46);
                    r.Lanes(tech).Edges(glass, rail); r.Hole(66, 16, -8, 0.2).Hole(120, 16, -0.2, 8).Hole(174, 16, -8, -1.2); r.Turn(-80, 120, 76, -1, 0, 0.32, 0.34, 0.34).Pivot(1).Straight(30).CP().Launch(190);
                    // Silence, first lesson: four posts on a bridge. Weaving costs speed, the straight thread between them does not.
                    r.Mark("silence").Tip("Engine off: every swerve costs speed", 16).Lanes(road).Speed(200).Width(12).Edges(kerb).Coast(16).Slope(-2.4, 300).Straight(34); double po = r.Length;
                    for (int i = 0; i < 4; i++) b.Pillar(r, po + i * 32, i % 2 == 0 ? 1.95 : -1.95, 0.6, 4, i % 2 == 0 ? -1 : 1);
                    r.Straight(124).Edges(low, low).Width(16).Turn(-90, 84, 6, -2).Slope(0, 300).CP().Launch(180);
                    // Fountain: inside round the basin, outside round the basin, or straight through it.
                    r.Mark("fountain").Speed(280).Reset(14).Super(30, -3.5).Straight(24).Turn(13, 250).Turn(-13, 250).Width(27).Edges(glass, glass).Straight(20).Slope(0, 300).Pool(28, 112, -4.4, 4.2).Turn(170, 44, 0).CP().Launch(150);
                    r.Mark("turnover").Speed(260).Width(15).Straight(30).Pivot(0).Straight(48).Boost(0).Straight(42).Lanes(mag).Rise(20, 36, 8); r.Straight(46).Bank(0, 110).Pivot(1).Lanes(road).Straight(30).CP().Launch(210);
                    // The crown: once and a quarter round the tower, uphill, and the road has teeth on both sides.
                    r.Mark("crown").Tip("The road has teeth: left, right, left, right", 70).Speed(220).Width(18).Slope(4.3, 320).Edges(kerb, low); r.Hole(84, 16, -9, -2.4).Hole(178, 16, 2.4, 9).Hole(272, 16, -9, -2.4).Hole(366, 16, 2.4, 9); r.Turn(-460, 54, 24, 4.3, 0, 0.1).CP().Launch(190);
                    // Silence. No engine from here to the finish.
                    r.Mark("descent").Tip("No engine from here: keep what you have", 18).Speed(260).Coast(18).Edges(glass).Straight(14).Slope(-13, 220).Straight(20).Slope(-5, 260).Jump(290, 150, 0.8, 2.5, 0.45, -9).Width(22).Now().Straight(66).Slope(-1.8, 300);
                    r.Mark("avenue").Width(20).Edges(glass).Straight(16).Moguls(4, 3, 0.9, 40, 6.6).Straight(124).CP().Launch(200);
                    r.Mark("last word").Speed(240).Edges(glass, wall).Turn(-150, 58, 0, -1.5).Fold(glass, glass); b.Narrow(r, r.Length + 62, 8, -3.4, 14, 4); r.Straight(110).Mark("finish").Finish().Straight(120);
                    b.Route("main", (r, 24, -1));
                }
            };
        }
    }
}
