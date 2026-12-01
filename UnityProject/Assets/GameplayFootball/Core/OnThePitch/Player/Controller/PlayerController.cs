// Port of src/onthepitch/player/controller/playercontroller.{hpp,cpp}: the command building blocks shared by the
// AI (ElizaController) and the human controller: ball control, trap, interfere, sliding, keeper deflect, movement with
// 'magnet' towards the ball, defensive positioning.
// Original: written by bastiaan konings schuiling 2008 - 2015, public domain.

using System;
using GameplayFootball.Blunted;
using static GameplayFootball.Blunted.BluntMath;
using static GameplayFootball.GameDefines;
using static GameplayFootball.AnimUtils;
using static GameplayFootball.AIfunctions;
using static GameplayFootball.e_FunctionType;
using static GameplayFootball.e_Velocity;
using Vector3 = GameplayFootball.Blunted.Vector3;

namespace GameplayFootball
{
    public abstract class PlayerController : IController
    {
        protected Vector3 inputDirection;
        protected float inputVelocityFloat;

        protected Player _oppPlayer;
        protected float _timeNeeded_ms;
        protected MentalImage _mentalImage;

        // only really useful for human gamers, after switching player (original comment)
        protected ulong lastSwitchTime_ms;
        protected uint lastSwitchTimeDuration_ms;

        protected Team team;
        protected Team oppTeam;

        protected bool hasPossession;
        protected bool hasUniquePossession;
        protected bool teamHasPossession;
        protected bool teamHasUniquePossession;
        protected bool oppTeamHasPossession;
        protected bool oppTeamHasUniquePossession;
        protected bool hasBestPossession;
        protected bool teamHasBestPossession;
        protected float possessionAmount;
        protected float teamPossessionAmount;
        protected float fadingTeamPossessionAmount;
        protected int timeNeededToGetToBall;
        protected int oppTimeNeededToGetToBall;
        protected bool hasBestChanceOfPossession;

        public PlayerController(Match match) : base(match)
        {
            // C++ calls Reset() from the constructor, which dispatches to PlayerController::Reset there (the derived
            // part does not exist yet); C# would dispatch to the derived override, so call the body directly.
            ResetPlayerController();
        }

        public override void Process()
        {
            int reactionTime_ms = GetReactionTime_ms();
            if (match.GetLastTouchPlayer() == CastPlayer() && CastPlayer().GetLastTouchType() != e_TouchType.e_TouchType_Accidental) reactionTime_ms = 0;
            _mentalImage = match.GetMentalImage(reactionTime_ms);
        }

        public override void SetPlayer(PlayerBase player)
        {
            base.SetPlayer(player);
            team = CastPlayer().GetTeam();
            oppTeam = match.GetTeam(Math.Abs(team.GetID() - 1));
        }

        public Player CastPlayer() { return (Player)player; }
        public Team GetTeam() { return team; }
        public Team GetOppTeam() { return oppTeam; }
        public MentalImage GetMentalImage() { return _mentalImage; }

        public override int GetReactionTime_ms()
        {
            int reactionTime_ms = base.GetReactionTime_ms();
            if (team.GetHumanGamerCount() == 0) reactionTime_ms = (int)(reactionTime_ms + (1.0f - GetMatch().GetMatchDifficulty()) * 100); // C++: int += float
            return reactionTime_ms;
        }

        public float GetLastSwitchBias()
        {
            if (!match.IsInPlay() || match.IsInSetPiece()) lastSwitchTime_ms = unchecked((ulong)-10000L);
            if (lastSwitchTimeDuration_ms > 0) return 1.0f - clamp(unchecked(match.GetActualTime_ms() - lastSwitchTime_ms) / (float)lastSwitchTimeDuration_ms, 0.0f, 1.0f);
            return 0.0f;
        }

        public float GetFadingTeamPossessionAmount() { return fadingTeamPossessionAmount; }

