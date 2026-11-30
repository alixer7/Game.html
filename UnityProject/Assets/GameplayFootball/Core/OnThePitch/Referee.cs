// Port of src/onthepitch/referee.{hpp,cpp}, officials.{hpp,cpp} and player/playerofficial.{hpp,cpp}: the rules
// (phases, out of play, corners, goal kicks, throw-ins, offside, fouls, advantage, cards, penalties) and the
// referee / linesmen players.
// Original: written by bastiaan konings schuiling 2008 - 2015, public domain.
//
// The whistles become match events (Match.SoundEvent) for the Runtime audio; card geometry placement (Officials::Put)
// is done by the Runtime view from the referee's pose.

using System;
using System.Collections.Generic;
using GameplayFootball.Blunted;
using static GameplayFootball.Blunted.BluntMath;
using static GameplayFootball.GameDefines;
using static GameplayFootball.AIfunctions;
using static GameplayFootball.e_SetPiece;
using static GameplayFootball.e_MatchPhase;
using Vector3 = GameplayFootball.Blunted.Vector3;

namespace GameplayFootball
{
    public struct RefereeBuffer
    {
        public bool active;
        public e_SetPiece desiredSetPiece;
        public int teamID;
        public ulong stopTime;
        public ulong prepareTime;
        public ulong startTime;
        public Vector3 restartPos;
        public Player taker;
        public bool endPhase;
    }

    public struct Foul
    {
        public Player foulPlayer;
        public Player foulVictim;
        /// <summary>0: nothing, 1: foul, 2: yellow, 3: red</summary>
        public int foulType;
        public bool advantage;
        public ulong foulTime;
        public Vector3 foulPosition;
        public bool hasBeenProcessed;
    }

    public sealed class Referee
    {
        readonly Match match;

        RefereeBuffer buffer;

        // throw-ins cause immediate new throw-ins, because ball is still outside the lines at the moment of throwing ;)
        int afterSetPieceRelaxTime_ms;

        // player, position at time of touch
        readonly Dictionary<Player, Vector3> offsidePlayers = new Dictionary<Player, Vector3>();

        Foul foul;

        public Referee(Match match)
        {
            this.match = match;

            buffer.desiredSetPiece = e_SetPiece_KickOff;
            buffer.teamID = 0;
            buffer.stopTime = 0;
            buffer.prepareTime = 0;
            buffer.startTime = buffer.prepareTime + 2000;
            buffer.restartPos = new Vector3(0);
            buffer.taker = null;
            buffer.endPhase = true;
            buffer.active = true;

            foul.foulPlayer = null;
            foul.foulType = 0;
            foul.advantage = false;
            foul.foulTime = 0;
            foul.hasBeenProcessed = true;

            afterSetPieceRelaxTime_ms = 0;
        }

        public RefereeBuffer GetBuffer() { return buffer; }
        public Player GetCurrentFoulPlayer() { return foul.foulPlayer; }
        public int GetCurrentFoulType() { return foul.foulType; }

        void Whistle(int whistleID)
        {
            // whistle[1] == whistle2.wav (short), whistle[3] == whistle3.wav (long, end of phase)
            match.RaiseSoundEvent(whistleID == 1 ? "whistle_short" : "whistle_long", 0.3f);
        }

