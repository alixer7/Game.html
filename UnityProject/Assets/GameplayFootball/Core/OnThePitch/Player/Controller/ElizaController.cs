// Port of src/onthepitch/player/controller/elizacontroller.{hpp,cpp}: the AI player controller. Decides between set
// piece actions, positioning strategies (defense/midfield/offense/goalie), on-the-ball decisions (pass/shot/dribble),
// pressing and celebrating.
// Original: written by bastiaan konings schuiling 2008 - 2015, public domain.

using System;
using System.Collections.Generic;
using GameplayFootball.Blunted;
using static GameplayFootball.Blunted.BluntMath;
using static GameplayFootball.Blunted.FastApprox;
using static GameplayFootball.GameDefines;
using static GameplayFootball.AnimUtils;
using static GameplayFootball.AIfunctions;
using static GameplayFootball.HumanoidUtils;
using static GameplayFootball.e_FunctionType;
using static GameplayFootball.e_Velocity;
using static GameplayFootball.e_PlayerRole;
using Vector3 = GameplayFootball.Blunted.Vector3;

namespace GameplayFootball
{
    /// <summary>for optimization: first calculate everything but passrating, since that one is slow to calculate (original comment)</summary>
    public struct PreRating
    {
        public int candidateID;
        public float offenseRating; // how close to goal are we?
        public float distanceRating; // how far away from possession player are we?
        public float movementRating; // prefer continuing in our currect direction
        public float formationRating; // prefer movement to our formation position
        public float offsideRating; // 0 == offside, 1 == not offside
        public float totalRating;
    }

    public class ElizaController : PlayerController
    {
        protected Strategy defenseStrategy;
        protected Strategy midfieldStrategy;
        protected Strategy offenseStrategy;
        protected Strategy goalieStrategy;

        protected Vector3 lastDesiredDirection;
        protected float lastDesiredVelocity;

        public ElizaController(Match match) : base(match)
        {
            lastDesiredDirection = new Vector3(0);
            lastDesiredVelocity = 0;
        }

