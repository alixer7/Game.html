// Port of src/onthepitch/player/humanoid/humanoid.{hpp,cpp}.
// Original: written by bastiaan konings schuiling 2008 - 2015, public domain.
//
// The football player's body. On top of HumanoidBase it
//  * re-queues commands mid-animation (to react faster),
//  * selects ball animations (trap, ball control, passes, shots, deflects, slidings) and 'cheats' them onto the
//    ball: GetBestCheatableAnimID tries every touch frame of every candidate and keeps the first one whose foot
//    can reach the predicted ball, together with the 'action smuggle' (position correction spread over the frames
//    before the touch),
//  * touches the ball EXACTLY at the animation's touch frame (Process: currentAnim.touchFrame == frameNum), with the
//    pass / shot / trap vectors of humanoid_utils - this is what keeps kicks in sync with the ball,
//  * keeps the ball glued to the hands of a goalkeeper (ball retainer),
//  * bends limbs procedurally (CalculateGeomOffsets).
//
// Debug pilons / printf's of the original are left out; everything else is ported statement by statement.

using System;
using System.Collections.Generic;
using GameplayFootball.Blunted;
using static GameplayFootball.Blunted.BluntMath;
using static GameplayFootball.GameDefines;
using static GameplayFootball.AnimUtils;
using static GameplayFootball.HumanoidUtils;
using static GameplayFootball.e_Velocity;
using static GameplayFootball.e_FunctionType;
using static GameplayFootball.e_InterruptAnim;
using static GameplayFootball.e_TouchType;
using static GameplayFootball.Blunted.e_Foot;
using Vector3 = GameplayFootball.Blunted.Vector3;
using Quaternion = GameplayFootball.Blunted.Quaternion;

// the original's compile-time switches (const bools) leave unreachable branches; they are kept on purpose
#pragma warning disable CS0162, CS0219

namespace GameplayFootball
{
    public class Humanoid : HumanoidBase
    {
        // the original's tuning constants (humanoid.cpp)
        const bool animSmoothing = true;
        const float cheatFactor = 0.5f;
        const bool useContinuousBallCheck = true;
        const bool enableMovementSmuggle = true;
        /// <summary>don't 'display' this distance of cheat (original comment: big influence on gameplay, influences player collisions etc)</summary>
        const float cheatDiscardDistance = 0.02f;
        /// <summary>add extra allowed cheat distance (in meters)</summary>
        const float cheatDistanceBonus = 0.02f;
        /// <summary>lower == more snappy</summary>
        const float cheatDiscardDistanceMultiplier = 0.4f;
        const float maxSmuggleDiscardDistance = 0.2f;
        const bool enableActionSmuggleDiscard = true;
        const bool forceFullActionSmuggleDiscard = false;
        const bool discardForwardSmuggle = true;
        const bool discardSidewaysSmuggle = false;
        const float bodyRotationSmoothingFactor = 1.0f;
        const float bodyRotationSmoothingMaxAngle = animSmoothing ? 0.25f * pi : 0.0f;
        const int initialReQueueDelayFrames = 22;
        /// <summary>after this # of frames remaining, just let anim finish; we're almost there anyway</summary>
        const int minRemainingMovementReQueueFrames = 6;
        /// <summary>after this # of frames remaining to touchframe, just let anim finish; we're almost there anyway</summary>
        const int minRemainingTrapReQueueFrames = 6;
        const int maxBallControlReQueueFrame = 8;
        const bool allowReQueue = true;
        const bool allowMovementReQueue = true;
        const bool allowBallControlReQueue = true;
        const bool allowTrapReQueue = true;
        const bool allowPreTouchRotationSmuggle = false;
        const bool enableControlledBallCollisions = true;

        protected IHumanoidTeam team;

        protected int stat_GetBodyBallDistanceAdvantage_RadiusDeny;
        protected int stat_GetBodyBallDistanceAdvantage_DistanceDeny;

        int[] touchIDsBuffer = new int[16];

        public Humanoid(IHumanoidPlayer player, Node humanoidSourceNode, Node fullbodySourceNode, SortedDictionary<Vector3, Vector3> colorCoords,
                        AnimCollection animCollection, IGameFileSystem fileSystem, HumanoidSettings settings = null, int bodyUpdatePhaseOffset = 0,
                        ulong creationTime_ms = DefaultCreationTime_ms)
            : base(player, player.GetTeam().GetMatch(), humanoidSourceNode, fullbodySourceNode, colorCoords, animCollection, fileSystem, settings, bodyUpdatePhaseOffset, creationTime_ms)
        {
            team = CastPlayer().GetTeam();
            stat_GetBodyBallDistanceAdvantage_RadiusDeny = 0;
            stat_GetBodyBallDistanceAdvantage_DistanceDeny = 0;
        }

        public IHumanoidPlayer CastPlayer() { return player; }

        public bool TouchPending() { return (currentAnim.frameNum < currentAnim.touchFrame) ? true : false; }
        public bool TouchAnim() { return (currentAnim.touchFrame != -1) ? true : false; }
        public Vector3 GetTouchPos() { return currentAnim.touchPos; }
        public int GetTouchFrame() { return currentAnim.touchFrame; }
        public int GetCurrentFrame() { return currentAnim.frameNum; }

        static bool _PassFiddlingEnabled()
        {
            return true;
        }

        /// <summary>Modern profile: a re-selection within the same direction class is still worth it when its bent
        /// outgoing movement is clearly closer to the wanted movement than the current animation's.</summary>
        bool SameQuadrantReQueueWorthIt(List<Vector3> newPositions, Vector3 wantedDirection)
        {
            Vector3 current = currentAnim.outgoingMovement;
            Vector3 next = CalculateOutgoingMovement(newPositions);
            if (current.GetLength() < idleDribbleSwitch || next.GetLength() < idleDribbleSwitch) return false;
            float currentError = Math.Abs(current.GetNormalized(0).GetAngle2D(wantedDirection));
            float nextError = Math.Abs(next.GetNormalized(0).GetAngle2D(wantedDirection));
            return nextError + 0.06f * pi < currentError;
        }

        static ulong AddMs(ulong time_ms, int offset_ms) { return unchecked(time_ms + (ulong)(long)offset_ms); } // C++: unsigned long + int

        // ------------------------------------------------------------------------------------------- process

