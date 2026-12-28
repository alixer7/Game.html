using V = Overcrest.Core.V3;

namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// Precision at rising speed, in a landscape of hedges and giant sewing things. Gates say where a line has to pass, rows of
        /// pins lead through a rolling meadow, fins make the driver choose before a crest. Twice the obstacles hide a dead straight
        /// line; in the needle field it is the whole prize. The finish lies in the eye of the needle.
        /// </summary>
        private static TrackInfo Needlework()
        {
            return new TrackInfo
            {
                Id = "needlework", Name = "Needlework", Tagline = "One line through everything", Difficulty = 4, Theme = 8, Seed = 707, Accent = 0x12D67A, Accent2 = 0xFFC21F,
                Surfaces = new[] { "Asphalt", "Dirt", "Grass" },
                Design = b =>
                {
                    var g = b.Settle(438, 420, Vista.Hills, wave: 3.5);
                    EdgeDef low = Low(), wall = Wall(); LaneDef tech = new LaneDef(Surf.Asphalt, 1, true), road = new LaneDef(Surf.Asphalt, 1), turf = new LaneDef(Surf.Grass, 1), clay = new LaneDef(Surf.Dirt, 1);
                    var r = b.Road("a", new V(-248, 56, -80), 0);
                    r.Speed(230).Body(BodyKind.Slab).Lanes(road).Width(22).Now().Edges(low).Straight(24).Start().Straight(20).Boost(0).Slope(-9, 190).Straight(18).Slope(-2, 240);
                    // Thread: each gate stands where a bend is best left for the next one. Whoever takes the first bend wide has to brake for the second gate.
                    r.Mark("thread").Tip("Each gate stands where the next bend begins", 10).Straight(20); b.Narrow(r, r.Length - 10, 8.5, 5, 14, 4);
                    r.Turn(-56, 64, 3, -3); b.Narrow(r, r.Length + 10, 8, -5, 14, 4); r.Straight(28).Turn(108, 60, 3, 1); b.Narrow(r, r.Length + 14, 8, -5, 14, 4); r.Straight(30).CP().Wide(18, 26).Launch(180);
                    r.Mark("over").Speed(250).Turn(131, 68, 6, 4);
                    // Twill: the meadow rolls like cloth, and rows of pins reach into it from both sides. The low side of each fold carries.
                    r.Mark("twill").Tip("The low side of each fold carries the car", 20).Speed(250).Lanes(turf).Width(30).Slope(-5, 260).Straight(10); double tw = r.Length; r.Twist(0, 2, 2.2, 140);
                    for (int i = 0; i < 4; i++) { int e = i % 2 == 0 ? -1 : 1; for (int k = 0; k < 4; k++) b.Pin(r, tw + 70 * (0.5 + i), -e * (-2.4 + 5.2 * k), 0.8, 6, k == 0 ? e : 0, k > 0); }
                    r.Straight(282).Lanes(road).Straight(10).CP().Wide(26).Launch(190);
                    r.Mark("turn").Speed(240).Width(20).Edges(low, wall).Slope(3, 260).Turn(-183, 64, 0, 3).Fold(low, low).Launch(190);
                    // Hem: three channels behind a crest, announced by the posts between them. Rough and short, narrow and clean, wide and soft.
                    r.Mark("hem").Tip("Left is rough, the middle narrow, the right soft", 40).Speed(250).Width(26).Slope(4, 340).Slope(-3, 340); double he = r.Length + 6; r.Rollers(12, 4, 0.6, 20, -13, -4.6).Patch(8, 88, 1.6, 13, Surf.Grass); foreach (double x in new[] { -4.1, 1.1 }) { b.Fin(r, he, x, he + 90, x); b.Pin(r, he, x, 0.5, 6); }
                    r.Straight(112).CP().Wide(26).Launch(180);
                    // Buttonhole: a clay hairpin whose apex is a gate.
                    r.Mark("buttonhole").Speed(180).Lanes(clay).Width(26).Straight(20); double bu = r.Length; r.Turn(184, 58, 6, -3); b.Narrow(r, bu + 88, 9, 7, 24, 5); r.CP().Wide(17, 26).Launch(140);
                    // Cross stitch: jump and land between blocks. Whoever leaves the lip on the right and points slightly left needs no steering at all.
                    r.Mark("cross stitch").Lanes(road).Speed(260).Width(22).Straight(16).Boost(0, 3).Straight(40).Slope(4, 260).Mark("lip").Jump(262, 185, 0.6, 2, 0.45, -5).Body(BodyKind.Deck).Lanes(tech).Width(32); double cr = r.Length;
                    foreach (double x in new[] { -12.55, -4.75, 3.05, 10.85 }) b.Wedge(r, cr + 76, x); foreach (double x in new[] { -14.8, -7.0, 0.8, 8.6 }) b.Wedge(r, cr + 122, x); r.Straight(20).Slope(-2, 260).Straight(84).CP().Launch(200);
                    r.Mark("around").Body(BodyKind.Slab).Lanes(road).Speed(270).Width(20).Edges(low, wall).Slope(4, 260).Turn(-188, 70, 0, 4).Fold(low, low).Launch(210);
                    // Needle field: a hollow with seven rows, each moved sideways a little. One line goes through all of them at two degrees to the road.
                    r.Mark("needles").Tip("One straight line leads through all rows", 40).Speed(310).Body(BodyKind.Deck).Lanes(tech).Width(34).Slope(-7, 300).Boost(0, -6, 6, 9).Straight(16); double ne = r.Length;
                    for (int k = 0; k < 7; k++) for (int j = -3; j <= 2; j++) { double x = 8 * j + 1.4 * k - 0.2; if (x > -16 && x < 16) b.Pin(r, ne + 34 * k, x, 0.8, 6, 0, (j & 1) != 0); }
                    r.Straight(90).Slope(4, 460).Straight(40).CP().Wide(26).Launch(230);
                    r.Mark("sweep").Body(BodyKind.Slab).Lanes(road).Speed(300).Width(20).Edges(wall, low).Turn(190, 90, 0, -2).Fold(low, low).Launch(230);
                    // Seam: teeth from edge to edge, but for a smooth strip hardly wider than the car, on the far side.
                    r.Mark("seam").Speed(270).Body(BodyKind.Deck).Lanes(tech).Width(22).Straight(40).Teeth(0, 5, 0.6, 18, -7, 11).Straight(104).CP().Wide(26).Launch(200);
                    r.Mark("eye").Body(BodyKind.Slab).Lanes(road).Speed(250).Slope(3, 240).Turn(25, 92, 3, 3); b.Narrow(r, r.Length + 8, 8, -5, 14, 4); r.Straight(18).Turn(-31, 92, 3, 0); b.Narrow(r, r.Length + 26, 6.5, 2, 14, 4);
                    r.Straight(52).Finish().Wide(26).Straight(90);
                    b.Route("main", (r, 24, -1));

                    b.Venue.Put(Side.Bowl, 20, 64).Put(Side.Stand, 116, 152).Put(Side.Pits, 178, 208).Put(Side.Bowl, 298, 340); b.Venue.Rest = Side.Bank;
                    g.With(s =>
                    {
                        // hedgerows close what a gate or a row of pins leaves open beside the road
                        void Hedge(double at, double from, double to) { var n = r.Sample(at); V p = n.Point(from, 0), q = n.Point(to, 0); s.Hedge(p.x, p.z, q.x, q.z, 1.7, 1.8); }
                        double th = r.MarkS("thread"), eye = r.MarkS("eye"), seam = r.MarkS("seam"); foreach (var o in b.Gaps(r)) { Hedge(o, -13, -30); Hedge(o, 13, 30); }
                        for (int i = 0; i < 4; i++) { int e = i % 2 == 0 ? 1 : -1; Hedge(tw + 70 * (0.5 + i), e * 17, e * 40); }
                        { V p = r.Sample(seam + 34).Point(-13.4, 0), q = r.Sample(seam + 138).Point(-13.4, 0); s.Hedge(p.x, p.z, q.x, q.z, 1.5, 1.8); }
                        // the needle stands over the finish, and its thread has sewn the whole ground
                        var f = r.Sample(r.Length - 74); s.Eye(f.P.x, f.P.z, DM.Atan2(f.T.x, f.T.z) / DM.DEG, 27, 62); 
                        V In(string from, string to, double inside) { return r.Sample((r.MarkS(from) + r.MarkS(to)) * 0.5).Point(inside, 0); } // the middle of a bend
                        { V p = In("turn", "hem", -58), q = In("sweep", "seam", 82), u = In("around", "needles", -62), v = In("buttonhole", "cross stitch", 46), w = In("thread", "over", 44); s.Reel(p.x, p.z, 10, 17); s.Reel(q.x, q.z, 13, 22); s.Reel(u.x, u.z, 8, 14); s.Button(v.x, v.z, 180, 11); s.Button(w.x, w.z, 215, 8); }
                        foreach (var (at, h) in new[] { (tw - 6, 13.0), (r.MarkS("hem") + 10, 13.0), (r.MarkS("lip") + 150, 14.0), (r.MarkS("needles") + 12, 13.0), (r.MarkS("needles") + 306, 13.0), (seam + 10, 12.0) }) { var n = r.Sample(at); V p = n.Point(-27, 0), q = n.Point(27, 0); s.Stitch(p.x, p.z, q.x, q.z, h); }
                        s.Lanterns(r, r.MarkS("over"), tw - 10, 34, 5); s.Lanterns(r, r.MarkS("turn") + 10, r.MarkS("hem") - 10, 34, 5); s.Lanterns(r, bu, r.MarkS("cross stitch") + 20, 30, 5); s.Lanterns(r, r.MarkS("around") + 10, r.MarkS("needles") - 10, 34, 5); s.Lanterns(r, r.MarkS("sweep") + 10, seam - 10, 36, 5); s.Lanterns(r, eye, r.Length - 100, 34, 5);
                        s.Grove(Plant.Cypress, Area.Blob(-170, 60, -140, 100, -120, 40, -130, -20, -160, 0), 14, 8, 13); s.Grove(Plant.Pine, Area.Blob(-290, -40, -262, -10, -262, -90, -300, -130, -330, -90), 14, 8, 14); s.Grove(Plant.Pine, Area.Blob(-40, 320, 40, 340, 90, 300, 60, 250, -10, 260, -60, 270), 15, 8, 14);
                        s.Grove(Plant.Pine, Area.Blob(-180, -250, -110, -230, -60, -290, -120, -330, -200, -310), 15, 8, 14); s.Grove(Plant.Cypress, Area.Blob(100, 60, 128, 100, 140, 20, 110, -40, 96, 0), 13, 8, 13); s.Grove(Plant.Cypress, Area.Blob(224, 40, 250, 90, 262, 20, 240, -40, 222, -10), 13, 8, 13);
                    });
                }
            };
        }
    }
}
