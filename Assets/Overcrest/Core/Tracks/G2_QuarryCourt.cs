using System;

namespace Overcrest.Core
{
    public static partial class Campaign
    {
        /// <summary>
        /// A stone quarry that has become a stadium. Its three levels stay what they were: the road runs along the upper cut, drops
        /// off its edge onto the middle one, sweeps round the dirt at the foot of the rock and drops again into the court. What the
        /// falls give in speed, the banked bowl at the bottom keeps, and one ramp brings it all back up to the finish.
        /// </summary>
        private static TrackInfo QuarryCourt()
        {
            return new TrackInfo
            {
                Id = "quarry-court", Name = "Quarry Court", Tagline = "Down through the levels of an old quarry", Difficulty = 1, Grounds = true, Theme = 7, Seed = 23, Surfaces = new[] { "Asphalt", "Dirt", "Grass" },
                Design = b =>
                {
                    var g = b.Stadium(310, 250, Vista.Terraces); b.Venue.Put(Side.Rock, 262, 86).Put(Side.Open, 86, 146).Put(Side.Stand, 146, 212); b.Venue.Rest = Side.Bank;
                    // The court: a bowl of dirt that rises to the south-west, as high as a house at the wall. Two waves run down its side.
                    g.Change((x, z, h) => { double dx = x + 150, dz = z + 88, d = Math.Sqrt(dx * dx + dz * dz), a = DM.Clamp01((d - 60) / 78), side = DM.Smooth((-dx - dz * 0.6 + 70) / 100); return h + 22 * a * a * side; });
                    g.Ridge(-196, -66, -296, -48, 27, 1.5).Ridge(-190, -132, -250, -212, 27, 1.7);
                    // the south: a hollow with a pond in front of the stand, then the wave that throws the cars towards the open side
                    g.Pond(Area.Blob(-6, -226, 44, -224, 52, -196, 20, -186, -10, -200), -1.0, 1.4, 14); g.Ridge(106, -236, 122, -96, 46, 7.4).Hill(262, -186, 80, 70, 8);
                    // where the second fall ends, the ground comes up to meet it
                    g.Level(Area.Round(-14, 16, 108, 54, 8), (x, z) => 5.4 * DM.Smooth((x + 74) / 112), 22);
                    g.Paint(Area.Disc(-150, -88, 126), Surf.Dirt); g.Paint(Area.Round(-14, 16, 112, 56, 10), Surf.Dirt);
                    // middle level: dirt, banked along the rock in the east
                    var mid = g.Block(Area.Poly(-330, 262, -330, 46, 40, 46, 40, -14, 330, -14, 330, 262), (x, z) =>
                    {
                        double dx = x - 184, dz = z - 98, d = Math.Sqrt(dx * dx + dz * dz), a = DM.Clamp01((d - 46) / 64), side = DM.Smooth((dx + 46) / 70); return 10 + 11 * a * a * side + 4 * DM.Smooth((158 - x) / 96) * DM.Smooth((z - 112) / 20) + 1.3 * DM.Exp(-DM.Sq((dz + 0.35 * dx) / 13)) * DM.Smooth((dx - 20) / 30);
                    }, Surf.Dirt).Walls(Mat.Rock);
                    var top = g.Block(Area.Poly(-330, 262, -330, 100, -190, 100, -130, 138, 60, 138, 60, 262), 20, Surf.Asphalt).Look(true).Walls(Mat.Rock);

                    var r = b.Road("main", new V3(-272, 20, 134), 60); r.Speed(220).Width(20).Now().Land(top).Edges(EdgeDef.None).Follow().Straight(18).Start().Straight(30);
                    r.Course().To(-184, 178, 1).Do(q => q.Mark("a")).To(-106, 164, 1).Do(q => q.Mark("b")).To(-28, 192, 1).Do(q => q.Mark("c").Tip("The drops give you speed: leave the edge straight", 40)).To(60, 184).End();
                    r.Free().Leap(230, 150); r.Land(mid).Surface(Surf.Dirt).Width(26).Follow().Course().To(144, 182, 2).Do(q => q.CP().Wide(38).Tip("On dirt, start the slide before the bend", 20)).To(212, 174, 4).To(266, 100, 4).To(200, 24, 4).To(138, 6, 2).Do(q => q.Mark("d").CP().Wide(18, 38)).To(88, 26, 2).Do(q => q.Mark("e")).To(40, 18).End();
                    r.Free().Leap(250, 170); r.Land().Follow().Course().To(-84, 26, 3).To(-150, 16, 5).Do(q => q.CP().Wide(30, 29).Tip("The rising ground holds a fast car", 10)).To(-252, -86, 4).To(-156, -190, 4).To(-96, -200, 3).Do(q => q.CP().Wide(26, 34).Surface(Surf.Asphalt).Width(20)).To(-40, -186, 2).Tip("Over the wave, or round its left end").To(16, -168, 2).Do(q => q.Mark("f")).To(66, -184, 2)
                        .Do(q => q.Mark("g").Surface(Surf.Grass).Width(30)).To(120, -190, 2).To(196, -168, 3).Do(q => q.Finish().Wide(30, 24)).To(262, -116, 3).To(280, -60).End();
                    b.Route("main", (r, 18, r.Length));
                    g.With(s =>
                    {
                        // blocks that wait for their transport: right of the first, left of the second, right of the third
                        s.By(r, "a", 4, 19, (x, z, w) => { s.Stone(x, z, 13, 9, 7, w + 8); s.Stone(x + 1, z, 8, 7, 5, w + 30, 7); }); s.By(r, "b", 4, -19, (x, z, w) => { s.Stone(x, z, 14, 10, 6, w - 10); s.Stone(x - 1, z + 1, 9, 6, 5, w + 14, 6); }); s.By(r, "c", 2, 19, (x, z, w) => { s.Stone(x, z, 12, 9, 8, w + 5); s.Stone(x, z - 1, 7, 7, 4, w + 40, 8); });
                        s.Arch(57, 186, 96, 84, 34); s.Stone(-60, 226, 14, 8, 5, 10); s.Stone(-210, 214, 9, 9, 6, 40); s.Stone(4, 224, 8, 10, 9, 5);
                        // the heart of the middle level: what is left of the rock they cut
                        s.Stone(182, 98, 30, 24, 10, 14); s.Stone(185, 99, 19, 15, 8, 22, 10); s.Stone(183, 98, 10, 9, 7, 5, 18); s.Stone(142, 78, 10, 7, 5, 60); s.Stone(224, 124, 8, 8, 6, 30);
                        s.By(r, "d", 0, -21, (x, z, w) => s.Stone(x, z, 12, 8, 5, w)); s.By(r, "e", 0, 18, (x, z, w) => { s.Stone(x, z, 12, 9, 6, w + 12); s.Stone(x, z, 7, 6, 5, w + 40, 6); });
                        s.Derrick(-70, 74, 150, 36, 30); s.Derrick(-220, 72, 40, 28, 24); for (int i = 0; i < 7; i++) s.Stone(-180 + i * 16, 66 + (i * 5 % 3) * 6, 7, 5, 3.2 + i % 3, i * 23);
                        s.Stone(-150, -88, 24, 24, 8, 20); s.Stone(-151, -87, 15, 15, 7, 36, 8); s.Spire(-150.5, -87.5, 36, 90, 7);
                        // the wave is framed by boulders: over it, or round its north end
                        s.Rock(112, -132, 6, 7); s.Rock(124, -122, 4, 5); s.Rock(108, -228, 6, 7); s.Rock(24, -138, 6, 7); s.Rock(36, -146, 3, 4); s.Rock(196, -60, 7, 8); s.Rock(208, -52, 4, 5);
                        s.Grove(Plant.Pine, Area.Blob(40, -90, 110, -80, 180, -40, 120, -30, 50, -40), 19, 7, 11);
                    });
                }
            };
        }
    }
}
