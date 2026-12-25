namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// Flat out. The brakes are for the very brave and the very late. Long bends reward a held, shallow slide with extra
        /// thrust, so the fastest line is not the one that looks tidy.
        /// </summary>
        private static TrackInfo Skyhook()
        {
            return new TrackInfo
            {
                Id = "skyhook", Name = "Skyhook", Tagline = "Never lift", Difficulty = 4, Theme = 4, Seed = 53,
                Surfaces = new[] { "Asphalt", "Mag-steel" },
                Design = b =>
                {
                    var r = b.Road("a", new V3(0, 236, 0), 0);
                    // Rails wherever the speed decides, open edges only at the needle, where the line does.
                    EdgeDef rail = EdgeDef.Rail, kerb = EdgeDef.Curb;
                    // Tower drop.
                    r.Speed(300).Width(18).Now().Edges(rail).Straight(24).Start().Straight(16).Slope(-24, 120).Straight(56).Super(-20, 0).Slope(0, 300);
                    // Slipdrive lesson: wide, long, and just too tight to grip at full speed. Hold a shallow slide and it pays.
                    r.Mark("sweeper").Speed(400).Width(23).Turn(-138, 212, 13, 0, 0, 0.2).CP();
                    // Double loop. Straight in, straight out.
                    r.Mark("loops").Width(15).Straight(60).Loop(19, 42, 19).Straight(24).Loop(19, 42, 19).Width(18).Straight(50).Boost(-20, 0).CP();
                    // Magnetic wall.
                    r.Mark("mag wall").Speed(560).Surface(Surf.Mag).Turn(152, 150, 72, 2, 0, 0.28, 0.4, 0.4).Surface(Surf.Asphalt).Width(20).Straight(30).CP().Launch(400);
                    // The gorge.
                    r.Mark("gorge").Speed(460).Super(0, 0, 15).Straight(44).Slope(4, 560).Straight(12).Jump(490, 330, 0.95, 2.5, 0.45, -3).Straight(150).Slope(-19, 900).Straight(40).Slope(0, 640).CP();
                    // Needle: two bends that are flat only for a car placed to the metre.
                    r.Mark("needle").Width(15).Straight(30).Edges(kerb).Turn(-44, 250, 12, 0, 0, 0.25).Turn(66, 232, 13, 0, 0, 0.25).Width(17).Straight(26).Edges(rail);
                    // Ceiling: the road turns over and the car stays on it.
                    r.Mark("ceiling").Speed(420).Surface(Surf.Mag).CP().Launch(330).Pivot(0).Dish(1.2).Straight(30).Bank(-180, 190).Straight(110).Bank(-360, 190).Dish(0).Straight(36).Pivot(1).Surface(Surf.Asphalt).CP();
                    // Last sweeper, tightening. The slide has to grow with it.
                    r.Mark("hook").Speed(420).Width(23).Compound(15, -2, 60, 92, 235, 84, 186).Width(18).Straight(30).Super(-10, 0);
                    r.Mark("run in").Slope(-5, 700).Straight(120).Slope(0, 700).Mark("finish").Straight(16).Finish().Straight(220);
                    b.Route("main", (r, 24, -1));
                }
            };
        }
    }
}
