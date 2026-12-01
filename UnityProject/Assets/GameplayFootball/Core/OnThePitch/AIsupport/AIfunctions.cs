// Port of src/onthepitch/AIsupport/AIfunctions.{hpp,cpp}: positioning, passing odds and ratings, free space,
// offside line, dribble force fields, time needed to reach the ball, to-ball / ball-control movement, possession,
// switching, passes and shots.
// Original: written by bastiaan konings schuiling 2008 - 2015, public domain.
//
// The original mixes float and double arithmetic (double literals like 0.3, pow(float, double), clamp(double...)).
// Every such expression is reproduced with the same promotions; see PORTING_NOTES.md section 3.

using System;
using System.Collections.Generic;
using GameplayFootball.Blunted;
using static GameplayFootball.Blunted.BluntMath;
using static GameplayFootball.GameDefines;
using static GameplayFootball.AnimUtils;
using static GameplayFootball.HumanoidUtils;
using static GameplayFootball.e_FunctionType;
using static GameplayFootball.e_Velocity;
using Vector3 = GameplayFootball.Blunted.Vector3;

namespace GameplayFootball
{
    public struct TimeNeeded
    {
        public uint usual_ms;
        public uint optimistic_ms;
    }

    /// <summary>src/gamedefines.hpp ForceSpot: forcefields consist of forcespots, representing a repelling or attracting
    /// force from a position, including linearity/etc parameters (original comment)</summary>
    public struct ForceSpot
    {
        public Vector3 origin;
        public e_MagnetType magnetType;
        public e_DecayType decayType;
        public float exp; // C++ constructor: 1.0f (use ForceSpot.Create())
        public float power;
        /// <summary>scaled #meters until effect is almost decimated</summary>
        public float scale;

        public static ForceSpot Create() { return new ForceSpot { exp = 1.0f }; }
    }

    /// <summary>src/gamedefines.hpp PassRating</summary>
    public sealed class PassRating
    {
        public int playerID;
        // 0 .. 1 == worst .. best
        public float odds; // what are the odds a pass to this player will complete?
        public float pos; // is this player in a good position?
        public float sit; // target's situational rating
        public float rating; // resulting rating

        public PassRating(int playerID, float odds, float pos, float sit)
        {
            this.playerID = playerID; this.odds = odds; this.pos = pos; this.sit = sit; rating = 0;
        }

        public void CalculateRating(float opportunism)
        {
            rating = (sit * 1.0f + odds * 1.0f) * 0.5f * (1 - opportunism) +
                     pos * opportunism;
        }
    }

    public static class AIfunctions
    {
        public static Vector3 AI_GetAdaptedInitialPos(Match match, Vector3 initialPosition)
        {
            return AI_GetAdaptedInitialPos(match, initialPosition, new Vector3(0, 0, (float)-100.0), (float)50.0, (float)1.5);
        }

        public static Vector3 AI_GetAdaptedInitialPos(Match match, Vector3 initialPosition, Vector3 focusPoint, float ballMagnetDistance = (float)50.0, float ballMagnetDistancePow = (float)1.5)
        {
            if (focusPoint.z == -100.0) focusPoint = match.GetBall().Predict(100).Get2D();

            Vector3 scaledFocusPoint = focusPoint;
            float width = (float)0.8;
            float depth = (float)0.4;
            if (scaledFocusPoint.x > pitchHalfW) scaledFocusPoint.x = pitchHalfW;
            if (scaledFocusPoint.x < -pitchHalfW) scaledFocusPoint.x = -pitchHalfW;
            if (scaledFocusPoint.y > pitchHalfH) scaledFocusPoint.y = pitchHalfH;
            if (scaledFocusPoint.y < -pitchHalfH) scaledFocusPoint.y = -pitchHalfH;
            scaledFocusPoint = scaledFocusPoint * new Vector3((float)(1.0 / pitchHalfW), (float)(1.0 / pitchHalfH), 0); // -1 .. 1

            Vector3 targetPos;
            Vector3 boundedInitialPosition = initialPosition;
            boundedInitialPosition.x = clamp(boundedInitialPosition.x, -1, 1);
            boundedInitialPosition.y = clamp(boundedInitialPosition.y, -1, 1);
            targetPos = boundedInitialPosition * new Vector3(depth, width, 0);

            Vector3 max = new Vector3((float)(1.0 - depth), (float)(1.0 - width), 0);
            targetPos += max * scaledFocusPoint;
            targetPos = targetPos * new Vector3(pitchHalfW, pitchHalfH, 0);

            Vector3 ballMagnetPos = focusPoint;
            Vector3 ballMagnetOffset = new Vector3(0);
            float ballDistance = (ballMagnetPos - targetPos).GetLength();
            if (ballDistance < ballMagnetDistance) ballMagnetOffset = (ballMagnetPos - targetPos) * MathF.Pow(((ballMagnetDistance - ballDistance) / ballMagnetDistance), ballMagnetDistancePow);
            targetPos += ballMagnetOffset;

            return targetPos;
        }

        public static Vector3 AI_GetAdaptedFormationPosition(Match match, Player player, float backXBound, float frontXBound, float lowYBound, float highYBound, float xFocus, float xFocusStrength, float yFocus, float yFocusStrength, Vector3 microFocus, float microFocusStrength, float midfieldFocus, float midfieldFocusStrength, bool useDynamicFormationPosition = true)
        {
            Team team = player.GetTeam();
            int side = team.GetSide();

            Vector3 position;
            if (useDynamicFormationPosition)
            {
                position = player.GetDynamicFormationEntry().position;
            }
            else
            {
                position = player.GetFormationEntry().position;
            }

            if (midfieldFocusStrength > 0.0f)
            {
                float midfieldPositionFactor = midfieldFocus * 2.0f - 1.0f; // -1 .. 1
                float stretchBias = clamp(1.0f - Math.Abs(position.x * 1.2f), 0.0f, 1.0f); // overstretch a bit so defenders/attackers are left alone
                stretchBias = curve(stretchBias, 1.0f);
                stretchBias *= midfieldFocusStrength;
                position.x = position.x * (1.0f - stretchBias) + midfieldPositionFactor * stretchBias;
            }

            float xLength = frontXBound - backXBound;
            position.x = backXBound + (position.x * 0.5f + 0.5f) * xLength;
            float yLength = highYBound - lowYBound;
            position.y = lowYBound + (position.y * -side * 0.5f + 0.5f) * yLength;

            Vector3 purePosition = position;

            if (xFocusStrength > 0.0f)
            {
                float bias = 1.0f - clamp(Math.Abs(xFocus - position.x) / Math.Abs(backXBound - frontXBound), 0.0f, 1.0f);
                bias = -MathF.Cos(bias * pi) * 0.5f + 0.5f;
                bias = (float)Math.Pow(bias, 0.8); // pow(float, double)
                bias *= xFocusStrength;
                position.x = position.x * (1.0f - bias) + xFocus * bias;
            }

            if (yFocusStrength > 0.0f)
            {
                float distance = clamp(Math.Abs(yFocus - position.y) / Math.Abs(highYBound - lowYBound), 0.0f, 1.0f);
                float bias = 1.0f - distance;
                bias *= 0.2f + 0.8f * Math.Abs(yFocus) / pitchHalfH;
                bias *= yFocusStrength;
                position.y = position.y * (1.0f - bias) + yFocus * bias;
            }

            if (microFocusStrength > 0.0f)
            {
                float homogeneousYInfluenceBias = 0.2f; // 1.0f == act as if everybody is on the same Y position
                float homogeneousYPositionBias = 0.4f; // 1.0f == don't influence player's resulting Y position
                float distStatic = ((microFocus - purePosition) * new Vector3(1, 1.0f - homogeneousYInfluenceBias, 0)).GetLength() / 50.0f;
                float dist = distStatic;

                if (dist < 1.0f)
                {
                    float microFocusBias = 1.0f;
                    microFocusBias *= 1.0f - dist;
                    microFocusBias = curve(microFocusBias, 0.3f);
                    float peakLocation = 0.15f;
                    float peakWidth = 0.25f;
                    float peakHeight = 0.1f;
                    microFocusBias += (1.0f - NormalizedClamp(Math.Abs(dist - peakLocation), 0.0f, peakWidth)) * peakHeight;
                    microFocusBias = clamp(microFocusBias, 0.0f, 1.0f);
                    microFocusBias *= microFocusStrength;

                    Vector3 microFocusPosition = microFocus * new Vector3(1, 1.0f - homogeneousYPositionBias, 1) + position * new Vector3(0, homogeneousYPositionBias, 0);
                    position = position * (1.0f - microFocusBias) + microFocusPosition * (microFocusBias);
                }
            }

            return position;
        }

