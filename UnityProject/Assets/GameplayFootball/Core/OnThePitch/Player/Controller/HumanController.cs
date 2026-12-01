// Port of src/onthepitch/player/controller/humancontroller.{hpp,cpp}: a player controlled by a human input device.
// Original: written by bastiaan konings schuiling 2008 - 2015, public domain.

using System;
using GameplayFootball.Blunted;
using static GameplayFootball.Blunted.BluntMath;
using static GameplayFootball.GameDefines;
using static GameplayFootball.AIfunctions;
using static GameplayFootball.e_ButtonFunction;
using static GameplayFootball.e_FunctionType;
using Vector3 = GameplayFootball.Blunted.Vector3;

namespace GameplayFootball
{
    public sealed class HumanController : PlayerController
    {
        IHIDevice hid;

        // set when a contextual button (example: pass/defend button) is pressed
        // once this is set and the button stays pressed, it stays the same
        // 0: undefined, 1: off-the-ball button active, 2: on-the-ball button active/action queued
        int actionMode;

        e_ButtonFunction actionButton;
        int actionBufferTime_ms;
        int gauge_ms;

        // stuff to keep track of analog stick (or keys even) so that we can use a direction once it's been pointed in
        // for a while, instead of directly
        Vector3 previousDirection;
        Vector3 steadyDirection;
        int lastSteadyDirectionSnapshotTime_ms;

        // not in the original (modern profile): the last stick direction that was pushed, for aiming a pass or shot
        // released just after the stick was let go
        Vector3 lastAimDirection = new Vector3(0, -1, 0);
        ulong lastAimTime_ms;
        bool hasAim;

        public HumanController(Match match, IHIDevice hid) : base(match)
        {
            this.hid = hid;
            Reset();
        }

        public IHIDevice GetHIDevice() { return hid; }
        public int GetActionMode() { return actionMode; }

        // not in the original: for the power bar of the user interface
        /// <summary>The pass / shot button being charged (only meaningful while GetActionMode() == 2).</summary>
        public e_ButtonFunction GetActionButton() { return actionButton; }
        /// <summary>0..1: how full the power bar is (the same factor the pass / shot power is computed from).</summary>
        public float GetGaugeFactor()
        {
            if (actionMode != 2) return 0.0f;
            const int baseTime_ms = 60;
            return clamp((gauge_ms - baseTime_ms) * (1.0f / (float)(1000 - baseTime_ms)), 0.0f, 1.0f);
        }

        GameplayProfile Profile => match.GetGameplayProfile();

        /// <summary>The direction to aim a pass / shot with: the stick, or (modern profile) the direction it was
        /// pushed in during the last AimMemory_ms when it has just been let go.</summary>
        Vector3 AimDirection(Vector3 fallback)
        {
            GameplayProfile profile = Profile;
            if (!profile.IsModern || profile.AimMemory_ms <= 0) return fallback;
            if (hid.GetDirection().GetLength() >= profile.StickDeadzone) return fallback;
            if (hasAim && unchecked(match.GetActualTime_ms() - lastAimTime_ms) <= (ulong)profile.AimMemory_ms) return lastAimDirection;
            return fallback;
        }

        public override void SetPlayer(PlayerBase player)
        {
            lastSwitchTime_ms = match.GetActualTime_ms();
            base.SetPlayer(player);
        }

