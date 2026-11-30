// Port of src/onthepitch/player/humanoid/humanoid_utils.{hpp,cpp}.
// Original: written by bastiaan konings schuiling 2008 - 2015, public domain.
//
// The ball-touch math: how hard/high/where the ball goes on a trap, dribble touch or shot, given the player's
// stats, the animation and the situation. random() call order is part of the behaviour (see PORTING_NOTES).

using System;
using GameplayFootball.Blunted;
using static GameplayFootball.Blunted.BluntMath;
using static GameplayFootball.Blunted.FastApprox;
using static GameplayFootball.GameDefines;
using static GameplayFootball.AnimUtils;
using static GameplayFootball.e_Velocity;
using static GameplayFootball.e_TouchType;
using Vector3 = GameplayFootball.Blunted.Vector3;

namespace GameplayFootball
{
    public static class HumanoidUtils
    {
        public static e_TouchType GetTouchTypeForBodyPart(string bodypartname)
        {
            if (bodypartname.Contains("foot") ||
                bodypartname.Contains("lowerleg"))
                return e_TouchType_Intentional_Kicked;
            else
                return e_TouchType_Intentional_Nonkicked;
        }

        public static uint CalculateTimeNeededToChangeMovement_ms(Vector3 currentMovement, Vector3 desiredMovement)
        {
            int time_ms = (int)(NormalizedClamp((desiredMovement - currentMovement).GetLength(), idleVelocity, sprintVelocity * 2.0f) * 1000);
            float currentVeloFactor = 1.0f - NormalizedClamp(currentMovement.GetLength(), idleVelocity, sprintVelocity);
            time_ms = (int)(time_ms * (1.0f + currentVeloFactor)); // C++: int *= float
            return (uint)time_ms;
        }

        public static float CalculateBiasForFastCornering(Vector3 currentMovement, Vector3 desiredMovement, float veloPow = 1.0f, float bias = 1.0f)
        {
            float angle = desiredMovement.GetNormalized(currentMovement).GetAngle2D(currentMovement);
            // this one is better for anim selection, else 135 anim is never used (original comment)
            float currentMovementBias = MathF.Sin(Math.Abs(angle) - 0.5f * pi) * 0.5f + 0.5f;
            float velocityBias = fastpow(clamp(currentMovement.GetLength() / (sprintVelocity - 0.5f), 0.0f, 1.0f), veloPow);
            float totalBrakeBias = velocityBias * currentMovementBias * bias;
            return totalBrakeBias;
        }

        public static Vector3 CalculateMovementAtFrame(System.Collections.Generic.List<Vector3> positions, uint frameNum, uint smoothFrames = 0)
        {
            // C++: assert(frameNum < positions.size()) - a no-op in release builds, so it is not enforced here either
            if (frameNum == positions.Count - 1)
            {
                return (positions[positions.Count - 1] - positions[positions.Count - 2]).Get2D() * 100.0f;
            }
            if (frameNum == 0)
            {
                return (positions[1] - positions[0]).Get2D() * 100.0f;
            }

            Vector3 totalMovement = new Vector3(0);
            uint count = 0;
            for (int frame = unchecked((int)(frameNum - smoothFrames)); frame <= unchecked((int)(frameNum + smoothFrames)); frame++)
            {
                if (frame > 0 && frame < positions.Count)
                {
                    totalMovement += (positions[frame] - positions[frame - 1]).Get2D() * 100.0f;
                    count++;
                }
            }
            if (count > 0)
            {
                totalMovement = totalMovement / (float)count;
            }
            return totalMovement;
        }

        public static Vector3 GetFrontOfFootOffsetRel(float velocity, float bodyAngleRel, float height)
        {
            float fullDistanceFactor = 1.0f;
            float distance = 0.34f + velocity * defaultTouchOffset_ms * 0.001f * fullDistanceFactor; // must be > 0 (for upcoming dotproduct)
            Vector3 ffo = new Vector3(0, -distance * 0.8f, 0);
            float bodyAngle = bodyAngleRel;
            if (velocity < idleDribbleSwitch) bodyAngle = 0;
            Vector3 angled = new Vector3(0, -distance * 0.2f, 0).GetRotated2D(bodyAngle);
            return (ffo + angled) * (1.0f - clamp((height - 0.11f) / 4.0f, 0.0f, 0.5f));
        }

