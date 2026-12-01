// Port of src/onthepitch/player/player.{hpp,cpp}: a field player (or goalkeeper) of a team.
// Original: written by bastiaan konings schuiling 2008 - 2015, public domain.
//
// Not in Core: the name/debug captions (Gui2Caption, Put2D/Hide2D) - the Runtime HUD draws them from
// GetNameCaption() / GetPlayerColor(), filled exactly like the original buffers in PreparePutBuffers.

using System;
using System.Collections.Generic;
using GameplayFootball.Blunted;
using static GameplayFootball.Blunted.BluntMath;
using static GameplayFootball.GameDefines;
using static GameplayFootball.AIfunctions;
using static GameplayFootball.e_FunctionType;
using Vector3 = GameplayFootball.Blunted.Vector3;

namespace GameplayFootball
{
    public struct TacticalPlayerSituation
    {
        public float forwardSpaceRating;
        public float toGoalSpaceRating;
        public float spaceRating;
        public float forwardRating;
    }

    public class Player : PlayerBase, IHumanoidPlayer
    {
        protected Team team;

        protected int manMarkingID;
        protected FormationEntry dynamicFormationEntry;

        protected bool hasPossession;
        protected bool hasBestPossession;
        protected bool hasUniquePossession;
        protected int possessionDuration_ms;
        protected uint timeNeededToGetToBall_ms;
        protected uint timeNeededToGetToBall_optimistic_ms;
        protected uint timeNeededToGetToBall_previous_ms;

        protected bool triggerControlledBallCollision;

        protected TacticalPlayerSituation tacticalSituation;

        // presentation buffers (Put2D in the original)
        protected bool buf_nameCaptionShowCondition;
        protected bool buf_debugCaptionShowCondition;
        protected string buf_nameCaption;
        protected string buf_debugCaption;
        protected Vector3 buf_playerColor;

        protected int desiredTimeToBall_ms;
        protected Vector3 idealMovement;

        /// <summary>1 == 1 yellow; 2 == 2 yellow; 3 == 1 red; 4 == 1 yellow, 1 red</summary>
        protected int cards;
        protected ulong cardEffectiveTime_ms;

        public Player(Team team, PlayerData playerData) : base(team.GetMatch(), playerData)
        {
            this.team = team;
            hasPossession = false;
            hasBestPossession = false;
            hasUniquePossession = false;
            possessionDuration_ms = 0;
            timeNeededToGetToBall_ms = 1000;
            timeNeededToGetToBall_optimistic_ms = 1000;
            timeNeededToGetToBall_previous_ms = 1000;
            SetDesiredTimeToBall_ms(0);
            manMarkingID = -1;
            buf_nameCaption = "...";
            buf_debugCaption = "debug";
            triggerControlledBallCollision = false;
            tacticalSituation.forwardSpaceRating = 0;
            tacticalSituation.toGoalSpaceRating = 0;
            tacticalSituation.spaceRating = 0;
            cards = 0;
            cardEffectiveTime_ms = 0;
        }

        /// <summary>Kit texture file (Resource&lt;Surface&gt; in the original; the Runtime view applies it).</summary>
        protected string kit = "";
        public void SetKit(string newKit) { kit = newKit; }
        public string GetKit() { return kit; }

        public Humanoid CastHumanoid() { return (Humanoid)humanoid; }
        public ElizaController CastController() { return (ElizaController)controller; }

        public int GetTeamID() { return team.GetID(); }
        public Team GetTeam() { return team; }

        public override void Activate(Node humanoidSourceNode, Node fullbodySourceNode, SortedDictionary<Vector3, Vector3> colorCoords, AnimCollection animCollection)
        {
            isActive = true;
            humanoid = new Humanoid(this, humanoidSourceNode, fullbodySourceNode, colorCoords, animCollection, GameGlobals.GetFileSystem(), match.GetHumanoidSettings(), GetTeam().GetID());
            controller = new ElizaController(match);
            CastController().SetPlayer(this);
            CastController().LoadStrategies();

            buf_nameCaptionShowCondition = false;
            buf_debugCaptionShowCondition = false;
            if (GameGlobals.GetDebugMode() != e_DebugMode.e_DebugMode_Off) buf_nameCaptionShowCondition = true;
            if (GameGlobals.GetDebugMode() != e_DebugMode.e_DebugMode_Off) buf_debugCaptionShowCondition = true;

            CastHumanoid().ResetPosition(GetFormationEntry().position * 25 * new Vector3(-team.GetSide(), -team.GetSide(), 0), new Vector3(0));
            SetDynamicFormationEntry(GetFormationEntry());
        }