        public void AddDefensiveComponent(ref Vector3 desiredPosition, float bias, int forcedOppID = -1)
        {
            int opponentID;
            if (forcedOppID == -1) opponentID = CastPlayer().GetManMarkingID(); else
                                   opponentID = forcedOppID;

            if (match.IsInPlay() && !match.IsInSetPiece() && CastPlayer().GetFormationEntry().role != e_PlayerRole.e_PlayerRole_GK)
            {
                if (opponentID != -1)
                {
                    Vector3 defendPosition = desiredPosition;

                    float possessionPlayerShootThreshold = 24.0f; // distance at which opp must be marked tightly
                    float genericOpponentShootThreshold = 8.0f; // distance at which opp must be marked tightly
                    float minDistance = 0.4f; // distance 'in front' of opp - how far from opp we defend as minimum
                    float bufferDistance = 4.0f; // we want to be at least this distance closer to shooting point than opp

                    Player opp = match.GetTeam(Math.Abs(team.GetID() - 1)).GetPlayer(opponentID);
                    PlayerImage oppImage = match.GetMentalImage(GetReactionTime_ms()).GetPlayerImage(opp.GetID());
                    Vector3 oppPos = oppImage.position + oppImage.movement * 0.5f;

                    float shootThreshold = genericOpponentShootThreshold;
                    if (opp == match.GetDesignatedPossessionPlayer())
                    {
                        shootThreshold = possessionPlayerShootThreshold;
                    }

                    Vector3 goalPos = new Vector3(pitchHalfW * team.GetSide(), 0, 0);
                    float oppToGoalDistance = (goalPos - oppPos).GetLength();
                    float oppToThresholdDistance = clamp(oppToGoalDistance - shootThreshold, minDistance, pitchHalfW);
                    Vector3 shootingPoint = oppPos + (goalPos - oppPos).GetNormalized(0) * oppToThresholdDistance;

                    // don't go beyond offside trap line (original)
                    if (shootingPoint.x * team.GetSide() > team.GetController().GetOffsideTrapX() * team.GetSide())
                    {
                        Line oppToGoalLine = new Line();
                        oppToGoalLine.SetVertex(0, oppPos);
                        oppToGoalLine.SetVertex(1, goalPos);
                        Line offsideLine = new Line();
                        offsideLine.SetVertex(0, new Vector3(team.GetController().GetOffsideTrapX(), -pitchHalfH, 0));
                        offsideLine.SetVertex(1, new Vector3(team.GetController().GetOffsideTrapX(), pitchHalfH, 0));
                        shootingPoint = oppToGoalLine.GetIntersectionPoint(offsideLine);
                        oppToThresholdDistance = (shootingPoint - oppPos).GetLength();
                    }

                    Vector3 meToThreshold = shootingPoint - desiredPosition;
                    float meToThresholdDistance = meToThreshold.GetLength();
                    float slackedDistance = meToThresholdDistance - (oppToThresholdDistance - bufferDistance);
                    if (slackedDistance > 0.0f)
                    {
                        defendPosition = desiredPosition + meToThreshold.GetNormalized(0) * clamp(slackedDistance, 0.0f, meToThresholdDistance);
                    }

                    Vector3 actualPos = CastPlayer().GetPosition() + CastPlayer().GetMovement() * 0.14f;
                    float actualToThresholdDistance = (shootingPoint - actualPos).GetLength();
                    float actualSlackedDistance = actualToThresholdDistance - oppToThresholdDistance;
                    if (actualSlackedDistance > 0.0f)
                    {
                        defendPosition += (goalPos - defendPosition).GetNormalized(0) * actualSlackedDistance * 0.7f;
                    }

                    desiredPosition = desiredPosition * (1.0f - bias) +
                                      defendPosition * bias;
                }
            }
        }