        public override void Process()
        {
            _cache_AgilityFactor = settings.AgilityFactor;
            _cache_AccelerationFactor = settings.AccelerationFactor;

            decayingPositionOffset *= 0.95f;
            if (decayingPositionOffset.GetLength() < 0.005) decayingPositionOffset.Set(0);
            decayingDifficultyFactor = clamp(decayingDifficultyFactor - 0.002f, 0.0f, 1.0f);

            if (currentMentalImage == null)
            {
                currentMentalImage = match.GetMentalImage(0); // first-time run
            }
            else
            {
                bool instaDoorheb = false;
                if (match.GetLastTouchTeamID() == team.GetID()) instaDoorheb = true;
                currentMentalImage = match.GetMentalImage(instaDoorheb ? 0 : CastPlayer().GetController().GetReactionTime_ms());
            }

            CalculateSpatialState();
            spatialState.positionOffsetMovement = new Vector3(0);

            currentAnim.frameNum++;
            previousAnim.frameNum++;

            int teamID = team.GetID();

            if (currentAnim.frameNum == currentAnim.anim.GetFrameCount() - 1 && interruptAnim == e_InterruptAnim_None)
            {
                interruptAnim = e_InterruptAnim_Switch;
            }

            bool mayReQueue = allowReQueue;
            if (mayReQueue)
            {
                if (interruptAnim != e_InterruptAnim_None)
                {
                    mayReQueue = false;
                }
            }

            // not in the original: the modern profile re-selects the human controlled player's animation more often
            GameplayProfile profile = settings.Profile;
            bool modernControl = profile.IsModern && player.GetExternalController() != null;

            // only requeue on some frames, to save cpu (and to make the players less 'twitchy')
            if (mayReQueue && modernControl && profile.ReQueueInterval_ms > 0)
            {
                if ((AddMs(match.GetActualTime_ms(), team.GetID() * 10) % (ulong)profile.ReQueueInterval_ms) != 0) mayReQueue = false;
            }
            else if (mayReQueue)
            {
                bool frameNumPredicate = false;
                float actionDistance = ((spatialState.position + spatialState.movement * 0.1f) - match.GetBall().Predict(100).Get2D()).GetLength();
                ulong actualTime_ms = match.GetActualTime_ms();
                if (match.GetDesignatedPossessionPlayer() == player && actionDistance < 3.0f)
                {
                    frameNumPredicate = (AddMs(actualTime_ms, team.GetID() * 10) % 20) == 0; // .. 1 .. 2 .. 1 .. 2 ..
                }
                else if (match.GetDesignatedPossessionPlayer() == player)
                {
                    frameNumPredicate = (AddMs(actualTime_ms, team.GetID() * 10) % 30) == 0; // .. 1 .. 2 .. x .. 1 .. 2 .. x ..
                }
                else if (team.GetDesignatedTeamPossessionPlayer() == player)
                {
                    frameNumPredicate = (AddMs(actualTime_ms, team.GetID() * 20) % 40) == 0; // .. 1 .. x .. 2 .. x .. 1 .. x .. 2 ..
                }
                else if (actionDistance < 5.0f)
                {
                    frameNumPredicate = (AddMs(actualTime_ms, team.GetID() * 20) % 50) == 0; // .. 1 .. x .. 2 .. x .. x ..
                }
                else if (actionDistance < 10.0f)
                {
                    frameNumPredicate = (AddMs(actualTime_ms, team.GetID() * 40) % 80) == 0; // .. 1 .. x .. x .. x .. 2 .. x .. x .. x ..
                }
                if (!frameNumPredicate) mayReQueue = false;
            }

            if (mayReQueue)
            {
                float ballDistance = (currentMentalImage.GetBallPrediction(500).Get2D() - spatialState.position).GetLength();
                if (((currentAnim.functionType == e_FunctionType_Movement && !CastPlayer().HasPossession() && (ballDistance < 16.0f || (modernControl && profile.ReQueueAnywhere))) ||
                     (currentAnim.functionType == e_FunctionType_Movement && CastPlayer().HasPossession()) || // passes / shot
                     (currentAnim.functionType == e_FunctionType_Trap && TouchPending()) ||
                     (currentAnim.functionType == e_FunctionType_BallControl && TouchPending())) &&
                    currentAnim.anim.GetVariable("incoming_special_state") == "" && currentAnim.anim.GetVariable("outgoing_special_state") == "")
                {
                    mayReQueue = true;
                }
                else
                {
                    mayReQueue = false;
                }
            }

            if (mayReQueue)
            {
                interruptAnim = e_InterruptAnim_ReQueue;
            }

            if (interruptAnim != e_InterruptAnim_None)
            {
                PlayerCommandQueue commandQueue = new PlayerCommandQueue();

                if (interruptAnim == e_InterruptAnim_Trip && tripType != 0)
                {
                    AddTripCommandToQueue(commandQueue, tripDirection, tripType);
                    tripType = 0;
                    commandQueue.Add(GetBasicMovementCommand(tripDirection, spatialState.floatVelocity)); // backup, if there's no applicable trip anim
                }
                else
                {
                    CastPlayer().RequestCommand(commandQueue);
                }

                // iterate through the command queue and pick the first that is applicable
                bool found = false;
                bool preferPassAndShot = false; // pass/shot and such; in that case we want trap/ballcontrol anims to be less prefered
                for (int i = 0; i < commandQueue.Count; i++)
                {
                    PlayerCommand command = commandQueue[i];

                    if (command.desiredFunctionType == e_FunctionType_ShortPass ||
                        command.desiredFunctionType == e_FunctionType_LongPass ||
                        command.desiredFunctionType == e_FunctionType_HighPass ||
                        command.desiredFunctionType == e_FunctionType_Shot)
                    {
                        preferPassAndShot = true;
                    }

                    found = SelectAnim(command, interruptAnim, preferPassAndShot);
                    if (found) break;
                }

                if (interruptAnim == e_InterruptAnim_Switch && !found)
                {
                    Log.Warning("Humanoid", "Process", "RED ALERT! NO APPLICABLE ANIM FOUND! NOOOO! currentanimtype: " + currentAnim.anim.GetVariable("type") +
                                ", special state: " + currentAnim.anim.GetVariable("outgoing_special_state"));
                    // release version behaviour (the debug build exits here)
                    ResetPosition(spatialState.position, match.GetBall().Predict(0).Get2D()); // NOT supposed to happen!
                }

                if (found)
                {
                    startPos = spatialState.position;
                    startAngle = spatialState.angle;

                    CalculatePredictedSituation(out nextStartPos, out nextStartAngle);

                    animApplyBuffer.anim = currentAnim.anim;
                    animApplyBuffer.smooth = animSmoothing;
                    animApplyBuffer.smoothFactor = (interruptAnim == e_InterruptAnim_Switch && previousAnim.functionType == e_FunctionType_Movement && currentAnim.functionType == e_FunctionType_Movement) ? 0.0f : 1.0f; // more smoothing for mid-anim requeues
                    if (currentAnim.functionType == e_FunctionType_Shot) animApplyBuffer.smoothFactor = 0.8f;
                    if (currentAnim.functionType == e_FunctionType_ShortPass ||
                        currentAnim.functionType == e_FunctionType_HighPass) animApplyBuffer.smoothFactor = 0.8f;
                    if (currentAnim.functionType == e_FunctionType_Deflect ||
                        currentAnim.functionType == e_FunctionType_Sliding) animApplyBuffer.smoothFactor = 0.8f;
                    if (currentAnim.functionType == e_FunctionType_BallControl ||
                        currentAnim.functionType == e_FunctionType_Trap) animApplyBuffer.smoothFactor = 0.8f;

                    // decaying difficulty
                    float animDiff = (float)StringUtils.atof(currentAnim.anim.GetVariable("animdifficultyfactor"));
                    if (animDiff > decayingDifficultyFactor) decayingDifficultyFactor = animDiff;

                    if (interruptAnim == e_InterruptAnim_ReQueue && previousAnim.functionType == currentAnim.functionType)
                    {
                        reQueueDelayFrames = modernControl ? profile.ReQueueDelayFrames : initialReQueueDelayFrames; // don't try requeueing (some types of anims, see selectanim()) too often
                    }
                }
            }
            reQueueDelayFrames = Math.Max(reQueueDelayFrames - 1, 0);

            interruptAnim = e_InterruptAnim_None;

            if (startPos.z != 0.0f)
            {
                Log.Fatal("Humanoid", "Process", "BWAAAAAH FLYING PLAYERS!! height: " + StringUtils.real_to_str(startPos.z));
            }

            // controlled ball collisions: a dribbler that loses the ball in a movement anim still 'touches' it
            float ballDistanceNow = (match.GetBall().Predict(0).Get2D() - spatialState.position).GetLength();
            float ballDistanceFuture = (match.GetBall().Predict(200).Get2D() - (spatialState.position + spatialState.movement * 0.2f)).GetLength();
            float lastTouchBias = CastPlayer().GetLastTouchBias(1500);
            float oppLastTouchBias = match.GetTeam(Math.Abs(team.GetID() - 1)).GetLastTouchBias(240);
            if (CastPlayer() == match.GetDesignatedPossessionPlayer() &&
                (
                  (lastTouchBias <= 0.01f && oppLastTouchBias <= 0.01f && currentAnim.functionType == e_FunctionType_Movement &&
                   ballDistanceNow < 0.6f && ballDistanceFuture > 0.65f && ballDistanceFuture > ballDistanceNow) // 0.5 / 0.6
                  ||
                  (lastTouchBias <= 0.7f && CastPlayer().HasPossession() && currentAnim.functionType == e_FunctionType_Trip && ballDistanceNow < 0.4f) // todo: only when triptype is 1 ? (original)
                ) && match.GetBall().Predict(0).z < 1.6f)
            {
                CastPlayer().TriggerControlledBallCollision();
            }

            bool controlledBallCollision = CastPlayer().IsControlledBallCollisionTriggered();
            if (controlledBallCollision) CastPlayer().ResetControlledBallCollisionTrigger();
            if (enableControlledBallCollisions && controlledBallCollision && currentAnim.touchFrame == -1)
            {
                Vector3 currentBallVec = match.GetBall().GetMovement();
                float nextBodyAngle = startAngle + currentAnim.anim.GetOutgoingAngle() + currentAnim.anim.GetOutgoingBodyAngle() + currentAnim.rotationSmuggle.end;
                Vector3 touchVec = GetTrapVector(match, CastPlayer(), nextStartPos, nextStartAngle, nextBodyAngle, CalculateOutgoingMovement(currentAnim.positions), currentAnim, currentAnim.frameNum, spatialState, decayingPositionOffset, out float xRot, out float yRot);
                if ((currentAnim.originatingCommand.modifier & (int)e_PlayerCommandModifier.e_PlayerCommandModifier_KnockOn) != 0)
                {
                    touchVec *= 1.35f;
                }
                float bumpyRideBias = 0.0f;
                touchVec = touchVec * (1.0f - bumpyRideBias) + currentBallVec * bumpyRideBias;
                match.GetBall().Touch(touchVec);
                match.GetBall().SetRotation(xRot, yRot, 0, 0.2f * (1.0f - bumpyRideBias));
                match.GetBall().TriggerBallTouchSound(MathF.Pow(NormalizedClamp(touchVec.GetLength(), 4.0f, 40.0f), 0.7f));
                team.SetLastTouchPlayer(CastPlayer(), GetTouchTypeForBodyPart(currentAnim.anim.GetVariable("touch_bodypart")));
                CastPlayer().UpdatePossessionStats(false);
            }

            // ---- THE TOUCH: exactly at the animation's touch frame
            if (currentAnim.touchFrame == currentAnim.frameNum)
            {
                ((FootballAnimationExtension)currentAnim.anim.GetExtension("football")).GetTouchPos(currentAnim.touchFrame, out Vector3 desiredBallPosition);
                float desiredBallHeight = desiredBallPosition.z;

                float touchableDistance = 0.4f;
                float fullBallDistance = (match.GetBall().Predict(0) - (currentAnim.touchPos + currentAnim.positionOffset)).GetLength();

                if (currentAnim.anim.GetVariable("incoming_retain_state") != "")
                {
                    fullBallDistance = 0.0f;
                    touchableDistance = 1.0f;
                }

                // the farther the ball is from where it should be, the more it keeps its own movement
                float bumpyRideBias = fullBallDistance / touchableDistance;
                bumpyRideBias = clamp(bumpyRideBias - 0.001f, 0.0f, 1.0f);
                bumpyRideBias = curve(bumpyRideBias, 1.0f);
                bumpyRideBias = curve(bumpyRideBias, 0.5f);

                Vector3 currentBallVec = match.GetBall().GetMovement();

                if (fullBallDistance < touchableDistance && Math.Abs(desiredBallHeight - match.GetBall().Predict(0).z) < 1.0f)
                {
                    float nextBodyAngle = startAngle + currentAnim.anim.GetOutgoingAngle() + currentAnim.anim.GetOutgoingBodyAngle() + currentAnim.rotationSmuggle.end;

                    if (currentAnim.functionType == e_FunctionType_Trap || (currentAnim.functionType == e_FunctionType_BallControl && CastPlayer().HasPossession() == false))
                    {
                        Vector3 touchVec = GetTrapVector(match, CastPlayer(), nextStartPos, nextStartAngle, nextBodyAngle, CalculateOutgoingMovement(currentAnim.positions), currentAnim, currentAnim.frameNum, spatialState, decayingPositionOffset, out float xRot, out float yRot);
                        if ((currentAnim.originatingCommand.modifier & (int)e_PlayerCommandModifier.e_PlayerCommandModifier_KnockOn) != 0)
                        {
                            touchVec *= 1.35f;
                        }
                        touchVec = touchVec * (1.0f - bumpyRideBias) + currentBallVec * bumpyRideBias;
                        match.GetBall().Touch(touchVec);
                        match.GetBall().SetRotation(xRot, yRot, 0, 0.5f * (1.0f - bumpyRideBias));
                        team.SetLastTouchPlayer(CastPlayer(), GetTouchTypeForBodyPart(currentAnim.anim.GetVariable("touch_bodypart")));
                        CastPlayer().UpdatePossessionStats(false);
                    }
                    else if (currentAnim.functionType == e_FunctionType_BallControl)
                    {
                        Vector3 touchVec = GetBallControlVector(match.GetBall(), CastPlayer(), nextStartPos, nextStartAngle, nextBodyAngle, CalculateOutgoingMovement(currentAnim.positions), currentAnim, currentAnim.frameNum, spatialState, decayingPositionOffset, out float xRot, out float yRot);
                        if ((currentAnim.originatingCommand.modifier & (int)e_PlayerCommandModifier.e_PlayerCommandModifier_KnockOn) != 0)
                        {
                            touchVec *= 1.35f;
                        }
                        touchVec = touchVec * (1.0f - bumpyRideBias) + currentBallVec * bumpyRideBias;
                        match.GetBall().Touch(touchVec);
                        match.GetBall().SetRotation(xRot, yRot, 0, 0.6f * (1.0f - bumpyRideBias));
                        team.SetLastTouchPlayer(CastPlayer(), GetTouchTypeForBodyPart(currentAnim.anim.GetVariable("touch_bodypart")));
                        CastPlayer().UpdatePossessionStats(false);
                    }
                    else if (currentAnim.functionType == e_FunctionType_ShortPass ||
                             currentAnim.functionType == e_FunctionType_LongPass ||
                             currentAnim.functionType == e_FunctionType_HighPass)
                    {
                        Vector3 ballDirection = currentAnim.originatingCommand.touchInfo.desiredDirection;
                        float ballPower = currentAnim.originatingCommand.touchInfo.desiredPower;
                        IHumanoidPlayer targetPlayer = currentAnim.originatingCommand.touchInfo.targetPlayer;

                        // refine the pass with the situation at the touch (the pass was planned at the start of the anim)
                        Vector3 inputDirection = currentAnim.originatingCommand.touchInfo.inputDirection;
                        if (CastPlayer().GetExternalController() != null) inputDirection = CastPlayer().GetExternalController().GetDirection();
                        Vector3 tmpBallDirection = ballDirection;
                        float tmpBallPower = ballPower;
                        IHumanoidPlayer tmpTargetPlayer = null;
                        match.AI_GetPass(CastPlayer(), currentAnim.originatingCommand.desiredFunctionType, inputDirection, currentAnim.originatingCommand.touchInfo.inputPower,
                                         currentAnim.originatingCommand.touchInfo.autoDirectionBias, currentAnim.originatingCommand.touchInfo.autoPowerBias,
                                         ref tmpBallDirection, ref tmpBallPower, ref tmpTargetPlayer, currentAnim.originatingCommand.touchInfo.forcedTargetPlayer);
                        float maxDeviationAngle = 0.15f * pi;
                        float angleDiff = tmpBallDirection.Get2D().GetAngle2D(ballDirection.Get2D());
                        if (Math.Abs(angleDiff) <= maxDeviationAngle)
                        {
                            ballDirection = tmpBallDirection;
                            ballPower = tmpBallPower;
                            targetPlayer = tmpTargetPlayer;
                        }
                        else if (Math.Abs(angleDiff) < 2.0f * maxDeviationAngle)
                        {
                            float clampedAngleDiff = clamp(angleDiff, -maxDeviationAngle, maxDeviationAngle);
                            ballDirection = ballDirection.GetRotated2D(clampedAngleDiff);
                            if (tmpTargetPlayer != targetPlayer)
                            {
                                float refinedBias = NormalizedClamp(Math.Abs(clampedAngleDiff), 0.0f, Math.Abs(angleDiff));
                                ballPower = ballPower * (1.0f - refinedBias) + tmpBallPower * refinedBias;
                                targetPlayer = tmpTargetPlayer;
                            }
                            else
                            {
                                ballPower = tmpBallPower;
                            }
                        } // else: just stick to original

                        if (targetPlayer != null) team.SelectPlayer(targetPlayer);

                        float zcurve = 0.0f;
                        Vector3 touchVec = ballDirection * 36 * (ballPower + 0.3f);

                        if (_PassFiddlingEnabled())
                        {
                            touchVec = GetBestPossibleTouch(touchVec, currentAnim.functionType);

                            // body/touch angle curl
                            float bodyTouchAngle = spatialState.bodyDirectionVec.GetAngle2D(touchVec) / pi;
                            if (Math.Abs(bodyTouchAngle) > 0.5f) bodyTouchAngle = (1.0f - Math.Abs(bodyTouchAngle)) * signSide(bodyTouchAngle);
                            bodyTouchAngle *= 2.0f;
                            float amount = bodyTouchAngle * 0.25f;
                            if (currentAnim.functionType == e_FunctionType_HighPass) amount *= 0.2f;
                            touchVec.Rotate2D(amount * (0.4f + 0.6f * NormalizedClamp(touchVec.GetLength(), 0.0f, 70.0f)));
                            zcurve = amount * -340;
                        }

                        touchVec = touchVec * (1.0f - bumpyRideBias) + currentBallVec * bumpyRideBias;
                        match.GetBall().Touch(touchVec);
                        match.GetBall().TriggerBallTouchSound(MathF.Pow(NormalizedClamp(touchVec.GetLength(), 4.0f, 40.0f), 0.7f));

                        float forwardness = 3.5f;
                        if (currentAnim.functionType == e_FunctionType_HighPass) forwardness = -1.3f;
                        float xRot = touchVec.GetNormalized(0).y * (clamp(touchVec.GetLength(), 0.0f, 15.0f) * forwardness);
                        float yRot = touchVec.GetNormalized(0).x * (clamp(touchVec.GetLength(), 0.0f, 15.0f) * forwardness);
                        match.GetBall().SetRotation(xRot, yRot, zcurve, 0.9f * (1.0f - bumpyRideBias));

                        team.SetLastTouchPlayer(CastPlayer(), GetTouchTypeForBodyPart(currentAnim.anim.GetVariable("touch_bodypart")));
                        CastPlayer().UpdatePossessionStats(false);
                        if (targetPlayer != null) targetPlayer.UpdatePossessionStats(false);
                    }
                    else if (currentAnim.functionType == e_FunctionType_Shot)
                    {
                        Vector3 ballDirection = currentAnim.originatingCommand.touchInfo.desiredDirection;

                        // (original: the refined direction is computed but GetShotVector reads touchInfo.desiredDirection)
                        Vector3 inputDirection = currentAnim.originatingCommand.touchInfo.inputDirection;
                        if (CastPlayer().GetExternalController() != null) inputDirection = CastPlayer().GetExternalController().GetDirection();
                        Vector3 ballDirectionAltered = match.AI_GetShotDirection(CastPlayer(), inputDirection, currentAnim.originatingCommand.touchInfo.autoDirectionBias);
                        float maxDeviationAngle = 0.1f * pi;
                        float angleDiff = ballDirectionAltered.Get2D().GetAngle2D(ballDirection.Get2D());
                        if (Math.Abs(angleDiff) > maxDeviationAngle)
                        {
                            float clampedAngleDiff = clamp(angleDiff, -maxDeviationAngle, maxDeviationAngle);
                            ballDirection = ballDirection.GetRotated2D(clampedAngleDiff);
                        }
                        else
                        {
                            ballDirection = ballDirectionAltered;
                        }

                        Vector3 touchVec = GetShotVector(match, CastPlayer(), nextStartPos, nextStartAngle, nextBodyAngle, CalculateOutgoingMovement(currentAnim.positions), currentAnim, currentAnim.frameNum, spatialState, decayingPositionOffset,
                                                         out float xRot, out float yRot, out float zRot, currentAnim.originatingCommand.touchInfo.autoDirectionBias);
                        touchVec = touchVec * (1.0f - bumpyRideBias) + currentBallVec * bumpyRideBias;
                        match.GetBall().Touch(touchVec);
                        match.GetBall().SetRotation(xRot, yRot, zRot, 0.7f * (1.0f - bumpyRideBias));
                        match.GetBall().TriggerBallTouchSound(MathF.Pow(NormalizedClamp(touchVec.GetLength(), 4.0f, 40.0f), 0.7f));

                        team.SetLastTouchPlayer(CastPlayer(), GetTouchTypeForBodyPart(currentAnim.anim.GetVariable("touch_bodypart")));
                        match.AddShot(team.GetID());
                    }
                    else if (currentAnim.functionType == e_FunctionType_Interfere)
                    {
                        Vector3 touchVec = GetTrapVector(match, CastPlayer(), nextStartPos, nextStartAngle, nextBodyAngle, CalculateOutgoingMovement(currentAnim.positions), currentAnim, currentAnim.frameNum, spatialState, decayingPositionOffset, out float xRot, out float yRot);
                        touchVec = touchVec * 0.5f + (match.GetBall().Predict(0).Get2D() - spatialState.position).GetNormalized() * 4.0f + new Vector3(0, 0, random(0.5f, 1.5f));
                        touchVec = touchVec * (1.0f - bumpyRideBias) + currentBallVec * bumpyRideBias;
                        match.GetBall().Touch(touchVec);
                        match.GetBall().SetRotation(xRot, yRot, 0.3f * (1.0f - bumpyRideBias)); // (original: 3 arguments -> z rotation, bias 1)
                        team.SetLastTouchPlayer(CastPlayer(), e_TouchType_Accidental); // it's not truly accidental, but the resulting direction somewhat is, so goalies may fetch these balls
                    }
                    else if (currentAnim.functionType == e_FunctionType_Deflect)
                    {
                        bool canRetain = true; // can we grab hold of the ball?
                        if (currentAnim.anim.GetVariable("outgoing_retain_state") == "") canRetain = false; // not the right anim, hopeless!
                        if (match.GetBallRetainer() != null) canRetain = false; // somebody is already holding the ball

                        float veloDifficulty = NormalizedClamp((match.GetBall().GetMovement() - player.GetMovement()).GetLength(), 0.0f, 40.0f);
                        float reactionDifficulty = 0.0f;
                        IHumanoidPlayer lastTouchPlayer = match.GetTeam(Math.Abs(team.GetID() - 1)).GetLastTouchPlayer();
                        if (lastTouchPlayer != null)
                        {
                            reactionDifficulty = MathF.Pow(lastTouchPlayer.GetLastTouchBias((int)(1200 - player.GetStat("physical_reaction") * 400)), 0.6f);
                        }
                        if ((1.0f - veloDifficulty) * (1.0f - reactionDifficulty) < 0.3f) canRetain = false; // too hard!

                        if (canRetain)
                        {
                            match.SetBallRetainer(CastPlayer());
                        }
                        else
                        {
                            Vector3 currentBallMovement = match.GetBall().GetMovement().Get2D();
                            Vector3 playerMovement = spatialState.movement;
                            Vector3 touchVec = (-currentBallMovement * 0.1f + playerMovement * 2.0f + new Vector3(-team.GetSide(), 0, 0) * 4.0f + new Vector3(0, random(-1, 1), 0)).GetNormalized(0) * (currentBallMovement.GetLength() * 0.3f + playerMovement.GetLength() * 2.5f);
                            touchVec.z += 1.2f;
                            touchVec = touchVec * (1.0f - bumpyRideBias) + currentBallVec * bumpyRideBias;
                            match.GetBall().Touch(touchVec);
                            match.GetBall().SetRotation(0, 0, 0, 0.2f * (1.0f - bumpyRideBias));
                        }
                        team.SetLastTouchPlayer(CastPlayer(), e_TouchType_Accidental);
                    }
                    else if (currentAnim.functionType == e_FunctionType_Sliding)
                    {
                        Vector3 touchVec = StringUtils.GetVectorFromString(currentAnim.anim.GetVariable("balldirection")).GetRotated2D(spatialState.angle);
                        touchVec = touchVec * 6.0f + match.GetBall().GetMovement() * -0.28f;
                        touchVec += new Vector3(0, 0, 6);
                        touchVec = touchVec * (1.0f - bumpyRideBias) + currentBallVec * bumpyRideBias;
                        match.GetBall().Touch(touchVec);
                        team.SetLastTouchPlayer(CastPlayer(), e_TouchType_Accidental);
                    }
                }
            }

            // ---- ball retainer (goalkeeper holding the ball): glue the ball to the retaining body part
            if (match.GetBallRetainer() == player)
            {
                if ((currentAnim.touchFrame <= currentAnim.frameNum && currentAnim.anim.GetVariable("outgoing_retain_state") != "") ||
                    (currentAnim.touchFrame > currentAnim.frameNum && currentAnim.anim.GetVariable("incoming_retain_state") != "") ||
                    (currentAnim.anim.GetVariable("incoming_retain_state") != "" && currentAnim.anim.GetVariable("outgoing_retain_state") != ""))
                {
                    if (!nodeMap.TryGetValue(currentAnim.anim.GetVariable("outgoing_retain_state"), out Node bodyPart))
                    {
                        nodeMap.TryGetValue(currentAnim.anim.GetVariable("incoming_retain_state"), out bodyPart);
                    }
                    match.GetBall().Touch(new Vector3(0));
                    match.GetBall().SetRotation(0, 0, 0, 1.0f);
                    match.GetBall().SetPosition(bodyPart.GetDerivedPosition() + bodyPart.GetDerivedRotation() * new Vector3(0, 0, -0.36f));
                    team.SetLastTouchPlayer(CastPlayer(), e_TouchType_Intentional_Nonkicked);
                }
                else
                {
                    match.SetBallRetainer(null);
                }
            }

            // ---- action smuggle: spread the 'cheat' offset over the frames up to the touch (cosine profile)
            if (currentAnim.touchFrame != -1 && currentAnim.frameNum <= currentAnim.touchFrame)
            {
                float value = MathF.Cos((currentAnim.frameNum / (float)(currentAnim.touchFrame + 1) - 0.5f) * pi * 2.0f) + 1.0f;
                value = value * 0.1f + 0.9f;
                spatialState.actionSmuggleMovement = (currentAnim.actionSmuggle / (float)(currentAnim.touchFrame + 1)) * value * 100.0f;
                currentAnim.actionSmuggleOffset += spatialState.actionSmuggleMovement / 100.0f;
            }
            else
            {
                spatialState.actionSmuggleMovement = new Vector3(0);
            }

            // ---- movement smuggle
            if (currentAnim.touchFrame == -1 && currentAnim.frameNum <= currentAnim.anim.GetEffectiveFrameCount())
            { // omit one frame, or balltouch will be influenced because of velo (original)
                float value = MathF.Cos((currentAnim.frameNum / (float)(currentAnim.anim.GetEffectiveFrameCount() + 1) - 0.5f) * pi * 2.0f) + 1.0f;
                value = value * 0.1f + 0.9f;
                spatialState.movementSmuggleMovement = (currentAnim.movementSmuggle / (float)(currentAnim.anim.GetEffectiveFrameCount() + 1)) * value * 100.0f;
                currentAnim.movementSmuggleOffset += spatialState.movementSmuggleMovement / 100.0f;
            }
            else
            {
                spatialState.movementSmuggleMovement = new Vector3(0);
            }

            // ---- rotation smuggle
            int beginRotationFrameCount = 16; // after this amount of frames, be ready with 'ease-in' rotation smuggle
            float cappedFrameBias = Math.Min(1.0f, (currentAnim.frameNum + 1) / (float)Math.Min(beginRotationFrameCount, currentAnim.anim.GetEffectiveFrameCount() + 1));
            float beginFrameBias = cappedFrameBias;
            float endFrameBias = cappedFrameBias;
            if (currentAnim.touchFrame != -1)
            {
                beginFrameBias = Math.Min(1.0f, (currentAnim.frameNum + 1) / (float)Math.Min(beginRotationFrameCount, currentAnim.touchFrame + 1));
                if (!allowPreTouchRotationSmuggle)
                {
                    if (currentAnim.frameNum > currentAnim.touchFrame)
                    {
                        endFrameBias = (currentAnim.frameNum - currentAnim.touchFrame) / (float)(currentAnim.anim.GetEffectiveFrameCount() - currentAnim.touchFrame);
                    }
                    else
                    {
                        endFrameBias = 0.0f;
                    }
                }
            }
            currentAnim.rotationSmuggleOffset = currentAnim.rotationSmuggle.begin * (1.0f - beginFrameBias) +
                                                currentAnim.rotationSmuggle.end * endFrameBias;

            // ---- goalkeeper holding the ball can't leave the penalty box
            if (match.GetBallRetainer() == player && CastPlayer().GetFormationEntry().role == e_PlayerRole.e_PlayerRole_GK && (match.IsInSetPiece() == false && match.IsInPlay() == true))
            {
                if (match.GetBall().Predict(0).y > 20.05f)
                {
                    OffsetPosition(new Vector3(0, clamp(20.05f - match.GetBall().Predict(0).y, -0.5f, 0.5f), 0) * 0.3f);
                }
                if (match.GetBall().Predict(0).y < -20.05f)
                {
                    OffsetPosition(new Vector3(0, clamp(-20.05f - match.GetBall().Predict(0).y, -0.5f, 0.5f), 0) * 0.3f);
                }
                if (match.GetBall().Predict(0).x * -team.GetSide() > -pitchHalfW + 16.4f)
                {
                    OffsetPosition(new Vector3(clamp((-pitchHalfW + 16.4f) - match.GetBall().Predict(0).x * -team.GetSide(), -0.5f, 0.5f), 0, 0) * -team.GetSide() * 0.3f);
                }
                if (match.GetBall().Predict(0).x * -team.GetSide() < -pitchHalfW + 0.1f)
                {
                    OffsetPosition(new Vector3(clamp((-pitchHalfW + 0.1f) - match.GetBall().Predict(0).x * -team.GetSide(), -0.5f, 0.5f), 0, 0) * -team.GetSide() * 0.4f);
                }
            }

            animApplyBuffer.frameNum = currentAnim.frameNum;

            if (currentAnim.positions.Count > currentAnim.frameNum)
            {
                animApplyBuffer.position = startPos + currentAnim.positions[currentAnim.frameNum] + currentAnim.actionSmuggleOffset + currentAnim.actionSmuggleSustainOffset + currentAnim.movementSmuggleOffset;
                animApplyBuffer.orientation = startAngle + currentAnim.rotationSmuggleOffset;
                animApplyBuffer.noPos = true;
            }
            else
            {
                animApplyBuffer.position = startPos + currentAnim.actionSmuggleOffset + currentAnim.actionSmuggleSustainOffset + currentAnim.movementSmuggleOffset;
                animApplyBuffer.orientation = startAngle;
                animApplyBuffer.noPos = false;
            }

            animApplyBuffer.SetOffsets(offsets);
        }