        public override void RequestCommand(PlayerCommandQueue commandQueue)
        {
            CastPlayer().SetDesiredTimeToBall_ms(0);

            _Preprocess(); // calculate some variables

            // human input

            Vector3 rawInputDirection = new Vector3();
            float rawInputVelocityFloat = 0;
            _GetHidInput(ref rawInputDirection, ref rawInputVelocityFloat);
            _SetInput(rawInputDirection, rawInputVelocityFloat);

            // clear buffer?

            e_FunctionType functionType = CastPlayer().GetCurrentFunctionType();
            if (actionMode == 2 &&
                (functionType == e_FunctionType_ShortPass ||
                 functionType == e_FunctionType_LongPass ||
                 functionType == e_FunctionType_HighPass ||
                 functionType == e_FunctionType_Shot) && !CastPlayer().TouchPending())
            {
                actionMode = 0;
                gauge_ms = 0;
                actionBufferTime_ms = 0;
            }

            if (actionMode == 1 &&
                (functionType == e_FunctionType_Sliding ||
                 functionType == e_FunctionType_Interfere) && !CastPlayer().TouchPending())
            {
                actionMode = 0;
                gauge_ms = 0;
                actionBufferTime_ms = 0;
            }

            // cancels

            // shot cancel
            if (actionMode == 2 && actionButton == e_ButtonFunction_Shot && hid.GetButton(e_ButtonFunction_ShortPass) && !match.IsInSetPiece())
            {
                actionMode = 0;
                gauge_ms = 0;
                actionBufferTime_ms = 0;
            }

            // high pass cancel
            if (actionMode == 2 && actionButton == e_ButtonFunction_HighPass && hid.GetButton(e_ButtonFunction_ShortPass) && !match.IsInSetPiece())
            {
                actionMode = 0;
                gauge_ms = 0;
                actionBufferTime_ms = 0;
            }

            // cancel action buffer
            if (actionMode == 2 && !match.IsInSetPiece() &&
                (actionBufferTime_ms > 2000 ||
                 CastPlayer().GetTimeNeededToGetToBall_ms() > CastPlayer().GetTimeNeededToGetToBall_previous_ms() + 700 ||
                 (CastPlayer().GetCurrentFunctionType() == e_FunctionType_Interfere)))
            {
                actionMode = 0;
                gauge_ms = 0;
                actionBufferTime_ms = 0;
            }

            // cancel pressure and such
            if (actionMode == 1 && actionBufferTime_ms > 1000)
            {
                actionMode = 0;
                gauge_ms = 0;
                actionBufferTime_ms = 0;
            }

            // execute buffer?

            if (actionMode == 2)
            {
                if (!hid.GetButton(actionButton) ||
                    (hid.GetButton(actionButton) && gauge_ms > 500) || // allow anim to kick in before queue is complete (before button is released), it will usually touch ball after the remaining time anyway, so we still have time to add more power, yet still respond as fast as possible
                    (!CastPlayer().HasPossession() && !match.IsInSetPiece() && actionBufferTime_ms > 0))
                {
                    int baseTime_ms = 60; // substract a little because we can't really press a button shorter than this
                    float gaugeFactor = (gauge_ms - baseTime_ms) * (1.0f / (float)(1000 - baseTime_ms));
                    gaugeFactor = clamp(gaugeFactor, 0.0f, 1.0f);

                    // action button released!

                    // force set piece methods
                    if (match.IsInSetPiece() && team.GetController().GetPieceTaker() == player && team.GetController().GetSetPieceType() == e_SetPiece.e_SetPiece_KickOff)
                    {
                        PlayerCommand command = new PlayerCommand();

                        command.desiredFunctionType = e_FunctionType_ShortPass;
                        command.touchInfo.autoDirectionBias = 1.0f;
                        command.touchInfo.autoPowerBias = 1.0f;
                        command.touchInfo.inputDirection = player.GetDirectionVec(); // dud
                        command.touchInfo.inputPower = 0.1f; // dud

                        Vector3 desiredTargetPosition = player.GetPosition() + player.GetDirectionVec() * 1.0f;
                        command.touchInfo.forcedTargetPlayer = AI_GetClosestPlayer(team, desiredTargetPosition, false, CastPlayer());

                        AI_GetPass(CastPlayer(), command.desiredFunctionType, command.touchInfo.inputDirection, command.touchInfo.inputPower, command.touchInfo.autoDirectionBias, command.touchInfo.autoPowerBias, ref command.touchInfo.desiredDirection, ref command.touchInfo.desiredPower, ref command.touchInfo.targetPlayer, command.touchInfo.forcedTargetPlayer);

                        commandQueue.Add(command);
                    }
                    else if (actionButton == e_ButtonFunction_ShortPass)
                    {
                        PlayerCommand command = new PlayerCommand();
                        command.desiredFunctionType = e_FunctionType_ShortPass;
                        command.useDesiredMovement = false;
                        command.useDesiredLookAt = false;

                        float inputPower = clamp(MathF.Pow(gaugeFactor, 0.7f), 0.01f, 1.0f);
                        command.touchInfo.inputDirection = AimDirection(inputDirection);
                        command.touchInfo.inputPower = inputPower;
                        command.touchInfo.autoDirectionBias = Profile.Assist(Profile.ShortPassAutoDirection, "gameplay_shortpass_autodirection", _default_ShortPass_AutoDirection);
                        command.touchInfo.autoPowerBias = Profile.Assist(Profile.ShortPassAutoPower, "gameplay_shortpass_autopower", _default_ShortPass_AutoPower);
                        AI_GetPass(CastPlayer(), command.desiredFunctionType, command.touchInfo.inputDirection, command.touchInfo.inputPower, command.touchInfo.autoDirectionBias, command.touchInfo.autoPowerBias, ref command.touchInfo.desiredDirection, ref command.touchInfo.desiredPower, ref command.touchInfo.targetPlayer);

                        commandQueue.Add(command);
                    }
                    else if (actionButton == e_ButtonFunction_LongPass)
                    {
                        PlayerCommand command = new PlayerCommand();
                        command.desiredFunctionType = e_FunctionType_LongPass;
                        command.useDesiredMovement = false;
                        command.useDesiredLookAt = false;

                        float inputPower = clamp(MathF.Pow(gaugeFactor, 0.65f), 0.01f, 1.0f);
                        command.touchInfo.inputDirection = AimDirection(inputDirection);
                        command.touchInfo.inputPower = inputPower;
                        command.touchInfo.autoDirectionBias = Profile.Assist(Profile.ThroughPassAutoDirection, "gameplay_throughpass_autodirection", _default_ThroughPass_AutoDirection);
                        command.touchInfo.autoPowerBias = Profile.Assist(Profile.ThroughPassAutoPower, "gameplay_throughpass_autopower", _default_ThroughPass_AutoPower);
                        AI_GetPass(CastPlayer(), command.desiredFunctionType, command.touchInfo.inputDirection, command.touchInfo.inputPower, command.touchInfo.autoDirectionBias, command.touchInfo.autoPowerBias, ref command.touchInfo.desiredDirection, ref command.touchInfo.desiredPower, ref command.touchInfo.targetPlayer);

                        commandQueue.Add(command);
                    }
                    else if (actionButton == e_ButtonFunction_HighPass)
                    {
                        PlayerCommand command = new PlayerCommand();
                        command.desiredFunctionType = e_FunctionType_HighPass;
                        command.useDesiredMovement = false;
                        command.useDesiredLookAt = false;

                        float inputPower = clamp(MathF.Pow(gaugeFactor, 0.55f), 0.01f, 1.0f);
                        command.touchInfo.inputDirection = AimDirection(inputDirection);
                        command.touchInfo.inputPower = inputPower;
                        command.touchInfo.autoDirectionBias = Profile.Assist(Profile.HighPassAutoDirection, "gameplay_highpass_autodirection", _default_HighPass_AutoDirection);
                        command.touchInfo.autoPowerBias = Profile.Assist(Profile.HighPassAutoPower, "gameplay_highpass_autopower", _default_HighPass_AutoPower);
                        AI_GetPass(CastPlayer(), command.desiredFunctionType, command.touchInfo.inputDirection, command.touchInfo.inputPower, command.touchInfo.autoDirectionBias, command.touchInfo.autoPowerBias, ref command.touchInfo.desiredDirection, ref command.touchInfo.desiredPower, ref command.touchInfo.targetPlayer);

                        commandQueue.Add(command);
                    }
                    else if (actionButton == e_ButtonFunction_Shot)
                    {
                        PlayerCommand command = new PlayerCommand();
                        command.desiredFunctionType = e_FunctionType_Shot;
                        command.useDesiredMovement = false;
                        command.useDesiredLookAt = false;
                        command.desiredVelocityFloat = inputVelocityFloat; // this is so we can use sprint/dribble buttons as shot modifiers
                        command.touchInfo.inputDirection = AimDirection(inputDirection);
                        command.touchInfo.autoDirectionBias = Profile.Assist(Profile.ShotAutoDirection, "gameplay_shot_autodirection", _default_Shot_AutoDirection);
                        if (GetHIDevice().GetDeviceType() == e_HIDeviceType.e_HIDeviceType_Keyboard) command.touchInfo.autoDirectionBias = 1.0f;
                        command.touchInfo.desiredDirection = AI_GetShotDirection(CastPlayer(), command.touchInfo.inputDirection, command.touchInfo.autoDirectionBias);
                        command.touchInfo.desiredPower = clamp(MathF.Pow(gaugeFactor, 0.6f), 0.01f, 1.0f);

                        commandQueue.Add(command);
                    }
                }
            }
            else if (actionMode == 1)
            {
                if (hid.GetButton(actionButton))
                {
                    if (actionButton == e_ButtonFunction_Sliding)
                    {
                        PlayerCommand command = new PlayerCommand();
                        command.desiredFunctionType = e_FunctionType_Sliding;
                        command.useDesiredMovement = true;
                        command.desiredDirection = inputDirection;
                        command.desiredVelocityFloat = inputVelocityFloat;
                        command.useDesiredLookAt = true;
                        command.desiredLookAt = CastPlayer().GetPosition() + CastPlayer().GetMovement() * 0.1f + command.desiredDirection * 10.0f;
                        commandQueue.Add(command);
                    }

                    if (actionButton == e_ButtonFunction_TeamPressure)
                    {
                        team.GetController().ApplyTeamPressure();
                    }

                    if (actionButton == e_ButtonFunction_KeeperRush)
                    {
                        team.GetController().ApplyKeeperRush();
                    }
                }
                else
                {
                    // action button released!
                    actionMode = 0;
                }
            }

            // set piece?
            if ((match.IsInSetPiece() && team.GetController().GetPieceTaker() == player && (actionMode != 2 || (actionMode == 2 && hid.GetButton(actionButton)) || match.GetBallRetainer() == player)) ||
                (match.IsInSetPiece() && team.GetController().GetPieceTaker() != player && match.GetBallRetainer() == null))
            {
                _SetPieceCommand(commandQueue);
                return;
            }

            // delay direction input until we have chosen a steady direction.
            // this is because humans can only move an analog stick so fast, and we don't want requeues to happen
            // mid-analogstick-movement.
            Vector3 inputDirectionSaveNonsteady = inputDirection;
            inputDirection = steadyDirection;

            if (match.IsInPlay() && !match.IsInSetPiece())
            {
                bool idleTurnToOpponentGoal = false;
                bool knockOn = false;
                if (hid.GetButton(e_ButtonFunction_Dribble)) idleTurnToOpponentGoal = true;
                if (hid.GetButton(e_ButtonFunction_Dribble) && hid.GetButton(e_ButtonFunction_Sprint)) knockOn = true;

                // special adapted input for ballcontrol and trap, when we have shoot/pass buffers
                Vector3 inputDirectionSave2 = inputDirection;
                float inputVelocitySave2 = inputVelocityFloat;
                if (actionMode == 2)
                {
                    float dot = CastPlayer().GetDirectionVec().GetDotProduct(inputDirection) * 0.5f + 0.5f; // todo: test
                    if (CastPlayer().GetEnumVelocity() != e_Velocity.e_Velocity_Idle)
                    {
                        inputDirection = (CastPlayer().GetDirectionVec() * 1.0f + inputDirection * 0.0f).GetNormalized(inputDirection); // want inputdirection to be biggest, so we won't stubbornly fail to do 180s
                    }
                    dot = MathF.Pow(dot, 1.5f); // prefer braking, even on slight angles
                    dot = dot * 0.8f + 0.2f;
                    dot *= 0.9f; // else, <=walk-anims may never work (backheels and such)
                    inputVelocityFloat = CastPlayer().GetFloatVelocity() * dot;
                }

                // ball control?
                bool keepCurrentBodyDirection = false;
                _BallControlCommand(commandQueue, idleTurnToOpponentGoal, knockOn, true, keepCurrentBodyDirection);

                // trap?
                _TrapCommand(commandQueue, idleTurnToOpponentGoal, knockOn);

                // reload original input
                if (actionMode == 2)
                {
                    inputDirection = inputDirectionSave2;
                    inputVelocityFloat = inputVelocitySave2;
                }

                // interfere?
                bool byAnyMeans = false;
                if (hid.GetButton(e_ButtonFunction_Pressure)) byAnyMeans = true;
                _InterfereCommand(commandQueue, byAnyMeans);
            }

            // movement
            bool forceMagnet = false;
            bool extraHaste = false;
            if (actionMode != 2 && hid.GetButton(e_ButtonFunction_Pressure))
            {
                forceMagnet = true;
                extraHaste = true;
            }
            if (actionMode == 2)
            {
                forceMagnet = true;
                extraHaste = true;
            }
            _MovementCommand(commandQueue, forceMagnet, extraHaste);

            if (commandQueue.Count > 0)
            {
                PlayerCommand command = commandQueue[commandQueue.Count - 1];
                System.Diagnostics.Debug.Assert(command.desiredFunctionType == e_FunctionType_Movement); // make sure this is the movement command (is probably guaranteed, check out _MovementCommand)

                // super cancel
                if (hid.GetButton(e_ButtonFunction_Dribble) && hid.GetButton(e_ButtonFunction_Sprint))
                {
                    if (!hasBestPossession)
                    {
                        command.desiredDirection = inputDirection;
                        command.desiredVelocityFloat = inputVelocityFloat;
                    }
                }
            }

            // reload original input
            inputDirection = inputDirectionSaveNonsteady;
        }

