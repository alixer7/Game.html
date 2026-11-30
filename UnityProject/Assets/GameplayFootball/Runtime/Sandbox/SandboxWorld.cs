// The phase-3 sandbox world: minimal stand-ins for Match / Team / Player / controller around the REAL Humanoid and
// Ball (the real classes come in phases 4-5). Plain C# (no UnityEngine) so it is smoke-tested by tests/Core.Tests.
// Used by HumanoidSandbox (Unity).

using System;
using System.Collections.Generic;
using GameplayFootball.Blunted;
using static GameplayFootball.GameDefines;
using static GameplayFootball.e_FunctionType;
using BVector3 = GameplayFootball.Blunted.Vector3;
using BAnimation = GameplayFootball.Blunted.Animation;

namespace GameplayFootball.Runtime.Sandbox
{
    // ============================================================================================ sandbox world
    // Minimal stand-ins for Match / Team / Player (phase 4-5 replaces them with the real classes).

    public sealed class SandboxController : IHumanoidController
    {
        public float lastDesiredVelocity;
        public BVector3 GetDirection() { return new BVector3(0, -1, 0); }
        public float GetFloatVelocity() { return lastDesiredVelocity; }
        public int GetReactionTime_ms() { return 50; } // IController: 80 - reaction * 40
    }

    public sealed class SandboxTeam : IHumanoidTeam
    {
        readonly SandboxMatch match;
        readonly int id, side;
        public IHumanoidPlayer lastTouchPlayer, designatedPlayer;
        public int bestPossessionPlayerID;
        public SandboxTeam(SandboxMatch match, int id, int side) { this.match = match; this.id = id; this.side = side; }
        public int GetID() { return id; }
        public int GetSide() { return side; }
        public IHumanoidMatch GetMatch() { return match; }
        public void SetLastTouchPlayer(IHumanoidPlayer player, e_TouchType touchType = e_TouchType.e_TouchType_Intentional_Kicked)
        {
            lastTouchPlayer = player;
            ((SandboxPlayer)player).lastTouchTime_ms = match.actualTime_ms;
            ((SandboxPlayer)player).lastTouchType = touchType;
            match.lastTouchTeamID = id;
        }
        public IHumanoidPlayer GetLastTouchPlayer() { return lastTouchPlayer; }
        public float GetLastTouchBias(int decay_ms, ulong time_ms = 0) { return lastTouchPlayer != null ? lastTouchPlayer.GetLastTouchBias(decay_ms, time_ms) : 0; }
        public void SelectPlayer(IHumanoidPlayer player) { }
        public float GetTeamPossessionAmount() { return 1.0f; }
        public IHumanoidPlayer GetDesignatedTeamPossessionPlayer() { return designatedPlayer; }
        public int GetBestPossessionPlayerID() { return bestPossessionPlayerID; }
    }

    public sealed class SandboxPlayer : IHumanoidPlayer
    {
        readonly SandboxMatch match;
        readonly SandboxTeam team;
        readonly int id;
        public Humanoid humanoid;
        public BVector3 fixedPosition;
        public readonly SandboxController controller = new SandboxController();
        public ulong lastTouchTime_ms;
        public e_TouchType lastTouchType = e_TouchType.e_TouchType_None;
        bool controlledBallCollision;

        // input (set by the sandbox UI)
        public BVector3 inputDirection = new BVector3(1, 0, 0);
        public float inputMagnitude;
        public bool sprint;
        public bool autoChase = true;
        public e_FunctionType requestedAction = e_FunctionType_None;

        public SandboxPlayer(SandboxMatch match, SandboxTeam team, int id) { this.match = match; this.team = team; this.id = id; }

        public int GetID() { return id; }
        public IHumanoidTeam GetTeam() { return team; }
        public float GetPlayerHeight() { return 1.85f; }
        public float GetStat(string name) { return 0.7f; }
        public float GetMaxVelocity() { return sprintVelocity * 1.04f; }
        public bool GetDebug() { return false; }
        public IHumanoidController GetController() { return controller; }
        public IHumanoidController GetExternalController() { return null; }
        public BVector3 GetPosition() { return humanoid != null ? humanoid.GetPosition() : fixedPosition; }
        public BVector3 GetMovement() { return humanoid != null ? humanoid.GetMovement() : new BVector3(0); }
        public BVector3 GetDirectionVec() { return humanoid != null ? humanoid.GetDirectionVec() : new BVector3(1, 0, 0); }
        public BVector3 GetBodyDirectionVec() { return humanoid != null ? humanoid.GetBodyDirectionVec() : new BVector3(1, 0, 0); }

