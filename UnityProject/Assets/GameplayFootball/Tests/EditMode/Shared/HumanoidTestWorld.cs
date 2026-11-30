// The test world of the humanoid golden test: EXACTLY the stubs of the C++ reference harness
// (tools/reference/humanoid_stubs + humanoid_ref.cpp): one ball, two teams, the player under test and a static
// opponent dummy, a scripted controller per scenario and deterministic stand-ins for AI_GetPass / AI_GetShotDirection.
// Any change here must be mirrored there (and the golden data regenerated).

using System.Collections.Generic;
using GameplayFootball.Blunted;
using static GameplayFootball.GameDefines;
using static GameplayFootball.e_FunctionType;
using Vector3 = GameplayFootball.Blunted.Vector3;

namespace GameplayFootball.Tests
{
    public sealed class HumanoidScenario
    {
        public string name;
        public Vector3 playerPos, focusPos;
        public Vector3 ballPos, ballMomentum;
        public Vector3 oppPos;
        public e_PlayerRole role;
        public int steps;

        public static readonly HumanoidScenario[] All =
        {
            S("run",        new Vector3(0, 0, 0),   new Vector3(10, 0, 0), new Vector3(30, -20, 0.11f),       new Vector3(0),                 new Vector3(40, 25, 0),  e_PlayerRole.e_PlayerRole_CM, 450),
            S("dribble",    new Vector3(0, 0, 0),   new Vector3(10, 0, 0), new Vector3(0.5f, 0, 0.11f),       new Vector3(0),                 new Vector3(3, 0.9f, 0), e_PlayerRole.e_PlayerRole_CM, 500),
            S("trap",       new Vector3(0, 0, 0),   new Vector3(10, 0, 0), new Vector3(14, 1, 0.11f),         new Vector3(-11, -0.6f, 0),     new Vector3(40, 25, 0),  e_PlayerRole.e_PlayerRole_CM, 400),
            S("shortpass",  new Vector3(0, 0, 0),   new Vector3(10, 0, 0), new Vector3(0.45f, 0.05f, 0.11f),  new Vector3(0),                 new Vector3(40, 25, 0),  e_PlayerRole.e_PlayerRole_CM, 300),
            S("highpass",   new Vector3(0, 0, 0),   new Vector3(10, 0, 0), new Vector3(0.45f, -0.05f, 0.11f), new Vector3(0),                 new Vector3(40, 25, 0),  e_PlayerRole.e_PlayerRole_CM, 300),
            S("shot",       new Vector3(30, 5, 0),  new Vector3(40, 5, 0), new Vector3(30.45f, 5, 0.11f),     new Vector3(0),                 new Vector3(40, 25, 0),  e_PlayerRole.e_PlayerRole_CM, 300),
            S("deflect_gk", new Vector3(-50, 0, 0), new Vector3(0, 0, 0),  new Vector3(-40, 0.8f, 0.6f),      new Vector3(-18, -0.5f, 1.5f),  new Vector3(40, 25, 0),  e_PlayerRole.e_PlayerRole_GK, 400),
        };

        static HumanoidScenario S(string name, Vector3 playerPos, Vector3 focusPos, Vector3 ballPos, Vector3 ballMomentum, Vector3 oppPos, e_PlayerRole role, int steps)
        {
            return new HumanoidScenario { name = name, playerPos = playerPos, focusPos = focusPos, ballPos = ballPos, ballMomentum = ballMomentum, oppPos = oppPos, role = role, steps = steps };
        }
    }

    public sealed class TestController : IHumanoidController
    {
        public float lastDesiredVelocity = 0;
        public Vector3 GetDirection() { return new Vector3(0, -1, 0); }
        public float GetFloatVelocity() { return lastDesiredVelocity; } // velocity of the last requested command
        public int GetReactionTime_ms() { return 50; }
    }

    public sealed class TestPlayer : IHumanoidPlayer
    {
        readonly TestMatch match;
        readonly TestTeam team;
        readonly int id;
        public Humanoid humanoid;
        public Vector3 fixedPosition;
        public e_PlayerRole role = e_PlayerRole.e_PlayerRole_CM;
        public float height = 1.85f;
        public readonly TestController controller = new TestController();
        public ulong lastTouchTime_ms = 0;
        public e_TouchType lastTouchType = e_TouchType.e_TouchType_None;
        bool triggerControlledBallCollision = false;
        public HumanoidScenario scenario;