        // ------------------------------------------------------------------------------------------- geom offsets

        public override void CalculateGeomOffsets()
        {
            SetOffset("middle", 0.0f, Quaternion.Identity);
            SetOffset("neck", 0.0f, Quaternion.Identity);
            SetOffset("left_thigh", 0.0f, Quaternion.Identity);
            SetOffset("right_thigh", 0.0f, Quaternion.Identity);
            SetOffset("left_knee", 0.0f, Quaternion.Identity);
            SetOffset("right_knee", 0.0f, Quaternion.Identity);
            SetOffset("left_ankle", 0.0f, Quaternion.Identity);
            SetOffset("right_ankle", 0.0f, Quaternion.Identity);
            SetOffset("left_shoulder", 0.0f, Quaternion.Identity);
            SetOffset("right_shoulder", 0.0f, Quaternion.Identity);
            SetOffset("left_elbow", 0.0f, Quaternion.Identity);
            SetOffset("right_elbow", 0.0f, Quaternion.Identity);
            SetOffset("body", 0.0f, Quaternion.Identity);

            bool adaptLegsToTrueVelocity = true;
            float adaptLegsToTrueVelocity_influence = 0.7f;
            bool adaptBodyToBallPosition = true;
            float adaptBodyToBallPosition_influence = 0.5f;
            bool adaptLegToTouchPos = false;
            float adaptLegToTouchPos_influence = 0.5f;
            bool adaptArmsToOpp = true;
            float adaptArmsToOpp_influence = 0.9f;

            if (match.IsInPlay() && match.GetBallRetainer() != player)
            {
                if (currentAnim.functionType == e_FunctionType_Movement)
                {
                    // legs: bend when the actual velocity is lower than the animation's
                    if (adaptLegsToTrueVelocity)
                    {
                        float actualVelo = spatialState.actualMovement.GetLength();
                        float animVelo = spatialState.animMovement.GetLength();
                        float veloFactor = (actualVelo + 0.2f) / (animVelo + 0.2f); // avoid div by zero
                        float allowFasterFactor = 0.0f;
                        if (spatialState.actualMovement.GetLength() > 7.0f) allowFasterFactor = (float)(allowFasterFactor + 0.1);
                        veloFactor = clamp(veloFactor, 0.1f, 1.0f + allowFasterFactor);

                        float bendFactor = 0.8f;
                        Quaternion defaultLeftHipOrientation = Quaternion.Identity;
                        defaultLeftHipOrientation.SetAngleAxis(-0.15f * pi * bendFactor, new Vector3(1, (float)0.06, (float)-0.12).GetNormalized());
                        Quaternion defaultRightHipOrientation = Quaternion.Identity;
                        defaultRightHipOrientation.SetAngleAxis(-0.15f * pi * bendFactor, new Vector3(1, (float)-0.06, (float)0.12).GetNormalized());
                        Quaternion defaultKneeOrientation = Quaternion.Identity;
                        defaultKneeOrientation.SetAngleAxis(0.3f * pi * bendFactor, new Vector3(1, 0, 0));
                        Quaternion defaultAnkleOrientation = Quaternion.Identity;
                        defaultAnkleOrientation.SetAngleAxis(-0.1f * pi * bendFactor, new Vector3(1, 0, 0));
                        SetOffset("left_thigh", (1.0f - veloFactor) * adaptLegsToTrueVelocity_influence, defaultLeftHipOrientation);
                        SetOffset("right_thigh", (1.0f - veloFactor) * adaptLegsToTrueVelocity_influence, defaultRightHipOrientation);
                        SetOffset("left_knee", (1.0f - veloFactor) * adaptLegsToTrueVelocity_influence, defaultKneeOrientation);
                        SetOffset("right_knee", (1.0f - veloFactor) * adaptLegsToTrueVelocity_influence, defaultKneeOrientation);
                        SetOffset("left_ankle", (1.0f - veloFactor) * adaptLegsToTrueVelocity_influence, defaultAnkleOrientation);
                        SetOffset("right_ankle", (1.0f - veloFactor) * adaptLegsToTrueVelocity_influence, defaultAnkleOrientation);
                    }

                    // upper body / head: look at the ball
                    if (adaptBodyToBallPosition && !CastPlayer().HasPossession())
                    {
                        Vector3 toBall = (currentMentalImage.GetBallPrediction(10).Get2D() - spatialState.position).GetNormalized(spatialState.directionVec);
                        float angle = toBall.GetAngle2D(spatialState.relBodyDirectionVecNonquantized.GetRotated2D(spatialState.angle));
                        angle = clamp(Math.Abs(angle) - 0.05f * pi, 0.0f, pi) * signSide(angle); // less influence
                        float lookAtBallBias = MathF.Pow(1.0f - Math.Abs(angle / pi), 0.3f);
                        lookAtBallBias = clamp(lookAtBallBias * adaptBodyToBallPosition_influence, 0.0f, 1.0f);
                        float ballDistance = match.GetBall().Predict(100).Get2D().GetDistance(spatialState.position);
                        float ballProximityFalloff = 1.6f;
                        if (ballDistance < ballProximityFalloff)
                        { // close ball can be a problem
                            lookAtBallBias *= NormalizedClamp(ballDistance, ballProximityFalloff * 0.4f, ballProximityFalloff);
                        }
                        lookAtBallBias *= 1.0f - MathF.Pow(NormalizedClamp(spatialState.floatVelocity, idleVelocity, sprintVelocity - 0.5f), 2.0f) * 0.3f; // less effect on high velo

                        Quaternion middleOrientation = Quaternion.Identity; middleOrientation.SetAngleAxis(angle, new Vector3(0, 0, 1));
                        middleOrientation.Normalize();
                        SetOffset("middle", lookAtBallBias * 0.3f, middleOrientation, true);
                        Quaternion headOrientation = Quaternion.Identity; headOrientation.SetAngleAxis(angle, new Vector3(0, 0, 1));
                        headOrientation.Normalize();
                        SetOffset("neck", lookAtBallBias * 0.7f, headOrientation, true);
                    }

                    // arms: hold off the opponent next to us
                    if (adaptArmsToOpp)
                    {
                        IHumanoidPlayer opp = match.GetPlayer(match.GetTeam(Math.Abs(team.GetID() - 1)).GetBestPossessionPlayerID());
                        if ((opp.GetPosition() - spatialState.position).GetLength() < 1.4 && opp.GetDirectionVec().GetDotProduct(spatialState.directionVec) > 0.0)
                        {
                            Vector3 baseRotVec = new Vector3(0, -1, 0).GetRotated2D(spatialState.angle).GetRotated2D(spatialState.relBodyAngle);
                            Vector3 oppVec = opp.GetPosition() - spatialState.position;
                            float angle = baseRotVec.GetAngle2D(oppVec.GetNormalized(baseRotVec));
                            Quaternion shoulder = Quaternion.Identity;
                            Quaternion elbow = Quaternion.Identity;
                            if (Math.Abs(angle) > 0.6 * pi && Math.Abs(angle) < 0.85 * pi)
                            {
                                if (angle > 0)
                                {
                                    shoulder.SetAngleAxis((float)(0.4 * pi), new Vector3(0, 1, 0));
                                    elbow.SetAngleAxis(0, new Vector3(0, 1, 0));
                                    SetOffset("right_shoulder", 0.8f * adaptArmsToOpp_influence, shoulder.GetNormalized());
                                    SetOffset("right_elbow", 0.7f * adaptArmsToOpp_influence, elbow.GetNormalized());
                                }
                                else
                                {
                                    shoulder.SetAngleAxis((float)(-0.4 * pi), new Vector3(0, 1, 0));
                                    elbow.SetAngleAxis(0, new Vector3(0, 1, 0));
                                    SetOffset("left_shoulder", 0.8f * adaptArmsToOpp_influence, shoulder.GetNormalized());
                                    SetOffset("left_elbow", 0.7f * adaptArmsToOpp_influence, elbow.GetNormalized());
                                }
                                Quaternion middle = Quaternion.Identity;
                                middle.SetAngleAxis(0.2f * pi, new Vector3(1, 0, 0));
                                SetOffset("middle", 0.3f * adaptArmsToOpp_influence, middle.GetNormalized());
                            }
                            if (Math.Abs(angle) > 0.2 * pi && Math.Abs(angle) <= 0.6 * pi)
                            {
                                if (angle > 0)
                                {
                                    shoulder.SetAngleAxis((float)(0.4 * pi), new Vector3(0, 1, 0));
                                    elbow.SetAngleAxis((float)(-0.5 * pi), new Vector3(1, 0, 0));
                                    SetOffset("right_shoulder", 0.7f * adaptArmsToOpp_influence, shoulder.GetNormalized());
                                    SetOffset("right_elbow", 0.8f * adaptArmsToOpp_influence, elbow.GetNormalized());
                                }
                                else
                                {
                                    shoulder.SetAngleAxis((float)(-0.4 * pi), new Vector3(0, 1, 0));
                                    elbow.SetAngleAxis((float)(-0.5 * pi), new Vector3(1, 0, 0));
                                    SetOffset("left_shoulder", 0.7f * adaptArmsToOpp_influence, shoulder.GetNormalized());
                                    SetOffset("left_elbow", 0.8f * adaptArmsToOpp_influence, elbow.GetNormalized());
                                }
                            }
                            if (Math.Abs(angle) < 0.2)
                            {
                                if (angle > 0)
                                {
                                    shoulder.SetAngleAxis((float)(-0.4 * pi), new Vector3(1, 0, 0));
                                    elbow.SetAngleAxis((float)(-0.2 * pi), new Vector3(1, 0, 0));
                                    SetOffset("right_shoulder", 0.6f * adaptArmsToOpp_influence, shoulder.GetNormalized());
                                    SetOffset("right_elbow", 0.8f * adaptArmsToOpp_influence, elbow.GetNormalized());
                                }
                                else
                                {
                                    shoulder.SetAngleAxis((float)(-0.4 * pi), new Vector3(1, 0, 0));
                                    elbow.SetAngleAxis((float)(-0.2 * pi), new Vector3(1, 0, 0));
                                    SetOffset("left_shoulder", 0.6f * adaptArmsToOpp_influence, shoulder.GetNormalized());
                                    SetOffset("left_elbow", 0.8f * adaptArmsToOpp_influence, elbow.GetNormalized());
                                }
                            }
                        }
                    }
                }
                else if (currentAnim.touchFrame != -1)
                {
                    if (adaptLegToTouchPos) AdaptLegToTouchPos(adaptLegToTouchPos_influence);
                }
            }
        }