        /// <summary>PlayerBase::GetLastTouchBias (original)</summary>
        public float GetLastTouchBias(int decay_ms, ulong time_ms = 0)
        {
            ulong adaptedTime_ms = time_ms;
            if (time_ms == 0) adaptedTime_ms = match.actualTime_ms;
            if (decay_ms > 0) return 1.0f - BluntMath.clamp(unchecked(adaptedTime_ms - lastTouchTime_ms) / (float)decay_ms, 0.0f, 1.0f);
            return 0.0f;
        }
        public ulong GetLastTouchTime_ms() { return lastTouchTime_ms; }
        public e_TouchType GetLastTouchType() { return lastTouchType; }

        public bool HasPossession()
        {
            BVector3 ball = match.ball.Predict(0);
            return (ball.Get2D() - GetPosition()).GetLength() < 1.5f && ball.z < 1.5f;
        }
        public bool AllowLastDitch(bool includingPossessionAmount = true) { return false; }
        public void UpdatePossessionStats(bool onInterval = true) { }
        public float GetClosestOpponentDistance() { return (match.players[1].GetPosition() - GetPosition()).GetLength(); }
        public FormationEntry GetFormationEntry() { return new FormationEntry { role = e_PlayerRole.e_PlayerRole_CM }; }
        public int GetTimeNeededToGetToBall_ms() { return (int)((match.ball.Predict(0).Get2D() - GetPosition()).GetLength() / sprintVelocity * 1000.0f); }
        public int GetTimeNeededToGetToBall_optimistic_ms() { return GetTimeNeededToGetToBall_ms(); }
        public int GetDesiredTimeToBall_ms() { return GetTimeNeededToGetToBall_ms(); }
        public void TriggerControlledBallCollision() { controlledBallCollision = true; }
        public bool IsControlledBallCollisionTriggered() { return controlledBallCollision; }
        public void ResetControlledBallCollisionTrigger() { controlledBallCollision = false; }

        static PlayerCommand Command(e_FunctionType type, BVector3 pos, BVector3 dir, float velocity)
        {
            PlayerCommand command = new PlayerCommand();
            command.desiredFunctionType = type;
            command.useDesiredMovement = true;
            command.desiredDirection = dir;
            command.desiredVelocityFloat = velocity;
            command.useDesiredLookAt = true;
            command.desiredLookAt = pos + dir * 10.0f;
            return command;
        }

        /// <summary>The sandbox 'controller': joystick movement, dribbling when the ball is close, traps, requested actions.</summary>
        public void RequestCommand(PlayerCommandQueue commandQueue)
        {
            BVector3 pos = GetPosition();
            BVector3 ball = match.ball.Predict(0);
            BVector3 toBall = ball.Get2D() - pos;
            float ballDistance = toBall.GetLength();
            BVector3 ballMovement = match.ball.GetMovement().Get2D();
            BVector3 facing = GetDirectionVec().Get2D().GetNormalized(new BVector3(1, 0, 0));
            bool hasInput = inputMagnitude > 0.2f;
            BVector3 moveDir = hasInput ? inputDirection : facing;
            float velocity = !hasInput ? idleVelocity : (sprint ? sprintVelocity : (inputMagnitude > 0.75f ? walkVelocity : dribbleVelocity));
            bool hasBall = HasPossession();

            if (requestedAction != e_FunctionType_None && hasBall)
            {
                BVector3 touchDirection = hasInput ? inputDirection : facing;
                float power = 0.6f;
                if (requestedAction == e_FunctionType_HighPass) power = 0.75f;
                if (requestedAction == e_FunctionType_Shot)
                {
                    power = 0.95f;
                    if (!hasInput) touchDirection = (new BVector3(facing.x >= 0 ? pitchHalfW : -pitchHalfW, 0, 0) - pos).GetNormalized(facing); // at the goal we face
                }
                PlayerCommand action = Command(requestedAction, pos, moveDir, velocity);
                action.useTouchInfo = true;
                action.touchInfo.inputDirection = touchDirection;
                action.touchInfo.inputPower = power;
                action.touchInfo.autoDirectionBias = 0.3f;
                action.touchInfo.autoPowerBias = 0.7f;
                action.touchInfo.desiredDirection = touchDirection;
                action.touchInfo.desiredPower = power;
                commandQueue.Add(action);
            }

            if (hasBall)
            {
                commandQueue.Add(Command(e_FunctionType_BallControl, pos, moveDir, velocity));
            }
            else if (ballDistance < 8.0f && ballMovement.GetLength() > 3.0f && ballMovement.GetDotProduct(-toBall) > 0.0f)
            {
                commandQueue.Add(Command(e_FunctionType_Trap, pos, moveDir, hasInput ? velocity : dribbleVelocity));
            }

            if (hasInput)
            {
                commandQueue.Add(Command(e_FunctionType_Movement, pos, moveDir, velocity));
            }
            else if (autoChase && !hasBall && ballDistance > 1.0f && ballDistance < 40.0f && match.GetBallRetainer() == null)
            {
                commandQueue.Add(Command(e_FunctionType_Movement, pos, toBall.GetNormalized(facing), ballDistance > 6.0f ? sprintVelocity : walkVelocity));
            }
            else
            {
                commandQueue.Add(Command(e_FunctionType_Movement, pos, facing, idleVelocity));
            }

            controller.lastDesiredVelocity = commandQueue[0].desiredVelocityFloat;
        }
    }