        public override void Process()
        {
            // just doesn't work so well (fixes the 'humans can't change stick pos instantly' problem, but introduces too
            // much lag). maybe revisit/update later (original comment)
            bool enableSteadyDirectionSystem = false;

            base.Process();

            Vector3 currentDirection = new Vector3();
            float dud = 0;
            _GetHidInput(ref currentDirection, ref dud);
            float angle = MathF.Abs(currentDirection.GetAngle2D(previousDirection));
            previousDirection = currentDirection;

            if (Profile.IsModern)
            {
                Vector3 stick = hid.GetDirection();
                if (stick.GetLength() >= Profile.StickDeadzone)
                {
                    lastAimDirection = stick.GetNormalized(lastAimDirection);
                    lastAimTime_ms = match.GetActualTime_ms();
                    hasAim = true;
                }
            }

            // only set steadydirection if angle is small (= human probably reaching his intended direction)
            // or very large (= maybe the stick has been in deadzone space; humans can't move this fast)
            if (enableSteadyDirectionSystem)
            {
                if (angle < 0.01f * pi || angle > 0.65f * pi || unchecked(match.GetActualTime_ms() - (ulong)lastSteadyDirectionSnapshotTime_ms) > 100)
                {
                    steadyDirection = currentDirection;
                    lastSteadyDirectionSnapshotTime_ms = unchecked((int)match.GetActualTime_ms());
                }
            }
            else
            {
                steadyDirection = currentDirection;
                lastSteadyDirectionSnapshotTime_ms = unchecked((int)match.GetActualTime_ms());
            }

            _CalculateSituation();

            // action?

            if (actionMode == 0 && (!match.IsInSetPiece() || team.GetController().GetPieceTaker() == player))
            {
                // what is the context: do we want defend buttons or pass/shot buttons?
                float possessionContext = possessionAmount - 1.0f;
                if (match.GetDesignatedPossessionPlayer() == player)
                {
                    possessionContext = 1.0f; // new (keeper was allowed doing slidings before free kick sometimes lol, sign something was wrong)
                }
                else
                {
                    // in situations where we aren't the designated player, we sometimes still want to do ball stuff,
                    // because we could try to extend our leg to pass, for example
                    if (hid.GetButton(e_ButtonFunction_ShortPass)) possessionContext += 0.15f;
                    if (hid.GetButton(e_ButtonFunction_LongPass)) possessionContext += 0.15f;
                    if (hid.GetButton(e_ButtonFunction_Shot)) possessionContext += 0.15f;

                    if (hid.GetButton(e_ButtonFunction_Pressure)) possessionContext -= 0.15f;
                    if (hid.GetButton(e_ButtonFunction_Sliding)) possessionContext -= 0.15f;
                    if (hid.GetButton(e_ButtonFunction_TeamPressure)) possessionContext -= 0.15f;

                    if (match.GetBall().Predict(0).z > 1.5f) possessionContext += 0.2f;
                }

                if (possessionContext < 0.0f)
                {
                    bool allowPressure = true;
                    bool allowSliding = true;
                    bool allowTeamPressure = true;
                    bool allowKeeperRush = true;

                    if (match.IsInSetPiece())
                    {
                        allowPressure = false;
                        allowSliding = false;
                        allowTeamPressure = false;
                        allowKeeperRush = false;
                    }

                    if (hid.GetButton(e_ButtonFunction_Pressure) && !hid.GetPreviousButtonState(e_ButtonFunction_Pressure) && allowPressure)
                    {
                        actionMode = 1;
                        actionButton = e_ButtonFunction_Pressure;
                    }

                    if (hid.GetButton(e_ButtonFunction_Sliding) && !hid.GetPreviousButtonState(e_ButtonFunction_Sliding) && allowSliding)
                    { // we don't want high passes to turn into slidings
                        actionMode = 1;
                        actionButton = e_ButtonFunction_Sliding;
                    }

                    if (hid.GetButton(e_ButtonFunction_TeamPressure) && !hid.GetPreviousButtonState(e_ButtonFunction_TeamPressure) && allowTeamPressure)
                    {
                        actionMode = 1;
                        actionButton = e_ButtonFunction_TeamPressure;
                    }

                    if (hid.GetButton(e_ButtonFunction_KeeperRush) && !hid.GetPreviousButtonState(e_ButtonFunction_KeeperRush) && allowKeeperRush)
                    {
                        actionMode = 1;
                        actionButton = e_ButtonFunction_KeeperRush;
                    }
                }
                else
                {
                    bool allowShortPass = true;
                    bool allowLongPass = true;
                    bool allowHighPass = true;
                    bool allowShot = true;

                    if (team.GetController().GetPieceTaker() == player && team.GetController().GetSetPieceType() == e_SetPiece.e_SetPiece_ThrowIn)
                    {
                        allowHighPass = false;
                        allowShot = false;
                    }

                    if (hid.GetButton(e_ButtonFunction_ShortPass) && !hid.GetPreviousButtonState(e_ButtonFunction_ShortPass) && allowShortPass)
                    {
                        actionMode = 2;
                        actionButton = e_ButtonFunction_ShortPass;
                    }

                    if (hid.GetButton(e_ButtonFunction_LongPass) && !hid.GetPreviousButtonState(e_ButtonFunction_LongPass) && allowLongPass)
                    {
                        actionMode = 2;
                        actionButton = e_ButtonFunction_LongPass;
                    }

                    if (hid.GetButton(e_ButtonFunction_HighPass) && !hid.GetPreviousButtonState(e_ButtonFunction_HighPass) && allowHighPass)
                    {
                        actionMode = 2;
                        actionButton = e_ButtonFunction_HighPass;
                    }

                    if (hid.GetButton(e_ButtonFunction_Shot) && !hid.GetPreviousButtonState(e_ButtonFunction_Shot) && allowShot)
                    {
                        actionMode = 2;
                        actionButton = e_ButtonFunction_Shot;
                    }
                }
            }

            if (actionMode == 2)
            {
                if (hid.GetButton(actionButton))
                {
                    gauge_ms += 10;
                    gauge_ms = (int)clamp(gauge_ms, 10, 1000);
                    actionBufferTime_ms = 0;
                }
                else
                {
                    // button released, stay in this actionMode until actionBufferTime_ms becomes too big
                    actionBufferTime_ms += 10;
                }
            }

            if (hid.GetButton(e_ButtonFunction_Switch) && hasPossession) team.GetController().ApplyAttackingRun();
        }

