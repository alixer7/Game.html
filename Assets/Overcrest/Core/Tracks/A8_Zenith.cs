namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// The finale. Three loops, each asking for more: the first only wants to be driven straight, the second has lost half of
        /// its roof, and in the great one the car has to change sides at the highest point, upside down. In between everything
        /// that the other tracks have taught comes back, and speed lost anywhere is missing in the next loop.
        /// </summary>
        private static TrackInfo Zenith()
        {
            return new TrackInfo
            {
                Id = "zenith", Name = "Zenith", Tagline = "Up is a direction too", Difficulty = 5, Theme = 7, Seed = 808, Accent = 0xFFC21F, Accent2 = 0x3F6BFF, Above = 9,
                Surfaces = new[] { "Asphalt", "Dirt", "Ice", "Grass", "Magnet", "Water" },
                Design = b =>
                {
                    EdgeDef low = Low(), glass = EdgeDef.Glass, wall = Wall(); LaneDef tech = new LaneDef(Surf.Asphalt, 1, true), road = new LaneDef(Surf.Asphalt, 1), mag = new LaneDef(Surf.Mag, 1);
                    var r = b.Road("a", new V3(0, 80, 0), 0);
                    // Off the tower: the first loop lives on the drop.
                    r.Speed(260).Width(15).Now().Edges(glass).Straight(24).Start().Straight(20).Boost(0).Slope(-17, 170).Straight(48).Slope(0, 230);
                    r.Mark("first loop").Tip("Drive loops straight and fast").Lanes(tech).Straight(10).Loop(17, 34, -17).CP().Launch(180);
                    // Clay: the way out of the hairpin decides about the ice behind it. A pillar stands where a wide exit would lead.
                    r.Mark("clay").Lanes(road).Speed(170).Width(22).Edges(glass).Straight(60).Surface(Surf.Dirt).Edges(glass, Low(Surf.Dirt)).Straight(12); double cl = r.Length; r.Turn(200, 46, 0, -1.5); b.Pillar(r, cl + 172, -4.5, 0.9, 5, 1); r.CP().Launch(130);
                    // Ice without borders, in two slabs side by side: hardly any steering and no drive. One straight line leads over both of them.
                    r.Mark("ice bridge").Tip("No borders: line up before the ice", 40).Surface(Surf.Asphalt).Speed(220).Width(12).Edges(glass).Straight(12).Boost(0).Straight(46).CP().Launch(200).Body(BodyKind.Thin).Lanes(new LaneDef(Surf.Ice, 1)).Width(9).Edges(EdgeDef.Open).Straight(74).Gap(1, -0.8, 4).Straight(74);
                    // Tyres stay icy: this bend needs the wall.
                    r.Mark("icy bend").Body(BodyKind.Slab).Lanes(road).Speed(230).Width(16).Edges(low, wall).Straight(10).Turn(-182, 62, 0, -1).Fold(glass, glass).CP().Launch(190);
                    // Stairs through a bend, on grass: every step takes the grip away for a moment, so the car has to be turned in before it.
                    r.Mark("stairs").Surface(Surf.Grass).Speed(200).Width(22).Straight(30); for (int i = 0; i < 3; i++) r.Gap(1, -2, 0, 0).Turn(i < 2 ? -37 : -36, 104, 0, -1.2); r.CP().Launch(170);
                    // Second loop: half of its roof is missing.
                    r.Mark("second loop").Tip("Half of the roof is missing: keep right", 70).Body(BodyKind.Deck).Lanes(tech).Speed(280).Width(14).Straight(14).Super(4).Straight(82); { double a = Road.LoopAt(18, 38, 105), e = Road.LoopAt(18, 38, 255); r.Hole(a, e - a, -7, -0.4); } r.Loop(18, 38, -18).CP().Launch(210);
                    r.Mark("barrel").Speed(280).Width(13).Straight(36).Boost(0).Straight(54).Dish(1).Barrel(140, 7.6, 1).Dish(0).Width(16).Straight(36).CP().Launch(210);
                    // Velodrome: pillars low, high, low on a steep bank.
                    r.Mark("velodrome").Pivot(0).Lanes(road).Speed(290).Width(22); double ve = r.Length; r.Turn(-90, 96, 46, -1); b.Pillar(r, ve + 58, -2.2, 0.9, 5, 1); b.Pillar(r, ve + 104, 2.2, 0.9, 5, -1); b.Pillar(r, ve + 150, -2.2, 0.9, 5, 1);
                    // Up to the ceiling. The magnet road holds at any speed, the pillars hang.
                    r.Mark("ceiling").Lanes(tech).Width(16).Straight(24).CP().Launch(220).Super(2).Straight(84).Lanes(mag).Rise(20, 36); double ce = r.Length; r.Boost(8).Straight(160); b.Pillar(r, ce + 46, -2.6, 0.9, 5); b.Pillar(r, ce + 92, 2.6, 0.9, 5); b.Pillar(r, ce + 138, -2.6, 0.9, 5);
                    r.Mark("roll").Bank(0, 110).Pivot(1).Lanes(road).Straight(34).CP().Launch(220);
                    r.Mark("dive").Speed(260).Width(16).Edges(wall, low).Slope(-3.4, 420).Turn(146, 70, 0, -3.2).Slope(0, 260).Fold(glass, glass).CP().Launch(230);
                    // The great loop: up on the right, down on the left. The change happens at the top.
                    r.Mark("great loop").Tip("Up on the right, down on the left", 215).Lanes(tech).Speed(360).Width(15).Super(0).Straight(54).Boost(0).Straight(56); { double p0 = Road.LoopAt(22, 52, 84), p1 = Road.LoopAt(22, 52, 158), q0 = Road.LoopAt(22, 52, 206), q1 = Road.LoopAt(22, 52, 290); r.Hole(p0, p1 - p0, -7.5, -0.6).Hole(q0, q1 - q0, 0.6, 7.5); } r.Loop(22, 52, -22).CP().Launch(240);
                    // Only the wall is dry.
                    r.Mark("last wall").Tip("Only the wall is dry", 146).Body(BodyKind.Slab).Lanes(road).Speed(300).Width(16).Straight(50).Edges(wall, low).Pool(96, 210).Turn(208, 80, 0, 2.7).Fold(glass, glass).CP().Launch(240);
                    // The hardest braking of the track. The dry strip is on the wrong side for the corner behind it.
                    r.Mark("last brake").Speed(230).Width(18).Slope(0, 300).Pool(14, 44, -3.6, 9).Straight(106).Lanes(tech).Width(20).Turn(-190, 42, 0, 0); b.Narrow(r, r.Length + 16, 8, 4, 16, 4); r.Straight(24).CP().Launch(140);
                    r.Mark("last leap").Speed(290).Lanes(road).Width(16).Super(0).Straight(58).Slope(2, 300).Jump(320, 215, 0.6, 1, 0.45, -5).Straight(82).Finish().Straight(16).Slope(0, 300).Straight(60);
                    b.Route("main", (r, 24, -1));
                }
            };
        }
    }
}