        public TestPlayer(TestMatch match, TestTeam team, int id) { this.match = match; this.team = team; this.id = id; }

        public int GetID() { return id; }
        public IHumanoidTeam GetTeam() { return team; }
        public float GetPlayerHeight() { return height; }
        public float GetStat(string name) { return 0.4f + 0.05f * (name.Length % 9); }
        public float GetMaxVelocity() { return 8.32f; }
        public bool GetDebug() { return false; }
        public IHumanoidController GetController() { return controller; }
        public IHumanoidController GetExternalController() { return null; }

        // a player without humanoid is the opponent dummy: fixed position, facing +x, standing still
        public Vector3 GetPosition() { return humanoid != null ? humanoid.GetPosition() : fixedPosition; }
        public Vector3 GetMovement() { return humanoid != null ? humanoid.GetMovement() : new Vector3(0); }
        public Vector3 GetDirectionVec() { return humanoid != null ? humanoid.GetDirectionVec() : new Vector3(1, 0, 0); }
        public Vector3 GetBodyDirectionVec() { return humanoid != null ? humanoid.GetBodyDirectionVec() : new Vector3(1, 0, 0); }

        /// <summary>original PlayerBase::GetLastTouchBias</summary>
        public float GetLastTouchBias(int decay_ms, ulong time_ms = 0)
        {
            ulong adaptedTime_ms = time_ms;
            if (time_ms == 0) adaptedTime_ms = match.GetActualTime_ms();
            if (decay_ms > 0) return 1.0f - BluntMath.clamp(unchecked(adaptedTime_ms - GetLastTouchTime_ms()) / (float)decay_ms, 0.0f, 1.0f);
            return 0.0f;
        }
        public ulong GetLastTouchTime_ms() { return lastTouchTime_ms; }
        public e_TouchType GetLastTouchType() { return lastTouchType; }

        public bool HasPossession() { return (match.GetBall().Predict(0).Get2D() - GetPosition()).GetLength() < 1.5f; }
        public bool AllowLastDitch(bool includingPossessionAmount = true) { return false; }
        public void UpdatePossessionStats(bool onInterval = true) { }
        public float GetClosestOpponentDistance()
        {
            IHumanoidPlayer opp = match.GetTeam(1 - team.GetID()).GetDesignatedTeamPossessionPlayer();
            return (opp.GetPosition() - GetPosition()).GetLength();
        }
        public FormationEntry GetFormationEntry() { return new FormationEntry { role = role }; }

        public int GetTimeNeededToGetToBall_ms() { return (int)((match.GetBall().Predict(0).Get2D() - GetPosition()).GetLength() * 150.0f); }
        public int GetTimeNeededToGetToBall_optimistic_ms() { return GetTimeNeededToGetToBall_ms(); }
        public int GetDesiredTimeToBall_ms() { return GetTimeNeededToGetToBall_ms(); }

        public void TriggerControlledBallCollision() { triggerControlledBallCollision = true; }
        public bool IsControlledBallCollisionTriggered() { return triggerControlledBallCollision; }
        public void ResetControlledBallCollisionTrigger() { triggerControlledBallCollision = false; }

        static PlayerCommand Action(e_FunctionType type, Vector3 pos, Vector3 dir, float velocity)
        {
            PlayerCommand command = new PlayerCommand();
            command.desiredFunctionType = type;
            command.useDesiredMovement = true;
            command.desiredDirection = dir;
            command.desiredVelocityFloat = velocity;
            command.useDesiredLookAt = true;
            command.desiredLookAt = pos + dir * 10.0f;
            command.useTouchInfo = false;
            return command;
        }

        static PlayerCommand WithTouch(PlayerCommand command, Vector3 touchDirection, float power, float autoDirectionBias)
        {
            command.useTouchInfo = true;
            command.touchInfo.inputDirection = touchDirection;
            command.touchInfo.inputPower = power;
            command.touchInfo.autoDirectionBias = autoDirectionBias;
            command.touchInfo.autoPowerBias = 0.7f;
            command.touchInfo.desiredDirection = touchDirection;
            command.touchInfo.desiredPower = power;
            return command;
        }