        public override void Deactivate()
        {
            ResetSituation(GetPosition());
            if (team.IsHumanControlled(GetID()))
            {
                team.DeselectPlayer(this); // don't want any humangamer to have control of this player anymore
            }
            base.Deactivate();
        }

        public bool TouchPending() { return CastHumanoid().TouchPending(); }
        public bool TouchAnim() { return CastHumanoid().TouchAnim(); }
        public Vector3 GetTouchPos() { return CastHumanoid().GetTouchPos(); }
        public int GetTouchFrame() { return CastHumanoid().GetTouchFrame(); }
        public int GetCurrentFrame() { return CastHumanoid().GetCurrentFrame(); }
        public void SelectRetainAnim() { CastHumanoid().SelectRetainAnim(); }
        public override e_FunctionType GetCurrentFunctionType() { return CastHumanoid().GetCurrentFunctionType(); }

        public FormationEntry GetFormationEntry() { return team.GetFormationEntry(id); }
        public void SetDynamicFormationEntry(FormationEntry entry) { dynamicFormationEntry = entry; }
        public FormationEntry GetDynamicFormationEntry() { return dynamicFormationEntry; }
        public void SetManMarkingID(int id) { manMarkingID = id; }
        public int GetManMarkingID() { return manMarkingID; }

        public bool HasPossession() { return hasPossession; }
        public bool HasBestPossession() { return hasBestPossession; }
        public bool HasUniquePossession() { return hasUniquePossession; }
        public int GetPossessionDuration_ms() { return possessionDuration_ms; }
        public int GetTimeNeededToGetToBall_ms() { return (int)timeNeededToGetToBall_ms; }
        public int GetTimeNeededToGetToBall_optimistic_ms() { return (int)timeNeededToGetToBall_optimistic_ms; }
        public int GetTimeNeededToGetToBall_previous_ms() { return (int)timeNeededToGetToBall_previous_ms; }
        public void SetDesiredTimeToBall_ms(int ms) { desiredTimeToBall_ms = ms; }
        /// <summary>C++: clamp(int, unsigned, 1000000.0f) -> float -> int</summary>
        public int GetDesiredTimeToBall_ms() { return (int)clamp(desiredTimeToBall_ms, timeNeededToGetToBall_ms, 1000000.0f); }

        public bool AllowLastDitch(bool includingPossessionAmount = true)
        {
            if (includingPossessionAmount && team.GetTeamPossessionAmount() < 1.0f) return true; // why team possession amount and not player's? (original comment)
            return (GetTimeNeededToGetToBall_optimistic_ms() * 1.7f + 800 < GetTimeNeededToGetToBall_ms());
        }

        public void TriggerControlledBallCollision() { triggerControlledBallCollision = true; }
        public bool IsControlledBallCollisionTriggered() { return triggerControlledBallCollision; }
        public void ResetControlledBallCollisionTrigger() { triggerControlledBallCollision = false; }

        /// <summary>is reset on ResetSituation() calls</summary>
        public float GetAverageVelocity(float timePeriod_sec)
        {
            int logSize = positionHistoryPerSecond.Count;
            if (logSize == 0) return 0;
            Vector3 prevPos = new Vector3(0);
            float totalDistance = 0;
            uint count = 0;
            while (count <= (uint)timePeriod_sec)
            {
                Vector3 pos = positionHistoryPerSecond[(int)(logSize - 1 - count)];
                if (count > 0) totalDistance += (pos - prevPos).GetLength();
                count++;
                if (logSize - count == 0) break;
                prevPos = pos;
            }
            return totalDistance / timePeriod_sec; // don't divide by count, since lack of entries should not influence average
        }

