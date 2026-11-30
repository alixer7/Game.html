// Port of the gameplay parts of src/utils.cpp and src/gamedefines.cpp (roles, stats, direction quantization).
// Original: written by bastiaan konings schuiling 2008 - 2015, public domain.
//
// Database-generation helpers of utils.cpp (GetWeightedPositions, InitDefaultProfiles, GetDefaultProfile,
// GetProfileString, GetAverageStatFromValue) belong to the database tools and are ported with phase 8.

using System;
using GameplayFootball.Blunted;
using static GameplayFootball.Blunted.BluntMath;
using static GameplayFootball.GameDefines;
using Vector3 = GameplayFootball.Blunted.Vector3;

namespace GameplayFootball
{
    public enum e_DevelopmentCurveType
    {
        e_DevelopmentCurveType_Early,
        e_DevelopmentCurveType_Normal,
        e_DevelopmentCurveType_Late
    }

    public static class GameUtils
    {
        public static float GetQuantizedDirectionBias()
        {
            return GameGlobals.GetConfiguration().GetReal("gameplay_quantizeddirectionbias", _default_QuantizedDirectionBias);
        }

        public static void QuantizeDirection(ref Vector3 inputDirection, float bias = 1.0f)
        {
            // digitize input
            Vector3 inputDirectionNorm = inputDirection.GetNormalized(0);

            int directions = GameGlobals.GetConfiguration().GetInt("gameplay_quantizeddirectioncount", 8);

            float angle = inputDirectionNorm.GetAngle2D();
            angle /= pi * 2.0f;
            angle = MathF.Round(angle * directions, MidpointRounding.AwayFromZero);
            angle /= directions;
            angle *= pi * 2.0f;

            inputDirection = (inputDirectionNorm * (float)(1.0 - bias) + (new Vector3(1, 0, 0).GetRotated2D(angle) * bias)).GetNormalized(inputDirectionNorm) * inputDirection.GetLength();
        }

        public static float CalculateStat(float baseStat, float profileStat, float age, e_DevelopmentCurveType developmentCurveType)
        {
            float idealAge = 27;
            float ageFactor = curve(1.0f - NormalizedClamp(Math.Abs(age - idealAge), 0, 13) * 0.5f, 1.0f) * 2.0f - 1.0f; // 0 .. 1

            // this factor should roughly be around 1.0f for good players at their top age.
            float agedBaseStat = baseStat * (ageFactor * 0.5f + 0.5f) * 1.2f;

            float agedProfileStat = clamp(profileStat * 2.0f * agedBaseStat, 0.01f, 1.0f); // profile stat * 2 because average == 0.5

            return agedProfileStat;
        }

        public static string GetRoleName(e_PlayerRole playerRole)
        {
            switch (playerRole)
            {
                case e_PlayerRole.e_PlayerRole_GK: return "GK";
                case e_PlayerRole.e_PlayerRole_CB: return "CB";
                case e_PlayerRole.e_PlayerRole_LB: return "LB";
                case e_PlayerRole.e_PlayerRole_RB: return "RB";
                case e_PlayerRole.e_PlayerRole_DM: return "DM";
                case e_PlayerRole.e_PlayerRole_CM: return "CM";
                case e_PlayerRole.e_PlayerRole_LM: return "LM";
                case e_PlayerRole.e_PlayerRole_RM: return "RM";
                case e_PlayerRole.e_PlayerRole_AM: return "AM";
                case e_PlayerRole.e_PlayerRole_CF: return "CF";
                default: return "undefined";
            }
        }

        public static e_PlayerRole GetRoleFromString(string roleString)
        {
            switch (roleString)
            {
                case "GK": return e_PlayerRole.e_PlayerRole_GK;
                case "CB": return e_PlayerRole.e_PlayerRole_CB;
                case "LB": return e_PlayerRole.e_PlayerRole_LB;
                case "RB": return e_PlayerRole.e_PlayerRole_RB;
                case "DM": return e_PlayerRole.e_PlayerRole_DM;
                case "CM": return e_PlayerRole.e_PlayerRole_CM;
                case "LM": return e_PlayerRole.e_PlayerRole_LM;
                case "RM": return e_PlayerRole.e_PlayerRole_RM;
                case "AM": return e_PlayerRole.e_PlayerRole_AM;
                case "CF": return e_PlayerRole.e_PlayerRole_CF;
                default: return e_PlayerRole.e_PlayerRole_CM; // default
            }
        }
    }
}