        public static float AI_CalculatePassingOdds(Match match, Vector3 origin, Vector3 target, List<PlayerImage> opponentPlayerImages)
        {
            float currentOdds = (float)1.0;
            float targetDistance = (target - origin).GetLength();
            int checkCount = 1 + (int)Math.Ceiling(targetDistance * 1.0);
            Vector3 step = (target - origin) * (float)(1.0 / (float)checkCount) * (float)0.96; // * 0.96: we don't mind players standing behind target that much anyway
            for (int i = 1; i < checkCount + 1; i++)
            {
                Vector3 ballPos = origin + step * i;
                float currentDistance = i * (targetDistance / (float)checkCount);
                float maxOpponentDistance = (float)(0.5 + currentDistance * 0.25); // at this distance, opponents start being a threat
                for (int opp = 0; opp < opponentPlayerImages.Count; opp++)
                {
                    float opponentDistance = (opponentPlayerImages[opp].position - ballPos).GetLength();
                    float odds = clamp(opponentDistance, 0, maxOpponentDistance) / maxOpponentDistance;
                    if (odds < currentOdds) currentOdds = odds;
                }
            }
            currentOdds = (float)(currentOdds * 1.0);
            return currentOdds;
        }

        public static float AI_CalculatePassingOdds(Match match, PlayerImage thisPlayerImage, PlayerImage targetPlayerImage, List<PlayerImage> opponentPlayerImages)
        {
            thisPlayerImage.position = thisPlayerImage.position + thisPlayerImage.directionVec * thisPlayerImage.velocity * (float)0.1;
            targetPlayerImage.position = targetPlayerImage.position + targetPlayerImage.directionVec * targetPlayerImage.velocity * (float)0.5; // situation in half a second
            float currentOdds = AI_CalculatePassingOdds(match, thisPlayerImage.position, targetPlayerImage.position, opponentPlayerImages);
            return currentOdds;
        }

        public static void AI_GetPassRatings(Match match, int thisPlayerID, MentalImage mentalImage, float opportunism, List<PassRating> passRatings)
        {
            int teamID = match.GetPlayer(thisPlayerID).GetTeamID();
            PlayerImage thisPlayerImage = mentalImage.GetPlayerImage(thisPlayerID);
            var playerImages = new List<PlayerImage>();
            mentalImage.GetTeamPlayerImages(match.GetPlayer(thisPlayerID).GetTeamID(), thisPlayerID, playerImages);
            var opponentPlayerImages = new List<PlayerImage>();
            mentalImage.GetTeamPlayerImages(Math.Abs(teamID - 1), -1, opponentPlayerImages);
            for (int i = 0; i < opponentPlayerImages.Count; i++)
            {
                PlayerImage img = opponentPlayerImages[i];
                img.position = img.position + img.directionVec * img.velocity * (float)0.3; // situation in half a second
                opponentPlayerImages[i] = img;
            }

            int side = match.GetPlayer(thisPlayerID).GetTeam().GetSide();

            for (int i = 0; i < playerImages.Count; i++)
            {
                PlayerImage targetPlayerImage = mentalImage.GetPlayerImage(playerImages[i].playerID);
                float bodyDirPenalty = thisPlayerImage.directionVec.GetDotProduct((targetPlayerImage.position - thisPlayerImage.position).GetNormalized(new Vector3(side, 0, 0)));
                bodyDirPenalty = clamp(bodyDirPenalty, -1, 0) + 1; // 0 .. 1
                bodyDirPenalty = (float)(bodyDirPenalty * 0.7);
                bodyDirPenalty = (float)(bodyDirPenalty + 0.3); // 0.3 .. 1.0
                float odds = AI_CalculatePassingOdds(match, thisPlayerImage, targetPlayerImage, opponentPlayerImages);
                odds *= bodyDirPenalty;
                float goalDistance = (float)(clamp((new Vector3(pitchHalfW * -side, 0, 0) - thisPlayerImage.position).GetLength(), 8, 100) * 0.01); // ~= 0.18 .. 1.0
                float mateGoalDistance = (float)(clamp((new Vector3(pitchHalfW * -side, 0, 0) - playerImages[i].position).GetLength(), 8, 100) * 0.01);
                float pos = clamp((float)(0.5 + (goalDistance - mateGoalDistance) * 0.5), (float)0.3, (float)1.0);
                float sit = AI_GetSituationRating(match, playerImages[i].playerID, mentalImage);
                PassRating passRating = new PassRating(playerImages[i].playerID, (float)Math.Pow(odds, 0.8), (float)Math.Pow(pos, 0.7), (float)Math.Pow(sit, 0.6));
                passRating.CalculateRating(opportunism);
                passRatings.Add(passRating);
            }

            // C++: std::sort (not stable; ties are vanishingly rare with float ratings) - here a stable sort
            StableSort(passRatings, (a, b) => a.rating < b.rating);
        }