        public void UpdatePossessionStats(bool onInterval = true)
        {
            if (!onInterval) return;

            timeNeededToGetToBall_previous_ms = timeNeededToGetToBall_ms; // todo: this will fail to function as intended when this function is ran multiple times consecutively (original)
            timeNeededToGetToBall_ms = Math.Max(ballPredictionSize_ms, (uint)(MathF.Round((match.GetBall().Predict((int)(ballPredictionSize_ms - 10)).Get2D() - (GetPosition() + GetMovement() * 0.2f)).GetLength() / (GetMaxVelocity() * 0.75f) * 1000, MidpointRounding.AwayFromZero)));
            timeNeededToGetToBall_optimistic_ms = timeNeededToGetToBall_ms;

            uint startTime_ms = 0;
            if ((CastHumanoid().GetCurrentFunctionType() == e_FunctionType_ShortPass ||
                 CastHumanoid().GetCurrentFunctionType() == e_FunctionType_LongPass ||
                 CastHumanoid().GetCurrentFunctionType() == e_FunctionType_HighPass ||
                 CastHumanoid().GetCurrentFunctionType() == e_FunctionType_Shot) && !TouchPending())
            {
                startTime_ms = 500;
            }

            bool refine = false;
            uint timeStep_ms = 10;
            uint previous_ms = 0;
            bool precise = (team.GetDesignatedTeamPossessionPlayer() == this) ? true : false;
            for (uint ms = startTime_ms; ms < ballPredictionSize_ms; ms += timeStep_ms)
            {
                if (match.GetBall().Predict((int)ms).z < 1.5f)
                {
                    TimeNeeded result = AI_GetTimeNeededForDistance_ms(GetPosition(), GetMovement(), match.GetBall().Predict((int)ms).Get2D(), GetMaxVelocity(), precise, (int)ms, GetDebug());
                    uint timeNeeded = (uint)result.usual_ms;
                    uint timeNeeded_optimistic = (uint)result.optimistic_ms;

                    if (timeNeeded_optimistic <= ms)
                    {
                        if (ms < timeNeededToGetToBall_optimistic_ms) timeNeededToGetToBall_optimistic_ms = ms;
                    }

                    if (timeNeeded <= ms)
                    {
                        if (!refine)
                        {
                            ms = previous_ms;
                            timeStep_ms = 10;
                            refine = true;
                        }
                        else
                        {
                            timeNeededToGetToBall_ms = ms;
                            break;
                        }
                    }
                }

                if (!refine)
                {
                    float balldist = (GetPosition() - match.GetBall().Predict((int)ms).Get2D()).GetLength() + 0.2f; // add a little buffer
                    float maxBallVelo = 50;
                    uint timeToGo_ms = (uint)(int)MathF.Round((balldist / maxBallVelo) * 1000.0f, MidpointRounding.AwayFromZero);
                    timeStep_ms = (uint)clamp(timeToGo_ms, 10, 500);
                    timeStep_ms = (uint)((int)MathF.Floor(timeStep_ms / 10.0f) * 10);
                }
                else timeStep_ms = 10;

                previous_ms = ms;
            }

            if (TouchAnim() && TouchPending())
            {
                uint animTimeToBall_ms = (uint)((CastHumanoid().GetTouchFrame() - GetCurrentFrame()) * 10);
                timeNeededToGetToBall_ms = Math.Min(timeNeededToGetToBall_ms, animTimeToBall_ms);
                timeNeededToGetToBall_optimistic_ms = timeNeededToGetToBall_ms;
            }

            if (timeNeededToGetToBall_ms < defaultTouchOffset_ms)
            {
                timeNeededToGetToBall_ms = (uint)(NormalizedClamp(((GetPosition() + GetMovement() * (float)(defaultTouchOffset_ms * 0.001)) - match.GetBall().Predict((int)defaultTouchOffset_ms).Get2D()).GetLength(), 0.0f, 0.6f) * defaultTouchOffset_ms);
                timeNeededToGetToBall_optimistic_ms = timeNeededToGetToBall_ms;
            }

            if ((CastHumanoid().GetCurrentFunctionType() == e_FunctionType_ShortPass ||
                 CastHumanoid().GetCurrentFunctionType() == e_FunctionType_LongPass ||
                 CastHumanoid().GetCurrentFunctionType() == e_FunctionType_HighPass ||
                 CastHumanoid().GetCurrentFunctionType() == e_FunctionType_Shot) && !TouchPending())
            {
                hasPossession = false;
            }
            else
            { // todo: shouldn't this be somewhere else? (original)
                hasPossession = AI_HasPossession(match.GetBall(), this);
            }

            hasBestPossession = hasPossession && match.GetTeam(Math.Abs(team.GetID() - 1)).GetTimeNeededToGetToBall_ms() > GetTimeNeededToGetToBall_ms();
            hasUniquePossession = hasPossession && !match.GetTeam(Math.Abs(team.GetID() - 1)).HasPossession(); // todo: this should be in a seperate function (original)

            if (match.GetBallRetainer() == this)
            {
                timeNeededToGetToBall_ms = 1;
                timeNeededToGetToBall_optimistic_ms = 1;
                SetDesiredTimeToBall_ms((int)timeNeededToGetToBall_ms);
                hasPossession = true;
                hasBestPossession = true;
                hasUniquePossession = true;
            }
            else if (match.GetBallRetainer() != null)
            {
                hasPossession = false;
                hasBestPossession = false;
                hasUniquePossession = false;
            }
        }

