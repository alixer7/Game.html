namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// Clay from wall to wall. The ground gives a third less grip than asphalt and is never level: the way to be fast is
        /// to read its shape. Canyon slopes turn the car, moguls want an exact line between their tops, rollers want an exact
        /// speed, and a strip of asphalt through the grass wants both.
        /// </summary>
        private static TrackInfo ClayCourt()
        {
            return new TrackInfo
            {
                Id = "clay-court", Name = "Clay Court", Tagline = "Read the ground", Difficulty = 2, Theme = 7, Seed = 202, Accent = 0xFF7A1F, Accent2 = 0x19C3B0,
                Surfaces = new[] { "Dirt", "Asphalt", "Grass" },
                Design = b =>
                {
                    EdgeDef low = Low(), clay = Low(Surf.Dirt), bank = Berm(Surf.Dirt), cliff = Wall(Surf.Dirt, 8), turf = Low(Surf.Grass);
                    var r = b.Road("a", new V3(0, 38, 0), 0);
                    // Off the tower and onto the clay while the car still gathers speed.
                    r.Speed(210).Width(16).Now().Edges(low).Straight(24).Start().Straight(20).Boost(0).Slope(-11, 170).Straight(24).Surface(Surf.Dirt).Edges(clay).Slope(-1, 210);
                    // Canyon: three bends between slopes. The slope on one side sets the car up for the one on the other.
                    r.Mark("canyon").Tip("On clay, start the slide before the bend").Edges(bank, clay).Turn(96, 60, 0, 0).Edges(clay, bank).Turn(-58, 54, 0, -1).CP().Launch(140).Straight(24).Edges(cliff, clay).Turn(210, 56, 0, -1).CP().Launch(150);
                    // Moguls: over the tops costs speed, between them there is a dead straight line that is free.
                    r.Mark("moguls").Tip("Between the humps runs a smooth straight line", 10).Speed(230).Width(24).Edges(EdgeDef.Glass).Straight(14).Moguls(0, 4, 0.9, 40, 4.6).Straight(170);
                    r.Mark("cliff").Edges(cliff, clay).Turn(186, 52, 0, -3).Fold(turf, turf).CP().Launch(150);
                    // Strips: grass slows and hardly steers, asphalt does neither. The two bands lie at the insides of an S, so the
                    // car has to be aimed from the end of the first at the start of the second.
                    r.Mark("strips").Tip("Grass is slow: aim for the asphalt").Speed(220).Width(20).Surface(Surf.Grass).Patch(4, 68, -5.9, -1.3, Surf.Asphalt).Patch(130, 100, 1.3, 5.9, Surf.Asphalt).Slope(2, 200).Turn(-48, 92, 0, 2).Turn(60, 84, 0, 1).Slope(5, 180);
                    // Leap: a short runway to gather the car, then over the gap and down onto clay that falls away.
                    r.Mark("leap").Surface(Surf.Asphalt).Edges(EdgeDef.Glass).Straight(46).Surface(Surf.Dirt).Jump(250, 165, 0.8, 2.5, 0.45, -9).Edges(clay).Straight(30).CP().Launch(190);
                    // Pit: no slope to lean on. Pillars mark the line a held slide leaves on the inside.
                    r.Mark("pit").Speed(200).Width(23).Straight(20); double pit = r.Length; r.Turn(178, 54, 0, -1);
                    foreach (double d in new[] { 42.0, 84, 126 }) b.Pillar(r, pit + d, 1.5, 0.9, 5);
                    // Rollers: they cost least at two hundred. Beside them runs a smooth ledge, three metres wide.
                    r.Mark("rollers").Tip("Rollers: 200 km/h, or the smooth ledge on the right", 16).Straight(16).Rollers(0, 6, 0.6, 21, -11.5, 8.3).Straight(136).Surface(Surf.Asphalt).Edges(low).CP().Launch(200);
                    r.Mark("exit").Speed(270).Width(14).Straight(20).Boost(0, -4).Straight(14).Edges(Wall(), low).Turn(150, 72, 4, 2).Fold(low, low).Straight(20).Finish().Straight(100);
                    b.Route("main", (r, 24, -1));
                }
            };
        }
    }
}
