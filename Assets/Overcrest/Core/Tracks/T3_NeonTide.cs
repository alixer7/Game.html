using System;

namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// A port at spring tide. The start lies under the roof of the terminal, and the end of the lap runs over that same roof. In
        /// between: the magnetic wall round the great crane, a drained dock or the boxes above it, barges, a loop, and a car park to climb.
        /// </summary>
        private static TrackInfo NeonTide()
        {
            return new TrackInfo
            {
                Id = "neon-tide", Name = "Neon Tide", Tagline = "High road or low road", Difficulty = 3, Theme = 3, Seed = 37, Above = 9,
                Surfaces = new[] { "Wet asphalt", "Mag-steel", "Polymer", "Water" },
                Design = b =>
                {
                    const double Q = 9; var g = b.Port(); EdgeDef none = EdgeDef.None, open = EdgeDef.Open, low = Low();
                    EdgeDef magnet = EdgeDef.Quarter(11, 78, 8, Surf.Mag).With(EdgeKind.Glass, 1.4), dock = EdgeDef.Quarter(7, 80, 0.6, Surf.Wet).With(EdgeKind.Curb), ramp = Wall(Surf.Asphalt, 4);
                    Sheet Later(double y, Surf s = Surf.Asphalt) => g.Block(Area.Box(0, 0, 1, 1), y, s); var quay = Later(Q, Surf.Wet); var tower = Later(Q).Walls(Mat.Facade); var hall = g.Deck(Area.Box(0, 0, 1, 1), 27, Surf.Asphalt, 1.6).Look(true); var ship = Later(11).Walls(Mat.PanelLight); var boxes = new[] { Later(20), Later(16), Later(12) };

                    // Terminal: from under its roof onto the wet quay, and round two corners of the sheds.
                    var r = b.Road("a", new V3(0, Q, -10), 0);
                    r.Speed(180).Width(20).Now().Land(quay).Blend(8).Surface(Surf.Wet).Edges(none).Straight(24).Start().Straight(90).Boost(-34, 0);
                    r.Mark("grid").Tip("Wet road: turn in earlier than you think").Speed(210).Turn(94, 62).Straight(20).Turn(-86, 72).Straight(22).CP().Wide(24);

                    // The yard: rows of boxes stand in the way, first left, then right.
                    r.Mark("yard").Speed(260).Straight(148);

                    // Crane wall: the floor is too slippery for the speed one brings. The magnetic wall holds everything.
                    r.Mark("crane wall").Tip("Stay on the wall: the floor is too slippery", 60).Speed(310).Width(15).Straight(10).Boost(-6, 0).Edges(magnet, none).Turn(185, 88, 0, 0, 0, 0.2).Edges(none).Straight(14).CP().Wide(20);

                    // Split. The tide stands in the drained dock: dry are only its walls. The boxes above it are dry, straight and full of gaps.
                    r.Mark("split").Tip("Right: over the boxes. Left: through the dock", 20).Speed(300).Width(16).Straight(20).Mark("fork").Straight(12);
                    r.Mark("dock").Width(15).Dish(0.35).Edges(dock, dock).Turn(-24, 112, 0, -4.5).Turn(64, 108, 0, 0).Turn(-18, 124, 0, 4.5); r.Mark("rise").Straight(21).Dish(0).Fold(none, none).Slope(0, 200).Straight(6).Straight(14).CP().Wide(30).Straight(40).Mark("merge");

                    // Quay: a long slide along the water; the bend closes, so the throttle has to wait.
                    r.Mark("quay").Tip("The bend closes: lift before it does").Speed(280).Width(20).Turn(54, 126).Straight(60).Turn(82, 82).Straight(14).CP().Wide(20);

                    // Barges: hatches of plastic. At the right speed the car skips from crest to crest.
                    r.Mark("barges").Tip("At the right speed you skip from crest to crest").Speed(290).Width(16).Straight(12).Mark("pier").Body(BodyKind.Slab).Edges(open).Surface(Surf.Polymer);
                    for (int i = 0; i < 3; i++) r.Hill(1.5, 28).Hill(-1.5, 28); r.Mark("pier end").Surface(Surf.Asphalt).Land(quay).Edges(none).Straight(16).CP().Wide(20);

                    // Loop, then up through the car park.
                    r.Mark("loop").Tip("Full speed into the loop").Speed(300).Width(14).Super(2, 0).Straight(36).Body(BodyKind.Slab).Edges(EdgeDef.Rail).Straight(14).Loop(13.5, 25, 16).Straight(18).Land(quay).Edges(none).Mark("cranes").Straight(80);
                    r.Mark("car park").Speed(290).Boost(-10, 0).Land(tower).Edges(ramp, low).Turn(200, 88, 5, 6, 0, 0.25).Slope(0, 300).Edges(open).Straight(10).CP().Wide(14);

                    // Roofs: over the road of the first corner, between the skylights of the terminal, and down onto the ship.
                    r.Mark("roof").Tip("Pick your line between the skylights").Straight(20).Jump(285, 215, 0.72, 1, 0.45, -4).Mark("hall").Width(22).Now().Land(hall).Slope(0, 320); double y = r.Sample(r.Length).P.y; hall.Base = (x, z) => y;
                    r.Turn(45, 104).CP().Wide(16).Slope(4, 220).Straight(4).Mark("edge").Jump(300, 230, 1.1, 1.2, 0.45, -8).Mark("stern").Width(20).Now().Land(ship).Slope(0, 420).Straight(70).Mark("finish").Finish().Wide(15).Straight(150); double deck = r.Sample(r.Length).P.y; ship.Base = (x, z) => deck;

                    // The high road: up a ramp and over three rows of boxes.
                    var top = b.Road("top", r.Attach(r.MarkS("fork"), 8)); top.Speed(300).Width(10).Now().Land(boxes[0]).Edges(open).Turn(15, 150).Slope(10, 200).Straight(14).Slope(0, 200).Straight(20).Mark("gap 1").Gap(38, -4).Mark("box 2").Land(boxes[1]).Straight(26).Mark("gap 2").Gap(38, -4).Mark("box 3").Land(boxes[2]).Straight(26).Mark("gap 3").Gap(30, top.Sample(top.Length).P.y > Q ? Q - top.Sample(top.Length).P.y : 0).Mark("down").Land(quay).Edges(none);
                    top.To(r.Attach(r.MarkS("merge"), 6), 0.95);

                    double S(string mark) => r.MarkS(mark); double T(string mark) => top.MarkS(mark); V3 At(string mark) => r.Sample(S(mark)).P;
                    // The quays follow the road: a strip of water between the terminal and the barges, a dock open to the north beside the yard.
                    double south = 0, north = 0, east = 0; for (double s = S("yard"); s < S("barges"); s += 6) { V3 p = r.Sample(s).P; south = Math.Min(south, p.z); north = Math.Max(north, p.z); east = Math.Max(east, p.x); }
                    double wall = 0; for (double s = S("car park"); s < S("roof"); s += 6) wall = Math.Max(wall, r.Sample(s).P.z); V3 pier = At("pier"), far = At("pier end"), rim = At("edge"); double shore = pier.x + 33;
                    quay.Area = Area.Poly(pier.x - 12, south - 21, east + 40, south - 21, east + 40, north + 38, 190, north + 38, 190, 300, 85, 300, 85, wall + 24, far.x - 52, wall + 24, far.x - 52, far.z, shore, far.z, shore, pier.z, pier.x - 12, pier.z);
                    boxes[0].Area = Area.Along(top, 6, T("gap 1"), 0.6, 0.6); boxes[1].Area = Area.Along(top, T("box 2"), T("gap 2"), 0.6, 0.6); boxes[2].Area = Area.Along(top, T("box 3"), T("gap 3"), 0.6, 0.6);
                    tower.Area = Area.Along(r, S("car park"), S("hall") - 40, 14, 14); hall.Area = Area.Poly(rim.x - 4, -14, 74, -14, 74, At("hall").z + 6, rim.x - 4, At("hall").z + 6); ship.Area = Area.Along(r, S("stern"), r.Length, 11, 11);
                    // the tide in the dock: a strip of water along its lowest line
                    foreach (var q in new[] { (38.0, 58.0), (128.0, 96.0) }) { double p0 = S("dock") + q.Item1; r.Zones.Add(new Zone { S0 = p0, S1 = p0 + q.Item2, X0 = -3.8, X1 = 3.8, Surface = Surf.Water }); double level = 1e9; for (double d = 0; d <= q.Item2; d += 4) level = Math.Min(level, r.Sample(p0 + d).P.y); g.Ponds.Add(new Pond { Area = Area.Lane(r, p0, p0 + q.Item2, 0, 1), Level = level + 0.12, Depth = 0.3, On = quay }); }
                    // three barges under the hatches: who leaves the plastic lands on their decks
                    for (int i = 0; i < 3; i++) { var n = r.Sample(S("pier") + 28 + i * 56); bool last = i == 2; g.Block(Area.Box(n.P.x, n.P.z, 46, 47, -9), (x, z) => Q - 1.4 + (last ? 1.4 * DM.Smooth(((x - n.P.x) * n.T.x + (z - n.P.z) * n.T.z + 4) / 27) : 0), Surf.Asphalt).Walls(Mat.PanelDark); }

                    g.With(s =>
                    {
                        // terminal
                        for (double x = -46; x < 75; x += 23) for (double z = 0; z < 200; z += 28) if (Free(r, x, z, 17)) s.Column(x, z, y - 1.6); s.Ceiling(-34, 14, 56, 184, y - 2.1, 5, 7, 5, 30); double w0 = rim.x - 4.2, n0 = At("hall").z + 6.2; s.Neon(0.3, false, w0, y - 0.8, -14.2, w0, y - 0.8, n0, 74.2, y - 0.8, n0, 74.2, y - 0.8, -14.2, w0, y - 0.8, -14.2); s.Tribune(20, 14, 270, 40, 7, false); s.Tribune(-20, 14, 90, 40, 7, false);
                        // sheds in the first two corners, boxes in the yard
                        s.Depot(112, 252, 0, 22, 26, 12, 1); s.By(r, "yard", 44, -9.5, (x, z, yaw) => s.Boxes(x, z, yaw, 5, 1, 3)); s.By(r, "yard", 104, 9.5, (x, z, yaw) => s.Boxes(x, z, yaw, 5, 1, 3, 1));
                        s.PortCrane(160, 276, 0, 48); s.Vessel(137, 520, 180, 120, 17, 9, 0, 0x7A2A34, false, 5);
                        // the great crane and the boxes round its feet
                        s.PortCrane(303, 452, 90, 66, 12, 14); s.Boxes(268, 452, 0, 4, 3, 4, 2); s.Boxes(340, 452, 0, 4, 3, 3, 3); s.Boxes(303, 500, 90, 4, 3, 4, 4); s.Boxes(303, 404, 90, 4, 3, 3, 5);
                        s.Clad(top, 6, T("gap 1"), 5.6, 1); s.Clad(top, T("box 2"), T("gap 2"), 5.6, 2); s.Clad(top, T("box 3"), T("gap 3"), 5.6, 3);
                        s.Boxes(120, 60, 0, 8, 4, 4, 6); s.Boxes(170, 90, 0, 8, 5, 5, 7); s.Depot(150, -20, 90, 16, 30, 11, 3); s.Boxes(60, -48, 90, 5, 4, 3, 8);
                        // two cranes over the road, one after the other, and the light of the port inside the car park
                        foreach (double d in new[] { 16.0, 62 }) s.By(r, "cranes", d, 0, (x, z, yaw) => s.PortCrane(x, z, yaw - 90, 46, 9, 14)); s.Lighthouse(-25, 392, 62);
                        s.Vessel(r.Sample(S("stern")).P.x, r.Sample(S("stern")).P.z, -124, r.Length - S("stern") + 16, 21, deck, 14);
                        // glass roofs on the terminal: two stand in the way, the others shine beside it
                        s.By(r, "hall", 34, -7.5, (x, z, yaw) => s.Skylight(x, z, 6, 15, 2.8, yaw)); s.By(r, "hall", 98, 7.5, (x, z, yaw) => s.Skylight(x, z, 6, 15, 2.8, yaw));
                        foreach (var q in new[] { (50.0, 150.0), (50, 110), (50, 70), (50, 30), (20, 24), (-10, 10), (-56, 130), (-56, 165) }) if (!r.Plan.Nearest(q.Item1, q.Item2, S("hall"), S("edge"), 19, out _)) s.Skylight(q.Item1, q.Item2, 9, 18, 3.2);
                        // a line of light along the edges of the quays
                        double b0 = pier.x - 12, b1 = south - 21, b2 = east + 40, b3 = north + 38, b4 = wall + 24, b5 = far.x - 52, b6 = Q + 0.1; s.Neon(0.14, true, b0, b6, pier.z, b0, b6, b1, b2, b6, b1, b2, b6, b3, 190, b6, b3, 190, b6, 300, 85, b6, 300, 85, b6, b4, b5, b6, b4, b5, b6, far.z, far.x - 26, b6, far.z); s.Neon(0.14, true, far.x + 26, b6, far.z, shore, b6, far.z, shore, b6, pier.z, pier.x + 26, b6, pier.z);
                        s.Floods(r, 120, S("dock"), 62); s.Floods(r, S("dock") + 30, S("rise"), 58, 6, 14, 7, 46); s.Floods(r, S("rise"), S("barges"), 62); s.Floods(r, S("loop") + 60, S("car park"), 60); s.Floods(r, S("car park") + 40, S("roof") - 30, 74, 4, 12, 4, 44);
                    });
                    bool Free(Road road, double x, double z, double far) => !road.Plan.Nearest(x, z, 24, S("yard"), far, out _);
                    b.Route("low road", (r, 24, -1)); b.Route("high road", (r, 24, S("fork")), (top, 0, -1), (r, S("merge"), -1));
                }
            };
        }
    }
}
