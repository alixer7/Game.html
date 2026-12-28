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
                    var g = b.Stadium(520, 385, Vista.Peaks, 2); b.Venue.Put(Side.Bowl, 148, 222).Put(Side.Stand, 330, 28).Put(Side.Open, 44, 72).Lift(262, 348, 28, 16).Lift(66, 124, 17, 14); b.Venue.Rest = Side.Bank;
                    // the peak in its bowl, the bend about the lake and the bearing at which it ends, the rotunda of the town, the edge of the run
                    const double PX = -175, PZ = 40, FX = 275, FZ = -55, End = 104, UX = 40, UZ = -126, LipX = 40, LipZ = 140, Lip = 60;
                    DM.SinCos(End * DM.DEG, out double es, out double ec); (double x, double z) Quay(double along, double out_) => (FX + es * out_ + ec * along, FZ + ec * out_ - es * along);

                    // ---- the land: a valley in the east, high ground behind the mountain, and the shoulder on which the town stands
                    g.Change((x, z, h) => 2 + 1.2 * Noise.Fbm(x / 130, z / 130, 2, 5) + 21 * DM.Smooth((-x - 150) / 200) * DM.Smooth((z + 250) / 60));
                    g.Level(Area.Poly(-352, -212, 60, -212, 60, -66, -150, -66, -352, -140), 24, 24);
                    // the mountain: a bowl round the peak, whose rim is lower where the run leaves it, and flanks of rock with ridges and gullies
                    double Rim(double a) => 80 - 8 * Between(a, 6, 96, 40);
                    // two drifts of snow lie across the bowl: a leap on the short way inside, a wave on the long one outside
                    double Drift(double a, double d) => (2.4 * Wave(a, 258, 24) + 2.1 * Wave(a, 314, 21)) * DM.Smooth((d - 60) / 14) * (1 - 0.8 * DM.Smooth((d - 84) / 34));
                    g.Change((x, z, h) =>
                    {
                        double d = Far(x, z, PX, PZ), a = Turn(x, z, PX, PZ), rim = Rim(a), foot = 236 - 46 * Between(a, 106, 204, 36); if (d > foot + 14) return h;
                        if (d < 120) return 62 + (rim - 62) * DM.Smooth((d - 46) / 94) + DM.Pow(DM.Clamp01((56 - d) / 56), 0.85) * (30 + 24 * Noise.Ridged(x / 46, z / 46, 3, 21)) + Drift(a, d);
                        // the edge wanders in and out, but not where the way crosses it
                        double calm = Math.Max(Between(a, 122, 164, 20), Between(a, 14, 76, 20)), rough = 1 - calm; d += rough * DM.Smooth((d - 120) / 30) * 11 * Noise.Fbm(x / 70, z / 70, 3, 9);
                        double bowl = 62 + (rim - 62) * DM.Smooth((d - 46) / 94) + rough * 3.5 * DM.Smooth((d - 128) / 14) * Noise.Fbm(x / 34, z / 34, 2, 13); if (d < 144) return bowl;
                        double t = DM.Clamp01((d - 144) / (foot - 144)), s = DM.Pow(1 - t, 1.55); return h + (rim - h) * s + rough * 15 * (Noise.Ridged(x / 74, z / 74, 3, 17) - 0.45) * 4 * s * (1 - s);
                    });
                    // the spur that carries the run, a trough of ice that swings to and fro like a bobsleigh track; it breaks off at the edge
                    double Run(double x) => 72 - 12 * DM.Smoother(DM.Clamp01((x + 85) / 125));
                    double Swing(double x) { DM.SinCos(DM.TAU * (x + 145) / 170, out double sn, out _); return LipZ + 4.5 * sn * DM.Smooth((x + 150) / 40) * DM.Smooth((28 - x) / 46); }
                    g.Change((x, z, h) =>
                    {
                        if (x < -150 || x > 64) return h; double m = Math.Abs(z - Swing(Math.Min(x, LipX))), q = Math.Max(0, m - 23), y = Run(Math.Min(x, LipX)) + 4.2 * DM.Smooth((m - 6.5) / 13) * DM.Smooth((x + 150) / 60) - 1.35 * q - 5 * Math.Max(0, x - LipX) + 9 * DM.Smooth(q / 16) * (Noise.Ridged(x / 40, z / 40, 3, 23) - 0.5);
                        return DM.Lerp(h, Math.Max(h, y), DM.Smooth((x + 150) / 40) * DM.Smooth((70 - m) / 20));
                    });

                    // ---- the gorge behind it: its floor leans into every bend. A rock stands in the way, then a stream crosses it behind a step
                    var gorge = new Vale(70, 255, 3, 10, 300, 4, -60, 290, 6, -130, 318, 8, -200, 290, 10, -272, 300, 12, -345, 258, 14, -392, 180, 16, -384, 95, 17.5, -424, 25, 19, -398, -48, 21, -404, -112, 23, -372, -166, 24, -318, -190, 24, -260, -190, 24);
                    const double Step = 598; double Sill(double s) => 1.3 * DM.Sq(DM.Clamp01((s - Step + 42) / 42)) * (s < Step ? 1 : 0);
                    g.Change((x, z, h) => { double y = gorge.Carve(x, z, h, 16, 52, 26, 0.32); return gorge.At(x, z, 40, out double s, out double q) ? y + Sill(s) * DM.Smooth((40 - Math.Abs(q)) / 12) : y; });

                    g.Level(Area.Poly(-316, -242, -270, -242, -270, -148, -316, -148), 24, 34);

                    // ---- the hill with the start and the way down from it
                    double Slope(double x, double z, out double q) { Axis(x, z, 330, -102, 314, out double d, out q); return 3 + 33 * (1 - DM.Smoother(DM.Clamp01((d - 14) / 190))); }
                    g.Change((x, z, h) => { double d = Far(x, z, 296, -74) + 9 * Noise.Fbm(x / 60, z / 60, 2, 31); return d > 112 ? h : Math.Max(h, 2 + 34 * (1 - DM.Smooth((d - 30) / 78))); });
                    g.Change((x, z, h) => { double y = Slope(x, z, out double q); return DM.Lerp(h, y, DM.Smooth((52 - Math.Abs(q)) / 32) * DM.Smooth((330 - x) / 40 + 1) * DM.Smooth((x - 120) / 40)); });
                    // ---- the dam that carries the bend about the lake: two swells, then it levels out towards a quay, and beyond the water the land falls away
                    g.Change((x, z, h) =>
                    {
                        double d = Far(x, z, FX, FZ), a = Turn(x, z, FX, FZ); if (d < 150 || d > 360) return h; if (a > 300) a -= 360;
                        double bank = 3 + 14 * DM.Smooth((d - 170) / 72) + (2.0 * Wave(a, 34, 17) + 2.0 * Wave(a, 70, 17)) * DM.Smooth((d - 166) / 12) * (1 - 0.8 * DM.Smooth((d - 192) / 34)), quay = 4.4 + DM.Sq(DM.Clamp01((a - End + 12) / 12));
                        double y = DM.Lerp(bank, quay, DM.Smooth((a - End + 34) / 24)), w = DM.Smooth((a + 24) / 40) * (a > End ? 0 : 1) * (1 - DM.Smooth((d - 256) / 100)); return DM.Lerp(h, Math.Max(h, y), w);
                    });
                    g.Change((x, z, h) => { Axis(x, z, FX + es * 195, FZ + ec * 195, End + 90, out double t, out double q); if (t < 0 || t > 130 || Math.Abs(q) > 70) return h; return DM.Lerp(h, 2.2 + 1.6 * (1 - DM.Smooth((t - 36) / 60)), DM.Smooth((70 - Math.Abs(q)) / 34) * DM.Smooth((130 - t) / 30)); });

                    // ---- the hall: every speed lands on its roof at the same small angle
                    double Roof(double x, double z) { double d = x - LipX, y = d < 160 ? Soft(d, 0, 0.15, 190, 53.3) : 41.6 + 0.3695 * (d - 160) - DM.Sq(d - 160) * 0.3695 * 0.3695 / 61.6; return Lip - (d > 243 ? 57 : y); }
                    var glass = g.Deck(Area.Box(116.5, LipZ, 97, 90), Roof, Surf.Grass, 1.6);
                    var hall = g.Block(Area.Box(213.5, LipZ, 97, 90), Roof, Surf.Grass).Walls(Mat.Facade);
                    g.Change((x, z, h) => x < 210 || x > 330 || Math.Abs(z - LipZ) > 70 ? h : DM.Lerp(h, Math.Max(3, Roof(x, z)), DM.Smooth((70 - Math.Abs(z - LipZ)) / 30) * DM.Smooth((330 - x) / 40)));

                    // ---- the town: an upper square with two houses in the way, and a lower one that ends in a rotunda
                    double Upper(double x, double z) => 24 + 3.6 * DM.Smooth((x + 260) / 110);
                    double Lower(double x, double z) => 24 + 0.0062 * DM.Sq(Math.Max(0, Far(x, z, UX, UZ) - 42)) * DM.Smooth((x + 20) / 60);
                    var upper = g.Block(Area.Poly(-282, -238, -92, -238, -92, -152, -282, -152), Upper, Surf.Asphalt).Look(true, 90).Walls(Mat.Facade);
                    var lower = g.Block(Area.Disc(UX, UZ, 86).Plus(Area.Poly(-92, -238, 8, -238, 40, -211.5, 40, -40.5, -12, -40.5, -12, -152, -92, -152)), Lower, Surf.Asphalt).Look(true, 90).Walls(Mat.Facade);
                    g.Block(Area.Box(-241, -211, 20, 53), 38, Surf.Asphalt).Walls(Mat.Facade); g.Block(Area.Box(-187, -171.5, 20, 38), 41, Surf.Asphalt).Walls(Mat.Facade);
                    g.Pond(Area.Round(30, UZ, 60, 50, 25, 0), 23.86, 0.28, 3, 0.12, 0.3, lower);

                    g.Paint(gorge.Strip(20, gorge.Length - 116, -25, 25).Plus(Area.Poly(-392, -146, -372, -196, -330, -222, -282, -238, -282, -152, -318, -150, -350, -132)), Surf.Dirt);
                    // ---- water: the lake with the arm one jumps over, the stream in the gorge and two pools inside its bends
                    (double x, double z) q0 = Quay(4.5, 146), q1 = Quay(4.5, 228), q2 = Quay(32, 228), q3 = Quay(32, 140);
                    g.Pond(Area.Blob(214, 78, 238, 104, 282, 108, 330, 98, 376, 72, 410, 34, 430, -14, 434, -66, 424, -118, 402, -152, 366, -186, 332, -204, 318, -188, 344, -160, 372, -122, 388, -76, 386, -30, 364, 8, 330, 34, 292, 48, 252, 52, 222, 56).Plus(Area.Poly(q0.x, q0.z, q1.x, q1.z, q2.x, q2.z, q3.x, q3.z)), 1.2, 3, 3.5, 0.35, 0.3);
                    var ford = gorge.Place(Step + 11); g.Pond(Area.Box(ford.x, ford.z, 64, 14, gorge.Yaw(Step + 11)), gorge.Y(Step + 11) - 0.25, 0.3, 3, 0.15, 0.3);
                    foreach (var (at, side) in new[] { (446.0, -14.0), (724.0, -14.0) }) { var c = gorge.Place(at, side); g.Pond(Area.Round(c.x, c.z, 13, 34, 6, gorge.Yaw(at)), gorge.Y(at) + 0.32 * side + 0.1, 0.25, 3, 0.15, 0.3); }

                    // what is mown and what is left to itself
                    g.Wild = (x, z) => { double d = Far(x, z, PX, PZ), w = DM.Smooth((252 - 46 * Between(Turn(x, z, PX, PZ), 106, 204, 36) - d) / 16); if (gorge.At(x, z, 80, out double s, out double q)) w = Math.Max(w, DM.Smooth((Math.Abs(q) - 18) / 8) * DM.Smooth((80 - Math.Abs(q)) / 14) * DM.Smooth((s - 60) / 40)); return Math.Max(w, x < 70 && x > -100 ? DM.Smooth((62 - Math.Abs(z - LipZ)) / 14) : 0); };
                    g.Paint(Area.Ring(PX, PZ, 55, 134, 172, 478), Surf.Snow); g.Paint(Area.Ring(PX, PZ, 55, 119, 118, 172), Surf.Snow); g.Paint(Area.Poly(-140, 116, LipX, 116, LipX, 164, -140, 164), Surf.Snow); g.Paint(Area.Blob(-222, 124, -196, 130, -168, 132, -140, 131, -142, 112, -172, 108, -200, 98, -226, 92, -236, 106), Surf.Ice);

                    // ---- the way
                    var r = b.Road("main", new V3(340, 36, -112), 314); r.Speed(240).Width(20).Now().Land().Edges(EdgeDef.None).Follow().Straight(14).Start().Straight(12);
                    r.Course().To(262, -30, 3).To(182, 40, 3).Do(q => q.CP().Wide(18)).To(125, 95, 2).To(104, 185, 2).To(70, 255, 2).Do(q => q.Trace().Width(28)).Along(gorge, 0, 120).Do(q => q.CP().Wide(24)).Along(gorge, 120, 400).Do(q => q.CP().Wide(24)).Along(gorge, 400, 660).Do(q => q.CP().Wide(24)).Along(gorge, 660, 880)
                        .To(-372, -164, 2).To(-326, -180, 2).To(-282, -176, 1).Do(q => q.Land(upper).Surface(Surf.Asphalt).Width(20).CP().Wide(16)).To(-241, -173, 1).To(-187, -202, 1).To(-92, -200, 0.4).End(90);
                    r.Free().Leap(215, 150); r.Land(lower).Follow().Course().To(-34, -196, 1).Do(q => q.CP().Wide(18)).To(40, UZ - 65, 1).To(UX + 65, UZ, 2).To(40, UZ + 65, 1).Do(q => q.CP().Wide(16).Launch(250)).To(-12, UZ + 65, 0.2).End(270);
                    r.Free().Body(BodyKind.Slab).Surface(Surf.Mag).Width(16).Edges(EdgeDef.Curb).Slope(62, 26).Slope(-6, 52);
                    r.Land().Surface(Surf.Snow).Width(28).Edges(EdgeDef.None).Follow().Course().To(-118, -60, 1).Do(q => q.CP().Wide(20)).To(PX, PZ - 100, 2).To(PX - 71, PZ - 71, 2).To(PX - 100, PZ, 2).To(PX - 71, PZ + 71, 2).To(PX, PZ + 100, 2).Do(q => q.CP().Wide(22).Surface(Surf.Ice).Width(20)).To(-140, Swing(-140), 2).To(-102, Swing(-102), 2).To(-60, Swing(-60), 2).To(-17, Swing(-17), 2).To(LipX, LipZ, 0.2).End(90);
                    r.Free().Leap(320, 200, 0, glass); var way = r.Land(glass).Surface(Surf.Grass).Width(30).Follow().Course().To(262, 140, 1).Do(q => q.Land().Surface(Surf.Polymer).Width(30).CP().Wide(22)).To(FX, FZ + 195, 1); for (int a = 26; a < End; a += 26) { DM.SinCos(a * DM.DEG, out double sn, out double cs); way.To(FX + 195 * sn, FZ + 195 * cs, 2); } way.To(Quay(0, 195).x, Quay(0, 195).z, 0.2).End(End + 90);
                    r.Free().Leap(370, 260); r.Land().Surface(Surf.Asphalt).Width(26).Follow().Course().To(Quay(72, 195).x, Quay(72, 195).z, 1).Do(q => q.CP().Wide(24)).To(399, -244, 2).To(316, -272, 2).To(190, -284, 2).To(80, -284, 2).Do(q => q.Finish().Wide(22)).To(-90, -284).End();
                    b.Route("main", (r, 14, r.Length));
                }
            };
        }
    }
}