        public Vector3 GetDefendPosition(Player opp, float distance = 0.0f)
        {
            PlayerImage oppImage = _mentalImage.GetPlayerImage(opp.GetID());
            Vector3 goalPos = new Vector3(pitchHalfW * team.GetSide(), 0, 0);
            Vector3 oppPosition = oppImage.position;
            Vector3 oppToGoal = goalPos - oppPosition;

            Line oppToGoalLine = new Line();
            oppToGoalLine.SetVertex(0, oppPosition);
            oppToGoalLine.SetVertex(1, goalPos);

            Line meToOppLine = new Line();
            meToOppLine.SetVertex(0, player.GetPosition());
            meToOppLine.SetVertex(1, oppPosition);
            Vector3 midPoint = meToOppLine.GetVertex(0) * 0.5f + meToOppLine.GetVertex(1) * 0.5f;

            Line midToOppPerpendicularLine = new Line();
            midToOppPerpendicularLine.SetVertex(0, midPoint);
            midToOppPerpendicularLine.SetVertex(1, midPoint + (meToOppLine.GetVertex(0) - midPoint).GetRotated2D((float)(0.5 * pi)));

            oppToGoalLine.GetIntersectionPoint(midToOppPerpendicularLine, out float u);
            u = clamp(u, 0.0f, 1.0f);
            Vector3 target = oppToGoalLine.GetVertex(0) + (oppToGoalLine.GetVertex(1) - oppToGoalLine.GetVertex(0)) * u;

            target += (oppToGoal.GetNormalized(0) * sprintVelocity * 0.1f) + (oppImage.movement * 0.14f) + (oppToGoal.GetNormalized(0) * distance);
            return target;
        }

        public override void Reset()
        {
            ResetPlayerController();
        }

        void ResetPlayerController()
        {
            lastSwitchTimeDuration_ms = 0;
            lastSwitchTime_ms = unchecked((ulong)-10000L);
            _mentalImage = null;
            inputDirection = new Vector3(0, -1, 0);
            inputVelocityFloat = 0;

            hasPossession = false;
            hasUniquePossession = false;
            teamHasPossession = false;
            teamHasUniquePossession = false;
            oppTeamHasPossession = false;
            oppTeamHasUniquePossession = false;
            hasBestChanceOfPossession = false;
            teamHasBestPossession = false;
            possessionAmount = 0.9f;
            teamPossessionAmount = 1.0f;
            fadingTeamPossessionAmount = 1.0f;
            timeNeededToGetToBall = 100;
            oppTimeNeededToGetToBall = 100;
            hasBestPossession = false;
        }

        protected float OppBetweenBallAndMeDot()
        {
            Player opp = match.GetTeam(Math.Abs(team.GetID() - 1)).GetDesignatedTeamPossessionPlayer();
            Vector3 MeToOpp = (opp.GetPosition() + opp.GetMovement() * 0.1f) - (CastPlayer().GetPosition() + CastPlayer().GetMovement() * 0.1f);
            Vector3 oppToBall = _mentalImage.GetBallPrediction(100).Get2D() - (opp.GetPosition() + opp.GetMovement() * 0.1f);
            float dot = MeToOpp.GetNormalized(0).GetDotProduct(oppToBall.GetNormalized(0));
            return dot;
        }

        protected float CouldWinABallDuelLikeliness()
        {
            float dot = OppBetweenBallAndMeDot() * 0.5f + 0.5f;
            return (1.0f - dot);
        }

        protected virtual void _Preprocess()
        {
            _oppPlayer = match.GetPlayer(match.GetTeam(Math.Abs(team.GetID() - 1)).GetBestPossessionPlayerID());
            _timeNeeded_ms = CastPlayer().GetTimeNeededToGetToBall_ms(); // needed for synced version (original comment)
        }

        protected virtual void _SetInput(Vector3 inputDirection, float inputVelocityFloat) { this.inputDirection = inputDirection; this.inputVelocityFloat = inputVelocityFloat; }

        protected virtual void _KeeperDeflectCommand(PlayerCommandQueue commandQueue, bool onlyPickupAnims = false)
        {
            if (CastPlayer().GetFormationEntry().role != e_PlayerRole.e_PlayerRole_GK) return;
            if (match.GetBall().Predict(400).GetDistance(player.GetPosition()) > ballDistanceOptimizeThreshold + 10.0f) return;
            if (match.GetLastTouchTeamID() == team.GetID() && match.GetLastTouchPlayer() != CastPlayer() && match.GetLastTouchTeamID(e_TouchType.e_TouchType_Intentional_Kicked) == team.GetID()) return;
            if (match.GetBallRetainer() != null) return;
            if (Math.Abs(match.GetBall().Predict(160).y) > 20.05f) return;
            if (match.GetBall().Predict(160).x * -team.GetSide() > -pitchHalfW + 16.4) return;

            PlayerCommand command = new PlayerCommand();
            command.desiredFunctionType = e_FunctionType_Deflect;
            command.useDesiredMovement = false;
            command.useDesiredLookAt = false;
            if (onlyPickupAnims) command.onlyDeflectAnimsThatPickupBall = true;
            commandQueue.Add(command);
        }