        public static bool NeedDefendingMovement(int mySide, Vector3 position, Vector3 target)
        {
            float howDeepIsTarget = Math.Max((target.x - position.x) * -mySide, 0.0f);
            float howWideIsTarget = Math.Abs(target.y - position.y);
            howDeepIsTarget -= 0.5f; // some buffer to account for reaction time
            if (howWideIsTarget > howDeepIsTarget * 0.8f)
            {
                return true;
            }
            else
            {
                return false;
            }
        }

        public static float StretchSprintTo(float inputVelocity, float inputSpaceMaxVelocity, float targetMaxVelocity)
        {
            if (inputVelocity < walkSprintSwitch) return inputVelocity;
            float howMuchSprintage = inputVelocity - walkSprintSwitch;
            float oldLength = inputSpaceMaxVelocity - walkSprintSwitch;
            float newLength = targetMaxVelocity - walkSprintSwitch;
            float toNewFactor = newLength / oldLength;
            float resultSprintage = howMuchSprintage * toNewFactor;
            return walkSprintSwitch + resultSprintage;
        }

        public static void GetDifficultyFactors(IHumanoidMatch match, IHumanoidPlayer player, Vector3 positionOffset, out float distanceFactor, out float heightFactor, out float ballMovementFactor)
        {
            Ball ball = match.GetBall();
            distanceFactor = 0.0f; // how far ball bounces off feet
            heightFactor = 0.0f; // how high ball bounces off feet
            ballMovementFactor = 0.0f; // how much of the current ball movement is maintained

            float positionOffsetPenalty = NormalizedClamp(positionOffset.GetLength(), 0.0f, 0.1f) * 2.0f;
            float ballBodyVeloPenalty = MathF.Pow(NormalizedClamp((player.GetMovement() - ball.GetMovement()).GetLength(), 10.0f, 50.0f), 1.5f) * 5.0f;
            float fartherAwayPenalty = MathF.Pow(NormalizedClamp(((player.GetPosition() + player.GetDirectionVec() * 0.2f) - ball.Predict(0).Get2D()).GetLength(), 0.7f, 1.3f), 2.0f) * 2.0f;

            distanceFactor += positionOffsetPenalty * 2.0f;
            distanceFactor += ballBodyVeloPenalty;
            distanceFactor += fartherAwayPenalty * 4.0f;

            heightFactor += positionOffsetPenalty * 0.5f;
            heightFactor += ballBodyVeloPenalty * 2.0f;
            heightFactor += fartherAwayPenalty;

            if (match.GetLastTouchTeamID() != player.GetTeam().GetID())
            {
                IHumanoidPlayer lastTouchPlayer = match.GetTeam(Math.Abs(player.GetTeam().GetID() - 1)).GetLastTouchPlayer();
                if (lastTouchPlayer != null)
                {
                    float lastTouchBiasPenalty = MathF.Pow(lastTouchPlayer.GetLastTouchBias((int)(1000 - player.GetStat("physical_reaction") * 500)), 0.6f) * 5.0f;
                    distanceFactor += lastTouchBiasPenalty;
                    heightFactor += lastTouchBiasPenalty;
                    ballMovementFactor += lastTouchBiasPenalty * 0.1f;
                }
            }

            ballMovementFactor = clamp(ballMovementFactor, 0.0f, 0.9f);

            float skillPenaltyMultiplier = (1.0f - player.GetStat("technical_ballcontrol") * 0.5f) * random(0.5f, 1.0f);
            distanceFactor *= skillPenaltyMultiplier;
            heightFactor *= skillPenaltyMultiplier;
            ballMovementFactor *= skillPenaltyMultiplier;

            distanceFactor = clamp(distanceFactor, 0.0f, 1.0f);
            heightFactor = clamp(heightFactor, 0.0f, 1.0f);
            ballMovementFactor = clamp(ballMovementFactor, 0.0f, 1.0f);
        }