        /// <summary>Disabled in the original (adaptLegToTouchPos = false); ported for completeness.</summary>
        void AdaptLegToTouchPos(float adaptLegToTouchPos_influence)
        {
            int smoothFrames = 0;
            string bodypart = currentAnim.anim.GetVariable("touch_bodypart");
            int leftOrRightLeg = 0; // -1 == left, 1 == right
            if (bodypart.Contains("left_foot") || bodypart.Contains("left_leg")) leftOrRightLeg = -1;
            if (bodypart.Contains("right_foot") || bodypart.Contains("right_leg")) leftOrRightLeg = 1;
            if (leftOrRightLeg == 0) return; // wrong bodypart? don't do anything

            int influenceFrames = 8;
            float frameFactor = curve(NormalizedClamp(influenceFrames - Math.Abs(currentAnim.frameNum - (currentAnim.touchFrame - smoothFrames)), 0.0f, (float)influenceFrames), 0.5f);
            float neededFactor = 1.0f;

            Vector3 hipJointPos;
            if (leftOrRightLeg == -1) hipJointPos = nodeMap["left_thigh"].GetDerivedPosition();
            else hipJointPos = nodeMap["right_thigh"].GetDerivedPosition();
            Quaternion bodyOrientationRel = nodeMap["body"].GetRotation();
            Vector3 autoTouchOffsetRel = currentAnim.touchPos - hipJointPos;
            autoTouchOffsetRel.Rotate2D(-spatialState.angle - spatialState.relBodyAngleNonquantized);
            Vector3 bodyPosTouch = currentAnim.positions[currentAnim.touchFrame - smoothFrames];
            Vector3 bodyPosNow = currentAnim.positions[currentAnim.frameNum];
            autoTouchOffsetRel -= (bodyPosTouch - bodyPosNow).GetRotated2D(-spatialState.angle - spatialState.relBodyAngleNonquantized);

            float bendAngle = (1.0f - NormalizedClamp(autoTouchOffsetRel.GetLength(), 0.5f, 1.0f)) * 0.34f * pi;
            float insideFactor = 0.4f;
            Quaternion hipTwist = Quaternion.Identity; hipTwist.SetAngleAxis(0.5f * pi, new Vector3(0, 0, -leftOrRightLeg * insideFactor));
            Quaternion defaultHipOrientation = Quaternion.Identity; defaultHipOrientation.SetAngleAxis(-0.03f * pi - bendAngle, new Vector3(1, 0, 0)); defaultHipOrientation = hipTwist * defaultHipOrientation;
            Quaternion defaultKneeOrientation = Quaternion.Identity; defaultKneeOrientation.SetAngleAxis(0.1f * pi + bendAngle * 2.2f, new Vector3(1, 0, 0));
            Quaternion defaultAnkleOrientation = Quaternion.Identity; defaultAnkleOrientation.SetAngleAxis(0.4f * pi - bendAngle * 1.2f, new Vector3(1, 0, 0));

            Vector3 zy = new Vector3(autoTouchOffsetRel.z, autoTouchOffsetRel.y, 0.0f);
            float angle_X = zy.GetAngle2D(new Vector3(-1, 0, 0));
            Vector3 zx = new Vector3(autoTouchOffsetRel.z, autoTouchOffsetRel.x, 0.0f);
            float angle_Y = zx.GetAngle2D(new Vector3(-1, 0, 0));
            Quaternion sway_X = Quaternion.Identity; sway_X.SetAngleAxis(angle_X, new Vector3(-1, 0, 0));
            Quaternion sway_Y = Quaternion.Identity; sway_Y.SetAngleAxis(angle_Y, new Vector3(0, 1, 0));
            defaultHipOrientation = sway_X * defaultHipOrientation;
            defaultHipOrientation.Normalize();
            defaultHipOrientation = sway_Y * defaultHipOrientation;
            defaultHipOrientation.Normalize();

            Quaternion quatZ = Quaternion.Identity; quatZ.SetAngleAxis(-spatialState.angle - spatialState.relBodyAngleNonquantized, new Vector3(0, 0, -1));
            defaultHipOrientation = quatZ * defaultHipOrientation;
            defaultHipOrientation.Normalize();
            defaultHipOrientation = bodyOrientationRel.GetInverse() * defaultHipOrientation;
            defaultHipOrientation.Normalize();

            if (leftOrRightLeg == -1)
            {
                SetOffset("left_thigh", frameFactor * neededFactor * adaptLegToTouchPos_influence, defaultHipOrientation);
                SetOffset("left_knee", frameFactor * neededFactor * adaptLegToTouchPos_influence, defaultKneeOrientation);
                SetOffset("left_ankle", frameFactor * neededFactor * adaptLegToTouchPos_influence, defaultAnkleOrientation);
            }
            else
            {
                SetOffset("right_thigh", frameFactor * neededFactor * adaptLegToTouchPos_influence, defaultHipOrientation);
                SetOffset("right_knee", frameFactor * neededFactor * adaptLegToTouchPos_influence, defaultKneeOrientation);
                SetOffset("right_ankle", frameFactor * neededFactor * adaptLegToTouchPos_influence, defaultAnkleOrientation);
            }
        }

        // ------------------------------------------------------------------------------------------- retain / reset

        public void SelectRetainAnim()
        {
            CrudeSelectionQuery query = new CrudeSelectionQuery();
            query.byFunctionType = true;
            query.functionType = e_FunctionType_Movement;
            query.byIncomingVelocity = true;
            query.incomingVelocity = e_Velocity_Idle;
            query.byOutgoingVelocity = true;
            query.outgoingVelocity = e_Velocity_Idle;
            query.properties.Set("incoming_retain_state", "right_elbow");
            query.properties.Set("outgoing_retain_state", "right_elbow");

            List<int> dataSet = new List<int>();
            anims.CrudeSelection(dataSet, query);

            sorter.Sort(dataSet, key_MovementSimilarity);

            startAngle = FixAngle((new Vector3(0) - startPos).GetAngle2D());

            currentAnim.positions.Clear();
            currentAnim.anim = anims.GetAnim(dataSet[0]);
            currentAnim.id = dataSet[0];
            currentAnim.frameNum = 0;
            currentAnim.touchFrame = -1;
            currentAnim.fullActionSmuggle = new Vector3(0);
            currentAnim.actionSmuggle = new Vector3(0);
            currentAnim.actionSmuggleOffset = new Vector3(0);
            currentAnim.actionSmuggleSustain = new Vector3(0);
            currentAnim.actionSmuggleSustainOffset = new Vector3(0);
            currentAnim.movementSmuggle = new Vector3(0);
            currentAnim.movementSmuggleOffset = new Vector3(0);
            currentAnim.rotationSmuggle.begin = 0;
            currentAnim.rotationSmuggle.end = 0;
            currentAnim.rotationSmuggleOffset = 0;
            currentAnim.functionType = e_FunctionType_Movement;

            animApplyBuffer.anim = currentAnim.anim;
            animApplyBuffer.smooth = false;
            animApplyBuffer.position = startPos;
            animApplyBuffer.orientation = startAngle;
            animApplyBuffer.offsets.Clear();

            buf_animApplyBuffer.CopyFrom(animApplyBuffer);

            match.SetBallRetainer(CastPlayer());
        }

        public override void ResetSituation(Vector3 focusPos)
        {
            base.ResetSituation(focusPos);
        }