        public override void RequestCommand(PlayerCommandQueue commandQueue)
        {
            lastSwitchTimeDuration_ms = 0;
            lastSwitchTime_ms = 0;

            CastPlayer().SetDesiredTimeToBall_ms(0);

            _CalculateSituation();
            _Preprocess(); // calculate some variables

            Vector3 rawInputDirection = player.GetDirectionVec();
            float rawInputVelocityFloat = idleVelocity;

            Vector3 manualMovementDirection = player.GetDirectionVec();
            float manualMovementVelocityFloat = idleVelocity;
            bool manualMovement = false;
            bool extraHaste = false;

            if (!match.IsInPlay() && match.IsGoalScored())
            {
                _AddCelebration(commandQueue);
                return;
            }
            else if (!match.IsInPlay() && match.GetReferee().GetBuffer().active == true &&
                     (match.GetReferee().GetCurrentFoulType() == 2 || match.GetReferee().GetCurrentFoulType() == 3) &&
                     match.GetReferee().GetBuffer().stopTime < unchecked(match.GetActualTime_ms() - 1000) &&
                     match.GetReferee().GetBuffer().prepareTime > match.GetActualTime_ms())
            {
                // look at the referee showing the card
                PlayerCommand command = new PlayerCommand();
                command.desiredFunctionType = e_FunctionType_Movement;
                command.useDesiredMovement = true;
                command.useDesiredLookAt = true;
                command.desiredDirection = CastPlayer().GetDirectionVec();
                command.desiredVelocityFloat = idleVelocity;
                command.desiredLookAt = match.GetOfficials().GetReferee().GetPosition();
                commandQueue.Add(command);
                return;
            }
            else if (!match.IsInPlay())
            { // this whole if/then/else structure is ugly and unclear (original comment)
                PlayerCommand command = new PlayerCommand();
                command.desiredFunctionType = e_FunctionType_Movement;
                command.useDesiredMovement = true;
                if (match.GetBallRetainer() == player)
                {
                    command.desiredDirection = (new Vector3(0) - player.GetPosition()).GetNormalized(player.GetDirectionVec());
                }
                else
                {
                    command.desiredDirection = player.GetDirectionVec();
                }
                command.desiredVelocityFloat = idleVelocity;
                if (!match.IsInSetPiece())
                {
                    command.desiredDirection = (player.GetDirectionVec() * 0.6f + (new Vector3(0) - player.GetPosition()).GetNormalized(player.GetDirectionVec()) * 0.4f).GetNormalized(player.GetDirectionVec());
                    command.desiredVelocityFloat = ClampVelocity(player.GetFloatVelocity() * 0.95f - random(0.0f, 3.2f));
                }
                command.useDesiredLookAt = true;
                command.desiredLookAt = player.GetPosition() + (match.GetBall().Predict(0).Get2D() - player.GetPosition()).GetNormalized(command.desiredDirection) * 10.0f;
                commandQueue.Add(command);
                return;
            }
            else if ((match.IsInSetPiece() && team.GetController().GetPieceTaker() == player) || match.GetBallRetainer() == player)
            {
                PlayerCommand actionCommand = new PlayerCommand();
                if (team.GetController().GetSetPieceType() == e_SetPiece.e_SetPiece_Penalty)
                {
                    actionCommand.desiredFunctionType = e_FunctionType_Shot;
                    actionCommand.useDesiredMovement = false;
                    actionCommand.useDesiredLookAt = false;
                    actionCommand.touchInfo.desiredDirection = (new Vector3(-team.GetSide() * pitchHalfW, random(-5, 5), 0) - CastPlayer().GetPosition()).GetNormalized(new Vector3(-team.GetSide(), 0, 0));
                    actionCommand.touchInfo.desiredPower = random(0.4f, 1.0f);
                    commandQueue.Add(actionCommand);
                }
                else
                {
                    actionCommand.desiredFunctionType = e_FunctionType_ShortPass;
                    actionCommand.useDesiredMovement = false;
                    actionCommand.useDesiredLookAt = false;
                    actionCommand.touchInfo.inputDirection = player.GetDirectionVec();
                    actionCommand.touchInfo.inputPower = 0.5f;
                    actionCommand.touchInfo.autoDirectionBias = 1.0f;
                    actionCommand.touchInfo.autoPowerBias = 1.0f;
                    actionCommand.touchInfo.forcedTargetPlayer = null;

                    Vector3 desiredTargetPosition = new Vector3(0);
                    bool doCommand = true;
                    if (team.GetController().GetSetPieceType() == e_SetPiece.e_SetPiece_GoalKick)
                    {
                        if (random(0.0f, 1.0f) > 0.4f && team.GetHumanGamerCount() == 0)
                        {
                            actionCommand.desiredFunctionType = e_FunctionType_HighPass;
                            desiredTargetPosition = new Vector3((pitchHalfW * -team.GetSide()) * 0.2f, random(-pitchHalfH, pitchHalfH), 0.0f);
                        }
                        else
                        {
                            actionCommand.desiredFunctionType = e_FunctionType_ShortPass;
                            desiredTargetPosition = new Vector3(player.GetPosition().x * 0.9f, random(-pitchHalfH, pitchHalfH), 0.0f);
                        }
                    }
                    else if (team.GetController().GetSetPieceType() == e_SetPiece.e_SetPiece_KickOff)
                    {
                        actionCommand.desiredFunctionType = e_FunctionType_ShortPass;
                        desiredTargetPosition = player.GetPosition() + player.GetDirectionVec() * 1.0f;
                    }
                    else if (team.GetController().GetSetPieceType() == e_SetPiece.e_SetPiece_FreeKick)
                    {
                        if (random(0.0f, 1.0f) > 0.5f)
                        {
                            actionCommand.desiredFunctionType = e_FunctionType_HighPass;
                            desiredTargetPosition = new Vector3(pitchHalfW * -team.GetSide(), random(-10.0f, 10.0f), 0.0f);
                        }
                        else
                        {
                            actionCommand.desiredFunctionType = e_FunctionType_ShortPass;
                            desiredTargetPosition = player.GetPosition() + new Vector3(-team.GetSide() * 10.0f, random(-10.0f, 10.0f), 0.0f);
                        }
                    }
                    else if (team.GetController().GetSetPieceType() == e_SetPiece.e_SetPiece_Corner)
                    {
                        if (random(0.0f, 1.0f) > 0.3f)
                        {
                            actionCommand.desiredFunctionType = e_FunctionType_HighPass;
                            // (two random() calls in one argument list: evaluated left to right, like clang)
                            desiredTargetPosition = new Vector3((pitchHalfW * -team.GetSide()) * (0.99f - random(0.0f, 0.12f)), random(-10.0f, 10.0f), 0.0f);
                        }
                        else
                        {
                            actionCommand.desiredFunctionType = e_FunctionType_ShortPass;
                            desiredTargetPosition = new Vector3((pitchHalfW * -team.GetSide()) * 0.8f, player.GetPosition().y * 0.8f, 0.0f);
                        }
                    }
                    else if (team.GetController().GetSetPieceType() == e_SetPiece.e_SetPiece_ThrowIn)
                    {
                        actionCommand.desiredFunctionType = e_FunctionType_ShortPass;
                        desiredTargetPosition = player.GetPosition(); // closest to player
                    }
                    else if (match.GetBallRetainer() == player)
                    { // keeper fetched ball, probably
                        actionCommand.desiredFunctionType = e_FunctionType_HighPass;
                        desiredTargetPosition = new Vector3(pitchHalfW * team.GetSide(), random(-pitchHalfH, pitchHalfH), 0.0f);
                        Player targetPlayer = AI_GetClosestPlayer(team, desiredTargetPosition, false, CastPlayer());
                        if (targetPlayer != null)
                        {
                            Player closestOpp = AI_GetClosestPlayer(match.GetTeam(Math.Abs(team.GetID() - 1)), targetPlayer.GetPosition(), false, null);
                            if (closestOpp != null)
                            {
                                if (((closestOpp.GetPosition() + closestOpp.GetMovement() * 0.1f) - targetPlayer.GetPosition()).GetLength() > 10.0f || CastPlayer().GetPossessionDuration_ms() > 4000)
                                {
                                    actionCommand.touchInfo.forcedTargetPlayer = targetPlayer;
                                }
                                else
                                {
                                    doCommand = false;
                                }
                            }
                        }
                    }

                    if (doCommand)
                    {
                        if (actionCommand.touchInfo.forcedTargetPlayer == null) actionCommand.touchInfo.forcedTargetPlayer = AI_GetClosestPlayer(team, desiredTargetPosition, false, CastPlayer());
                        AI_GetPass(CastPlayer(), actionCommand.desiredFunctionType, actionCommand.touchInfo.inputDirection, actionCommand.touchInfo.inputPower, actionCommand.touchInfo.autoDirectionBias, actionCommand.touchInfo.autoPowerBias,
                                   ref actionCommand.touchInfo.desiredDirection, ref actionCommand.touchInfo.desiredPower, ref actionCommand.touchInfo.targetPlayer, actionCommand.touchInfo.forcedTargetPlayer);
                        commandQueue.Add(actionCommand);
                    }
                }

                if (match.GetBallRetainer() != player)
                { // must be set piece taker, then
                    PlayerCommand command = new PlayerCommand();
                    command.desiredFunctionType = e_FunctionType_Movement;
                    command.useDesiredMovement = true;
                    command.useDesiredLookAt = true;
                    AI_GetBallControlMovement(_mentalImage, CastPlayer(), player.GetDirectionVec(), walkVelocity, ref command.desiredDirection, ref command.desiredVelocityFloat, ref command.desiredLookAt);
                    commandQueue.Add(command);
                    return;
                }
                else
                { // must be ball retainer
                    PlayerCommand command = new PlayerCommand();
                    command.desiredFunctionType = e_FunctionType_Movement;
                    command.useDesiredMovement = true;
                    command.desiredDirection = (actionCommand.touchInfo.desiredDirection.GetLength() > 0.0f) ? actionCommand.touchInfo.desiredDirection.Get2D().GetNormalized(player.GetDirectionVec()) : (new Vector3(0) - player.GetPosition()).GetNormalized(player.GetDirectionVec());
                    command.desiredVelocityFloat = idleVelocity;
                    command.useDesiredLookAt = true;
                    command.desiredLookAt = player.GetPosition() + command.desiredDirection * 10.0f;
                    commandQueue.Add(command);
                    return;
                }
            }
            else if (match.IsInPlay() && !match.IsInSetPiece() && match.GetBallRetainer() != player && match.GetDesignatedPossessionPlayer() != player && CastPlayer().GetFormationEntry().role != e_PlayerRole_GK)
            {
                e_PlayerRole role = CastPlayer().GetFormationEntry().role;
                if (role == e_PlayerRole_LB || role == e_PlayerRole_CB || role == e_PlayerRole_RB)
                {
                    defenseStrategy.RequestInput(_mentalImage, ref rawInputDirection, ref rawInputVelocityFloat);
                }
                else if (role == e_PlayerRole_DM || role == e_PlayerRole_LM || role == e_PlayerRole_CM || role == e_PlayerRole_RM || role == e_PlayerRole_AM)
                {
                    midfieldStrategy.RequestInput(_mentalImage, ref rawInputDirection, ref rawInputVelocityFloat);
                }
                else if (role == e_PlayerRole_CF)
                {
                    offenseStrategy.RequestInput(_mentalImage, ref rawInputDirection, ref rawInputVelocityFloat);
                }
            }
            else if (match.IsInPlay() && !match.IsInSetPiece() && match.GetDesignatedPossessionPlayer() == player && team.GetHumanGamerCount() == 0 && CastPlayer().GetFormationEntry().role != e_PlayerRole_GK)
            {
                if (CastPlayer().GetTimeNeededToGetToBall_ms() < 1000)
                {
                    GetOnTheBallCommands(commandQueue, ref rawInputDirection, ref rawInputVelocityFloat);
                }
                extraHaste = false; // todo: extra haste when touch anim is queued? (original)
            }
            else if (match.IsInPlay() && !match.IsInSetPiece() && CastPlayer().GetFormationEntry().role == e_PlayerRole_GK)
            {
                MentalImage keeperMentalImage = _mentalImage;
                ((GoalieDefaultStrategy)goalieStrategy).CalculateIfBallIsBoundForGoal(keeperMentalImage);
                bool boundForGoal = ((GoalieDefaultStrategy)goalieStrategy).IsBallBoundForGoal();
                if (boundForGoal) manualMovement = true;
                if (CastPlayer() != match.GetDesignatedPossessionPlayer()) manualMovement = true;
                goalieStrategy.RequestInput(keeperMentalImage, ref manualMovementDirection, ref manualMovementVelocityFloat);
                if (!hasUniquePossession || possessionAmount < 3.4f)
                {
                    bool onlyPickupAnims = false;
                    if (!boundForGoal && possessionAmount > 1.3f) onlyPickupAnims = true;
                    _KeeperDeflectCommand(commandQueue, onlyPickupAnims);
                }
                if (CastPlayer().GetTimeNeededToGetToBall_ms() < 1000 && match.GetDesignatedPossessionPlayer() == player)
                {
                    GetOnTheBallCommands(commandQueue, ref rawInputDirection, ref rawInputVelocityFloat);
                }
            }

            bool forceMagnet = false;
            if (match.IsInPlay() && !match.IsInSetPiece() &&
                ((team.GetController().GetEndApplyTeamPressure_ms() > match.GetActualTime_ms() && team.GetController().GetTeamPressurePlayer() == player)) &&
                !teamHasBestPossession && match.GetDesignatedPossessionPlayer() != player && CastPlayer().GetFormationEntry().role != e_PlayerRole_GK)
            {
                forceMagnet = true;
            }

            _SetInput(rawInputDirection, rawInputVelocityFloat);

            if (rawInputDirection.GetLength() != 0) lastDesiredDirection = rawInputDirection; else
                                                    lastDesiredDirection = player.GetDirectionVec();
            lastDesiredVelocity = rawInputVelocityFloat;

            if (match.IsInPlay() && !match.IsInSetPiece())
            {
                _BallControlCommand(commandQueue, false, false, false); // last param true == enable sticky run direction.
                _TrapCommand(commandQueue);
                bool byAnyMeans = false;
                _InterfereCommand(commandQueue, byAnyMeans);
                _SlidingCommand(commandQueue);
            }

            if (!manualMovement && match.IsInPlay() && !match.IsInSetPiece())
            {
                Player opp = match.GetTeam(Math.Abs(team.GetID() - 1)).GetDesignatedTeamPossessionPlayer();

                if (CastPlayer() != match.GetDesignatedPossessionPlayer())
                {
                    float mindSet = AI_GetMindSet(CastPlayer().GetDynamicFormationEntry().role);
                    float huntDistanceThreshold = 10.0f + (1.0f - mindSet) * 10.0f; // 10 + .. * 10
                    huntDistanceThreshold *= 0.5f * CastPlayer().GetFatigueFactorInv() +
                                             0.5f * (1.0f - NormalizedClamp(CastPlayer().GetAverageVelocity(10), idleVelocity, sprintVelocity));
                    huntDistanceThreshold *= 0.3f + GetMatch().GetMatchDifficulty() * 0.7f;

                    if (forceMagnet)
                    {
                        inputDirection = new Vector3(team.GetSide() * pitchHalfW, 0, 0) - CastPlayer().GetPosition();
                        inputVelocityFloat = idleVelocity;
                        inputDirection.Normalize(CastPlayer().GetDirectionVec());
                    }
                    else if (!teamHasBestPossession && CastPlayer().GetManMarkingID() == -1 && ((opp.GetPosition() + opp.GetMovement() * 0.12f) - (CastPlayer().GetPosition() + CastPlayer().GetMovement() * 0.04f)).GetLength() < huntDistanceThreshold)
                    { // defend player
                        if (player == team.GetDesignatedTeamPossessionPlayer() && possessionAmount > 0.8f)
                        {
                            forceMagnet = true; // don't give up battles too easily
                            extraHaste = true;
                        }

                        Player opp2 = match.GetTeam(Math.Abs(team.GetID() - 1)).GetDesignatedTeamPossessionPlayer();
                        int huntingPlayersNum = 2; // remember, this includes players with man marking id (original comment)
                        var closestPlayers = new List<Player>();
                        AI_GetClosestPlayers(team, opp2.GetPosition() + opp2.GetMovement() * 0.1f, false, closestPlayers, huntingPlayersNum);
                        bool close = false;
                        for (int i = 0; i < closestPlayers.Count; i++)
                        {
                            if (closestPlayers[i] == player)
                            {
                                close = true;
                                break;
                            }
                        }

                        if (close)
                        {
                            Vector3 defendPosition = GetDefendPosition(opp2);
                            if (NeedDefendingMovement(team.GetSide(), player.GetPosition(), defendPosition))
                            {
                                inputDirection = (defendPosition - CastPlayer().GetPosition()).GetNormalized(inputDirection);
                                inputVelocityFloat = clamp((defendPosition - CastPlayer().GetPosition()).GetLength() * distanceToVelocityMultiplier, 0.0f, sprintVelocity);
                                forceMagnet = true; // more aggressive!
                            }
                        }
                    }
                }

                inputVelocityFloat = RangeVelocity(inputVelocityFloat); // emulate controller quantization
                _MovementCommand(commandQueue, forceMagnet, extraHaste);
            }
            else
            { // keeper?
                PlayerCommand command = new PlayerCommand();
                command.desiredFunctionType = e_FunctionType_Movement;
                command.useDesiredMovement = true;
                command.desiredDirection = manualMovementDirection;
                command.desiredVelocityFloat = manualMovementVelocityFloat;
                command.useDesiredLookAt = true;
                command.desiredLookAt = player.GetPosition() + (_mentalImage.GetBallPrediction(40).Get2D() - player.GetPosition()).GetNormalized(0) * 10.0f;
                commandQueue.Add(command);
            }
        }

