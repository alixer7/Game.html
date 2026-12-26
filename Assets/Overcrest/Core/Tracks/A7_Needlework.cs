using V = Overcrest.Core.V3;

namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// Precision at rising speed. Gates say where a line has to pass, pillars take the middle of a twisting road away, fins make
        /// the driver choose before a crest. Twice the obstacles hide a dead straight line; in the needle field it is the whole prize.
        /// </summary>
        private static TrackInfo Needlework()
        {
            return new TrackInfo
            {
                Id = "needlework", Name = "Needlework", Tagline = "One line through everything", Difficulty = 4, Theme = 8, Seed = 707, Accent = 0x12D67A, Accent2 = 0xFFC21F, Above = 5,
                Surfaces = new[] { "Asphalt", "Dirt", "Grass" },
                Design = b =>
                {
                    EdgeDef low = Low(), glass = EdgeDef.Glass, wall = Wall(); LaneDef tech = new LaneDef(Surf.Asphalt, 1, true), road = new LaneDef(Surf.Asphalt, 1);
                    var r = b.Road("a", new V(0, 66, 0), 0);
                    r.Speed(230).Width(17).Now().Edges(low).Straight(24).Start().Straight(20).Boost(0).Slope(-9, 190).Straight(18).Slope(-1, 240);
                    // Thread: each gate stands where a bend is best left for the next one. Whoever takes the first bend wide has to brake for the second gate.
                    r.Mark("thread").Tip("Each gate stands where the next bend begins", 10).Straight(26); b.Narrow(r, r.Length - 10, 7.5, -4, 14, 4);
                    r.Edges(glass, low).Turn(70, 62, 0, -1); b.Narrow(r, r.Length + 10, 7, 3.8, 14, 4); r.Straight(30).Edges(low, glass).Turn(-140, 58, 0, -1); b.Narrow(r, r.Length + 14, 7, -4, 14, 4); r.Straight(30).CP().Launch(170);
                    // Twill: the road twists like cloth and a pillar stands in the middle of every third fold. The low side of the fold carries, the high side throws.
                    r.Mark("twill").Tip("The low side of each fold carries the car", 20).Speed(230).Surface(Surf.Grass).Width(18).Edges(glass).Slope(0, 260).Straight(14); double tw = r.Length; r.Twist(0, 5, 1.0, 46); for (int i = 0; i < 4; i++) b.Pillar(r, tw + 46 * (0.25 + 1.5 * i), 0, 0.9, 5, i % 2 == 0 ? -1 : 1);
                    r.Straight(232).Lanes(road).Straight(10).CP().Launch(180);
                    r.Mark("turn").Speed(230).Width(16).Edges(low, wall).Slope(-3, 260).Turn(-111, 62, 0, -3).Launch(180);
                    // Hem: three channels behind a crest, announced by the posts between them. Rough and short, narrow and clean, wide and soft.
                    r.Mark("hem").Tip("Left is rough, the middle narrow, the right soft", 40).Speed(240).Width(21).Edges(glass).Straight(10).Slope(3, 200).Slope(-3, 200); double he = r.Length + 6; r.Rollers(12, 4, 0.6, 20, -10.5, -4.2).Patch(8, 88, 1.4, 10.5, Surf.Grass); foreach (double x in new[] { -3.9, 0.9 }) { b.Fin(r, he, x, he + 90, x); b.Pillar(r, he, x, 0.45, 5.4); }
                    r.Straight(116).CP().Launch(180);
                    // Buttonhole: a clay hairpin whose apex is a gate.
                    r.Mark("buttonhole").Speed(170).Width(22).Straight(24).Surface(Surf.Dirt).Edges(Low(Surf.Dirt), glass).Straight(20); double bu = r.Length; r.Turn(-144, 44, 0, -2); b.Narrow(r, bu + 60, 8, -6, 24, 5); r.CP().Launch(130);
                    // Cross stitch: jump and land between blocks. Whoever leaves the lip on the right and points slightly left needs no steering at all.
                    r.Mark("cross stitch").Surface(Surf.Asphalt).Speed(250).Edges(glass).Width(20).Straight(16).Boost(0, 3).Straight(40).Slope(3, 260).Jump(255, 180, 0.6, 2, 0.45, -4).Width(24); double cr = r.Length;
                    foreach (double x in new[] { -4.75, 3.05 }) b.Wedge(r, cr + 76, x); foreach (double x in new[] { -7.0, 0.8, 8.6 }) b.Wedge(r, cr + 126, x); r.Straight(20).Slope(0, 260).Straight(122).CP().Launch(200);
                    r.Mark("around").Speed(250).Width(16).Edges(wall, low).Turn(208, 68, 0, -2).Fold(glass, glass).Launch(200);
                    // Needle field: seven rows, each moved sideways a little. One line goes through all of them at two degrees to the road.
                    r.Mark("needles").Tip("One straight line leads through all rows", 40).Speed(300).Lanes(tech).Width(24).Slope(-1, 300).Boost(0, -6, 6, 9).Straight(50); double ne = r.Length;
                    for (int k = 0; k < 7; k++) for (int j = -2; j <= 2; j++) { double x = 8 * j + 1.4 * k - 0.2; if (x > -11 && x < 11) b.Pillar(r, ne + 34 * k, x, 0.8, 5.5); }
                    r.Boost(51, -4.2 + 1.4 * 1.5, 3, 8).Boost(153, -4.2 + 1.4 * 4.5, 3, 8).Straight(224).CP().Launch(230);
                    r.Mark("sweep").Lanes(road).Speed(290).Width(16).Edges(low, wall).Turn(-178, 74, 0, -1).Fold(glass, glass).Launch(230);
                    // Seam: teeth from edge to edge, but for a smooth strip hardly wider than the car, on the far side.
                    r.Mark("seam").Speed(260).Lanes(tech).Width(17).Straight(52).Teeth(0, 5, 0.6, 18, -5.2, 8.5).Straight(112).CP().Launch(190);
                    r.Mark("eye").Lanes(road).Speed(230).Edges(low, glass).Straight(16).Turn(-69, 54, 0, -1).Edges(glass).Straight(34); b.Narrow(r, r.Length, 7, 3.4, 14, 4); r.Boost(8, 3.4, 3).Straight(76); b.Narrow(r, r.Length, 5.6, -2, 14, 4);
                    r.Straight(40).Finish().Straight(90);
                    b.Route("main", (r, 24, -1));
                }
            };
        }
    }
}