        /// <summary>The scripted controller (humanoid_ref.cpp PlayerBase::RequestCommand).</summary>
        public void RequestCommand(PlayerCommandQueue commandQueue)
        {
            string name = scenario.name;
            Vector3 pos = GetPosition();
            Vector3 ball2D = match.GetBall().Predict(0).Get2D();
            float ballDistance = (ball2D - pos).GetLength();
            ulong t = match.GetActualTime_ms();

            if (name == "run")
            {
                if (t < 1500) commandQueue.Add(Action(e_FunctionType_Movement, pos, new Vector3(1, 0.3f, 0).GetNormalized(), sprintVelocity));
                else if (t < 3000) commandQueue.Add(Action(e_FunctionType_Movement, pos, new Vector3(-0.5f, 1, 0).GetNormalized(), walkVelocity));
                else commandQueue.Add(Action(e_FunctionType_Movement, pos, new Vector3(1, 0, 0), idleVelocity));
            }
            else if (name == "dribble")
            {
                Vector3 dir = (t < 2500) ? new Vector3(1, 0.2f, 0).GetNormalized() : new Vector3(0.3f, -1, 0).GetNormalized();
                if (HasPossession())
                {
                    commandQueue.Add(Action(e_FunctionType_BallControl, pos, dir, walkVelocity));
                    commandQueue.Add(Action(e_FunctionType_Movement, pos, dir, walkVelocity));
                }
                else
                {
                    commandQueue.Add(Action(e_FunctionType_Movement, pos, (ball2D - pos).GetNormalized(dir), sprintVelocity));
                }
            }
            else if (name == "trap")
            {
                if (GetLastTouchTime_ms() == 0)
                {
                    if (ballDistance < 8.0f) commandQueue.Add(Action(e_FunctionType_Trap, pos, new Vector3(0, 1, 0), dribbleVelocity));
                    commandQueue.Add(Action(e_FunctionType_Movement, pos, (ball2D - pos).GetNormalized(new Vector3(1, 0, 0)), idleVelocity));
                }
                else
                {
                    commandQueue.Add(Action(e_FunctionType_BallControl, pos, new Vector3(0, 1, 0), dribbleVelocity));
                    commandQueue.Add(Action(e_FunctionType_Movement, pos, new Vector3(0, 1, 0), dribbleVelocity));
                }
            }
            else if (name == "shortpass" || name == "highpass" || name == "shot")
            {
                if (GetLastTouchTime_ms() == 0)
                {
                    if (name == "shortpass") commandQueue.Add(WithTouch(Action(e_FunctionType_ShortPass, pos, new Vector3(1, 0, 0), idleVelocity), new Vector3(0.6f, 0.8f, 0).GetNormalized(), 0.6f, 0.4f));
                    if (name == "highpass") commandQueue.Add(WithTouch(Action(e_FunctionType_HighPass, pos, new Vector3(1, 0, 0), idleVelocity), new Vector3(-0.3f, 1, 0).GetNormalized(), 0.7f, 0.2f));
                    if (name == "shot") commandQueue.Add(WithTouch(Action(e_FunctionType_Shot, pos, new Vector3(1, 0, 0), idleVelocity), new Vector3(1, -0.2f, 0).GetNormalized(), 0.9f, 0.2f));
                }
                commandQueue.Add(Action(e_FunctionType_Movement, pos, new Vector3(1, 0, 0), idleVelocity));
            }
            else if (name == "deflect_gk")
            {
                if (match.GetBallRetainer() == this)
                {
                    commandQueue.Add(Action(e_FunctionType_Movement, pos, new Vector3(1, 0, 0), idleVelocity));
                }
                else
                {
                    if (ballDistance < 9.0f) commandQueue.Add(Action(e_FunctionType_Deflect, pos, (match.GetBall().Predict(300).Get2D() - pos).GetNormalized(new Vector3(1, 0, 0)), dribbleVelocity));
                    commandQueue.Add(Action(e_FunctionType_Movement, pos, (ball2D - pos).GetNormalized(new Vector3(1, 0, 0)), idleVelocity));
                }
            }

            if (commandQueue.Count > 0) controller.lastDesiredVelocity = commandQueue[0].desiredVelocityFloat;
        }
    }

    public sealed class TestTeam : IHumanoidTeam
    {
        readonly TestMatch match;
        readonly int id;
        readonly int side;
        public IHumanoidPlayer lastTouchPlayer;
        public IHumanoidPlayer designatedPlayer;
        public int bestPossessionPlayerID = -1;

        public TestTeam(TestMatch match, int id, int side) { this.match = match; this.id = id; this.side = side; }

