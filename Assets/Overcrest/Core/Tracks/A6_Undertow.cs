namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// Water. It runs down through the park from lake to lake, and its arms reach across the road. A fast car that goes straight
        /// skims across it, a slow one sinks in; either way the tyres stay wet for two seconds, and that belongs to the next bend.
        /// Dirt dries them three times as fast.
        /// </summary>
        private static TrackInfo Undertow()
        {
            return new TrackInfo
            {
                Id = "undertow", Name = "Undertow", Tagline = "Straight through or not at all", Difficulty = 3, Theme = 6, Seed = 606, Accent = 0xFF4F43, Accent2 = 0x12C6D6,
                Surfaces = new[] { "Asphalt", "Water", "Dirt" },
                Design = b =>
                {
                    var g = b.Settle(320, 411, Vista.Bay, wave: 3);
                    EdgeDef low = Low(), pipe = EdgeDef.Quarter(7, 88, 3, Surf.Asphalt).Look(true).With(EdgeKind.Curb);
                    LaneDef tech = new LaneDef(Surf.Asphalt, 1, true), road = new LaneDef(Surf.Asphalt, 1), clay = new LaneDef(Surf.Dirt, 1);
                    var r = b.Road("a", new V3(-267, 46, 112), 25);
                    r.Speed(230).Body(BodyKind.Slab).Lanes(road).Width(22).Now().Edges(low).Straight(24).Start().Straight(20).Boost(0).Slope(-9, 190).Straight(16).Slope(0, 260);
                    // An arm of the first lake lies across the way into the first bend. The dry strip lies outside: slower to reach, but the tyres stay dry.
                    r.Mark("splash").Tip("Cross water fast and straight", 10).Body(BodyKind.Deck).Lanes(tech).Width(22).Straight(16).Pool(4, 22, -5, 11).Straight(34).Body(BodyKind.Slab).Lanes(road).Turn(94, 72, 4, -2).CP().Wide(26).Launch(180);
                    // Water in the middle, then a strip of dirt that dries the tyres on the wrong side of the road.
                    r.Mark("dry line").Tip("Wet tyres slide. Dirt dries them quickly", 30).Speed(240).Slope(0, 260).Body(BodyKind.Deck).Lanes(tech).Straight(8).Pool(4, 26, -6, 6).Straight(34).Patch(2, 34, 0.5, 11, Surf.Dirt).Straight(38).Body(BodyKind.Slab).Lanes(road).Width(24).Turn(96, 64, 4, -3).CP().Wide(26).Launch(170);
                    // Three steps down, from lake to lake. Behind each one there is a dry island, never where the last one was.
                    r.Mark("cascade").Body(BodyKind.Deck).Lanes(tech).Width(28).Slope(0, 260).Straight(16).Gap(1, -2.6, 0, 0).Pool(19, 26, -14, 2).Straight(56).Gap(1, -2.6, 0, 0).Pool(19, 26, -2, 14).Straight(56).Gap(1, -2.6, 0, 0).Pool(19, 26, -14, 2).Straight(50).CP().Wide(26).Launch(190);
                    // The engine is off. What the water takes here does not come back, and whoever gets too slow sinks in deeper.
                    r.Mark("undertow").Tip("Engine off: every swerve costs speed", 15).Width(24).Coast(15).Slope(-3, 300).Pool(27, 28, -2.4, 12).Pool(81, 28, -12, 2.4).Pool(135, 28, -2.4, 12).Straight(172).Reset(-10);
                    // Round the pipe: the floor is under water, the wall is dry. Come in on the right.
                    r.Mark("pipe").Tip("The floor is flooded, the wall is dry", 40).Speed(260).Width(12).Edges(pipe, pipe).Straight(26).Pool(44, 200).Turn(-182, 74, 0, -2, 0, 0.32).CP().Wide(26).Launch(210).Fold(low, low);
                    r.Mark("leap").Body(BodyKind.Slab).Lanes(road).Width(20).Slope(5, 240).Boost(4).Straight(20).Mark("lip").Jump(305, 200, 0.55, 1.5, 0.45, -3).Body(BodyKind.Deck).Lanes(tech).Width(24).Pool(28, 34, 0, 12).Straight(70).Body(BodyKind.Slab).Lanes(road).Slope(5, 240).Straight(20).Slope(0, 240);
                    // A pond where the apex should be, and another where the exit should be.
                    r.Mark("pond").Body(BodyKind.Deck).Lanes(tech).Width(30).Straight(10).Pool(92, 70, -0.5, 15).Pool(222, 44, -15, -3).Turn(176, 70, 0, 0).CP().Wide(26).Launch(190);
                    // Dirt dries the tyres, if one keeps out of the two pools at the apexes.
                    r.Mark("last splash").Boost(0).Straight(16).Lanes(clay).Width(22).Slope(-3, 240).Pool(8, 26, 0, 11).Turn(28, 126).Pool(8, 26, -11, 0).Turn(-28, 126).Lanes(tech).Width(20).Slope(0, 240).Pool(18, 22).Straight(56).Finish().Wide(26).Straight(90);
                    b.Route("main", (r, 24, -1));

                    // the lakes whose arms lie across the road, each as high as the road beside it: along its edge from s0 to s1, so many metres wide
                    double S(string mark) => r.MarkS(mark);
                    void Lake(double s0, double s1, int side, double wide)
                    {
                        double y = 1e9; for (double s = s0; s <= s1; s += 4) y = System.Math.Min(y, r.Sample(s).P.y); var p = new System.Collections.Generic.List<double>();
                        foreach (var (t, w) in new[] { (0.0, 0.0), (0.5, -0.02), (1.0, 0.0), (1.12, 0.35), (1.02, 0.78), (0.72, 1.0), (0.38, 0.86), (0.05, 0.94), (-0.14, 0.5) }) { var n = r.Sample(s0 + (s1 - s0) * t); V3 q = n.Point(side * ((side < 0 ? n.WL : n.WR) + 0.9 + wide * w), 0); p.Add(q.x); p.Add(q.z); }
                        g.Pond(Area.Blob(p.ToArray()), y - 0.2, 0.7, 14);
                    }
                    double c = S("cascade") + 17, u = S("undertow"); Lake(S("splash") + 12, S("splash") + 56, 1, 60); Lake(S("dry line") + 4, S("dry line") + 72, -1, 30); Lake(c + 8, c + 52, -1, 48); Lake(c + 65, c + 109, 1, 44); Lake(c + 122, c + 166, -1, 46);
                    Lake(u + 26, u + 56, 1, 26); Lake(u + 80, u + 110, -1, 26); Lake(u + 134, u + 164, 1, 24); Lake(S("pond") + 88, S("pond") + 172, 1, 40);
                    // the lowest lake, inside the pipe and out below the leap
                    double deep = r.Sample(S("leap")).P.y - 1.6; g.Pond(Area.Blob(-176, -226, -160, -258, -128, -262, -104, -232, -66, -188, -10, -160, 40, -150, 72, -118, 58, -86, 22, -92, -12, -118, -64, -120, -110, -140, -152, -178), deep, 1.6, 18);
                    b.Venue.Put(Side.Bowl, 196, 236).Put(Side.Stand, 272, 312).Put(Side.Bowl, 54, 96).Put(Side.Open, 112, 176); b.Venue.Rest = Side.Bank;
                    g.With(s =>
                    {
                        // a park by the bay: a lighthouse above the lowest lake, palms on the shores
                        s.Lighthouse(-60, -96, 38); s.Alley(Plant.Palm, -300, 96, -250, 204, 18, 11); s.Alley(Plant.Palm, -222, 60, -176, 160, 18, 11);
                        s.Grove(Plant.Palm, Area.Blob(-150, 236, -124, 250, -92, 236, -96, 208, -130, 196, -156, 210), 13, 8, 13); s.Grove(Plant.Palm, Area.Blob(-84, 130, -40, 150, -30, 112, -70, 86, -100, 100), 13, 8, 13); s.Grove(Plant.Palm, Area.Blob(60, 70, 96, 90, 110, 50, 80, 16, 50, 30), 13, 8, 13);
                        s.Grove(Plant.Palm, Area.Blob(-196, -60, -168, -30, -186, 20, -226, 0, -232, -50), 14, 9, 13); s.Grove(Plant.Palm, Area.Blob(96, -90, 140, -60, 170, -96, 130, -130, 100, -124), 13, 8, 12); s.Grove(Plant.Bush, Area.Blob(-60, -210, -30, -190, -40, -230, -70, -240), 9, 1.8, 3);
                        s.Grove(Plant.Palm, Area.Blob(150, 170, 230, 160, 240, 220, 160, 250), 16, 9, 14); s.Rock(26, -164, 5, 3, 10); s.Rock(-108, -106, 6, 4, 50); s.Rock(-150, -196, 4, 3, 80); s.Flags(286, 40, 296, -40, 16, 9); s.Flags(60, -290, 40, -330, 14, 9);
                    });
                }
            };
        }
    }
}