        protected virtual void _SetPieceCommand(PlayerCommandQueue commandQueue)
        {
            PlayerCommand command = new PlayerCommand();
            command.desiredFunctionType = e_FunctionType_Movement;
            command.useDesiredMovement = true;
            command.useDesiredLookAt = true;
            command.desiredDirection = CastPlayer().GetDirectionVec();
            command.desiredVelocityFloat = idleVelocity;
            if (match.GetBallRetainer() == player)
            {
                command.desiredLookAt = player.GetPosition() + inputDirection * 10.0f;
            }
            else
            {
                command.desiredLookAt = match.GetBall().Predict(0).Get2D();
            }
            commandQueue.Add(command);
        }

        protected virtual void _BallControlCommand(PlayerCommandQueue commandQueue, bool idleTurnToOpponentGoal = false, bool knockOn = false, bool stickyRunDirection = false, bool keepCurrentBodyDirection = false)
        {
            if (match.GetBall().Predict(200).GetDistance(player.GetPosition()) > ballDistanceOptimizeThreshold) return;
            if (match.GetBallRetainer() != null) return;
            if (!CastPlayer().HasPossession() && !CastPlayer().AllowLastDitch())
            {
                float strictnessInv = 3.0f;
                if (Math.Abs(match.GetBall().GetMovement().z) > 5.0f * strictnessInv) return;
                if ((match.GetBall().GetMovement().Get2D() - CastPlayer().GetMovement()).GetLength() > 5.0f * strictnessInv) return;
            }

            if (match.GetDesignatedPossessionPlayer() == player ||
                (team.GetDesignatedTeamPossessionPlayer() == player && CouldWinABallDuelLikeliness() >= 0.25f))
            {
                PlayerCommand command = new PlayerCommand();
                command.desiredFunctionType = e_FunctionType_BallControl;
                command.useDesiredMovement = true;
                command.desiredDirection = inputDirection;
                if (quantizeDirection) GameUtils.QuantizeDirection(ref command.desiredDirection, GameUtils.GetQuantizedDirectionBias());
                command.desiredVelocityFloat = inputVelocityFloat;
                if (FloatToEnumVelocity(command.desiredVelocityFloat) == e_Velocity_Idle && idleTurnToOpponentGoal)
                {
                    command.desiredDirection = new Vector3(-team.GetSide(), 0, 0);
                }
                if (knockOn) command.modifier |= (int)e_PlayerCommandModifier.e_PlayerCommandModifier_KnockOn;

                if (hasPossession && hasBestPossession && command.desiredVelocityFloat > walkSprintSwitch && CastPlayer().GetFloatVelocity() > dribbleWalkSwitch && stickyRunDirection)
                {
                    float angle = command.desiredDirection.GetAngle2D(CastPlayer().GetDirectionVec());
                    if (Math.Abs(angle) > 0.125f * pi && Math.Abs(angle) < 0.7f * pi)
                    {
                        if (angle > 0) command.desiredDirection = CastPlayer().GetDirectionVec().GetRotated2D(0.125f * pi);
                        if (angle < 0) command.desiredDirection = CastPlayer().GetDirectionVec().GetRotated2D(0.125f * -pi);
                    }
                }

                command.useDesiredLookAt = true;
                if (keepCurrentBodyDirection && (CastPlayer().GetEnumVelocity() == e_Velocity_Walk || CastPlayer().GetEnumVelocity() == e_Velocity_Dribble) && FloatToEnumVelocity(command.desiredVelocityFloat) == e_Velocity_Dribble)
                {
                    command.desiredVelocityFloat = walkVelocity;
                    command.desiredLookAt = CastPlayer().GetPosition() + CastPlayer().GetDirectionVec() * 10.0f;
                }
                else
                {
                    command.desiredLookAt = CastPlayer().GetPosition() + CastPlayer().GetMovement() * 0.2f + command.desiredDirection * 10.0f;
                }
                commandQueue.Add(command);
            }
        }

