namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// Down a glacier. Snow slides like dirt but forgives less speed. Ice hardly steers at all: only walls, slope and
        /// where the nose points on arrival decide where the car goes.
        /// </summary>
        private static TrackInfo Whiteout()
        {
            return new TrackInfo
            {
                Id = "whiteout", Name = "Whiteout", Tagline = "Let the wall do the steering", Difficulty = 4, Theme = 2, Seed = 41,
                Surfaces = new[] { "Snow", "Ice", "Asphalt" },
                Design = b =>
                {
                    EdgeDef rail = EdgeDef.Rail, glass = EdgeDef.Glass, low = Low(), drift = Berm(Surf.Snow), bank = Low(Surf.Snow);
                    EdgeDef curl = EdgeDef.Quarter(6.5, 98, 2.0, Surf.Ice).With(EdgeKind.Glass, 1.4), run = EdgeDef.Quarter(6.5, 98, 3, Surf.Ice).With(EdgeKind.Glass, 1.6);
                    LaneDef ice = new LaneDef(Surf.Ice, 1), road = new LaneDef(Surf.Asphalt, 1), snow = new LaneDef(Surf.Snow, 1);
                    var r = b.Road("a", new V3(0, 250, 0), 0);
                    // Summit gate and the cornice: three linked slides. The middle one hangs over the edge and decides both others.
                    r.Speed(190).Width(16).Now().Lanes(snow).Edges(rail).Body(BodyKind.Ground).Straight(24).Start().Slope(-6, 160).Straight(56).Boost(-34, 0);
                    r.Mark("cornice").Tip("Snow turns late: start the slide early").Speed(175).Edges(drift, bank).Turn(50, 88, 0, -5).Body(BodyKind.Slab).Edges(bank, EdgeDef.Curb).Turn(-105, 62, 0, -5).CP().Body(BodyKind.Ground).Edges(drift, bank).Turn(80, 58, 0, -4);
                    // The first ice: one bend with room to spare. Turn in before the ice begins, then leave the wheel alone.
                    r.Mark("curl").Tip("Turn in before the ice, then keep still", 60).Speed(215).Lanes(road).Width(12).Edges(low).Straight(30).Boost(-6, 0).Slope(-7, 240).Straight(14).Lanes(ice).Width(7).Edges(curl, curl).Slope(-3, 260).Straight(18);
                    r.Compound(38, -3, 60, -115, 76).Straight(20).CP();
                    // Mogul field. The easy lines between the humps are blocked in turns.
                    r.Mark("moguls").Speed(215).Lanes(snow).Width(19).Edges(glass).Straight(34); double m = r.Length; r.Moguls(0, 4, 0.9, 38, 5).Straight(152);
                    foreach (var q in new[] { (56.0, 2.5), (56, -8.2), (114, -2.5), (114, 8.2) }) b.Serac(r, m + q.Item1, q.Item2, 1.3, 3.6, q.Item2 > 0 ? -1 : 1);
                    // Crevasse.
                    r.Mark("crevasse").Speed(240).Width(17).Straight(44).Slope(3, 200).Straight(8).Jump(240, 172, 0.72, 2, 0.45, -11).Width(24).Now().Slope(-13, 420).Straight(52).Slope(0, 240).CP();
                    // Frozen lake: steer on the snow, wait on the ice.
                    r.Mark("lake").Tip("Steer on the snow, wait on the ice", 20).Speed(225).Lanes(ice).Width(26).Edges(bank).Straight(16); double k = r.Length;
                    r.Patch(0, 32, -6.5, 6.5, Surf.Snow).Patch(92, 32, -12, -3.5, Surf.Snow).Patch(92, 32, 3.5, 12, Surf.Snow).Patch(184, 58, -2, 13, Surf.Snow).Straight(238);
                    b.Serac(r, k + 74, 0, 2.2, 5); b.Serac(r, k + 166, -8.6, 2.0, 4.6, 1); b.Serac(r, k + 166, 8.6, 2.0, 4.6, -1);
                    // The shore: ice inside, snow outside. Short and early, or long and in control.
                    r.Mark("shore").Speed(165).Lanes(new LaneDef(Surf.Ice, 0.42), new LaneDef(Surf.Snow, 0.58)).Width(24).Edges(bank, drift).Turn(-110, 60, 0, 0, 0, 0.24).CP();
                    // Gallery: asphalt again, but every inside is frozen. Cutting there is quick and spoils the tyres for the next bend.
                    r.Mark("gallery").Speed(230).Lanes(road).Width(14).Edges(low).Slope(2, 240).Straight(20).Boost(0, 0).Straight(20).Edges(EdgeDef.Curb).Tunnel(8.5);
                    r.Patch(20, 34, -7, -0.6, Surf.Ice).Turn(-44, 76, 0, -3).Patch(24, 38, 0.6, 7, Surf.Ice).Turn(56, 66, 0, -4).Patch(20, 32, -7, -0.6, Surf.Ice).Turn(-42, 70, 0, -4).Tunnel(0).CP();
                    // The bob run. Enter each bend at the right height; the last one tightens.
                    r.Mark("bob run").Tip("Enter high and let the walls steer", 70).Width(12).Edges(low).Speed(250).Straight(34).Super(0, 0, 11, 10).Slope(-8, 240).Straight(20).Lanes(ice).Width(5).Edges(run, run).Slope(-3, 260).Straight(30);
                    r.Compound(46, -3, 70, 170, 74).CP().Launch(225).Boost(2).Straight(36).Compound(44, -3, 62, -100, 70, -93, 58).Straight(24);
                    // Ski jump: straight down, a short table, and a landing slope that falls away under the flight.
                    r.Mark("ski jump").Speed(320).Lanes(snow).Width(14).Edges(glass).Straight(30).CP().Slope(-21, 240).Straight(56).Slope(-7, 200).Straight(12).Gap(1.5, -2.4, 0, -9).Width(24).Now().Slope(-20, 300).Straight(110).Slope(0, 320).Straight(20).Mark("finish").Finish().Straight(130);
                    b.Route("main", (r, 24, -1));
                }
            };
        }
    }
}