        public static Vector3 GetBallControlVector(Ball ball, IHumanoidPlayer player, Vector3 nextStartPos, float nextStartAngle, float nextBodyAngle, Vector3 outgoingMovement, Anim currentAnim, int frameNum, SpatialState spatialState, Vector3 positionOffset, out float xRot, out float yRot, float ffoOffset = 0.0f)
        {
            float physicsBias = 0.7f;
            if (!player.HasPossession())
            {
                physicsBias = 0.9f;
            }
            if (FloatToEnumVelocity(currentAnim.anim.GetOutgoingVelocity()) == e_Velocity_Idle) physicsBias = 1.0f;

            float explosivenessFactor = 0.6f;
            float maximumOverdrive_mps = 1.0f * explosivenessFactor;
            if (currentAnim.originatingCommand.desiredVelocityFloat < dribbleWalkSwitch) maximumOverdrive_mps = 0.0f;
            if (currentAnim.originatingCommand.desiredVelocityFloat > walkSprintSwitch) maximumOverdrive_mps = 2.0f * explosivenessFactor;
            float dotFactor1 = spatialState.directionVec.GetDotProduct(currentAnim.originatingCommand.desiredDirection) * 0.5f + 0.5f; // inv deviation from the current direction
            float dotFactor2 = new Vector3(0, -1, 0).GetRotated2D(nextStartAngle).GetDotProduct(currentAnim.originatingCommand.desiredDirection) * 0.5f + 0.5f; // inv deviation from the direction we wanted
            float dotFactor = Math.Min(dotFactor1, dotFactor2);
            maximumOverdrive_mps *= dotFactor;
            if (FloatToEnumVelocity(currentAnim.anim.GetOutgoingVelocity()) == e_Velocity_Idle) maximumOverdrive_mps = 0.0f;

            float originatingBias = 0.7f;
            Vector3 desiredMovement = currentAnim.originatingCommand.desiredDirection * (currentAnim.originatingCommand.desiredVelocityFloat * originatingBias + player.GetController().GetFloatVelocity() * (1.0f - originatingBias));
            if (desiredMovement.GetLength() > walkSprintSwitch) desiredMovement = desiredMovement.GetNormalized(0) * StretchSprintTo(desiredMovement.GetLength(), sprintVelocity, player.GetMaxVelocity());
            float velocity = clamp(desiredMovement.GetLength(), outgoingMovement.GetLength(), outgoingMovement.GetLength() + maximumOverdrive_mps);
            desiredMovement = desiredMovement.GetNormalized(new Vector3(0, -1, 0).GetRotated2D(nextStartAngle)) * velocity;
            Vector3 physicsMovement = new Vector3(0, -1, 0).GetRotated2D(nextStartAngle) * velocity;
            float desiredVelocity = desiredMovement.GetLength();
            float physicsVelocity = physicsMovement.GetLength();

            Vector3 FFOsrc = GetFrontOfFootOffsetRel(physicsVelocity, nextBodyAngle - spatialState.angle, ball.Predict(0).z);
            float annoyanceVeloFactor = curve(NormalizedClamp(currentAnim.anim.GetOutgoingVelocity(), idleVelocity, sprintVelocity), 0.7f); // do not apply effect to low velo's; makes it too chaotic
            float opponentAnnoyanceFactor = (1.0f - NormalizedClamp(player.GetClosestOpponentDistance(), 0.5f, 1.5f)) * (1.0f - (player.GetStat("mental_calmness") * 0.5f + player.GetStat("physical_balance") * 0.3f)) * annoyanceVeloFactor;
            Vector3 FFO = new Vector3(0, -1, 0).GetRotated2D(nextBodyAngle) * (FFOsrc.GetLength() + ffoOffset + opponentAnnoyanceFactor * 3.0f); // positionOffset is already in ffoOffset (though only for trap atm)
            float heightFFOOffset = NormalizedClamp(ball.Predict(0).z, 0.5f, 1.0f) * 0.5f; // bounce high balls off body
            FFO += FFOsrc * heightFFOOffset * 0.5f +
                   player.GetBodyDirectionVec() * heightFFOOffset * 0.5f;

            Vector3 desiredPlannedBallPos = nextStartPos;
            Vector3 physicsPlannedBallPos = nextStartPos;
            float desiredDelayTime = MathF.Pow(NormalizedClamp(desiredVelocity, 0.0f, sprintVelocity), 2.0f) * 0.60f + 0.25f; // how many seconds later do we want to be able to hit it again?
            float physicsDelayTime = MathF.Pow(NormalizedClamp(physicsVelocity, 0.0f, sprintVelocity), 2.0f) * 0.60f + 0.25f;
            desiredPlannedBallPos += desiredMovement * desiredDelayTime + FFO;
            physicsPlannedBallPos += physicsMovement * physicsDelayTime + FFO;

            Vector3 plannedBallPos = physicsPlannedBallPos * physicsBias + desiredPlannedBallPos * (1.0f - physicsBias);

            Vector3 toPlannedBall = plannedBallPos - ball.Predict(0).Get2D();

            float timeToGo = ((currentAnim.anim.GetEffectiveFrameCount() - frameNum) * 10) * 0.001f;
            timeToGo += physicsDelayTime * physicsBias + desiredDelayTime * (1.0f - physicsBias);
            timeToGo += defaultTouchOffset_ms * 0.001f; // time into next anim where we want to hit the ball

            float divisor = timeToGo * (0.38f + 0.02f * player.GetStat("technical_dribble")); // higher == closer
            divisor *= 1.1f;
            float power = MathF.Pow((toPlannedBall.GetLength() / divisor), 0.7f);
            Vector3 direction = toPlannedBall.GetNormalized(new Vector3(0, -1, 0).GetRotated2D(nextBodyAngle));
            float height = clamp(0.1f + 1.5f * MathF.Pow(power / 10.0f, 1.6f), 0.0f, 1.5f); // power ~= 0 to 10

            float powerMultiplier = 1.2f - (player.GetStat("technical_ballcontrol") * 0.03f);
            float veloBias = NormalizedClamp(velocity, walkVelocity, sprintVelocity - 0.8f); // this multiplier only applies to high velocities
            powerMultiplier = 1.0f * (1.0f - veloBias) + powerMultiplier * veloBias;
            Vector3 touchVec = direction * power * powerMultiplier + new Vector3(0, 0, height);

            float backspinFactor = 30.0f;
            float velo = touchVec.GetLength();
            float veloFactor = MathF.Pow(NormalizedClamp(touchVec.GetLength(), 0.0f, 10.0f), 0.7f); // extra around walk velocity
            xRot = (FFO.GetNormalized(0) * 0.6f + touchVec.GetNormalized(0) * 0.4f).GetNormalized(0).y * ((2 * pi * velo) - (backspinFactor * veloFactor));
            yRot = (FFO.GetNormalized(0) * 0.6f + touchVec.GetNormalized(0) * 0.4f).GetNormalized(0).x * ((2 * pi * velo) - (backspinFactor * veloFactor));

            return touchVec;
        }

