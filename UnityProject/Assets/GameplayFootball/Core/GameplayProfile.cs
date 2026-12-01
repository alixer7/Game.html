// Gameplay profiles: "classic" (the original game, bit-exact; the default of the Core) and "modern" (the mobile
// release: free 360-degree control, faster response, low aim assist, realistic speeds and weights).
//
// The modern profile changes the feel of the human controlled player (the player under the stick) first and
// foremost; the AI players keep the original animation scheduling, which their decision making is tuned for. The
// physical model (top speeds, body mass) applies to everyone so that duels stay fair.
//
// Selected with the configuration key "gameplay_profile" ("classic" / "modern"), read when the Match is created.

using System;
using GameplayFootball.Blunted;
using static GameplayFootball.Blunted.BluntMath;

namespace GameplayFootball
{
    public sealed class GameplayProfile
    {
        public string Name;
        /// <summary>false: every value below is the original's and the original code paths run unchanged.</summary>
        public bool IsModern;

        // ----------------------------------------------------------------- controlled player: movement

        /// <summary>How far (radians) the physics may bend an animation's outgoing direction towards the stick
        /// (original: 0.125 pi, while touching the ball 0.2 / 0 / 0.1 pi times a bonus).</summary>
        public float BendAngle;
        public float BendAngleTouchUnder, BendAngleTouchOver, BendAngleTouchStraight;
        /// <summary>The bend reaches its full angle at frameBias^exponent (original: 1 = linear over the anim);
        /// below 1 the direction change is felt earlier.</summary>
        public float BendRampExponent;
        /// <summary>Stick directions further than this from the animation are not bent towards (original: 0.5 pi).</summary>
        public float BendMaxDesiredAngle;

        /// <summary>Re-select the animation every this many ms (original: 20..80 ms depending on the distance to the
        /// ball, never when more than 10 m away). 0 = original schedule.</summary>
        public int ReQueueInterval_ms;
        /// <summary>Allow re-selecting movement anywhere on the pitch (original: only within 12 m of the ball
        /// carrier / 16 m of the ball).</summary>
        public bool ReQueueAnywhere;
        /// <summary>Frames to wait after a re-selection of the same kind (original: 22).</summary>
        public int ReQueueDelayFrames;
        /// <summary>A movement animation can be re-selected until this many frames before its end (original: 6).</summary>
        public int MinRemainingMovementReQueueFrames;
        /// <summary>Re-select when the wanted movement differs at least this much (m/s) from the current command
        /// (original: 1.5, about 17 degrees at running speed).</summary>
        public float ReQueueCommandThreshold;
        /// <summary>Re-selection may pick the same direction class when the stick moved within it.</summary>
        public bool ReQueueSameQuadrant;

        // ----------------------------------------------------------------- controlled player: input

        /// <summary>Stick deflection below this is "no input" (original: 0.75 of a normalized digital direction).</summary>
        public float StickDeadzone;
        /// <summary>Stick deflection below this (and above the dead zone) moves at dribble pace (analog speed, like
        /// a half pushed stick). 0 = off (original).</summary>
        public float AnalogSlowThreshold;
        /// <summary>How much the controlled player may be pulled towards a loose ball while the stick is pushed
        /// (original: up to 100% - the closest player runs to the ball whatever the stick says). 1 = no limit.
        /// With the stick released he still goes to meet the ball (auto receive).</summary>
        public float MovementAssist = 1.0f;
        /// <summary>When the stick is let go just before a pass / shot is released, aim with the direction it pointed
        /// at during this many ms before (0 = off).</summary>
        public int AimMemory_ms;

        // ----------------------------------------------------------------- assistance (0 = fully manual, 1 = full auto)

        /// <summary>NaN = from the configuration (original keys gameplay_*_auto*).</summary>
        public float ShortPassAutoDirection = float.NaN, ShortPassAutoPower = float.NaN;
        public float ThroughPassAutoDirection = float.NaN, ThroughPassAutoPower = float.NaN;
        public float HighPassAutoDirection = float.NaN, HighPassAutoPower = float.NaN;
        public float ShotAutoDirection = float.NaN;
        /// <summary>Upper bound for every assist value (also caps values coming from the configuration).</summary>
        public float MaxAssist = 1.0f;

        // ----------------------------------------------------------------- physique (everyone)