        public static float AI_GetSituationRating(Match match, int thisPlayerID, MentalImage mentalImage)
        {
            float currentSituation = (float)1.0;
            float safeDistance = (float)8.0; // bigger == safer

            PlayerImage thisPlayerImage = mentalImage.GetPlayerImage(thisPlayerID);
            var opponentPlayerImages = new List<PlayerImage>();
            mentalImage.GetTeamPlayerImages(Math.Abs(match.GetPlayer(thisPlayerID).GetTeamID() - 1), -1, opponentPlayerImages);

            thisPlayerImage.position = thisPlayerImage.position + thisPlayerImage.directionVec * thisPlayerImage.velocity * (float)0.5; // situation in half a second

            for (int i = 0; i < opponentPlayerImages.Count; i++)
            {
                PlayerImage img = opponentPlayerImages[i];
                img.position = img.position + img.directionVec * img.velocity * (float)0.5;
                opponentPlayerImages[i] = img;
                float situation = clamp((img.position - thisPlayerImage.position).GetLength(), 0, safeDistance) / safeDistance;
                situation = (float)Math.Pow(situation, 0.5);
                if (situation < currentSituation) currentSituation = situation;
            }

            float penalty = 0;
            Vector3 position = thisPlayerImage.position;
            // (original bug, kept: fabs(position > 50) - the comparison is inside the fabs, so only the positive side counts)
            if (position.x > 50) penalty += (Math.Abs(position.x) - 50);
            if (position.y > 32) penalty += (Math.Abs(position.y) - 32);
            currentSituation -= penalty;
            currentSituation = clamp(currentSituation, 0, 1);

            return currentSituation;
        }

        public static float AI_CalculateFreeSpace(Match match, MentalImage mentalImage, int teamID, Vector3 focusPos, float safeDistance = (float)8.0, float futureTime_sec = (float)0.3, bool ignoreKeeper = false)
        {
            float currentSituation = 0.0f;

            var opponentPlayerImages = new List<PlayerImage>();
            mentalImage.GetTeamPlayerImages(Math.Abs(teamID - 1), -1, opponentPlayerImages);

            for (int i = 0; i < opponentPlayerImages.Count; i++)
            {
                PlayerImage img = opponentPlayerImages[i];
                if (ignoreKeeper == false || img.dynamicFormationEntry.role != e_PlayerRole.e_PlayerRole_GK)
                {
                    img.position = img.position + img.movement * 0.2f; // slowness
                    Vector3 toFocusMovement = (focusPos - img.position).GetNormalized(0) * sprintVelocity * clamp(futureTime_sec - 0.2f, 0.0f, 1000.0f);
                    if (toFocusMovement.GetLength() > (focusPos - img.position).GetLength()) toFocusMovement = focusPos - img.position;
                    img.position += toFocusMovement;
                    opponentPlayerImages[i] = img;
                    float situation = 1.0f - clamp((img.position - focusPos).GetLength(), 0, safeDistance) / safeDistance;
                    currentSituation += situation;
                }
            }

            return 1.0f - NormalizedClamp(currentSituation, 0.0f, 2.5f);
        }

        public static float AI_GetOffsideLine(Match match, MentalImage mentalImage, int teamID, uint futureSim_ms = 0)
        {
            int side = match.GetTeam(teamID).GetSide();

            var opponentPlayerImages = new List<PlayerImage>();
            mentalImage.GetTeamPlayerImages(teamID, -1, opponentPlayerImages);

            int dudDeepestOpponent = 0;
            Vector3 deepestOpponentPosition = new Vector3(0);
            for (int i = 0; i < opponentPlayerImages.Count; i++)
            {
                PlayerImage img = opponentPlayerImages[i];
                img.position.x += img.movement.x * futureSim_ms * 0.001f;
                opponentPlayerImages[i] = img;
                if (opponentPlayerImages[i].position.x * side > opponentPlayerImages[dudDeepestOpponent].position.x * side)
                {
                    dudDeepestOpponent = i;
                }
            }

            for (int i = 0; i < opponentPlayerImages.Count; i++)
            {
                if (opponentPlayerImages[i].position.x * side > deepestOpponentPosition.x * side && i != dudDeepestOpponent)
                {
                    deepestOpponentPosition = opponentPlayerImages[i].position;
                }
            }

            float offsideLine = deepestOpponentPosition.x;
            if (mentalImage.GetBallPrediction(0).x * side > offsideLine * side)
            {
                offsideLine = mentalImage.GetBallPrediction(0).x;
            }

            if (offsideLine * side < 0) offsideLine = (float)(0.01 * -side);
            offsideLine = clamp(offsideLine, -pitchHalfW, pitchHalfW);

            return offsideLine;
        }

        public static float veloExpFactor(float velo)
        {
            return MathF.Pow(clamp(velo / sprintVelocity, 0.0f, 1.0f), 2.5f) * 3.0f;
        }

        public static void AI_GetBestDribbleMovement(Match match, int thisPlayerID, MentalImage mentalImage, ref Vector3 desiredDirection, ref float desiredVelocity, TeamTactics teamTactics)
        {
            Player player = match.GetPlayer(thisPlayerID);
            Vector3 myPos = player.GetPosition();
            Vector3 myMov = player.GetMovement();

            float offenseFactor = 0.7f + teamTactics.userProperties.GetReal("dribble_offensiveness", 0.5f) * 0.05f + AI_GetMindSet(player.GetDynamicFormationEntry().role) * 0.05f;
            float powerMultiplier = 1.0f; // should alter (average) resulting velocity
            float future_sec = 0.25f;

            Team team = player.GetTeam();
            int side = team.GetSide();

            var opponentPlayerImages = new List<PlayerImage>();
            var opponents = new List<Player>();
            AI_GetClosestPlayers(match.GetTeam(Math.Abs(team.GetID() - 1)), myPos, false, opponents, 5);
            for (int i = 0; i < opponents.Count; i++)
            {
                opponentPlayerImages.Add(mentalImage.GetPlayerImage(opponents[i].GetID()));
            }

            float nearBackline = NormalizedClamp(Math.Abs(player.GetPosition().x) / pitchHalfW, 0.0f, 1.0f);
            float centerModifierInv = 1.0f - MathF.Pow(nearBackline, 2.0f); // near the end of the pitch, we want to get inside again
            centerModifierInv *= 0.5f; // stop going to the sides! (original comment)
            Vector3 oppGoalPos = new Vector3(-side * pitchHalfW, myPos.y * (1.0f - teamTactics.userProperties.GetReal("dribble_centermagnet", 0.5f)) * centerModifierInv, 0);

            var forceField = new List<ForceSpot>();

            for (int i = 0; i < opponentPlayerImages.Count; i++)
            {
                PlayerImage oppImg = opponentPlayerImages[i];
                ForceSpot spot = ForceSpot.Create();
                Vector3 oppPos = oppImg.position + oppImg.movement * future_sec;
                spot.origin = oppPos;
                spot.magnetType = e_MagnetType.e_MagnetType_Repel;
                spot.decayType = e_DecayType.e_DecayType_Variable;
                spot.power = 2.0f * powerMultiplier;
                spot.scale = 10.0f;
                spot.exp = 1.0f;
                forceField.Add(spot);
            }

            {
                // sidelines
                ForceSpot spot = ForceSpot.Create();
                spot.origin = new Vector3(myPos.x, (pitchHalfH + 5.0f) * signSide(myPos.y), 0);
                spot.magnetType = e_MagnetType.e_MagnetType_Repel;
                spot.decayType = e_DecayType.e_DecayType_Variable;
                spot.power = 4.0f * powerMultiplier;
                spot.scale = 20.0f;
                spot.exp = 0.7f;
                forceField.Add(spot);
                spot.origin = new Vector3((pitchHalfW + 5.0f) * signSide(myPos.x), myPos.y, 0);
                spot.magnetType = e_MagnetType.e_MagnetType_Repel;
                spot.decayType = e_DecayType.e_DecayType_Variable;
                spot.power = 4.0f * powerMultiplier;
                spot.scale = 20.0f;
                spot.exp = 0.7f;
                forceField.Add(spot);
            }

            {
                // goal
                ForceSpot spot = ForceSpot.Create();
                spot.origin = oppGoalPos;
                spot.magnetType = e_MagnetType.e_MagnetType_Attract;
                spot.decayType = e_DecayType.e_DecayType_Constant;
                spot.power = offenseFactor * powerMultiplier;
                forceField.Add(spot);
            }

            Vector3 forceFieldMovement = AI_GetForceFieldMovement(forceField, myPos + myMov * future_sec, 1.0f);
            desiredDirection = forceFieldMovement.GetNormalized(player.GetDirectionVec());
            desiredVelocity = clamp(forceFieldMovement.GetLength() * distanceToVelocityMultiplier, idleVelocity, sprintVelocity);
            desiredVelocity = RangeVelocity(desiredVelocity);
        }