        public void Process()
        {
            if (match.IsInPlay() && !match.IsInSetPiece())
            {
                Vector3 ballPos = match.GetBall().Predict(0);

                // some phase is over :[

                if (((match.GetMatchPhase() == e_MatchPhase_1stHalf && match.GetMatchTime_ms() > 2700000) ||
                     (match.GetMatchPhase() == e_MatchPhase_2ndHalf && match.GetMatchTime_ms() > 5400000) ||
                     (match.GetMatchPhase() == e_MatchPhase_1stExtraTime && match.GetMatchTime_ms() > 6300000) ||
                     (match.GetMatchPhase() == e_MatchPhase_2ndExtraTime && match.GetMatchTime_ms() > 7200000)) &&
                    ballPos.x < 10 && ballPos.x > -10)
                {
                    foul.advantage = false;
                    if (!CheckFoul())
                    {
                        match.StopPlay();
                        Whistle(3);

                        buffer.desiredSetPiece = e_SetPiece_KickOff;
                        buffer.stopTime = match.GetActualTime_ms();
                        buffer.prepareTime = match.GetActualTime_ms() + 3000;
                        buffer.startTime = buffer.prepareTime + 2000;
                        buffer.restartPos = new Vector3(0);
                        buffer.active = true;
                        buffer.endPhase = true;
                        if (match.GetMatchPhase() == e_MatchPhase_1stHalf || match.GetMatchPhase() == e_MatchPhase_1stExtraTime)
                        {
                            buffer.teamID = 1;
                        }
                        else
                        {
                            buffer.teamID = 0;
                        }

                        e_MatchPhase nextPhase = match.GetMatchPhase();
                        if (match.GetMatchPhase() == e_MatchPhase_1stHalf) nextPhase = e_MatchPhase_2ndHalf;
                        if (match.GetMatchPhase() == e_MatchPhase_2ndHalf) nextPhase = e_MatchPhase_1stExtraTime;
                        if (match.GetMatchPhase() == e_MatchPhase_1stExtraTime) nextPhase = e_MatchPhase_2ndExtraTime;
                        if (match.GetMatchPhase() == e_MatchPhase_2ndExtraTime) nextPhase = e_MatchPhase_Penalties;
                        match.SetMatchPhase(nextPhase);
                    }
                }

                // goal kick / corner

                if (Math.Abs(ballPos.x) > pitchHalfW + lineHalfW + 0.11)
                {
                    foul.advantage = false;
                    bool isFoul = false;
                    if (!match.IsGoalScored()) isFoul = CheckFoul(); else foul.foulType = 0;
                    if (isFoul == false)
                    {
                        match.StopPlay();

                        // corner, goal kick or kick off?
                        int lastSide = -1;
                        Team lastTouchTeam = match.GetLastTouchTeam();
                        if (lastTouchTeam == null) lastTouchTeam = match.GetTeam(0);
                        lastSide = lastTouchTeam.GetSide();

                        if (match.IsGoalScored())
                        {
                            buffer.desiredSetPiece = e_SetPiece_KickOff;
                            buffer.stopTime = match.GetActualTime_ms();
                            buffer.prepareTime = match.GetActualTime_ms() + 6000;
                            buffer.startTime = buffer.prepareTime + 2000;
                            buffer.restartPos = new Vector3(0, 0, 0);
                            buffer.teamID = Math.Abs(match.GetLastGoalTeamID() - 1);
                        }
                        else if ((ballPos.x > 0 && lastSide > 0) || (ballPos.x < 0 && lastSide < 0))
                        {
                            buffer.desiredSetPiece = e_SetPiece_Corner;
                            buffer.stopTime = match.GetActualTime_ms();
                            buffer.prepareTime = match.GetActualTime_ms() + 2000;
                            buffer.startTime = buffer.prepareTime + 2000;
                            float y = ballPos.y;
                            if (y > 0) y = pitchHalfH; else y = -pitchHalfH;
                            buffer.restartPos = new Vector3(pitchHalfW * lastSide, y, 0);
                            buffer.teamID = Math.Abs(lastTouchTeam.GetID() - 1);
                        }
                        else
                        {
                            buffer.desiredSetPiece = e_SetPiece_GoalKick;
                            buffer.stopTime = match.GetActualTime_ms();
                            buffer.prepareTime = match.GetActualTime_ms() + 2000;
                            buffer.startTime = buffer.prepareTime + 2000;
                            buffer.restartPos = new Vector3((float)(pitchHalfW * 0.92 * -lastSide), 0, 0);
                            buffer.teamID = Math.Abs(lastTouchTeam.GetID() - 1);
                        }

                        buffer.active = true;
                    }
                }

                // over sideline

                if (afterSetPieceRelaxTime_ms == 0)
                {
                    if (Math.Abs(ballPos.y) > pitchHalfH + lineHalfW + 0.11)
                    {
                        foul.advantage = false;
                        if (!CheckFoul())
                        {
                            match.StopPlay();
                            Team lastTouchTeam = match.GetLastTouchTeam();
                            if (lastTouchTeam == null) lastTouchTeam = match.GetTeam(0);
                            buffer.teamID = Math.Abs(lastTouchTeam.GetID() - 1);
                            buffer.desiredSetPiece = e_SetPiece_ThrowIn;
                            buffer.stopTime = match.GetActualTime_ms();
                            buffer.prepareTime = match.GetActualTime_ms() + 2000;
                            buffer.startTime = buffer.prepareTime + 2000;
                            buffer.restartPos.x = clamp(ballPos.x, -pitchHalfW + 0.6f, pitchHalfW - 0.6f);
                            if (ballPos.y > 0) buffer.restartPos.y = pitchHalfH;
                            if (ballPos.y <= 0) buffer.restartPos.y = -pitchHalfH;
                            buffer.restartPos.z = 0;
                            buffer.active = true;
                        }
                    }
                }

                CheckFoul();
            }
            else
            { // not in play, maybe something needs to happen?

                if (!match.IsInPlay() && !match.IsInSetPiece() && buffer.active == true)
                {
                    if (buffer.stopTime + 300 == match.GetActualTime_ms() && buffer.endPhase == false && buffer.desiredSetPiece != e_SetPiece_KickOff)
                    {
                        Whistle(1);
                    }

                    if (buffer.prepareTime == match.GetActualTime_ms())
                    {
                        if (buffer.endPhase == true)
                        {
                            if (match.GetMatchPhase() == e_MatchPhase_PreMatch)
                            {
                                match.SetMatchPhase(e_MatchPhase_1stHalf);
                            }
                            else
                            {
                                // game over conditions
                                if (match.GetMatchPhase() == e_MatchPhase_1stExtraTime)
                                {
                                    if (match.GetScore(0) != match.GetScore(1))
                                    {
                                        match.GameOver();
                                        return;
                                    }
                                }
                                if (match.GetMatchPhase() == e_MatchPhase_Penalties)
                                {
                                    match.GameOver();
                                    return;
                                }
                                match.RaiseMatchPhaseChange();
                            }
                            buffer.endPhase = false;
                        }

                        PrepareSetPiece(buffer.desiredSetPiece);
                    }

                    if (buffer.startTime == match.GetActualTime_ms())
                    {
                        // blow whistle and wait for set piece taker to touch the ball
                        Whistle(1);
                        match.StartPlay();
                        match.StartSetPiece();
                    }
                }
            }

            if (match.IsInSetPiece())
            {
                // check if set piece has been taken
                if (buffer.taker.TouchAnim() && !buffer.taker.TouchPending())
                {
                    buffer.active = false;
                    match.StopSetPiece();
                    match.GetTeam(0).GetController().PrepareSetPiece(e_SetPiece_None);
                    match.GetTeam(1).GetController().PrepareSetPiece(e_SetPiece_None);
                    afterSetPieceRelaxTime_ms = 400;
                    foul.foulPlayer = null;
                    foul.foulType = 0;

                    if (match.GetMatchPhase() == e_MatchPhase_PreMatch)
                    {
                        match.SetMatchPhase(e_MatchPhase_1stHalf);
                    }
                }
            }

            if (afterSetPieceRelaxTime_ms > 0) afterSetPieceRelaxTime_ms -= 10;
        }

