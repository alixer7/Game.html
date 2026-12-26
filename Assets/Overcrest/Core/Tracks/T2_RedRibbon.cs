namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// Rally through a canyon. Clay lets go early and keeps its speed, so corners are won before they begin. At the bottom lies
        /// a dry river: its bed is deep sand, only the walls are fast, and the art is to swing from one wall to the other.
        /// </summary>
        private static TrackInfo RedRibbon()
        {
            return new TrackInfo
            {
                Id = "red-ribbon", Name = "Red Ribbon", Tagline = "Slide first, steer later", Difficulty = 2, Theme = 1, Seed = 23, Above = 9,
                Surfaces = new[] { "Dirt", "Asphalt", "Sand" },
                Design = b =>
                {
                    EdgeDef low = Low(Surf.Dirt), berm = Berm(Surf.Dirt), cliff = Wall(Surf.Dirt, 6), canyon = EdgeDef.Quarter(9, 58, 9, Surf.Dirt).With(EdgeKind.Glass, 1.6), loose = EdgeDef.Shoulder(Surf.Sand, 3.2), rail = EdgeDef.Rail, glass = EdgeDef.Glass;
                    var r = b.Road("a", new V3(0, 96, 0), 0);
                    // Mesa top: the first slide. Clay wants an early nose; the inside is sand and pays nobody.
                    r.Speed(230).Width(16).Now().Edges(rail).Straight(24).Start().Straight(48).Boost(-12, 3);
                    r.Surface(Surf.Dirt).Edges(loose, berm).Body(BodyKind.Ground).Mark("dust").Tip("Slide first, steer later").Slope(-5, 300).Turn(-66, 112, 6, -6).CP();
                    // Switchbacks: the first one is flat and has to be braked for, the second leans on its berm. They link into one long
                    // slide if the first exit is kept narrow.
                    r.Mark("switchbacks").Speed(150).Edges(glass, loose).Slope(-9, 220).Straight(26).Width(18).Slope(-3, 160).Turn(162, 31, 7, -5, 0, 0.18).Straight(9).Edges(loose, berm).Straight(15).Turn(-150, 36, 10, -2, 0, 0.18).Width(16);
                    // Whoops in a gully: brake to keep the wheels down, or take the pad at the edge and jump from crest to crest.
                    var gully = EdgeDef.Quarter(7, 62, 1.2, Surf.Dirt).With(EdgeKind.Glass, 1.4);
                    r.Mark("whoops").Tip("Brake for the waves, or jump them from the pad", 20).Speed(200).Edges(rail).Slope(0, 150).Straight(12).Edges(gully).Deploy(0, 0).Now().Deploy(1, 1).Straight(30).Boost(-10, 4.5, 4).CP();
                    for (int i = 0; i < 3; i++) r.Hill(1.8, 27).Hill(-1.8, 27);
                    r.Straight(34);
                    // Leap over the canyon from a paved ramp, onto clay that falls away.
                    r.Mark("ramp").Surface(Surf.Asphalt).Fold(glass, glass).Body(BodyKind.Slab).Width(18).Straight(26).Slope(4, 170).Straight(6);
                    r.Mark("leap").Surface(Surf.Dirt).Width(22).Jump(300, 222, 0.66, 1.5, 0.45, -8).Edges(low).Body(BodyKind.Ground).Slope(-13, 420).Straight(84).Slope(-3, 260).CP();
                    // Two lanes: asphalt outside, clay inside. Grip or distance; boulders guard the short way.
                    r.Mark("two lanes").Speed(220).Width(20).Edges(berm, loose).Lanes(new LaneDef(Surf.Asphalt, 1), new LaneDef(Surf.Dirt, 0.9)).Straight(40); double lanes = r.Length; r.Turn(142, 64, 6, -3, 0, 0.22);
                    b.Boulder(r, lanes + 58, 4.6, 1.4, 2.8); b.Boulder(r, lanes + 122, 3.6, 1.4, 2.8);
                    // Arched bridge, nothing left and right of it: the car is light on top and has to be down again when the wall begins.
                    r.Mark("bridge").Surface(Surf.Asphalt).Body(BodyKind.Slab).Edges(EdgeDef.Open).Width(8.4).Slope(3, 150).Straight(8).Slope(-5, 150).Slope(-2, 150).Straight(6).CP();
                    // Great wall: it carries the car round faster than any slide, and points it down the river.
                    r.Mark("great wall").Speed(210).Surface(Surf.Dirt).Body(BodyKind.Ground).Edges(cliff, low).Width(14).Straight(18).Turn(112, 44, 0, -2, 0, 0.24);
                    // Dry river: the bed is sand and swallows speed, the clay on both sides does not. Between the bends lies firm ground:
                    // swing across it, and the wheels never touch the sand.
                    r.Mark("river").Tip("Sand is slow: swing from wall to wall", 20).Speed(220).Width(10).Edges(canyon).Straight(30);
                    r.Surface(Surf.Sand).Turn(-70, 72, 0, -2.5).Surface(Surf.Dirt).Straight(44).Surface(Surf.Sand).Turn(104, 66, 0, -2.5).CP().Surface(Surf.Dirt).Straight(44).Surface(Surf.Sand).Turn(-64, 76, 0, -2.5).Surface(Surf.Dirt).Straight(26);
                    // Ford: the plank keeps the tyres dry but starts the hairpin from the wrong side.
                    r.Mark("ford").Speed(170).Fold(glass, glass).Width(15).Slope(0, 200).Straight(20).CP().Surface(Surf.Asphalt).Pool(6, 26, -7.5, 3.4).Straight(38);
                    r.Mark("last slide").Surface(Surf.Dirt).Edges(EdgeDef.Wall(1.2), loose).Turn(128, 34, 6, 4, 0, 0.2).Width(16);
                    // Through the arch, off the last ledge, home.
                    r.Mark("arch").Speed(240).Surface(Surf.Asphalt).Edges(rail).Slope(6, 180).Boost(-8, -3.2).Tunnel(9).Straight(30).Tunnel(0).Slope(0, 200).Straight(8).Gap(1, -2.8, 0, -4).Straight(44).Slope(0, 300).Mark("finish").Finish().Straight(120);
                    b.Route("main", (r, 24, -1));
                }
            };
        }
    }
}