        public static Vector3 AI_GetForceFieldMovement(List<ForceSpot> forceField, Vector3 currentPos, float attractorDampingDistance = 10)
        {
            Vector3 cumulVec = new Vector3(0);
            float cumulForce = 0.0f;

            for (int i = 0; i < forceField.Count; i++)
            {
                ForceSpot forceSpot = forceField[i];
                float distance, intensity;
                distance = (forceSpot.origin - currentPos).GetLength();
                if (forceSpot.decayType == e_DecayType.e_DecayType_Constant)
                {
                    intensity = 1.0f;
                }
                else
                {
                    intensity = clamp(1.0f - distance / forceSpot.scale, 0.0f, 1.0f);
                    if (forceSpot.exp != 1.0f) intensity = MathF.Pow(intensity, forceSpot.exp);
                }

                if (intensity > 0.0f)
                {
                    Vector3 relativeOrigin = forceSpot.origin - currentPos;
                    relativeOrigin.Normalize(0);
                    if (forceSpot.magnetType == e_MagnetType.e_MagnetType_Repel)
                    {
                        relativeOrigin = -relativeOrigin;
                    }
                    else
                    {
                        if (distance < attractorDampingDistance) relativeOrigin *= distance / attractorDampingDistance;
                    }
                    float force = forceSpot.power * intensity;
                    cumulVec += relativeOrigin * force;
                    cumulForce += force;
                }
            }

            if (cumulForce == 0.0f) return new Vector3(0); else return (cumulVec / cumulForce) * sprintVelocity;
        }

        public static TimeNeeded AI_GetTimeNeededForDistance_ms(Vector3 playerPos, Vector3 playerMovement, Vector3 targetPos, float maxVelocity = sprintVelocity, bool precise = false, int maxTime_ms = -1, bool debug = false)
        {
            TimeNeeded result = new TimeNeeded();

            float optimizeDist = 16.0f;
            if (precise) optimizeDist = 48.0f;
            float initialDist = (playerPos - targetPos).GetLength();
            uint defaultOptimizedTime_ms = (uint)(int)MathF.Round((targetPos - (playerPos + playerMovement * 0.2f)).GetLength() / (maxVelocity * 0.75f) * 1000, MidpointRounding.AwayFromZero);
            if (initialDist > optimizeDist)
            {
                result.usual_ms = defaultOptimizedTime_ms;
                result.optimistic_ms = unchecked(result.usual_ms - 200);
                return result;
            }

            Vector3 currentPos = playerPos;
            Vector3 currentMovement = playerMovement;

            float ffo = 0.1f; // in front of foot offset (ideal ball position)
            if (currentMovement.GetLength() > idleDribbleSwitch)
            {
                currentPos += currentMovement.GetNormalized() * ffo;
                currentPos += currentMovement * 0.01f;
            }
            else
            {
                currentPos += (targetPos - playerPos).GetNormalized(0) * ffo;
            }

            uint currentTime_ms = 0;
            uint timeStep_ms = 10;
            uint changeTime_ms = 700;

            float radius_usual = 0.28f; // starting distance from our base position where we can reach balls (effectively: leg extension length)
            float radius_optimistic = 0.9f;
            float resultingRadius_usual = radius_usual; // initial value > 0 because we don't want division by zero
            bool foundOptimisticTime = false;

            float adaptedMaxVelocity = maxVelocity * 0.94f; // the last part of maxvelocity is very hard to attain (original comment)

            while (true)
            {
                float bias = clamp((float)currentTime_ms / (float)changeTime_ms, 0.0f, 1.0f);

                if (bias >= 1.0f)
                {
                    float remainingDistance_usual = clamp((targetPos - currentPos).GetLength() - radius_usual, 0.0f, 100000.0f);
                    result.usual_ms = (uint)(currentTime_ms + (remainingDistance_usual / adaptedMaxVelocity) * 1000);
                    resultingRadius_usual = radius_usual + remainingDistance_usual;
                    if (!foundOptimisticTime)
                    {
                        float remainingDistance_optimistic = clamp((targetPos - currentPos).GetLength() - radius_optimistic, 0.0f, 100000.0f);
                        result.optimistic_ms = (uint)(currentTime_ms + (remainingDistance_optimistic / adaptedMaxVelocity) * 1000);
                    }
                    break;
                }
                else
                {
                    currentMovement.x = playerMovement.x * (1.0f - bias);
                    currentMovement.y = playerMovement.y * (1.0f - bias);

                    currentPos.x += currentMovement.x * timeStep_ms * 0.001f;
                    currentPos.y += currentMovement.y * timeStep_ms * 0.001f;

                    radius_usual += adaptedMaxVelocity * bias * timeStep_ms * 0.001f;
                    radius_optimistic += adaptedMaxVelocity * bias * timeStep_ms * 0.001f;

                    float targetDistance = (targetPos - currentPos).GetLength();
                    if ((targetDistance < radius_optimistic || (maxTime_ms != -1 && currentTime_ms > (uint)maxTime_ms)) && !foundOptimisticTime)
                    {
                        result.optimistic_ms = currentTime_ms;
                        foundOptimisticTime = true;
                    }
                    if (targetDistance < radius_usual || (maxTime_ms != -1 && currentTime_ms > (uint)maxTime_ms))
                    {
                        resultingRadius_usual = radius_usual;
                        result.usual_ms = currentTime_ms;
                        break;
                    }
                }

                currentTime_ms += timeStep_ms;
            }

            if (maxTime_ms != -1 && currentTime_ms > (uint)maxTime_ms)
            {
                result.usual_ms = Math.Max(defaultOptimizedTime_ms, (currentTime_ms + 100) * 2);
                if (!foundOptimisticTime) result.optimistic_ms = result.usual_ms;
                return result;
            }

            if (result.usual_ms == 0)
            {
                result.usual_ms = (uint)(int)MathF.Round(clamp((targetPos - playerPos).GetLength() / resultingRadius_usual, 0.0f, 1.0f) * 10, MidpointRounding.AwayFromZero);
                result.optimistic_ms = result.usual_ms;
            }

            return result;
        }