        public static Vector3 GetTrapVector(IHumanoidMatch match, IHumanoidPlayer player, Vector3 nextStartPos, float nextStartAngle, float nextBodyAngle, Vector3 outgoingMovement, Anim currentAnim, int frameNum, SpatialState spatialState, Vector3 positionOffset, out float xRot, out float yRot)
        {
            Ball ball = match.GetBall();

            GetDifficultyFactors(match, player, positionOffset, out float distanceFactor, out float heightFactor, out float ballMovementFactor);

            Vector3 ballControl = GetBallControlVector(ball, player, nextStartPos, nextStartAngle, nextBodyAngle, outgoingMovement, currentAnim, frameNum, spatialState, positionOffset, out xRot, out yRot, distanceFactor);
            ballControl.z += ball.GetMovement().z * heightFactor * 1.0f +
                             heightFactor * 4.0f;

            return ballControl * (1.0f - ballMovementFactor) +
                   ball.GetMovement() * ballMovementFactor;
        }

        public static Vector3 GetShotVector(IHumanoidMatch match, IHumanoidPlayer player, Vector3 nextStartPos, float nextStartAngle, float nextBodyAngle, Vector3 outgoingMovement, Anim currentAnim, int frameNum, SpatialState spatialState, Vector3 positionOffset, out float xRot, out float yRot, out float zRot, float autoDirectionBias = 0.0f)
        {
            Ball ball = match.GetBall();

            System.Collections.Generic.List<Vector3> origPositionCache = match.GetAnimPositionCache(currentAnim.anim);
            Vector3 touchMovement = CalculateMovementAtFrame(origPositionCache, (uint)currentAnim.frameNum).GetRotated2D(spatialState.angle); // spatialState.movement isn't reliable because of smuggles and such
            Vector3 touchDirection = touchMovement.GetNormalized(spatialState.directionVec);
            float touchVelocity = touchMovement.GetLength();
            if (FloatToEnumVelocity(touchVelocity) == e_Velocity_Idle) touchDirection = spatialState.directionVec;

            float idealAngle = 0.2f * pi;
            float angle1 = Math.Abs(touchDirection.GetAngle2D(currentAnim.originatingCommand.touchInfo.desiredDirection.GetRotated2D(-idealAngle)));
            float angle2 = Math.Abs(touchDirection.GetAngle2D(currentAnim.originatingCommand.touchInfo.desiredDirection.GetRotated2D(idealAngle)));
            float angle = Math.Min(angle1, angle2);
            float directionFactor = clamp(angle / pi, 0.0f, 1.0f);
            directionFactor = curve(1.0f - directionFactor, 0.8f);

            // power
            float playerDirDesiredDirPowerFactor = MathF.Pow(directionFactor, 0.8f); // shooting sideways is still pretty easy to power up
            float playerVelocityPowerFactor = MathF.Pow(NormalizedClamp(touchVelocity, 0.0f, sprintVelocity), 0.3f); // >= walk velo is optimum
            float positionOffsetPowerFactor = 1.0f - NormalizedClamp(positionOffset.GetLength(), 0.0f, 0.1f);

            float powerFactor = 1.0f *
                                (0.7f + playerDirDesiredDirPowerFactor * 0.3f) *
                                (0.7f + playerVelocityPowerFactor * 0.3f) *
                                (0.4f + positionOffsetPowerFactor * 0.6f);
            powerFactor = clamp(powerFactor, 0.0f, 1.0f);

            float adaptedDesiredPower = 45.0f * (0.7f + MathF.Pow(currentAnim.originatingCommand.touchInfo.desiredPower, 0.5f) * 0.3f);
            float animMaxPowerFactor = (float)StringUtils.atof(currentAnim.anim.GetVariable("touch_maxpowerfactor"));
            if (animMaxPowerFactor == 0.0f) animMaxPowerFactor = 1.0f;
            float power = clamp(powerFactor * adaptedDesiredPower, 0.0f, (32.0f + player.GetStat("physical_shotpower") * 13.0f) * (0.2f + animMaxPowerFactor * 0.8f));

            float playerMovBallMovPowerFactor = (touchMovement - ball.GetMovement()).GetLength();
            playerMovBallMovPowerFactor = NormalizedClamp(playerMovBallMovPowerFactor, 0.0f, 10.0f);
            power *= 1.0f + playerMovBallMovPowerFactor * 0.2f;

            // easiness
            float playerDirDesiredDirEasinessFactor = MathF.Pow(directionFactor, 0.8f); // shooting sideways is still pretty easy to aim
            float playerVelocityEasinessFactor = 1.0f - NormalizedClamp(Math.Abs(touchVelocity - dribbleVelocity), 0.0f, 4.0f); // dribble velo is optimum
            float positionOffsetEasinessFactor = 1.0f - NormalizedClamp(positionOffset.GetLength(), 0.0f, 0.1f);
            float playerMovBallMovEasinessFactor = (touchMovement - ball.GetMovement()).GetLength();
            playerMovBallMovEasinessFactor = 1.0f - playerMovBallMovPowerFactor * (0.5f - player.GetStat("technical_volley") * 0.3f); // (original: overwrites the line above)
            float powerEasinessFactor = 1.0f - NormalizedClamp(power, 30.0f, 100.0f);
            powerEasinessFactor = curve(powerEasinessFactor, 1.0f);

            float easinessFactor = 1.0f *
                                   (0.4f + playerDirDesiredDirEasinessFactor * 0.6f) *
                                   (0.7f + playerVelocityEasinessFactor * 0.3f) *
                                   (0.3f + positionOffsetEasinessFactor * 0.7f) *
                                   (0.6f + playerMovBallMovEasinessFactor * 0.4f) *
                                   (0.6f + powerEasinessFactor * 0.4f);
            float difficultyFactor = clamp(1.0f - easinessFactor, 0.0f, 1.0f);

            float desiredHeight = 0.05f;
            Vector3 desiredShot = (currentAnim.originatingCommand.touchInfo.desiredDirection.Get2D() + new Vector3(0, 0, desiredHeight)).GetNormalized() * power;

            Vector3 worstCaseDirection = currentAnim.originatingCommand.touchInfo.desiredDirection.Get2D();
            float laggyDirectionBias = difficultyFactor * 0.8f;
            worstCaseDirection = (touchDirection * laggyDirectionBias + worstCaseDirection * (1.0f - laggyDirectionBias)).GetNormalized(0);
            // C# evaluates arguments left to right, like clang (Android NDK); GCC would evaluate right to left
            worstCaseDirection = worstCaseDirection + (new Vector3(random(-1, 1), random(-1, 1), random(-1, 1)) * 0.5f * difficultyFactor);
            worstCaseDirection.Normalize();
            float worstCaseHeight = curve(MathF.Pow(difficultyFactor, 0.7f), 0.7f) * 0.7f;
            float worstCasePower = power * (1.0f - MathF.Pow(difficultyFactor, 0.7f) * 0.5f);
            Vector3 worstCaseShot = (worstCaseDirection + new Vector3(0, 0, worstCaseHeight)).GetNormalized() * worstCasePower;

            float worstCaseFactor = random(0.0f, 1.0f);
            worstCaseFactor = MathF.Pow(worstCaseFactor, player.GetStat("technical_shot") * 0.7f);
            Vector3 shot = desiredShot * (1.0f - worstCaseFactor) +
                           worstCaseShot * worstCaseFactor;

            float randomCurveFactor = 0.3f + worstCaseFactor * 0.7f;
            float plannedCurveFactor = 0.7f; // todo: use curve as actual planned thing, not random :p (original)
            xRot = -currentAnim.originatingCommand.touchInfo.desiredDirection.y * 20.0f + (random(-20, 20) * randomCurveFactor);
            yRot = -currentAnim.originatingCommand.touchInfo.desiredDirection.x * 20.0f + (random(-20, 20) * randomCurveFactor);

            float bodyTouchAngle = spatialState.bodyDirectionVec.GetAngle2D(shot) / pi;
            if (Math.Abs(bodyTouchAngle) > 0.5f) bodyTouchAngle = (1.0f - Math.Abs(bodyTouchAngle)) * signSide(bodyTouchAngle);
            bodyTouchAngle *= 2.0f;
            float amount = bodyTouchAngle * 0.25f;
            shot.Rotate2D(amount * (0.4f + 0.6f * NormalizedClamp(shot.GetLength(), 0.0f, 70.0f)));
            zRot = amount * -420 + (random(-20, 20) * plannedCurveFactor);

            return shot;
        }
    }
}