        public override void Process()
        {
            base.Process();
        }

        public override Vector3 GetDirection() { return lastDesiredDirection; }
        public override float GetFloatVelocity() { return lastDesiredVelocity; }

        public void LoadStrategies()
        {
            defenseStrategy = new DefaultDefenseStrategy(this);
            midfieldStrategy = new DefaultMidfieldStrategy(this);
            offenseStrategy = new DefaultOffenseStrategy(this);
            goalieStrategy = new GoalieDefaultStrategy(this);
        }

        public static bool SortPlayersDeepestFirst(Player a, Player b)
        {
            return a.GetPosition().x * a.GetTeam().GetSide() < b.GetPosition().x * b.GetTeam().GetSide();
        }

        public float GetLazyVelocity(float desiredVelocityFloat)
        {
            float adaptedDesiredVelocityFloat = desiredVelocityFloat;
            if (adaptedDesiredVelocityFloat > sprintVelocity) adaptedDesiredVelocityFloat = sprintVelocity + (adaptedDesiredVelocityFloat - sprintVelocity) * 0.1f;

            float startLazinessDistance = 20.0f * (CastPlayer().GetFatigueFactorInv() * 0.8f + 0.2f);
            float endLazinessDistance = 65.0f * (CastPlayer().GetFatigueFactorInv() * 0.5f + 0.5f);

            Vector3 oppPos = match.GetTeam(Math.Abs(team.GetID() - 1)).GetDesignatedTeamPossessionPlayer().GetPosition();
            float actionDistance = (player.GetPosition() - oppPos).GetLength();

            float teamPossession = clamp(GetFadingTeamPossessionAmount() - 0.5f, 0.0f, 1.0f);
            float mindSet = AI_GetMindSet(CastPlayer().GetDynamicFormationEntry().role);
            float lazinessByRole = mindSet + teamPossession * (1.0f - mindSet * 2.0f);
            float lazinessByPosition = NormalizedClamp(actionDistance, startLazinessDistance, endLazinessDistance);
            float lazyFactor = lazinessByPosition * (0.5f + lazinessByRole * 0.5f);

            float resultingVelocityFloat = adaptedDesiredVelocityFloat * (1.0f - lazyFactor);

            bool clampToDribble = false;
            if (desiredVelocityFloat >= dribbleVelocity) clampToDribble = true;
            if (clampToDribble && resultingVelocityFloat < dribbleVelocity) resultingVelocityFloat = dribbleVelocity;

            float breathLeftFactor = 1.0f - NormalizedClamp(CastPlayer().GetAverageVelocity(10), idleVelocity, sprintVelocity);
            float workRate = CastPlayer().GetStat("mental_workrate");
            breathLeftFactor = MathF.Pow(breathLeftFactor, 0.8f - workRate * 0.2f);
            breathLeftFactor = clamp(breathLeftFactor * 1.2f, 0.0f, 1.0f); // make sure beginning of sprint is full speed
            breathLeftFactor = breathLeftFactor * lazyFactor + 1.0f * (1.0f - lazyFactor); // sometimes, we really need to force it
            resultingVelocityFloat = Math.Min(resultingVelocityFloat, sprintVelocity * breathLeftFactor);

            return resultingVelocityFloat;
        }