        protected float GetHasteFactor(bool considerOpponentProximity = true)
        {
            float haste = 0.0f;

            float playerMovementInfluence = 0.5f; // because a player is quite moveable, take it less seriously
            float playerBallDistanceNow = (currentMentalImage.GetBallPrediction(50).Get2D() - (spatialState.position + spatialState.movement * 0.05f * playerMovementInfluence)).GetLength();
            float playerBallDistanceFuture = (currentMentalImage.GetBallPrediction(500).Get2D() - (spatialState.position + spatialState.movement * 0.5f * playerMovementInfluence)).GetLength();
            haste = NormalizedClamp((playerBallDistanceFuture - playerBallDistanceNow), 0.0f, 1.0f);

            if (haste <= 1.0 && considerOpponentProximity)
            {
                if (team.GetTeamPossessionAmount() < 2.0f) haste += 1.0f - team.GetTeamPossessionAmount() * 0.5f;
            }

            return clamp(haste, 0.0f, 1.0f);
        }

        // ------------------------------------------------------------------------------------------- selection

        /// <summary>returns false on no applicable anim found</summary>
        protected override bool SelectAnim(PlayerCommand command, e_InterruptAnim localInterruptAnim, bool preferPassAndShot = false)
        {
            // optimization: ball actions only when the ball is near (and not moving away)
            if (command.desiredFunctionType != e_FunctionType_Movement &&
                command.desiredFunctionType != e_FunctionType_Trip &&
                command.desiredFunctionType != e_FunctionType_Special &&
                command.desiredFunctionType != e_FunctionType_Sliding)
            {
                if ((currentMentalImage.GetBallPrediction(200).Get2D() - spatialState.position).GetLength() > ballDistanceOptimizeThreshold)
                {
                    return false;
                }
                if ((currentMentalImage.GetBallPrediction(defaultTouchOffset_ms).Get2D() - spatialState.position).GetLength() > 2.0f &&
                    (currentMentalImage.GetBallPrediction(defaultTouchOffset_ms).Get2D() - (player.GetPosition() + player.GetMovement() * defaultTouchOffset_ms * 0.001f)).GetLength() >
                    (currentMentalImage.GetBallPrediction(0).Get2D() - (player.GetPosition())).GetLength())
                { // ball moving away from player
                    return false;
                }
            }

            // the mental image differs too much from reality: wait for a fresher image
            if (command.desiredFunctionType != e_FunctionType_Movement &&
                command.desiredFunctionType != e_FunctionType_Trip &&
                command.desiredFunctionType != e_FunctionType_Special &&
                command.desiredFunctionType != e_FunctionType_Sliding &&
                command.desiredFunctionType != e_FunctionType_Deflect && match.GetBallRetainer() != player)
            {
                if ((currentMentalImage.GetBallPrediction(1000) - match.GetBall().Predict(1000)).GetLength() > 2.0f) return false;
            }

            // not in the original: the modern profile lets the human controlled player re-select more freely
            GameplayProfile profile = settings.Profile;
            bool modernControl = profile.IsModern && player.GetExternalController() != null;

            if (localInterruptAnim == e_InterruptAnim_ReQueue)
            {
                float focusDistance = (match.GetDesignatedPossessionPlayer().GetPosition() - spatialState.position).GetLength();
                bool farFromFocus = focusDistance > 12.0f && !(modernControl && profile.ReQueueAnywhere);
                int minRemainingFrames = modernControl ? profile.MinRemainingMovementReQueueFrames : minRemainingMovementReQueueFrames;

                if (currentAnim.functionType != e_FunctionType_Movement && command.desiredFunctionType == e_FunctionType_Movement) return false;
                if (currentAnim.functionType == e_FunctionType_Movement && command.desiredFunctionType == e_FunctionType_Movement && (CastPlayer().HasPossession() || farFromFocus)) return false;
                if (currentAnim.functionType == e_FunctionType_Movement && command.desiredFunctionType == e_FunctionType_Movement && currentAnim.frameNum + minRemainingFrames > currentAnim.anim.GetEffectiveFrameCount()) return false;
                if (currentAnim.functionType == e_FunctionType_Movement && command.desiredFunctionType == e_FunctionType_Movement && (!allowMovementReQueue || reQueueDelayFrames > 0)) return false;
                if (currentAnim.functionType == e_FunctionType_BallControl && command.desiredFunctionType == e_FunctionType_BallControl && (!allowBallControlReQueue || currentAnim.frameNum > maxBallControlReQueueFrame || reQueueDelayFrames > 0)) return false;
                if (currentAnim.functionType == e_FunctionType_BallControl && command.desiredFunctionType == e_FunctionType_Trap) return false;
                if (currentAnim.functionType == e_FunctionType_Trap && command.desiredFunctionType == e_FunctionType_Trap && (!allowTrapReQueue || currentAnim.frameNum + minRemainingTrapReQueueFrames > currentAnim.touchFrame || reQueueDelayFrames > 0)) return false;
                if (currentAnim.functionType == e_FunctionType_Trap && command.desiredFunctionType == e_FunctionType_BallControl && (!allowTrapReQueue || currentAnim.frameNum + minRemainingTrapReQueueFrames > currentAnim.touchFrame || reQueueDelayFrames > 0)) return false;

                // same command as before? nothing to requeue
                if (currentAnim.originatingCommand.desiredFunctionType == command.desiredFunctionType &&
                    ((currentAnim.originatingCommand.desiredDirection * currentAnim.originatingCommand.desiredVelocityFloat) - (command.desiredDirection * command.desiredVelocityFloat)).GetLength() < (modernControl ? profile.ReQueueCommandThreshold : 1.5f))
                {
                    return false;
                }

                // the current anim already goes in the desired direction
                if ((currentAnim.functionType == e_FunctionType_Movement && command.desiredFunctionType == e_FunctionType_Movement) ||
                    (currentAnim.functionType == e_FunctionType_BallControl && command.desiredFunctionType == e_FunctionType_BallControl) ||
                    (currentAnim.functionType == e_FunctionType_Trap && command.desiredFunctionType == e_FunctionType_BallControl) ||
                    (currentAnim.functionType == e_FunctionType_Trap && command.desiredFunctionType == e_FunctionType_Trap))
                {
                    Vector3 plannedMomentumChange = currentAnim.outgoingMovement - currentAnim.incomingMovement;
                    Vector3 desiredMomentumChange = (command.desiredDirection * command.desiredVelocityFloat) - spatialState.movement;
                    if ((desiredMomentumChange.GetDotProduct(plannedMomentumChange) > 0.0f && desiredMomentumChange.GetDistance(plannedMomentumChange) < 4.0f) ||
                        desiredMomentumChange.GetDotProduct(plannedMomentumChange) > 0.8f || desiredMomentumChange.GetDistance(plannedMomentumChange) < 2.0f)
                    {
                        return false;
                    }
                }

                // don't touch again shortly after a kick, unless we want something different
                if ((currentAnim.functionType == e_FunctionType_Movement) && command.desiredFunctionType == e_FunctionType_BallControl &&
                    (unchecked(match.GetActualTime_ms() - CastPlayer().GetLastTouchTime_ms()) < 600 && CastPlayer().GetLastTouchType() == e_TouchType_Intentional_Kicked) && CastPlayer().HasPossession())
                {
                    float desiredMovementChange = (spatialState.movement - (command.desiredDirection * command.desiredVelocityFloat)).GetLength();
                    if (desiredMovementChange < 1.0f) return false;
                }
            }

            if (localInterruptAnim != e_InterruptAnim_ReQueue || currentAnim.frameNum > 12) CalculateFactualSpatialState();

            CrudeSelectionQuery query = new CrudeSelectionQuery();
            query.byFunctionType = true;
            query.functionType = command.desiredFunctionType;
            query.byFoot = false;
            query.foot = spatialState.foot == e_Foot_Left ? e_Foot_Right : e_Foot_Left;
            if (query.functionType == e_FunctionType_LongPass) query.functionType = e_FunctionType_ShortPass;
            if (command.touchInfo.desiredPower != 0.0f)
            {
                query.byOutgoingBallDirection = true;
                query.outgoingBallDirection = command.touchInfo.desiredDirection.GetRotated2D(-spatialState.angle);
            }

            query.byIncomingVelocity = true;
            query.incomingVelocity = spatialState.enumVelocity;
            if (query.functionType != e_FunctionType_Movement && query.incomingVelocity == e_Velocity_Dribble) query.incomingVelocity = e_Velocity_Walk;
            query.incomingVelocity_Strict = false;
            if (query.functionType != e_FunctionType_Movement && query.functionType != e_FunctionType_BallControl)
            {
                query.incomingVelocity_ForceLinearity = false;
                if (query.functionType != e_FunctionType_Deflect)
                {
                    query.incomingVelocity_NoDribbleToSprint = true;
                    if (query.functionType != e_FunctionType_ShortPass && query.functionType != e_FunctionType_LongPass && query.functionType != e_FunctionType_HighPass && query.functionType != e_FunctionType_Shot)
                    {
                        query.incomingVelocity_ForceLinearity = true;
                        query.incomingVelocity_NoDribbleToIdle = true;
                    }
                    else
                    { // passes and such
                        query.incomingVelocity_ForceLinearity = false;
                        query.incomingVelocity_NoDribbleToIdle = false;
                    }
                }
                else
                { // deflect
                    query.incomingVelocity_NoDribbleToSprint = false;
                    query.incomingVelocity_NoDribbleToIdle = false;
                }
            }
            else
            {
                query.incomingVelocity_Strict = true;
            }

            query.byIncomingBodyDirection = true;
            query.incomingBodyDirection = spatialState.relBodyDirectionVec;
            if (query.functionType != e_FunctionType_Movement)
            {
                query.incomingBodyDirection_Strict = false;
                if (query.functionType != e_FunctionType_Deflect)
                {
                    if (query.functionType != e_FunctionType_BallControl)
                    {
                        query.incomingBodyDirection_ForceLinearity = true;
                    }
                    else
                    {
                        query.incomingBodyDirection_ForceLinearity = false; // use ballcontrol anims as trap more often to stop ball from rolling past us
                    }
                }
                else
                { // deflect
                    query.incomingBodyDirection_ForceLinearity = false;
                }
            }
            else
            {
                query.incomingBodyDirection_Strict = true;
            }

            query.bySide = false;
            if (command.useDesiredLookAt && currentAnim.anim.GetVariable("outgoing_special_state") == "" && match.GetBallRetainer() != CastPlayer())
            {
                Vector3 playerLookAtVec = (command.desiredLookAt - spatialState.position).GetNormalized(spatialState.directionVec);
                query.lookAtVecRel = playerLookAtVec.GetRotated2D(-spatialState.angle);
                query.bySide = true;
            }

            if (command.onlyDeflectAnimsThatPickupBall == true)
            {
                query.byPickupBall = true;
                query.pickupBall = true;
            }

            if (command.desiredFunctionType == e_FunctionType_Trap ||
                command.desiredFunctionType == e_FunctionType_Interfere ||
                command.desiredFunctionType == e_FunctionType_Deflect)
            {
                query.byIncomingBallDirection = true;
                query.incomingBallDirection = (currentMentalImage.GetBallPrediction(180) - currentMentalImage.GetBallPrediction(120)).GetRotated2D(-spatialState.angle).GetNormalized(new Vector3(0)); // todo: proper prediction time (original)
            }

            if (CastPlayer().AllowLastDitch())
            {
                query.allowLastDitchAnims = true;
            }
            else
            {
                query.allowLastDitchAnims = false;
            }

            if (command.desiredFunctionType == e_FunctionType_Trip)
            {
                query.byTripType = true;
                query.tripType = command.tripType;
            }

            query.properties.Set("incoming_special_state", currentAnim.anim.GetVariable("outgoing_special_state"));
            if (match.GetBallRetainer() == player) query.properties.Set("incoming_retain_state", currentAnim.anim.GetVariable("outgoing_retain_state"));
            if (command.useSpecialVar1) query.properties.Set("specialvar1", command.specialVar1);
            if (command.useSpecialVar2) query.properties.Set("specialvar2", command.specialVar2);

            if (currentAnim.anim.GetVariable("outgoing_special_state") != "") query.incomingVelocity = e_Velocity_Idle; // standing up anims always start out idle

            List<int> dataSet = new List<int>();
            anims.CrudeSelection(dataSet, query);

            if (dataSet.Count == 0)
            {
                if (command.desiredFunctionType == e_FunctionType_Movement)
                {
                    dataSet.Add(GetIdleMovementAnimID()); // do with idle anim (should not happen too often)
                }
                else return false;
            }

            if (command.useDesiredMovement)
            {
                Vector3 relDesiredDirection = command.desiredDirection.GetRotated2D(-spatialState.angle);
                float desiredAnimationVelocityFloat = command.desiredVelocityFloat;
                SetMovementSimilarityPredicate(relDesiredDirection, FloatToEnumVelocity(desiredAnimationVelocityFloat));
                SetBodyDirectionSimilarityPredicate(command.desiredLookAt);

                if (command.desiredFunctionType == e_FunctionType_Movement)
                {
                    _KeepBestDirectionAnims(dataSet, command, true);
                    if (command.useDesiredLookAt) _KeepBestBodyDirectionAnims(dataSet, command, true);
                }
                else if (command.desiredFunctionType == e_FunctionType_BallControl)
                {
                    bool strict = true;
                    if (CastPlayer().AllowLastDitch())
                    {
                        strict = false;
                    }
                    float allowedBaseAngle = 0.0f * pi;
                    int allowedVelocitySteps = 0; // last ditch anims are always allowed > 0 velocity steps, as long as strict is false
                    if (command.useDesiredLookAt) _KeepBestBodyDirectionAnims(dataSet, command, strict, allowedBaseAngle); // needed for idle outgoing velo, probably
                    _KeepBestDirectionAnims(dataSet, command, strict, allowedBaseAngle, allowedVelocitySteps);
                }
                else if (command.desiredFunctionType == e_FunctionType_Trap)
                {
                    bool strict = true;
                    if (CastPlayer().AllowLastDitch(false) || _HighOrBouncyBall()) strict = false;
                    float allowedBaseAngle = 0.3f * pi;
                    int allowedVelocitySteps = 2;
                    int bestBallControlQuadrantID = -1;
                    _KeepBestDirectionAnims(dataSet, command, strict, allowedBaseAngle, allowedVelocitySteps, bestBallControlQuadrantID);
                    if (command.useDesiredLookAt) _KeepBestBodyDirectionAnims(dataSet, command, strict, allowedBaseAngle);

                    if (!_HighOrBouncyBall() && query.allowLastDitchAnims == false)
                    {
                        Vector3 desiredMovement = command.desiredDirection * command.desiredVelocityFloat;
                        Animation bestWeGot = anims.GetAnim(dataSet[0]);
                        Vector3 bestWeGotMovement = bestWeGot.GetOutgoingMovement().GetRotated2D(spatialState.angle);
                        float currentDesiredDot = command.desiredDirection.GetDotProduct(spatialState.directionVec);
                        bool allowAnim = true;

                        float angleDiff = Math.Abs(bestWeGot.GetOutgoingDirection().GetRotated2D(spatialState.angle).GetAngle2D(command.desiredDirection));
                        if (angleDiff > 0.375f * pi)
                        { // so we accept at least either 000 or 135 deg anims, which are two common anim types that are often available
                            allowAnim = false;
                        }

                        Vector3 desiredBestDiff = bestWeGotMovement - desiredMovement;
                        if ((desiredBestDiff.GetLength() > walkVelocity + 0.5f && currentDesiredDot > 0.0f) ||
                            (desiredBestDiff.GetLength() > sprintVelocity + 0.5f && currentDesiredDot <= 0.0f))
                        { // + margin
                            allowAnim = false;
                        }

                        if (!allowAnim)
                        {
                            return false;
                        }
                    }
                }
                else if (command.desiredFunctionType == e_FunctionType_Interfere)
                {
                    bool strict = false;
                    float allowedAngle = 0.3f * pi;
                    int allowedVelocitySteps = 1;
                    if (command.strictMovement == e_StrictMovement.e_StrictMovement_True) strict = true;
                    _KeepBestDirectionAnims(dataSet, command, strict, allowedAngle, allowedVelocitySteps);
                    if (command.useDesiredLookAt) _KeepBestBodyDirectionAnims(dataSet, command, strict, allowedAngle);
                }
            }

            SetNumericVariableSimilarityPredicate("priority", 0);
            sorter.Sort(dataSet, key_NumericVariable);

            int desiredIdleLevel = 0;
            if (!match.IsInPlay()) desiredIdleLevel = 2;
            if (match.IsInSetPiece()) desiredIdleLevel = 1;
            else if ((match.GetBall().Predict(200) - spatialState.position).GetLength() > 16.0f) desiredIdleLevel = 1;
            SetNumericVariableSimilarityPredicate("idlelevel", desiredIdleLevel);
            sorter.Sort(dataSet, key_NumericVariable);

            SetFootSimilarityPredicate(spatialState.foot);
            sorter.Sort(dataSet, key_FootSimilarity);

            if (command.desiredFunctionType != e_FunctionType_BallControl)
            {
                SetIncomingBodyDirectionSimilarityPredicate(spatialState.relBodyDirectionVec);
                sorter.Sort(dataSet, key_IncomingBodyDirectionSimilarity);
            }

            SetIncomingVelocitySimilarityPredicate(spatialState.enumVelocity);
            sorter.Sort(dataSet, key_IncomingVelocitySimilarity);

            if (command.useDesiredTripDirection)
            {
                Vector3 relDesiredTripDirection = command.desiredTripDirection.GetRotated2D(-spatialState.angle);
                SetTripDirectionSimilarityPredicate(relDesiredTripDirection);
                sorter.Sort(dataSet, key_TripDirectionSimilarity);
            }

            if (command.desiredFunctionType != e_FunctionType_Movement)
            {
                sorter.Sort(dataSet, key_BaseanimSimilarity);
            }

            if (command.desiredFunctionType == e_FunctionType_Deflect)
            {
                sorter.Sort(dataSet, key_CatchOrDeflect);
            }

            int selectedAnimID = -1;
            List<Vector3> positions_tmp = new List<Vector3>();
            int touchFrame_tmp = -1;
            float radiusOffset_tmp = 0.0f;
            Vector3 touchPos_tmp = new Vector3(0);
            Vector3 fullActionSmuggle_tmp = new Vector3(0);
            Vector3 actionSmuggle_tmp = new Vector3(0);
            float rotationSmuggle_tmp = 0;

            if (dataSet.Count == 0 && command.desiredFunctionType == e_FunctionType_Movement)
            {
                dataSet.Add(GetIdleMovementAnimID()); // do with idle anim (should not happen too often)
            }

            Vector3 desiredBodyDirectionRel = new Vector3(0, -1, 0);
            if (command.useDesiredLookAt) desiredBodyDirectionRel = (command.desiredLookAt - (spatialState.position + spatialState.movement * 0.1f)).GetNormalized(new Vector3(0, -1, 0)).GetRotated2D(-spatialState.angle); // todo: this is a hax, fix that (original)

            if (command.desiredFunctionType == e_FunctionType_Movement ||
                command.desiredFunctionType == e_FunctionType_Trip ||
                command.desiredFunctionType == e_FunctionType_Special)
            {
                selectedAnimID = dataSet[0];
                Animation nextAnim = anims.GetAnim(selectedAnimID);
                Vector3 desiredMovement = command.desiredDirection * command.desiredVelocityFloat;
                CalculatePhysicsVector(nextAnim, command.useDesiredMovement, desiredMovement, command.useDesiredLookAt, desiredBodyDirectionRel, positions_tmp, out rotationSmuggle_tmp);
            }
            else if (command.desiredFunctionType == e_FunctionType_BallControl)
            {
                if (NeedTouch(dataSet[0], command))
                {
                    float hasteFactor = GetHasteFactor(false);
                    selectedAnimID = GetBestCheatableAnimID(dataSet, command.useDesiredMovement, command.desiredDirection, command.desiredVelocityFloat, command.useDesiredLookAt, desiredBodyDirectionRel, positions_tmp, ref touchFrame_tmp, ref radiusOffset_tmp, ref touchPos_tmp, ref fullActionSmuggle_tmp, ref actionSmuggle_tmp, ref rotationSmuggle_tmp, hasteFactor, localInterruptAnim, preferPassAndShot);
                }
            }
            else if (command.desiredFunctionType == e_FunctionType_Trap ||
                     command.desiredFunctionType == e_FunctionType_Interfere ||
                     command.desiredFunctionType == e_FunctionType_Deflect)
            {
                float hasteFactor = GetHasteFactor(false);
                selectedAnimID = GetBestCheatableAnimID(dataSet, command.useDesiredMovement, command.desiredDirection, command.desiredVelocityFloat, command.useDesiredLookAt, desiredBodyDirectionRel, positions_tmp, ref touchFrame_tmp, ref radiusOffset_tmp, ref touchPos_tmp, ref fullActionSmuggle_tmp, ref actionSmuggle_tmp, ref rotationSmuggle_tmp, hasteFactor, localInterruptAnim, preferPassAndShot);
            }
            else if (command.desiredFunctionType == e_FunctionType_ShortPass ||
                     command.desiredFunctionType == e_FunctionType_LongPass ||
                     command.desiredFunctionType == e_FunctionType_HighPass ||
                     command.desiredFunctionType == e_FunctionType_Shot)
            {
                float hasteFactor = GetHasteFactor(false);
                selectedAnimID = GetBestCheatableAnimID(dataSet, command.useDesiredMovement, command.desiredDirection, command.desiredVelocityFloat, command.useDesiredLookAt, desiredBodyDirectionRel, positions_tmp, ref touchFrame_tmp, ref radiusOffset_tmp, ref touchPos_tmp, ref fullActionSmuggle_tmp, ref actionSmuggle_tmp, ref rotationSmuggle_tmp, hasteFactor, localInterruptAnim);
            }
            else if (command.desiredFunctionType == e_FunctionType_Sliding)
            {
                float hasteFactor = GetHasteFactor(false);
                selectedAnimID = GetBestCheatableAnimID(dataSet, command.useDesiredMovement, command.desiredDirection, command.desiredVelocityFloat, command.useDesiredLookAt, desiredBodyDirectionRel, positions_tmp, ref touchFrame_tmp, ref radiusOffset_tmp, ref touchPos_tmp, ref fullActionSmuggle_tmp, ref actionSmuggle_tmp, ref rotationSmuggle_tmp, hasteFactor, localInterruptAnim);
                if (selectedAnimID == -1)
                {
                    if (dataSet.Count > 0)
                    {
                        selectedAnimID = dataSet[0];
                        Animation nextAnim = anims.GetAnim(selectedAnimID);
                        Vector3 desiredMovement = command.desiredDirection * command.desiredVelocityFloat;
                        CalculatePhysicsVector(nextAnim, command.useDesiredMovement, desiredMovement, command.useDesiredLookAt, desiredBodyDirectionRel, positions_tmp, out rotationSmuggle_tmp);
                    }
                }
            }

            if (localInterruptAnim == e_InterruptAnim_ReQueue && selectedAnimID != -1 && currentAnim.positions.Count > 1 && positions_tmp.Count > 1 &&
                !(modernControl && profile.ReQueueSameQuadrant && SameQuadrantReQueueWorthIt(positions_tmp, command.desiredDirection)))
            {
                // don't requeue to same quadrant
                if (currentAnim.functionType == command.desiredFunctionType &&
                    ((FloatToEnumVelocity(currentAnim.anim.GetOutgoingVelocity()) != e_Velocity_Idle &&
                      currentAnim.anim.GetVariable("quadrant_id") == anims.GetAnim(selectedAnimID).GetVariable("quadrant_id"))
                      ||
                     ((FloatToEnumVelocity(currentAnim.anim.GetOutgoingVelocity()) == e_Velocity_Idle && FloatToEnumVelocity(anims.GetAnim(selectedAnimID).GetOutgoingVelocity()) == e_Velocity_Idle) &&
                      Math.Abs((ForceIntoPreferredDirectionAngle(currentAnim.anim.GetOutgoingAngle()) - ForceIntoPreferredDirectionAngle(anims.GetAnim(selectedAnimID).GetOutgoingAngle()))) < 0.06f * pi))
                   )
                {
                    selectedAnimID = -1;
                }
            }

            if (selectedAnimID != -1)
            {
                previousAnim.CopyFrom(currentAnim);

                currentAnim.anim = anims.GetAnim(selectedAnimID);
                currentAnim.id = selectedAnimID;
                currentAnim.functionType = command.desiredFunctionType;
                currentAnim.frameNum = 0;
                currentAnim.touchFrame = touchFrame_tmp;
                currentAnim.originatingInterrupt = localInterruptAnim;
                currentAnim.radiusOffset = radiusOffset_tmp;
                currentAnim.touchPos = touchPos_tmp;
                currentAnim.rotationSmuggle.begin = clamp(ModulateIntoRange(-pi, pi, spatialState.relBodyAngleNonquantized - currentAnim.anim.GetIncomingBodyAngle()) * bodyRotationSmoothingFactor,
                                                          -bodyRotationSmoothingMaxAngle * (currentAnim.functionType == e_FunctionType_Movement ? 1.0f : 0.5f),
                                                          bodyRotationSmoothingMaxAngle * (currentAnim.functionType == e_FunctionType_Movement ? 1.0f : 0.5f));
                currentAnim.rotationSmuggle.end = rotationSmuggle_tmp;
                currentAnim.rotationSmuggleOffset = 0;
                currentAnim.fullActionSmuggle = fullActionSmuggle_tmp;
                currentAnim.actionSmuggle = actionSmuggle_tmp;
                currentAnim.actionSmuggleOffset = new Vector3(0);
                currentAnim.actionSmuggleSustain = new Vector3(0);
                currentAnim.actionSmuggleSustainOffset = new Vector3(0);
                currentAnim.movementSmuggle = new Vector3(0); // needs to be reset here, else the previous calc is used in upcoming 'calculatemovementsmuggle'
                currentAnim.movementSmuggleOffset = new Vector3(0);
                currentAnim.incomingMovement = spatialState.movement;
                currentAnim.outgoingMovement = CalculateOutgoingMovement(positions_tmp);
                currentAnim.positions.Clear();
                currentAnim.positions.AddRange(positions_tmp);
                currentAnim.positionOffset = new Vector3(0);
                currentAnim.originatingCommand = command.Clone();

                currentAnim.movementSmuggle = CalculateMovementSmuggle(command.desiredDirection, command.desiredVelocityFloat);
                currentAnim.movementSmuggleOffset = new Vector3(0);

                return true;
            }

            return false;
        }

