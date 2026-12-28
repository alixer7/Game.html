using System;

namespace Overcrest.Core
{
    /// <summary>Physical surface identifiers. Stored per collision triangle.</summary>
    public enum Surf : byte
    {
        Asphalt = 0,
        Wet = 1,
        Dirt = 2,
        Grass = 3,
        Sand = 4,
        Snow = 5,
        Ice = 6,
        Polymer = 7,
        Mag = 8,
        Curb = 9,
        Wall = 10,
        Barrier = 11,
        Bumper = 12,
        Rock = 13,
        Water = 14,
        /// <summary>Open land beside the track. Safe to roll over, hopeless as a short cut.</summary>
        Wild = 15,
        /// <summary>Water deeper than a car. Whoever ends up in it is taken back to the last checkpoint.</summary>
        Deep = 16,
        Count = 17
    }

    /// <summary>
    /// Handling description of one surface. Lateral accelerations are in m/s2 so that corner radii and speeds can be
    /// computed directly when a track is designed: the tightest arc at speed v is v*v/lateral.
    /// </summary>
    [Serializable]
    public sealed class SurfaceParams
    {
        public string Name;
        /// <summary>Multiplier on engine acceleration.</summary>
        public double Drive = 1.0;
        /// <summary>Straight line braking deceleration (m/s2).</summary>
        public double Brake = 34.0;
        /// <summary>Peak lateral acceleration while gripping, as a function of speed (m/s).</summary>
        public Curve GripLat = new Curve(0, 60, 40, 82, 84, 92, 112, 101, 140, 104, 170, 96);
        /// <summary>Lateral acceleration while sliding, as a function of speed (m/s).</summary>
        public Curve SlideLat = new Curve(0, 40, 30, 74, 45, 80, 110, 82, 140, 82);
        /// <summary>How quickly sideways velocity is removed while gripping (1/s).</summary>
        public double Stiffness = 26.0;
        /// <summary>How quickly sideways velocity is removed while sliding (1/s).</summary>
        public double SlideStiffness = 8.0;
        /// <summary>Multiplier on the steering curvature available while gripping.</summary>
        public double Steer = 1.0;
        /// <summary>Yaw response (1/s) while gripping and sliding.</summary>
        public double YawGrip = 15.0;
        public double YawSlide = 9.0;
        /// <summary>Slip angle that full lock asks for while sliding (degrees), as a function of speed (m/s).</summary>
        public Curve SlideAngle = new Curve(0, 16, 25, 24, 50, 22, 80, 16, 110, 11, 140, 9, 200, 7);
        /// <summary>1: a slide pushes across the path with its full force however far the body is turned. 0: only along the axles.</summary>
        public double Edge = 0.0;
        /// <summary>How quickly the body swings into a slide and out of it, as a multiple of the usual rate.</summary>
        public double Swing = 1.0;
        /// <summary>Share of the physical speed loss that is kept while sliding. 1 = full tyre scrub.</summary>
        public double SlideLoss = 0.70;
        /// <summary>Slip angle (degrees) under which the tyres bite again.</summary>
        public double RegripAngle = 7.0;
        /// <summary>Rate at which grip returns (1/s).</summary>
        public double RegripRate = 7.0;
        /// <summary>Constant rolling resistance (m/s2) and speed proportional drag (1/s).</summary>
        public double Roll = 0.25;
        public double Drag = 0.0;
        /// <summary>Speed lost to steering: fraction of lateral acceleration turned into deceleration.</summary>
        public double Scrub = 0.013;
        /// <summary>Suspension rebound multiplier; below 1 lets the car bounce.</summary>
        public double Damping = 1.0;
        /// <summary>Extra attraction towards the surface (m/s2), independent of speed.</summary>
        public double Adhesion = 0.0;
        /// <summary>True when sliding starts from steering alone rather than from braking.</summary>
        public bool Loose = false;
        /// <summary>Slipdrive: speed (m/s) from which a small held slip angle adds thrust, and how much it adds. 0 = never.</summary>
        public double SlipFrom = 90, SlipGain = 0.75;
        /// <summary>High frequency roughness amplitude (m), felt by the suspension and the camera.</summary>
        public double Rough = 0.0;
        /// <summary>Water: speed (m/s) at which the car begins to rise onto the surface and at which it skims across it, and the share of Roll and Drag that is left then. SkimTo 0 = never.</summary>
        public double SkimFrom = 0, SkimTo = 0, SkimLeft = 1;
        /// <summary>Water: below this speed (m/s) a car wades. The resistance fades, so that it always gets out by itself, slowly. 0 = never.</summary>
        public double WadeTo = 0;
        /// <summary>Restitution of a slow hit and friction of the bodywork on this surface.</summary>
        public double Bounce = 0.10;
        public double BodyFriction = 0.12;
    }

