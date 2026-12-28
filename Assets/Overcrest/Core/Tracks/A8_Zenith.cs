namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// The finale. Three loops, each asking for more: the first only wants to be driven straight, the second has lost half of
        /// its roof, and in the great one the car has to change sides at the highest point, upside down. The great one stands on a
        /// plateau in the middle, in sight from everywhere; the way leads once round it, then along a ceiling up to it.
        /// </summary>
        private static TrackInfo Zenith()
        {
            return new TrackInfo
            {
                Id = "zenith", Name = "Zenith", Tagline = "Up is a direction too", Difficulty = 5, Theme = 7, Seed = 808, Accent = 0xFFC21F, Accent2 = 0x3F6BFF,
                Surfaces = new[] { "Asphalt", "Dirt", "Ice", "Grass", "Magnet", "Water" },
                Design = b =>
                {
                    var g = b.Settle(493, 339, Vista.Terraces, wave: 3);
                    EdgeDef low = Low(), glass = EdgeDef.Glass, wall = Wall(); LaneDef tech = new LaneDef(Surf.Asphalt, 1, true), road = new LaneDef(Surf.Asphalt, 1), mag = new LaneDef(Surf.Mag, 1), clay = new LaneDef(Surf.Dirt, 1), turf = new LaneDef(Surf.Grass, 1);
                    var r = b.Road("a", new V3(70, 56, -164), 30);
                    // Down the hill: the first loop lives on the drop.
                    r.Speed(260).Body(BodyKind.Slab).Lanes(road).Width(20).Now().Edges(low).Straight(24).Start().Straight(20).Boost(0).Slope(-14, 170).Straight(42).Width(16).Slope(0, 230);
                    r.Mark("first loop").Tip("Drive loops straight and fast").Body(BodyKind.Deck).Lanes(tech).Edges(glass).Straight(10).Loop(17, 34, -17).CP().Wide(24, 18).Ahead(20).Launch(180);
                    // Clay: the way out of the hairpin decides about the ice behind it. A pillar stands where a wide exit would lead.
                    r.Mark("clay").Body(BodyKind.Slab).Edges(low).Lanes(road).Speed(180).Width(28).Straight(44).Lanes(clay).Straight(12); double cl = r.Length; r.Turn(184, 56, 5, -2); b.Pillar(r, cl + 182, -6, 0.9, 5, 1); r.CP().Wide(26).Launch(140);
                    // Ice without borders, in two slabs side by side: hardly any steering and no drive. One straight line leads over both of them.
                    r.Mark("ice bridge").Tip("No borders: line up before the ice", 40).Lanes(road).Speed(220).Width(20).Straight(12).Boost(0).Straight(46).CP().Wide(26).Launch(200).Body(BodyKind.Thin).Lanes(new LaneDef(Surf.Ice, 1)).Width(10).Edges(EdgeDef.Open).Straight(74).Gap(1, -0.8, 4).Straight(74);
                    // Tyres stay icy: this bend needs the wall.
                    r.Mark("icy bend").Body(BodyKind.Slab).Lanes(road).Speed(230).Width(22).Edges(low, Wall(Surf.Asphalt, 6).With(EdgeKind.Glass)).Straight(14).Turn(-184, 64, 8, 2).Fold(low, low).CP().Wide(26).Launch(190);
                    // Second loop: half of its roof is missing.
                    r.Mark("second loop").Tip("Half of the roof is missing: keep right", 70).Body(BodyKind.Deck).Lanes(tech).Edges(glass).Speed(280).Width(15).Straight(14).Super(4).Straight(82); { double a = Road.LoopAt(18, 38, 105), e = Road.LoopAt(18, 38, 255); r.Hole(a, e - a, -7.5, -0.4); } r.Loop(18, 38, -18).CP().Wide(24, 18).Ahead(21).Launch(210);
                    // Terraces through a bend, on grass: every step takes the grip away for a moment, so the car has to be turned in before it.
                    r.Mark("stairs").Body(BodyKind.Deck).Edges(low).Lanes(turf).Speed(260).Width(32).Straight(30); for (int i = 0; i < 3; i++) r.Gap(1, -2.2, 0, 0).Turn(-29, 124, 0, -1.2); r.CP().Launch(190).Wide(20, 42);
                    // Velodrome: pillars low, high, low on a steep bank.
                    r.Mark("velodrome").Body(BodyKind.Slab).Lanes(road).Speed(290).Width(26); double ve = r.Length; r.Turn(-96, 100, 35, -1); b.Pillar(r, ve + 66, -3.2, 0.9, 5, 1); b.Pillar(r, ve + 114, 3.2, 0.9, 5, -1); b.Pillar(r, ve + 162, -3.2, 0.9, 5, 1);
                    r.Mark("barrel").Body(BodyKind.Deck).Lanes(tech).Edges(glass).Width(14).Straight(30).Boost(0).Straight(50).Dish(1).Barrel(140, 7.6, 1).Dish(0).Width(17).Straight(36).CP().Wide(26).Launch(210);
                    // Up to the ceiling. The magnet road holds at any speed, the pillars hang, and the plateau comes up to meet the car.
                    r.Mark("ceiling").Straight(50).Super(2).Straight(84).Lanes(mag).Rise(20, 36); double ce = r.Length; r.Straight(96); b.Pillar(r, ce + 36, -2.8, 0.9, 5); b.Pillar(r, ce + 78, 2.8, 0.9, 5);
                    r.Mark("roll").Width(14).Pivot(0).Bank(0, 160).Pivot(1).Body(BodyKind.Slab).Lanes(road).Width(22).Straight(24).CP().Launch(220);
                    r.Mark("dive").Speed(280).Edges(low, wall.With(EdgeKind.Glass)).Slope(-3, 420).Turn(-100, 78, 0, -3).Slope(0, 260).Straight(12).Speed(390).Fold(low, low).CP().Wide(26).Launch(260);
                    // The great loop: up on the right, down on the left. The change happens at the top.
                    r.Mark("great loop").Tip("Up on the right, down on the left", 215).Body(BodyKind.Deck).Lanes(tech).Edges(glass).Speed(320).Width(16).Straight(30).Boost(0).Straight(24); { double p0 = Road.LoopAt(28, 54, 84), p1 = Road.LoopAt(28, 54, 124), q0 = Road.LoopAt(28, 54, 246), q1 = Road.LoopAt(28, 54, 292); r.Hole(p0, p1 - p0, -8, -0.9).Hole(q0, q1 - q0, 0.9, 8); } r.Loop(28, 54, -22).CP().Wide(26, 20).Ahead(31).Launch(240);
                    // The floor is flooded. Fast on the wall, or slower on the narrow strip along the inside.
                    r.Mark("last wall").Tip("Dry: the wall and the inner edge", 146).Body(BodyKind.Slab).Lanes(road).Speed(320).Width(20).Edges(low, wall.With(EdgeKind.Glass)).Straight(24).Slope(-2.5, 400).Pool(30, 190, -6.4, 10).Turn(-180, 84, 0, -2.5).Fold(low, low).CP().Wide(26, 18).Launch(240);
                    // The bend tightens behind the water. The dry strip is on the wrong side for it.
                    r.Mark("last brake").Speed(250).Body(BodyKind.Deck).Lanes(tech).Width(26).Slope(0, 300).Pool(10, 44, -13, 5).Straight(84).Compound(0, 0, 30, 44, 100, 106, 66); b.Narrow(r, r.Length + 14, 9, -5, 16, 4); r.Straight(24).CP().Launch(150);
                    r.Mark("last leap").Body(BodyKind.Slab).Speed(290).Lanes(road).Width(22).Super(0).Straight(58).Slope(3, 300).Mark("lip").Jump(320, 215, 0.6, 1, 0.45, -5).Straight(70).Finish().Wide(26).Straight(16).Slope(0, 300).Straight(60);
                    b.Route("main", (r, 24, -1));

                    // a lake below the ice, and one on the plateau that the last bends go round
                    double ice = r.MarkS("ice bridge") + 78, icy = r.MarkS("icy bend"); var shore = new System.Collections.Generic.List<double>();
                    foreach (var (t, x) in new[] { (0.02, 15.0), (0.3, 34.0), (0.66, 40.0), (0.97, 17.0), (0.97, -15.0), (0.7, -38.0), (0.34, -32.0), (0.02, -15.0) }) { V3 p = r.Sample(ice + (icy - ice) * t).Point(x, 0); shore.Add(p.x); shore.Add(p.z); }
                    g.Pond(Area.Blob(shore.ToArray()), r.Sample(icy - 4).P.y - 0.9, 2, 12); g.Pond(Area.Blob(-240, 20, -214, 56, -160, 34, -110, 8, -84, -30, -110, -64, -160, -84, -216, -70, -246, -26), 22.6, 2, 26);
                    b.Venue.Put(Side.Bowl, 30, 76).Put(Side.Stand, 268, 300).Put(Side.Bowl, 306, 340).Put(Side.Pits, 176, 206).Put(Side.Stand, 118, 146); b.Venue.Rest = Side.Bank;
                    g.With(s =>
                    {
                        s.Grove(Plant.Cypress, Area.Blob(226, 60, 262, 96, 272, 60, 240, 16, 216, 20), 13, 9, 14); s.Grove(Plant.Pine, Area.Blob(220, -210, 250, -180, 262, -120, 236, -100, 208, -160), 15, 9, 14); s.Grove(Plant.Pine, Area.Blob(-330, 60, -300, 130, -250, 170, -210, 160, -230, 120, -290, 40), 16, 9, 15);
                        s.Grove(Plant.Cypress, Area.Blob(-60, 90, -20, 130, 30, 90, 10, 20, -30, 10), 14, 9, 14); s.Grove(Plant.Pine, Area.Blob(-420, 40, -390, 100, -380, 20, -400, -60, -430, -20), 15, 9, 14); s.Grove(Plant.Pine, Area.Blob(-160, -250, -90, -220, -80, -280, -150, -300), 15, 9, 14);
                        s.Alley(Plant.Cypress, -300, -190, -200, -166, 18, 12); s.Alley(Plant.Cypress, 35, -193, 91, -97, 18, 12); s.Fountain(-164, -28, 9); s.Rock(-226, -50, 5, 4, 20); s.Rock(-118, -10, 4, 3, 70); s.Flags(-250, 150, -170, 126, 16, 9); s.Flags(290, 200, 200, 262, 16, 9);
                    });
                }
            };
        }
    }
}
