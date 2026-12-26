namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// Water. A fast car that goes straight skims across it, a slow one sinks in; either way the tyres stay wet for two
        /// seconds, and that belongs to the next bend. Dirt dries them three times as fast.
        /// </summary>
        private static TrackInfo Undertow()
        {
            return new TrackInfo
            {
                Id = "undertow", Name = "Undertow", Tagline = "Straight through or not at all", Difficulty = 3, Theme = 6, Seed = 606, Accent = 0xFF4F43, Accent2 = 0x12C6D6, Above = 4,
                Surfaces = new[] { "Asphalt", "Water", "Dirt" },
                Design = b =>
                {
                    EdgeDef low = Low(), wall = Wall(), glass = EdgeDef.Glass, berm = Berm(), pipe = EdgeDef.Quarter(7, 116, 1, Surf.Asphalt).Look(true).With(EdgeKind.Glass, 1.2);
                    LaneDef tech = new LaneDef(Surf.Asphalt, 1, true), road = new LaneDef(Surf.Asphalt, 1);
                    var r = b.Road("a", new V3(0, 58, 0), 0);
                    r.Speed(230).Width(17).Now().Edges(low).Straight(24).Start().Straight(20).Boost(0).Slope(-9, 190).Straight(26).Slope(0, 260);
                    // A pool across the way into the first bend. The dry strip lies outside: slower to reach, but the tyres stay dry.
                    r.Mark("splash").Tip("Cross water fast and straight", 10).Width(18).Edges(glass).Straight(16).Pool(4, 22, -4, 9).Straight(34).Edges(glass, low).Turn(94, 66, 0, -1).CP().Launch(170);
                    // A pool in the middle, then a strip of dirt that dries the tyres on the wrong side of the road.
                    r.Mark("dry line").Tip("Wet tyres slide. Dirt dries them quickly", 30).Speed(230).Slope(0, 260).Edges(glass).Width(17).Straight(8).Pool(4, 26, -4.5, 4.5).Straight(34).Patch(2, 34, 0.5, 8.5, Surf.Dirt).Straight(38).Edges(glass, low).Turn(146, 58, 0, -1).CP().Launch(160);
                    // Three steps down. Behind each one there is a dry island, never where the last one was.
                    r.Mark("cascade").Lanes(tech).Width(22).Edges(glass).Slope(0, 260).Straight(16).Gap(1, -2.4, 0, 0).Pool(19, 26, -11, 1.8).Straight(56).Gap(1, -2.4, 0, 0).Pool(19, 26, -1.8, 11).Straight(56).Gap(1, -2.4, 0, 0).Pool(19, 26, -11, 1.8).Straight(50).CP().Launch(190);
                    // The engine is off. What the water takes here does not come back, and whoever gets too slow sinks in deeper.
                    r.Mark("undertow").Tip("Engine off: every swerve costs speed", 15).Body(BodyKind.Slab).Width(20).Coast(15).Slope(-2.5, 300).Pool(27, 28, -2.4, 10).Pool(81, 28, -10, 2.4).Pool(135, 28, -2.4, 10).Straight(182).Reset(-10);
                    // Round the pipe: the floor is under water, the wall is dry. Come in on the left.
                    r.Mark("pipe").Tip("The floor is flooded, the wall is dry", 40).Lanes(road).Speed(240).Width(11).Edges(pipe, pipe).Straight(30).Pool(50, 200).Turn(230, 62, 0, -3, 0, 0.32).CP().Launch(200);
                    r.Mark("leap").Edges(low).Width(16).Slope(3, 260).Boost(4).Straight(20).Jump(305, 190, 0.55, 1.5, 0.45, -4).Pool(28, 34, 0, 8).Straight(30).Slope(0, 260);
                    // A pond where the apex should be, and another where the exit should be.
                    r.Mark("pond").Width(24).Edges(glass).Straight(10).Pool(88, 66, -12.5, 0.5).Pool(204, 40, 2, 12.5).Turn(-180, 62, 0, 0).CP().Launch(180);
                    // Dirt dries the tyres, if one keeps out of the two pools at the apexes.
                    r.Mark("last splash").Boost(0).Straight(20).Lanes(new LaneDef(Surf.Dirt, 1)).Width(18).Straight(16).Pool(8, 26, 0, 9.5).Turn(26, 120).Pool(8, 26, -9.5, 0).Turn(-26, 120).Lanes(road).Width(16).Pool(18, 22).Straight(60).Finish().Straight(90);
                    b.Route("main", (r, 24, -1));
                }
            };
        }
    }
}