        public float GetClosestOpponentDistance()
        {
            Player opp = AI_GetClosestPlayer(match.GetTeam(Math.Abs(team.GetID() - 1)), GetPosition(), false);
            return opp.GetPosition().GetDistance(GetPosition());
        }

        public TacticalPlayerSituation GetTacticalSituation() { return tacticalSituation; }

        public override void Process()
        {
            if (isActive)
            {
                desiredTimeToBall_ms = Math.Max(desiredTimeToBall_ms - 10, 0);

                if (externalController != null) externalController.Process(); else CastController().Process();

                if (match.IsInPlay())
                {
                    if (match.GetActualTime_ms() % 1000 == 0)
                    {
                        positionHistoryPerSecond.Add(GetPosition());
                    }
                    if (hasPossession) possessionDuration_ms += 10; else possessionDuration_ms = 0;
                    if (unchecked(match.GetActualTime_ms() + (ulong)(long)(GetID() * 10)) % 100 == 0)
                    {
                        _CalculateTacticalSituation();
                    }
                }

                Vector3 posBefore = CastHumanoid().GetPosition();
                CastHumanoid().Process();
                Vector3 posAfter = CastHumanoid().GetPosition();
                float distance = (posAfter - posBefore).GetLength();
                fatigueFactorInv -= distance * 0.00003f * (2.0f - GetStaminaStat()) * (1.0f / match.GetMatchDurationFactor());
                fatigueFactorInv = clamp(fatigueFactorInv, 0.01f, 1.0f);

                if (cards > 1 && cardEffectiveTime_ms <= match.GetActualTime_ms())
                {
                    SendOff();
                }
            }
        }

        public override void PreparePutBuffers(ulong snapshotTime_ms)
        {
            base.PreparePutBuffers(snapshotTime_ms);

            if (GameGlobals.GetDebugMode() == e_DebugMode.e_DebugMode_Off)
            {
                buf_nameCaptionShowCondition = team.IsHumanControlled(id);
                if (team.GetHumanGamerCount() == 0) buf_nameCaptionShowCondition = team.GetDesignatedTeamPossessionPlayer() == this;
            }

            e_PlayerColor playerColor = team.GetPlayerColor(id);
            switch (playerColor)
            {
                case e_PlayerColor.e_PlayerColor_Green: buf_playerColor = new Vector3(100, 255, 140); break;
                case e_PlayerColor.e_PlayerColor_Red: buf_playerColor = new Vector3(255, 110, 110); break;
                case e_PlayerColor.e_PlayerColor_Blue: buf_playerColor = new Vector3(100, 140, 255); break;
                case e_PlayerColor.e_PlayerColor_Yellow: buf_playerColor = new Vector3(255, 255, 60); break;
                case e_PlayerColor.e_PlayerColor_Purple: buf_playerColor = new Vector3(200, 80, 200); break;
                case e_PlayerColor.e_PlayerColor_Default: buf_playerColor = new Vector3(200, 200, 200); break;
            }

            string name = playerData.GetLastName();
            if (buf_debugCaptionShowCondition)
            {
                buf_debugCaption = GameUtils.GetRoleName(GetDynamicFormationEntry().role);
            }
            buf_nameCaption = name;

            if (GetExternalController() != null)
            {
                if (((HumanController)GetExternalController()).GetActionMode() == 2)
                {
                    buf_playerColor = buf_playerColor * (MathF.Sin(match.GetActualTime_ms() * 0.02f) * 0.3f + 0.7f);
                }
            }
        }

