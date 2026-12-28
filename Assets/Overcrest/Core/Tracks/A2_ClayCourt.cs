namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// A field of clay from stand to stand. The ground gives a third less grip than asphalt and is never level: the way to be
        /// fast is to read its shape. Banks of earth turn the car, moguls want an exact line between their tops, rollers want an
        /// exact speed, and a strip of asphalt through the grass wants both. No fence anywhere: whoever runs wide is still on clay.
        /// </summary>
        private static TrackInfo ClayCourt()
        {
            return new TrackInfo
            {
                Id = "clay-court", Name = "Clay Court", Tagline = "Read the ground", Difficulty = 2, Theme = 7, Seed = 202, Accent = 0xFF7A1F, Accent2 = 0x19C3B0,
                Surfaces = new[] { "Dirt", "Asphalt", "Grass" },
                Design = b =>
                {
                    var g = b.Settle(306, 398, Vista.Terraces, wave: 3.5); g.Paint(Area.Round(0, 0, 596, 780, 210), Surf.Dirt);
                    // lawns where nobody drives fast, and a pond in the hollow behind the rollers
                    g.Paint(Area.Blob(20, -110, 62, -60, 58, 60, 30, 130, -10, 110, 8, 0), Surf.Grass); g.Paint(Area.Blob(-262, 60, -190, 150, -210, 260, -150, 330, -262, 260), Surf.Grass); g.Paint(Area.Blob(200, -150, 266, -60, 262, 60, 236, 20, 214, -70), Surf.Grass); g.Paint(Area.Blob(-60, 330, 60, 352, 150, 330, 60, 306, -40, 290), Surf.Grass);
                    // the inside of the pit's bend is a hill: whoever cuts across it drives on a slope that leans the wrong way
                    g.Hill(84, 298, 46, 33, 7.5, 0, 0.22); g.Paint(Area.Blob(40, 296, 50, 318, 72, 331, 96, 330, 118, 317, 132, 296, 120, 274, 84, 264, 50, 274), Surf.Grass);
                    g.Pond(Area.Blob(-176, 226, -128, 236, -112, 276, -150, 300, -190, 268), -3.4, 1.6, 26);
                    EdgeDef low = Low(), bank = Berm(Surf.Dirt), cliff = Wall(Surf.Dirt, 8).With(EdgeKind.Glass);
                    var r = b.Road("a", new V3(98, 30, -346), -60);
                    // Off the hill and onto the clay while the car still gathers speed.
                    r.Speed(210).Width(20).Now().Edges(low).Straight(24).Start().Straight(20).Boost(0).Slope(-10, 180).Straight(22).Surface(Surf.Dirt).Width(24).Slope(-1, 230);
                    // Canyon: three bends between banks. The bank on one side sets the car up for the one on the other.
                    r.Mark("canyon").Tip("On clay, start the slide before the bend").Edges(bank, low).Compound(6, 0, 24, 40, 88, 56, 70).Edges(low, bank).Turn(-62, 74, 6, -1).CP().Wide(26).Launch(150).Edges(cliff, low).Compound(8, -1, 26, 70, 92, 74, 66, 56, 84).CP().Wide(24, 21).Launch(170);
                    // Moguls: over the tops costs speed, between them there is a dead straight line that is free.
                    r.Mark("moguls").Tip("Between the humps runs a smooth straight line", 10).Speed(240).Width(30).Fold(low, low).Edges(low, cliff).Deploy(0, 0.16).Straight(8).Moguls(0, 4, 0.9, 40, 5.2, -99, 15).Deploy(0, 0.42).Straight(106).Deploy(0, 1).Straight(60);
                    // The bank beside the humps grows into the wall of the next bend, so nobody arrives on its wrong side.
                    r.Mark("cliff").Width(24).Compound(8, -1, 26, -60, 70, -72, 60, -54, 80).Fold(low, low).CP().Wide(26, 16).Launch(170);
                    // Strips: grass slows and hardly steers, asphalt does neither. The two bands lie at the insides of an S, so the
                    // car has to be aimed from the end of the first at the start of the second.
                    r.Mark("strips").Tip("Grass is slow: aim for the asphalt").Speed(230).Width(26).Surface(Surf.Grass).Patch(4, 74, 2.2, 7.4, Surf.Asphalt).Patch(136, 104, -7.4, -2.2, Surf.Asphalt).Slope(2, 200).Turn(44, 100, 0, 2).Turn(-62, 92, 0, 1).Slope(5, 200);
                    // Leap: a short runway to gather the car, then over the gap and down onto clay that falls away.
                    r.Mark("leap").Surface(Surf.Asphalt).Width(22).Straight(40).Mark("lip").Surface(Surf.Dirt).Jump(255, 165, 0.8, 2.5, 0.45, -7).Straight(18).Slope(-1, 240).CP().Wide(26).Launch(190);
                    // Pit: open clay without a bank to lean on. Pillars mark the line a held slide leaves on the inside.
                    r.Mark("pit").Speed(210).Width(34).Straight(20); double pit = r.Length; r.Compound(2, -1, 26, -56, 80, -60, 64);
                    foreach (double d in new[] { 48.0, 88, 128 }) b.Pillar(r, pit + d, -2.5, 0.9, 5);
                    // Rollers: they cost least at two hundred. Beside them runs a smooth ledge, three metres wide.
                    r.Mark("rollers").Tip("Rollers: 200 km/h, or the smooth ledge on the right", 16).Width(24).Straight(16).Rollers(0, 6, 0.6, 21, -12, 8.8).Straight(136).Surface(Surf.Asphalt).Width(20).CP().Wide(26).Launch(200);
                    r.Mark("exit").Speed(290).Straight(10).Boost(0, 4).Turn(46, 100, 4, 1).Edges(low, Wall()).Compound(5, 2, 28, -52, 98, -62, 78).Fold(low, low).Straight(30).Finish().Wide(26).Straight(100);
                    b.Route("main", (r, 24, -1));

                    b.Venue.Put(Side.Bowl, 322, 34).Put(Side.Stand, 70, 112).Put(Side.Pits, 150, 196).Put(Side.Bowl, 236, 296); b.Venue.Rest = Side.Bank;
                    // lawn on both sides of the humps: they are no place to be driven round
                    double hump = r.MarkS("moguls"), wall = r.MarkS("cliff"); g.Paint(Area.Beside(r, hump + 4, wall - 1, 1, 0, 46), Surf.Grass); g.Paint(Area.Beside(r, hump + 26, wall - 1, -1, 0, 20), Surf.Grass);
                    g.With(s =>
                    {
                        // the arch over the leap is seen from the start hill and aimed at from the strips
                        var lip = r.Sample(r.MarkS("lip") + 22); double yaw = DM.Atan2(lip.T.x, lip.T.z) * DM.RAD2DEG; s.Arch(lip.P.x, lip.P.z, yaw, 74, 38, 4);
                        s.Grove(Plant.Pine, Area.Blob(-256, 90, -204, 150, -214, 240, -250, 230), 19, 8, 13); s.Grove(Plant.Cypress, Area.Blob(26, -90, 52, -50, 46, 60, 28, 100, 16, 0), 17, 9, 14); s.Grove(Plant.Bush, Area.Blob(216, -120, 256, -60, 250, 30, 226, -30), 14, 2, 3.4); s.Grove(Plant.Pine, Area.Blob(62, 296, 72, 309, 92, 311, 106, 298, 96, 285, 72, 285), 11, 8, 12);
                        s.Rock(-96, -210, 9, 5, 20); s.Rock(-112, -196, 6, 3.4, 70); s.Rock(118, 60, 8, 4.4, 10); s.Rock(110, 76, 5, 3, 44); s.Rock(-228, -160, 10, 6, 30); s.Rock(-214, -176, 6, 3.6, 80);
                        s.Flags(-262, -60, -262, -200, 16); s.Alley(Plant.Cypress, 128, -372, 70, -388, 14, 11);
                    });
                }
            };
        }
    }
}
