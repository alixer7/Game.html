// Port of src/onthepitch/team.{hpp,cpp} and humangamer.{hpp,cpp}.
// Original: written by bastiaan konings schuiling 2008 - 2015, public domain.
//
// Presentation (team scene node, kit textures, Put2D/Hide2D) lives in the Runtime layer; the team keeps the kit
// file names it would have loaded so the view can apply them. InitPlayers receives the loaded player template
// instead of loading "media/objects/players/player.object" itself (the match loads it once for both teams).

using System;
using System.Collections.Generic;
using GameplayFootball.Blunted;
using static GameplayFootball.Blunted.BluntMath;
using static GameplayFootball.GameDefines;
using static GameplayFootball.AIfunctions;
using Vector3 = GameplayFootball.Blunted.Vector3;

namespace GameplayFootball
{
    public sealed class HumanGamer
    {
        readonly Team team;
        readonly IHIDevice hid;
        readonly HumanController controller;
        readonly e_PlayerColor playerColor;
        Player selectedPlayer;

        public HumanGamer(Team team, IHIDevice hid, e_PlayerColor color)
        {
            this.team = team;
            this.hid = hid;
            playerColor = color;
            controller = new HumanController(team.GetMatch(), hid);

            selectedPlayer = null;
            SetSelectedPlayerID(-1);
        }

        /// <summary>~HumanGamer</summary>
        public void Exit()
        {
            if (selectedPlayer != null)
            {
                selectedPlayer.SetExternalController(null);
                selectedPlayer.SetDebug(false);
            }
        }

        public int GetSelectedPlayerID() { return selectedPlayer != null ? selectedPlayer.GetID() : -1; }
        public Player GetSelectedPlayer() { return selectedPlayer; }
        public IHIDevice GetHIDevice() { return hid; }
        public HumanController GetHumanController() { return controller; }
        public e_PlayerColor GetPlayerColor() { return playerColor; }

        public void SetSelectedPlayerID(int id)
        {
            if (selectedPlayer != null)
            {
                if (selectedPlayer.GetID() == id) return;
                selectedPlayer.SetExternalController(null);
                selectedPlayer.SetDebug(false);
            }
            if (id != -1)
            {
                selectedPlayer = team.GetPlayer(id);
                selectedPlayer.SetExternalController(controller);
                if (team.GetID() == 0)
                {
                    selectedPlayer.SetDebug(true);
                }
            }
            else
            {
                selectedPlayer = null;
            }
        }
    }

    public sealed class Team : IHumanoidTeam
    {
        readonly int id;
        readonly Match match;
        readonly TeamData teamData;

        bool hasPossession;
        int timeNeededToGetToBall_ms;
        Player designatedTeamPossessionPlayer;

        float teamPossessionAmount;
        float fadingTeamPossessionAmount;

        readonly TeamAIController teamController;

        readonly List<Player> players = new List<Player>();
        int activePlayerCount;

        readonly List<HumanGamer> humanGamers = new List<HumanGamer>();

        // humanGamers index whose turn it is; first == due next
        readonly LinkedList<int> switchPriority = new LinkedList<int>();

        readonly Player[] lastTouchPlayers = new Player[(int)e_TouchType.e_TouchType_SIZE];
        Player lastTouchPlayer;
        e_TouchType lastTouchType;

        /// <summary>Kit texture of the field players (Resource&lt;Surface&gt; kit in the original).</summary>
        string kit = "";

        public Team(int id, Match match, TeamData teamData)
        {
            System.Diagnostics.Debug.Assert(id == 0 || id == 1);
            this.id = id;
            this.match = match;
            this.teamData = teamData;

            teamController = new TeamAIController(this);

            timeNeededToGetToBall_ms = 100;
            hasPossession = false;

            teamPossessionAmount = 1.0f;
            fadingTeamPossessionAmount = 1.0f;

            for (int i = 0; i < (int)e_TouchType.e_TouchType_SIZE; i++) lastTouchPlayers[i] = null;
            lastTouchPlayer = null;
            lastTouchType = e_TouchType.e_TouchType_None;
        }

        public void Exit()
        {
            for (int i = 0; i < humanGamers.Count; i++) humanGamers[i].Exit();
            humanGamers.Clear();
            players.Clear(); // the players (and their humanoids) are garbage collected
        }