        protected virtual void _TrapCommand(PlayerCommandQueue commandQueue, bool idleTurnToOpponentGoal = false, bool knockOn = false)
        {
            if (match.GetBall().GetMovement().Get2D().GetLength() < 2.0f) return;
            if (match.GetBall().Predict(200).GetDistance(player.GetPosition()) > ballDistanceOptimizeThreshold) return;
            if (match.GetBallRetainer() != null) return;

            if (!hasPossession && (match.GetDesignatedPossessionPlayer() == player ||
                                   (team.GetDesignatedTeamPossessionPlayer() == player && CastPlayer().GetTimeNeededToGetToBall_optimistic_ms() < 1000 && oppTimeNeededToGetToBall > 400 && !oppTeamHasPossession && CouldWinABallDuelLikeliness() >= 0.5f)))
            {
                PlayerCommand command = new PlayerCommand();
                command.desiredFunctionType = e_FunctionType_Trap;
                command.useDesiredMovement = true;
                command.desiredDirection = inputDirection;
                if (quantizeDirection) GameUtils.QuantizeDirection(ref command.desiredDirection, GameUtils.GetQuantizedDirectionBias());
                command.desiredVelocityFloat = inputVelocityFloat;
                if (CastPlayer().GetFormationEntry().role == e_PlayerRole.e_PlayerRole_GK && !team.IsHumanControlled(player.GetID()))
                {
                    command.desiredDirection = new Vector3(-team.GetSide(), 0, 0);
                    command.desiredVelocityFloat = idleVelocity;
                }
                if (FloatToEnumVelocity(command.desiredVelocityFloat) == e_Velocity_Idle && idleTurnToOpponentGoal)
                {
                    command.desiredDirection = new Vector3(-team.GetSide(), 0, 0);
                }
                if (knockOn)
                {
                    command.modifier |= (int)e_PlayerCommandModifier.e_PlayerCommandModifier_KnockOn;
                }
                command.useDesiredLookAt = true;
                command.desiredLookAt = CastPlayer().GetPosition() + CastPlayer().GetMovement() * 0.3f + command.desiredDirection * 10.0f;
                commandQueue.Add(command);
            }
        }

        protected virtual void _InterfereCommand(PlayerCommandQueue commandQueue, bool byAnyMeans = false)
        {
            if (match.GetBall().Predict(200).GetDistance(player.GetPosition()) > ballDistanceOptimizeThreshold) return;
            if (match.GetBallRetainer() != null) return;

            if (!teamHasBestPossession)
            {
                if (!byAnyMeans)
                {
                    if (CouldWinABallDuelLikeliness() < 0.2f) return;
                }

                PlayerCommand command = new PlayerCommand();
                command.desiredFunctionType = e_FunctionType_Interfere;
                command.useDesiredMovement = true;
                command.strictMovement = e_StrictMovement.e_StrictMovement_True;
                if (byAnyMeans)
                {
                    command.strictMovement = e_StrictMovement.e_StrictMovement_False;
                }
                command.desiredDirection = inputDirection;
                command.desiredVelocityFloat = inputVelocityFloat;
                commandQueue.Add(command);
            }
        }

        protected virtual void _SlidingCommand(PlayerCommandQueue commandQueue)
        {
            if (team.GetHumanGamerCount() != 0) return;
            if (match.GetBallRetainer() != null) return;
            if (CouldWinABallDuelLikeliness() < 0.7f) return;

            if (!teamHasBestPossession && possessionAmount < 0.6f && match.GetDesignatedPossessionPlayer() != player && oppTeamHasPossession)
            {
                Vector3 ballPos = match.GetMentalImage(20).GetBallPrediction(200);
                Vector3 playerPos = player.GetPosition() + player.GetMovement() * (float)0.2;
                Vector3 oppPos = _oppPlayer.GetPosition() + _oppPlayer.GetMovement() * (float)0.2;
                float ballDist = (playerPos - ballPos).GetLength();
                if ((ballDist > 0.7f && ballDist < 1.6f && oppTimeNeededToGetToBall > 260) || (ballDist > 0.6f && ballDist < 1.8f && _oppPlayer.GetCurrentFunctionType() == e_FunctionType_Shot && _oppPlayer.TouchPending()))
                {
                    PlayerCommand command = new PlayerCommand();
                    command.desiredFunctionType = e_FunctionType_Sliding;
                    command.useDesiredMovement = true;
                    command.desiredDirection = ((ballPos.Get2D() + _oppPlayer.GetMovement() * 0.2f) - playerPos).GetNormalized(new Vector3(-team.GetSide(), 0, 0));
                    command.desiredVelocityFloat = sprintVelocity;
                    command.useDesiredLookAt = true;
                    command.desiredLookAt = CastPlayer().GetPosition() + CastPlayer().GetMovement() * 0.1f + command.desiredDirection * 10.0f;
                    commandQueue.Add(command);
                }
            }
        }