    public static class SurfaceTable
    {
        public static SurfaceParams[] Default()
        {
            var t = new SurfaceParams[(int)Surf.Count];

            // Precise, forgiving, fast. Slides only when provoked with the brake or at very high speed.
            t[(int)Surf.Asphalt] = new SurfaceParams { Name = "Asphalt" };

            // Asphalt until about 200 km/h, then the lateral limit falls away.
            t[(int)Surf.Wet] = new SurfaceParams
            {
                Name = "Wet asphalt", Drive = 0.94, Brake = 24,
                GripLat = new Curve(0, 50, 35, 62, 55, 58, 80, 46, 140, 40),
                SlideLat = new Curve(0, 30, 30, 48, 60, 46, 100, 42, 140, 40),
                Stiffness = 20, SlideStiffness = 6, YawGrip = 13, YawSlide = 7, SlideAngle = new Curve(0, 16, 25, 24, 55, 23, 80, 18, 110, 13, 140, 10, 200, 8), SlideLoss = 0.50,
                RegripAngle = 6, RegripRate = 5, Loose = true, SlipFrom = 76, SlipGain = 0.45
            };

            // Slides early, at a small angle, and keeps its speed: corners are set up before they arrive. The engine pulls almost as on the road.
            t[(int)Surf.Dirt] = new SurfaceParams
            {
                Name = "Dirt", Drive = 0.96, Brake = 22,
                GripLat = new Curve(0, 40, 25, 45, 50, 44, 90, 42, 140, 42),
                SlideLat = new Curve(0, 30, 25, 42, 50, 44, 76, 48, 104, 52, 150, 54),
                Stiffness = 13, SlideStiffness = 5, Steer = 0.98, YawGrip = 12, YawSlide = 8, SlideAngle = new Curve(0, 16, 25, 24, 50, 21, 80, 18, 110, 15, 140, 12, 200, 9), SlideLoss = 0.60,
                RegripAngle = 8, RegripRate = 6, Roll = 0.45, Drag = 0.001, Loose = true, Rough = 0.012, SlipFrom = 52, SlipGain = 0.35
            };

            // Mown turf. Pulls like dirt, holds a little less, floats over its small bumps and takes longer to bite again.
            t[(int)Surf.Grass] = new SurfaceParams
            {
                Name = "Grass", Drive = 0.93, Brake = 18,
                GripLat = new Curve(0, 36, 25, 40, 50, 39, 90, 37, 140, 36),
                SlideLat = new Curve(0, 26, 25, 36, 50, 39, 76, 42, 104, 45, 150, 47),
                Stiffness = 10, SlideStiffness = 4.4, Steer = 0.95, YawGrip = 10, YawSlide = 7, SlideAngle = new Curve(0, 16, 25, 24, 50, 22, 80, 19, 110, 16, 140, 13, 200, 10), SlideLoss = 0.58,
                RegripAngle = 7, RegripRate = 4.5, Roll = 0.6, Drag = 0.003, Loose = true, Rough = 0.016, SlipFrom = 48, SlipGain = 0.35
            };

            t[(int)Surf.Sand] = new SurfaceParams
            {
                Name = "Sand", Drive = 0.70, Brake = 20,
                GripLat = new Curve(0, 28, 25, 30, 50, 28, 140, 24),
                SlideLat = new Curve(0, 22, 25, 27, 50, 27, 140, 24),
                Stiffness = 9, SlideStiffness = 4, Steer = 0.85, YawGrip = 9, YawSlide = 6, SlideAngle = new Curve(0, 18, 25, 26, 50, 24, 90, 18, 140, 12), SlideLoss = 0.5,
                RegripAngle = 8, RegripRate = 5, Roll = 4.0, Drag = 0.05, Scrub = 0.04, Loose = true, Rough = 0.02, SlipGain = 0
            };

            // Half way from dirt to ice: wide, long slides that cost little.
            t[(int)Surf.Snow] = new SurfaceParams
            {
                Name = "Snow", Drive = 0.84, Brake = 16,
                GripLat = new Curve(0, 26, 25, 30, 50, 28, 90, 25, 140, 24),
                SlideLat = new Curve(0, 20, 25, 29, 50, 31, 90, 32, 140, 32),
                Stiffness = 9, SlideStiffness = 3.2, Steer = 0.92, YawGrip = 10, YawSlide = 6.5, Swing = 0.85, SlideAngle = new Curve(0, 20, 25, 32, 50, 30, 80, 25, 110, 20, 140, 16, 200, 11), SlideLoss = 0.24,
                RegripAngle = 8, RegripRate = 4.5, Roll = 0.5, Drag = 0.003, Loose = true, Rough = 0.01, SlipFrom = 52, SlipGain = 0.35
            };

            // The body turns at once, the path hardly: friction grows with the angle between them, so the car is set sideways and pushes itself round.
            t[(int)Surf.Ice] = new SurfaceParams
            {
                Name = "Ice", Drive = 0.44, Brake = 5.5,
                GripLat = new Curve(0, 8, 25, 7, 60, 6.5, 140, 6),
                SlideLat = new Curve(0, 8, 15, 18, 30, 25, 140, 25),
                Stiffness = 3, SlideStiffness = 0.29, Steer = 0.95, YawGrip = 7, YawSlide = 5, Swing = 0.55, Edge = 1, SlideAngle = new Curve(0, 40, 15, 62, 40, 74, 110, 68, 140, 54, 200, 34), SlideLoss = 0.07,
                RegripAngle = 7, RegripRate = 3.0, Roll = 0.05, Drag = 0.0, Scrub = 0.0, Loose = true, SlipGain = 0
            };

            // Springy synthetic track: fast, and always a little loose. Long slides at a small angle, held rather than thrown; floats when the springs are unsettled.
            t[(int)Surf.Polymer] = new SurfaceParams
            {
                Name = "Polymer", Drive = 1.06, Brake = 26,
                GripLat = new Curve(0, 46, 30, 54, 60, 47, 100, 43, 140, 42),
                SlideLat = new Curve(0, 34, 30, 44, 60, 45, 90, 47, 140, 48),
                Stiffness = 16, SlideStiffness = 6, Steer = 1.02, YawGrip = 12, YawSlide = 8, SlideAngle = new Curve(0, 14, 25, 21, 55, 19, 80, 16, 110, 13, 140, 10, 200, 8), SlideLoss = 0.60,
                RegripAngle = 5, RegripRate = 5, Loose = true, Damping = 0.34, SlipFrom = 56, SlipGain = 0.45
            };

            // Magnetic steel: holds the car at any angle and any speed.
            t[(int)Surf.Mag] = new SurfaceParams
            {
                Name = "Mag-steel", Drive = 1.0, Brake = 30,
                GripLat = new Curve(0, 70, 40, 92, 90, 100, 140, 100),
                SlideLat = new Curve(0, 46, 30, 76, 60, 84, 100, 84, 140, 80),
                Stiffness = 30, SlideStiffness = 10, Steer = 1.0, YawGrip = 16, YawSlide = 10, SlideAngle = new Curve(0, 14, 25, 21, 55, 19, 80, 14, 110, 10, 140, 8, 200, 6), SlideLoss = 0.60,
                Scrub = 0.022, Adhesion = 62, SlipFrom = 100, SlipGain = 0.5
            };

            t[(int)Surf.Curb] = new SurfaceParams { Name = "Curb", Drive = 0.97, Roll = 0.7, Rough = 0.006, Scrub = 0.02 };

            t[(int)Surf.Wall] = new SurfaceParams
            {
                Name = "Wall", Drive = 0.95, Bounce = 0.115, BodyFriction = 0.14,
                GripLat = new Curve(0, 50, 40, 70, 140, 66)
            };
            t[(int)Surf.Barrier] = new SurfaceParams { Name = "Barrier", Drive = 0.9, Bounce = 0.125, BodyFriction = 0.10 };
            t[(int)Surf.Bumper] = new SurfaceParams { Name = "Cushion", Drive = 0.9, Bounce = 0.085, BodyFriction = 0.18 };
            t[(int)Surf.Rock] = new SurfaceParams
            {
                Name = "Rock", Drive = 0.75, Brake = 20, Roll = 1.8, Drag = 0.02, Rough = 0.03, Loose = true, Bounce = 0.08, BodyFriction = 0.28, SlipGain = 0,
                GripLat = new Curve(0, 40, 40, 42, 140, 36), SlideLat = new Curve(0, 30, 40, 38, 140, 30), Stiffness = 12
            };
            // Holds a slow car back like a hand; a fast one that goes straight skims across. Hardly steers either way.
            t[(int)Surf.Water] = new SurfaceParams
            {
                Name = "Water", Drive = 0.35, Brake = 16,
                GripLat = new Curve(0, 34, 25, 38, 45, 32, 65, 21, 90, 16, 140, 12), SlideLat = new Curve(0, 28, 25, 34, 45, 30, 65, 20, 90, 15, 140, 11),
                Stiffness = 12, SlideStiffness = 4, Steer = 0.9, YawGrip = 10, YawSlide = 6, SlideAngle = new Curve(0, 18, 25, 26, 55, 24, 90, 16, 140, 10), SlideLoss = 0.6, RegripAngle = 7, RegripRate = 4,
                Roll = 9, Drag = 0.30, SkimFrom = 50, SkimTo = 72, SkimLeft = 0.42, WadeTo = 24, Loose = true, SlipGain = 0, Bounce = 0, BodyFriction = 0.4
            };
            t[(int)Surf.Deep] = new SurfaceParams
            {
                Name = "Deep water", Drive = 0.2, Brake = 14, GripLat = new Curve(0, 20, 140, 10), SlideLat = new Curve(0, 18, 140, 9), Stiffness = 8, SlideStiffness = 3, Steer = 0.6, YawGrip = 6, YawSlide = 4,
                SlideAngle = new Curve(0, 18, 140, 10), SlideLoss = 0.6, RegripAngle = 7, RegripRate = 4, Roll = 14, Drag = 0.8, Loose = true, SlipGain = 0, Bounce = 0, BodyFriction = 0.5
            };
            t[(int)Surf.Wild] = new SurfaceParams
            {
                Name = "Open ground", Drive = 0.6, Brake = 22, Roll = 2.5, Drag = 0.16, Rough = 0.03, Loose = true, Bounce = 0.05, BodyFriction = 0.2,
                GripLat = new Curve(0, 36, 40, 34, 140, 30), SlideLat = new Curve(0, 28, 40, 32, 140, 26), Stiffness = 12
            };
            return t;
        }
    }
}
