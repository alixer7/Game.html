using System;

namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// The final, at night, in the gardens of a single building: a ring with a crown of eight ribs. Everything turns about it, and it is
        /// visited four times: along the wall of its court, over its roof, on magnets around its outside, and at last straight through its
        /// gates and up over the loop onto the plate that the ribs carry. That plate is what one sees from the start.
        /// </summary>
        private static TrackInfo CrestRoyal()
        {
            return new TrackInfo
            {
                Id = "crest-royal", Name = "Crest Royal", Tagline = "Four times to the crown, the last time onto it", Difficulty = 5, Grounds = true, Theme = 15, Seed = 733, Accent = 0xFFB52E, Accent2 = 0x8A3BFF, Surfaces = new[] { "Asphalt", "Dirt", "Grass", "Wet", "Plastic", "Magnet" },
                Design = b =>
                {
                    var g = b.Stadium(430, 405, Vista.Hills); b.Venue.Put(Side.Bowl, 322, 38).Put(Side.Stand, 66, 118).Put(Side.Stand, 236, 300); b.Venue.Rest = Side.Bank;
                    // the ring, the place where the way leaves its roof, the centres of the bends in the gardens
                    const double In = 62, Out = 100, LX = -52, LZ = 62, WX = -242.5, WZ = -6.4, NX = -197.5, NZ = 125, OX = 170, OZ = 130, SX = 236, SZ = -50, KX = 80, KZ = 36, HX = -38, HZ = -118, LipU = 70, Bastion = 20.4;
                    void Exit(double x, double z, out double u, out double w) => Axis(x, z, LX, LZ, 230, out u, out w);
                    double Roof(double x, double z)
                    {
                        double a = Turn(x, z, 0, 0), d = Math.Min(Far(x, z, 0, 0), Out + 2), run = a < 180 ? 171.5 - a : 531.5 - a, y = 24 - 0.011 * run - (a < 180 ? 0 : 1.7) + 0.32 * (d - 81); if (a < 180) return y + 1.0 * DM.Sq(DM.Clamp01((run - 145) / 18)) * DM.Smooth((run - 143) / 6) + 0.022 * DM.Sq(Math.Max(0, d - 81)) * DM.Smooth((a - 44) / 56);
                        Exit(x, z, out double u, out _); return DM.Lerp(y, Bastion + 0.015 * u, DM.Smooth((u + 10) / 46));
                    }

                    // ---- the land: gardens on three levels round a level court of honour
                    g.Change((x, z, h) => 2 + 2.2 * Noise.Fbm(x / 120, z / 120, 2, 5) * DM.Smooth((Far(x, z, 0, 0) - 120) / 60));
                    // the bank before the west front, on which the leap from the roof lands
                    g.Change((x, z, h) => { Exit(x, z, out double u, out double w); double d = u - LipU; if (d < -8 || d > 130 || Math.Abs(w) > 64) return h; double y = Bastion + 0.015 * LipU - Soft(d, 0.015, 0.15, 116, 18.8), m = Far(x, z, 0, 0); return DM.Lerp(h, Math.Max(h, y), DM.Smooth((m - 113) / 14) * DM.Smooth((64 - Math.Abs(w)) / 34) * DM.Smooth((d + 8) / 20)); });
                    // the riding ring in the west, the bend behind it, the terrace in the east that one climbs in a bend and leaves between hedges
                    double Rise(double d, double from, double over, double up) => up * DM.Smooth((d - from) / over);
                    g.Change((x, z, h) => { double d = Far(x, z, WX, WZ), a = Turn(x, z, WX, WZ); return h + Rise(d, 50, 58, 10) * Between(a, 146, 276, 44) * (1 - DM.Smooth((d - 112) / 34)); });
                    g.Change((x, z, h) => { double d = Far(x, z, NX, NZ), a = Turn(x, z, NX, NZ); return h + Rise(d, 90, 60, 8) * Between(a, 274, 356, 40) * (1 - DM.Smooth((d - 156) / 36)); });
                    double East(double x, double z) { double a = Turn(x, z, OX, OZ); return x < OX ? 0 : z > OZ ? DM.Smooth((a - 6) / 78) : 1 - DM.Smooth((OZ - 8 - z) / 134); }
                    g.Change((x, z, h) => { double d = Far(x, z, OX, OZ), bend = z > OZ ? d : x - OX; return h + (11 * East(x, z) + Rise(bend, 88, 56, 7) * Between(Turn(x, z, OX, OZ), 4, 96, 30) * (z > OZ - 60 ? 1 : 0)) * DM.Smooth((bend - 50) / 34) * (1 - DM.Smooth((bend - 156) / 40)); });
                    g.Change((x, z, h) => { double d = Far(x, z, SX, SZ), a = Turn(x, z, SX, SZ); return h + Rise(d, 56, 58, 12) * Between(a, 92, 270, 46) * (1 - DM.Smooth((d - 118) / 34)); });
                    g.Change((x, z, h) => { double d = Far(x, z, KX, KZ), a = Turn(x, z, KX, KZ); return h + Rise(d, 60, 50, 6) * Between(a, 4, 88, 40) * (1 - DM.Smooth((d - 108) / 26)); });
                    g.Change((x, z, h) => { double d = Far(x, z, HX, HZ), a = Turn(x, z, HX, HZ); return h + Rise(d, 28, 38, 7) * Between(a, 120, 268, 44) * (1 - DM.Smooth((d - 66) / 26)) * DM.Smooth((Far(x, z, 0, 0) - 104) / 10); });
                    // the riding ring has low waves on its straight
                    g.Change((x, z, h) => h + 1.0 * (Crest(z, 28, 19) + Crest(z, 66, 19) + Crest(z, 104, 19)) * DM.Smooth((34 - Math.Abs(x + 312)) / 12));

                    // ---- the stairs in the south: four terraces with fountains, each of them a leap below the one before
                    var t0 = g.Block(Area.Poly(20, -386, 80, -386, 80, -300, 20, -300), (x, z) => 31 - 0.02 * Math.Max(0, z + 345)).Look(true).Walls(Mat.Facade);
                    var t1 = g.Block(Area.Poly(20, -300, 80, -300, 80, -232, 20, -232), (x, z) => 26.6 - 0.03 * (z + 300)).Look(true).Walls(Mat.Facade);
                    var t2 = g.Block(Area.Poly(20, -232, 80, -232, 80, -164, 20, -164), (x, z) => 21.1 - 0.03 * (z + 232)).Look(true).Walls(Mat.Facade);
                    var t3 = g.Block(Area.Poly(20, -164, 80, -164, 80, -72, 64, -72, 64, -48, 34, -48, 34, -90, 20, -90), (x, z) => 15.6 - 0.03 * (Math.Min(z, -124) + 164)).Look(true).Walls(Mat.Facade);

                    // ---- the crown: a ring building with a gate in the north and in the south, and a passage through which the stairs lead into its court
                    double Under(double x, double z) => Roof(x, z) - 1.55;
                    double[] Arc(params (double from, double to, double r)[] parts) { var c = new System.Collections.Generic.List<double>(); foreach (var (from, to, r) in parts) { int n = Math.Max(1, (int)Math.Ceiling(Math.Abs(to - from) / 5)); for (int i = 0; i <= n; i++) { DM.SinCos((from + (to - from) * i / n) * DM.DEG, out double s, out double k); c.Add(s * r); c.Add(k * r); } } return c.ToArray(); }
                    double[] With(double[] a, params double[] more) { var c = new double[a.Length + more.Length]; a.CopyTo(c, 0); more.CopyTo(c, a.Length); return c; }
                    g.Block(Area.Ring(0, 0, In + 0.5, Out - 0.5, 8.5, 104), Under).Walls(Mat.Facade);
                    g.Block(Area.Poly(With(Arc((104, 140.2, Out - 0.5)), 64, -16)), Under).Walls(Mat.Facade);
                    g.Block(Area.Poly(With(Arc((160, 171.5, Out - 0.5), (171.5, 147, In + 0.5)))), Under).Walls(Mat.Facade);
                    g.Block(Area.Ring(0, 0, In + 0.5, Out - 0.5, 188.5, 270), 22).Look(true).Walls(Mat.Facade);
                    g.Block(Area.Ring(0, 0, In + 0.5, Out - 0.5, 270, 351.5), Under).Walls(Mat.Facade);
                    // over the passage the roof stands back, so that one sees the wall before one is on it
                    var roofA = g.Deck(Area.Ring(0, 0, In, Out, 8.5, 104).Plus(Area.Ring(0, 0, 71, Out, 103.8, 141.2)).Plus(Area.Ring(0, 0, In, Out, 141, 171.5)), Roof, Surf.Asphalt, 1.5).Look(true);
                    var roofB = g.Deck(Area.Ring(0, 0, In, Out, 270, 351.5).Plus(Area.Strip(LX, LZ, 230, 4, LipU, 32)), Roof, Surf.Asphalt, 1.5).Look(true);
                    var plate = g.Deck(Area.Disc(0, 0, 47).Plus(Area.Box(0, 62, 24, 44)), (x, z) => 65.6, Surf.Asphalt, 2.4).Look(true);

                    g.Paint(Area.Disc(0, 0, 61), Surf.Asphalt, true); g.Paint(Area.Disc(HX, HZ, 70), Surf.Asphalt, true); g.Paint(Area.Box(0, 17, 25, 284), Surf.Asphalt, true);
                    g.Paint(Area.Ring(WX, WZ, 34, 112, 120, 276), Surf.Dirt); g.Paint(Area.Poly(-354.5, -14, -276.5, -14, -276.5, 128, -354.5, 128), Surf.Dirt); g.Paint(Area.Ring(NX, NZ, 78, 156, 268, 318), Surf.Dirt); g.Paint(Area.Ring(NX, NZ, 84, 150, 318, 362), Surf.Asphalt);
                    g.Paint(Area.Ring(SX, SZ, 40, 118, 84, 276), Surf.Wet); g.Pond(Area.Disc(SX, SZ, 33), 1.7, 0.4, 7, 0.2, 0.2); g.Paint(Area.Box(KX + 76, 0, 40, 84), Surf.Polymer); g.Paint(Area.Ring(KX, KZ, 54, 104, -2, 92), Surf.Polymer);

                    // ---- the mirror in the north and the dam that crosses it in a zigzag
                    g.Pond(Area.Round(-9, 240, 268, 60, 24), 1.4, 0.3, 14, 0.2, 0.25);
                    double[] zig = { -159, 240, -84, 231, -8, 249, 68, 231, 143, 240 }; Area dam = null; for (int i = 0; i + 3 < zig.Length; i += 2) { double dx = zig[i + 2] - zig[i], dz = zig[i + 3] - zig[i + 1], l = Math.Sqrt(dx * dx + dz * dz); var s = Area.Strip(zig[i], zig[i + 1], DM.Atan2(dx, dz) * DM.RAD2DEG, -3, l + 3, 13); dam = dam == null ? s : dam.Plus(s); }
                    dam = dam.Plus(Area.Poly(-163, 224, -163, 256, -150, 254, -104, 240, -106, 226.5, -150, 225));
                    var bridge = g.Block(dam, (x, z) => 1.95 + 0.25 * DM.Smooth((Math.Abs(x + 8) - 140) / 14), Surf.Asphalt).Look(true).Walls(Mat.PanelLight);

                    g.With(s =>
                    {
                        // eight ribs, their feet in turn at the outer and at the inner edge of the roof; the plate that they hold rests on the column in the court
                        for (int k = 0; k < 8; k++) s.Rib(157.5 - 45 * k, (k & 1) == 0 ? 93.5 : 69, 98, 47, 65.6);
                        s.Column(0, 0, 63.2, 4); s.Halo(0, 0, 41, (x, z) => 63.2, Area.Disc(0, 0, 47), 0.7); s.Halo(0, 0, 22, (x, z) => 63.2, Area.Disc(0, 0, 47), 0.7, 12); s.Band(0, 0, 47.05, 0, 360, 64.1, 64.5);
                        s.Pinnacles(0, 0, 100.4, 12, 168, 12); s.Pinnacles(0, 0, 100.4, 304, 348, 11); s.Pinnacles(0, 0, 100.4, 192, 262, 14);
                        // fountains on the stairs, the great one that waters the bend in the east, hedges of the parterre
                        s.Fountain(53, -254, 4.4); s.Fountain(37, -184, 4.4); s.Fountain(68, -184, 4.4); s.Fountain(SX, SZ, 13, 11);
                        s.Hedge(293, 96, 322, 84, 1.8, 2); s.Hedge(266, 16, 303, 4, 1.8, 2); s.Hedge(20, -128, 14.5, -101, 1.6, 1.6);
                        // light: the crown shines over the gardens, lanterns stand along the ways, studs in the ground draw them
                        s.Glow(new V3(0, 92, 0), 240, 0.6); s.Glow(new V3(0, 62, 0), 90, 0.9, 2); var w = b.Roads[0];
                        foreach (double px in new[] { -160.0, -72, 162, 250 }) foreach (double pz in new[] { -334.0, -250 }) s.Parterre(px, pz, 72); s.Parterre(170, 146, 62, 45);
                        s.Alley(Plant.Cypress, 10, -384, 10, -206, 14, 12); s.Alley(Plant.Cypress, 91, -384, 91, -206, 14, 12); s.Alley(Plant.Cypress, -30, 146, -30, 206, 12, 11); s.Alley(Plant.Cypress, 30, 146, 30, 206, 12, 11); s.Alley(Plant.Cypress, -150, 288, 132, 288, 13, 12); s.Tribune(-9, 312, 180, 120, 8);
                        s.Grove(Plant.Pine, Area.Disc(WX, WZ, 32), 13, 9, 13); s.Grove(Plant.Pine, Area.Round(-198, 128, 90, 90, 40), 15, 9, 14); s.Grove(Plant.Pine, Area.Blob(-330, -140, -250, -170, -262, -130, -310, -112), 15, 9, 13);
                        s.Studs(w, 590, 930, 12, 0.6); s.Studs(w, 1010, w.Length - 170, 14); s.Lanterns(w, 1060, 2840, 46, 3, false, 6.5, 38, 2.6); s.Lanterns(w, 3080, 3290, 46, 3, false, 6.5, 34, 2.4);
                    });

                    // ---- the way
                    var r = b.Road("main", new V3(50, 31, -364), 0); r.Speed(200).Width(24).Now().Land(t0).Edges(EdgeDef.None).Follow().Straight(14).Start().Straight(16); r.Course().Tip("Four times past the crown, the last time over it", 6).To(50, -300, 0.2).End(0);
                    r.Free().Leap(150, 90); r.Land(t1).Follow().Course().To(50, -232, 0.2).End(0);
                    r.Free().Leap(205, 130); r.Land(t2).Follow().Course().To(50, -164, 0.2).End(0);
                    r.Free().Leap(235, 150); r.Land(t3).Follow().Course().To(52, -110, 1).Do(q => q.CP().Wide(28, 25).Width(20)).Tip("Hold the wheel still: the wall leads to the roof", 6).To(53, -48, 0.2).End(0);
                    r.Free().Body(BodyKind.Slab).Speed(270).Width(14).Now().Edges(EdgeDef.Curb).Pivot(1).Carried().Straight(20).Turn(-262, 50, 70, 2.1, 14, 0.15, 0.3, 0.2).Straight(2).Leap(260, 170, 0, roofA);
                    (double x, double z) At(double a, double d, double ox = 0, double oz = 0) { DM.SinCos(a * DM.DEG, out double s, out double c); return (ox + s * d, oz + c * d); }
                    Road.Way Bend(Road.Way w, double from, double to, double d, double ox, double oz, double gap = 26) { int n = (int)Math.Round(Math.Abs(to - from) / gap); for (int i = 1; i <= n; i++) { var p = At(from + (to - from) * i / n, d, ox, oz); w.To(p.x, p.z, 2); } return w; }
                    var way = r.Land(roofA).Follow().Width(24).Course(); foreach (var (a, d) in new[] { (148.0, 80.0), (132, 85), (118, 87) }) { var p = At(a, d); way.To(p.x, p.z, 1.5); }
                    way.Do(q => q.CP().Wide(20, 11)).Tip("The roof rises to its edge: go wide and stay fast", 20); foreach (var (a, d) in new[] { (100.0, 86.0), (82, 80), (66, 77), (46, 80), (26, 85) }) { var p = At(a, d); way.To(p.x, p.z, 1.5); } var lip = At(8.5, 81); way.To(lip.x, lip.z, 0.2).End(278.5);
                    r.Free().Leap(285, 200, -12, roofB); r.Land(roofB).Follow().Course().To(-30, 73, 1).To(LX, LZ, 1).To(LX - 0.766 * LipU, LZ - 0.643 * LipU, 0.2).End(230);
                    r.Free().Leap(300, 200); way = r.Trace().Width(40).Course().To(-186, -52, 3).Do(q => q.CP().Wide(30)); Bend(way, 150, 262, 74, WX, WZ, 37).Do(q => q.CP().Wide(24)).To(WX - 72, 6, 2).To(WX - 70, 60, 2).To(WX - 70, 112, 2); Bend(way.Do(q => q.Width(30)), 276, 354, 116, NX, NZ).Do(q => q.CP().Wide(30, 24).Width(12)).Tip("The dam is narrow: look two corners ahead", 6).To(-159, 240, 1)
                        .Do(q => q.Land(bridge).Surface(Surf.Asphalt).Width(12)).To(-84, 231, 1).To(-8, 249, 1).To(68, 231, 1).To(143, 240, 1).Do(q => q.Trace().Width(40).CP().Wide(30, 24)); Bend(way, 10, 92, 110, OX, OZ).To(284, 90, 2).To(312, 6, 2).Do(q => q.CP().Wide(30, 20)); Bend(way, 88, 272, 80, SX, SZ, 37).Do(q => q.CP().Wide(16, 24)).To(KX + 76, 0, 2); Bend(way, 88, 4, 76, KX, KZ).To(38, 116, 1).Do(q => q.CP().Wide(24, 38).Width(24)).Tip("The magnet belt lets go above 280: enter it low").To(-14, 108, 0.3).End(254.3);
                    r.Free().Body(BodyKind.Slab).Carried().Surface(Surf.Mag).Width(28).Now().Width(14).Edges(EdgeDef.Curb).Pivot(0).Ribbon(245.6, new[] { -8.3, -29.7, -46.7, -57, -73, -82.8, -84.3, -88.3 }, new[] { 9.9, 3, 1.8, -1, 1.1, -4.6, -10.1, 0 }, new[] { 18.8, 49.6, 81.7, 90.1, 88.9, 72.1, 14.3, 0 });
                    way = r.Trace().Width(30).Course().To(-85.5, -104, 2).Do(q => q.CP().Wide(30)); Bend(way, 262, 92, 43, HX, HZ).To(5, -90, 2).To(9, -30, 2).To(8, 26, 2).To(2, 84, 2).To(0, 158, 0.2).End(0);
                    r.Free().Body(BodyKind.Slab).Surface(Surf.Mag).Width(14).Now().Edges(EdgeDef.Curb).Rise(24.8, 51.7).Bank(0, 84).Straight(4).Leap(230, 130, 0, plate);
                    r.Land(plate).Surface(Surf.Asphalt).Width(22).Follow().Course().To(0, 40, 1).Do(q => q.Finish().Wide(21)).To(0, -40).End();
                    b.Route("main", (r, 14, r.Length));
                }
            };
        }
    }
}