        public Vector3 GetSupportPosition(MentalImage mentalImage, Vector3 basePosition)
        {
            float offenseWeight = 0.8f + (AI_GetMindSet(CastPlayer().GetDynamicFormationEntry().role)) * clamp((GetFadingTeamPossessionAmount() - 0.5f) * 2.0f, 0.0f, 1.0f);
            float distanceWeight = 1.0f;
            float passWeight = 0.8f;
            float movementWeight = 1.5f;
            float formationWeight = 1.6f + clamp((CastPlayer().GetPosition() - mentalImage.GetBallPrediction(100).Get2D()).GetLength() / 30.0f, 0, 1.0f);
            float offsideWeight = 10.0f;

            Vector3 playerPos = player.GetPosition() + player.GetMovement() * 0.1f; // + physics slowness

            var opponents = new List<Player>();
            var opponentImages = new List<PlayerImage>();
            AI_GetClosestPlayers(match.GetTeam(Math.Abs(team.GetID() - 1)), playerPos, false, opponents, 4);
            for (int i = 0; i < opponents.Count; i++)
            {
                PlayerImage oppImage = mentalImage.GetPlayerImage(opponents[i].GetID());
                oppImage.position += oppImage.movement * 0.15f;
                opponentImages.Add(oppImage);
            }

            var candidatePositions = new List<Vector3>();
            candidatePositions.Add(playerPos);
            float step = (2 * pi) / 12.0f;
            Vector3 pos = new Vector3(0);
            for (float rad = 0; rad < 2 * pi; rad += step)
            {
                pos.x = MathF.Cos(rad);
                pos.y = MathF.Sin(rad);
                candidatePositions.Add(playerPos + pos * dribbleVelocity);
                candidatePositions.Add(playerPos + pos * walkVelocity);
                candidatePositions.Add(playerPos + pos * sprintVelocity);
            }

            Vector3 goalPos = new Vector3(-team.GetSide() * pitchHalfW, playerPos.y * 0.8f, 0); // y element is because goal is wider than 0
            float goalDistance = Math.Abs((goalPos - playerPos).GetLength() - 5.0f); // and not all too close
            float ballDistance = (playerPos - mentalImage.GetBallPrediction(100).Get2D()).GetLength();
            float formationDistance = (basePosition - playerPos).GetLength();

            float offside = AI_GetOffsideLine(match, mentalImage, Math.Abs(team.GetID() - 1));

            float passRating; // are opponents blocking pass space to this position?
            float bestRating = 0;
            int bestCandidate = 0;

            var preRatings = new List<PreRating>();

            for (int i = 0; i < candidatePositions.Count; i++)
            {
                if (Math.Abs(candidatePositions[i].x) < pitchHalfW && Math.Abs(candidatePositions[i].y) < pitchHalfH)
                {
                    PreRating preRating = new PreRating();
                    preRating.candidateID = i;
                    preRating.offenseRating = clamp((float)((goalDistance - Math.Abs((goalPos - candidatePositions[i]).GetLength() - 5.0)) / sprintVelocity * 0.5 + 0.5), 0, 1);
                    float candidateBallDistance = (candidatePositions[i] - mentalImage.GetBallPrediction(100).Get2D()).GetLength();
                    float desiredBallDistance = 10.0f;
                    if (candidateBallDistance < desiredBallDistance) candidateBallDistance = desiredBallDistance + Math.Abs(candidateBallDistance - desiredBallDistance);
                    float candidateBallVsBallDistance = (ballDistance - candidateBallDistance);
                    preRating.distanceRating = clamp((candidateBallVsBallDistance / sprintVelocity) * 0.5f + 0.5f, 0.0f, 1.0f);
                    preRating.movementRating = (float)(1.0 - clamp((player.GetMovement() - (candidatePositions[i] - playerPos)).GetLength() / (2 * sprintVelocity), 0, 1));
                    preRating.formationRating = clamp((float)(((formationDistance - (basePosition - candidatePositions[i]).GetLength()) / sprintVelocity) * 0.5 + 0.5), 0, 1);

                    bool isOffside = false;
                    if (candidatePositions[i].x * -team.GetSide() >= offside * -team.GetSide()) isOffside = true;
                    preRating.offsideRating = isOffside ? (float)0.0 : (float)1.0;

                    preRating.totalRating = preRating.offenseRating * offenseWeight + preRating.distanceRating * distanceWeight + preRating.movementRating * movementWeight + preRating.formationRating * formationWeight + preRating.offsideRating * offsideWeight;
                    if (i == 0) preRating.totalRating += 0.1f;

                    preRatings.Add(preRating);
                }
            }

            // C++: std::sort with a > b (not stable) - here stable, descending
            StableSort(preRatings, (a, b) => a.totalRating > b.totalRating);

            for (int i = 0; i < preRatings.Count / 3; i++)
            {
                PreRating preRating = preRatings[i];
                int candidateID = preRating.candidateID;

                passRating = (float)1.0;
                Vector3 checkPosition = candidatePositions[candidateID] + (mentalImage.GetBallPrediction(240).Get2D() - candidatePositions[candidateID]).GetNormalized(0) * 2.0f;
                for (int o = 0; o < opponentImages.Count; o++)
                {
                    float oppDist = MathF.Pow(clamp((opponentImages[o].position - checkPosition).GetLength() / 8.0f, 0.0f, 1.0f), 1.2f); // 0 .. 1 == worst, best
                    if (oppDist < passRating) passRating = oppDist;
                }

                float totalRating = preRating.totalRating + passRating * passWeight;

                if (totalRating > bestRating)
                {
                    bestRating = totalRating;
                    bestCandidate = candidateID;
                }
            }

            Vector3 result = candidatePositions[bestCandidate];
            return result;
        }