        protected override float MovementAutoBiasCap()
        {
            GameplayProfile profile = Profile;
            if (!profile.IsModern) return 1.0f;
            if (actionMode == 2) return 1.0f;                                 // a pass / shot is queued: go and kick the ball (the stick aims)
            if (hid.GetButton(e_ButtonFunction_Pressure)) return 1.0f;        // pressing: chase on purpose
            if (hid.GetDirection().GetLength() < profile.StickDeadzone) return 1.0f; // stick released: meet the ball (auto receive)
            return profile.MovementAssist;
        }

        public override Vector3 GetDirection()
        {
            Vector3 direction = CastPlayer().GetDirectionVec();
            if (Profile.IsModern)
            {
                // the analog stick reports its deflection: below the dead zone it counts as released
                Vector3 stick = hid.GetDirection();
                if (stick.GetLength() < Profile.StickDeadzone) return AimDirection(direction);
                return stick.GetNormalized(direction);
            }
            return hid.GetDirection().GetNormalized(direction);
        }

        public override float GetFloatVelocity()
        {
            Vector3 rawInputDirection = new Vector3();
            float rawInputVelocityFloat = 0;
            _GetHidInput(ref rawInputDirection, ref rawInputVelocityFloat);
            return rawInputVelocityFloat;
        }

