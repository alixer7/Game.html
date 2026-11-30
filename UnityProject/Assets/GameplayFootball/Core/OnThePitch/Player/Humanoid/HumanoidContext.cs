// The parts of Match / Team / Player / IController (and two AI functions) that the humanoid uses.
//
// In the original the humanoid calls these classes directly. They are ported in later phases (4-6); until
// then the humanoid talks to them through these interfaces, which carry exactly the C++ signatures (names,
// argument order, default arguments). The real Match / Team / Player will implement them, and the golden
// tests implement them with the same scripted stubs as the C++ reference harness.
//
// Reference equality is meaningful (match.GetBallRetainer() == player), exactly like the C++ pointer compares.

using System.Collections.Generic;
using GameplayFootball.Blunted;

namespace GameplayFootball
{
    public interface IHumanoidController
    {
        Vector3 GetDirection();
        float GetFloatVelocity();
        int GetReactionTime_ms();
    }

    public interface IHumanoidPlayer
    {
        int GetID();
        IHumanoidTeam GetTeam();

        /// <summary>player->GetPlayerData()->GetHeight()</summary>
        float GetPlayerHeight();

        float GetStat(string name);
        float GetMaxVelocity();
        bool GetDebug();

        /// <summary>Asks the controller (AI or human) for the next commands, best first.</summary>
        void RequestCommand(PlayerCommandQueue commandQueue);
        IHumanoidController GetController();
        /// <summary>null when the player is not human controlled</summary>
        IHumanoidController GetExternalController();

        Vector3 GetPosition();
        Vector3 GetMovement();
        Vector3 GetDirectionVec();
        Vector3 GetBodyDirectionVec();

        /// <summary>PlayerBase::GetLastTouchBias(int decay_ms, unsigned long time_ms = 0)</summary>
        float GetLastTouchBias(int decay_ms, ulong time_ms = 0);
        ulong GetLastTouchTime_ms();
        e_TouchType GetLastTouchType();

        bool HasPossession();
        bool AllowLastDitch(bool includingPossessionAmount = true);
        void UpdatePossessionStats(bool onInterval = true);
        float GetClosestOpponentDistance();
        FormationEntry GetFormationEntry();

        int GetTimeNeededToGetToBall_ms();
        int GetTimeNeededToGetToBall_optimistic_ms();
        int GetDesiredTimeToBall_ms();

        void TriggerControlledBallCollision();
        bool IsControlledBallCollisionTriggered();
        void ResetControlledBallCollisionTrigger();
    }

    public interface IHumanoidTeam
    {
        int GetID();
        /// <summary>-1 or 1</summary>
        int GetSide();
        IHumanoidMatch GetMatch();

        void SetLastTouchPlayer(IHumanoidPlayer player, e_TouchType touchType = e_TouchType.e_TouchType_Intentional_Kicked);
        IHumanoidPlayer GetLastTouchPlayer();
        float GetLastTouchBias(int decay_ms, ulong time_ms = 0);

        void SelectPlayer(IHumanoidPlayer player);
        float GetTeamPossessionAmount();
        IHumanoidPlayer GetDesignatedTeamPossessionPlayer();
        int GetBestPossessionPlayerID();
    }

    public interface IHumanoidMatch
    {
        Ball GetBall();
        IHumanoidTeam GetTeam(int id);
        IHumanoidPlayer GetPlayer(int playerID);

        ulong GetActualTime_ms();
        /// <summary>The put time of the latest FetchPutBuffers (the humanoids' temporal smoothers sample at this time).</summary>
        ulong GetPreviousPutTime_ms();
        bool IsInPlay();
        bool IsInSetPiece();
        bool GetPause();

        IHumanoidPlayer GetBallRetainer();
        void SetBallRetainer(IHumanoidPlayer retainer);
        IHumanoidPlayer GetDesignatedPossessionPlayer();
        int GetLastTouchTeamID();

        MentalImage GetMentalImage(int history_ms);

        /// <summary>The "player" node positions of every frame of an animation (z = 0), cached at match start.</summary>
        List<Vector3> GetAnimPositionCache(Animation anim);

        /// <summary>match->GetMatchData()->AddShot(teamID)</summary>
        void AddShot(int teamID);

        /// <summary>AI_GetPass (src/onthepitch/AIsupport/AIfunctions.cpp)</summary>
        void AI_GetPass(IHumanoidPlayer player, e_FunctionType passType, Vector3 inputDirection, float inputPower, float autoDirectionBias, float autoPowerBias,
                        ref Vector3 resultingDirection, ref float resultingPower, ref IHumanoidPlayer targetPlayer, IHumanoidPlayer forcedTargetPlayer = null);

        /// <summary>AI_GetShotDirection (src/onthepitch/AIsupport/AIfunctions.cpp)</summary>
        Vector3 AI_GetShotDirection(IHumanoidPlayer player, Vector3 inputDirection, float autoDirectionBias = 1.0f);
    }

    /// <summary>src/gamedefines.hpp FormationEntry</summary>
    public struct FormationEntry
    {
        public e_PlayerRole role;
        public Vector3 databasePosition;
        /// <summary>adapted to player role (combination of databasePosition and hardcoded role position)</summary>
        public Vector3 position;
    }

    /// <summary>Match::animPositionCache: built once from the animation collection (Match::Match).</summary>
    public sealed class AnimPositionCache
    {
        private readonly Dictionary<Animation, List<Vector3>> cache = new Dictionary<Animation, List<Vector3>>();

        public AnimPositionCache(AnimCollection anims)
        {
            List<Animation> animationsTmp = anims.GetAnimations();
            for (int i = 0; i < animationsTmp.Count; i++)
            {
                Animation someAnim = animationsTmp[i];
                List<Vector3> positions = new List<Vector3>(someAnim.GetFrameCount());
                for (int frame = 0; frame < someAnim.GetFrameCount(); frame++)
                {
                    someAnim.GetKeyFrame("player", frame, out Quaternion dud, out Vector3 position, false, true);
                    position.z = 0.0f;
                    positions.Add(position);
                }
                cache.Add(someAnim, positions);
            }
        }

        public List<Vector3> Get(Animation anim) { return cache[anim]; }
    }
}