        public void PrepareSetPiece(e_SetPiece setPiece)
        {
            // position players for set piece situation
            match.ResetSituation(buffer.restartPos);

            match.GetTeam(0).GetController().PrepareSetPiece(setPiece, buffer.teamID);
            match.GetTeam(1).GetController().PrepareSetPiece(setPiece, buffer.teamID);

            buffer.taker = match.GetTeam(buffer.teamID).GetController().GetPieceTaker();
        }

        public void AlterSetPiecePrepareTime(ulong newTime_ms)
        {
            if (buffer.active)
            {
                buffer.prepareTime = newTime_ms;
                buffer.startTime = buffer.prepareTime + 2000;
            }
        }

        public void BallTouched()
        {
            // check for offside player receiving the ball

            int lastTouchTeamID = match.GetLastTouchTeamID();
            if (lastTouchTeamID == -1) return; // shouldn't happen really ;)
            if (match.IsInPlay() && !match.IsInSetPiece() && buffer.active == false && match.GetTeam(Math.Abs(lastTouchTeamID - 1)).GetActivePlayerCount() > 1)
            { // disable if only 1 player: that's debug mode with only keeper
                // (std::map keyed on Player*: at most one entry can match, so the iteration order does not matter)
                Player lastTouchPlayer = match.GetTeam(lastTouchTeamID).GetLastTouchPlayer();
                if (lastTouchPlayer != null && offsidePlayers.TryGetValue(lastTouchPlayer, out Vector3 offsidePosition))
                {
                    foul.advantage = false;
                    if (!CheckFoul())
                    {
                        // uooooga uooooga offside!
                        match.StopPlay();
                        buffer.desiredSetPiece = e_SetPiece_FreeKick;
                        buffer.stopTime = match.GetActualTime_ms();
                        buffer.prepareTime = match.GetActualTime_ms() + 2000;
                        buffer.startTime = buffer.prepareTime + 2000;
                        buffer.restartPos = offsidePosition;
                        buffer.teamID = Math.Abs(lastTouchTeamID - 1);
                        buffer.active = true;
                        match.SpamMessage("offside!");
                    }
                }
            }

            offsidePlayers.Clear();

            if (match.IsInPlay() &&
                (buffer.active == false ||
                 (buffer.active == true && buffer.desiredSetPiece != e_SetPiece_ThrowIn)))
            {
                // check for offside players at moment of touch
                float offside = AI_GetOffsideLine(match, match.GetMentalImage(0), Math.Abs(lastTouchTeamID - 1));
                List<Player> players = new List<Player>();
                Team team = match.GetTeam(lastTouchTeamID);
                match.GetTeam(lastTouchTeamID).GetActivePlayers(players);
                for (int i = 0; i < players.Count; i++)
                {
                    if (players[i] != team.GetLastTouchPlayer())
                    {
                        if (players[i].GetPosition().x * team.GetSide() < offside * team.GetSide() - 0.20/*relax*/)
                        {
                            if (!offsidePlayers.ContainsKey(players[i])) offsidePlayers.Add(players[i], players[i].GetPosition());
                        }
                    }
                }
            }
        }