        public Vector3 GetSupportPosition_ForceField(MentalImage mentalImage, Vector3 basePosition, bool makeRun = false)
        {
            Player designatedPlayer = team.GetDesignatedTeamPossessionPlayer();
            Vector3 currentPos = player.GetPosition() + CastPlayer().GetMovement() * 0.1f;
            Vector3 mainManPos = designatedPlayer.GetPosition() + designatedPlayer.GetMovement() * 0.1f;

            var forceField = new List<ForceSpot>();

            float dynamicMindSet = AI_GetMindSet(CastPlayer().GetDynamicFormationEntry().role);

            bool forceNoOffside = true;

            float basePositionWeight = 0.7f;
            float overallWeight = 1.0f;
            float opponentRepelWeight = 0.3f * overallWeight;
            float teammateRepelWeight = 0.4f * overallWeight;
            float ballRepelWeight = 1.0f * overallWeight;
            float runWeight = 1.0f * overallWeight;
            float flockToPossessionPlayerWeight = 0.45f * overallWeight;

            float webScale = 0.75f;

            switch (CastPlayer().GetDynamicFormationEntry().role)
            {
                case e_PlayerRole_CB:
                case e_PlayerRole_LB:
                case e_PlayerRole_RB:
                    opponentRepelWeight *= 2.2f;
                    break;
                case e_PlayerRole_DM:
                    opponentRepelWeight *= 2.0f;
                    break;
                case e_PlayerRole_CM:
                case e_PlayerRole_LM:
                case e_PlayerRole_RM:
                    opponentRepelWeight *= 1.6f;
                    break;
                case e_PlayerRole_AM:
                    opponentRepelWeight *= 1.2f;
                    break;
                case e_PlayerRole_CF:
                    opponentRepelWeight *= 1.0f;
                    break;
                default:
                    break;
            }

            float offsideX = AI_GetOffsideLine(match, _mentalImage, Math.Abs(team.GetID() - 1), 240);

            bool adaptedMakeRun = makeRun;

            {
                // base position (attract)
                ForceSpot spot = ForceSpot.Create();
                spot.origin = basePosition;
                Player forwardSupportPlayer = team.GetController().GetForwardSupportPlayer();
                if (player == forwardSupportPlayer)
                {
                    spot.origin.x += -team.GetSide() * (0.3f + 0.7f * dynamicMindSet) * 12.0f;
                }
                else
                {
                    float amount = 22.0f;
                    float laneY = -signSide(mainManPos.y) * 8.0f;
                    amount *= curve(1.0f - NormalizedClamp(Math.Abs(laneY - currentPos.y), 0.0f, 30.0f), 1.0f);
                    float delta = -team.GetSide() * MathF.Pow(dynamicMindSet, 1.5f) * amount;
                    spot.origin.x += delta;
                }
                spot.magnetType = e_MagnetType.e_MagnetType_Attract;
                spot.decayType = e_DecayType.e_DecayType_Constant;
                spot.power = 1.0f * basePositionWeight;
                spot.power *= 0.3f + 0.7f * NormalizedClamp((spot.origin - currentPos).GetLength(), 0.0f, 20.0f);
                forceField.Add(spot);
            }

            if (adaptedMakeRun)
            {
                ForceSpot spot = ForceSpot.Create();
                spot.origin = new Vector3(-team.GetSide() * pitchHalfW, currentPos.y * 0.5f, 0.0f);
                spot.magnetType = e_MagnetType.e_MagnetType_Attract;
                spot.decayType = e_DecayType.e_DecayType_Constant;
                spot.power = 2.0f * runWeight;
                forceField.Add(spot);
            }

            // opponents (repel)
            var opponents = new List<Player>();
            AI_GetClosestPlayers(match.GetTeam(Math.Abs(team.GetID() - 1)), mainManPos * 0.3f + currentPos + 0.7f, false, opponents, 3); // (original: + 0.7f, not * 0.7f)
            for (int i = 0; i < opponents.Count; i++)
            {
                PlayerImage oppImg = mentalImage.GetPlayerImage(opponents[i].GetID());
                ForceSpot spot = ForceSpot.Create();
                Vector3 oppPos = oppImg.position + oppImg.movement * 0.1f;
                spot.origin = oppPos + (oppPos - mainManPos).GetNormalized(0) * 2.0f; // anti-magnet behind opponent, because the pass-way must be cleared
                spot.magnetType = e_MagnetType.e_MagnetType_Repel;
                spot.decayType = e_DecayType.e_DecayType_Variable;
                spot.power = 1.0f * opponentRepelWeight;
                spot.scale = 5.0f;
                if (adaptedMakeRun)
                {
                    spot.scale = 2.0f;
                    spot.power *= 0.5f;
                }
                spot.exp = 0.7f;
                forceField.Add(spot);
            }

            // teammates (repel)
            if (team.GetFadingTeamPossessionAmount() >= 1.02f)
            {
                var players = new List<Player>();
                AI_GetClosestPlayers(team, currentPos, false, players, 6);
                for (int i = 0; i < players.Count; i++)
                {
                    if (players[i] != CastPlayer())
                    {
                        PlayerImage mateImg = mentalImage.GetPlayerImage(players[i].GetID());
                        ForceSpot spot = ForceSpot.Create();
                        spot.origin = mateImg.position + mateImg.movement * 0.1f;
                        spot.magnetType = e_MagnetType.e_MagnetType_Repel;
                        spot.decayType = e_DecayType.e_DecayType_Variable;
                        spot.power = 1.0f * teammateRepelWeight;
                        spot.scale = 14.0f * webScale;
                        spot.exp = 1.0f;
                        forceField.Add(spot);
                    }
                }
            }

            // ball path (repel)
            if (CastPlayer() != designatedPlayer && team.GetFadingTeamPossessionAmount() >= 1.06f)
            {
                ForceSpot spot = ForceSpot.Create();
                spot.magnetType = e_MagnetType.e_MagnetType_Repel;
                spot.decayType = e_DecayType.e_DecayType_Variable;
                spot.power = 1.0f * ballRepelWeight;
                spot.scale = 2.0f;
                spot.exp = 0.5f;
                spot.origin = mentalImage.GetBallPrediction(200).Get2D();
                forceField.Add(spot);
                spot.origin = mentalImage.GetBallPrediction(350).Get2D();
                forceField.Add(spot);
                spot.origin = mentalImage.GetBallPrediction(500).Get2D();
                forceField.Add(spot);
                spot.origin = mentalImage.GetBallPrediction(650).Get2D();
                forceField.Add(spot);
            }

            // possession player (attract far, repel near)
            if (CastPlayer() != designatedPlayer)
            {
                {
                    ForceSpot spot = ForceSpot.Create();
                    spot.origin = mainManPos;
                    spot.magnetType = e_MagnetType.e_MagnetType_Attract;
                    spot.decayType = e_DecayType.e_DecayType_Variable;
                    spot.power = 1.0f * flockToPossessionPlayerWeight;
                    spot.scale = 28.0f * webScale;
                    spot.exp = 1.0f;
                    forceField.Add(spot);
                }
                {
                    ForceSpot spot = ForceSpot.Create();
                    spot.origin = mainManPos;
                    spot.magnetType = e_MagnetType.e_MagnetType_Repel;
                    spot.decayType = e_DecayType.e_DecayType_Variable;
                    spot.power = 1.0f * flockToPossessionPlayerWeight;
                    spot.scale = 16.0f * webScale;
                    spot.exp = 1.0f;
                    forceField.Add(spot);
                }
            }

            Vector3 forceFieldPosition = currentPos + AI_GetForceFieldMovement(forceField, currentPos, 7);

            float margin = 0.08f;
            if (forceNoOffside) if (forceFieldPosition.x * -team.GetSide() > (offsideX * -team.GetSide()) - margin) forceFieldPosition.x = offsideX - (margin * -team.GetSide());

            forceFieldPosition.x = clamp(forceFieldPosition.x, -pitchHalfW, pitchHalfW);
            forceFieldPosition.y = clamp(forceFieldPosition.y, -pitchHalfH, pitchHalfH);

            return forceFieldPosition;
        }

