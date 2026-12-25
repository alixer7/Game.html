namespace Overcrest.Core
{
    /// <summary>
    /// The beam of the player's car, for the shaders of road, ground and buildings (see OcLamps in OvercrestCore.hlsl). Both
    /// lamps are treated as one wide source, which costs a few instructions per pixel and nothing at all by day.
    /// </summary>
    public struct Headlights
    {
        private const double Reach = 95, HalfWidth = 0.62, Dip = 0.030;

        /// <summary>Position between the lamps, brightness in w. Direction, reach in w. Right hand side, half the distance between the lamps in w.</summary>
        public F4 At, Ahead, Side;

        public static readonly string[] Names = { "_OcLampAt", "_OcLampAhead", "_OcLampSide" };

        public F4 this[int i] { get { return i == 0 ? At : i == 1 ? Ahead : Side; } }

        public static Headlights Of(in CarPoint car, float night)
        {
            V3 fw = car.Q.Forward, up = car.Q.Up, rt = car.Q.Right, p = car.P + fw * 2.0 + up * 0.10, d = (fw - up * Dip).Normalized;
            return new Headlights
            {
                At = new F4((float)p.x, (float)p.y, (float)p.z, (float)DM.Clamp01(night * 2.5 - 0.75)),
                Ahead = new F4((float)d.x, (float)d.y, (float)d.z, (float)Reach),
                Side = new F4((float)rt.x, (float)rt.y, (float)rt.z, (float)HalfWidth)
            };
        }
    }
}