        sealed class PossibleChoice
        {
            public float rating = -10000.0f;
            public int timeNeeded_ms = -10;
            public int time_ms = -10;
        }

        public static uint AI_GetToBallMovement(Match match, MentalImage mentalImage, Player player, Vector3 desiredDirection, float desiredVelocityFloat, ref Vector3 bestDirection, ref float bestVelocityFloat, ref Vector3 bestLookAt, float haste = 0.0f)
        {
            Vector3 playerPos = player.GetPosition();

            float movementWeight = 1.0f;
            float timeWeight = 0.0f;
            float perpendicularWeight = 0.1f;
            float previousTargetWeight = 0.0f;

            Vector3 adaptedDesiredDirection = desiredDirection;

            Line ballLine = new Line(mentalImage.GetBallPrediction(0).Get2D(), mentalImage.GetBallPrediction(1000).Get2D());
            ballLine.GetDistanceToPoint(playerPos, out float u);
            Vector3 playerBallShortestTargetPos = ballLine.GetVertex(0) + (ballLine.GetVertex(1) - ballLine.GetVertex(0)) * u;

            // quantize desired direction in ball space (original)
            Vector3 ballSpaceDirection = (mentalImage.GetBallPrediction(0).Get2D() - mentalImage.GetBallPrediction(1000).Get2D()).GetNormalized(adaptedDesiredDirection);
            float toBallSpaceAngle = ballSpaceDirection.GetAngle2D();
            Vector3 adaptedDesiredDirectionBallSpace = adaptedDesiredDirection.GetRotated2D(-toBallSpaceAngle);
            int directions = 16;
            float angle = adaptedDesiredDirectionBallSpace.GetAngle2D();
            angle /= pi * 2.0f;
            angle = MathF.Round(angle * directions, MidpointRounding.AwayFromZero);
            angle /= directions;
            angle *= pi * 2.0f;
            float bias = 1.0f;
            adaptedDesiredDirectionBallSpace = (adaptedDesiredDirectionBallSpace * (float)(1.0 - bias) + (new Vector3(1, 0, 0).GetRotated2D(angle) * bias)).GetNormalized(adaptedDesiredDirectionBallSpace);
            adaptedDesiredDirection = adaptedDesiredDirectionBallSpace.GetRotated2D(toBallSpaceAngle);

            Vector3 desiredMovement = adaptedDesiredDirection * desiredVelocityFloat;

            if (haste > 0.0f)
            {
                movementWeight = 0.0f;
                timeWeight = 1.0f;
                perpendicularWeight = 0.0f;
            }

            PossibleChoice bestChoice = new PossibleChoice();

            uint startTime_ms = (uint)clamp(player.GetTimeNeededToGetToBall_ms(), 40, ballPredictionSize_ms - 10);
            Vector3 ballPrediction = mentalImage.GetBallPrediction(startTime_ms);
            if (Math.Abs(ballPrediction.x) > pitchHalfW - 0.2f ||
                Math.Abs(ballPrediction.y) > pitchHalfH - 0.2f)
            {
                startTime_ms = 80;
            }

            int previousDesiredTargetTime_ms = player.GetDesiredTimeToBall_ms();
            int timeNeededToGetToBall_ms = player.GetTimeNeededToGetToBall_ms();

            Vector3 ballMovementRough = (mentalImage.GetBallPrediction((uint)(player.GetTimeNeededToGetToBall_ms() + 10)) - mentalImage.GetBallPrediction((uint)player.GetTimeNeededToGetToBall_ms())).Get2D() * 100.0f;
            Vector3 ballDirectionRough = ballMovementRough.GetNormalized(adaptedDesiredDirection);

            uint timeStep = 1;
            for (uint time_ms = startTime_ms; time_ms < ballPredictionSize_ms; time_ms += 10 * timeStep)
            {
                bool forced = false;

                Vector3 targetPos = mentalImage.GetBallPrediction(time_ms);

                if (Math.Abs(targetPos.x) > pitchHalfW - 0.2f ||
                    Math.Abs(targetPos.y) > pitchHalfH - 0.2f)
                {
                    forced = true;
                }

                if (!forced) if (targetPos.z >= 1.0f) continue; // unattainable

                targetPos = targetPos.Get2D();

                TimeNeeded timeNeeded = AI_GetTimeNeededForDistance_ms(playerPos, player.GetMovement(), targetPos, player.GetMaxVelocity(), true, (int)time_ms);
                uint timeNeeded_ms = timeNeeded.usual_ms;

                timeStep = (uint)Math.Min(Math.Max((int)MathF.Round(unchecked((int)(timeNeeded_ms - time_ms)) * 0.05f, MidpointRounding.AwayFromZero) - 5, 1), 10); // if ball is going to be too far away anyway, optimize by skipping 'frames'

                if (timeNeeded_ms <= time_ms)
                {
                    float dot = (targetPos - playerPos).GetNormalized(0).GetDotProduct(ballDirectionRough);

                    float justInTimeFactor = clamp(player.GetTimeNeededToGetToBall_ms() / (float)time_ms, 0.0f, 1.0f); // lower == more time to spare
                    if (justInTimeFactor < 0.35f) forced = true; // takes too long relative to how long it could take
                    if (dot > 0.0f) forced = true; // too shallow angle, just go to ball already

                    float targetDistance = (targetPos - playerPos).GetLength();
                    float targetVelocity = clamp(targetDistance * distanceToVelocityMultiplier, idleVelocity, sprintVelocity);
                    Vector3 targetMovement = (targetPos - playerPos).GetNormalized(0) * targetVelocity;

                    float movementRating = 1.0f - NormalizedClamp((desiredMovement - targetMovement).GetLength(), 0.0f, sprintVelocity);
                    float directionRating = 1.0f - NormalizedClamp(Math.Abs(adaptedDesiredDirection.GetAngle2D(targetMovement.GetNormalized(adaptedDesiredDirection))), 0.0f, 0.5f * pi);
                    movementRating = movementRating * 0.4f + directionRating * 0.6f; // directionrating omits velocity and therefore has another quality

                    float timeRating = 1.0f - NormalizedClamp(time_ms, 0, 5000);

                    float perpendicularRating = 1.0f - NormalizedClamp((playerBallShortestTargetPos - targetPos).GetLength(), 0, 2.0f * sprintVelocity);

                    float previousTargetRating = 0.0f;
                    if (previousDesiredTargetTime_ms >= timeNeededToGetToBall_ms)
                    {
                        previousTargetRating = 1.0f - Math.Abs(previousDesiredTargetTime_ms - timeNeededToGetToBall_ms) / 500.0f;
                    }

                    float rating = movementRating * movementWeight +
                                   timeRating * timeWeight +
                                   perpendicularRating * perpendicularWeight +
                                   previousTargetRating * previousTargetWeight;

                    if (rating > bestChoice.rating || (forced && bestChoice.time_ms == -10))
                    {
                        bestChoice.rating = rating;
                        bestChoice.time_ms = (int)time_ms;
                        bestChoice.timeNeeded_ms = (int)timeNeeded_ms;
                    }
                }

                if (forced)
                {
                    if (bestChoice.time_ms == -10)
                    { // this happens if timeNeeded_ms > time_ms
                        bestChoice.time_ms = (int)time_ms;
                        bestChoice.timeNeeded_ms = (int)time_ms; // just fake it - get as close as possible
                    }
                    break;
                }
            }

            if (bestChoice.time_ms == -10)
            {
                bestChoice.time_ms = (int)(ballPredictionSize_ms - 10);
                bestChoice.timeNeeded_ms = (int)(ballPredictionSize_ms - 10);
            }

            Vector3 targetPos2 = mentalImage.GetBallPrediction((uint)bestChoice.time_ms).Get2D();
            float distance = (targetPos2 - playerPos).GetLength();
            bestDirection = (targetPos2 - playerPos).GetNormalized(player.GetDirectionVec());

            float bestVelocityTimeBased = clamp((bestChoice.timeNeeded_ms / (float)bestChoice.time_ms) * player.GetMaxVelocity(), idleVelocity, sprintVelocity);
            bestVelocityFloat = bestVelocityTimeBased;
            if (bestChoice.time_ms > 250) bestVelocityFloat = bestVelocityFloat * 0.97f + player.GetFloatVelocity() * 0.03f;

            Vector3 lookAtBall = (mentalImage.GetBallPrediction(20).Get2D() - playerPos).GetNormalized(adaptedDesiredDirection);
            Vector3 lookAtDirection = bestDirection;
            Vector3 lookAtDesiredDir;
            if (bestChoice.time_ms < 100)
            {
                lookAtDesiredDir = adaptedDesiredDirection;
            }
            else
            {
                if (FloatToEnumVelocity(bestVelocityFloat) != e_Velocity_Idle)
                {
                    lookAtDesiredDir = adaptedDesiredDirection.GetClamped2D(lookAtBall, lookAtDirection);
                }
                else
                {
                    lookAtDesiredDir = adaptedDesiredDirection;
                }
            }
            bestLookAt = playerPos + lookAtBall.GetRotated2D(clamp(lookAtDesiredDir.GetAngle2D(lookAtBall) * 1.0f, -0.25f * pi, 0.25f * pi)) * 10.0f;

            return (uint)bestChoice.time_ms;
        }