        /// <summary>(original: does NOT reset the PlayerController part)</summary>
        public override void Reset()
        {
            lastDesiredDirection = new Vector3(0);
            lastDesiredVelocity = 0;
        }

        protected void GetOnTheBallCommands(PlayerCommandQueue commandQueue, ref Vector3 rawInputDirection, ref float rawInputVelocityFloat)
        {
            float oneTouchIsHard = 0.0f;
            float movementDiff = NormalizedClamp((match.GetBall().GetMovement() - CastPlayer().GetMovement()).GetLength(), 0.0f, 10.0f);
            oneTouchIsHard = movementDiff - CastPlayer().GetStat("technical_shortpass") * movementDiff * 0.8f;

            var opponentPlayerImages = new List<PlayerImage>();
            _mentalImage.GetTeamPlayerImages(Math.Abs(team.GetID() - 1), -1, opponentPlayerImages);

            float longPossessionFactor = fastpow(NormalizedClamp(CastPlayer().GetPossessionDuration_ms(), 0, 5000), 2.0f);

            float forwardSpaceWeight = 0.4f;
            float spaceWeight = 0.3f;
            float forwardWeight = 2.0f + AI_GetMindSet(CastPlayer().GetDynamicFormationEntry().role) * 6.0f;
            float totalWeight1 = forwardSpaceWeight + spaceWeight + forwardWeight;

            float tacticalImprovementThreshold = 0.06f * (1.0f - AI_GetMindSet(CastPlayer().GetDynamicFormationEntry().role)); // only go on with pass selection if recipient has this much tactical advantage over current player
            float tacticalDiffWeight = 1.0f + MathF.Pow(AI_GetMindSet(CastPlayer().GetDynamicFormationEntry().role), 2.0f) * 10.0f;
            float passWeight = 1.0f;
            float passMinimum = 0.2f * (1.0f - AI_GetMindSet(CastPlayer().GetDynamicFormationEntry().role)) - longPossessionFactor * 0.1f;
            float totalWeight2 = tacticalDiffWeight + passWeight;
            float passThreshold = 0.1f - longPossessionFactor * 0.05f;

            TacticalPlayerSituation sit = CastPlayer().GetTacticalSituation();
            float tacticalRating = sit.forwardSpaceRating * forwardSpaceWeight +
                                   sit.spaceRating * spaceWeight +
                                   sit.forwardRating * forwardWeight;
            tacticalRating /= totalWeight1;

            var mates = new List<Player>();
            team.GetActivePlayers(mates);

            float bestTotalRating = 0.0f;
            Player bestMatePlayer = null;
            float bestMatePassRating = 0.0f;
            e_FunctionType bestMatePassType = e_FunctionType_ShortPass;

            for (int i = 0; i < mates.Count; i++)
            {
                if (mates[i] != CastPlayer())
                {
                    TacticalPlayerSituation mateSit = mates[i].GetTacticalSituation();
                    float mateTacticalRating = mateSit.forwardSpaceRating * forwardSpaceWeight +
                                               mateSit.spaceRating * spaceWeight +
                                               mateSit.forwardRating * forwardWeight;
                    mateTacticalRating /= totalWeight1;
                    if (mates[i].GetFormationEntry().role == e_PlayerRole_GK) mateTacticalRating *= 0.7f; // don't like playing back to goalie

                    if (mateTacticalRating > tacticalRating + tacticalImprovementThreshold)
                    {
                        float tacticalDiffRating = mateTacticalRating - tacticalRating;

                        float passingOddsShort = _GetPassingOdds(mates[i], e_FunctionType_ShortPass, opponentPlayerImages);
                        float passingOddsLong = _GetPassingOdds(mates[i], e_FunctionType_LongPass, opponentPlayerImages);
                        float passingOddsHigh = _GetPassingOdds(mates[i], e_FunctionType_HighPass, opponentPlayerImages);
                        float passRating;
                        e_FunctionType passType;
                        if (passingOddsShort >= passingOddsLong && passingOddsShort >= passingOddsHigh)
                        {
                            passRating = passingOddsShort;
                            passType = e_FunctionType_ShortPass;
                        }
                        else if (passingOddsLong >= passingOddsHigh)
                        {
                            passRating = passingOddsLong;
                            passType = e_FunctionType_LongPass;
                        }
                        else
                        {
                            passRating = passingOddsHigh;
                            passType = e_FunctionType_HighPass;
                        }

                        float totalRating = tacticalDiffRating * tacticalDiffWeight +
                                            passRating * passWeight -
                                            oneTouchIsHard;
                        totalRating /= totalWeight2;

                        if (totalRating > bestTotalRating && totalRating > passThreshold && passRating > passMinimum)
                        {
                            bestTotalRating = totalRating;
                            bestMatePlayer = mates[i];
                            bestMatePassRating = passRating;
                            bestMatePassType = passType;
                        }
                    }
                }
            }

            // panic pass
            float mindSet = AI_GetMindSet(CastPlayer().GetDynamicFormationEntry().role);
            if (mindSet < 0.25f)
            {
                float panicProneness = 1.0f - mindSet * 2.0f;
                float goalCloseness = 1.0f - NormalizedClamp((CastPlayer().GetPosition() - new Vector3(pitchHalfW * CastPlayer().GetTeam().GetSide(), 0, 0)).GetLength(), 2.0f, 16.0f);
                if (CastPlayer().GetDynamicFormationEntry().role != e_PlayerRole_GK)
                {
                    if ((bestMatePlayer == null || bestMatePassRating < panicProneness * goalCloseness) && possessionAmount < 0.9f + panicProneness * goalCloseness * 0.8f)
                    {
                        _AddPanicPass(commandQueue);
                    }
                }
                else
                { // keeper
                    if (possessionAmount < 3.0f)
                    {
                        _AddPanicPass(commandQueue);
                    }
                }
            }

            if (bestMatePlayer != null)
            {
                _AddPass(commandQueue, bestMatePlayer, bestMatePassType);
            }

            // shot
            float goalDist = NormalizedClamp((new Vector3(pitchHalfW * -team.GetSide(), 0, 0) - player.GetPosition()).GetLength(), 0.0f, 32.0f);
            float idealShotPosFactor = 1.0f - NormalizedClamp((new Vector3((pitchHalfW - 7.0f) * -team.GetSide(), 0, 0) - player.GetPosition()).GetLength(), 0.0f, 16.0f);
            idealShotPosFactor = curve(idealShotPosFactor, 1.0f);
            if (idealShotPosFactor > 0.1f)
            {
                float odds1 = _GetPassingOdds(new Vector3((pitchHalfW + 1.0f) * -team.GetSide(), -3.6f, 0), e_FunctionType_Shot, opponentPlayerImages, 3.0f);
                float odds2 = _GetPassingOdds(new Vector3((pitchHalfW + 1.0f) * -team.GetSide(), 0.0f, 0), e_FunctionType_Shot, opponentPlayerImages, 3.0f);
                float odds3 = _GetPassingOdds(new Vector3((pitchHalfW + 1.0f) * -team.GetSide(), 3.6f, 0), e_FunctionType_Shot, opponentPlayerImages, 3.0f);
                float odds = odds2; float y = 0.0f;
                if (odds1 > odds) { odds = odds1; y = -3.5f; }
                if (odds3 > odds) { odds = odds3; y = 3.5f; }
                odds = MathF.Pow(odds, 0.5f);
                if (odds + random(0.0f, 0.5f) > 0.5f)
                {
                    PlayerCommand command = new PlayerCommand();
                    command.desiredFunctionType = e_FunctionType_Shot;
                    command.useDesiredMovement = false;
                    command.useDesiredLookAt = false;
                    command.desiredVelocityFloat = rawInputVelocityFloat; // this is so we can use sprint/dribble buttons as shot modifiers
                    command.touchInfo.desiredDirection = (new Vector3((pitchHalfW + 1.0f) * -team.GetSide(), y + random(-1.0f + player.GetStat("technical_shot"), 1.0f - player.GetStat("technical_shot")), 0) - (CastPlayer().GetPosition() + CastPlayer().GetMovement() * 0.2f)).GetNormalized(new Vector3(-team.GetSide(), 0, 0));
                    command.touchInfo.desiredDirection = (command.touchInfo.desiredDirection * 0.7f + -CastPlayer().GetDirectionVec() * (CastPlayer().GetFloatVelocity() / sprintVelocity) * 0.3f).GetNormalized();
                    command.touchInfo.autoDirectionBias = 1.0f;
                    command.touchInfo.desiredPower = random(0.7f * (0.6f + goalDist * 0.4f), 1.0f * (0.6f + goalDist * 0.4f));
                    commandQueue.Add(command);
                }
            }

            AI_GetBestDribbleMovement(match, player.GetID(), _mentalImage, ref rawInputDirection, ref rawInputVelocityFloat, team.GetTeamData().GetTactics());
        }

