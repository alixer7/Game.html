namespace Overcrest.Core
{
    /// <summary>
    /// The borders that all arena tracks share. The same shape always means the same thing, so what one track teaches is
    /// true on the next.
    /// </summary>
    public static partial class Campaign
    {
        /// <summary>Beside straights and inside bends: nothing. On the ground the lane ends flush with the grass, a bridge gets a kerb.</summary>
        private static EdgeDef Low(Surf s = Surf.Asphalt) { return EdgeDef.Curb; }
        /// <summary>Outside of bends up to 260 km/h: carries a car that leans on it at a flat angle, and is high enough for one that comes in a little too steeply.</summary>
        private static EdgeDef Berm(Surf s = Surf.Asphalt) { return EdgeDef.Bank(40, 7.6, EdgeKind.Curb, 0, s); }
        /// <summary>Outside of fast bends: stands almost upright and catches a car that comes in at thirty degrees.</summary>
        private static EdgeDef Wall(Surf s = Surf.Asphalt, double extend = 2.4) { return EdgeDef.Quarter(8, 76, extend, s).Look(s == Surf.Asphalt).With(EdgeKind.Curb); }
    }
}
