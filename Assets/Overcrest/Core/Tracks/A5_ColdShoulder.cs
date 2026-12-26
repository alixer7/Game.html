namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// Winter. On ice the walls do the steering: the bob run is won by entering each bend at the right height. And whoever
        /// comes off the ice carries it on his tyres into the next bend.
        /// </summary>
        private static TrackInfo ColdShoulder()
        {
            return new TrackInfo
            {
                Id = "cold-shoulder", Name = "Cold Shoulder", Tagline = "Let the walls steer", Difficulty = 3, Theme = 9, Seed = 505, Accent = 0x18C8FF, Accent2 = 0xFF5A36, Above = 5,
                Surfaces = new[] { "Asphalt", "Snow", "Ice" },
                Design = b =>
                {
                    EdgeDef low = Low(), wall = Wall(), glass = EdgeDef.Glass, drift = Berm(Surf.Snow), bank = Low(Surf.Snow), run = EdgeDef.Quarter(6.5, 98, 3, Surf.Ice).With(EdgeKind.Glass, 1.6);
                    LaneDef tech = new LaneDef(Surf.Asphalt, 1, true), road = new LaneDef(Surf.Asphalt, 1), snow = new LaneDef(Surf.Snow, 1), ice = new LaneDef(Surf.Ice, 1);
                    var r = b.Road("a", new V3(0, 64, 0), 0);
                    r.Speed(230).Width(16).Now().Edges(low).Straight(24).Start().Straight(20).Boost(0).Slope(-10, 190).Straight(30).Slope(-1, 240);
                    // Ice lies on the inside of the first bend: around it, or across it without touching the wheel.
                    r.Mark("ice patch").Tip("Ice hardly steers: cross it without turning", 20).Speed(230).Width(18).Edges(wall, low).Straight(16).Patch(24, 40, 0.5, 9, Surf.Ice).Turn(92, 58, 0, 0).Edges(low).Straight(26).CP().Launch(170);
                    // Snow: slow to turn, slow to stop. The bank outside carries whoever dares to use it.
                    r.Mark("snow").Speed(170).Lanes(snow).Width(21).Edges(drift, bank).Straight(30).Turn(150, 60, 0, -3.5).CP().Launch(160);
                    // The bob run, once around the start tower. Enter high and the wall does the rest.
                    r.Straight(14).Mark("bob run").Tip("Enter high and let the walls steer", 60).Lanes(road).Width(12).Edges(low).Speed(250).Straight(34).Super(0, 0, 11, 10).Slope(-8, 240).Straight(20).Lanes(ice).Width(5).Edges(run, run).Slope(-3, 260).Straight(30);
                    r.Compound(46, -3, 70, 270, 60).CP().Launch(220).Boost(2).Straight(40).Compound(42, -2, 60, -100, 60).Straight(24);
                    // Off the ice, but the tyres are still cold: this bend begins earlier than it looks.
                    r.Mark("icy tyres").Tip("Ice stays on your tyres for two seconds").Lanes(tech).Body(BodyKind.Deck).Width(26).Edges(glass).Slope(0, 240).CP().Launch(200).Straight(16).Hole(0, 26, -5, 5).Straight(40);
                    r.Lanes(road).Body(BodyKind.Slab).Width(18).Edges(low, wall).Turn(-100, 60, 0, 0).Straight(16);
                    r.Mark("jump").Slope(4, 240).Jump(240, 160, 0.7, 2.5, 0.45, -4).Lanes(snow).Edges(bank).Straight(30).CP().Launch(180);
                    // Short on snow or long on asphalt.
                    r.Mark("choice").Tip("Snow is shorter, asphalt is quicker", 20).Speed(200).Width(24).Lanes(new LaneDef(Surf.Snow, 1), new LaneDef(Surf.Asphalt, 1.2)).Edges(low, wall).Slope(0, 260).Turn(-180, 52, 0, 0).Straight(30).Finish().Straight(100);
                    b.Route("main", (r, 24, -1));
                }
            };
        }
    }
}
