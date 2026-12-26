using System;

namespace Overcrest.Core
{
    /// <summary>
    /// Every handling constant in one place. Units are SI with the car mass normalised to 1, so forces read as
    /// accelerations. Changing anything here invalidates recorded medal ghosts; run "lab medals" afterwards.
    /// </summary>
    [Serializable]
    public sealed class VehicleTuning
    {
        // ------------------------------------------------------------------ world
        /// <summary>Stronger than Earth so jumps stay snappy at arcade speeds.</summary>
        public double Gravity = 24.0;

        // ------------------------------------------------------------------ chassis
        public double WheelX = 0.80;
        public double WheelZF = 1.38;
        public double WheelZR = -1.30;
        public double WheelRadius = 0.34;
        /// <summary>Top mount height relative to the centre of mass.</summary>
        public double MountY = 0.10;
        /// <summary>Spring length with the wheel hanging free, and fully compressed.</summary>
        public double SpringMax = 0.35;
        public double SpringMin = 0.11;
        /// <summary>Moments of inertia per unit mass: pitch, yaw, roll.</summary>
        public double InertiaPitch = 1.55, InertiaYaw = 1.8, InertiaRoll = 0.62;

        // ------------------------------------------------------------------ suspension (totals for four wheels)
        public double Spring = 270;
        public double DampBump = 19;
        public double DampRebound = 27;
        public double StopSpring = 15000;
        public double StopDamp = 150;
        /// <summary>Share of the bump stop's force left while it extends again. Low: hard landings do not bounce.</summary>
        public double StopReturn = 0.12;
        public double AntiRoll = 90;
        /// <summary>Largest total suspension acceleration (m/s2).</summary>
        public double MaxLoad = 4200;
        /// <summary>
        /// Landing askew costs speed: beyond this angle between car and ground (degrees), this share of the wheel load works
        /// against the direction of travel, in proportion to the sine. All four wheels together cost nothing.
        /// </summary>
        public double LandAngle = 7, LandDrag = 2.2;
        /// <summary>Seconds after touchdown during which this applies.</summary>
        public double LandTime = 0.30;

        // ------------------------------------------------------------------ engine, m/s2 against m/s
        /// <summary>Net acceleration on flat asphalt before aerodynamic drag is subtracted.</summary>
        public Curve Engine = new Curve(
            0, 21.0, 8, 20.6, 16, 18.6, 28, 15.4, 42, 12.2, 56, 9.7, 70, 7.9, 84, 6.6, 98, 5.6, 112, 4.85, 126, 4.3, 140, 3.9,
            170, 3.3, 200, 2.8, 260, 1.2, 300, 0.0);
        public double AeroDrag = 0.000125;
        /// <summary>Slowing down with neither pedal held (m/s2, and per m/s of speed). Lifting is a tool of its own.</summary>
        public double CoastBase = 1.5, CoastSpeed = 0.15;
        public double ReverseAccel = 9.0;
        public double ReverseMax = 14.0;
        /// <summary>Upshift speeds (m/s). Each shift cuts thrust for a moment.</summary>
        public double[] GearUp = { 24, 43, 66, 93, 124 };
        public double ShiftTime = 0.07;
        public double ShiftCut = 0.45;

        // ------------------------------------------------------------------ steering
        /// <summary>Full lock turning radius (m) against speed (m/s) while gripping.</summary>
        public Curve TurnRadius = new Curve(
            0, 7.5, 8, 9.5, 16, 14.5, 28, 23.5, 42, 36, 56, 52, 70, 74, 84, 102, 98, 138, 112, 182, 126, 236, 140, 300, 170, 460, 220, 800, 300, 1500);
        /// <summary>Lock per second when turning in and when returning to centre.</summary>
        public double SteerIn = 11.0;
        public double SteerOut = 18.0;

        /// <summary>Extra curvature while slowing down, reached at TrailFull m/s2: weight on the front wheels.</summary>
        public double TrailSteer = 0.10, TrailFull = 16;

        // ------------------------------------------------------------------ tyre memory
        /// <summary>Seconds until icy and wet tyres are normal again, and what they cost at their worst.</summary>
        public double IcyTime = 2.2, WetTime = 2.4;
        public double IcyGrip = 0.52, IcyDrive = 0.25, WetGrip = 0.34;
        /// <summary>Below the first speed (m/s) tyres on a wall begin to let go, below the second they have lost this share of their grip.</summary>
        public double HangFrom = 24, HangFull = 10, HangLoss = 0.65;

        // ------------------------------------------------------------------ drift
        /// <summary>Speed (m/s) from which braking while steering breaks traction.</summary>
        public double DriftMinSpeed = 17;
        public double DriftFullSpeed = 26;
        public double DriftSteerMin = 0.22, DriftSteerFull = 0.50;
        public double DriftEngage = 13.0;
        /// <summary>How strongly the car is held at the requested slip angle (1/s).</summary>
        public double DriftHold = 4.2;
        /// <summary>How quickly the nose comes back in line once the driver stops asking for angle (1/s).</summary>
        public double DriftExit = 6.5;
        /// <summary>Largest slip angle (radians) that still pulls the nose back: a car sliding broadside does not whip around.</summary>
        public double DriftReach = 0.85;
        /// <summary>Slip angle scale at full lock against speed (m/s).</summary>
        public Curve DriftAngleScale = new Curve(0, 0.7, 25, 1.0, 55, 1.0, 80, 0.72, 110, 0.42, 140, 0.34, 200, 0.28);
        /// <summary>Braking force left while the car is sideways.</summary>
        public double DriftBrake = 0.38;
        /// <summary>Share of the engine's thrust that is left when brake and throttle are both held in a slide.</summary>
        public double DriftThrottle = 0.25;