        protected void _AddPass(PlayerCommandQueue commandQueue, Player target, e_FunctionType passType)
        {
            PlayerCommand command = new PlayerCommand();
            command.desiredFunctionType = passType;
            command.useDesiredMovement = false;
            command.useDesiredLookAt = false;
            command.touchInfo.targetPlayer = null;
            command.touchInfo.forcedTargetPlayer = target;
            command.touchInfo.inputDirection = new Vector3(0);
            command.touchInfo.inputPower = 0;
            command.touchInfo.autoDirectionBias = 1.0f;
            command.touchInfo.autoPowerBias = 1.0f;
            AI_GetPass(CastPlayer(), passType, command.touchInfo.inputDirection, command.touchInfo.inputPower, command.touchInfo.autoDirectionBias, command.touchInfo.autoPowerBias,
                       ref command.touchInfo.desiredDirection, ref command.touchInfo.desiredPower, ref command.touchInfo.targetPlayer, command.touchInfo.forcedTargetPlayer);
            commandQueue.Add(command);
        }

        protected void _AddPanicPass(PlayerCommandQueue commandQueue)
        {
            int yside = signSide(player.GetDirectionVec().y);
            Vector3 sensibleAwayDir = ((player.GetDirectionVec() * new Vector3(0.8f, 1.0f, 0.0f)).GetNormalized() + new Vector3(-team.GetSide() * 0.7f, yside * 0.5f, 0)).GetNormalized(0) + new Vector3(0, 0, 0.3f);
            sensibleAwayDir.Normalize(player.GetDirectionVec());

            PlayerCommand command = new PlayerCommand();
            command.useDesiredMovement = false;
            command.useDesiredLookAt = false;
            command.touchInfo.inputDirection = sensibleAwayDir;
            command.touchInfo.desiredDirection = sensibleAwayDir;
            command.touchInfo.autoDirectionBias = 0.0f;
            command.touchInfo.autoPowerBias = 0.0f;

            command.desiredFunctionType = e_FunctionType_HighPass;
            command.touchInfo.inputPower = 0.7f;
            command.touchInfo.desiredPower = 0.7f;
            commandQueue.Add(command.Clone());

            command.desiredFunctionType = e_FunctionType_Shot;
            command.touchInfo.inputPower = 0.6f;
            command.touchInfo.desiredPower = 0.6f;
            commandQueue.Add(command.Clone());

            command.desiredFunctionType = e_FunctionType_LongPass;
            command.touchInfo.inputPower = 0.8f;
            command.touchInfo.desiredPower = 0.8f;
            commandQueue.Add(command.Clone());
        }

