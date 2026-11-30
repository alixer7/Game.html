// Port of src/gamedefines.hpp (constants + enums).
// Original: written by bastiaan konings schuiling 2008 - 2015, public domain.
//
// Structures that reference gameplay classes (PlayerCommand, TouchInfo, PlayerImage...) are
// ported together with those classes (phase 3/4), see MIGRATION_PLAN.md.

namespace GameplayFootball
{
    public static class GameDefines
    {
        public const float idleVelocity = 0.0f;
        public const float dribbleVelocity = 3.5f;
        public const float walkVelocity = 5.0f;
        public const float sprintVelocity = 8.0f;

        public const float animSprintVelocity = 7.0f;

        public const float idleDribbleSwitch = 1.8f;
        public const float dribbleWalkSwitch = 4.2f;
        public const float walkSprintSwitch = 6.0f;

        /// <summary>PES6 digital control mode, quantizes some input to x degree angles</summary>
        public const bool quantizeDirection = true;

        public const float analogStickDeadzone = 0.75f;

        public const float _default_CameraZoom = 0.5f;
        public const float _default_CameraHeight = 0.3f;
        public const float _default_CameraFOV = 0.4f;
        public const float _default_CameraAngleFactor = 0.0f;

        public const float _default_Difficulty = 0.6f;
        public const float _default_MatchDuration = 0.4f;

        public const float _default_QuantizedDirectionBias = 0.0f;

        public const float _default_AgilityFactor = 0.5f;
        public const float _default_AccelerationFactor = 0.5f;

        public const float _default_ShortPass_AutoDirection = 0.4f;
        public const float _default_ShortPass_AutoPower = 0.7f;
        public const float _default_ThroughPass_AutoDirection = 0.2f;
        public const float _default_ThroughPass_AutoPower = 0.7f;
        public const float _default_HighPass_AutoDirection = 0.2f;
        public const float _default_HighPass_AutoPower = 0.5f;
        public const float _default_Shot_AutoDirection = 0.2f;

        /// <summary>for example: when we need to travel 4 meters, we need to go at velo 4 * distanceToVelocityMultiplier</summary>
        public const float distanceToVelocityMultiplier = 2.6f;

        public const uint ballPredictionSize_ms = 3000;
        public const uint ballHistorySize_ms = 4000;

        public const float ballDistanceOptimizeThreshold = 10.0f;

        public const int playerNum = 11;

        /// <summary>how far into an animation the ball is usually touched</summary>
        public const uint defaultTouchOffset_ms = 80;

        public const float defaultPlayerHeight = 1.92f;

        public const int temporalSmoother_history_ms = 20;

        // ------------------------------------------------------------- pitch

        /// <summary>only inside side- and backlines</summary>
        public const float pitchHalfW = 55;
        public const float pitchHalfH = 36;
        /// <summary>including 'rim'</summary>
        public const float pitchFullHalfW = 60;
        public const float pitchFullHalfH = 40;
        public const float lineHalfW = 0.06f;

        public const float goalDepth = 2.55f;
        public const float goalHeight = 2.5f;
        public const float goalHalfWidth = 3.7f;

        /// <summary>The simulation step. The original runs the game task sequence at physics_frametime_ms = 10.</summary>
        public const int timeStep_ms = 10;

        /// <summary>src/gamedefines.cpp</summary>
        public static e_FunctionType StringToFunctionType(string fun)
        {
            switch (fun)
            {
                case "movement": return e_FunctionType.e_FunctionType_Movement;
                case "ballcontrol": return e_FunctionType.e_FunctionType_BallControl;
                case "trap": return e_FunctionType.e_FunctionType_Trap;
                case "shortpass": return e_FunctionType.e_FunctionType_ShortPass;
                case "longpass": return e_FunctionType.e_FunctionType_LongPass;
                case "highpass": return e_FunctionType.e_FunctionType_HighPass;
                case "shot": return e_FunctionType.e_FunctionType_Shot;
                case "deflect": return e_FunctionType.e_FunctionType_Deflect;
                case "catch": return e_FunctionType.e_FunctionType_Catch;
                case "interfere": return e_FunctionType.e_FunctionType_Interfere;
                case "trip": return e_FunctionType.e_FunctionType_Trip;
                case "sliding": return e_FunctionType.e_FunctionType_Sliding;
                case "special": return e_FunctionType.e_FunctionType_Special;
                default: return e_FunctionType.e_FunctionType_None;
            }
        }
    }

