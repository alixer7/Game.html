namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// Flat out above the clouds. A cable hangs down from space on to the middle summit; the lap leaves its foot, runs round the tops of
        /// a ring of mountains and leaps back. The bends are long and wide enough for a shallow slide that is held all the way round and
        /// pays for itself with thrust. Nothing here stops a car, everything costs speed that takes a kilometre to come back.
        /// </summary>
        private static TrackInfo Skyhook()
        {
            return new TrackInfo
            {
                Id = "skyhook", Name = "Skyhook", Tagline = "Never lift", Difficulty = 4, Theme = 4, Seed = 53,
                Surfaces = new[] { "Asphalt", "Magnet", "Grass", "Polymer" },
                Design = b =>
                {
                    const double P = 262; var g = b.Country(44, 34, 3); var o = b.Open; o.Ragged = 24; o.Clouds = 186; EdgeDef none = EdgeDef.None, low = Low(), dam = EdgeDef.Quarter(13, 80, 12, Surf.Mag).With(EdgeKind.Glass, 1.4), lean = EdgeDef.Bank(52, 9, EdgeKind.Glass, 1.6);
                    LaneDef road = new LaneDef(Surf.Asphalt, 1); var plaza = g.Block(Area.Round(-30, -8, 250, 216, 54), P, Surf.Asphalt).Look(true).Walls(Mat.PanelLight); g.Level(Area.Blob(-172, -128, -128, -146, -84, -132, -30, -150, 24, -134, 72, -140, 112, -118, 124, -60, 112, -8, 122, 46, 108, 96, 62, 122, 10, 114, -40, 128, -96, 116, -148, 122, -176, 84, -170, 30, -186, -24, -172, -78), P - 0.3, 15);

                    // The station: round the foot of the cable, or straight through between its legs.
                    var r = b.Road("a", new V3(-50, P, 94), 180);
                    r.Speed(170).Width(20).Now().Land(plaza).Blend(3).Edges(none).Straight(24).Start().Straight(76);
                    r.Mark("foot").Tip("Round the foot of the cable, or through its legs").Speed(190).Turn(-180, 50).CP().Wide(30, 24).Straight(54).Super(-20, 0);
                    // A spur of rock, and nothing behind it.
                    r.Mark("spur").Speed(320).Straight(36).Land().Body(BodyKind.Slab).Edges(low).Slope(5, 460).Straight(8).Mark("lip").Jump(350, 240, 0.95, 2, 0.45, -8).Mark("summit").Width(30).Now().Speed(370).Straight(34).CP().Wide(20).Slope(-2, 500);

                    // The lesson: one clean bend, long enough to hold a slide in it.
                    r.Mark("first slide").Tip("Tap the brake, then hold the slide: it adds speed").Speed(390).Width(24).Turn(104, 150, 6, -2, 0, 0.16).CP().Wide(26);
                    // Humps, left and right in turn, along a gentle S. A car that takes one flies and turns nothing.
                    r.Mark("humps").Tip("Slip past the humps: in the air you cannot steer", 30).Speed(400).Width(22); for (int i = 0; i < 4; i++) r.Hump(20 + i * 64, 1.1, 44, i % 2 == 0 ? -0.6 : -16, i % 2 == 0 ? 16 : 0.6); r.Turn(12, 430, 3, 0).Turn(-12, 430, 3, 0).CP().Wide(20);

                    // The dam: a wall of steel holds a lake above the clouds. Posts of its sluices stand on it, to be passed above or below.
                    r.Mark("dam").Tip("Up the dam: choose your height before the posts", 60).Speed(400).Width(15).Edges(dam, none); double da = r.Length; r.Turn(134, 112, 0, -1, 0, 0.22).Edges(none).CP().Wide(18); b.Pillar(r, da + 160, -7.5 - 7.5, 1.1, 5); b.Pillar(r, da + 245, -7.5 - 20.5, 1.1, 5);
                    r.Mark("shoulder").Speed(390).Width(22).Turn(-62, 140, 5, 5);
                    // The gorge: its edge lies behind the bend. Who still slides there lands across the road.
                    r.Mark("gorge").Tip("Straighten up before the jump", 60).Speed(380).Slope(4, 460).Straight(16).Mark("gorge lip").Jump(400, 280, 0.85, 2, 0.45, -8).Mark("beyond").Width(30).Now().Straight(44).Slope(-2, 600).CP().Wide(22);

                    // Hanging gardens: a wide way round, and a short one through gaps in the hedges.
                    r.Mark("gardens").Speed(410).Width(22).Turn(62, 180, 4, -2).Turn(-22, 190, 3, -2).CP().Wide(24).Turn(64, 160, 5, 0);
                    // The corkscrew carries the road over to the last summits.
                    r.Mark("corkscrew").Speed(410).Width(14).Edges(EdgeDef.Glass).Carried().Straight(20).Dish(1).Barrel(254, 7, 1).Mark("cork end").Dish(0).Straight(20).Carried(false).CP().Edges(none);
                    // Needle: a ridge thirteen metres wide with the clouds on both sides.
                    r.Mark("needle").Speed(420).Width(13).Turn(-16, 200, 3, 2).Turn(30, 200, 4, 0).Turn(-14, 200, 3, 1).CP().Wide(12);
                    // Hook: polymer in a hollow of the rock. It closes, then snaps to the other side on asphalt.
                    r.Mark("hook").Tip("The bend closes: start wide").Speed(410).Width(20).Edges(lean, low).Surface(Surf.Polymer).Compound(6, -1, 40, 50, 190, 62, 142).Fold(low, low).Surface(Surf.Asphalt).Straight(10).Edges(low).CP().Wide(20).Turn(-46, 134, 5, 4);
                    // Home: up to the last edge, over the clouds, and down between the lamps of the station.
                    r.Mark("home").Speed(390).Width(22).Turn(138, 128, 7, 6).Slope(4, 420).Straight(14).Mark("last lip").Jump(390, 270, 0.8, 2, 0.45, -7).Mark("landing").Width(30).Now().Straight(26).CP().Wide(20).To(new Pose(new V3(-150, P, -85), Qd.AxisAngle(V3.Up, 90 * DM.DEG)), 1).Land(plaza).Blend(3).Edges(none).Mark("finish").Finish().Wide(20).Straight(190);

                    double S(string mark) => r.MarkS(mark); V3 At(string mark, double ahead = 0) => r.Sample(S(mark) + ahead).P;
                    // where the mountains fall away: below the jumps, below the corkscrew, inside the dam and on both sides of the needle
                    void Gulf(string from, double after, string to, double before, double half) { V3 p = At(from, after), q = At(to, -before); double dx = q.x - p.x, dz = q.z - p.z, l = System.Math.Sqrt(dx * dx + dz * dz); o.Chasm(Area.Box((p.x + q.x) * 0.5, (p.z + q.z) * 0.5, half * 2, l, DM.Atan2(dx, dz) / DM.DEG), 120, 12); }
                    Gulf("lip", 3, "summit", 3, 130); Gulf("gorge lip", 3, "beyond", 3, 130); Gulf("last lip", 3, "landing", 3, 130); Gulf("corkscrew", 10, "cork end", -10, 120);
                    o.Shelf(r, S("dam"), S("shoulder"), -1, 66, 12).Drop(r, S("dam") + 60, S("shoulder") - 20, 1, 7, 14); foreach (int side in new[] { -1, 1 }) o.Drop(r, S("needle") + 10, S("hook") - 20, side, 4, 16);
                    b.Route("main", (r, 24, -1));

                    g.With(s =>
                    {
                        s.Tether(3, -19, 27, 74); s.Hoop(r, "lip", 40, 34); s.Hoop(r, "gorge lip", 34, 34); s.Hoop(r, "last lip", 34, 34); s.Hoop(r, "corkscrew", 104, 27); s.Hoop(r, "corkscrew", 192, 27);
                    });
                }
            };
        }
    }
}