        protected bool NeedTouch(int animID, PlayerCommand command)
        {
            Animation anim = anims.GetAnim(animID);

            // (original bug, kept: the comparison sits inside the conversion, FloatToEnumVelocity(0 or 1) is always idle -> never true)
            if (FloatToEnumVelocity(anim.GetOutgoingVelocity() != (float)e_Velocity_Idle ? 1.0f : 0.0f) != e_Velocity_Idle) return true;
            if (command.desiredVelocityFloat > idleDribbleSwitch) return true;
            if (Math.Abs(match.GetBall().GetMovement().GetLength()) > 2.0f) return true;

            Vector3 animMovement = anim.GetOutgoingMovement().GetRotated2D(spatialState.angle) * 0.3f + spatialState.movement * 0.7f;
            float animVelo = animMovement.GetLength();
            animMovement.Normalize(spatialState.directionVec);
            animMovement *= spatialState.movement.GetLength() * 0.8f + animVelo * 0.2f;
            Vector3 ballMovement = (currentMentalImage.GetBallPrediction(250).Get2D() - currentMentalImage.GetBallPrediction(240).Get2D()) * 100;

            if (Math.Abs(anim.GetOutgoingAngle()) > 0.125f * pi) return true;

            float distanceDeviation = (animMovement - ballMovement).GetLength();
            if (distanceDeviation >= 2.0) return true;

            float velocityDeviation = animMovement.GetLength() - ballMovement.GetLength(); // negative == ball is faster
            if (velocityDeviation < -1.4 || velocityDeviation >= 0.7) return true;

            if (FloatToEnumVelocity(anim.GetOutgoingVelocity()) != e_Velocity_Idle)
            {
                float angleDeviation = animMovement.GetNormalized(spatialState.directionVec).GetDotProduct(ballMovement.GetNormalized(spatialState.directionVec));
                if (angleDeviation < 0.975) return true;
            }

            return false;
        }