        /// <summary>Upper bound of the automatic movement (towards the ball) in _MovementCommand; 1 = the original.</summary>
        protected virtual float MovementAutoBiasCap() { return 1.0f; }

        protected virtual void _MovementCommand(PlayerCommandQueue commandQueue, bool forceMagnet = false, bool extraHaste = false)
        {
            int defaultLookAtTime_ms = 40;

            Vector3 quantizedInputDirection = inputDirection;
            if (quantizeDirection) GameUtils.QuantizeDirection(ref quantizedInputDirection, GameUtils.GetQuantizedDirectionBias());

            PlayerCommand command = new PlayerCommand();
            command.desiredFunctionType = e_FunctionType_Movement;
            command.useDesiredMovement = true;
            command.useDesiredLookAt = true;

            Vector3 manualDirection = quantizedInputDirection;
            float manualVelocityFloat = inputVelocityFloat;

            Vector3 defaultLookDirection = manualDirection;
            float desiredVeloFactor = 1.0f - MathF.Pow(NormalizedClamp(Math.Min(inputVelocityFloat, player.GetFloatVelocity()), idleDribbleSwitch, sprintVelocity), 0.5f) * 0.3f;
            Vector3 focusPos = _mentalImage.GetBallPrediction((uint)defaultLookAtTime_ms).Get2D();
            focusPos += player.GetDirectionVec() * 0.5f; // to keep looking forward if ball is very close
            float toFocusAngle = (focusPos - player.GetPosition()).GetNormalized(manualDirection).GetAngle2D(manualDirection);
            defaultLookDirection = manualDirection.GetRotated2D(toFocusAngle * MathF.Pow(desiredVeloFactor, 0.7f));

            command.desiredDirection = manualDirection;
            command.desiredVelocityFloat = manualVelocityFloat;

            Vector3 autoDirection = command.desiredDirection;
            float autoVelocityFloat = command.desiredVelocityFloat;
            Vector3 autoLookDirection = defaultLookDirection;

            float adaptedPossessionAmount = possessionAmount;

            CastPlayer().SetDesiredTimeToBall_ms(0);

            float autoBias = (float)0.0;

            float inputDirIsOwnHalfFactor = NormalizedClamp(inputDirection.GetDotProduct(new Vector3(team.GetSide(), 0, 0)), -1.0f, 1.0f);

            if (match.GetBallRetainer() == player)
            {
                autoBias = 0.0f;
            }
            else if (forceMagnet ||
                     match.GetDesignatedPossessionPlayer() == player ||
                     ((CastPlayer().GetLastTouchBias(2000) > 0.01f && possessionAmount > 0.5f) && team.GetDesignatedTeamPossessionPlayer() == player) ||
                     ((!oppTeamHasPossession && possessionAmount > 0.5f) && team.GetDesignatedTeamPossessionPlayer() == player) ||
                     (possessionAmount > 0.99f && team.GetDesignatedTeamPossessionPlayer() == player) || // for air balls and such (original)
                     (hasBestPossession && team.GetDesignatedTeamPossessionPlayer() == player))
            {
                if (hasBestPossession)
                {
                    Vector3 autoLookAt = new Vector3(0); // dud
                    CastPlayer().SetDesiredTimeToBall_ms((int)AI_GetBallControlMovement(_mentalImage, CastPlayer(), quantizedInputDirection, inputVelocityFloat, ref autoDirection, ref autoVelocityFloat, ref autoLookAt));
                    autoLookDirection = (autoLookAt - player.GetPosition()).GetNormalized(0);
                    autoBias = 1.0f;
                }
                else
                { // !hasPossession
                    float haste = 0.0f;
                    if (extraHaste || forceMagnet)
                    {
                        haste = 1.0f;
                    }
                    else
                    {
                        float thresholdPossessionAmountForHaste = 1.1f;
                        if (adaptedPossessionAmount < thresholdPossessionAmountForHaste) haste = 1.0f;
                    }

                    Vector3 autoLookAt = new Vector3(0); // dud
                    CastPlayer().SetDesiredTimeToBall_ms((int)AI_GetToBallMovement(match, _mentalImage, CastPlayer(), quantizedInputDirection, inputVelocityFloat, ref autoDirection, ref autoVelocityFloat, ref autoLookAt, haste));
                    autoLookDirection = (autoLookAt - player.GetPosition()).GetNormalized(0);
                    autoBias = 1.0f;

                    if (match.GetDesignatedPossessionPlayer() != player)
                    {
                        float sameDirFactor = 1.0f - clamp(Math.Abs(autoDirection.GetAngle2D(manualDirection)) / pi, 0.0f, 1.0f);
                        sameDirFactor = sameDirFactor * 0.5f + 0.5f; // todo: can't fully trust this (original)

                        autoBias = 0.0f;
                        if (CastPlayer().GetLastTouchBias(2000) > 0.01f)
                        {
                            if (CastPlayer().GetTimeNeededToGetToBall_ms() < 1700) autoBias = MathF.Pow(CastPlayer().GetLastTouchBias(2000), 0.4f) * MathF.Pow(sameDirFactor, 0.5f);
                        }
                        if (!oppTeamHasPossession)
                        {
                            if (team.IsHumanControlled(player.GetID()))
                            {
                                float magnetBias = Math.Max(curve(sameDirFactor, 0.8f), MathF.Pow(GetLastSwitchBias(), 0.5f)); // needed for when we get passed a ball while we are not the designated player (original)
                                magnetBias *= 1.0f - inputDirIsOwnHalfFactor; // if we run for our own half, don't accidentally magnet somewhere
                                autoBias = clamp(MathF.Pow((possessionAmount - 0.5f) * 2.0f, 0.5f) * magnetBias, autoBias, 1.0f);
                            }
                        }

                        if (forceMagnet)
                        {
                            autoBias = 1.0f;
                        }
                    }
                }
            }
            else if (match.GetDesignatedPossessionPlayer().GetTeamID() != team.GetID())
            {
                // defend
                if (team.GetDesignatedTeamPossessionPlayer() == player)
                {
                    PlayerImage oppImage = _mentalImage.GetPlayerImage(_oppPlayer.GetID());
                    Vector3 oppPos = oppImage.position + oppImage.movement * 0.14f + oppImage.directionVec * 0.6f;
                    Vector3 oppToGoalDirection = (new Vector3(pitchHalfW * team.GetSide(), 0, 0) - oppPos).GetNormalized(0);
                    float actionRadius = 5.0f;
                    Vector3 focusPosition = oppPos + (oppToGoalDirection * actionRadius * 0.7f);
                    float actionBias = 1.0f - curve(NormalizedClamp((player.GetPosition() - focusPosition).GetLength(), 0.0f, actionRadius), 0.7f);
                    if (team.IsHumanControlled(player.GetID()))
                        autoBias = actionBias * 0.0f + GetLastSwitchBias() * 0.3f;
                    else
                        autoBias = actionBias * 0.0f; // not sure what would be a proper value here. needs more testing (original)

                    autoBias *= 1.0f - inputDirIsOwnHalfFactor; // if we want to run back to more defensive positions, don't autobias

                    if (autoBias > 0.0f)
                    {
                        float playerOppDistance = (oppPos - player.GetPosition()).GetLength();
                        float manMarkingBias = MathF.Pow(1.0f - curve(NormalizedClamp(playerOppDistance, 0.0f, 7.0f), 0.7f), 1.2f);

                        Vector3 autoDirection_manMarking = oppImage.movement.GetNormalized(inputDirection);
                        float autoVelocityFloat_manMarking = oppImage.velocity;
                        Vector3 autoLookDirection_manMarking = (_mentalImage.GetBallPrediction((uint)defaultLookAtTime_ms).Get2D() - player.GetPosition()).GetNormalized(0);

                        Vector3 huntTarget = oppPos + oppToGoalDirection * playerOppDistance * 0.3f;
                        Vector3 huntMovement = huntTarget - player.GetPosition();
                        Vector3 autoDirection_hunt = huntMovement.GetNormalized(inputDirection);
                        float autoVelocityFloat_hunt = clamp(huntMovement.GetLength() * distanceToVelocityMultiplier, idleVelocity, sprintVelocity);
                        Vector3 autoLookDirection_hunt = (_mentalImage.GetBallPrediction((uint)defaultLookAtTime_ms).Get2D() - player.GetPosition()).GetNormalized(0);

                        autoDirection = (autoDirection_manMarking * manMarkingBias + autoDirection_hunt * (1.0f - manMarkingBias)).GetNormalized(inputDirection);
                        autoVelocityFloat = clamp(autoVelocityFloat_manMarking * manMarkingBias + autoVelocityFloat_hunt * (1.0f - manMarkingBias), idleVelocity, sprintVelocity);
                        autoLookDirection = ((autoLookDirection_manMarking * manMarkingBias + autoLookDirection_hunt * (1.0f - manMarkingBias))).GetNormalized(0);
                    }
                }
            }

            // not in the original: the modern profile lets the stick win over the automatic run to the ball
            float autoBiasCap = MovementAutoBiasCap();
            if (autoBiasCap < 1.0f && !hasBestPossession && match.GetBallRetainer() != player) autoBias = Math.Min(autoBias, autoBiasCap);

            {
                Vector3 autoMovement = autoDirection * autoVelocityFloat;
                Vector3 manualMovement = manualDirection * manualVelocityFloat;
                Vector3 resultingMovement = manualMovement * (float)(1.0 - autoBias) + autoMovement * autoBias;
                command.desiredDirection = resultingMovement.GetNormalized(quantizedInputDirection);
                command.desiredVelocityFloat = clamp(resultingMovement.GetLength(), idleVelocity, sprintVelocity);
                if (command.desiredVelocityFloat < idleDribbleSwitch) command.desiredDirection = autoLookDirection;
                Vector3 resultLookDirection = autoLookDirection;
                command.desiredLookAt = player.GetPosition() + resultLookDirection * 10.0f;
            }

            commandQueue.Add(command);
        }