        public void InitPlayers(Node playerNode, Node fullbodyNode, SortedDictionary<Vector3, Vector3> colorCoords)
        {
            activePlayerCount = playerNum;

            // load all players in the team, even the players who sit on the bench. aww.
            for (int i = 0; i < teamData.GetPlayerNum(); i++)
            {
                PlayerData playerData = teamData.GetPlayerData(i);
                Player player = new Player(this, playerData);
                players.Add(player);

                if (i < activePlayerCount)
                {
                    // activate playerCount players (the starting eleven, usually)
                    string kitFilename;
                    if (GetFormationEntry(player.GetID()).role != e_PlayerRole.e_PlayerRole_GK)
                    {
                        kitFilename = GetTeamData().GetKitUrl() + "_kit_0" + GameGlobals.GetTeamKitNum(GetID()) + ".png";
                        if (!FileExists(kitFilename)) kitFilename = (GetID() == 0) ? "media/textures/almost_white.png" : "media/textures/almost_black.png";
                    }
                    else
                    {
                        kitFilename = "media/objects/players/textures/goalie_kit.png";
                    }
                    kit = kitFilename;
                    player.SetKit(kit);
                    player.Activate(playerNode, fullbodyNode, colorCoords, match.GetAnimCollection());
                }
            }

            designatedTeamPossessionPlayer = players[0];
        }

        static bool FileExists(string path)
        {
            IGameFileSystem fs = GameGlobals.GetFileSystem();
            return fs != null && fs.Exists(path);
        }

        public Match GetMatch() { return match; }
        public TeamAIController GetController() { return teamController; }
        public int GetID() { return id; }
        public TeamData GetTeamData() { return teamData; }
        public string GetKit() { return kit; }

        public int GetSide()
        {
            int side = 0;
            if (id == 0) side = -1;
            if (id == 1) side = 1;

            // -1 == left, 1 == right
            e_MatchPhase phase = match.GetMatchPhase();
            if (phase == e_MatchPhase.e_MatchPhase_2ndHalf || phase == e_MatchPhase.e_MatchPhase_2ndExtraTime) side *= -1;

            return side;
        }