        public static uint AI_GetBallControlMovement(MentalImage mentalImage, Player player, Vector3 desiredDirection, float desiredVelocityFloat, ref Vector3 bestDirection, ref float bestVelocityFloat, ref Vector3 bestLookAt)
        {
            uint desiredTimeToBall_ms = 250 + defaultTouchOffset_ms;
            Vector3 toBallMovement = mentalImage.GetBallPrediction(desiredTimeToBall_ms).Get2D() - player.GetPosition();
            float toBallDistance = toBallMovement.GetLength();

            float manualDirectionStartDistanceThreshold = 0.2f;
            float manualDirectionEndDistanceThreshold = 0.4f;
            float autoDirectionBias = 1.0f;
            if (toBallDistance < manualDirectionEndDistanceThreshold)
            {
                autoDirectionBias = MathF.Pow(NormalizedClamp(toBallDistance, manualDirectionStartDistanceThreshold, manualDirectionEndDistanceThreshold), 0.5f);
            }
            Vector3 autoDirection = toBallMovement.GetNormalized(player.GetDirectionVec());
            Vector3 manualDirection = player.GetDirectionVec();
            bestDirection = autoDirection * autoDirectionBias + manualDirection * (1.0f - autoDirectionBias);
            bestDirection.Normalize(player.GetDirectionVec());

            Vector3 bestLookDirection = bestDirection;

            float toBallVelocity = toBallDistance * distanceToVelocityMultiplier;
            bestVelocityFloat = toBallVelocity;

            if (bestVelocityFloat < dribbleVelocity)
            { // don't quantize low velos
            }
            else
            {
                float clampedDesiredVelocityFloat = clamp(desiredVelocityFloat, bestVelocityFloat, bestVelocityFloat + 8.0f);
                bestVelocityFloat = clampedDesiredVelocityFloat;
                if (RangeVelocity(bestVelocityFloat) < bestVelocityFloat) bestVelocityFloat = bestVelocityFloat * 0.9f + RangeVelocity(bestVelocityFloat) * 0.1f;
                if (RangeVelocity(bestVelocityFloat) > bestVelocityFloat) bestVelocityFloat = bestVelocityFloat * 0.1f + RangeVelocity(bestVelocityFloat) * 0.9f;
            }

            bestLookAt = player.GetPosition() + bestLookDirection * 10.0f;

            return (uint)player.GetTimeNeededToGetToBall_ms();
        }

        public static bool AI_HasPossession(Ball ball, Player player)
        {
            Vector3 playerMovement = player.GetMovement();
            if ((player.GetPosition() - ball.Predict(0)).GetLength() > 5.0) return false;
            if (Math.Abs(ball.Predict(0).z) > 0.5) return false;

            bool distanceOK = true;
            float radius = 1.0f;
            Vector3 center = player.GetPosition() + player.GetMovement() * 0.05f + player.GetDirectionVec() * 0.1f;
            if ((ball.Predict(0).Get2D() - center).GetLength() > radius) distanceOK = false;

            bool movementOK = true;
            Vector3 ballMovement3D = (ball.Predict(10) - ball.Predict(0)) * 100.0f;
            if ((ballMovement3D - playerMovement).GetLength() > 6.0f) movementOK = false;

            if (distanceOK && movementOK) return true; else return false;
        }

        public static float AI_GetTeamPossessionFactor(Match match, Team team)
        {
            int t1 = team.GetTimeNeededToGetToBall_ms();
            int t2 = match.GetTeam(Math.Abs(team.GetID() - 1)).GetTimeNeededToGetToBall_ms();
            int amount = t2 - t1;
            float factor = (float)((float)amount / 5000.0); // ~ -1 .. 1
            factor = clamp((float)(factor * 0.5 + 0.5), 0, 1); // 0 .. 1
            return factor;
        }