    public sealed class SandboxMatch : IHumanoidMatch, IBallMatchContext
    {
        public readonly Ball ball;
        public readonly SandboxTeam[] teams = new SandboxTeam[2];
        public readonly SandboxPlayer[] players = new SandboxPlayer[2];
        public IHumanoidPlayer ballRetainer;
        public int lastTouchTeamID = -1;
        public ulong actualTime_ms;
        public ulong previousPutTime_ms;
        public int shots;
        readonly MentalImageHistory mentalImages = new MentalImageHistory();
        readonly AnimPositionCache animPositionCache;

        public SandboxMatch(AnimPositionCache animPositionCache)
        {
            this.animPositionCache = animPositionCache;
            ball = new Ball(this);
            teams[0] = new SandboxTeam(this, 0, -1);
            teams[1] = new SandboxTeam(this, 1, 1);
        }

        public void TakeMentalImageSnapshot() { mentalImages.TakeSnapshot(this); }
        public bool IsBallInGoal()
        {
            if (ball == null) return false; // called by the Ball constructor
            BVector3 p = ball.Predict(0);
            return Math.Abs(p.x) > pitchHalfW + 0.11f && Math.Abs(p.y) < goalHalfWidth && p.z < goalHeight;
        }
        public void OnBallTouched() { mentalImages.UpdateLatestMentalImageBallPredictions(); }

        public Ball GetBall() { return ball; }
        public IHumanoidTeam GetTeam(int id) { return teams[id]; }
        public IHumanoidPlayer GetPlayer(int playerID) { return playerID == players[0].GetID() ? players[0] : players[1]; }
        public ulong GetActualTime_ms() { return actualTime_ms; }
        public ulong GetPreviousPutTime_ms() { return previousPutTime_ms; }
        public bool IsInPlay() { return true; }
        public bool IsInSetPiece() { return false; }
        public bool GetPause() { return false; }
        public IHumanoidPlayer GetBallRetainer() { return ballRetainer; }
        public void SetBallRetainer(IHumanoidPlayer retainer) { ballRetainer = retainer; }
        public IHumanoidPlayer GetDesignatedPossessionPlayer() { return players[0]; }
        public int GetLastTouchTeamID() { return lastTouchTeamID; }
        public MentalImage GetMentalImage(int history_ms) { return mentalImages.GetMentalImage(history_ms); }
        public List<BVector3> GetAnimPositionCache(BAnimation anim) { return animPositionCache.Get(anim); }
        public void AddShot(int teamID) { shots++; }