        /// <summary>1 if the animation's foot can reach the (actual) ball at the touch frame within the allowed 'cheat' radius, else 0.</summary>
        protected float GetBodyBallDistanceAdvantage(Animation anim, e_FunctionType functionType, Vector3 animTouchMovement, Vector3 touchMovement, Vector3 incomingMovement, Vector3 outgoingMovement,
                                                     float outgoingAngle, Vector3 bodyPos, Vector3 FFO, Vector3 animBallPos2D, Vector3 actualBallPos2D, Vector3 ballMovement2D,
                                                     float radiusFactor, float radiusCheatDistance, float decayPow, bool debug = false)
        {
            float touchVelocity = touchMovement.GetLength();
            float animTouchVelocity = animTouchMovement.GetLength();
            float highestTouchVelocity = (animTouchVelocity > touchVelocity) ? animTouchVelocity : touchVelocity;
            float incomingVelocity = incomingMovement.GetLength();
            float outgoingVelocity = outgoingMovement.GetLength();
            float averageInOutVelocity = (incomingMovement + outgoingMovement).GetLength() * 0.5f;
            float highestInOutVelocity = (incomingVelocity > outgoingVelocity) ? incomingVelocity : outgoingVelocity;
            float highestVelocity = (highestTouchVelocity > highestInOutVelocity) ? highestTouchVelocity : highestInOutVelocity;
            float velocityChange = outgoingVelocity - incomingVelocity;
            float velocityChange_mps = velocityChange / (anim.GetFrameCount() * 0.01f);

            float bodyAnimBallBonus = 1.0f - curve(NormalizedClamp(((bodyPos + FFO.GetNormalized(0) * 0.1f) - animBallPos2D).GetLength(), 0.0f, 0.7f), 0.7f); // less FFO feels better
            float bodyActualBallBonus = 1.0f - curve(NormalizedClamp(((bodyPos + FFO.GetNormalized(0) * 0.1f) - actualBallPos2D).GetLength(), 0.0f, 0.7f), 0.4f);
            float velocityBonus = 1.0f - NormalizedClamp(averageInOutVelocity, idleVelocity, sprintVelocity);
            float velocityChangeBonus = 1.0f - NormalizedClamp(velocityChange_mps / 20.0f, -1.0f, 1.0f);

            float radius = radiusFactor;
            radius *= 1.0f +
                      1.0f * bodyAnimBallBonus +
                      0.6f * bodyActualBallBonus +
                      0.8f * bodyAnimBallBonus * bodyActualBallBonus +
                      0.0f * velocityChangeBonus +
                      1.0f * velocityBonus;

            float effectiveRadiusCheatDistance = radiusCheatDistance;

            Vector3 outgoingDirection;
            if (FloatToEnumVelocity(outgoingMovement.GetLength()) == e_Velocity_Idle)
            {
                outgoingDirection = new Vector3(0, -1, 0).GetRotated2D(outgoingAngle);
            }
            else
            {
                outgoingDirection = outgoingMovement.GetNormalized();
            }

            // the allowed area lies 'behind' the animation's ball position (seen from the direction of movement)
            Vector3 behindVectorUnscaled = -(incomingMovement * 0.1f + touchMovement * 0.2f + outgoingMovement * 0.7f);
            Vector3 behindVector = behindVectorUnscaled.GetNormalized(0) * MathF.Pow(NormalizedClamp(behindVectorUnscaled.GetLength(), 0, sprintVelocity), 0.5f);
            float dot = new Vector3(0, -1, 0).GetDotProduct(outgoingDirection);
            dot = 0.5f + clamp(dot * 0.5f + 0.5f, 0.0f, 1.0f) * 0.5f;
            behindVector *= dot;

            Vector3 animToActualBall = actualBallPos2D - animBallPos2D;

            bool deformArea = true;
            if (deformArea)
            {
                Vector3 straightAngleVectorUnscaled = incomingMovement;
                Vector3 straightAngleVector = straightAngleVectorUnscaled.GetNormalized(outgoingDirection);
                float toStraightAngle = new Vector3(0, -1, 0).GetAngle2D(straightAngleVector);
                animToActualBall.Rotate2D(toStraightAngle);
                float lateralRadiusFactor = 0.6f - 0.3f * MathF.Pow(NormalizedClamp(straightAngleVectorUnscaled.GetLength(), idleVelocity, sprintVelocity), 0.7f);
                animToActualBall.x /= lateralRadiusFactor; // x is now the lateral component
                radius *= MathF.Pow(1.0f / lateralRadiusFactor, 0.5f); // same surface area (original)
                animToActualBall.Rotate2D(-toStraightAngle);
            }

            Vector3 adaptedActualBallPos2D = animBallPos2D + animToActualBall;

            float radiusCheatBehindBias = 0.6f; // how much the radiuscheat heeds behindvec
            Vector3 behindCenter = animBallPos2D + behindVector * (radius + (effectiveRadiusCheatDistance * radiusCheatBehindBias)) * cheatFactor;

            float result = 1.0f;
            float allowedRadius = (radius + effectiveRadiusCheatDistance) * cheatFactor + cheatDistanceBonus;
            if (adaptedActualBallPos2D.GetDistance(behindCenter) > allowedRadius) { result = 0.0f; stat_GetBodyBallDistanceAdvantage_RadiusDeny++; }

            return result;
        }

        /// <summary>
        /// Tries every candidate animation (in sorted order) and every touch frame of it (the default touch first, then
        /// alternately later/earlier ones) and returns the first that can reach the ball. Also returns the positions,
        /// touch frame/position and the action smuggle (how far the body has to be shifted to meet the ball).
        /// Out-values are C++ references: they are only written when an animation is found (rotationSmuggle_ret always).
        /// </summary>
        protected int GetBestCheatableAnimID(List<int> sortedDataSet, bool useDesiredMovement, Vector3 desiredDirection, float desiredVelocityFloat, bool useDesiredBodyDirection, Vector3 desiredBodyDirectionRel,
                                             List<Vector3> positions_ret, ref int animTouchFrame_ret, ref float radiusOffset_ret, ref Vector3 touchPos_ret, ref Vector3 fullActionSmuggle_ret, ref Vector3 actionSmuggle_ret,
                                             ref float rotationSmuggle_ret, float hasteFactor, e_InterruptAnim localInterruptAnim, bool preferPassAndShot = false)
        {
            if (match.GetBallRetainer() != null && match.GetBallRetainer() != player) return -1;

            Vector3 incomingMovement = spatialState.movement.GetRotated2D(-spatialState.angle);

            int bestAnimID = -1;
            Vector3 bestActionSmuggleVec2D = new Vector3(0);
            Vector3 bestTouchMovementAbs = new Vector3(0);

            int iter = 0;

            Vector3 desiredMovement = desiredDirection * desiredVelocityFloat;

            float playerHeight = player.GetPlayerHeight();

            e_FunctionType functionType = StringToFunctionType(anims.GetAnim(sortedDataSet[iter]).GetAnimType());

            float rotationSmuggle_ret_tmp = 0;
            float predictedAngle = 0;
            Vector3 adaptedOutgoingMovement = new Vector3(0);

            bool found = false;
            while (iter < sortedDataSet.Count && found == false)
            {
                Animation anim = anims.GetAnim(sortedDataSet[iter]);

                bool isBase = (anim.GetVariable("baseanim") == "true");

                List<Vector3> origPositionCache = match.GetAnimPositionCache(anim);
                CalculatePhysicsVector(anim, useDesiredMovement, desiredMovement, useDesiredBodyDirection, desiredBodyDirectionRel, positions_ret, out rotationSmuggle_ret_tmp);

                predictedAngle = anim.GetOutgoingAngle() + rotationSmuggle_ret_tmp;
                predictedAngle = ModulateIntoRange(-pi, pi, predictedAngle);

                int touchNum = 0;
                Vector3 animBallPos;
                int animTouchFrame;
                Vector3 bodyPos;

                Vector3 outgoingMovement = CalculateOutgoingMovement(positions_ret).GetRotated2D(-spatialState.angle);
                adaptedOutgoingMovement = outgoingMovement; // may be changed into touchMovement later on, when an anim is found (original)

                int frameCount = anim.GetEffectiveFrameCount();

                FootballAnimationExtension footballExtension = (FootballAnimationExtension)anim.GetExtension("football");
                int totalTouches = footballExtension.GetTouchCount();
                if (touchIDsBuffer.Length < totalTouches) touchIDsBuffer = new int[totalTouches * 2];
                int[] touchIDs = touchIDsBuffer;
                int count = 0;

                int defaultTouchFrame = StringUtils.atoi(anim.GetVariable("touchframe"));

                // the middle touch (the original touch frame) first, then earlier ones, then later ones
                for (int i = totalTouches / 2; i > -1; i--)
                {
                    touchIDs[count] = i;
                    count++;
                }
                for (int i = totalTouches / 2 + 1; i < totalTouches; i++)
                {
                    touchIDs[count] = i;
                    count++;
                }

                while (touchNum < totalTouches && found == false)
                {
                    footballExtension.GetTouch(touchIDs[touchNum], out animBallPos, out animTouchFrame);

                    // don't touch the ball outside the pitch
                    if (match.GetBallRetainer() != player)
                    {
                        Vector3 absBallPos = match.GetBall().Predict(animTouchFrame * 10);
                        if (Math.Abs(absBallPos.x) > pitchHalfW + lineHalfW + 0.11f ||
                            Math.Abs(absBallPos.y) > pitchHalfH + lineHalfW + 0.11f)
                        {
                            touchNum++;
                            continue;
                        }
                    }

                    Vector3 touchMovement = CalculateMovementAtFrame(positions_ret, (uint)animTouchFrame).GetRotated2D(-spatialState.angle);
                    Vector3 animTouchMovement = CalculateMovementAtFrame(origPositionCache, (uint)animTouchFrame); // already anim space

                    Vector3 ballPos, ballMovement;
                    ballPos = currentMentalImage.GetBallPrediction((uint)(animTouchFrame * 10));
                    ballMovement = (currentMentalImage.GetBallPrediction((uint)(animTouchFrame * 10 + 10)) - currentMentalImage.GetBallPrediction((uint)(animTouchFrame * 10))) * 100.0f;

                    // to anim space
                    ballPos = (ballPos - spatialState.position).GetRotated2D(-spatialState.angle);
                    ballMovement = ballMovement.GetRotated2D(-spatialState.angle);

                    bodyPos = positions_ret[animTouchFrame].GetRotated2D(-spatialState.angle);
                    bodyPos.z = 0;

                    anim.GetKeyFrame("player", animTouchFrame, out Quaternion animBodyRot, out Vector3 animBodyPos);
                    animBodyRot.GetAngles(out float x, out float y, out float z);

                    float animBallHeight = animBallPos.z;
                    if (allowPreTouchRotationSmuggle)
                    {
                        animBallPos = (animBallPos - animBodyPos).GetRotated2D(rotationSmuggle_ret_tmp * ((float)animTouchFrame / (float)frameCount)) + positions_ret[animTouchFrame].GetRotated2D(-spatialState.angle);
                    }
                    else
                    {
                        animBallPos = (animBallPos - animBodyPos) + positions_ret[animTouchFrame].GetRotated2D(-spatialState.angle);
                    }
                    animBallPos.z = animBallHeight * (playerHeight / defaultPlayerHeight);

                    // a fast ball may pass the touch position between two frames: use the closest point of its path
                    if (useContinuousBallCheck)
                    {
                        Line ballLine = new Line(ballPos - ballMovement * 0.006f, ballPos + ballMovement * 0.003f);
                        float u = clamp(ballLine.GetClosestToPoint(animBallPos), 0.0f, 1.0f);
                        ballPos = ballLine.GetVertex(0) + (ballLine.GetVertex(1) - ballLine.GetVertex(0)) * u;
                    }

                    Vector3 actionSmuggleVec3D = ballPos - animBallPos;
                    Vector3 actionSmuggleVec2D = actionSmuggleVec3D.Get2D();

                    float ballDistanceZ = Math.Abs(actionSmuggleVec3D.z);
                    ballDistanceZ *= 1.0f - clamp((float)((animBallPos.z - 0.11) * 0.3f), 0.0f, 0.2f); // higher balls == cheat more Z
                    ballDistanceZ *= 1.0f - clamp((float)((ballPos.z - 0.11) * 0.4f), 0.0f, 0.3f);
                    if (ballPos.z > 1.8f && ballPos.z > animBallPos.z + 0.12f) ballDistanceZ *= 2.0f;
                    if (ballPos.z > 2.6f && ballPos.z > animBallPos.z + 0.08f) ballDistanceZ *= 20.0f;
                    if (functionType == e_FunctionType_Deflect) ballDistanceZ *= 0.8f;
                    if (match.GetBallRetainer() == player) ballDistanceZ = 0.0f;
                    if (ballPos.z < 0.5f && isBase) ballDistanceZ = Math.Max(ballDistanceZ - 0.15f, 0.0f); // low balls should be doable with ground level anims

                    if (ballDistanceZ < 0.22f)
                    {
                        float touchFrameAwkwardness = NormalizedClamp(Math.Abs(defaultTouchFrame - animTouchFrame), 0.0f, 4.0f);
                        touchFrameAwkwardness = MathF.Pow(touchFrameAwkwardness, 2.0f) * 0.5f;

                        float touchFrameFactor = animTouchFrame / 24.0f; // makes it 0.5 around the 'average touchframe'
                        touchFrameFactor = MathF.Pow(touchFrameFactor, 0.7f); // advantage for anims that touch the ball earlier
                        if (touchFrameFactor > 1.0f) touchFrameFactor = 1.0f + ((touchFrameFactor - 1.0f) * 0.5f);

                        float decayPow = 1.0f;
                        float radiusCheatOffset = 0.0f;
                        float radiusFactor = 0.3f * (1.0f - touchFrameAwkwardness);

                        if (functionType == e_FunctionType_Deflect) { radiusFactor *= 1.8f; radiusCheatOffset += 0.4f; }
                        if (functionType == e_FunctionType_Sliding) { radiusFactor *= 0.2f; radiusCheatOffset = 0.0f; } // prefer sliding without ball touch
                        if (functionType == e_FunctionType_Interfere) { radiusFactor *= 1.4f; radiusCheatOffset += 0.2f; }
                        if (functionType == e_FunctionType_ShortPass) { radiusFactor *= 1.3f; radiusCheatOffset += 0.15f; }
                        if (functionType == e_FunctionType_LongPass) { radiusFactor *= 1.3f; radiusCheatOffset += 0.15f; }
                        if (functionType == e_FunctionType_HighPass) { radiusFactor *= 1.3f; radiusCheatOffset += 0.15f; }
                        if (functionType == e_FunctionType_Shot) { radiusFactor *= 1.3f; radiusCheatOffset += 0.15f; }
                        if ((functionType == e_FunctionType_Trap || functionType == e_FunctionType_BallControl) && preferPassAndShot == true)
                        {
                            radiusFactor *= 0.3f;
                        }
                        radiusCheatOffset *= (1.0f - touchFrameAwkwardness);

                        float touchVelo = touchMovement.GetLength();
                        Vector3 FFO = GetFrontOfFootOffsetRel(touchVelo, z, ballPos.z);
                        if (FloatToEnumVelocity(touchVelo) == e_Velocity_Idle)
                        {
                        }
                        else
                        {
                            FFO.Rotate2D(FixAngle(touchMovement.GetNormalized(new Vector3(0, -1, 0)).GetAngle2D()));
                        }

                        // just touched the ball? less cheating
                        float lastTouchBias = curve(player.GetLastTouchBias(600, AddMs(match.GetActualTime_ms(), animTouchFrame * 10)), 1.0f);
                        if (lastTouchBias > 0.0f)
                        {
                            float factor = 1.0f - lastTouchBias * 0.97f * (1.0f - player.GetStat("technical_ballcontrol") * 0.1f);
                            radiusFactor *= factor;
                            radiusCheatOffset *= factor;
                        }

                        bool debug = false;
                        float touchFramedRadiusFactor = radiusFactor * touchFrameFactor;
                        float bodyBallDistanceAdvantage = GetBodyBallDistanceAdvantage(anim, functionType, animTouchMovement, touchMovement, incomingMovement, adaptedOutgoingMovement, predictedAngle, bodyPos, FFO,
                                                                                       animBallPos.Get2D(), ballPos.Get2D(), ballMovement.Get2D(), touchFramedRadiusFactor, radiusCheatOffset, 1.0f, debug);

                        if (bodyBallDistanceAdvantage >= 1.0f || match.GetBallRetainer() == player)
                        {
                            found = true;
                            bestAnimID = sortedDataSet[iter];
                            bestActionSmuggleVec2D = actionSmuggleVec2D;
                            bestTouchMovementAbs = touchMovement.GetRotated2D(spatialState.angle);
                            animTouchFrame_ret = animTouchFrame;
                            radiusOffset_ret = 1000.0f; // (original: 'todo? is this still in use?')
                        }
                    }

                    touchNum++;
                }

                iter++;
            }

            if (found)
            {
                touchPos_ret = currentMentalImage.GetBallPrediction((uint)(animTouchFrame_ret * 10));
                fullActionSmuggle_ret = bestActionSmuggleVec2D.GetRotated2D(spatialState.angle);
                actionSmuggle_ret = fullActionSmuggle_ret;

                if (forceFullActionSmuggleDiscard)
                {
                    actionSmuggle_ret = new Vector3(0);
                }
                else if (enableActionSmuggleDiscard)
                {
                    // don't 'display' the whole smuggle: the remainder becomes 'ball not quite at the foot'
                    float smuggleDistance = actionSmuggle_ret.GetLength();

                    float adaptedCheatDiscardDistanceMultiplier = cheatDiscardDistanceMultiplier;
                    if (functionType != e_FunctionType_BallControl) adaptedCheatDiscardDistanceMultiplier *= 0.8f;
                    if (touchPos_ret.z > 0.5f) adaptedCheatDiscardDistanceMultiplier *= 0.7f;
                    if (touchPos_ret.z > 1.0f) adaptedCheatDiscardDistanceMultiplier *= 0.7f;

                    float cheatDiscardDistanceBonus = 0.0f;
                    if (functionType == e_FunctionType_Interfere) cheatDiscardDistanceBonus += 0.1f; // don't break flow

                    smuggleDistance = clamp(smuggleDistance - (cheatDiscardDistance + cheatDiscardDistanceBonus), 0.0f, 100.0f);
                    smuggleDistance *= 1.0f - adaptedCheatDiscardDistanceMultiplier;
                    smuggleDistance = Math.Min(smuggleDistance, actionSmuggle_ret.GetLength() - maxSmuggleDiscardDistance);

                    if (match.GetBallRetainer() == player) smuggleDistance = 0.0f;

                    actionSmuggle_ret = actionSmuggle_ret.GetNormalized(0) * smuggleDistance;

                    if (discardForwardSmuggle || discardSidewaysSmuggle)
                    {
                        float toStraightAngle = spatialState.angle + predictedAngle;
                        actionSmuggle_ret.Rotate2D(-toStraightAngle);
                        if (discardForwardSmuggle)
                        {
                            float shortenForwardDistance = 0.02f;
                            float allowForwardDistance = 0.25f * (1.0f - MathF.Pow(NormalizedClamp(adaptedOutgoingMovement.GetLength(), idleVelocity, sprintVelocity - 2.0f), 0.6f)) * (animTouchFrame_ret * 0.1f);
                            if (functionType != e_FunctionType_BallControl && functionType != e_FunctionType_Trap) allowForwardDistance += 0.1f; // allow pass/shot/intefere anims and such to smuggle forwards more
                            if (actionSmuggle_ret.y < 0.0f) actionSmuggle_ret.y = clamp(actionSmuggle_ret.y + shortenForwardDistance, -allowForwardDistance, 0.0f);
                        }
                        if (discardSidewaysSmuggle)
                        {
                            actionSmuggle_ret.x *= 0.7f;
                        }
                        actionSmuggle_ret.Rotate2D(toStraightAngle);
                    }

                    actionSmuggle_ret *= 0.7f + 0.3f * NormalizedClamp(CastPlayer().GetClosestOpponentDistance(), 0.6f, 1.2f);
                }
            }

            rotationSmuggle_ret = rotationSmuggle_ret_tmp;

            return bestAnimID;
        }