        public Player GetPlayer(int player_id)
        {
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i].GetID() == player_id) return players[i];
            }
            // id not found
            return null;
        }

        public PlayerData GetPlayerData(int playerID)
        {
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i].GetID() == playerID) return teamData.GetPlayerData(i);
            }
            System.Diagnostics.Debug.Assert(false);
            return null;
        }

        public FormationEntry GetFormationEntry(int playerID)
        {
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i].GetID() == playerID) return teamData.GetFormationEntry(i);
            }
            System.Diagnostics.Debug.Assert(false);
            return new FormationEntry();
        }

        public void SetFormationEntry(int playerID, FormationEntry entry)
        {
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i].GetID() == playerID) teamData.SetFormationEntry(i, entry);
            }
        }

        public List<Player> GetAllPlayers() { return players; }
        public void GetAllPlayers(List<Player> allPlayers) { allPlayers.AddRange(players); }

        public void GetActivePlayers(List<Player> activePlayers)
        {
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i].IsActive()) activePlayers.Add(players[i]);
            }
        }

        public int GetActivePlayerCount() { return activePlayerCount; }

        public uint GetHumanGamerCount() { return (uint)humanGamers.Count; }
        public List<HumanGamer> GetHumanGamers() { return humanGamers; }

        public void AddHumanGamer(IHIDevice hid, e_PlayerColor color)
        {
            HumanGamer humanGamer = new HumanGamer(this, hid, color);

            humanGamers.Add(humanGamer);

            humanGamer.SetSelectedPlayerID(AI_GetClosestPlayer(this, match.GetBall().Predict(0).Get2D(), true).GetID());

            switchPriority.AddLast(humanGamers.Count - 1);
            designatedTeamPossessionPlayer = AI_GetClosestPlayer(this, match.GetBall().Predict(0).Get2D(), false);
        }

        public void DeleteHumanGamers()
        {
            for (int i = 0; i < humanGamers.Count; i++) humanGamers[i].Exit();
            humanGamers.Clear();
            switchPriority.Clear();
        }

        public e_PlayerColor GetPlayerColor(int playerID)
        {
            for (int h = 0; h < humanGamers.Count; h++)
            {
                if (humanGamers[h].GetSelectedPlayerID() == playerID) return humanGamers[h].GetPlayerColor();
            }
            return e_PlayerColor.e_PlayerColor_Default;
        }

        public bool IsHumanControlled(int playerID)
        {
            for (int h = 0; h < humanGamers.Count; h++)
            {
                if (humanGamers[h].GetSelectedPlayerID() == playerID) return true;
            }
            return false;
        }

        public bool HasPossession() { return hasPossession; }
        public bool HasUniquePossession() { return HasPossession() && !match.GetTeam(Math.Abs(id - 1)).HasPossession(); }
        public int GetTimeNeededToGetToBall_ms() { return timeNeededToGetToBall_ms; }
        public int GetBestPossessionPlayerID() { return GetBestPossessionPlayer().GetID(); }
        public Player GetDesignatedTeamPossessionPlayer() { return designatedTeamPossessionPlayer; }

        public Player GetBestPossessionPlayer()
        {
            int bestTime_ms = 10000000;
            Player bestPlayer = null;
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i].IsActive())
                {
                    int time_ms = players[i].GetTimeNeededToGetToBall_ms();
                    if (time_ms < bestTime_ms)
                    {
                        bestTime_ms = time_ms;
                        bestPlayer = players[i];
                    }
                }
            }
            System.Diagnostics.Debug.Assert(bestPlayer != null);
            return bestPlayer;
        }

        public float GetTeamPossessionAmount() { return teamPossessionAmount; }
        public float GetFadingTeamPossessionAmount() { return fadingTeamPossessionAmount; }
        public void SetFadingTeamPossessionAmount(float value) { fadingTeamPossessionAmount = clamp(value, 0.5f, 1.5f); }

        public void SetLastTouchPlayer(Player player, e_TouchType touchType = e_TouchType.e_TouchType_Intentional_Kicked)
        {
            lastTouchPlayers[(int)touchType] = player;
            lastTouchPlayer = player;
            lastTouchType = touchType;
            player.SetLastTouchTime_ms(match.GetActualTime_ms());
            player.SetLastTouchType(lastTouchType);
            match.SetLastTouchTeamID(GetID(), touchType);
        }

        public Player GetLastTouchPlayer(e_TouchType touchType) { return lastTouchPlayers[(int)touchType]; }
        public Player GetLastTouchPlayer() { return lastTouchPlayer; }
        public ulong GetLastTouchTime_ms() { return lastTouchPlayer != null ? lastTouchPlayer.GetLastTouchTime_ms() : 0; }
        public e_TouchType GetLastTouchType() { return lastTouchType; }
        public float GetLastTouchBias(int decay_ms, ulong time_ms = 0) { return lastTouchPlayer != null ? lastTouchPlayer.GetLastTouchBias(decay_ms, time_ms) : 0; }

        public void ResetSituation(Vector3 focusPos)
        {
            timeNeededToGetToBall_ms = 100;
            hasPossession = false;

            teamPossessionAmount = 1.0f;
            fadingTeamPossessionAmount = 1.0f;

            for (int i = 0; i < (int)e_TouchType.e_TouchType_SIZE; i++) lastTouchPlayers[i] = null;
            lastTouchPlayer = null;
            lastTouchType = e_TouchType.e_TouchType_None;

            designatedTeamPossessionPlayer = players[0];

            for (int i = 0; i < players.Count; i++)
            {
                if (players[i].IsActive()) players[i].ResetSituation(focusPos);
            }

            GetController().Reset();
        }

        public void HumanGamersSelectAnyone()
        {
            // make sure all human gamers have a player selected
            if (match.IsInPlay())
            {
                for (int i = 0; i < humanGamers.Count; i++)
                {
                    if (humanGamers[i].GetSelectedPlayerID() == -1)
                    {
                        int playerID = AI_GetClosestPlayer(this, match.GetBall().Predict(0).Get2D(), true).GetID();
                        humanGamers[i].SetSelectedPlayerID(playerID);
                    }
                }
            }
        }

        public void SelectPlayer(Player player)
        {
            if (!IsHumanControlled(player.GetID()) && humanGamers.Count != 0)
            { // already selected
                int first = switchPriority.First.Value;
                humanGamers[first].SetSelectedPlayerID(player.GetID());
                switchPriority.AddLast(first);
                switchPriority.RemoveFirst();
            }
            designatedTeamPossessionPlayer = player;
        }

        public void DeselectPlayer(Player player)
        {
            for (int i = 0; i < humanGamers.Count; i++)
            {
                int selectedPlayerID = humanGamers[i].GetSelectedPlayerID();
                if (selectedPlayerID == player.GetID())
                {
                    Player somePlayer = AI_GetClosestPlayer(this, player.GetPosition(), true, player);
                    if (somePlayer != null) humanGamers[i].SetSelectedPlayerID(somePlayer.GetID());
                    else humanGamers[i].SetSelectedPlayerID(-1);
                }
            }
        }

        public void RelaxFatigue(float howMuch)
        {
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i].IsActive()) players[i].RelaxFatigue(howMuch);
            }
        }

        public void Process()
        {
            if (!match.GetPause())
            {
                teamPossessionAmount = (float)(match.GetTeam(Math.Abs(GetID() - 1)).GetTimeNeededToGetToBall_ms() + 1500) / (float)(GetTimeNeededToGetToBall_ms() + 1500);
                float tmpFadingTeamPossessionAmount = fadingTeamPossessionAmount * 0.995f + clamp(teamPossessionAmount, 0.5f, 1.5f) * 0.005f;
                fadingTeamPossessionAmount += clamp(tmpFadingTeamPossessionAmount - fadingTeamPossessionAmount, -0.005f, 0.005f); // maximum change per 10ms

                if (!match.IsInPlay() || match.IsInSetPiece() || match.GetBallRetainer() != null)
                {
                    if (match.GetBallRetainer() != null)
                    {
                        fadingTeamPossessionAmount = teamPossessionAmount = (match.GetBallRetainer().GetTeamID() == GetID()) ? 1.5f : 0.5f;
                    }
                    else
                    {
                        fadingTeamPossessionAmount = teamPossessionAmount = (match.GetBestPossessionTeamID() == GetID()) ? 1.5f : 0.5f;
                    }
                }

                HumanGamersSelectAnyone();

                if (match.IsInPlay() && !match.IsInSetPiece())
                {
                    teamController.Process();

                    if ((match.GetActualTime_ms() + 200 * (ulong)id) % 400 == 0)
                    {
                        teamController.CalculateDynamicRoles();
                    }

                    if ((match.GetActualTime_ms() + 200 * (ulong)id + 100) % 400 == 0)
                    {
                        teamController.CalculateManMarking();
                    }
                }

                for (int i = 0; i < players.Count; i++)
                {
                    if (players[i].IsActive()) players[i].Process();
                }

                if (match.IsInPlay())
                {
                    for (int i = 0; i < humanGamers.Count; i++)
                    {
                        // switch button
                        int selectedPlayerID = humanGamers[i].GetSelectedPlayerID();
                        Player selectedPlayer = GetPlayer(selectedPlayerID);
                        System.Diagnostics.Debug.Assert(selectedPlayer != null);

                        if (humanGamers[i].GetHIDevice().GetButton(e_ButtonFunction.e_ButtonFunction_Switch) &&
                            !humanGamers[i].GetHIDevice().GetPreviousButtonState(e_ButtonFunction.e_ButtonFunction_Switch) &&
                            // don't switch if we are both best AND designated possession player. unless opponent team has ball.
                            (!(selectedPlayerID == GetBestPossessionPlayerID() && selectedPlayerID == designatedTeamPossessionPlayer.GetID()) || GetTeamPossessionAmount() < 1.0f) &&
                            !selectedPlayer.HasUniquePossession())
                        {
                            int targetPlayerID = -1;
                            Player targetPlayer = null;

                            if (!IsHumanControlled(designatedTeamPossessionPlayer.GetID()) && match.GetBestPossessionTeamID() == GetID())
                            {
                                targetPlayer = designatedTeamPossessionPlayer;
                            }
                            else if (!IsHumanControlled(GetBestPossessionPlayer().GetID()) && match.GetBestPossessionTeamID() == GetID())
                            {
                                targetPlayer = GetBestPossessionPlayer();
                            }
                            else
                            {
                                targetPlayer = AI_GetBestSwitchTargetPlayer(match, this, humanGamers[i].GetHIDevice().GetDirection());
                                if (targetPlayer != null)
                                    if (IsHumanControlled(targetPlayer.GetID())) targetPlayer = null;
                            }
                            if (targetPlayer == GetGoalie()) targetPlayer = null; // can not be goalie in current version, at least not during play, unless being directly passed to by teammate

                            if (targetPlayer != null) targetPlayerID = targetPlayer.GetID();
                            if (targetPlayerID != -1) humanGamers[i].SetSelectedPlayerID(targetPlayerID);
                        }
                    }
                }
                else
                {
                    // make sure all human gamers don't have a player selected
                    for (int i = 0; i < humanGamers.Count; i++)
                    {
                        if (humanGamers[i].GetSelectedPlayerID() != -1) humanGamers[i].SetSelectedPlayerID(-1);
                    }
                }

                int designatedPlayerTime_ms = designatedTeamPossessionPlayer.GetTimeNeededToGetToBall_ms();
                Player bestPlayer = GetBestPossessionPlayer();
                int oppTime_ms = match.GetTeam(Math.Abs(GetID() - 1)).GetTimeNeededToGetToBall_ms();
                if (designatedTeamPossessionPlayer != bestPlayer)
                {
                    // switch only if other player is somewhat better, to overcome possession-chaos
                    int bestPlayerTime_ms = bestPlayer.GetTimeNeededToGetToBall_ms();
                    float timeRating = (float)(bestPlayerTime_ms + 500) / (float)(designatedPlayerTime_ms + 500);

                    if (bestPlayer.HasPossession()) timeRating *= 0.5f;
                    if (designatedTeamPossessionPlayer.HasPossession()) timeRating /= 0.5f;

                    if (IsHumanControlled(bestPlayer.GetID())) timeRating *= 0.8f;
                    if (IsHumanControlled(designatedTeamPossessionPlayer.GetID())) timeRating /= 0.8f;

                    // current player can get to the ball before the closest opponent: less need to switch
                    if (IsHumanControlled(bestPlayer.GetID()) == false && designatedPlayerTime_ms < oppTime_ms - 100)
                    {
                        timeRating += 0.2f;
                        timeRating *= 1.2f;
                    }

                    if (timeRating < 0.8f)
                    {
                        designatedTeamPossessionPlayer = bestPlayer;
                    }
                }
            }
        }

        public void PreparePutBuffers(ulong snapshotTime_ms)
        {
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i].IsActive()) players[i].PreparePutBuffers(snapshotTime_ms);
            }
        }

        public void FetchPutBuffers(ulong putTime_ms)
        {
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i].IsActive()) players[i].FetchPutBuffers(putTime_ms);
            }
        }

        public void Put()
        {
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i].IsActive()) players[i].Put();
            }
        }

        public void UpdatePossessionStats()
        {
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i].IsActive()) players[i].UpdatePossessionStats();
            }

            // possession?
            hasPossession = false;
            timeNeededToGetToBall_ms = 100000;
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i].IsActive())
                {
                    if (players[i].HasPossession()) hasPossession = true;
                    if (players[i].GetTimeNeededToGetToBall_ms() < timeNeededToGetToBall_ms) timeNeededToGetToBall_ms = players[i].GetTimeNeededToGetToBall_ms();
                }
            }
        }

        public void UpdateSwitch()
        {
            // lose turn on ball possession
            if (match.IsInPlay() && humanGamers.Count > 1)
            {
                int myTurn = switchPriority.First.Value;
                if (humanGamers[myTurn].GetSelectedPlayerID() == match.GetDesignatedPossessionPlayer().GetID())
                {
                    switchPriority.RemoveFirst();
                    switchPriority.AddLast(myTurn);
                }
            }

            // autoswitch on proximity: "recently disabled" in the original

            // team player in possession is not human selected
            if (match.IsInPlay() && humanGamers.Count > 0)
            {
                if (!IsHumanControlled(designatedTeamPossessionPlayer.GetID()) && (designatedTeamPossessionPlayer.HasUniquePossession() || match.IsInSetPiece()))
                {
                    if (designatedTeamPossessionPlayer != GetGoalie())
                    {
                        SelectPlayer(designatedTeamPossessionPlayer);
                    }
                }
            }
        }

        public Player GetGoalie()
        {
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i].IsActive())
                {
                    if (players[i].GetFormationEntry().role == e_PlayerRole.e_PlayerRole_GK) return players[i];
                }
            }
            return null;
        }

        public void SetKitNumber(int num)
        {
            string kitNumberString = num.ToString();
            if (kitNumberString.Length < 2) kitNumberString = "0" + kitNumberString;
            string kitFilename = GetTeamData().GetKitUrl() + "_kit_" + kitNumberString + ".png";
            if (!FileExists(kitFilename)) kitFilename = GetID() == 0 ? "media/textures/white.png" : "media/textures/black.png";

            // new kits on the block!
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i].IsActive())
                {
                    if (players[i].GetFormationEntry().role != e_PlayerRole.e_PlayerRole_GK) players[i].SetKit(kitFilename);
                }
            }

            kit = kitFilename;
        }

        // ------------------------------------------------------------------------------------------- IHumanoidTeam
        IHumanoidMatch IHumanoidTeam.GetMatch() { return match; }
        void IHumanoidTeam.SetLastTouchPlayer(IHumanoidPlayer player, e_TouchType touchType) { SetLastTouchPlayer((Player)player, touchType); }
        IHumanoidPlayer IHumanoidTeam.GetLastTouchPlayer() { return lastTouchPlayer; }
        void IHumanoidTeam.SelectPlayer(IHumanoidPlayer player) { SelectPlayer((Player)player); }
        IHumanoidPlayer IHumanoidTeam.GetDesignatedTeamPossessionPlayer() { return designatedTeamPossessionPlayer; }
    }
}
