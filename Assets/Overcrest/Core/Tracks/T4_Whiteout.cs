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
                    EdgeDef bank = EdgeDef.Shoulder(Surf.Snow, 2.8), rail = EdgeDef.Rail;
                    var r = b.Road("a", new V3(0, 230, 0), 0);
                    // Summit gate and the cornice: three linked slides. The middle one decides both others.
                    r.Speed(230).Width(17).Now().Surface(Surf.Snow).Edges(rail).Body(BodyKind.Ground).Straight(24).Start().Slope(-4, 200).Straight(40).Edges(rail, bank).Turn(50, 120, 14, -4).Straight(8).Edges(bank, rail).Straight(8);
                    r.Mark("cornice").Speed(200).Turn(-118, 82, 21, -5).Straight(4).Edges(rail, bank).Straight(4).Turn(98, 70, 21, -4).CP();
                    // Blind crest: asphalt grip returns for exactly one corner, and it starts before it can be seen.
                    r.Mark("crest").Speed(210).Surface(Surf.Asphalt).Edges(rail).Body(BodyKind.Slab).Slope(5, 150).Straight(10).Slope(-6, 130).Turn(-84, 62, 13, -8, 0, 0.2);
                    // Bob run. Enter high, stay patient, leave high.
                    r.Mark("bob run").Speed(230).Surface(Surf.Ice).Edges(EdgeDef.Wall(0.9)).Width(16).Dish(4.6).Straight(34).CP();
                    r.Turn(80, 70, 0, -8, 0, 0.3).Turn(-156, 60, 0, -7, 0, 0.3).Dish(0).Straight(52);
                    // Out of the pipe onto a snow berm: the tyres bite again exactly where the jump has to be lined up.
                    r.Mark("berm").Speed(230).Surface(Surf.Snow).Edges(rail, bank).Width(19).Turn(112, 88, 24, -3, 0, 0.26).Edges(rail).Straight(34).CP().Launch(215);
                    // Crevasse: long drop, snow landing.
                    r.Mark("crevasse").Straight(16).Slope(3, 170).Jump(238, 165, 0.86, 2.5, 0.45, -11).Straight(58).Width(17).Slope(-0.5, 220).Straight(20);
                    // Frozen lake: the inside is ice, the outside is snow. Short and early, or long and in control.
                    r.Mark("lake").Speed(190).CP().Straight(30).Width(24).Lanes(new LaneDef(Surf.Ice, 0.42), new LaneDef(Surf.Snow, 0.58)).Straight(40).Edges(bank, rail).Turn(-164, 64, 13, 0, 0, 0.24).Edges(rail).Straight(20).Surface(Surf.Snow).Width(17).Straight(30).CP();
                    // Gallery: asphalt and ice in turns. Steer on one, wait on the other.
                    r.Mark("gallery").Speed(260).Surface(Surf.Asphalt).Edges(EdgeDef.Curb).Slope(-4, 240).Tunnel(8.5).Turn(38, 118, 10, -4).Surface(Surf.Ice).Straight(24).Surface(Surf.Asphalt).Turn(-62, 96, 13, -4).Surface(Surf.Ice).Straight(24).Surface(Surf.Asphalt).Turn(44, 104, 11, -4).Tunnel(0).CP();
                    // Last drop.
                    r.Mark("last drop").Speed(320).Surface(Surf.Snow).Edges(rail).Body(BodyKind.Ground).Slope(-17, 330).Super(-6, 0).Straight(70).Slope(2, 330).Surface(Surf.Asphalt).Mark("finish").Straight(16).Finish().Straight(150);
                    b.Route("main", (r, 24, -1));
                }
            };
        }
    }
}