        // the real AI_GetPass / AI_GetShotDirection need teammates and the match (phase 5): pass where asked
        public void AI_GetPass(IHumanoidPlayer player, e_FunctionType passType, BVector3 inputDirection, float inputPower, float autoDirectionBias, float autoPowerBias,
                               ref BVector3 resultingDirection, ref float resultingPower, ref IHumanoidPlayer targetPlayer, IHumanoidPlayer forcedTargetPlayer = null)
        {
            resultingDirection = inputDirection.Get2D().GetNormalized(new BVector3(0, -1, 0));
            resultingPower = inputPower;
            targetPlayer = null;
        }
        public BVector3 AI_GetShotDirection(IHumanoidPlayer player, BVector3 inputDirection, float autoDirectionBias = 1.0f)
        {
            return inputDirection.Get2D().GetNormalized(new BVector3(1, 0, 0));
        }
    }

    /// <summary>Builds the sandbox world around one real Humanoid and runs it step by step.</summary>
    public sealed class SandboxWorld
    {
        public readonly SandboxMatch match;
        public readonly SandboxPlayer player;
        public readonly Humanoid humanoid;
        ulong previousTouchTime;

        /// <summary>Set after a step in which the player touched the ball.</summary>
        public bool TouchedThisStep { get; private set; }

        public SandboxWorld(AnimCollection anims, AnimPositionCache positionCache, Node playerTemplate, Node fullbodyTemplate,
                            SortedDictionary<BVector3, BVector3> colorCoords, IGameFileSystem fs)
        {
            match = new SandboxMatch(positionCache);
            player = new SandboxPlayer(match, match.teams[0], 0);
            var opponent = new SandboxPlayer(match, match.teams[1], 100) { fixedPosition = new BVector3(40, 30, 0) }; // far away dummy
            match.players[0] = player;
            match.players[1] = opponent;
            match.teams[0].designatedPlayer = player;
            match.teams[1].designatedPlayer = opponent;
            match.teams[0].bestPossessionPlayerID = 0;
            match.teams[1].bestPossessionPlayerID = 100;

            humanoid = new Humanoid(player, playerTemplate, fullbodyTemplate, colorCoords, anims, fs);
            player.humanoid = humanoid;
            humanoid.ResetPosition(new BVector3(-20, 0, 0), new BVector3(0, 0, 0));
        }

        public BVector3 Facing() { return humanoid.GetDirectionVec().Get2D().GetNormalized(new BVector3(1, 0, 0)); }

        public void BallToFeet()
        {
            match.ballRetainer = null;
            match.ball.SetPosition(humanoid.GetPosition() + Facing() * 0.5f + new BVector3(0, 0, 0.11f));
        }

        /// <summary>Rolls (or, high = true, crosses) the ball towards the player from 14 m in front.</summary>
        public void FeedBall(bool high)
        {
            match.ballRetainer = null;
            BVector3 f = Facing();
            BVector3 side = f.GetRotated2D(0.5f * BluntMath.pi);
            BVector3 from = humanoid.GetPosition() + f * 14.0f + side * (high ? 10.0f : 2.0f) + new BVector3(0, 0, 0.11f);
            BVector3 to = humanoid.GetPosition() + f * 1.0f;
            match.ball.SetPosition(from);
            BVector3 flat = (to - from).Get2D();
            match.ball.SetMomentum(high ? flat.GetNormalized(0) * 12.0f + new BVector3(0, 0, 7.5f) : flat.GetNormalized(0) * 11.0f);
        }

        /// <summary>One 10 ms step, in Match::Process order, then the put cycle (MIGRATION_PLAN.md §3.12).</summary>
        public void Step()
        {
            match.ball.Process();
            match.TakeMentalImageSnapshot();
            humanoid.Process();
            match.actualTime_ms += 10;

            humanoid.PreparePutBuffers(match.actualTime_ms);
            match.previousPutTime_ms = match.actualTime_ms;
            humanoid.FetchPutBuffers(match.actualTime_ms);
            humanoid.Put();

            TouchedThisStep = player.lastTouchTime_ms != previousTouchTime;
            if (TouchedThisStep)
            {
                previousTouchTime = player.lastTouchTime_ms;
                Anim anim = humanoid.GetCurrentAnim();
                if (player.requestedAction != e_FunctionType_None && anim.functionType == player.requestedAction) player.requestedAction = e_FunctionType_None;
            }

            // keep the ball on the pitch
            BVector3 b = match.ball.Predict(0);
            if (Math.Abs(b.x) > pitchFullHalfW + 3 || Math.Abs(b.y) > pitchFullHalfH + 3) BallToFeet();
        }
    }
}
