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
        Count = 16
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
        public Curve GripLat = new Curve(0, 60, 40, 80, 90, 84, 140, 78);
        /// <summary>Lateral acceleration while sliding, as a function of speed (m/s).</summary>
        public Curve SlideLat = new Curve(0, 40, 30, 74, 60, 80, 100, 66, 140, 56);
        /// <summary>How quickly sideways velocity is removed while gripping (1/s).</summary>
        public double Stiffness = 26.0;
        /// <summary>How quickly sideways velocity is removed while sliding (1/s).</summary>
        public double SlideStiffness = 8.0;
        /// <summary>Multiplier on the steering curvature available while gripping.</summary>
        public double Steer = 1.0;
        /// <summary>Yaw response (1/s) while gripping and sliding.</summary>
        public double YawGrip = 15.0;
        public double YawSlide = 9.0;
        /// <summary>Largest slip angle that full lock asks for while sliding (degrees).</summary>
        public double SlideAngle = 38.0;
        /// <summary>Share of the physical speed loss that is kept while sliding. 1 = full tyre scrub.</summary>
        public double SlideLoss = 0.42;
        /// <summary>Slip angle (degrees) under which the tyres bite again.</summary>
        public double RegripAngle = 7.0;
        /// <summary>Rate at which grip returns (1/s).</summary>
        public double RegripRate = 7.0;
        /// <summary>Constant rolling resistance (m/s2) and speed proportional drag (1/s).</summary>
        public double Roll = 0.25;
        public double Drag = 0.0;
        /// <summary>Speed lost to steering: fraction of lateral acceleration turned into deceleration.</summary>
        public double Scrub = 0.045;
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
                Name = "Wet asphalt", Drive = 0.92, Brake = 24,
                GripLat = new Curve(0, 50, 35, 62, 55, 58, 80, 44, 140, 34),
                SlideLat = new Curve(0, 30, 30, 50, 60, 48, 100, 38, 140, 32),
                Stiffness = 20, SlideStiffness = 6, YawGrip = 13, YawSlide = 7, SlideAngle = 34, SlideLoss = 0.30,
                RegripAngle = 6, RegripRate = 5, Loose = true, SlipFrom = 76, SlipGain = 0.45
            };

            // Slides early and keeps its speed: corners are set up before they arrive.
            t[(int)Surf.Dirt] = new SurfaceParams
            {
                Name = "Dirt", Drive = 0.90, Brake = 22,
                GripLat = new Curve(0, 40, 25, 46, 50, 46, 90, 42, 140, 38),
                SlideLat = new Curve(0, 30, 25, 46, 50, 48, 90, 44, 140, 38),
                Stiffness = 13, SlideStiffness = 5, Steer = 0.98, YawGrip = 12, YawSlide = 8, SlideAngle = 36, SlideLoss = 0.26,
                RegripAngle = 9, RegripRate = 6, Roll = 0.6, Drag = 0.004, Scrub = 0.03, Loose = true, Rough = 0.012, SlipFrom = 52, SlipGain = 0.55
            };

            // Always slower than the road; usable as a gamble when the line is straight.
            t[(int)Surf.Grass] = new SurfaceParams
            {
                Name = "Grass", Drive = 0.72, Brake = 17,
                GripLat = new Curve(0, 34, 25, 36, 50, 32, 90, 26, 140, 22),
                SlideLat = new Curve(0, 24, 25, 30, 50, 28, 90, 24, 140, 20),
                Stiffness = 10, SlideStiffness = 4, Steer = 0.9, YawGrip = 10, YawSlide = 7, SlideAngle = 34, SlideLoss = 0.36,
                RegripAngle = 8, RegripRate = 5, Roll = 1.6, Drag = 0.022, Scrub = 0.05, Loose = true, Rough = 0.02, SlipFrom = 48, SlipGain = 0.6
            };

            t[(int)Surf.Sand] = new SurfaceParams
            {
                Name = "Sand", Drive = 0.62, Brake = 20,
                GripLat = new Curve(0, 28, 25, 30, 50, 27, 140, 20),
                SlideLat = new Curve(0, 22, 25, 27, 50, 25, 140, 18),
                Stiffness = 9, SlideStiffness = 4, Steer = 0.85, YawGrip = 9, YawSlide = 6, SlideAngle = 32, SlideLoss = 0.5,
                RegripAngle = 8, RegripRate = 5, Roll = 4.0, Drag = 0.05, Scrub = 0.06, Loose = true, Rough = 0.02, SlipGain = 0
            };

            t[(int)Surf.Snow] = new SurfaceParams
            {
                Name = "Snow", Drive = 0.70, Brake = 15,
                GripLat = new Curve(0, 26, 25, 30, 50, 28, 90, 24, 140, 20),
                SlideLat = new Curve(0, 20, 25, 28, 50, 28, 90, 24, 140, 18),
                Stiffness = 9, SlideStiffness = 3.6, Steer = 0.92, YawGrip = 10, YawSlide = 7, SlideAngle = 40, SlideLoss = 0.20,
                RegripAngle = 9, RegripRate = 4.5, Roll = 0.9, Drag = 0.008, Scrub = 0.03, Loose = true, Rough = 0.01, SlipFrom = 52, SlipGain = 0.45
            };

            // Momentum surface: the car points where you ask, but only thrust and walls bend the path.
            t[(int)Surf.Ice] = new SurfaceParams
            {
                Name = "Ice", Drive = 0.42, Brake = 5.5,
                GripLat = new Curve(0, 9, 25, 9.5, 60, 9, 140, 8),
                SlideLat = new Curve(0, 6, 25, 8, 60, 8, 140, 7),
                Stiffness = 4, SlideStiffness = 1.6, Steer = 0.95, YawGrip = 8, YawSlide = 6, SlideAngle = 62, SlideLoss = 0.12,
                RegripAngle = 10, RegripRate = 3.0, Roll = 0.05, Drag = 0.0, Scrub = 0.01, Loose = true, SlipGain = 0
            };

            // Springy synthetic track. Grips hard when loaded, floats when the suspension is unsettled.
            t[(int)Surf.Polymer] = new SurfaceParams
            {
                Name = "Polymer", Drive = 0.96, Brake = 26,
                GripLat = new Curve(0, 60, 30, 74, 60, 72, 100, 60, 140, 52),
                SlideLat = new Curve(0, 34, 30, 52, 60, 54, 100, 46, 140, 40),
                Stiffness = 18, SlideStiffness = 6, Steer = 1.04, YawGrip = 13, YawSlide = 8, SlideAngle = 36, SlideLoss = 0.34,
                RegripAngle = 8, RegripRate = 6, Scrub = 0.03, Damping = 0.34, SlipFrom = 62, SlipGain = 0.6
            };

            // Magnetic steel: holds the car at any angle and any speed, but steering costs more.
            t[(int)Surf.Mag] = new SurfaceParams
            {
                Name = "Mag-steel", Drive = 1.02, Brake = 30,
                GripLat = new Curve(0, 70, 40, 92, 90, 96, 140, 92),
                SlideLat = new Curve(0, 46, 30, 76, 60, 82, 100, 74, 140, 66),
                Stiffness = 30, SlideStiffness = 10, Steer = 1.0, YawGrip = 16, YawSlide = 10, SlideAngle = 30, SlideLoss = 0.55,
                Scrub = 0.075, Adhesion = 62, SlipFrom = 100, SlipGain = 0.5
            };

            t[(int)Surf.Curb] = new SurfaceParams { Name = "Curb", Drive = 0.97, Roll = 0.9, Rough = 0.006, Scrub = 0.055 };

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
                Stiffness = 12, SlideStiffness = 4, Steer = 0.9, YawGrip = 10, YawSlide = 6, SlideAngle = 34, SlideLoss = 0.6, RegripAngle = 7, RegripRate = 4,
                Roll = 9, Drag = 0.30, SkimFrom = 50, SkimTo = 72, SkimLeft = 0.42, Loose = true, SlipGain = 0, Bounce = 0, BodyFriction = 0.4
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