        // presentation (Runtime HUD)
        public bool GetNameCaptionShowCondition() { return buf_nameCaptionShowCondition; }
        public string GetNameCaption() { return buf_nameCaption; }
        public bool GetDebugCaptionShowCondition() { return buf_debugCaptionShowCondition; }
        public string GetDebugCaption() { return buf_debugCaption; }
        public Vector3 GetPlayerColor() { return buf_playerColor; }

        public void GiveYellowCard(ulong giveTime_ms) { cards++; cardEffectiveTime_ms = giveTime_ms; }
        public void GiveRedCard(ulong giveTime_ms) { cards += 3; cardEffectiveTime_ms = giveTime_ms; }
        public int GetCards() { return cards; }

        public void SendOff()
        {
            float x = random(0, 3);
            string message;
            if (x < 1.0)
            {
                message = "an early shower for " + playerData.GetLastName() + "!";
            }
            else if (x < 2.0)
            {
                message = playerData.GetLastName() + " is sent off!";
            }
            else
            {
                message = "it's all over for " + playerData.GetLastName() + "!";
            }
            match.SpamMessage(message);

            Deactivate();
            if (GetFormationEntry().role == e_PlayerRole.e_PlayerRole_GK)
            {
                FormationEntry entry = GetFormationEntry();
                List<Player> activePlayers = new List<Player>();
                team.GetActivePlayers(activePlayers);
                int newGoalieID = activePlayers[0].GetID();
                team.SetFormationEntry(newGoalieID, entry);
            }

            List<Player> activePlayers2 = new List<Player>();
            team.GetActivePlayers(activePlayers2);
            int remainingPlayers = activePlayers2.Count;
            if (remainingPlayers <= 6)
            {
                match.GameOver();
            }
        }

        public float GetStaminaStat() { return playerData.GetStat("physical_stamina"); }

        public override float GetStat(string name)
        {
            float multiplier = 1.0f;
            if (team.GetHumanGamerCount() == 0) multiplier = 0.3f + 0.7f * team.GetMatch().GetMatchDifficulty();
            multiplier *= 0.7f + 0.3f * GetFatigueFactorInv(); // todo: some stats are more affected by fatigue than others (original)
            return playerData.GetStat(name) * multiplier;
        }

        public override void ResetSituation(Vector3 focusPos)
        {
            base.ResetSituation(focusPos);
            hasPossession = false;
            hasBestPossession = false;
            hasUniquePossession = false;
            possessionDuration_ms = 0;
            timeNeededToGetToBall_ms = 1000;
            timeNeededToGetToBall_optimistic_ms = 1000;
            SetDesiredTimeToBall_ms(0);
            manMarkingID = -1;
            triggerControlledBallCollision = false;
            tacticalSituation.forwardSpaceRating = 0;
            tacticalSituation.toGoalSpaceRating = 0;
            tacticalSituation.spaceRating = 0;
        }

        protected void _CalculateTacticalSituation()
        {
            MentalImage mentalImage = ((PlayerController)GetController()).GetMentalImage();

            float time_sec = 0.5f;
            Vector3 checkPos = GetPosition() + new Vector3(-team.GetSide(), 0, 0) * sprintVelocity * time_sec;
            tacticalSituation.forwardSpaceRating = AI_CalculateFreeSpace(match, mentalImage, team.GetID(), checkPos, 5.0f, time_sec, true); // FREESPACE :D :D

            time_sec = 0.1f;
            checkPos = GetPosition() + GetMovement() * time_sec;
            tacticalSituation.spaceRating = AI_CalculateFreeSpace(match, mentalImage, team.GetID(), checkPos, 5.0f, time_sec, true);

            tacticalSituation.forwardRating = 1.0f - clamp((new Vector3(pitchHalfW * -team.GetSide(), 0, 0) - GetPosition()).GetLength() / (pitchHalfW * 2.0f), 0.0f, 1.0f);
            tacticalSituation.forwardRating = MathF.Pow(tacticalSituation.forwardRating, 1.5f); // more important when close to goal
        }

        // ------------------------------------------------------------------------------------------- IHumanoidPlayer
        IHumanoidTeam IHumanoidPlayer.GetTeam() { return team; }
        float IHumanoidPlayer.GetPlayerHeight() { return playerData.GetHeight(); }
        IHumanoidController IHumanoidPlayer.GetController() { return GetController(); }
        IHumanoidController IHumanoidPlayer.GetExternalController() { return GetExternalController(); }
    }
}
