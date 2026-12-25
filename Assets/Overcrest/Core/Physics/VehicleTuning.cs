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
        public double AntiRoll = 90;
        /// <summary>Largest total suspension acceleration (m/s2).</summary>
        public double MaxLoad = 4200;

        // ------------------------------------------------------------------ engine, m/s2 against m/s
        /// <summary>Net acceleration on flat asphalt before aerodynamic drag is subtracted.</summary>
        public Curve Engine = new Curve(
            0, 21.5, 8, 21.0, 16, 18.8, 28, 15.4, 42, 12.0, 56, 9.4, 70, 7.45, 84, 6.0, 98, 4.95, 112, 4.2, 126, 3.75, 140, 3.45,
            170, 3.1, 200, 2.7, 260, 1.2, 300, 0.0);
        public double AeroDrag = 0.000125;
        public double EngineBrake = 1.7;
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
        public double SteerIn = 9.0;
        public double SteerOut = 15.0;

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
        /// <summary>Slip angle scale at full lock against speed (m/s).</summary>
        public Curve DriftAngleScale = new Curve(0, 0.7, 25, 1.0, 55, 1.0, 80, 0.72, 110, 0.42, 140, 0.34, 200, 0.28);
        /// <summary>Braking force left while the car is sideways.</summary>
        public double DriftBrake = 0.38;
        /// <summary>Share of the engine's thrust that is left when brake and throttle are both held in a slide.</summary>
        public double DriftThrottle = 0.25;

        // ------------------------------------------------------------------ slipdrive: controlled slip at speed adds thrust
        public double SlipdriveFrom = 92, SlipdriveFull = 112;
        public double SlipdriveMin = 3.2, SlipdrivePeakA = 5.5, SlipdrivePeakB = 11.0, SlipdriveMax = 16.0;
        public double SlipdriveGain = 0.75;

        // ------------------------------------------------------------------ aero grip
        public double DownBase = 4.0;
        public double DownSpeed = 0.0026;
        public double DownMax = 28.0;

        // ------------------------------------------------------------------ weight transfer (lever arms, m)
        public double PitchLever = 0.26;
        public double RollLever = 0.20;
        public double GroundAngularDamp = 2.4;

        // ------------------------------------------------------------------ air
        public double AirDamp = 0.75;
        public double AirBrakeDamp = 6.5;
        public double AirYaw = 1.5;
        public double AirRoll = 0.9;
        /// <summary>Pull of the nose towards the flight path (1/s2), reached at AirAlignSpeed.</summary>
        public double AirAlign = 1.35;
        public double AirAlignSpeed = 45;

        // ------------------------------------------------------------------ body contacts
        /// <summary>Share of a contact's rotational effect that is applied. Low values keep wall hits readable.</summary>
        public double BodySpin = 0.34;
        public double BounceMinSpeed = 2.0;
        /// <summary>Rate (1/s) at which a glancing wall contact turns the car parallel to the wall.</summary>
        public double WallAlign = 5.5;
        public double WallAlignMaxAngle = 42;

        // ------------------------------------------------------------------ boosts
        public double BoostAccel = 40, BoostTime = 0.36;
        public double SuperAccel = 62, SuperTime = 0.48;

        /// <summary>Body collision spheres in local space: x, y, z, radius.</summary>
        public double[] Body =
        {
            0.62, 0.10, 1.88, 0.34,   -0.62, 0.10, 1.88, 0.34,
            0.70, 0.12, 0.62, 0.36,   -0.70, 0.12, 0.62, 0.36,
            0.70, 0.12, -0.62, 0.36,  -0.70, 0.12, -0.62, 0.36,
            0.64, 0.14, -1.80, 0.36,  -0.64, 0.14, -1.80, 0.36,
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