        protected void _CalculateSituation()
        {
            hasPossession = CastPlayer().HasPossession();
            hasUniquePossession = CastPlayer().HasUniquePossession();
            teamHasPossession = team.HasPossession();
            teamHasUniquePossession = team.HasUniquePossession();
            oppTeamHasPossession = match.GetTeam(Math.Abs(team.GetID() - 1)).HasPossession();
            oppTeamHasUniquePossession = match.GetTeam(Math.Abs(team.GetID() - 1)).HasUniquePossession();
            hasBestChanceOfPossession = team.GetDesignatedTeamPossessionPlayer() == player;
            teamHasBestPossession = match.GetBestPossessionTeamID() == team.GetID();
            possessionAmount = (float)(match.GetTeam(Math.Abs(team.GetID() - 1)).GetTimeNeededToGetToBall_ms() + 200) / (float)(_timeNeeded_ms + 200);
            teamPossessionAmount = team.GetTeamPossessionAmount();
            fadingTeamPossessionAmount = team.GetFadingTeamPossessionAmount();
            if (hasBestChanceOfPossession)
            {
                float distanceBias = MathF.Pow(NormalizedClamp((match.GetBall().Predict(300).Get2D() - player.GetPosition()).GetLength(), 2.0f, 14.0f), 2.0f);
                fadingTeamPossessionAmount = fadingTeamPossessionAmount * distanceBias + teamPossessionAmount * (1.0f - distanceBias);
            }
            timeNeededToGetToBall = (int)_timeNeeded_ms;
            oppTimeNeededToGetToBall = match.GetTeam(Math.Abs(team.GetID() - 1)).GetTimeNeededToGetToBall_ms();
            hasBestPossession = hasPossession && possessionAmount >= 1.0f;
        }
    }
}