        /// <summary>Shifts the body during a movement anim so the dribbler ends up behind the ball (max 1.6 m/s).</summary>
        protected Vector3 CalculateMovementSmuggle(Vector3 desiredDirection, float desiredVelocityFloat)
        {
            if (!enableMovementSmuggle) return new Vector3(0);

            if (team.GetDesignatedTeamPossessionPlayer() != player || match.GetDesignatedPossessionPlayer() != player ||
                currentAnim.touchFrame != -1 || (currentAnim.functionType == e_FunctionType_Trip && currentAnim.anim.GetVariable("triptype") != "1") || currentAnim.anim.GetVariable("incoming_special_state") != "" || currentAnim.anim.GetVariable("outgoing_special_state") != "" ||
                !match.IsInPlay() || match.IsInSetPiece() || match.GetBallRetainer() != null) return new Vector3(0);

            Vector3 toDesired;

            uint timeToBall_ms = (uint)CastPlayer().GetTimeNeededToGetToBall_ms();
            if (CastPlayer().GetDesiredTimeToBall_ms() > (int)timeToBall_ms)
            {
                timeToBall_ms = (uint)CastPlayer().GetDesiredTimeToBall_ms();
            }
            uint animTime_ms = (uint)(currentAnim.anim.GetFrameCount() * 10);
            uint futureTime_ms = Math.Max(animTime_ms + defaultTouchOffset_ms, timeToBall_ms);

            Vector3 predictedOutgoingMovement = CalculateOutgoingMovement(currentAnim.positions);
            CalculatePredictedSituation(out Vector3 predictedPos, out float predictedAngle);

            Vector3 ballPos = currentMentalImage.GetBallPrediction(futureTime_ms);
            float ballHeight = ballPos.z;
            Vector3 ffo = GetFrontOfFootOffsetRel(predictedOutgoingMovement.GetLength(), currentAnim.anim.GetOutgoingBodyAngle(), ballHeight).GetRotated2D(predictedAngle);
            Vector3 desiredBallPos = predictedPos + ffo;

            if (!CastPlayer().HasPossession())
            {
                Line ballMovementLine = new Line();
                ballMovementLine.SetVertex(0, currentMentalImage.GetBallPrediction(0).Get2D());
                ballMovementLine.SetVertex(1, currentMentalImage.GetBallPrediction(futureTime_ms).Get2D());
                if (ballMovementLine.GetLength() < 0.5f) return new Vector3(0); // ball is slow or very close
                float u = ballMovementLine.GetClosestToPoint(desiredBallPos);
                Vector3 closestBallPos = ballMovementLine.GetVertex(0) + (ballMovementLine.GetVertex(1) - ballMovementLine.GetVertex(0)) * u;
                toDesired = closestBallPos - desiredBallPos;
            }
            else
            { // if HasPossession
                toDesired = ballPos.Get2D() - desiredBallPos;
            }

            uint maxEffectTimeTreshold_ms = 250 + defaultTouchOffset_ms; // if the ball is this much longer 'farther away' than feasible, rather postpone effect until next anim (else we may overrun)
            if (FloatToEnumVelocity(currentAnim.anim.GetOutgoingVelocity()) == e_Velocity_Idle) maxEffectTimeTreshold_ms = 2000; // no danger of overrunning
            float maxEffectVelocity = dribbleWalkSwitch;
            float maxSmuggleMPS = 1.6f;

            if (unchecked(futureTime_ms - (animTime_ms + defaultTouchOffset_ms)) > maxEffectTimeTreshold_ms) return new Vector3(0);

            Vector3 toDesiredMovement = toDesired / (animTime_ms * 0.001f);
            Vector3 resultingMovement = predictedOutgoingMovement + toDesiredMovement;
            float predictedVelocity = predictedOutgoingMovement.GetLength();
            float resultingVelocity = resultingMovement.GetLength();
            if (resultingVelocity > predictedVelocity && resultingVelocity > maxEffectVelocity) return new Vector3(0);

            toDesired.NormalizeMax(maxSmuggleMPS * (currentAnim.anim.GetEffectiveFrameCount() * 0.01f));
            float removeDistance = 0.06f; // remove part of the smuggle (allow staying this far away from ideal spot)
            toDesired = toDesired.GetNormalized(0) * Math.Max(0.0f, toDesired.GetLength() - removeDistance);

            return toDesired;
        }

        /// <summary>Limits / randomizes a desired pass touch by the anim, stats and situation (difficulty).</summary>
        protected Vector3 GetBestPossibleTouch(Vector3 desiredTouch, e_FunctionType functionType)
        {
            float maxPowerShortPass = 30.0f;
            float maxPowerHighPass = 42.0f;
            float maxPowerBase = maxPowerShortPass;
            if (functionType == e_FunctionType_HighPass) maxPowerBase = maxPowerHighPass;

            Vector3 resultTouch = desiredTouch;

            float maxPowerFactor = (float)StringUtils.atof(currentAnim.anim.GetVariable("touch_maxpowerfactor"));
            if (maxPowerFactor == 0.0f) maxPowerFactor = 1.0f;
            maxPowerFactor = maxPowerFactor * 0.7f + 0.3f;
            float maxPower = maxPowerBase * maxPowerFactor * (1.0f - clamp(decayingPositionOffset.GetLength() * 2.5f, 0.0f, 0.25f));
            maxPower += match.GetBall().GetMovement().GetLength() * 0.5f; // can use some of current ballmomentum
            if (resultTouch.GetLength() > maxPower)
            {
                float missingPower = resultTouch.GetLength() - maxPower;
                resultTouch = resultTouch.GetNormalized(0) * maxPower;
                resultTouch.z += clamp(missingPower, 0.0f, 10.0f) * 0.25f;
            }

            float difficultyFactor = (float)StringUtils.atof(currentAnim.anim.GetVariable("touch_difficultyfactor"));

            if (functionType == e_FunctionType_ShortPass ||
                functionType == e_FunctionType_LongPass) difficultyFactor *= (1.0f - CastPlayer().GetStat("technical_shortpass") * 0.5f);
            if (functionType == e_FunctionType_HighPass) difficultyFactor *= (1.0f - CastPlayer().GetStat("technical_highpass") * 0.5f);

            GetDifficultyFactors(match, CastPlayer(), decayingPositionOffset, out float distanceFactor, out float heightFactor, out float ballMovementFactor);

            float randomRotation = 0.0f;
            randomRotation = distanceFactor * 0.15f + heightFactor * 0.15f + ballMovementFactor * 0.3f + difficultyFactor * 0.5f;

            Vector3 animBallDirection = StringUtils.GetVectorFromString(currentAnim.anim.GetVariable("balldirection")).GetRotated2D(startAngle + currentAnim.rotationSmuggleOffset);
            if (animBallDirection.GetLength() > 0.01f)
            {
                // difficult touch: the ball goes where the animation kicks it
                float bias = clamp(randomRotation * 1.5f, 0.0f, 1.0f);
                Vector3 nativeTouch = animBallDirection.GetNormalized(resultTouch).Get2D() * resultTouch.GetLength() + resultTouch * new Vector3(0, 0, 1);
                resultTouch = resultTouch * (1.0f - bias) + nativeTouch * bias;
            }
            else
            {
                float rotation = random(-0.5f * pi, 0.5f * pi) * Math.Min(randomRotation, 0.5f);
                resultTouch.Rotate2D(rotation);
            }

            resultTouch *= 1.0f - distanceFactor * 0.3f;
            resultTouch.z += distanceFactor * 1.5f; // try to correct (add power) by playing higher ball (== less ground friction)

            resultTouch.z += match.GetBall().GetMovement().z * heightFactor * 0.5f +
                             heightFactor * 1.0f;

            resultTouch = resultTouch * (1.0f - ballMovementFactor) +
                          match.GetBall().GetMovement() * ballMovementFactor;

            resultTouch.z += difficultyFactor * 5.0f * random(0.2f, 1.0f);

            return resultTouch;
        }
    }
}
