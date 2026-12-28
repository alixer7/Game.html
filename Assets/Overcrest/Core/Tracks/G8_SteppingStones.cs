using System;

namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// Black stones in a green lake. From a hill of 48 metres over a bridge of lava down to the first stone, then from stone to stone:
        /// each is tilted towards the next one, and whoever leaves an edge must already look where the following bend begins. The last one
        /// opens into an old crater. Its rim is a ramp that points exactly at the gap between the second and the third stone, eight metres
        /// wide on either side, at the height of the water. Then round the organ, below the bridge, up onto the cliff and from there with
        /// one long leap to the last stone.
        /// </summary>
        private static TrackInfo SteppingStones()
        {
            return new TrackInfo
            {
                Id = "stepping-stones", Name = "Stepping Stones", Tagline = "From stone to stone across the lake", Difficulty = 4, Grounds = true, Theme = 13, Seed = 318, Accent = 0xFFC61A, Accent2 = 0xFF4A2E, Surfaces = new[] { "Asphalt", "Dirt", "Grass", "Water" },
                Design = b =>
                {
                    var g = b.Stadium(440, 320, Vista.Bay, 1); b.Venue.Sea(262, 34).Put(Side.Stand, 358, 36).Put(Side.Bowl, 292, 342).Put(Side.Stand, 160, 222).Put(Side.Open, 232, 288).Lift(359, 38, 29, 7).Lift(44, 62, 48, 10).Lift(66, 104, 15, 16); b.Venue.Rest = Side.Bank;
                    // the middles of the bends: first, second and third stone, crater, organ, and the bend on top
                    const double AX = 103.3, AZ = 141.4, BX = 73.7, BZ = -72, CX = -129.5, CZ = -34.6, KX = -207, KZ = -44.4, OX = 217.2, OZ = -99.9, TX = 239, TZ = 179;

                    // ---- the land
                    double Start(double x, double z) { Axis(x, z, 360, 202.5, 232, out double d, out _); return 48 - 31 * DM.Smoother(DM.Clamp01(d / 150)) + DM.Sq(Math.Max(0, d - 128) / 32); }
                    double Lawn(double x, double z) { Axis(x, z, -30, 238, 85, out double d, out _); return 29 + 1.4 * DM.Sq(Math.Max(0, 1 - Math.Max(0, d) / 40)) + 1.5 * (1 - DM.Smooth(Math.Abs(d - 152) / 42)); }
                    // eastern shelf: the way from the organ up to the bridge
                    g.Change((x, z, h) => DM.Lerp(h, 6 + 12.5 * DM.Smooth((z + 70) / 240), DM.Smooth((x - 278) / 20) * DM.Smooth((z + 150) / 60) * DM.Smooth((230 - z) / 30)));
                    // the crater: open to the lake, its floor rises on the way round by five metres
                    double Crater(double x, double z)
                    {
                        double d = Far(x, z, KX, KZ), a = Turn(x, z, KX, KZ), t = a < 110 ? a + 360 : a; return 1.6 + 7 * DM.Smooth((t - 200) / 170) * DM.Smooth((d - 30) / 40) + 20 * DM.Smooth((d - 55) / 84) * Between(a, 190, 40, 40) + 2.5 * (Wave(a, 262, 27) + Wave(a, 336, 27)) * DM.Smooth((d - 54) / 26) * DM.Smooth((146 - d) / 30);
                    }
                    g.Change((x, z, h) => { double d = Far(x, z, KX, KZ); return d > 200 ? h : DM.Lerp(Crater(x, z), h, DM.Smooth((d - 152) / 46)); });
                    // the bend round the organ lies in a slope that rises to the outside, with a wave across its middle
                    g.Change((x, z, h) =>
                    {
                        double d = Far(x, z, OX, OZ), a = Turn(x, z, OX, OZ), w = Between(a, 84, 238, 40); if (d > 200 || w <= 0) return h; double y = 0.9 + 6.6 * DM.Smooth((214 - a) / 56) + 15 * (DM.Smooth((d - 62) / 80) - 0.46) * Between(a, 90, 196, 48) + 2.4 * Wave(a, 150, 24) * DM.Smooth((d - 50) / 30); y = Math.Max(y, 0.6);
                        return DM.Lerp(h, y, w * DM.Smooth((190 - d) / 40));
                    });
                    // the bend on top climbs from the shelf to the lawn
                    g.Change((x, z, h) =>
                    {
                        double d = Far(x, z, TX, TZ), a = Turn(x, z, TX, TZ); if (d > 170 || x < 200 || z < 170) return h; if (a > 180) a = 0; double y = 18.4 + 10.6 * DM.Smooth((92 - a) / 82) + (d - 78) * 0.2 * Between(a, 28, 88, 24); return DM.Lerp(h, y, DM.Smooth((170 - d) / 40) * DM.Smooth((z - 170) / 16));
                    });
                    // the crater is red inside, up to its rim
                    g.Paint(Area.Ring(KX, KZ, 56, 146, 196, 384), Surf.Dirt);
                    // a crest across the way north: who comes out of the bend with the nose straight lands on the slope behind it
                    g.Ridge(262, 2, 386, -22, 42, 3.0);
                    g.Level(Area.Poly(-14, 330, -14, 250, 205, 250, 214, 230, 236, 222, 262, 250, 262, 330), 29, 4);
                    g.Level(Area.Round(388, 214, 84, 74, 24), 48, 13);
                    // the flat in the north-west, where the way ends
                    g.Level(Area.Round(-292, 205, 210, 116, 40), 3, 26);

                    // ---- the lake and what lies in it
                    g.Pond(Area.Blob(-150, -196, -60, -214, 60, -210, 118, -184, 104, -130, 100, -70, 128, -14, 190, 24, 246, 52, 262, 96, 268, 138, 232, 200, 60, 210, -20, 214, -34, 300, -150, 296, -182, 190, -150, 134, -96, 96, -84, 30, -92, -30, -112, -80, -152, -132), 0, 3, 16, 0.3, 0.22);
                    // out of the crater: a straight slope begins right at the edge, on which every speed lands at the same small angle
                    g.Change((x, z, h) =>
                    {
                        Axis(x, z, -140, 27.2, 124.9, out double d, out double q); if (d < -66 || d > 150 || Math.Abs(q) > 60) return h; double side = DM.Smooth((44 - Math.Abs(q)) / 20);
                        if (d <= 0) return DM.Lerp(h, 15.4 + 0.02 * d - 0.07 * q, DM.Smooth((d + 62) / 50) * side); double y = 15.3 - Soft(d, 0.02, 0.15, 108, 14.8) - 0.07 * q * (1 - DM.Smooth(d / 50)); return DM.Lerp(h, d > 108 ? 0.5 : y, side * DM.Smooth((150 - d) / 26));
                    });
                    // the causeway: a broad pavement just above the water. Two places have sunk; who wants to stay dry swings round them.
                    (double x, double z) At(double s, double q) => (-27 + 0.8202 * s - 0.5721 * q, -51.5 - 0.5721 * s - 0.8202 * q);
                    bool Dry(double s, double q) => s > -9 && s < 214 && Math.Abs(q - 1) < 21 + 5 * DM.Sin(s * 0.09 + (q > 0 ? 2.2 : 0)) && DM.Sq(s - 62) + DM.Sq(q - 5) > 210 && DM.Sq(s - 138) + DM.Sq(q + 5) > 210;
                    g.Pond(Area.Poly(-54.8, -32, -20.5, -9.4, 168, -137, 108, -210, 26, -158, -40, -90), 0, 0.22, 14, -0.05, 0.06); var way = Area.Cells(-27, -51.5, 124.9, 11, 25, 224, Dry); g.Level(way, 0.07, 6); g.Paint(way, Surf.Asphalt, true, 55);

                    // ---- the stones
                    double One(double x, double z)
                    {
                        Axis(x, z, 233.9, 104, 232, out double d, out _); Axis(x, z, 104.9, 31.1, 85, out double e, out _); double r = Far(x, z, AX, AZ) - 110, y = 18 - Soft(Math.Min(d, 96), 0.062, 0.15, 96, 8.7);
                        return y + 0.12 * r * DM.Smooth((d - 60) / 40) * DM.Smooth(e / 34 + 0.2) + 0.7 * DM.Sq(Math.Max(0, 1 - Math.Max(0, e) / 28));
                    }
                    double Two(double x, double z)
                    {
                        Axis(x, z, 104.9, 31.1, 265, out double d, out _); Axis(x, z, -20.3, -37, 25, out double e, out _); double r = Far(x, z, BX, BZ) - 100;
                        return 5.9 + 1.2 * DM.Sq(Math.Max(0, 75 - d) / 44) + 0.12 * r * DM.Smooth((d - 36) / 30) * DM.Smooth(e / 34 + 0.2) + 1.1 * DM.Sq(Math.Max(0, 1 - Math.Max(0, e) / 32));
                    }
                    double Three(double x, double z)
                    {
                        Axis(x, z, -20.3, -37, 205, out double d, out _); Axis(x, z, -127.4, -133, 85, out double e, out _); double r = Far(x, z, CX, CZ) - 100;
                        return 3.1 + 1.1 * DM.Sq(Math.Max(0, 80 - d) / 48) + 0.12 * r * DM.Smooth((d - 36) / 30) * DM.Smooth(e / 34 + 0.2) + 0.9 * DM.Sq(Math.Max(0, 1 - Math.Max(0, e) / 30));
                    }
                    double Ramp(double x, double z) { Axis(x, z, -30, 238, 265, out double d, out _); return d > 165 ? 4.4 - 1.4 * DM.Smooth((d - 165) / 24) : 30.4 - Soft(d, 0.07, 0.15, 165, 26); }

                    var bridge = g.Deck(Area.Box(311.14, 164.33, 40, 108.07, 232), Start, Surf.Asphalt, 2.4).Look(true, 52).Walls(Mat.Basalt);
                    var nose = g.Block(Area.Hex(251.2, 117.5, 44, 232, 0, 0), Start, Surf.Asphalt).Look(true, 52).Walls(Mat.Basalt);
                    var one = g.Block(Area.Hex(126.8, 33, 44, 265, 0, 0, -1, 0, -1, 1, -2, 1), One, Surf.Asphalt).Look(true, 55).Walls(Mat.Basalt);
                    var two = g.Block(Area.Hex(-11, -17.1, 44, 205, -1, -1, -1, 0, 0, -1, 0, 0).Less(Area.Disc(19.6, 0.6, 9)), Two, Surf.Asphalt).Look(true, 55).Walls(Mat.Basalt);
                    var three = g.Block(Area.Hex(-43.1, -85.9, 44, 205, 0, 0, 0, 1, 1, 0, 1, 1), Three, Surf.Asphalt).Look(true, 55).Walls(Mat.Basalt);
                    var sill = g.Block(Area.Hex(-179.9, -139.2, 44, 265, 0, 0, 0, 1, 1, 0), Crater, Surf.Dirt).Walls(Mat.Basalt);
                    var roof = g.Block(Area.Hex(-8.1, 239.9, 44, 85, 0, 0, 1, 0, 2, 0, 3, 0, 4, 0, 5, 0, 1, -1, 2, -1, 3, -1, 4, -1, 5, -1, 6, -1, 2, -2, 3, -2, 4, -2, 5, -2, 6, -2, 7, -2), Lawn, Surf.Grass).Walls(Mat.Basalt);
                    // a stream crosses the lawn on top and falls over the cliff
                    g.Pond(Area.Strip(70.3, 227.7, 25, 0, 112, 15), 28.9, 0.25, 6, 0.1, 0.12, roof);
                    var last = g.Block(Area.Hex(-121.6, 230, 44, 265, 0, 0, 1, 0, 0, 1, 1, -1).Plus(Area.Box(-88.78, 232.86, 44, 38, 265)), Ramp, Surf.Asphalt).Look(true, 55).Walls(Mat.Basalt);

                    // ---- the way
                    var r = b.Road("main", new V3(371, 48, 211.1), 232); r.Speed(230).Width(20).Now().Land().Surface(Surf.Asphalt).Edges(EdgeDef.None).Follow().Straight(14).Start().Tip("Look where the next stone turns, before you fly", 60).Straight(9); r.Land(bridge).Follow().Straight(106.97); r.Land(nose).Follow().Straight(43.93);
                    r.Free().Leap(265, 222); r.Land(one).Width(22).Follow().Course().To(171, 54.7, 1).Do(q => q.CP().Wide(30)).To(143.6, 39.1, 2).To(104.9, 31.1, 0.2).End(265);
                    r.Free().Leap(270, 200); r.Land(two).Follow().Course().To(56, 27.4, 1).Tip("Left of the hole is short, right of it is easy", 0).To(9.5, 19.7, 2).To(-20.3, -37, 0.2).End(205);
                    r.Free().Leap(275, 200); r.Land(three).Follow().Course().To(-41, -80, 1).Do(q => q.CP().Wide(18)).To(-72.1, -116.5, 2).To(-127.4, -133, 0.2).End(265);
                    r.Free().Leap(275, 200); r.Land(sill).Surface(Surf.Dirt).Width(30).Follow().Course().To(-192, -140.5, 1).Do(q => q.Trace()).To(-244, -134, 2).Do(q => q.Land()).To(-275.6, -113, 3).Do(q => q.Mark("crater")).To(-304, -44.4, 3).Do(q => q.CP().Wide(24).Tip("The rim points at the gap: leave it straight", 90)).To(-275.6, 24.2, 3).To(-207, 52.6, 3).To(-151.5, 35.2, 2).To(-140, 27.2, 0.2).End(124.9);
                    r.Free().Leap(290, 190); r.Land().Surface(Surf.Asphalt).Width(18).Follow().Course().To(-52, -34, 1).Do(q => q.CP().Wide(14).Tip("Dry stones are faster than wet tyres", 10)).To(-38, -43.8, 0.3).Do(q => q.Trace()).To(-27, -51.5, 0.3).Do(q => q.Width(44)).To(At(100, 0).x, At(100, 0).z, 3).To(At(200, 0).x, At(200, 0).z, 2)
                        .Do(q => q.Land().Width(20)).To(160, -181.9, 1).Lean(8).To(217.2, -199.9, 3).To(287.9, -170.6, 3).Do(q => q.Surface(Surf.Grass).Width(30)).To(317.2, -99.9, 3).Lean(0).Do(q => q.CP().Wide(29, 30)).To(317.2, 0, 2).To(317.2, 100, 2).To(317.2, 179, 1).Do(q => q.Surface(Surf.Asphalt).Width(22)).To(294.2, 234.2, 3).To(236, 260, 2)
                        .Do(q => q.Land(roof).Surface(Surf.Grass).Width(30)).To(196, 261, 1).Do(q => q.CP().Wide(18, 37).Boost(82, -13, 5, 7).Tip("The booster lies at the cliff's edge", 20)).To(59.4, 247, 2).To(-30, 238, 0.2).End(265);
                    r.Free().Leap(330, 205); r.Land(last).Surface(Surf.Asphalt).Width(26).Follow().Straight(40); r.Land().Follow().Straight(16).Finish().Wide(30).Straight(120);
                    b.Route("main", (r, 14, r.Length));
                    g.With(s =>
                    {
                        // the organ, two stacks in the causeway, the pier of the bridge and what is left of other stones
                        s.Fall(63.5, 230.9, 77.1, 224.5, 28.9, 0, 3.4);
                        s.Grove(Plant.Pine, Area.Round(40, 296, 150, 34, 14), 13, 8, 14); s.Grove(Plant.Pine, Area.Round(196, 296, 70, 30, 12), 13, 8, 13); s.Grove(Plant.Pine, Area.Round(372, 40, 44, 150, 18), 15, 8, 14); s.Grove(Plant.Pine, Area.Round(184, -30, 60, 44, 20), 14, 8, 13);
                        s.Pipes(286, 34, 5, 10, 1.8, 0.5); s.Pipes(281, 44, 3.5, 5, 1.6, 0.5); s.Pipes(352, -58, 6, 13, 2, 0.6); s.Pipes(-40, 196, 7, 9, 2, 0.5, 25, 0); s.Pipes(-70, 214, 4, 5, 1.8, 0.4, 25, 0);
                        s.Pipes(OX, OZ, 27, 62, 2.6, 0.72); foreach (var p in new[] { (66.0, 18.0, 6.0, 15.0), (142.0, -18.0, 6.0, 22.0) }) s.Pipes(At(p.Item1, p.Item2).x, At(p.Item1, p.Item2).z, p.Item3, p.Item4, 1.5, 0.5);
                        s.Pipes(OX + 34, OZ + 22, 9, 24, 2.2, 0.6); s.Pipes(OX - 30, OZ + 26, 7, 15, 2.0, 0.6);
                    });
                }
            };
        }
    }
}
