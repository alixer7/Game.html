using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// The heart of a city after sunset. Three old roofs, a building pit and a glass front lead down into a station where the engine
        /// dies for the first time: what is left of the speed behind its columns decides whether the car clears the fountain. The
        /// avenue runs through the great arch, turns over and comes back on top of it. There the engine dies for good, and the height
        /// of the arch is all that is left: down over the roofs, through the bends of a dry canal, home.
        /// </summary>
        private static TrackInfo Crown()
        {
            return new TrackInfo
            {
                Id = "crown", Name = "Crown", Tagline = "Silence is speed", Difficulty = 5, Theme = 5, Seed = 67, Above = 9,
                Surfaces = new[] { "Asphalt", "Dirt", "Grass", "Magnet", "Water" },
                Design = b =>
                {
                    const double A = 21.2, H = 52; var g = b.City(); EdgeDef none = EdgeDef.None, open = EdgeDef.Open, glass = EdgeDef.Glass, kerb = EdgeDef.Curb; LaneDef tar = new LaneDef(Surf.Asphalt, 1), tech = new LaneDef(Surf.Asphalt, 1, true), mag = new LaneDef(Surf.Mag, 1);
                    Sheet House(double y, Surf s) => g.Block(Area.Box(0, 0, 1, 1), y, s).Walls(Mat.Facade); var roofs = new[] { House(A, Surf.Asphalt), House(A - 3.5, Surf.Dirt), House(A - 7, Surf.Grass) }; var steps = new[] { House(H - 14, Surf.Asphalt), House(H - 36, Surf.Asphalt) }; var arch = g.Deck(Area.Box(0, 0, 1, 1), H, Surf.Asphalt, 7).Look(true);
                    var r = b.Road("a", new V3(775, A, -250), 13);

                    // Rooftops. Every bend ends at the edge of its roof: a car that has not finished turning there lands sideways on the next one.
                    r.Speed(190).Width(20).Now().Land(roofs[0]).Blend(6).Edges(none).Straight(24).Start().Boost(8, 0).Straight(46);
                    r.Mark("rooftops").Tip("Every roof grips less than the one before").Turn(-34, 62).Straight(8).Mark("edge 1").Gap(15, -3.5, 0, -2);
                    r.Mark("roof 2").Land(roofs[1]).Surface(Surf.Dirt).Straight(26).Slope(0, 300).Turn(61, 72).Straight(10).Mark("edge 2").Gap(14, -3, 0, -2);
                    r.Mark("roof 3").Land(roofs[2]).Surface(Surf.Grass).Straight(22).Slope(0, 300).CP().Wide(20).Turn(-40, 92).Straight(20).Mark("edge 3");

                    // Site: from the last roof down into the building pit, half way round it, and out again.
                    r.Jump(225, 165, 1.12, 2, 0.5, -22).Mark("site").Land().Body(BodyKind.Slab).Surface(Surf.Dirt).Width(24).Now().Straight(4).Slope(0, 88).CP().Wide(26).Mark("pit").Speed(240).Turn(-180, 86, 7, 0, 0, 0.22).CP().Wide(24).Slope(9, 170).Straight(43).Slope(0, 210);

                    // Glass front: the street climbs onto the curved face of a house. One window stands open low, the next one high.
                    r.Mark("facade").Tip("Over the first window, under the second", 20).Surface(Surf.Asphalt).Speed(310).Width(18).Straight(20).Lanes(tech).Body(BodyKind.Deck).Carried().Edges(glass, kerb);
                    r.Hole(66, 19, 0, 9).Hole(138, 19, -9, 0).Pivot(0).Turn(90, 104, 71, 0, 0, 0.3, 0.34, 0.34).Pivot(1).Lanes(tar).Carried(false).Body(BodyKind.Slab).Edges(none).CP().Wide(18);

                    // Station, first silence: between the trams the straight thread costs nothing, every swerve does.
                    r.Mark("station").Tip("Engine off: every swerve costs speed", 10).Speed(300).Width(20).Coast(10).Slope(-8, 300).Straight(8).Slope(0, 300).Mark("hall").Straight(66).CP().Wide(20).Straight(94).Mark("hall end").Slope(9, 260).Straight(45).Mark("lip");

                    // Fountain: whoever kept the speed flies over it.
                    r.Jump(290, 262, 1.0, 1, 0.45, -5).Mark("fountain").Reset(6).Slope(0, 260).CP().Wide(30);

                    // Avenue, arch, turnover. The boost lies on the narrow side of the column.
                    r.Mark("avenue").Speed(300).Width(24).Straight(10).Turn(50, 122, 3, 0).CP().Wide(20).Mark("arch").Speed(310).Straight(178).Mark("turnover").Boost(-92, -9.2);
                    r.Width(15).Straight(56).Body(BodyKind.Slab).Carried().Edges(kerb).Straight(24).Lanes(mag).Rise(20, 36, 8); r.Straight(24).Bank(0, 160).Pivot(1).Lanes(tar).Carried(false);

                    // Crown, second silence: from here on there is only the height.
                    r.Mark("crown").Tip("No engine from here: keep what you have", 10).Land(arch).Speed(310).Width(22).Edges(none).Slope(0, 300).Coast(10).CP().Wide(18).Straight(14).Turn(60, 126).Straight(4).Mark("eaves");
                    r.Jump(310, 200, 0.85, 1, 0.45, -14).Mark("step 1").Land(steps[0]).Straight(14).Slope(0, 200).CP().Wide(18).Turn(-36, 150).Mark("eaves 1");
                    r.Jump(315, 200, 0.85, 1, 0.45, -13).Mark("step 2").Land(steps[1]).Straight(12).Slope(0, 200).Turn(-34, 160).Mark("eaves 2");
                    r.Jump(325, 200, 0.95, 1, 0.45, -14).Mark("canal").Land().Body(BodyKind.Slab).Width(24).Straight(8).Slope(0, 170).CP().Wide(24);

                    // Canal: the banks turn the car without costing speed. Its channel is dry in few places.
                    r.Mark("bends").Tip("Use the banks, and cross where it is dry").Speed(330).Turn(-75, 146).Straight(10).Mark("weir 1").Hill(-1.7, 38).Straight(24).Turn(62, 140).CP().Wide(24).Straight(20).Turn(-80, 146).Straight(16).Mark("weir 2").Hill(-1.7, 38).Straight(20).Turn(40, 190).CP().Wide(24).Straight(50);
                    r.Mark("finish").Finish().Wide(20).Straight(140);
                    b.Route("main", (r, 24, -1));

                    double S(string mark) => r.MarkS(mark); V3 At(string mark) => r.Sample(S(mark)).P;
                    Func<double, double, double> Profile(string from, string to) { double s0 = S(from), s1 = S(to); return (x, z) => r.Plan.Nearest(x, z, s0 - 2, s1 + 2, 90, out RoadPlan.Spot p) ? r.Sample(DM.Clamp(p.S, s0, s1)).P.y : r.Sample(s0).P.y; }
                    roofs[0].Area = Area.Along(r, 0, S("edge 1"), 34, 34); roofs[1].Area = Area.Along(r, S("roof 2"), S("edge 2"), 30, 30); roofs[2].Area = Area.Along(r, S("roof 3"), S("edge 3"), 34, 30);
                    roofs[1].Base = Profile("roof 2", "edge 2"); roofs[2].Base = Profile("roof 3", "edge 3"); steps[0].Area = Area.Along(r, S("step 1"), S("eaves 1"), 30, 30); steps[0].Base = Profile("step 1", "eaves 1"); steps[1].Area = Area.Along(r, S("step 2"), S("eaves 2"), 30, 30); steps[1].Base = Profile("step 2", "eaves 2");
                    // the arch: a plate on two legs, cut square to the road where it leaves the roof. f: metres along the road, q: to its right
                    var c0 = r.Sample(S("crown")); double top = c0.P.y; var rim = new List<double>(); { V3 f = c0.T, q = c0.R, e = At("eaves") - c0.P; double cf = V3.Dot(e, f), cq = V3.Dot(e, q); DM.SinCos(60 * DM.DEG, out double sn, out double cs); double c = cf * cs + cq * sn + 0.6, F = cf + 7, Q = cq + 13; Area Plate(params double[] fq) { var xz = new double[fq.Length]; for (int i = 0; i < fq.Length; i += 2) { V3 p = c0.P + f * fq[i] + q * fq[i + 1]; xz[i] = p.x; xz[i + 1] = p.z; } return Area.Poly(xz); }
                        arch.Area = Plate(0, -58, F, -58, F, (c - F * cs) / sn, (c - Q * sn) / cs, Q, 0, Q); foreach (var (u, v) in new[] { (0.0, -58.0), (F, -58), (F, (c - F * cs) / sn), ((c - Q * sn) / cs, Q), (0, Q) }) { V3 p = c0.P + f * u + q * v; rim.Add(p.x); rim.Add(p.z); } arch.Base = (x, z) => top; foreach (var leg in new[] { Plate(3, -55, F - 3, -55, F - 3, -38, 92, -17, 3, -17), Plate(3, 33, F - 3, 33, F - 3, (c - F * cs) / sn - 4, (c - Q * sn) / cs - 4, Q - 3, 3, Q - 3) }) g.Block(leg, top - 7.02, Surf.Asphalt).Walls(Mat.Facade); }
                    // cuttings: the pit, the station with its two ramps, the canal
                    V3 p0 = r.Sample(S("pit") + 6).P, p1 = r.Sample(S("facade") - 90).P, pit = (p0 + p1) * 0.5, jet = (At("lip") + At("fountain")) * 0.5; double hall0 = S("hall"), hall1 = S("hall end");
                    b.Open.Cut(Area.Disc(pit.x, pit.z, 124), 26); b.Open.Cut(r, S("station") + 24, S("lip") - 4, 24, 9); b.Open.Cut(r, S("canal"), r.Length, 36, 20); g.Paint(Area.Disc(pit.x, pit.z, 146), Surf.Dirt);
                    // the square above the station and round the fountain
                    g.Deck(Area.Along(r, hall0 - 2, hall1 + 4, 25, 25), 0.04, Surf.Asphalt, 1.2).Look(true); g.Pond(Area.Disc(jet.x, jet.z, 27), 0.05, 0.4, 5, 0.12, 0.15); g.Paint(Area.Disc(jet.x, jet.z, 62), Surf.Asphalt, true);
                    // gardens on the long roofs: the short way through the bend is grass, and grass costs what cannot be won back
                    g.Paint(Area.Beside(r, S("step 1") + 78, S("eaves 1") - 18, -1, -5, 16), Surf.Grass, on: steps[0]); g.Paint(Area.Beside(r, S("step 1") + 60, S("eaves 1") - 14, 1, 2, 24), Surf.Grass, on: steps[0]); g.Paint(Area.Beside(r, S("step 2") + 70, S("eaves 2") - 18, -1, -5, 16), Surf.Grass, on: steps[1]); g.Paint(Area.Beside(r, S("step 2") + 56, S("eaves 2") - 14, 1, 2, 24), Surf.Grass, on: steps[1]);
                    // the channel in the canal: eight metres of water that let the car pass dry in few places
                    void Wet(string mark, double from, double to) { double s0 = S(mark) + from, s1 = S(mark) + to; r.Zones.Add(new Zone { S0 = s0, S1 = s1, X0 = -4, X1 = 4, Surface = Surf.Water }); g.Ponds.Add(new Pond { Area = Area.Lane(r, s0, s1, 1 / 3.0, 2 / 3.0), Level = Math.Min(r.Sample(s0).P.y, r.Sample(s1).P.y) + 0.10, Depth = 0.3 }); }
                    Wet("bends", 24, 176); Wet("weir 1", 44, 150); Wet("weir 1", 196, 300); Wet("weir 2", 46, 120);

                    g.With(c =>
                    {
                        double At1(string mark, double ahead) => S(mark) + ahead; V3 On(double s0, double x) => r.Sample(s0).Point(x, 0); double Yaw(double s0) { var n = r.Sample(s0); return DM.Atan2(n.T.x, n.T.z) * DM.RAD2DEG; }
                        // on the roofs
                        c.By(r, "rooftops", 26, -10, (x, z, w) => c.Skylight(x, z, 7, 13, 2.8, w)); c.By(r, "rooftops", 34, 13, (x, z, w) => c.Skylight(x, z, 6, 10, 2.8, w)); c.By(r, "roof 2", 78, 10, (x, z, w) => c.Skylight(x, z, 7, 15, 2.8, w)); c.By(r, "roof 2", 112, -14, (x, z, w) => c.Skylight(x, z, 7, 12, 2.8, w));
                        c.By(r, "roof 3", 78, -11, (x, z, w) => c.Planter(x, z, 3.4, Plant.Cypress, 10)); c.By(r, "roof 3", 100, 13, (x, z, w) => c.Planter(x, z, 2.6, Plant.Cypress, 9)); c.By(r, "roof 3", 74, 17, (x, z, w) => c.Planter(x, z, 2.6, Plant.Cypress, 9));
                        // the pit
                        c.By(r, "pit", 98, 3, (x, z, w) => c.Pipes(x, z, w + 14)); c.By(r, "pit", 196, -6, (x, z, w) => c.Pipes(x, z, w - 20, 2)); c.By(r, "pit", 150, 21, (x, z, w) => c.Digger(x, z, w + 160, -40)); c.By(r, "pit", 60, -34, (x, z, w) => c.Digger(x, z, w + 60, 25)); c.TowerCrane(pit.x + 6, pit.z - 30, 200, 58); c.TowerCrane(pit.x - 96, pit.z + 118, 130, 66); c.Shell(pit.x + 2, pit.z + 12, 0, 6, 5, 3);
                        // the glass front and the station
                        c.Front(r, S("facade") + 26, S("station") - 14, 26, 31);
                        for (double s0 = hall0 + 10; s0 < hall1 - 4; s0 += 16) foreach (int side in new[] { -1, 1 }) { V3 q = On(s0, side * 12.5); c.Column(q.x, q.z, -1.1, 0.9); }
                        { V3 a = On(hall0 + 6, -7), e = On(hall1 - 4, 7); c.Ceiling(Math.Min(a.x, e.x), Math.Min(a.z, e.z), Math.Max(a.x, e.x), Math.Max(a.z, e.z), -1.2, 10, 2, 1.1, 30); V3 t0 = On(hall0 + 34, -1.7), t1 = On(hall0 + 126, 1.9), t2 = On(hall0 + 60, 18.5), t3 = On(hall0 + 96, -18.5); double w = Yaw(hall0 + 40); c.Tram(t0.x, t0.z, w, 2); c.Tram(t1.x, t1.z, w, 2, 0x2AA6B8); c.Tram(t2.x, t2.z, w, 3, 0x2AA6B8); c.Tram(t3.x, t3.z, w, 3); }
                        c.Jets(jet.x, jet.z, 0.05, 23, 14, 5.2, 9);
                        // the arch
                        c.By(r, "arch", 72, -4.2, (x, z, w) => c.Spire(x, z, 30, w, 3.4)); foreach (int side in new[] { -1, 1 }) for (double s0 = S("fountain") + 34; s0 < S("arch") - 6; s0 += 17) { V3 q = On(s0, side * 21); c.Plant(Plant.Cypress, q.x, q.z, 10); }
                        c.Lanterns(r, S("fountain") + 20, S("turnover") + 30, 34, 4, true, 6.5, 34); c.Lanterns(r, S("bends") - 40, S("finish") + 100, 48, 39, true, 6.5, 40); foreach (int side in new[] { -1, 1 }) c.Rim(r, S("canal") + 4, r.Length - 4, side, 36.4, 0);
                        // light on the underside of the arch: bars across the avenue, close together, and a line along each wall
                        for (int i = 0; i < 15; i++) { double s0 = S("turnover") - 66 - i * 9; V3 a = On(s0, -26), e = On(s0, 14); if (arch.Area.Has(a.x, a.z) && arch.Area.Has(e.x, e.z)) c.Neon(0.5, i % 2 == 1, a.x, top - 7.4, a.z, e.x, top - 7.4, e.z); }
                        c.Coronet(top, 26, 11, rim.ToArray(), (c0.P.x, c0.P.z, 24), (At("eaves").x, At("eaves").z, 26));
                        // bridges over the canal: a pier in the middle, one passes left or right of it
                        foreach (var q in new[] { ("bends", 214.0), ("weir 1", 172.0), ("weir 2", 136.0) }) { double s0 = At1(q.Item1, q.Item2); V3 l = On(s0, -51), k = On(s0, 51); c.Footbridge(l.x, l.z, k.x, k.z, 0.0, 2.4, On(s0, 0)); }
                        // the houses
                        Area keep = Area.Disc(jet.x, jet.z, 82).Plus(Area.Disc(pit.x, pit.z, 164)).Plus(Area.Along(r, S("station") - 40, S("lip"), 34, 34)).Plus(Area.Along(r, S("canal") - 40, r.Length, 52, 52)).Plus(arch.Area.Grow(26)).Plus(Area.Beside(r, S("facade") + 4, S("station") - 4, -1, 0, 46)); foreach (var q in roofs) keep = keep.Plus(q.Area.Grow(13)); foreach (var q in steps) keep = keep.Plus(q.Area.Grow(13));
                        c.Town(keep, 15, 38, 12);
                    });
                }
            };
        }
    }
}
