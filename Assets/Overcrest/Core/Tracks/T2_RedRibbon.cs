namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// Rally through a canyon. Clay lets go early and keeps its speed, so corners are won before they begin. The track falls from a
        /// table mountain, leaps over the canyon and comes back through it: at the bottom lies a dry river whose bed is deep sand. Only its
        /// banks are fast, and the art is to swing from one to the other.
        /// </summary>
        private static TrackInfo RedRibbon()
        {
            return new TrackInfo
            {
                Id = "red-ribbon", Name = "Red Ribbon", Tagline = "Slide first, steer later", Difficulty = 2, Theme = 1, Seed = 23, Above = 9,
                Surfaces = new[] { "Dirt", "Asphalt", "Sand" },
                Design = b =>
                {
                    EdgeDef low = Low(Surf.Dirt), berm = Berm(Surf.Dirt).With(EdgeKind.Glass), rock = EdgeDef.Quarter(9, 62, 4, Surf.Dirt).With(EdgeKind.Glass), cliff = Wall(Surf.Dirt, 6), bank = EdgeDef.Quarter(10, 56, 5, Surf.Dirt).With(EdgeKind.Curb), gully = EdgeDef.Quarter(9, 48, 2, Surf.Dirt).With(EdgeKind.Curb);
                    LaneDef tar = new LaneDef(Surf.Asphalt, 1), clay = new LaneDef(Surf.Dirt, 1); var bed = new[] { new LaneDef(Surf.Dirt, 0.2), new LaneDef(Surf.Sand, 0.6), new LaneDef(Surf.Dirt, 0.2) }; var g = b.Country(30, 50, 2.5);
                    var r = b.Road("a", new V3(-10, 106, -118), 50);

                    // Table mountain: the first slide. Clay wants an early nose, and the exit decides where the first switchback begins.
                    r.Speed(230).Width(18).Now().Edges(low).Straight(24).Start().Straight(30).Boost(-10, 0);
                    r.Surface(Surf.Dirt).Edges(low, berm).Mark("dust").Tip("Slide first, steer later").Slope(-5, 300).Turn(-70, 104, 5, -5).Edges(low).CP().Wide(30);

                    // Switchbacks: one long slide each, linked by a short straight. Late in, early out.
                    r.Mark("switchbacks").Speed(200).Width(20).Slope(-7, 240).Straight(24).Edges(rock, low).Compound(7, -6, 30, 40, 84, 110, 60).Fold(low, low).Edges(low, rock).Deploy(0, 0.25).Straight(8).CP().Wide(30, 23).Deploy(0, 1).Straight(20).Compound(8, -5, 30, -100, 63, -50, 92).Fold(low, low).CP().Wide(30);

                    // Whoops in a gully: brake to keep the wheels down, or take the pad and fly from crest to crest.
                    r.Mark("whoops").Tip("Brake for the waves, or fly over them from the pad", 20).Speed(240).Width(15).Slope(0, 260).Edges(gully).Straight(26).Boost(-12, 4.5, 4);
                    for (int i = 0; i < 3; i++) r.Hill(1.5, 28).Hill(-1.5, 28);

                    // Leap over the canyon. The ramp opens like a fan towards the gully, so that nobody drives past it.
                    r.Mark("ramp").Edges(low).Surface(Surf.Asphalt).Width(38).Now().Straight(24).Width(32).Slope(8, 190).Straight(5);
                    r.Mark("leap").Surface(Surf.Dirt).Width(32).Jump(290, 232, 1.27, 1.5, 0.45, -9).Slope(-9, 400).Straight(60).CP().Wide(22, 30);

                    // Two lanes: asphalt outside, clay inside. Grip or distance; boulders guard the short way.
                    r.Mark("two lanes").Speed(260).Width(22).Edges(low, berm).Lanes(clay, tar).Slope(-2, 300).Straight(20); double lanes = r.Length; r.Turn(-140, 80, 6, -2, 0, 0.22);
                    b.Boulder(r, lanes + 62, -4.6, 1.4, 2.8); b.Boulder(r, lanes + 132, -3.4, 1.4, 2.8);

                    // A spine of rock leads down into the canyon, nothing left and right of it: light on its crest, and back on the wheels before the wall.
                    r.Mark("spine").Surface(Surf.Asphalt).Edges(EdgeDef.Open).Width(11).Slope(3, 190).Straight(6).CP().Slope(-9, 200).Straight(38);

                    // Great wall: it carries the car round faster than any slide, and points it down the river.
                    r.Mark("great wall").Speed(250).Surface(Surf.Dirt).Edges(low, cliff).Width(16).Slope(-4, 300).Straight(12).Turn(-112, 84, 0, -4, 0, 0.24).CP();

                    // Dry river: the bed is sand and swallows speed, the clay on both banks does not.
                    r.Mark("river").Tip("Sand is slow: swing from bank to bank", 20).Speed(270).Width(13).Edges(bank).Slope(-1.5, 300).Straight(12);
                    r.Lanes(bed).Turn(-64, 126, 0, -1.5).Surface(Surf.Dirt).Straight(10).CP().Straight(20).Lanes(bed).Turn(84, 124, 0, -1.5).CP().Surface(Surf.Dirt).Straight(40).Lanes(bed).Turn(-66, 132, 0, -1).Surface(Surf.Dirt).Straight(20);

                    // Ford: a dry plank on the left, but the last slide begins on that side.
                    r.Mark("ford").Edges(low).Width(18).CP().Wide(23, 18).Surface(Surf.Asphalt).Pool(10, 26, -5, 9).Straight(44);
                    r.Mark("last slide").Speed(210).Surface(Surf.Dirt).Width(22, 11).Now().Edges(Wall(Surf.Dirt, 8).With(EdgeKind.Glass), low).Width(22).Compound(7, 3, 30, 44, 112, 84, 76);

                    // Through the rock gate, off the last ledge, home.
                    r.Mark("arch").Speed(250).Lanes(tar).Edges(low).Width(18).Slope(5, 260).Boost(-10, -3).Straight(26).Slope(0, 260).Gap(1, -2.4, 0, -3).Straight(56).Slope(0, 300).Mark("finish").Finish().Wide(30).Straight(120);
                    b.Route("main", (r, 24, -1));

                    // The canyon the track leaps over and comes back through; it opens into a basin of rock with the finish in it.
                    double S(string mark) => r.MarkS(mark); double x0 = 0, z0 = 0; void At(string mark, double on, double right) { var n = r.Sample(S(mark) + on); V3 p = n.Point(right, 0); x0 = p.x; z0 = p.z; }
                    At("arch", 60, 0); var basin = Area.Round(x0 - 26, z0 - 52, 270, 470, 130, -11);
                    b.Open.Canyon(Area.Along(r, S("great wall") - 10, S("last slide") + 30, 29, 29).Plus(Area.Beside(r, S("spine") + 40, S("great wall") + 12, -1, 2.5, 60)).Plus(Area.Beside(r, S("spine") + 40, S("great wall") + 12, 1, 2.5, 40)).Plus(basin));
                    g.Paint(Area.Beside(r, S("last slide"), S("arch"), 1, 0, 26), Surf.Dirt); g.Paint(Area.Beside(r, S("last slide"), S("arch"), -1, 6, 16), Surf.Dirt);
                    g.With(s =>
                    {
                        s.By(r, "arch", 44, 0, (x, z, yaw) => s.RockGate(x, z, yaw, 34, 19)); s.By(r, "two lanes", 118, 62, (x, z, yaw) => s.RockGate(x, z, yaw - 60, 26, 15));
                        for (int i = 0; i < 4; i++) s.By(r, "dust", -60 + i * 52, -64 - i % 2 * 14, (x, z, yaw) => s.Telescope(x, z, 15, 215 + i * 4, 34)); s.By(r, "dust", -70, 46, (x, z, yaw) => s.Outpost(x, z, yaw + 200));
                    });
                }
            };
        }
    }
}
