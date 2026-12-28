using System;

namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// Once through a whole country that is a single mountain. From a hill in a lake through the great hall, up the red gorge behind
        /// the mountain, through the town on its shoulder, straight up the cliff on magnets, round the peak in snow and ice and down the
        /// run to the edge: from there the roof of the hall, which one drove below at the beginning, falls away exactly like the flight.
        /// What the mountain took on the way up it gives back in the bend about the lake.
        /// </summary>
        private static TrackInfo GrandTour()
        {
            return new TrackInfo
            {
                Id = "grand-tour", Name = "Grand Tour", Tagline = "From the lake to the ice and back in one minute", Difficulty = 5, Grounds = true, Theme = 14, Seed = 431, Accent = 0xE8308C, Accent2 = 0x21B7FF, Surfaces = new[] { "Asphalt", "Dirt", "Magnet", "Snow", "Ice", "Grass", "Plastic" },
                Design = b =>
                {
                    var g = b.Stadium(520, 385, Vista.Peaks, 2); b.Venue.Put(Side.Bowl, 148, 222).Put(Side.Stand, 330, 28).Put(Side.Open, 44, 72).Lift(262, 348, 28, 16).Lift(66, 138, 17, 14); b.Venue.Rest = Side.Bank;
                    // the peak in its bowl, the bend about the lake and the bearing at which it ends, the rotunda of the town, the edge of the run
                    const double PX = -175, PZ = 40, FX = 275, FZ = -55, End = 104, UX = 40, UZ = -122, LipX = 40, LipZ = 140, Lip = 60;
                    DM.SinCos(End * DM.DEG, out double es, out double ec); (double x, double z) Quay(double along, double out_) => (FX + es * out_ + ec * along, FZ + ec * out_ - es * along);

                    // ---- the land: a valley in the east, high ground behind the mountain, and the shoulder on which the town stands
                    g.Change((x, z, h) => 2 + 1.2 * Noise.Fbm(x / 130, z / 130, 2, 5) + 21 * DM.Smooth((-x - 150) / 200) * DM.Smooth((z + 250) / 60));
                    g.Level(Area.Poly(-352, -212, -64, -212, -64, -176, 14, -176, 14, -54, -150, -54, -352, -140), 24, 24);
                    // the mountain: a bowl round the peak, whose rim is lower where the run leaves it, and flanks of rock with ridges and gullies
                    double Rim(double a) => 90 - 20 * Between(a, 6, 96, 40) - 10 * Between(a, 104, 158, 46);
                    // it grows steeper towards the outside, so the long way round is also the fast one, and rises a little on the way round
                    double Bowl(double d, double a) { double deep = 62 + 4.5 * Between(a, 268, 40, 110); return deep + (Rim(a) - deep) * (DM.Sq(Math.Max(0, Math.Min(d, 146) - 46) / 90) - 0.23 * DM.Smooth((d - 130) / 16)); }
                    // two drifts of snow lie across the bowl: a leap on the short way inside, a wave on the long one outside
                    double Drift(double a, double d) => (2.4 * Wave(a, 258, 24) + 2.1 * Wave(a, 314, 21)) * DM.Smooth((d - 60) / 14) * (1 - 0.8 * DM.Smooth((d - 84) / 34));
                    g.Change((x, z, h) =>
                    {
                        double d = Far(x, z, PX, PZ), a = Turn(x, z, PX, PZ), rim = Rim(a), foot = 236 - 46 * Between(a, 106, 204, 36); if (d > foot + 14) return h;
                        if (d < 120) return Bowl(d, a) + DM.Pow(DM.Clamp01((56 - d) / 56), 0.85) * (30 + 24 * Noise.Ridged(x / 46, z / 46, 3, 21)) + Drift(a, d);
                        // the edge wanders in and out, but not where the way crosses it
                        double calm = Math.Max(Between(a, 122, 164, 20), Between(a, 14, 76, 20)), rough = 1 - calm; d += rough * DM.Smooth((d - 120) / 30) * 11 * Noise.Fbm(x / 70, z / 70, 3, 9);
                        double bowl = Bowl(d, a) + rough * 3.5 * DM.Smooth((d - 128) / 14) * Noise.Fbm(x / 34, z / 34, 2, 13); if (d < 144) return bowl;
                        double t = DM.Clamp01((d - 144) / (foot - 144)), s = DM.Pow(1 - t, 1.55); return h + (rim - h) * s + rough * 15 * (Noise.Ridged(x / 74, z / 74, 3, 17) - 0.45) * 4 * s * (1 - s);
                    });
                    // the spur that carries the run, a trough of ice that swings to and fro like a bobsleigh track; it breaks off at the edge
                    double Run(double x) => 70 - 10 * DM.Smoother(DM.Clamp01((x + 100) / 140));
                    double Swing(double x) { DM.SinCos(DM.TAU * (x + 145) / 170, out double sn, out _); return LipZ + 4.5 * sn * DM.Smooth((x + 150) / 40) * DM.Smooth((28 - x) / 46); }
                    g.Change((x, z, h) =>
                    {
                        if (x < -150 || x > 64) return h; double m = Math.Abs(z - Swing(Math.Min(x, LipX))), q = Math.Max(0, m - 23), y = Run(Math.Min(x, LipX)) + 4.2 * DM.Smooth((m - 6.5) / 13) * DM.Smooth((x + 150) / 60) - 1.35 * q - 5 * Math.Max(0, x - LipX) + 9 * DM.Smooth(q / 16) * (Noise.Ridged(x / 40, z / 40, 3, 23) - 0.5);
                        return DM.Lerp(h, Math.Max(h, y), DM.Smooth((x + 150) / 40) * DM.Smooth((70 - m) / 20));
                    });

                    // ---- the gorge behind it: its floor leans into every bend. A rock stands in the way, then a stream crosses it behind a step
                    var gorge = new Vale(70, 255, 3, 40.8, 279.2, 3.2, 5.9, 293.9, 3.6, -31.7, 298, 4.3, -70.6, 295.4, 5.1, -108.8, 298.7, 6.1, -146.1, 306.4, 7, -184, 305.2, 8.1, -220.4, 294.5, 9.1, -254.7, 277.7, 10.1, -291.8, 268.5, 11.2, -331.5, 263.7, 12.2, -366.6, 249.5, 13.2, -396.4, 226.1, 14.1, -418.6, 195.4, 15, -431.3, 159.7, 15.8, -433.8, 122, 16.5, -432.4, 82.2, 17.3, -429.2, 43.8, 18.1, -422.6, 6.5, 18.9, -423.7, -31.1, 19.8, -421.2, -68.8, 20.7, -408.7, -104.6, 21.7, -385.8, -137.1, 22.5, -356.3, -160.9, 23.2, -321.5, -175.9, 23.8, -284, -181, 24).Calm(64);
                    const double Step = 634; const double Tilt = 40; double Sill(double s) => 1.3 * DM.Sq(DM.Clamp01((s - Step + 42) / 42)) * (s < Step ? 1 : 0);
                    g.Change((x, z, h) => { if (!gorge.At(x, z, 54, out double s, out double q)) return h; return gorge.Carve(x, z, h, 17, 54, Tilt, 0.26) + (Sill(s) + 1.2 * (Crest(s, 192, 40) + Crest(s, 318, 40))) * DM.Smooth((40 - Math.Abs(q)) / 12); });

                    g.Level(Area.Poly(-304, -214, -270, -214, -270, -150, -304, -150), 24, 24);

                    // ---- the hill with the start and the way down from it
                    double Slope(double x, double z, out double q) { Axis(x, z, 330, -102, 314, out double d, out q); return 3 + 33 * (1 - DM.Smoother(DM.Clamp01((d - 14) / 190))); }
                    g.Change((x, z, h) => { double d = Far(x, z, 296, -74) + 9 * Noise.Fbm(x / 60, z / 60, 2, 31); return d > 112 ? h : Math.Max(h, 2 + 34 * (1 - DM.Smooth((d - 30) / 78))); });
                    g.Change((x, z, h) => { double y = Slope(x, z, out double q); return DM.Lerp(h, y, DM.Smooth((60 - Math.Abs(q)) / 34) * DM.Smooth((330 - x) / 40 + 1) * DM.Smooth((x - 120) / 40)); });
                    (double x, double z) Down(double along, double right) { DM.SinCos(314 * DM.DEG, out double sn, out double cs); return (340 + sn * along + cs * right, -112 + cs * along - sn * right); }
                    // ---- the dam that carries the bend about the lake: two swells, and in the middle of the bend the water breaks through it. It goes on beyond with
                    // the same bank, a little lower, and carries the last bend, too
                    g.Change((x, z, h) =>
                    {
                        double d = Far(x, z, FX, FZ), a = Turn(x, z, FX, FZ); if (d < 150 || d > 360) return h; if (a > 300) a -= 360;
                        double bank = 3 + 14 * DM.Smooth((d - 170) / 72) + (2.0 * Wave(a, 34, 17) + 2.0 * Wave(a, 70, 17)) * DM.Smooth((d - 166) / 12) * (1 - 0.8 * DM.Smooth((d - 192) / 34));
                        double y = bank + DM.Sq(DM.Clamp01((a - End + 12) / 12)), w = DM.Smooth((a + 24) / 40) * (a > End ? 0 : 1) * (1 - DM.Smooth((d - 256) / 100)); return DM.Lerp(h, Math.Max(h, y), w);
                    });
                    var home = new Vale(464.2, -102.2, 2, 455.5, -137.1, 2, 446.8, -172.1, 2, 432.6, -209, 2, 410, -241.5, 2, 381.8, -268.5, 2, 341.1, -289.2, 2, 296.6, -296.2, 2, 240, -296.2, 2, 150, -296, 2);
                    g.Change((x, z, h) =>
                    {
                        if (!home.At(x, z, 110, out double s, out double q) || s < 0.5 || s > home.Length - 0.5) return h; double keep = 1 - DM.Smooth((s - 252) / 84);
                        double y = 2 + 14 * DM.Smooth((25 - q) / 72) * (1 - 0.3 * DM.Smooth((s - 36) / 80)) * keep; return DM.Lerp(h, y, DM.Smooth((q < 0 ? 100 + q : 76 - q) / 34) * DM.Smooth((home.Length - s) / 60));
                    });

                    // ---- the hall: every speed lands on its roof at the same small angle
                    double Roof(double x, double z) { double d = x - LipX, y = d < 160 ? Soft(d, 0, 0.15, 190, 53.3) : 41.6 + 0.3695 * (d - 160) - DM.Sq(d - 160) * 0.3695 * 0.3695 / 61.6; return Lip - (d > 243 ? 57 : y); }
                    var glass = g.Deck(Area.Box(116.5, LipZ, 97, 90), Roof, Surf.Grass, 1.6);
                    var hall = g.Block(Area.Box(213.5, LipZ, 97, 90), Roof, Surf.Grass).Walls(Mat.Facade);
                    g.Change((x, z, h) => x < 210 || x > 330 || Math.Abs(z - LipZ) > 70 ? h : DM.Lerp(h, Math.Max(3, Roof(x, z)), DM.Smooth((70 - Math.Abs(z - LipZ)) / 30) * DM.Smooth((330 - x) / 40)));

                    // ---- the town: an upper square with two houses in the way, and a lower one that ends in a rotunda
                    double Upper(double x, double z) => 24 + 3.6 * DM.Smooth((x + 260) / 110);
                    double Lower(double x, double z) => 24 + 0.0062 * DM.Sq(Math.Max(0, Far(x, z, UX, UZ) - 50)) * DM.Smooth((x + 20) / 60);
                    var upper = g.Block(Area.Poly(-282, -238, -92, -238, -92, -152, -282, -152), Upper, Surf.Asphalt).Look(true, 90).Walls(Mat.Facade);
                    var lower = g.Block(Area.Disc(UX, UZ, 97).Plus(Area.Poly(-92, -238, -2, -238, 40, -218.5, 40, -25.5, 4, -25.5, 4, -152, -92, -152)), Lower, Surf.Asphalt).Look(true, 90).Walls(Mat.Facade);
                    g.Block(Area.Box(-241, -213, 20, 49), 38, Surf.Asphalt).Walls(Mat.Facade); g.Block(Area.Box(-154, -172.5, 20, 40), 41, Surf.Asphalt).Walls(Mat.Facade);
                    g.Pond(Area.Round(30, UZ, 74, 64, 32, 0), 23.86, 0.28, 3, 0.12, 0.3, lower);

                    g.Paint(gorge.Strip(20, gorge.Length - 30, -25, 25), Surf.Dirt); g.Paint(home.Strip(30, 78, -15, 15), Surf.Asphalt);
                    // ---- water: the lake with the arm one jumps over, the stream in the gorge and two pools inside its bends
                    (double x, double z) q0 = Quay(4.5, 146), q1 = Quay(4.5, 228), q2 = Quay(32, 228), q3 = Quay(32, 140);
                    g.Pond(Area.Blob(214, 78, 238, 104, 282, 108, 330, 98, 376, 72, 410, 34, 430, -14, 434, -66, 424, -118, 402, -152, 366, -186, 332, -204, 318, -188, 344, -160, 372, -122, 388, -76, 386, -30, 364, 8, 330, 34, 292, 48, 252, 52, 222, 56).Plus(Area.Poly(q0.x, q0.z, q1.x, q1.z, q2.x, q2.z, q3.x, q3.z)), 1.2, 3, 3.5, 0.35, 0.3);
                    var ford = gorge.Place(Step + 11); g.Pond(Area.Box(ford.x, ford.z, 76, 14, gorge.Yaw(Step + 11)), gorge.Y(Step + 11) - 0.25, 0.3, 3, 0.15, 0.3);
                    foreach (var (at, side) in new[] { (500.0, -15.0), (728.0, 15.0), (880.0, -15.0) }) { var c = gorge.Place(at, side); g.Pond(Area.Round(c.x, c.z, 13, 34, 6, gorge.Yaw(at)), gorge.Y(at) - Math.Min(0.26, Tilt * Math.Abs(gorge.Bend(at))) * Math.Abs(side) + 0.1, 0.25, 3, 0.15, 0.3); }

                    // what is mown and what is left to itself
                    g.Wild = (x, z) => { double d = Far(x, z, PX, PZ), w = DM.Smooth((252 - 46 * Between(Turn(x, z, PX, PZ), 106, 204, 36) - d) / 16); if (gorge.At(x, z, 80, out double s, out double q)) w = Math.Max(w, DM.Smooth((Math.Abs(q) - 18) / 8) * DM.Smooth((80 - Math.Abs(q)) / 14) * DM.Smooth((s - 60) / 40)); return Math.Max(w, x < 70 && x > -100 ? DM.Smooth((62 - Math.Abs(z - LipZ)) / 14) : 0); };
                    g.Paint(Area.Ring(PX, PZ, 55, 134, 172, 478), Surf.Snow); g.Paint(Area.Ring(PX, PZ, 55, 119, 118, 172), Surf.Snow); g.Paint(Area.Poly(-140, 116, LipX, 116, LipX, 164, -140, 164), Surf.Snow); g.Paint(Area.Blob(-222, 124, -196, 130, -168, 132, -140, 131, -142, 112, -172, 108, -200, 98, -226, 92, -236, 106), Surf.Ice);

                    // ---- the way
                    var r = b.Road("main", new V3(340, 36, -112), 314); r.Speed(240).Width(20).Now().Land().Edges(EdgeDef.None).Follow().Straight(14).Start().Straight(12);
                    r.Course().To(Down(72, 7).x, Down(72, 7).z, 2).To(Down(140, -7).x, Down(140, -7).z, 2).To(182, 40, 2).Do(q => q.CP().Wide(30)).To(125, 95, 2).To(104, 185, 2).To(70, 255, 2).Do(q => q.Trace().Width(42)).Along(gorge, 0, 150).Do(q => q.CP().Wide(30)).Along(gorge, 150, 420).Do(q => q.CP().Wide(24)).Along(gorge, 420, 700).Do(q => q.CP().Wide(38)).Along(gorge, 700, 930).Do(q => q.CP().Wide(24)).Along(gorge, 930, 972).To(-282, -181, 1).Do(q => q.Land(upper).Surface(Surf.Asphalt).Width(20).Now().Width(15)).To(-241, -176, 1).Do(q => q.Width(15)).To(-154, -202, 1).To(-92, -201, 0.4).End(90);
                    r.Free().Leap(215, 150); r.Land(lower).Follow().Course().To(-34, -196, 1).Do(q => q.CP().Wide(30)).To(40, UZ - 76, 1).To(UX + 76, UZ, 2).To(40, UZ + 76, 1).Do(q => q.CP().Wide(16).Launch(250)).To(4, UZ + 76, 0.2).End(270);
                    r.Free().Body(BodyKind.Slab).Surface(Surf.Mag).Width(22).Now().Edges(EdgeDef.Curb).Slope(45.5, 27).Slope(-4, 85);
                    r.Land().Surface(Surf.Snow).Width(28).Edges(EdgeDef.None).Follow().Course().To(-140, -50, 1).Do(q => q.CP().Wide(20)).To(PX, PZ - 100, 2).To(PX - 71, PZ - 71, 2).To(PX - 100, PZ, 2).To(PX - 71, PZ + 71, 2).To(PX, PZ + 100, 2).Do(q => q.CP().Wide(22).Surface(Surf.Ice).Width(20)).To(-140, Swing(-140), 2).To(-102, Swing(-102), 2).To(-60, Swing(-60), 2).To(-17, Swing(-17), 2).To(LipX, LipZ, 0.2).End(90);
                    r.Free().Leap(320, 200, 0, glass); var way = r.Land(glass).Surface(Surf.Grass).Width(30).Follow().Course().To(262, 140, 1).Do(q => q.Land().Surface(Surf.Polymer).Width(30).CP().Wide(30, 29)).To(FX, FZ + 195, 1); for (int a = 26; a < End; a += 26) { DM.SinCos(a * DM.DEG, out double sn, out double cs); way.To(FX + 195 * sn, FZ + 195 * cs, 2); } way.To(Quay(0, 195).x, Quay(0, 195).z, 0.2).End(End + 90);
                    r.Free().Leap(385, 270); r.Land().Surface(Surf.Asphalt).Width(26).Follow().Course().Along(home, 74, 104).Do(q => q.CP().Wide(24)).Along(home, 104, 330).To(156, -296, 2).Do(q => q.Finish().Wide(22, 30)).To(-60, -296).End();
                    b.Route("main", (r, 14, r.Length));

                    g.With(s =>
                    {
                        // the cable car shows at the start already where the tour will lead
                        s.Cableway(322, -62, 9, PX + 6, PZ - 4, 9, 14, 5); s.Spire(PX - 5, PZ + 5, 44, 200, 6);
                        // the hall: its roof of grass rests on columns that stand beside the way, never in it
                        foreach (double x in new[] { 74.0, 118, 160 }) foreach (double z in new[] { 101.0, 140, 179 }) if (s.Clear(x, z, 3)) s.Column(x, z, Roof(x, z) - 1.6, 1.5);
                        for (int k = 0; k < 3; k++) s.Lamps(76 + k * 34, 98, 76 + k * 34, 182, Roof(76 + k * 34, 140) - 2.2, 1);
                        // the town: gardens on the roofs, a ring in the pool of the rotunda, light on the rim
                        s.Skylight(-241, -222, 12, 14, 2.4); s.Skylight(-154, -166, 12, 14, 2.4); s.Ring(30, UZ, 90, 11, 2.5, 1.5);
                        // the gate of the gorge, and a rock behind it that parts the way: left is short, right is wide
                        var mouth = gorge.Place(26); s.RockGate(mouth.x, mouth.z, gorge.Yaw(26), 62, 21); var rock = gorge.Place(124, 2.5); s.Rock(rock.x, rock.z, 5.2, 9); s.Rock(rock.x - 3, rock.z + 4, 3.4, 5);
                        // the slalom on the hill with the start
                        var g0 = Down(72, -6); var g1 = Down(140, 7); s.Planter(g0.x, g0.z, 3.6, Plant.Fir, 9); s.Planter(g1.x, g1.z, 3.6, Plant.Fir, 9);
                        // woods up to the snow, huts at the way
                        s.Wood(Plant.Fir, Area.Ring(PX, PZ, 172, 262, 196, 372), 13, 9, 16, 0, 50); s.Wood(Plant.Fir, Area.Ring(PX, PZ, 172, 226, 60, 128), 13, 8, 14, 0, 46); s.Wood(Plant.Fir, gorge.Strip(60, 600, 30, 54), 13, 9, 15); s.Wood(Plant.Fir, gorge.Strip(690, 980, 30, 60), 14, 9, 15);
                        s.Wood(Plant.Fir, Area.Poly(150, 210, 210, 300, 330, 260, 400, 180, 330, 192, 230, 206), 14, 9, 16); s.Wood(Plant.Fir, Area.Ring(296, -74, 44, 104, 330, 480), 13, 8, 14); s.Wood(Plant.Fir, Area.Poly(150, -230, 330, -226, 280, -160, 200, -120, 150, -150), 14, 9, 16);
                        s.Hut(-352, 196, 96, 13); s.Hut(-138, 98, 200, 12); s.Hut(150, 14, 220, 13);
                        // stakes along the way through the snow
                        for (int a = 164; a <= 356; a += 12) { DM.SinCos(a * DM.DEG, out double sn, out double cs); s.Stake(PX + 121 * sn, PZ + 121 * cs, (a / 12 & 1) == 0); if (a < 312) s.Stake(PX + 74 * sn, PZ + 74 * cs, (a / 12 & 1) == 0); }
                    });
                }
            };
        }
    }
}