        /// <summary>1 == standing tackle resulting in little trip, 2 == standing tackle resulting in fall, 3 == sliding tackle</summary>
        public void TripNotice(Player tripee, Player tripper, int tackleType)
        {
            if (buffer.active) return;

            if (tackleType == 2)
            { // standing tackle
                if (tripee.GetTeam().GetFadingTeamPossessionAmount() > 1.1 &&
                    (tripper.GetCurrentFunctionType() == e_FunctionType.e_FunctionType_Interfere || tripper.GetCurrentFunctionType() == e_FunctionType.e_FunctionType_Sliding) &&
                    (tripee.GetPosition() - match.GetBall().Predict(0).Get2D()).GetLength() < 2.0 &&
                    tripper.GetTeam().GetID() != tripee.GetTeam().GetID())
                {
                    // uooooga uooooga foul!
                    foul.foulType = 1;
                    foul.advantage = true;
                    foul.foulPlayer = tripper;
                    foul.foulVictim = tripee;
                    foul.foulTime = match.GetActualTime_ms();
                    foul.foulPosition = tripee.GetPosition();
                    foul.hasBeenProcessed = false;
                    if (!GameGlobals.IsReleaseVersion()) match.SpamMessage("advantage", 2000);
                }
            }
            else if (tackleType == 3 && (tripper != foul.foulPlayer || foul.foulType == 0))
            { // sliding tackle

                if (unchecked(match.GetActualTime_ms() - tripper.GetLastTouchTime_ms()) > 600 &&
                    tripper.GetCurrentFunctionType() == e_FunctionType.e_FunctionType_Sliding &&
                    tripper.GetTeam().GetID() != tripee.GetTeam().GetID() && (match.GetBall().Predict(0) - tripee.GetPosition()).GetLength() < 8.0)
                {
                    float severity = 1.0f;
                    if (tripper.TouchAnim())
                    {
                        // fabs(int) is double; clamp narrows to float; pow(float, double) is double
                        double frameFactor = Math.Abs((double)(tripper.GetTouchFrame() - tripper.GetCurrentFrame())) / tripper.GetTouchFrame();
                        severity = (float)(Math.Pow(clamp((float)frameFactor, 0.0f, 1.0f), 0.7) * 0.5);
                        severity = (float)(severity + NormalizedClamp((match.GetBall().Predict(0) - tripper.GetTouchPos()).GetLength(), 0.0f, 2.0f) * 0.5);
                    }
                    // from behind?
                    severity = (float)(severity + ((tripee.GetPosition() - tripper.GetPosition()).GetNormalized(0).GetDotProduct(tripee.GetDirectionVec()) * 0.5 + 0.5));

                    if (severity > 1.0)
                    {
                        // uooooga uooooga foul!
                        foul.foulType = 1;
                        foul.advantage = true;
                        foul.foulPlayer = tripper;
                        foul.foulVictim = tripee;
                        foul.foulTime = match.GetActualTime_ms();
                        foul.foulPosition = tripee.GetPosition();
                        foul.hasBeenProcessed = false;
                        if (severity > 1.4) foul.foulType = 2;
                        if (severity > 2.0)
                        {
                            foul.foulType = 3;
                            foul.advantage = false;
                        }
                        else
                        {
                            if (!GameGlobals.IsReleaseVersion()) match.SpamMessage("advantage", 3000);
                        }
                    }
                }
            }
        }

