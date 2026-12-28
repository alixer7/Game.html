namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// Winter. A bob run is dug into the snow between two hills, and on its ice the walls do the steering: each bend is won by
        /// entering it at the right height. Whoever comes off the ice carries it on his tyres into the next bend.
        /// </summary>
        private static TrackInfo ColdShoulder()
        {
            return new TrackInfo
            {
                Id = "cold-shoulder", Name = "Cold Shoulder", Tagline = "Let the walls steer", Difficulty = 3, Theme = 9, Seed = 505, Accent = 0x18C8FF, Accent2 = 0xFF5A36,
                Surfaces = new[] { "Asphalt", "Snow", "Ice" },
                Design = b =>
                {
                    var g = b.Settle(302, 468, Vista.Peaks, wave: 4);
                    EdgeDef low = Low(), wall = Wall(), drift = Berm(Surf.Snow), run = EdgeDef.Quarter(7, 76, 2.4, Surf.Ice).With(EdgeKind.Glass, 1.6);
                    LaneDef tech = new LaneDef(Surf.Asphalt, 1, true), road = new LaneDef(Surf.Asphalt, 1), snow = new LaneDef(Surf.Snow, 1), ice = new LaneDef(Surf.Ice, 1);
                    var r = b.Road("a", new V3(-82, 52, 227), 35);
                    r.Speed(230).Body(BodyKind.Slab).Lanes(road).Width(20).Now().Edges(low).Straight(24).Start().Straight(20).Boost(0).Slope(-10, 190).Straight(26).Slope(-2, 240);
                    // A frozen pond reaches into the first bend: around it, or across it without touching the wheel.
                    r.Mark("ice patch").Tip("Ice hardly steers: cross it without turning", 20).Speed(250).Width(24).Straight(14).Patch(26, 52, 0.5, 12, Surf.Ice).Turn(92, 72, 0, -1).CP().Launch(190);
                    // Snow: slow to turn, slow to stop. The bank outside carries whoever dares to use it.
                    r.Mark("snow").Speed(210).Lanes(snow).Width(26).Edges(drift, low).Straight(24).Compound(4, -5, 30, 58, 88, 54, 64).CP().Wide(26).Launch(180).Fold(low, low);
                    // The bob run. Enter high and the wall does the rest.
                    r.Mark("bob run").Tip("Enter high and let the walls steer", 60).Lanes(road).Width(14).Speed(270).Straight(24).Slope(-9, 240).Straight(16).Lanes(ice).Width(4).Edges(run, run).Slope(-4, 260).Straight(20);
                    r.Compound(42, -6, 100, -146, 100).CP().Launch(240).Straight(10).Compound(42, 3, 100, 146, 98).Slope(-2, 240).Straight(20).Fold(low, low);
                    // Off the ice, but the tyres are still cold: this bend begins earlier than it looks.
                    r.Mark("icy tyres").Tip("Ice stays on your tyres for two seconds").Lanes(tech).Body(BodyKind.Deck).Width(28).Slope(0, 240).CP().Wide(26).Launch(210).Straight(44).Hole(0, 26, -5.5, 5.5).Straight(42);
                    r.Lanes(road).Body(BodyKind.Slab).Width(24).Edges(wall, low).Turn(100, 92, 6, 1).Fold(low, low).Straight(10);
                    r.Mark("jump").Slope(5, 240).Mark("lip").Jump(260, 170, 0.6, 2.5, 0.45, -5).Lanes(snow).Width(28).Straight(24).CP().Wide(26).Launch(200);
                    // Short on snow or long on asphalt.
                    r.Mark("choice").Tip("Snow is shorter, asphalt is quicker", 20).Speed(220).Width(28).Lanes(new LaneDef(Surf.Asphalt, 1.2), new LaneDef(Surf.Snow, 1)).Edges(Berm(), low).Slope(5, 260).Turn(100, 64, 0, 5).CP().Wide(26, 23).Launch(170).Turn(80, 60, 0, 1).Fold(low, low).Straight(24).Finish().Wide(26).Straight(90);
                    b.Route("main", (r, 24, -1));

                    // the rest of the frozen pond, on the inside of the first bend
                    g.Paint(Area.Blob(26, 344, 48, 362, 74, 378, 104, 380, 112, 360, 92, 338, 62, 326, 36, 326), Surf.Ice);
                    b.Venue.Put(Side.Bowl, 98, 150).Put(Side.Stand, 10, 50).Put(Side.Pits, 188, 214).Put(Side.Bowl, 240, 284); b.Venue.Rest = Side.Bank;
                    g.With(s =>
                    {
                        // a winter sports ground: start house, cable car down to the hill in the middle, a gate of rock before the run
                        s.Hut(-122, 252, 125, 13); s.Cableway(-128, 184, 12, 84, -168, 20, 9, 5); s.Spire(112, -180, 52, 30, 8); s.RockGate(110, 190, -121, 24, 15);
                        s.Grove(Plant.Fir, Area.Blob(60, 290, 100, 320, 130, 300, 120, 262, 80, 254, 56, 266), 13, 8, 15); s.Grove(Plant.Fir, Area.Blob(-230, 200, -170, 230, -150, 150, -180, 70, -236, 90), 15, 9, 17);
                        s.Grove(Plant.Fir, Area.Blob(-160, 40, -110, 70, -96, 20, -130, -10, -170, 0), 14, 8, 15); s.Grove(Plant.Fir, Area.Blob(40, -190, 80, -196, 90, -240, 50, -260, 20, -230), 13, 8, 15); s.Grove(Plant.Fir, Area.Blob(120, 90, 200, 120, 230, 60, 190, 0, 130, 10), 16, 9, 17);
                        s.Grove(Plant.Fir, Area.Blob(-176, -140, -150, -110, -136, -160, -160, -200), 12, 7, 13); s.Rock(44, 60, 7, 5, 20); s.Rock(-30, -120, 6, 5, 70); s.Rock(150, -20, 6, 4, 10);
                        s.Flags(30, -400, -70, -430, 16, 9); s.Flags(-180, -40, -130, -20, 14, 9);
                    });
                }
            };
        }
    }
}