        protected float _GetPassingOdds(Player targetPlayer, e_FunctionType passType, List<PlayerImage> opponentPlayerImages, float ballVelocityMultiplier = 1.0f)
        {
            float initialTargetDistance = (targetPlayer.GetPosition() - player.GetPosition()).GetLength();
            if (passType == e_FunctionType_HighPass && initialTargetDistance < 10.0f) return 0.0f;
            float estimatedTime_sec = 0.7f + initialTargetDistance * 0.03f;
            Vector3 target = targetPlayer.GetPosition() + targetPlayer.GetMovement() * clamp(estimatedTime_sec, 0.0f, 0.5f); // time needed to brake
            if (passType == e_FunctionType_LongPass) target += new Vector3(-team.GetSide() * initialTargetDistance * 0.2f, 0, 0);
            return _GetPassingOdds(target, passType, opponentPlayerImages, ballVelocityMultiplier);
        }

        protected float _GetPassingOdds(Vector3 target, e_FunctionType passType, List<PlayerImage> opponentPlayerImages, float ballVelocityMultiplier = 1.0f)
        {
            float secondScale = 1.0f; // how many seconds of range to measure danger in

            Vector3 origin = player.GetPosition() + player.GetMovement() * 0.12f;
            Line line = new Line(origin, target);

            float danger = 0.0f;
            for (int opp = 0; opp < opponentPlayerImages.Count; opp++)
            {
                Vector3 oppPos = opponentPlayerImages[opp].position + opponentPlayerImages[opp].movement * 0.2f; // + time needed to brake
                float oppDistance = line.GetDistanceToPoint(oppPos, out float u);

                if (u >= 0.0f && u <= 1.0f + 0.2f)
                { // opp is dangerous in the first place
                    if ((passType == e_FunctionType_HighPass && (u < 0.2f || u > 0.65f)) ||
                        passType != e_FunctionType_HighPass)
                    {
                        float clampedU = clamp(u, 0.0f, 1.0f);
                        Vector3 intersect = origin * (1.0f - clampedU) + target * clampedU; // where opp is most likely to intercept ball
                        float oppToIntersect_sec = (oppDistance + 1.0f) / sprintVelocity; // add some distance to correct for acceleration
                        Vector3 originToBallPos = (intersect - origin);
                        float penaltyTime = (passType == e_FunctionType_HighPass && u > 0.5f) ? 2.5f : 0.0f; // trapping high balls takes time
                        float ballToIntersect_sec = 0.7f + originToBallPos.GetLength() * u * 0.03f + penaltyTime;
                        ballToIntersect_sec *= 1.0f / ballVelocityMultiplier;
                        danger += clamp(ballToIntersect_sec - oppToIntersect_sec + (secondScale * 0.5f), 0.0f, secondScale); // add some seconds because 0 seconds doesn't mean 0 danger
                    }
                }
            }

            if (passType == e_FunctionType_HighPass) danger += 0.4f; // just don't prefer high passing when low passing is applicable as well
            danger = NormalizedClamp(danger, 0.0f, secondScale); // 1 super dangerous dude is basically the same as 100% danger
            float odds = 1.0f - danger;
            return odds;
        }

        protected void _AddCelebration(PlayerCommandQueue commandQueue)
        {
            int xSide = (match.GetBall().Predict(0).Get2D().x > 0) ? 1 : -1;
            int ySide = team.GetSide();
            if (team.GetLastTouchPlayer() != null) ySide = (team.GetLastTouchPlayer().GetPosition().y > 0) ? 1 : -1;
            Vector3 celebrationPosition = new Vector3(pitchHalfW * xSide, pitchHalfH * ySide, 0);
            Vector3 desiredDirection = (celebrationPosition - player.GetPosition()).GetNormalized();
            float desiredVelocityFloat = ClampVelocity((celebrationPosition - player.GetPosition()).GetLength() / 4.0f);
            Vector3 desiredLookAt = player.GetPosition() + player.GetDirectionVec() * 1000;

            int celebrationType = 1;
            if (match.GetLastGoalTeamID() != team.GetID())
            {
                celebrationType = 2;
                desiredVelocityFloat = idleVelocity;
            }
            else
            {
                celebrationType = 1;
            }

            int madeGoal = 1;
            if (celebrationType == 1)
            {
                if (team.GetLastTouchPlayer() == player)
                {
                    madeGoal = 2;
                    desiredVelocityFloat = sprintVelocity;
                }
                else
                {
                    madeGoal = 1;
                    if (team.GetLastTouchPlayer() != null)
                    {
                        if ((team.GetLastTouchPlayer().GetPosition() - player.GetPosition()).GetLength() < 20)
                        {
                            celebrationPosition = team.GetLastTouchPlayer().GetPosition();
                            desiredDirection = ((team.GetLastTouchPlayer().GetPosition() * (float)0.5 + celebrationPosition * (float)0.5) - player.GetPosition()).GetNormalized();
                            desiredVelocityFloat = ClampVelocity((float)((team.GetLastTouchPlayer().GetPosition() - player.GetPosition()).GetLength() / 2.0));
                        }
                        else
                        {
                            desiredVelocityFloat = idleVelocity;
                        }
                        desiredLookAt = player.GetPosition() + team.GetLastTouchPlayer().GetDirectionVec() * 100;
                    }
                }
            }

            if (unchecked(match.GetActualTime_ms() - match.GetReferee().GetBuffer().stopTime) > 2000 && unchecked(match.GetActualTime_ms() - match.GetReferee().GetBuffer().stopTime) < 4000)
            {
                PlayerCommand command = new PlayerCommand();
                command.desiredFunctionType = e_FunctionType_Special;
                command.useSpecialVar1 = true;
                command.specialVar1 = celebrationType;
                command.useSpecialVar2 = true;
                command.specialVar2 = madeGoal;
                command.useDesiredMovement = false;
                command.useDesiredLookAt = false;
                commandQueue.Add(command);
            }

            {
                PlayerCommand command = new PlayerCommand();
                command.desiredFunctionType = e_FunctionType_Movement;
                command.useDesiredMovement = true;
                command.desiredDirection = desiredDirection;
                command.desiredVelocityFloat = desiredVelocityFloat;
                command.useDesiredLookAt = true;
                command.desiredLookAt = desiredLookAt;
                commandQueue.Add(command);
            }
        }
    }
}