        public bool CheckFoul()
        {
            bool penalty = false;
            if (foul.foulType != 0)
            {
                if (Math.Abs(foul.foulPosition.y) < 20.15 - lineHalfW && foul.foulPosition.x * -foul.foulVictim.GetTeam().GetSide() > pitchHalfW - 16.5 + lineHalfW) penalty = true;
            }

            if (foul.advantage)
            {
                if (penalty)
                {
                    foul.advantage = false;
                }
                else
                {
                    if (unchecked(match.GetActualTime_ms() - 600) > foul.foulTime)
                    {
                        if (unchecked(match.GetActualTime_ms() - 3000) > foul.foulTime)
                        {
                            // cancel foul, advantage took long enough
                            foul.foulPlayer = null;
                            foul.foulType = 0;
                        }
                        else
                        {
                            // calculate if there's advantage still
                            if (foul.foulVictim.GetTeam().GetFadingTeamPossessionAmount() < 1.0)
                            {
                                foul.advantage = false;
                            }
                        }
                    }
                }
            }

            if (foul.foulType != 0 && foul.advantage == false && !foul.hasBeenProcessed)
            {
                match.StopPlay();
                if (!penalty)
                {
                    buffer.desiredSetPiece = e_SetPiece_FreeKick;
                    buffer.stopTime = match.GetActualTime_ms();
                    buffer.prepareTime = match.GetActualTime_ms() + 2000;
                    if (foul.foulType >= 2) buffer.prepareTime += 10000;
                    buffer.startTime = buffer.prepareTime + 2000;
                    buffer.restartPos = foul.foulPosition;
                }
                else
                {
                    buffer.desiredSetPiece = e_SetPiece_Penalty;
                    buffer.stopTime = match.GetActualTime_ms();
                    buffer.prepareTime = match.GetActualTime_ms() + 2000;
                    if (foul.foulType >= 2) buffer.prepareTime += 10000;
                    buffer.startTime = buffer.prepareTime + 2000;
                    buffer.restartPos = new Vector3((float)((pitchHalfW - 11.0) * foul.foulPlayer.GetTeam().GetSide()), 0, 0);
                }
                buffer.teamID = foul.foulVictim.GetTeam().GetID();
                buffer.active = true;
                string spamMessage = "foul!";
                if (foul.foulType == 2)
                {
                    spamMessage += " yellow card";
                    foul.foulPlayer.GiveYellowCard(match.GetActualTime_ms() + 6000); // need to find out proper moment
                }
                if (foul.foulType == 3)
                {
                    spamMessage += " red card!!!";
                    foul.foulPlayer.GiveRedCard(match.GetActualTime_ms() + 6000); // need to find out proper moment
                }
                match.SpamMessage(spamMessage);

                foul.hasBeenProcessed = true;

                return true;
            }

            return false;
        }
    }

    public enum e_OfficialType
    {
        e_OfficialType_Referee,
        e_OfficialType_Linesman
    }

    public sealed class PlayerOfficial : PlayerBase, IHumanoidPlayer
    {
        readonly e_OfficialType officialType;

        public PlayerOfficial(e_OfficialType officialType, Match match, PlayerData playerData) : base(match, playerData)
        {
            this.officialType = officialType;
        }

        public HumanoidBase CastHumanoid() { return humanoid; }
        public RefereeController CastController() { return (RefereeController)controller; }
        public e_OfficialType GetOfficialType() { return officialType; }

        public override void Activate(Node humanoidSourceNode, Node fullbodySourceNode, SortedDictionary<Vector3, Vector3> colorCoords, AnimCollection animCollection)
        {
            isActive = true;
            humanoid = new HumanoidBase(this, match, humanoidSourceNode, fullbodySourceNode, colorCoords, animCollection, GameGlobals.GetFileSystem(), null, 0);

            CastHumanoid().ResetPosition(new Vector3(0), new Vector3(0));

            controller = new RefereeController(match);
            CastController().SetPlayer(this);
        }

        public override void Process()
        {
            CastController().Process();
            CastHumanoid().Process();
        }