        // ------------------------------------------------------------------ slipdrive: controlled slip at speed adds thrust
        // The speed from which it pays and how much it adds belong to the surface.
        /// <summary>Fast slides on firm ground: how surely they live on while they are steered (1/s), and the share of the cornering force that is left with little lock.</summary>
        public double SwiftHold = 5.0, SwiftWide = 0.62;
        public double SlipdriveMin = 3.2, SlipdrivePeakA = 5.5, SlipdrivePeakB = 11.0, SlipdriveMax = 16.0;

        // ------------------------------------------------------------------ aero grip
        public double DownBase = 4.0;
        public double DownSpeed = 0.0026;
        public double DownMax = 28.0;
        /// <summary>Gap (m) under a hanging wheel at which the pull of the road is gone.</summary>
        public double DownReach = 0.12;

        // ------------------------------------------------------------------ weight transfer (lever arms, m)
        public double PitchLever = 0.26;
        public double RollLever = 0.20;
        public double GroundAngularDamp = 2.4;

        // ------------------------------------------------------------------ air
        public double AirDamp = 0.75;
        public double AirBrakeDamp = 6.5;
        public double AirShockDamp = 4.0;
        public double AirYaw = 1.5;
        public double AirRoll = 0.9;
        /// <summary>A bump under the wheels of one side must not throw the car on its roof: roll beyond this rate (rad/s) dies away this quickly (1/s).</summary>
        public double AirRollMax = 0.8, AirRollDamp = 12;
        /// <summary>Pull of the nose towards the flight path (1/s2), reached at AirAlignSpeed.</summary>
        public double AirAlign = 1.35;
        public double AirAlignSpeed = 45;

        // ------------------------------------------------------------------ impacts
        /// <summary>Restitution falls with the closing speed: it is halved at this speed (m/s). The rest is absorbed.</summary>
        public double BounceFade = 130;
        /// <summary>Closing speeds (m/s) between which restitution, spin and shock set in. Below the first a touch is only a touch.</summary>
        public double BounceFrom = 1.0, BounceFull = 4.0;
        /// <summary>Most that friction on a wall takes away in one hit, as a share of the speed along the wall.</summary>
        public double WallDragMax = 0.22;
        /// <summary>Share of the physical spin of an off-centre hit that is applied, and the most it may reach (rad/s).</summary>
        public double WallSpin = 0.30, WallSpinMax = 1.7;
        /// <summary>Closing speeds (m/s) between which a hit begins to turn the car, and does so fully.</summary>
        public double WallSpinFrom = 5, WallSpinFull = 24;
        /// <summary>Nose angles against the wall (degrees) between which a hit counts as frontal: the car stays straight.</summary>
        public double FrontalFrom = 44, FrontalFull = 60;
        /// <summary>How quickly the nose follows a wall that the car leans on (1/s), and the largest rate (rad/s).</summary>
        public double WallAlign = 7.0, WallAlignMax = 2.3;
        /// <summary>Rate (rad/s) at which steering turns a car whose nose is against a wall.</summary>
        public double NoseSlip = 1.3;
        /// <summary>Height below the centre of mass at which walls push. Makes the nose dip and the body lean instead of climbing.</summary>
        public double WallLever = 0.13;
        /// <summary>Closing speed (m/s) of a full shock, the seconds it lasts, and the share of the engine it takes away.</summary>
        public double ShockSpeed = 26, ShockTime = 0.62, ShockDrive = 1.0;
        /// <summary>How much slower the tyres correct the heading in a full shock.</summary>
        public double ShockYaw = 0.55;
        /// <summary>Friction of the body on the ground, as a multiple of the surface's own. A nose-first landing costs speed.</summary>
        public double ScrapeFriction = 3.4;
        /// <summary>Overlap with an obstacle (m) up to which the car is pushed past it instead of being stopped by it.</summary>
        public double BrushWidth = 0.62;

        // ------------------------------------------------------------------ boosts
        public double BoostAccel = 40, BoostTime = 0.36;
        public double SuperAccel = 62, SuperTime = 0.48;

        /// <summary>How hard a car that lies on top of a border is pushed off it, m/s2 for each place it touches.</summary>
        public double BorderSlide = 1.5;

        /// <summary>
        /// Body collision spheres in local space: x, y, z, radius. The corners sit high enough for the nose to clear any
        /// curve the wheels can follow, the middle ones keep thin posts from slipping in between.
        /// </summary>
        public double[] Body =
        {
            0.64, 0.17, 1.88, 0.32,   -0.64, 0.17, 1.88, 0.32,   0.00, 0.17, 1.92, 0.32,
            0.70, 0.14, 0.62, 0.36,   -0.70, 0.14, 0.62, 0.36,
            0.70, 0.14, -0.62, 0.36,  -0.70, 0.14, -0.62, 0.36,
            0.64, 0.18, -1.80, 0.34,  -0.64, 0.18, -1.80, 0.34,  0.00, 0.18, -1.84, 0.34,
            0.00, 0.44, -0.25, 0.36,  0.00, 0.34, -1.55, 0.34
        };

        /// <summary>Height of the centre of mass above the ground at rest.</summary>
        public double RideHeight { get { return -MountY + (SpringMax - Gravity / Spring) + WheelRadius; } }

        public V3 Mount(int i)
        {
            return new V3((i & 1) == 0 ? -WheelX : WheelX, MountY, i < 2 ? WheelZF : WheelZR);
        }
    }
}