        public static Player AI_GetClosestPlayer(Team team, Vector3 position, bool onlyAIControlled, Player except = null)
        {
            List<Player> players = team.GetAllPlayers();
            float closestDistance = 10000;
            Player closestPlayer = null;
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i].IsActive() && players[i] != except)
                {
                    float distance = (players[i].GetPosition() - position).GetLength();
                    if (distance < closestDistance)
                    {
                        if (!onlyAIControlled || !team.IsHumanControlled(players[i].GetID()))
                        {
                            closestDistance = distance;
                            closestPlayer = players[i];
                        }
                    }
                }
            }
            return closestPlayer;
        }

        public static void AI_GetClosestPlayers(Team team, Vector3 position, bool onlyAIControlled, List<Player> result, int playerCount = 3)
        {
            List<Player> players = team.GetAllPlayers();
            // std::multimap<float, Player*>: sorted by distance, equal distances in insertion order
            var tmpResult = new List<KeyValuePair<float, Player>>();
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i].IsActive())
                {
                    float distance = (players[i].GetPosition() - position).GetLength();
                    if ((!onlyAIControlled) ||
                        (onlyAIControlled && !team.IsHumanControlled(players[i].GetID())))
                    {
                        tmpResult.Add(new KeyValuePair<float, Player>(distance, players[i]));
                    }
                }
            }
            StableSort(tmpResult, (a, b) => a.Key < b.Key);
            for (int i = 0; i < playerCount && i < tmpResult.Count; i++)
            {
                result.Add(tmpResult[i].Value);
            }
        }

        public static Player AI_GetBestSwitchTargetPlayer(Match match, Team team, Vector3 desiredMovement)
        {
            Vector3 actionPosition = match.GetDesignatedPossessionPlayer().GetPosition() * 0.5f +
                                     match.GetBall().Predict(100).Get2D() * 0.5f;
            Vector3 defensePosition = (actionPosition * new Vector3(1.0f, 0.8f, 0.0f)) + new Vector3(team.GetSide() * 4.0f, 0.0f, 0.0f);
            Vector3 offensePosition = (actionPosition * new Vector3(1.0f, 0.8f, 0.0f)) + new Vector3(-team.GetSide() * 8.0f, 0.0f, 0.0f);
            defensePosition = defensePosition * 0.8f + team.GetDesignatedTeamPossessionPlayer().GetPosition() * 0.2f;

            float offenseBias = team.GetFadingTeamPossessionAmount() - 0.5f;
            offenseBias = offenseBias * 0.2f + clamp(team.GetTeamPossessionAmount() - 0.5f, 0.0f, 1.0f) * 0.8f; // more direct, more urgent
            offenseBias = clamp((float)((offenseBias - 0.5f) * 2.0 + 0.5f), 0.0f, 1.0f); // make more binary
            offenseBias = clamp(MathF.Pow(offenseBias, 1.5f), 0.0f, 1.0f); // tend towards defensive

            Vector3 resultingPosition = defensePosition * (1.0f - offenseBias) + offensePosition * offenseBias;

            var teamPlayers = new List<Player>();
            AI_GetClosestPlayers(team, resultingPosition, true, teamPlayers, 8);
            teamPlayers.RemoveAll(p => p.GetFormationEntry().role == e_PlayerRole.e_PlayerRole_GK);

            if (teamPlayers.Count == 0) return null;

            int bestPlayerIndex = 0; // closest player - sorted first in teamplayers array

            float tooLateDistance = 1.0f;
            Player designated = match.GetDesignatedPossessionPlayer();
            if (designated.GetTeamID() != team.GetID())
            {
                Player opp = designated;
                Vector3 goalPos = new Vector3(team.GetSide() * pitchHalfW, 0.0f, 0.0f);
                float oppGoalDist = (goalPos - (opp.GetPosition() + opp.GetMovement() * 0.5f)).GetLength();
                for (int i = 0; i < teamPlayers.Count; i++)
                {
                    float mateGoalDist = (goalPos - (teamPlayers[i].GetPosition() + teamPlayers[i].GetMovement() * 0.5f)).GetLength();
                    if (mateGoalDist < oppGoalDist + tooLateDistance + clamp(oppGoalDist * 0.1f, 0.0f, 3.0f))
                    { // doesn't matter much when opp is still far away from goal
                        bestPlayerIndex = i;
                        break;
                    }
                }
            }

            return teamPlayers[bestPlayerIndex];
        }

        public static void AI_GetAutoPass(e_FunctionType passType, Vector3 vector, out Vector3 resultingDirection, out float resultingPower)
        {
            float heightOffset = 0.11f;
            float powerFactor = 1.8f;
            float distanceExp = 1.4f;
            if (passType == e_FunctionType_HighPass)
            {
                heightOffset = 0.45f - NormalizedClamp(vector.GetLength(), 0.0f, 60.0f) * 0.15f;
                powerFactor = 1.15f;
                distanceExp = 1.4f;
            }
            resultingDirection = (vector.GetNormalized(0) + new Vector3(0, 0, heightOffset)).GetNormalized(0);
            resultingPower = MathF.Pow(NormalizedClamp(vector.GetLength(), 0.0f, 60.0f), distanceExp) * powerFactor;
        }

        public static void AI_GetPass(Player player, e_FunctionType passType, Vector3 inputDirection, float inputPower, float autoDirectionBias, float autoPowerBias, ref Vector3 resultingDirection, ref float resultingPower, ref Player targetPlayer, Player forcedTargetPlayer = null)
        {
            bool fullAutoDirection = false;
            bool fullAutoPower = false;
            if (player.GetExternalController() != null)
            {
                if (((HumanController)player.GetExternalController()).GetHIDevice().GetDeviceType() == e_HIDeviceType.e_HIDeviceType_Keyboard)
                {
                    fullAutoDirection = true;
                }
            }

            float adaptedAutoDirectionBias = autoDirectionBias;
            float adaptedAutoPowerBias = autoPowerBias;

            Vector3 playerPos = player.GetPosition() + player.GetMovement().GetNormalized(0) * 0.2f; // + ffo (original)
            if (player.TouchAnim())
            {
                playerPos = player.GetTouchPos().Get2D();
            }

            Vector3 manualTarget = playerPos + inputDirection * clamp(inputPower * 60.0f, 1.0f, 100.0f);

            var players = new List<Player>();
            player.GetTeam().GetActivePlayers(players);
            if (players.Count < 2)
            {
                resultingDirection = player.GetDirectionVec();
                resultingPower = 1.0f;
                targetPlayer = player;
                fullAutoDirection = false;
                fullAutoPower = false;
                adaptedAutoDirectionBias = 0.0f;
                adaptedAutoPowerBias = 0.0f;
            }

            Player bestTargetPlayer = player;
            Vector3 autoTarget = manualTarget;
            if (forcedTargetPlayer != null)
            {
                bestTargetPlayer = forcedTargetPlayer;
                float passDuration = 0.3f + (forcedTargetPlayer.GetPosition() - playerPos).GetLength() * 0.05f; // educated guess
                passDuration = MathF.Pow(clamp(passDuration, 0.0f, 1.0f), 0.7f) * 0.7f;
                autoTarget = forcedTargetPlayer.GetPosition() +
                             forcedTargetPlayer.GetMovement() * passDuration; // correct for pass duration
            }
            else
            {
                float bestRating = 10000;
                autoTarget = playerPos;
                for (int i = 0; i < players.Count; i++)
                {
                    if (players[i] != player)
                    {
                        float passDuration = 0.3f + (players[i].GetPosition() - playerPos).GetLength() * 0.05f; // educated guess
                        passDuration = MathF.Pow(clamp(passDuration, 0.0f, 1.0f), 0.7f) * 0.7f;
                        Vector3 targetPos = players[i].GetPosition() +
                                            players[i].GetMovement() * passDuration;
                        float distanceRating = MathF.Pow(NormalizedClamp((targetPos - manualTarget).GetLength(), 0.0f, 70.0f), 0.8f) * 0.8f;
                        float angleRating = Math.Abs((targetPos - playerPos).GetNormalized(0).GetAngle2D(inputDirection) / (1.0f * pi)) * 1.0f;
                        if (distanceRating + angleRating < bestRating)
                        {
                            bestRating = distanceRating + angleRating;
                            bestTargetPlayer = players[i];
                            autoTarget = targetPos;
                        }
                    }
                }
            }
            targetPlayer = bestTargetPlayer;

            Vector3 autoTargetRel = autoTarget - playerPos;
            Vector3 manualTargetRel = manualTarget - playerPos;

            if (forcedTargetPlayer != null || (fullAutoDirection && fullAutoPower))
            {
                adaptedAutoDirectionBias = (float)1.0;
                adaptedAutoPowerBias = (float)1.0;
            }
            else
            {
                float maxAllowedDistance = 50.0f;
                float distanceFactor = (float)(1.0 - MathF.Pow(clamp((autoTargetRel - manualTargetRel).GetLength() / maxAllowedDistance, 0.0f, 1.0f), 1.5f));
                float proximityBonus = MathF.Pow(1.0f - NormalizedClamp((playerPos - autoTarget).GetLength(), 0.0f, 12.0f), 0.5f);
                if (fullAutoDirection)
                {
                    adaptedAutoDirectionBias = 1.0f;
                }
                else
                {
                    adaptedAutoDirectionBias *= distanceFactor;
                    adaptedAutoDirectionBias = MathF.Pow(adaptedAutoDirectionBias, 1.0f - proximityBonus * 0.9f);
                }
                if (fullAutoPower)
                {
                    adaptedAutoPowerBias = 1.0f;
                }
                else
                {
                    adaptedAutoPowerBias *= distanceFactor;
                    adaptedAutoPowerBias = clamp((float)(adaptedAutoPowerBias * (1.0 + proximityBonus)), 0.0f, 1.0f);
                }
            }

            // not in the original: the modern profile caps the help a human gets (the proximity bonus above can
            // otherwise raise a 10% assist to 80% next to a team mate). Keyboards keep their full auto direction:
            // eight digital directions cannot aim.
            GameplayProfile profile = player.GetMatch().GetGameplayProfile();
            if (profile.IsModern && player.GetExternalController() != null && forcedTargetPlayer == null)
            {
                if (!fullAutoDirection) adaptedAutoDirectionBias = Math.Min(adaptedAutoDirectionBias, profile.MaxAssist);
                if (!fullAutoPower) adaptedAutoPowerBias = Math.Min(adaptedAutoPowerBias, profile.MaxAssist);
            }

            Vector3 offset;
            if (passType == e_FunctionType_LongPass)
            {
                float targetDistance = autoTargetRel.GetLength() * adaptedAutoDirectionBias +
                                       manualTargetRel.GetLength() * (1.0f - adaptedAutoDirectionBias);
                offset = new Vector3(-player.GetTeam().GetSide() * targetDistance * 0.2f, 0, 0);
                autoTargetRel += offset;
                manualTargetRel += offset;
            }

            Vector3 resultingTargetRel = (autoTargetRel.GetNormalized(0) * adaptedAutoDirectionBias + manualTargetRel.GetNormalized(0) * (1.0f - adaptedAutoDirectionBias)).GetNormalized(manualTarget);
            resultingTargetRel *= (float)(autoTargetRel.GetLength() * adaptedAutoPowerBias + manualTargetRel.GetLength() * (1.0f - adaptedAutoPowerBias));

            AI_GetAutoPass(passType, resultingTargetRel, out resultingDirection, out resultingPower);
        }

        /// <summary>this is to get a 'rough' idea of where to shoot, so we can pick the proper animation. exact direction will be tweaked later on. (original comment)</summary>
        public static Vector3 AI_GetShotDirection(Player player, Vector3 inputDirection, float autoDirectionBias = 1.0f)
        {
            Vector3 manualDirection = inputDirection;

            Vector3 goalPos = new Vector3(player.GetTeam().GetSide() * -pitchHalfW, 0, 0);
            Vector3 toGoal = (goalPos - (player.GetPosition() + player.GetMovement() * 0.12f)).GetNormalized(0);
            float relAngle = toGoal.GetAngle2D(inputDirection);
            float sideFactor = clamp((relAngle / pi) / 0.5f, -1.0f, 1.0f);
            sideFactor = MathF.Pow(Math.Abs(sideFactor), 0.7f) * signSide(sideFactor);
            goalPos.y = sideFactor * goalHalfWidth * 0.9f * player.GetTeam().GetSide();
            Vector3 autoDirection = (goalPos - (player.GetPosition() + player.GetMovement() * 0.12f)).GetNormalized(0);

            return (manualDirection * (1.0f - autoDirectionBias) + autoDirection * autoDirectionBias).GetNormalized(inputDirection);
        }

        public static float AI_GetMindSet(e_PlayerRole role)
        {
            float mindSet = (float)0.5;
            if (role == e_PlayerRole.e_PlayerRole_GK) mindSet = (float)0.0;
            if (role == e_PlayerRole.e_PlayerRole_CB) mindSet = (float)0.0;
            if (role == e_PlayerRole.e_PlayerRole_LB ||
                role == e_PlayerRole.e_PlayerRole_RB) mindSet = (float)0.25;
            if (role == e_PlayerRole.e_PlayerRole_DM) mindSet = (float)0.25;
            if (role == e_PlayerRole.e_PlayerRole_LM ||
                role == e_PlayerRole.e_PlayerRole_CM ||
                role == e_PlayerRole.e_PlayerRole_RM) mindSet = (float)0.5;
            if (role == e_PlayerRole.e_PlayerRole_AM) mindSet = (float)0.75;
            if (role == e_PlayerRole.e_PlayerRole_CF) mindSet = (float)1.0;
            return mindSet;
        }

        /// <summary>Stable insertion sort with a 'less' predicate (the lists here are tiny).</summary>
        internal static void StableSort<T>(List<T> list, Func<T, T, bool> less)
        {
            for (int i = 1; i < list.Count; i++)
            {
                T item = list[i];
                int j = i - 1;
                while (j >= 0 && less(item, list[j])) { list[j + 1] = list[j]; j--; }
                list[j + 1] = item;
            }
        }
    }
}
