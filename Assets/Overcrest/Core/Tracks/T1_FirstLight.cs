namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// Opening track. Everything can be driven on the first try, nothing can be driven perfectly: the lines get better
        /// for as long as the player keeps looking.
        /// </summary>
        private static TrackInfo FirstLight()
        {
            return new TrackInfo
            {
                Id = "first-light", Name = "First Light", Tagline = "Find the line above the bay", Difficulty = 1, Theme = 0, Seed = 11,
                Surfaces = new[] { "Asphalt", "Dirt" },
                Design = b =>
                {
                    var r = b.Road("a", new V3(0, 62, 0), 0);
                    // Launch. The pad sits left of centre, where the first bend wants the car anyway.
                    r.Width(16).Now().Edges(EdgeDef.Curb).Straight(24).Start().Straight(78).Boost(-22, -3.2);
                    // Headland: flat out if the car is placed early; bank and slope pull it towards the apex.
                    r.Turn(72, 105, 12, -4);
                    // Tightening left: the first real question. Late apex and full throttle, or lift and lose the drop.
                    r.Compound(16, -4, 26, -52, 118, -58, 72).CP();
                    // The drop feeds the hairpin with more speed than it can take.
                    r.Slope(-11, 170).Straight(46).Width(20).Slope(-2, 150);
                    // Bay hairpin: brake deep, throw it sideways, be back on the power before the climb.
                    r.Turn(-214, 27, 12, 3, 0, 0.16).Width(16);
                    // Climb: the pad waits on the outside, so a tidy exit is worth more than a tight one.
                    r.Slope(9, 120).Boost(26, 3.6).Straight(64).CP();
                    // Leap across the road just driven.
                    r.Jump(238, 196, 1.02).Straight(46).Slope(-3, 130);
                    r.Straight(30).Finish().Straight(100);
                    b.Route("main", (r, 24, -1));
                }
            };
        }
    }
}