    public enum e_Side
    {
        e_Side_Left,
        e_Side_Right
    }

    public enum e_Velocity
    {
        e_Velocity_Idle,
        e_Velocity_Dribble,
        e_Velocity_Walk,
        e_Velocity_Sprint
    }

    public enum e_FunctionType
    {
        e_FunctionType_None,
        e_FunctionType_Movement,
        e_FunctionType_BallControl,
        e_FunctionType_Trap,
        e_FunctionType_ShortPass,
        e_FunctionType_LongPass,
        e_FunctionType_HighPass,
        e_FunctionType_Header,
        e_FunctionType_Shot,
        e_FunctionType_Deflect,
        e_FunctionType_Catch,
        e_FunctionType_Interfere,
        e_FunctionType_Trip,
        e_FunctionType_Sliding,
        e_FunctionType_Special
    }

    public enum e_TouchType
    {
        /// <summary>goalies can't touch this</summary>
        e_TouchType_Intentional_Kicked,
        /// <summary>headers and such</summary>
        e_TouchType_Intentional_Nonkicked,
        /// <summary>collisions</summary>
        e_TouchType_Accidental,
        e_TouchType_None,
        e_TouchType_SIZE
    }

    public enum e_SetPiece
    {
        e_SetPiece_None,
        e_SetPiece_KickOff,
        e_SetPiece_GoalKick,
        e_SetPiece_FreeKick,
        e_SetPiece_Corner,
        e_SetPiece_ThrowIn,
        e_SetPiece_Penalty,
    }

    public enum e_MatchPhase
    {
        e_MatchPhase_PreMatch,
        e_MatchPhase_1stHalf,
        e_MatchPhase_2ndHalf,
        e_MatchPhase_1stExtraTime,
        e_MatchPhase_2ndExtraTime,
        e_MatchPhase_Penalties,
    }

    public enum e_PlayerCommandModifier
    {
        e_PlayerCommandModifier_None = 0,
        e_PlayerCommandModifier_KnockOn = 1
    }

    public enum e_StrictMovement
    {
        e_StrictMovement_False,
        e_StrictMovement_True,
        e_StrictMovement_Dynamic
    }

    public enum e_PlayerRole
    {
        e_PlayerRole_GK,
        e_PlayerRole_CB,
        e_PlayerRole_LB,
        e_PlayerRole_RB,
        e_PlayerRole_DM,
        e_PlayerRole_CM,
        e_PlayerRole_LM,
        e_PlayerRole_RM,
        e_PlayerRole_AM,
        e_PlayerRole_CF,
    }

    /// <summary>src/main.hpp</summary>
    public enum e_DebugMode
    {
        e_DebugMode_Off,
        e_DebugMode_Tactical,
        e_DebugMode_AI
    }

    /// <summary>src/onthepitch/humangamer.hpp</summary>
    public enum e_PlayerColor
    {
        e_PlayerColor_Blue,
        e_PlayerColor_Green,
        e_PlayerColor_Red,
        e_PlayerColor_Yellow,
        e_PlayerColor_Purple,
        e_PlayerColor_Default
    }

    public enum e_DecayType
    {
        e_DecayType_Constant,
        e_DecayType_Variable
    }

    public enum e_MagnetType
    {
        e_MagnetType_Attract,
        e_MagnetType_Repel
    }
}
