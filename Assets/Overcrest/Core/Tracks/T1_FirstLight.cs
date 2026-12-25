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
                    var r = b.Road("a", new V3(0, 74, 0), 0);
                    // Solid ground next to the road on the inside of every bend, a rail on the outside: a mistake costs time, not the run.
                    EdgeDef rail = EdgeDef.Rail, grass = EdgeDef.Verge(Surf.Grass, 3.4), sand = EdgeDef.Shoulder(Surf.Dirt, 3.0);
                    // Launch. The pad sits left of centre, where the first bend wants the car anyway.
                    r.Speed(230).Width(17).Now().Body(BodyKind.Ground).Edges(rail).Straight(24).Start().Straight(78).Boost(-22, -3.2);
                    // Headland: flat out if the car is placed early; bank and slope pull it towards the apex.
                    r.Mark("headland").Edges(rail, grass).Turn(70, 112, 12, -4.5);
                    // Tightening left: the first real question. Late apex and full throttle, or lift and lose the drop.
                    r.Mark("tightening").Speed(270).Edges(grass, rail).Compound(17, -6, 34, -46, 135, -62, 80).Edges(rail).Straight(24).CP();
                    // The drop feeds the hairpin with more speed than it can take.
                    r.Mark("drop").Body(BodyKind.Slab).Slope(-13, 260).Straight(30).Width(21).Slope(1, 190);
                    // Bay hairpin, climbing as it turns: brake deep, throw it sideways, be back on the power at the exit.
                    r.Mark("hairpin").Speed(150).Turn(-222, 29, 14, 8, 0, 0.16).Width(17);
                    // Climb: the pad waits on the outside, so a tidy exit is worth more than a tight one.
                    r.Mark("climb").Speed(200).Slope(13, 170).Boost(2, 3.2, 7).Straight(8).Slope(4, 190).CP().Launch(230);
                    // Leap across the road just driven.
                    r.Mark("leap").Jump(240, 172, 0.76, 2.5, 0.45, -12).Straight(74).Slope(-1, 240);
                    // Terraces: three bends that only link up at full throttle if the first apex is given away.
                    r.Mark("terraces").Speed(290).Body(BodyKind.Ground).Edges(rail, grass).Turn(38, 130, 9, 0).Edges(grass, rail).Turn(-74, 105, 14, 1.5).Edges(rail, grass).Turn(44, 120, 10, -1).Edges(rail).Straight(20).CP();
                    // Point: a long left around the rock. The dirt cut goes through the middle: shorter, slower, and it has to be set up early.
                    r.Mark("point").Speed(220).Edges(EdgeDef.Curb, rail).Width(17.5, 8.5).Straight(46).Mark("fork").Width(8.5, 8.5).Now().Straight(46);
                    r.Edges(grass, rail).Turn(-172, 58, 15, 2, 0, 0.22).Edges(EdgeDef.Curb, rail).Straight(46).Mark("merge").Edges(grass, rail).Width(17.5, 8.5).Now().Straight(16).Width(8.5, 8.5).Straight(48).CP();
                    // Ridge: a crest hides the way right. Then the bowl, flat out from the high line.
                    r.Mark("ridge").Speed(270).Edges(rail, grass).Slope(5, 300).Turn(58, 120, 12, -1);
                    r.Mark("bowl").Width(20).Edges(grass, rail).Turn(-104, 92, 28, -2, 0, 0.3).Edges(rail).Width(16).Straight(16).Boost(-4, -3);
                    // Run to the beach.
                    r.Mark("beach").Speed(320).Slope(-5, 420).Straight(20).Edges(rail, grass).Turn(20, 280, 6).Edges(rail).Slope(0, 420).Mark("finish").Straight(20).Finish().Straight(140);

                    var cut = b.Road("cut", r.Attach(r.MarkS("fork"), -13));
                    cut.Speed(110).Width(9).Now().Body(BodyKind.Ground).Edges(EdgeDef.Curb).Surface(Surf.Dirt).Turn(-82, 31, 9, 2, 0, 0.3).Straight(4);
                    cut.To(r.Attach(r.MarkS("merge"), -13), 0.9, -6).Fence(14, 100, sand, EdgeDef.Wall(0.9));
                    b.Fork(r, r.MarkS("fork"), -1, cut, Surf.Asphalt); b.Merge(r, r.MarkS("merge"), -1, cut, Surf.Asphalt);
                    b.Route("main", (r, 24, -1));
                    b.Route("dirt cut", (r, 24, r.MarkS("fork")), (cut, 0, -1), (r, r.MarkS("merge"), -1));
                }
            };
        }
    }
}
