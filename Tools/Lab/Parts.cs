using System;
using Overcrest.Core;

namespace Overcrest.Lab
{
    /// <summary>One of every road component, in a row, for pictures and for driving tests.</summary>
    public static class Parts
    {
        public static TrackInfo Ground() => new TrackInfo
        {
            Id = "parts", Name = "Parts", Theme = 5,
            Design = b =>
            {
                var r = b.Road("main", new V3(0, 60, 0), 0); var bank = EdgeDef.Bank();
                r.Edges(bank).Width(11).Now().Straight(20).Start().Straight(60);
                r.Mark("bend").Turn(90, 60, 4).Straight(30).CP();
                r.Mark("rollers").Rollers(10, 6, 0.55, 14).Straight(110);
                r.Mark("moguls").Width(18).Straight(20).Moguls(10, 4, 0.8, 24, 4.5).Straight(120).CP();
                r.Mark("twist").Twist(10, 3, 0.9, 40).Straight(140);
                r.Mark("teeth").Teeth(10, 4, 0.8, 16).Straight(90).CP();
                r.Mark("ridge").Ridge(10, 70, 0, 7, 1.1).Straight(90);
                r.Mark("deck").Body(BodyKind.Deck).Edges(EdgeDef.Open).Lanes(new LaneDef(Surf.Asphalt, 1, true)).Width(28).Now();
                r.Hole(30, 24, -14, -2).Hole(70, 20, 3, 14).Hole(110, 14, -5, 5).Patch(140, 24, -14, 0, Surf.Ice).Patch(140, 24, 0, 14, Surf.Dirt).Straight(180).CP();
                r.Mark("wall").Width(12).Now().Lanes(new LaneDef(Surf.Asphalt, 1)).Edges(EdgeDef.Quarter(6, 90, 5, Surf.Asphalt).Look(true), EdgeDef.Rail).Straight(60).Hole(20, 40, -6, 6).Straight(120).CP();
                r.Mark("rims").Body(BodyKind.Slab).Edges(EdgeDef.Bank(35, 4, EdgeKind.Rail), EdgeDef.Bank(25, 3, EdgeKind.Wall, 1.2)).Straight(40).Turn(-120, 50, 8).Straight(40);
                r.Edges(EdgeDef.Bank(40, 4.5, EdgeKind.Glass, 2.2), EdgeDef.Bank(30, 3.4, EdgeKind.Open)).Surface(Surf.Dirt).Straight(30).Turn(100, 60, 6).Straight(40);
                r.Edges(EdgeDef.Bank()).Surface(Surf.Asphalt).Width(16);
                r.Mark("pillars").Straight(200).CP(); double p = r.MarkS("pillars"); for (int i = 0; i < 5; i++) b.Pillar(r, p + 40 + i * 32, (i & 1) == 0 ? -2.5 : 2.5, 0.9, 5, (i & 1) == 0 ? 1 : -1);
                r.Mark("cubes").Straight(200).CP(); p = r.MarkS("cubes"); b.Cube(r, p + 40, -3, 2.4, 12, 1); b.Cube(r, p + 75, 3.2, 2.4, -10, -1); b.Cube(r, p + 110, -4.5); b.Cube(r, p + 110, 4.5); b.Cube(r, p + 150, 0, 3, 45);
                r.Mark("fins").Straight(220).CP(); p = r.MarkS("fins"); b.Fin(r, p + 40, -8, p + 62, -1.5, 1.15, 0.6, 1); b.Fin(r, p + 85, 8, p + 107, 1.5, 1.15, 0.6, -1); b.Fin(r, p + 135, 0, p + 175, 0);
                r.Mark("gates").Straight(200); p = r.MarkS("gates"); b.Narrow(r, p + 50, 4.2, 0); b.Narrow(r, p + 110, 4.2, -3.5); b.Narrow(r, p + 160, 3.6, 3);
                r.Finish().Straight(80);
                b.Route("main", (r, 20, r.Length));
            }
        };
    }
}
