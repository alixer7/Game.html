namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// Down a mountain, from the summit to the ski stadium. Snow gives half the grip of a road, ice almost none: there the walls do the
        /// steering, and the only question is at which height one enters them.
        /// </summary>
        private static TrackInfo Whiteout()
        {
            return new TrackInfo
            {
                Id = "whiteout", Name = "Whiteout", Tagline = "Let the wall do the steering", Difficulty = 4, Theme = 2, Seed = 41,
                Surfaces = new[] { "Snow", "Ice", "Asphalt" },
                Design = b =>
                {
                    EdgeDef low = Low(), drift = Berm(Surf.Snow), wall = EdgeDef.Quarter(10, 74, 3, Surf.Snow).With(EdgeKind.Curb), run = EdgeDef.Quarter(7, 76, 2.4, Surf.Ice).With(EdgeKind.Glass, 1.6);
                    LaneDef ice = new LaneDef(Surf.Ice, 1), road = new LaneDef(Surf.Asphalt, 1), snow = new LaneDef(Surf.Snow, 1); var g = b.Country(34, 46, 3);
                    var r = b.Road("a", new V3(0, 262, 0), 0);

                    // Summit and cornice: three linked slides. The middle one hangs over the edge and decides both others.
                    r.Speed(190).Width(18).Now().Lanes(snow).Edges(low).Straight(24).Start().Slope(-6, 160).Straight(40).Boost(-24, 0);
                    r.Mark("cornice").Tip("Snow turns late: start the slide early").Speed(210).Edges(drift, low).Turn(40, 100, 3, -5).Straight(12).Edges(low).Turn(-84, 94, 2, -5).CP().Wide(38, 34).Edges(drift, low).Turn(60, 100, 3, -4).Edges(low).CP().Wide(30);

                    // The first ice: one bend with room to spare. Turn in before the ice begins, then leave the wheel alone.
                    r.Mark("curl").Tip("Turn in before the ice, then keep still", 60).Speed(240).Lanes(road).Width(13).Edges(run, run).Straight(24).Boost(-6, 0).Slope(-7, 240).Straight(12).Lanes(ice).Width(4).Slope(-4, 260).Straight(14).Compound(42, -4, 100, -106, 104).Slope(-3, 240).Straight(16).CP();

                    // The open slope: islands of rock and fir, and at every one the question left or right.
                    r.Mark("slope").Tip("Pick your line between the islands early", 10).Speed(260).Lanes(snow).Edges(low).Width(26).Slope(-7, 300).Straight(36); double m = r.Length; r.Straight(36).Hill(1.4, 34).Hill(-1.4, 34).Straight(10).CP().Wide(30).Straight(20).Hill(1.4, 34).Hill(-1.4, 34).Straight(16);

                    // Crevasse.
                    r.Mark("crevasse").Speed(260).Slope(3, 220).Straight(6).Mark("lip").Jump(270, 190, 0.86, 2, 0.45, -11).Width(28).Now().Mark("over").Slope(-10, 420).Straight(44).CP().Wide(30).Slope(0, 260);

                    // Frozen lake: steer on the snow, wait on the ice.
                    r.Mark("lake").Tip("Steer on the snow, wait on the ice", 20).Speed(260).Lanes(ice).Width(28).Straight(14); double k = r.Length;
                    r.Patch(0, 30, -7, 7, Surf.Snow).Patch(82, 32, -13, -3.5, Surf.Snow).Patch(82, 32, 3.5, 13, Surf.Snow).Patch(156, 60, 0, 14, Surf.Snow).Straight(158).Width(13).Straight(48);
                    b.Serac(r, k + 62, -3, 2.2, 5); b.Serac(r, k + 142, 4.6, 2.0, 4.6); b.Serac(r, k + 142, -12.5, 2.0, 4.6, 1);

                    // The shore: ice inside, a great wall of snow outside. It gives back all the speed that ice cannot turn.
                    r.Mark("shore").Speed(280).Lanes(new LaneDef(Surf.Ice, 0.4), new LaneDef(Surf.Snow, 0.6)).Edges(low, wall).Turn(-112, 134, 0, -1, 0, 0.28).Edges(low).CP().Wide(30);

                    // Gallery: asphalt again, but every inside is frozen. Cutting there is quick and spoils the tyres for the next bend.
                    r.Mark("gallery").Speed(260).Lanes(road).Width(15).Slope(-2, 240).Straight(20).Boost(0, 0).Straight(12).Mark("roof");
                    r.Patch(22, 40, -7.5, -0.6, Surf.Ice).Turn(-46, 120, 0, -3).Patch(26, 46, 0.6, 7.5, Surf.Ice).Turn(58, 114, 0, -4).CP().Patch(22, 40, -7.5, -0.6, Surf.Ice).Turn(-46, 116, 0, -4).Mark("roof end");

                    // The bob run through the wood. Enter each bend at the right height; the middle one turns almost back.
                    r.Mark("bob run").Tip("Enter high and let the walls steer", 70).Width(13).Speed(260).Straight(20).Boost(-4, 0).Slope(-8, 240).Straight(16).CP().Lanes(ice).Width(4).Edges(run, run).Slope(-4, 260).Straight(14);
                    r.Compound(42, -4, 96, 84, 104).CP().Launch(230).Straight(14).Compound(44, -3, 96, -150, 94).CP().Launch(230).Straight(16).Compound(42, -4, 96, 92, 104).Straight(14);

                    // Ski jump: straight down, a short table, and a landing slope that falls away under the flight.
                    r.Mark("ski jump").Speed(320).Lanes(snow).Width(16).Edges(low).Straight(20).CP().Wide(30).Slope(-20, 260).Straight(46).Slope(-7, 220).Straight(10).Mark("table").Gap(1.5, -2.4, 0, -9).Width(28).Now().Slope(-19, 320).Straight(84).Slope(0, 340).Straight(20).Mark("finish").Finish().Wide(30).Straight(150);
                    b.Route("main", (r, 24, -1));

                    double S(string mark) => r.MarkS(mark);
                    foreach (var q in new[] { (52.0, 9.5), (52, -9.5), (112, 0.5), (182, 11), (182, -8.5) }) b.Serac(r, m + q.Item1, q.Item2, 1.7, 4.6);
                    b.Open.Chasm(Area.Blob(58, 168, 86, 206, 98, 256, 98, 300, 91, 346, 70, 388, 62, 440, 90, 520, 190, 640, 420, 660, 640, 440, 660, 100, 420, -120, 200, -90, 90, 60), 96, 70); // the middle bend hangs over this
                    b.Open.Chasm(Area.Lane(r, S("lip") + 4, S("over") - 4, 0, 1, 130, 130), 46, 6);
                    g.Paint(Area.Along(r, S("lake") + 6, S("shore") + 6, 34, 30), Surf.Ice);
                    g.With(s =>
                    {
                        s.By(r, "cornice", -60, -38, (x, z, yaw) => s.Hut(x, z, yaw + 110, 14)); s.By(r, "bob run", 26, 0, (x, z, yaw) => s.RockGate(x, z, yaw, 26, 16));
                        s.Gallery(r, S("roof") + 4, S("roof end") - 4, 1, 10, 10);
                        foreach (var q in new[] { (58.0, 13.5), (55, -14.0), (118, 3.5), (187, 15), (186, -13.0) }) for (int i = 0; i < 3; i++) s.By(r, "slope", m - S("slope") + q.Item1 + 24 + i * 2.6, q.Item2 + (i - 1) * 2.4, (x, z, yaw) => s.Plant(Plant.Fir, x, z, 7 + i * 2.2));
                    });
                }
            };
        }
    }
}