        /// <summary>Top speed = sprintVelocity * (VelocityBase + physical_velocity * VelocityStatRange)
        /// (original: 0.9 + 0.1 * stat, 7.2 .. 8.0 m/s).</summary>
        public float VelocityBase, VelocityStatRange;
        /// <summary>Body mass in acceleration and in body contact (kg from height with a footballer's BMI).</summary>
        public bool UseBodyMass;

        public static readonly GameplayProfile Classic = new GameplayProfile
        {
            Name = "classic",
            IsModern = false,
            BendAngle = 0.125f * pi,
            BendAngleTouchUnder = 0.2f * pi,
            BendAngleTouchOver = 0.0f,
            BendAngleTouchStraight = 0.1f * pi,
            BendRampExponent = 1.0f,
            BendMaxDesiredAngle = 0.5f * pi,
            ReQueueInterval_ms = 0,
            ReQueueAnywhere = false,
            ReQueueDelayFrames = 22,
            MinRemainingMovementReQueueFrames = 6,
            ReQueueCommandThreshold = 1.5f,
            ReQueueSameQuadrant = false,
            StickDeadzone = GameDefines.analogStickDeadzone,
            AnalogSlowThreshold = 0.0f,
            AimMemory_ms = 0,
            MaxAssist = 1.0f,
            VelocityBase = 0.9f,
            VelocityStatRange = 0.1f,
            UseBodyMass = false,
        };

        public static readonly GameplayProfile Modern = new GameplayProfile
        {
            Name = "modern",
            IsModern = true,
            BendAngle = 0.25f * pi,
            BendAngleTouchUnder = 0.28f * pi,
            BendAngleTouchOver = 0.1f * pi,
            BendAngleTouchStraight = 0.2f * pi,
            BendRampExponent = 0.55f,
            BendMaxDesiredAngle = 0.75f * pi,
            ReQueueInterval_ms = 20,
            ReQueueAnywhere = true,
            ReQueueDelayFrames = 8,
            MinRemainingMovementReQueueFrames = 3,
            ReQueueCommandThreshold = 0.9f,
            ReQueueSameQuadrant = true,
            StickDeadzone = 0.18f,
            AnalogSlowThreshold = 0.55f,
            AimMemory_ms = 180,
            MovementAssist = 0.10f,
            ShortPassAutoDirection = 0.10f,
            ShortPassAutoPower = 0.10f,
            ThroughPassAutoDirection = 0.10f,
            ThroughPassAutoPower = 0.10f,
            HighPassAutoDirection = 0.10f,
            HighPassAutoPower = 0.10f,
            ShotAutoDirection = 0.08f,
            MaxAssist = 0.10f,
            // 6.9 .. 9.3 m/s (25 .. 33 km/h) over the whole stat range; squad players (physical_velocity ~0.8-0.95)
            // reach 30-33 km/h, like measured top speeds in professional leagues (average ~31-32 km/h)
            VelocityBase = 0.86f,
            VelocityStatRange = 0.3f,
            UseBodyMass = true,
        };

        public static GameplayProfile FromName(string name)
        {
            return string.Equals(name, "modern", StringComparison.OrdinalIgnoreCase) ? Modern : Classic;
        }

        public static GameplayProfile FromConfiguration()
        {
            return FromName(GameGlobals.GetConfiguration().Get("gameplay_profile", "classic"));
        }

        /// <summary>An assist value: the profile's own, else the configuration's, capped by MaxAssist.</summary>
        public float Assist(float own, string configKey, float configDefault)
        {
            float value = float.IsNaN(own) ? GameGlobals.GetConfiguration().GetReal(configKey, configDefault) : own;
            return IsModern ? Math.Min(value, MaxAssist) : value;
        }

        // ----------------------------------------------------------------- body mass

        /// <summary>Typical body mass index of professional footballers (about 23-24 kg/m^2).</summary>
        public const float FootballerBMI = 23.5f;
        public const float ReferenceMass = 75.0f;

        public static float MassFromHeight(float height_m)
        {
            float h = clamp(height_m, 1.5f, 2.1f);
            return FootballerBMI * h * h;
        }

        /// <summary>Power-to-weight: lighter players accelerate a little quicker (about +-4% over the squad range).</summary>
        public static float AccelerationMassFactor(float mass_kg)
        {
            return MathF.Pow(ReferenceMass / mass_kg, 0.3f);
        }
    }
}