        // ------------------------------------------------------------------------------------------- IHumanoidPlayer
        // HumanoidBase only uses the PlayerBase part of its player; officials are not part of a team.
        IHumanoidTeam IHumanoidPlayer.GetTeam() { return null; }
        float IHumanoidPlayer.GetPlayerHeight() { return playerData.GetHeight(); }
        IHumanoidController IHumanoidPlayer.GetController() { return GetController(); }
        IHumanoidController IHumanoidPlayer.GetExternalController() { return GetExternalController(); }
        bool IHumanoidPlayer.HasPossession() { return false; }
        bool IHumanoidPlayer.AllowLastDitch(bool includingPossessionAmount) { return false; }
        void IHumanoidPlayer.UpdatePossessionStats(bool onInterval) { }
        float IHumanoidPlayer.GetClosestOpponentDistance() { return 1000000.0f; }
        FormationEntry IHumanoidPlayer.GetFormationEntry() { return new FormationEntry(); }
        int IHumanoidPlayer.GetTimeNeededToGetToBall_ms() { return 1000000; }
        int IHumanoidPlayer.GetTimeNeededToGetToBall_optimistic_ms() { return 1000000; }
        int IHumanoidPlayer.GetDesiredTimeToBall_ms() { return 1000000; }
        void IHumanoidPlayer.TriggerControlledBallCollision() { }
        bool IHumanoidPlayer.IsControlledBallCollisionTriggered() { return false; }
        void IHumanoidPlayer.ResetControlledBallCollisionTrigger() { }
    }

    public sealed class Officials
    {
        readonly Match match;
        readonly PlayerOfficial referee;
        readonly PlayerOfficial[] linesmen = new PlayerOfficial[2];
        readonly PlayerData playerData;

        public Officials(Match match, Node playerNode, Node fullbodySourceNode, SortedDictionary<Vector3, Vector3> colorCoords, AnimCollection animCollection)
        {
            this.match = match;

            playerData = new PlayerData();
            referee = new PlayerOfficial(e_OfficialType.e_OfficialType_Referee, match, playerData);
            linesmen[0] = new PlayerOfficial(e_OfficialType.e_OfficialType_Linesman, match, playerData);
            linesmen[1] = new PlayerOfficial(e_OfficialType.e_OfficialType_Linesman, match, playerData);

            referee.Activate(playerNode, fullbodySourceNode, colorCoords, animCollection);
            linesmen[0].Activate(playerNode, fullbodySourceNode, colorCoords, animCollection);
            linesmen[1].Activate(playerNode, fullbodySourceNode, colorCoords, animCollection);

            referee.CastHumanoid().ResetPosition(new Vector3(10, -10, 0), new Vector3(0));
            linesmen[0].CastHumanoid().ResetPosition(new Vector3(25, -36.5f, 0), new Vector3(0));
            linesmen[1].CastHumanoid().ResetPosition(new Vector3(-25, 36.5f, 0), new Vector3(0));
        }

        public void GetPlayers(List<PlayerBase> players)
        {
            players.Add(referee);
            players.Add(linesmen[0]);
            players.Add(linesmen[1]);
        }

        public PlayerOfficial GetReferee() { return referee; }
        public PlayerOfficial GetLinesmanNorth() { return linesmen[0]; }
        public PlayerOfficial GetLinesmanSouth() { return linesmen[1]; }

        public void Process()
        {
            referee.Process();
            linesmen[0].Process();
            linesmen[1].Process();
        }

        public void PreparePutBuffers(ulong snapshotTime_ms)
        {
            referee.PreparePutBuffers(snapshotTime_ms);
            linesmen[0].PreparePutBuffers(snapshotTime_ms);
            linesmen[1].PreparePutBuffers(snapshotTime_ms);
        }

        public void FetchPutBuffers(ulong putTime_ms)
        {
            referee.FetchPutBuffers(putTime_ms);
            linesmen[0].FetchPutBuffers(putTime_ms);
            linesmen[1].FetchPutBuffers(putTime_ms);
        }

        public void Put()
        {
            referee.Put();
            linesmen[0].Put();
            linesmen[1].Put();
        }

        /// <summary>Officials::Put card part: 2 = yellow, 3 = red, 0 = no card shown. The view attaches the card to the
        /// referee's "right_elbow" ("left_elbow" for mirrored anims) at offset (0.04, 0, -0.25) in that bone's frame.</summary>
        public int GetShownCard()
        {
            if (referee.GetCurrentFunctionType() == e_FunctionType.e_FunctionType_Special && (match.GetReferee().GetCurrentFoulType() == 2 || match.GetReferee().GetCurrentFoulType() == 3))
            {
                return match.GetReferee().GetCurrentFoulType();
            }
            return 0;
        }
    }
}