        public int GetID() { return id; }
        public int GetSide() { return side; }
        public IHumanoidMatch GetMatch() { return match; }
        public void SetLastTouchPlayer(IHumanoidPlayer player, e_TouchType touchType = e_TouchType.e_TouchType_Intentional_Kicked)
        {
            lastTouchPlayer = player;
            ((TestPlayer)player).lastTouchTime_ms = match.GetActualTime_ms();
            ((TestPlayer)player).lastTouchType = touchType;
            match.lastTouchTeamID = GetID();
        }
        public IHumanoidPlayer GetLastTouchPlayer() { return lastTouchPlayer; }
        public float GetLastTouchBias(int decay_ms, ulong time_ms = 0) { return lastTouchPlayer != null ? lastTouchPlayer.GetLastTouchBias(decay_ms, time_ms) : 0; }
        public void SelectPlayer(IHumanoidPlayer player) { }
        public float GetTeamPossessionAmount() { return 1.0f; }
        public IHumanoidPlayer GetDesignatedTeamPossessionPlayer() { return designatedPlayer; }
        public int GetBestPossessionPlayerID() { return bestPossessionPlayerID; }
    }

    public sealed class TestMatch : IHumanoidMatch, IBallMatchContext
    {
        public readonly Ball ball;
        public readonly TestTeam[] teams = new TestTeam[2];
        public readonly TestPlayer[] players = new TestPlayer[2];
        public IHumanoidPlayer designatedPossessionPlayer;
        public IHumanoidPlayer ballRetainer;
        public int lastTouchTeamID = -1;
        public ulong actualTime_ms = 0;
        public ulong previousPutTime_ms = 0;
        public readonly int[] shots = new int[2];
        readonly MentalImageHistory mentalImages = new MentalImageHistory();
        readonly AnimPositionCache animPositionCache;

        public TestMatch(AnimPositionCache animPositionCache)
        {
            this.animPositionCache = animPositionCache;
            ball = new Ball(this);
            teams[0] = new TestTeam(this, 0, -1);
            teams[1] = new TestTeam(this, 1, 1);
        }

        public void TakeMentalImageSnapshot() { mentalImages.TakeSnapshot(this); }

        // IBallMatchContext
        public bool IsBallInGoal() { return false; }
        public void OnBallTouched() { mentalImages.UpdateLatestMentalImageBallPredictions(); }

        // IHumanoidMatch
        public Ball GetBall() { return ball; }
        public IHumanoidTeam GetTeam(int id) { return teams[id]; }
        public IHumanoidPlayer GetPlayer(int playerID)
        {
            for (int i = 0; i < 2; i++) if (players[i].GetID() == playerID) return players[i];
            return null;
        }
        public ulong GetActualTime_ms() { return actualTime_ms; }
        public ulong GetPreviousPutTime_ms() { return previousPutTime_ms; }
        public bool IsInPlay() { return true; }
        public bool IsInSetPiece() { return false; }
        public bool GetPause() { return false; }
        public IHumanoidPlayer GetBallRetainer() { return ballRetainer; }
        public void SetBallRetainer(IHumanoidPlayer retainer) { ballRetainer = retainer; }
        public IHumanoidPlayer GetDesignatedPossessionPlayer() { return designatedPossessionPlayer; }
        public int GetLastTouchTeamID() { return lastTouchTeamID; }
        public MentalImage GetMentalImage(int history_ms) { return mentalImages.GetMentalImage(history_ms); }
        public List<Vector3> GetAnimPositionCache(Animation anim) { return animPositionCache.Get(anim); }
        public void AddShot(int teamID) { shots[teamID] += 1; }

        public void AI_GetPass(IHumanoidPlayer player, e_FunctionType passType, Vector3 inputDirection, float inputPower, float autoDirectionBias, float autoPowerBias,
                               ref Vector3 resultingDirection, ref float resultingPower, ref IHumanoidPlayer targetPlayer, IHumanoidPlayer forcedTargetPlayer = null)
        {
            resultingDirection = inputDirection.Get2D().GetNormalized(new Vector3(0, -1, 0));
            resultingPower = inputPower;
            targetPlayer = null;
        }

        public Vector3 AI_GetShotDirection(IHumanoidPlayer player, Vector3 inputDirection, float autoDirectionBias = 1.0f)
        {
            return inputDirection.Get2D().GetNormalized(new Vector3(1, 0, 0));
        }
    }
}