        public override int GetReactionTime_ms()
        {
            return IControllerReactionTime_ms(); // already have human reaction time to contend with
        }

        public override void Reset()
        {
            actionMode = 0;
            gauge_ms = 0;
            actionButton = e_ButtonFunction_ShortPass;
            actionBufferTime_ms = 0;

            lastSwitchTime_ms = unchecked((ulong)-10000L);
            lastSwitchTimeDuration_ms = 300;

            lastSteadyDirectionSnapshotTime_ms = 0;
            steadyDirection = new Vector3(0, -1, 0);
            previousDirection = new Vector3(0, -1, 0);

            fadingTeamPossessionAmount = 1.0f;
        }

        void _GetHidInput(ref Vector3 rawInputDirection, ref float rawInputVelocityFloat)
        {
            rawInputDirection = hid.GetDirection();

            GameplayProfile profile = Profile;
            float deflection = rawInputDirection.GetLength();
            if (profile.IsModern ? deflection < profile.StickDeadzone : deflection < analogStickDeadzone)
            {
                rawInputDirection = CastPlayer().GetDirectionVec();
                rawInputVelocityFloat = idleVelocity;
            }
            else
            {
                if (hid.GetButton(e_ButtonFunction_Sprint)) rawInputVelocityFloat = sprintVelocity;
                else if (hid.GetButton(e_ButtonFunction_Dribble)) rawInputVelocityFloat = dribbleVelocity;
                else if (hid.GetButton(e_ButtonFunction_Switch) && match.GetDesignatedPossessionPlayer() == CastPlayer()) rawInputVelocityFloat = idleVelocity;
                else if (profile.IsModern && profile.AnalogSlowThreshold > 0.0f && deflection < profile.AnalogSlowThreshold) rawInputVelocityFloat = dribbleVelocity; // half pushed stick (not in the original)
                else rawInputVelocityFloat = walkVelocity;
                rawInputDirection.Normalize(); // hid should do this, but still
            }

            if (GetLastSwitchBias() > 0.0f)
            {
                float switchInfluence = 0.5f;
                float switchBias = MathF.Pow(GetLastSwitchBias(), 0.7f);
                Vector3 currentMovement = player.GetDirectionVec() * player.GetFloatVelocity();
                Vector3 manualMovement = rawInputDirection * rawInputVelocityFloat;
                Vector3 resultMovement = currentMovement * switchBias * switchInfluence +
                                         manualMovement * (1.0f - switchBias * switchInfluence);
                rawInputDirection = resultMovement.GetNormalized(rawInputDirection);
                rawInputVelocityFloat = resultMovement.GetLength();
            }
        }
    }
}
