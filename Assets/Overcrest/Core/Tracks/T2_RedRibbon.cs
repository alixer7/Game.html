namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// Rally through a canyon. Dirt lets go early and keeps its speed, so corners are won before they begin. The asphalt
        /// pieces in between are where a badly set up slide costs the most.
        /// </summary>
        private static TrackInfo RedRibbon()
        {
            return new TrackInfo
            {
                Id = "red-ribbon", Name = "Red Ribbon", Tagline = "Slide first, steer later", Difficulty = 2, Theme = 1, Seed = 23,
                Surfaces = new[] { "Dirt", "Asphalt" },
                Design = b =>
                {
                    // Loose ground on the inside, a rail where the mesa drops away.
                    EdgeDef dirt = EdgeDef.Shoulder(Surf.Dirt, 2.6), kerb = EdgeDef.Verge(Surf.Dirt, 2.6), rail = EdgeDef.Rail;
                    var r = b.Road("a", new V3(0, 96, 0), 0);
                    // Mesa top: asphalt launch, first bend on dirt at full speed. Teaches that dirt wants an early nose.
                    r.Speed(230).Width(16).Now().Edges(rail).Straight(24).Start().Straight(66).Boost(-18, 3);
                    r.Surface(Surf.Dirt).Edges(dirt, rail).Body(BodyKind.Ground).Mark("dust").Slope(-5, 300).Turn(-66, 112, 13, -6).CP();
                    // Switchbacks: two berms that link into one long slide if the first exit is kept narrow.
                    r.Mark("switchbacks").Speed(150).Edges(rail, dirt).Slope(-9, 220).Straight(26).Width(18).Slope(-3, 160).Turn(162, 31, 20, -5, 0, 0.18).Straight(11).Edges(dirt, rail).Straight(11).Turn(-150, 36, 22, -2, 0, 0.18).Width(16);
                    // Rollers in a gully: brake to keep the wheels down, or take the pad at the edge and jump from crest to crest. The
                    // banks catch whoever flies crooked, for a price.
                    var gully = EdgeDef.Quarter(6.5, 52, 0.8, Surf.Dirt);
                    r.Mark("rollers").Speed(200).Edges(rail).Slope(0, 150).Straight(12).Edges(gully).Deploy(0, 0).Now().Deploy(1, 1).Straight(34).Boost(-12, 5, 4).CP();
                    for (int i = 0; i < 3; i++) r.Hill(2.3, 27).Hill(-2.3, 27);
                    // Leap over the canyon from a paved ramp.
                    r.Mark("ramp").Surface(Surf.Asphalt).Deploy(0, 0).Straight(30).Edges(rail).Body(BodyKind.Slab).Width(20).Straight(66).Boost(-10, 0, 15).Slope(6, 170).Straight(8);
                    r.Mark("leap").Surface(Surf.Dirt).Width(26).Jump(272, 175, 1.05, 2.5, 0.45, -10).Edges(rail).Body(BodyKind.Ground).Slope(-20, 650).Straight(64).Slope(-2, 260).CP();
                    // Two lanes: asphalt outside, dirt inside. Grip or distance.
                    r.Mark("two lanes").Speed(220).Width(20).Edges(rail, kerb).Lanes(new LaneDef(Surf.Asphalt, 1), new LaneDef(Surf.Dirt, 0.9)).Straight(40).Turn(142, 64, 10, -3, 0, 0.22).Straight(24);
                    // Great berm: the wall is the fast way round, and it points the car back down the canyon.
                    r.Mark("great berm").Speed(210).Surface(Surf.Dirt).Edges(EdgeDef.Wall(1.0), dirt).Straight(26).CP().Width(17).Turn(112, 42, 46, -1, 0, 0.24, 0.3, 0.3);
                    // Canyon run, back under the leap. Three bends on alternating surface, each exit sets up the next.
                    r.Mark("canyon").Speed(260).Straight(20).Surface(Surf.Asphalt).Edges(kerb, rail).Boost(-4, 3.4).Turn(-30, 150, 9, -1.5);
                    r.Surface(Surf.Dirt).Edges(rail, dirt).Turn(56, 104, 14, -1.5).Surface(Surf.Asphalt).Edges(kerb, rail).Turn(-48, 98, 14, -1);
                    // Ford: water drags, the plank does not. Four metres wide.
                    r.Mark("ford").Straight(26).Lanes(new LaneDef(Surf.Water, 0.72), new LaneDef(Surf.Asphalt, 0.28)).Edges(EdgeDef.Wall(0.8)).Straight(17).Surface(Surf.Dirt).Edges(dirt).Straight(24).CP();
                    // Narrows: brake once for both hairpins or twice for one each.
                    r.Mark("narrows").Speed(170).Width(15).Edges(EdgeDef.Wall(1.1)).Turn(-104, 38, 18, 1, 0, 0.2).Straight(14).Turn(118, 34, 18, 4, 0, 0.2).Width(16);
                    // Through the arch, over the crest, home.
                    r.Mark("arch").Speed(240).Surface(Surf.Asphalt).Edges(rail).Slope(6, 180).Boost(-8, -3.2).Tunnel(9).Straight(44).Tunnel(0).Slope(-5, 300).Edges(kerb, rail).Turn(-34, 150, 9, -5).Edges(rail);
                    r.Slope(0, 260).Straight(14).Mark("finish").Finish().Straight(140);
                    b.Route("main", (r, 24, -1));
                }
            };
        }
    }
}
