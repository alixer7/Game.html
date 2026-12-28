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
                    const double Q = 9; var g = b.Port(); g.PondMat = Mat.Wet; EdgeDef none = EdgeDef.None, open = EdgeDef.Open, low = Low();
                    EdgeDef magnet = EdgeDef.Quarter(11, 78, 8, Surf.Mag).With(EdgeKind.Glass, 1.4), dock = EdgeDef.Quarter(7, 80, 0.6, Surf.Wet).With(EdgeKind.Curb), ramp = Wall(Surf.Asphalt, 4);
                    Sheet Later(double y, Surf s = Surf.Asphalt) => g.Block(Area.Box(0, 0, 1, 1), y, s); var quay = Later(Q, Surf.Wet); var tower = Later(Q).Walls(Mat.Facade); var hall = g.Deck(Area.Box(0, 0, 1, 1), 27, Surf.Asphalt, 1.6).Look(true); var ship = Later(11).Walls(Mat.PanelLight); var boxes = new[] { Later(20), Later(16), Later(12) }; var raft = Later(Q - 1.2).Walls(Mat.PanelDark);

                    // Terminal: dry under its roof, and out onto the wet quay between two corners of the sheds.
                    var r = b.Road("a", new V3(0, Q, -10), 0);
                    r.Speed(180).Width(20).Now().Land(quay).Blend(8).Surface(Surf.Wet).Edges(none).Straight(24).Start().Straight(90);
                    r.Mark("grid").Tip("Dry under the roof, wet outside: turn in earlier").Speed(210).Turn(94, 62).Straight(20).Turn(-86, 72).Straight(22).CP().Wide(24);

                    // The yard: a box stands in the way on the left, the next one on the right.
                    r.Mark("yard").Speed(260).Straight(134).CP().Wide(24).Straight(14);

                    // Crane wall: round a wet dock whose water twice reaches across the road to the foot of the magnetic wall.
                    r.Mark("crane wall").Tip("Stay on the wall: twice the road is under water", 60).Speed(310).Width(15).Straight(10).Boost(-6, 0).Edges(magnet, none).CP().Ahead(172).Launch(270).Hump(88, -2, 62, -6.9, 60).Hump(200, -2, 66, -6.9, 60).Turn(185, 88, 0, 0, 0, 0.2).Edges(none).Straight(14).CP().Wide(20);

                    // Split. The tide stands in the drained dock: dry are only its walls. The boxes above it are dry, straight and full of gaps.
                    r.Mark("split").Tip("Right: over the boxes. Left: weave past the water to the boosters", 20).Speed(300).Width(16).Straight(20).Mark("fork").Straight(12);
                    r.Mark("dock").Width(15).Boost(74, 4.4, 5.6).Pool(172, 68, -2.6, 7.5).Boost(252, -4.4, 5.6).Dish(0.35).Late(0, 34).Edges(dock, dock).Turn(-24, 112, 0, -3.8).Turn(64, 108, 0, 0).Turn(-18, 124, 0, 3.87); r.Fence(r.MarkS("dock"), r.MarkS("dock") + 33, null, none); r.Mark("rise").Straight(21).Dish(0).Fold(none, none).Slope(0, 200).Straight(6).Straight(14).CP().Wide(30).Straight(40).Mark("merge");

                    // Quay: a long slide along the water; the bend closes, so the throttle has to wait.
                    r.Mark("quay").Tip("The bend closes: lift before it does").Speed(280).Width(20).Turn(54, 126).Straight(24).CP().Wide(18, 24).Straight(36).Turn(82, 82).Straight(30).CP().Wide(18);

                    // Barges: hatches of plastic. At the right speed the car skips from crest to crest.
                    r.Mark("barges").Tip("At the right speed you skip from crest to crest").Speed(290).Width(16).Straight(12).Mark("pier").Land(raft).Blend(6).Surface(Surf.Polymer);
                    for (int i = 0; i < 3; i++) r.Hill(1.5, 28).Hill(-1.5, 28); r.Mark("pier end").Surface(Surf.Asphalt).Land(quay).Blend(8).Width(28).Straight(16).CP().Wide(20);

                    // Loop, then up through the car park.
                    r.Mark("loop").Tip("Full speed into the loop").Speed(300).Width(14).Edges(EdgeDef.Rail).Super(2, 0).Straight(36).Body(BodyKind.Slab).Straight(14).Loop(13.5, 25, 16).Straight(18).Land(quay).Edges(none).CP().Wide(18).Mark("cranes").Straight(80);
                    r.Mark("car park").Speed(290).Boost(-10, 0).Land(tower).Edges(ramp, low).Turn(200, 88, 5, 6, 0, 0.25).Slope(0, 300).Edges(open).Straight(10).CP().Launch(250).Wide(14);

                    // Roofs: over the road of the first corner, between the skylights of the terminal, and down onto the ship.
                    r.Mark("roof").Tip("Pick your line between the skylights").Straight(20).Jump(285, 215, 0.72, 1, 0.45, -4).Mark("hall").Width(22).Now().Land(hall).Slope(0, 320); double y = r.Sample(r.Length).P.y; hall.Base = (x, z) => y;
                    r.Turn(45, 104).CP().Launch(240).Wide(16).Straight(36).Slope(4, 220).Straight(4).Mark("edge").Jump(300, 175, 1.1, 1.2, 0.45, -8).Mark("stern").Width(26).Now().Land(ship).Slope(0, 420).Straight(70).Mark("finish").Finish().Wide(13).Straight(150); double deck = r.Sample(r.Length).P.y; ship.Base = (x, z) => deck;

                    // The high road: up a ramp and over three rows of boxes.
                    var top = b.Road("top", r.Attach(r.MarkS("fork"), 8)); top.Speed(300).Width(10).Now().Land(boxes[0]).Edges(open).Turn(15, 150).Slope(10, 200).Straight(14).Slope(0, 200).Straight(24).Mark("gap 1").Gap(31, -4).Mark("box 2").Land(boxes[1]).Straight(33).Mark("gap 2").Gap(31, -4).Mark("box 3").Land(boxes[2]).Straight(33).Mark("gap 3").Gap(26, top.Sample(top.Length).P.y > Q ? Q - top.Sample(top.Length).P.y : 0).Mark("down").Land(quay).Edges(none);
                    top.To(r.Attach(r.MarkS("merge"), 6), 0.95);

                    double S(string mark) => r.MarkS(mark); double T(string mark) => top.MarkS(mark); V3 At(string mark) => r.Sample(S(mark)).P;
                    // The quays follow the road: a strip of water between the terminal and the barges, a dock open to the north beside the yard.
                    double south = 0, north = 0, east = 0; for (double s = S("yard"); s < S("barges"); s += 6) { V3 p = r.Sample(s).P; south = Math.Min(south, p.z); north = Math.Max(north, p.z); east = Math.Max(east, p.x); }
                    double wall = 0; for (double s = S("car park"); s < S("roof"); s += 6) wall = Math.Max(wall, r.Sample(s).P.z); V3 pier = At("pier"), far = At("pier end"), rim = At("edge"); double shore = pier.x + 33;
                    quay.Area = Area.Poly(pier.x - 30, south - 21, east + 40, south - 21, east + 40, north + 38, 190, north + 38, 190, 300, 85, 300, 85, wall + 24, far.x - 52, wall + 24, far.x - 52, far.z, shore, far.z, shore, pier.z, pier.x - 30, pier.z);
                    boxes[0].Area = Area.Along(top, 6, T("gap 1"), 0.6, 0.6); boxes[1].Area = Area.Along(top, T("box 2"), T("gap 2"), 0.6, 0.6); boxes[2].Area = Area.Along(top, T("box 3"), T("gap 3"), 0.6, 0.6);
                    tower.Area = Area.Along(r, S("car park"), S("hall") - 40, 14, 14); hall.Area = Area.Poly(rim.x - 4, -14, 74, -14, 74, At("hall").z + 6, rim.x - 4, At("hall").z + 6); ship.Area = Area.Along(r, S("stern") + 0.5, r.Length, 14.5, 14.5);
                    // two skylights on the terminal's roof stand in the way; planners of lines have to know them (see By(r, "hall", …) below)
                    b.Obstacles.Add(new Obstacle { Road = r, S0 = S("hall") + 28, X0 = -7.5, S1 = S("hall") + 40, X1 = -7.5, R = 3.2 }); b.Obstacles.Add(new Obstacle { Road = r, S0 = S("hall") + 99, X0 = -2.4, S1 = S("hall") + 105, X1 = -2.4, R = 3.2 });
                    // dry ground under the roof
                    g.Paint(hall.Area, Surf.Asphalt, on: quay); { double e = S("grid"); while (r.Sample(e).P.z < At("hall").z + 6 && e < S("yard")) e += 1; r.Zones.Add(new Zone { S0 = 0, S1 = e, X0 = -10, X1 = 10, Surface = Surf.Asphalt }); }
                    // the wet dock inside the crane wall, and the two slips that cross the road
                    {
                        double w = S("crane wall"); var edge = new System.Collections.Generic.List<double>(); for (double s = w + 46; s <= S("split") - 44; s += 13) { V3 p = r.Sample(s).Point(7.5 + 4, 0); edge.Add(p.x); edge.Add(p.z); } var wet = Area.Blob(edge.ToArray()).Less(Area.Round(303, 446, 46, 48, 5));
                        g.Pond(wet, Q - 0.6, 1.8, 1, 0.6, 0.5, quay);
                        foreach (var q in new[] { (98.0 + 12, 38.0), (210.0 + 13, 40.0) }) { double p0 = w + q.Item1; r.Zones.Add(new Zone { S0 = p0, S1 = p0 + q.Item2, X0 = -7.5, X1 = 40, Surface = Surf.Deep }); g.Ponds.Add(new Pond { Area = Area.Along(r, p0 - 2, p0 + q.Item2 + 2, 0, 7), Level = Q - 0.6, Depth = 1.8, On = quay }); }
                    }
                    // what the tide left in the dock lies on the inside of the bend: short and wet, or round the wall and dry
                    { double p0 = S("dock") + 172, ebb = 1e9; for (double d = 0; d <= 68; d += 4) ebb = Math.Min(ebb, r.Sample(p0 + d).P.y); g.Ponds.Add(new Pond { Area = Area.Lane(r, p0, p0 + 68, 4.5 / 15, 1), Level = ebb + 0.04, Depth = 0.3, On = quay }); }
                    // three barges, tied together by the hatches; who leaves the plastic drives on over their decks
                    { var n = r.Sample(S("pier")); double length = S("pier end") - S("pier"); raft.Area = Area.Along(r, S("pier"), S("pier end"), 9, 9); for (int i = 0; i < 3; i++) { var m = r.Sample(S("pier") + 28 + i * 56); raft.Area = raft.Area.Plus(Area.Box(m.P.x, m.P.z, 46, 48, -9)); } raft.Base = (x, z) => { double t = (x - n.P.x) * n.T.x + (z - n.P.z) * n.T.z; return Q - 1.2 * DM.Smooth(t / 24) * DM.Smooth((length - t) / 24); }; }

                    g.With(s =>
                    {
                        // terminal
                        double n1 = At("hall").z + 6; for (double x = -46; x < 75; x += 23) for (double z = 0; z < n1 - 3; z += 28) if (Free(r, x, z, 17)) s.Column(x, z, y - 1.6); s.Ceiling(-34, 14, 56, n1 - 16, y - 2.1, 5, (int)((n1 - 30) / 24) + 1, 5, 30); double w0 = rim.x - 4.2, n0 = At("hall").z + 6.2; s.Neon(0.3, false, w0, y - 0.8, -14.2, w0, y - 0.8, n0, 74.2, y - 0.8, n0, 74.2, y - 0.8, -14.2, w0, y - 0.8, -14.2); s.Tribune(20, 14, 270, 40, 7, false); s.Tribune(-20, 14, 90, 40, 7, false);
                        // sheds in the first two corners, boxes in the yard
                        s.Depot(112, 252, 0, 22, 26, 12, 1); s.By(r, "yard", 40, -8.6, (x, z, yaw) => s.Boxes(x, z, yaw + 90, 2, 1, 2)); s.By(r, "yard", 94, 8.6, (x, z, yaw) => s.Boxes(x, z, yaw + 90, 2, 1, 2, 1));
                        s.PortCrane(160, 276, 0, 48); s.Vessel(137, 520, 180, 120, 17, 9, 0, 0x7A2A34, false, 5);
                        // the great crane on its island in the wet dock, a ship beside it
                        s.PortCrane(303, 446, 90, 66, 12, 14); s.Boxes(286, 446, 0, 2, 3, 3, 2); s.Vessel(339, 404, 0, 22, 9, 14, 0, 0x7A2A34, true, 3);
                        s.Clad(top, 6, T("gap 1"), 5.6, 1); s.Clad(top, T("box 2"), T("gap 2"), 5.6, 2); s.Clad(top, T("box 3"), T("gap 3"), 5.6, 3);
                        s.Boxes(120, 60, 0, 8, 4, 4, 6); s.Boxes(170, 90, 0, 8, 5, 5, 7); s.Depot(150, -20, 90, 16, 30, 11, 3); s.Boxes(60, -48, 90, 5, 4, 3, 8);
                        // paint on the quays: places for boxes, rails for the cranes, a border that nobody should cross
                        s.Bays(146, 75, 0, 22, 5); s.Bays(60, -48, 90, 8, 4); s.Bays(148, 470, 0, 9, 4); s.Bays(303, 446, 0, 11, 3); s.Hatch(228, 214, 8, 9, 60); s.Hatch(168, 200, 8, 9, 60); s.Stripe(0.4, 0xE2A81E, pier.x - 26, pier.z - 4, pier.x - 26, south - 17, east + 36, south - 17, east + 36, north + 34, 194, north + 34);
                        foreach (int side in new[] { -14, 14 }) { V3 p0 = r.Sample(S("cranes") - 16).Point(side, 0), p1 = r.Sample(S("cranes") + 84).Point(side, 0); s.Stripe(0.5, 0x2A2E34, p0.x, p0.z, p1.x, p1.z); foreach (double w in new[] { -0.9, 0.9 }) { V3 e0 = r.Sample(S("cranes") - 16).Point(side + w, 0), e1 = r.Sample(S("cranes") + 84).Point(side + w, 0); s.Stripe(0.18, 0xE2A81E, e0.x, e0.z, e1.x, e1.z); } }
                        s.Vessel(-10, south - 41, 90, 150, 16, 8, 0, 0x24506B, true, 9);
                        // two cranes over the road, one after the other, and the light of the port inside the car park
                        foreach (double d in new[] { 16.0, 62 }) s.By(r, "cranes", d, 0, (x, z, yaw) => s.PortCrane(x, z, yaw - 90, 46, 9, 14)); s.Lighthouse(-25, 392, 62);
                        s.Vessel(r.Sample(S("stern") + 1).P.x, r.Sample(S("stern") + 1).P.z, -124, r.Length - S("stern") + 15, 28, deck, 14, from: 105);
                        // glass roofs on the terminal: two stand in the way, the others shine beside it
                        s.Above(y, () =>
                        {
                            s.By(r, "hall", 34, -7.5, (x, z, yaw) => s.Skylight(x, z, 6, 15, 2.8, yaw)); s.By(r, "hall", 102, -2.4, (x, z, yaw) => s.Skylight(x, z, 6, 9, 2.8, yaw));
                            for (double x = -84; x < 70; x += 28) for (double z = 14; z < 200; z += 34) if (hall.Area.Depth(x, z) > 12 && !r.Plan.Nearest(x, z, S("hall") - 30, S("edge") + 30, 21, out _)) s.Skylight(x, z, 9, 18, 3.2);
                        });
                        // a line of light along the edges of the quays
                        double b0 = pier.x - 30, b1 = south - 21, b2 = east + 40, b3 = north + 38, b4 = wall + 24, b5 = far.x - 52, b6 = Q + 0.1; s.Neon(0.14, true, b0, b6, pier.z, b0, b6, b1, b2, b6, b1, b2, b6, b3, 190, b6, b3, 190, b6, 300, 85, b6, 300, 85, b6, b4, b5, b6, b4, b5, b6, far.z, far.x - 26, b6, far.z); s.Neon(0.14, true, far.x + 26, b6, far.z, shore, b6, far.z, shore, b6, pier.z, pier.x + 26, b6, pier.z);
                        s.Floods(r, 120, S("dock"), 62); s.Floods(r, S("dock") + 30, S("rise"), 58, 6, 14, 7, 46); s.Floods(r, S("rise"), S("barges"), 62); s.Floods(r, S("loop") + 60, S("car park"), 60); s.Floods(r, S("car park") + 40, S("roof") - 30, 74, 4, 12, 4, 44);
                    });
                    bool Free(Road road, double x, double z, double far) => !road.Plan.Nearest(x, z, 24, S("yard"), far, out _);
                    b.Route("low road", (r, 24, -1)); b.Route("high road", (r, 24, S("fork")), (top, 0, -1), (r, S("merge"), -1));
                }
            };
        }
    }
}
