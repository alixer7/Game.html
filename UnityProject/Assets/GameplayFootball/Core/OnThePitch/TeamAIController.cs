// Port of src/onthepitch/teamAIcontroller.{hpp,cpp}: team tactics, formation positions, dynamic roles, man marking,
// offside trap, set piece positioning, attacking runs, team pressure and keeper rush.
// Original: written by bastiaan konings schuiling 2008 - 2015, public domain.
//
// Float/double promotions follow the original (double literals such as 0.98 or 0.6 make the expression double and
// are narrowed on assignment); see PORTING_NOTES.md section 3.

using System;
using System.Collections.Generic;
using GameplayFootball.Blunted;
using static GameplayFootball.Blunted.BluntMath;
using static GameplayFootball.GameDefines;
using static GameplayFootball.AIfunctions;
using static GameplayFootball.e_PlayerRole;
using static GameplayFootball.e_SetPiece;
using Vector3 = GameplayFootball.Blunted.Vector3;

namespace GameplayFootball
{
    public struct TacticalOpponentInfo
    {
        public Player player;
        public float dangerFactor;
    }

    public sealed class TeamAIController
    {
        Match match;
        Team team;
        Player taker;
        e_SetPiece setPieceType;

        Properties baseTeamTactics = new Properties();
        Properties teamTacticsModMultipliers = new Properties();
        Properties liveTeamTactics = new Properties();

        float offensivenessBias;

        bool teamHasPossession;
        bool teamHasUniquePossession;
        bool oppTeamHasPossession;
        bool oppTeamHasUniquePossession;
        bool teamHasBestPossession;
        float teamPossessionAmount;
        float fadingTeamPossessionAmount;
        int timeNeededToGetToBall;
        int oppTimeNeededToGetToBall;

        float depth;
        float width;

        float offsideTrapX;

        ulong endApplyAttackingRun_ms;
        Player attackingRunPlayer;
        ulong endApplyTeamPressure_ms;
        Player teamPressurePlayer;
        ulong endApplyKeeperRush_ms;

        // sort of like the attacking run player, but more for a forward offset for a player close to the action, to
        // support the player in possession (original comment)
        Player forwardSupportPlayer;

        readonly List<TacticalOpponentInfo> tacticalOpponentInfo = new List<TacticalOpponentInfo>();

        public TeamAIController(Team team)
        {
            this.team = team;
            match = team.GetMatch();
            taker = null;

            depth = 0.45f;
            width = 0.95f;

            setPieceType = e_SetPiece_None;

            offsideTrapX = 0;

            endApplyAttackingRun_ms = 0;
            attackingRunPlayer = null;
            endApplyTeamPressure_ms = 0;
            teamPressurePlayer = null;
            endApplyKeeperRush_ms = 0;
            forwardSupportPlayer = null;

            baseTeamTactics.Set("position_offense_depth_factor", 0.9f);
            baseTeamTactics.Set("position_defense_depth_factor", 0.75f);
            baseTeamTactics.Set("position_offense_width_factor", 0.9f);
            baseTeamTactics.Set("position_defense_width_factor", 0.8f);
            baseTeamTactics.Set("position_offense_ownhalf_factor", 0.52f);
            baseTeamTactics.Set("position_defense_ownhalf_factor", 0.54f);
            baseTeamTactics.Set("position_offense_midfieldfocus", 0.6f);
            baseTeamTactics.Set("position_defense_midfieldfocus", 0.5f);
            baseTeamTactics.Set("position_offense_midfieldfocus_strength", 0.35f);
            baseTeamTactics.Set("position_defense_midfieldfocus_strength", 0.35f);
            baseTeamTactics.Set("position_offense_sidefocus_strength", 0.1f); // take possession factor more seriously (high) or ball position (low)
            baseTeamTactics.Set("position_defense_sidefocus_strength", 0.4f);
            baseTeamTactics.Set("position_offense_microfocus_strength", 0.7f);
            baseTeamTactics.Set("position_defense_microfocus_strength", 0.8f);

            // how much [-1 * this value .. +1 * this value] offset we can add to the above tactics.
            teamTacticsModMultipliers.Set("position_offense_depth_factor", 0.1f);
            teamTacticsModMultipliers.Set("position_defense_depth_factor", 0.1f);
            teamTacticsModMultipliers.Set("position_offense_width_factor", 0.1f);
            teamTacticsModMultipliers.Set("position_defense_width_factor", 0.1f);
            teamTacticsModMultipliers.Set("position_offense_midfieldfocus", 0.3f);
            teamTacticsModMultipliers.Set("position_defense_midfieldfocus", 0.3f);
            teamTacticsModMultipliers.Set("position_offense_sidefocus_strength", 0.1f);
            teamTacticsModMultipliers.Set("position_defense_sidefocus_strength", 0.1f);
            teamTacticsModMultipliers.Set("position_offense_microfocus_strength", 0.15f);
            teamTacticsModMultipliers.Set("position_defense_microfocus_strength", 0.15f);

            offensivenessBias = 0.5f;

            UpdateTactics();
        }

        public float GetOffsideTrapX() { return offsideTrapX; }
        public Player GetPieceTaker() { return taker; }
        public e_SetPiece GetSetPieceType() { return setPieceType; }
        public ulong GetEndApplyAttackingRun_ms() { return endApplyAttackingRun_ms; }
        public Player GetAttackingRunPlayer() { return attackingRunPlayer; }
        public ulong GetEndApplyTeamPressure_ms() { return endApplyTeamPressure_ms; }
        public Player GetTeamPressurePlayer() { return teamPressurePlayer; }
        public Player GetForwardSupportPlayer() { return forwardSupportPlayer; }
        public ulong GetEndApplyKeeperRush_ms() { return endApplyKeeperRush_ms; }
        public List<TacticalOpponentInfo> GetTacticalOpponentInfo() { return tacticalOpponentInfo; }

        static Player SelectAttackingRunPlayer(Team team)
        {
            Player possessionPlayer = team.GetDesignatedTeamPossessionPlayer();
            Vector3 offenseFocusPos = possessionPlayer.GetPosition() + new Vector3(-team.GetSide() * 26.0f, 0, 0);
            Player attackingRunPlayer = AI_GetClosestPlayer(team, offenseFocusPos, true, possessionPlayer);
            return attackingRunPlayer;
        }

        public void Process()
        {
            if (match.GetActualTime_ms() % 1000 == 0) UpdateTactics();

            CalculateSituation();

            float startDistance = 30.0f + 20.0f * offensivenessBias; // distance from goal where we start holding the opponents (but are likely to fallback somewhat)
            float forceDistance = 6.0f; // minimum distance from goal - try to 'hold' the opp there

            float deepestDanger = (pitchHalfW - startDistance) * team.GetSide();

            // ball as max
            float adaptedBallX = match.GetBall().Predict(0).x;
            // when far away from our goal (startDistance), drop back more easily. closer to forceDistance, don't buckle.
            adaptedBallX *= team.GetSide(); // > 0 == on our half (easier to work with)
            float offsetX = 20.0f + 10.0f * (1.0f - offensivenessBias); // when ball is this distance away from startDistance, we start falling back more towards forceDistance.
            float startToForcedBias = NormalizedClamp(adaptedBallX, pitchHalfW - startDistance - offsetX, pitchHalfW - forceDistance); // where, between startDistance and forceDistance, is the ball? 0 .. 1
            adaptedBallX += offsetX * (1.0f - startToForcedBias); // the fall back intensity gradually diminishes when getting closer to forceDistance
            adaptedBallX *= team.GetSide(); // back to absolute space
            if (adaptedBallX * team.GetSide() > deepestDanger * team.GetSide()) deepestDanger = adaptedBallX;

            // ballfuture as max
            if (match.GetBall().Predict(700).x * team.GetSide() > deepestDanger * team.GetSide()) deepestDanger = match.GetBall().Predict(700).x;

            // opp as max
            Player opp = match.GetTeam(Math.Abs(team.GetID() - 1)).GetDesignatedTeamPossessionPlayer();
            float cautionDistance = 4.0f * team.GetSide();
            if ((opp.GetPosition().x + opp.GetMovement().x * 0.15f + cautionDistance) * team.GetSide() > deepestDanger * team.GetSide()) deepestDanger = opp.GetPosition().x + opp.GetMovement().x * 0.1f + cautionDistance;

            // slacking teammate as max
            float lineX = AI_GetOffsideLine(match, match.GetMentalImage(0), Math.Abs(team.GetID()));
            float allowSlackDistance = 4.0f; // despite teammates slacking behind line this much, just hold the line
            if (lineX * team.GetSide() - allowSlackDistance > deepestDanger * team.GetSide())
            {
                deepestDanger = lineX - allowSlackDistance * team.GetSide();
            }

            offsideTrapX = deepestDanger;

            // calculate who's dangerous

            List<Player> players = new List<Player>();
            match.GetActiveTeamPlayers(Math.Abs(team.GetID() - 1), players);

            Vector3 mostDangerousPos = new Vector3((float)((pitchHalfW - 2.0) * team.GetSide()), 0, 0);
            mostDangerousPos = mostDangerousPos * 0.8f + match.GetBall().Predict(100).Get2D() * 0.2f;

            tacticalOpponentInfo.Clear();

            for (int i = 0; i < players.Count; i++)
            {
                TacticalOpponentInfo info = new TacticalOpponentInfo();
                info.player = players[i];

                info.dangerFactor = (float)(1.0 - NormalizedClamp((players[i].GetPosition() - mostDangerousPos).GetLength(), 0, pitchHalfW * 2));

                // player on ball is most dangerous
                info.dangerFactor *= 0.95f;
                if (players[i] == match.GetTeam(Math.Abs(team.GetID() - 1)).GetDesignatedTeamPossessionPlayer()) info.dangerFactor += 0.05f;

                tacticalOpponentInfo.Add(info);
            }

            // sort list (std::sort, ReverseSortTacticalOpponentInfo; a stable sort here, see PORTING_NOTES.md)
            StableSort(tacticalOpponentInfo, (a, b) => a.dangerFactor > b.dangerFactor);

            // team pressure: disabled in the original ("interferes with other defense AI code for now")

            // trigger attacking runs

            if (match.GetActualTime_ms() % 500 == 0 && endApplyAttackingRun_ms <= match.GetActualTime_ms())
            {
                if (team.GetHumanGamerCount() < 2)
                { // with >= 2 human players, one can do the running manually
                    if (match.GetBestPossessionTeamID() == team.GetID())
                    {
                        float neededRating = 0.5f;

                        // from a certain distance, running is not very useful (can't pass that far)
                        Player runner = SelectAttackingRunPlayer(team);
                        if (runner != null)
                        {
                            float distance = (runner.GetPosition() - team.GetDesignatedTeamPossessionPlayer().GetPosition()).GetLength();
                            float distanceRating = MathF.Pow(1.0f - NormalizedClamp(distance, 0, 40), 0.5f);

                            // more likely to run when there's less defenders in front
                            List<Player> opponents = new List<Player>();
                            Vector3 spot = runner.GetPosition() * new Vector3(1.0f, 0.8f, 0.0f) + new Vector3(team.GetSide() * 10.0f, 0, 0);
                            AI_GetClosestPlayers(team.GetMatch().GetTeam(Math.Abs(team.GetID() - 1)), spot, false, opponents, 4);
                            float oppDensityRating = 1.0f;
                            for (int i = 0; i < opponents.Count; i++)
                            {
                                float oppDistance = (opponents[i].GetPosition() - spot).GetLength();
                                float oppDistanceRatingInv = MathF.Pow(curve(1.0f - NormalizedClamp(oppDistance, 0, 15), 1.0f), 0.5f);
                                oppDensityRating -= oppDistanceRatingInv * 0.3f; // subtractive!
                            }

                            float runConditionsRating = distanceRating * oppDensityRating;

                            if (runConditionsRating >= neededRating)
                            {
                                ApplyAttackingRun();
                            }
                        }
                    }
                }
            }

            if (match.GetActualTime_ms() % 1500 == 0)
            {
                forwardSupportPlayer = AI_GetClosestPlayer(team, team.GetDesignatedTeamPossessionPlayer().GetPosition() * new Vector3(1.0f, 1.0f, 0.0f) + new Vector3(-team.GetSide() * 1.5f, 0, 0), false, team.GetDesignatedTeamPossessionPlayer());
            }
        }

        static float mixup(float baseValue, string varname, e_PlayerRole role)
        {
            float value = -100.0f;

            if (role == e_PlayerRole_CB)
            {
                if (varname == "position_offense_width_factor") value = 0.2f; // wider defense
            }

            if (role == e_PlayerRole_LB || role == e_PlayerRole_RB)
            {
                if (varname == "position_defense_ownhalf_factor") value = -0.075f; // go forward
                if (varname == "position_offense_width_factor") value = 0.2f; // wider defense
                if (varname == "position_offense_ownhalf_factor") value = -0.1f; // go forward
            }

            if (role == e_PlayerRole_LM || role == e_PlayerRole_RM)
            {
                // wingers stay high up to offer counter-attack support
                if (varname == "position_defense_ownhalf_factor") value = -0.05f;
                if (varname == "position_offense_ownhalf_factor") value = -0.1f; // go forward
            }

            if (role == e_PlayerRole_AM)
            {
                // attackers stay high up to offer counter-attack support
                if (varname == "position_defense_depth_factor") value = 0.125f;
            }

            if (role == e_PlayerRole_CF)
            {
                // strikers stay high up to offer counter-attack support
                if (varname == "position_defense_depth_factor") value = 0.125f;
            }

            if (value > -100.0f)
            {
                // offset version
                return clamp(baseValue + value, 0.0f, 1.0f);
            }
            else
            {
                return baseValue;
            }
        }

        public Vector3 GetAdaptedFormationPosition(Player player, bool useDynamicFormationPosition = true)
        {
            bool toggle_yFocus = true;
            bool toggle_microFocus = true;
            bool toggle_midfieldFocus = true;

            e_PlayerRole role;
            if (useDynamicFormationPosition) role = player.GetDynamicFormationEntry().role;
            else role = player.GetFormationEntry().role;

            Vector3 focalPoint = match.GetDesignatedPossessionPlayer().GetPosition();
            float urgencyBias = 1.0f - NormalizedClamp((focalPoint - player.GetPosition()).GetLength(), 2.0f, 30.0f);
            float ballX = match.GetBall().GetAveragePosition((uint)(3500 * (1.0f - urgencyBias * 0.7f))).x;
            float ballY = match.GetBall().GetAveragePosition((uint)(4000 * (1.0f - urgencyBias * 0.5f))).y;

            float offense_depthFactor = mixup(liveTeamTactics.GetReal("position_offense_depth_factor"), "position_offense_depth_factor", role);
            float defense_depthFactor = mixup(liveTeamTactics.GetReal("position_defense_depth_factor"), "position_defense_depth_factor", role);
            float offense_widthFactor = mixup(liveTeamTactics.GetReal("position_offense_width_factor"), "position_offense_width_factor", role);
            float defense_widthFactor = mixup(liveTeamTactics.GetReal("position_defense_width_factor"), "position_defense_width_factor", role);
            float offense_ownHalfFactor = mixup(liveTeamTactics.GetReal("position_offense_ownhalf_factor"), "position_offense_ownhalf_factor", role);
            float defense_ownHalfFactor = mixup(liveTeamTactics.GetReal("position_defense_ownhalf_factor"), "position_defense_ownhalf_factor", role);
            float offense_midfieldFocus = mixup(liveTeamTactics.GetReal("position_offense_midfieldfocus"), "position_offense_midfieldfocus", role);
            float defense_midfieldFocus = mixup(liveTeamTactics.GetReal("position_defense_midfieldfocus"), "position_defense_midfieldfocus", role);
            float offense_midfieldFocusStrength = mixup(liveTeamTactics.GetReal("position_offense_midfieldfocus_strength"), "position_offense_midfieldfocus_strength", role);
            float defense_midfieldFocusStrength = mixup(liveTeamTactics.GetReal("position_defense_midfieldfocus_strength"), "position_defense_midfieldfocus_strength", role);
            float offense_sideFocusStrength = mixup(liveTeamTactics.GetReal("position_offense_sidefocus_strength"), "position_offense_sidefocus_strength", role);
            float defense_sideFocusStrength = mixup(liveTeamTactics.GetReal("position_defense_sidefocus_strength"), "position_defense_sidefocus_strength", role);
            float offense_microFocusStrength = mixup(liveTeamTactics.GetReal("position_offense_microfocus_strength"), "position_offense_microfocus_strength", role);
            float defense_microFocusStrength = mixup(liveTeamTactics.GetReal("position_defense_microfocus_strength"), "position_defense_microfocus_strength", role);

            // float += double
            offense_sideFocusStrength = (float)(offense_sideFocusStrength + (-0.5 + AI_GetMindSet(role)) * (double)0.2f);
            defense_sideFocusStrength = (float)(defense_sideFocusStrength + (0.5 - AI_GetMindSet(role)) * (double)0.2f);
            offense_sideFocusStrength = clamp(offense_sideFocusStrength + -0.3f + (offensivenessBias) * 0.3f, 0.0f, 1.0f);
            defense_sideFocusStrength = clamp(defense_sideFocusStrength + -0.3f + (1.0f - offensivenessBias) * 0.3f, 0.0f, 1.0f);

            float possessionAmountBias = NormalizedClamp(fadingTeamPossessionAmount - 0.5f, 0.3f, 0.7f);
            // also take the ball's position as part of the possessionBias equation
            float ballBias = NormalizedClamp(((ballX / pitchHalfW) * -team.GetSide()), -0.7f, 0.7f); // 0 == own half, 1 == opponent half
            // if possessionBias is unclear (near 0.5), take ballBias more seriously as indicator of possession.
            float ballBiasBias = 1.0f - MathF.Abs(possessionAmountBias * 2.0f - 1.0f); // biasception
            ballBiasBias *= 0.6f; // don't take ballBias too serious - we need defenders to somewhat keep watch when possession team is unclear, even when the ball is forward
            float possessionBias = possessionAmountBias * (1.0f - ballBiasBias) +
                                   ballBias * ballBiasBias;

            possessionBias = clamp(possessionBias + (offensivenessBias - 0.5f) * 0.3f, 0.0f, 1.0f);

            // offense can be a bit more relaxed
            focalPoint = (match.GetBall().GetAveragePosition(3000).Get2D() * 1.0f + focalPoint * 0.0f) * possessionBias +
                         (match.GetBall().GetAveragePosition(2000).Get2D() * 0.5f + focalPoint * 0.5f) * (1.0f - possessionBias);

            float adaptedDepth = depth * (offense_depthFactor * possessionBias +
                                          defense_depthFactor * (1.0f - possessionBias));
            float adaptedWidth = width * (offense_widthFactor * possessionBias +
                                          defense_widthFactor * (1.0f - possessionBias));

            float offsetX = pitchHalfW * team.GetSide() * ((offense_ownHalfFactor * 2.0f - 1.0f) * possessionBias +
                                                           (defense_ownHalfFactor * 2.0f - 1.0f) * (1.0f - possessionBias));

            float sideFocusStrength = (offense_sideFocusStrength * possessionBias +
                                       defense_sideFocusStrength * (1.0f - possessionBias));

            float sideFocus = possessionBias * 2.0f - 1.0f; // -1 == own side, 1 == opp side

            float sideX = 0.2f * sideFocus * -team.GetSide() * pitchHalfW +
                          0.8f * -match.GetAveragePossessionSide(6000) * pitchHalfW;
            float centerX = clamp((ballX * (1.0f - sideFocusStrength) + sideX * sideFocusStrength) + offsetX, -pitchHalfW, pitchHalfW);

            // center of width
            float centerY = clamp(ballY, -pitchHalfH, pitchHalfH);

            // leave space for actual depth (50% depth on both sides of center)
            float adaptCenterToFitDepthBias = 0.95f; // the lower this value, the more players will move with the centerX, and be clamped to the edges of the pitch
            float adaptCenterToFitWidthBias = 0.9f; // the lower this value, the more players will move with the centerY, and be clamped to the edges of the pitch
            centerX *= ((1.0f - adaptedDepth) / 1.0f) * adaptCenterToFitDepthBias + (1.0f - adaptCenterToFitDepthBias);
            centerY *= ((1.0f - adaptedWidth) / 1.0f) * adaptCenterToFitWidthBias + (1.0f - adaptCenterToFitWidthBias);

            float backXBound = centerX - adaptedDepth * pitchHalfW * -team.GetSide();
            float frontXBound = centerX + adaptedDepth * pitchHalfW * -team.GetSide();
            float lowYBound = centerY - adaptedWidth * pitchHalfH;
            float highYBound = centerY + adaptedWidth * pitchHalfH;

            // maybe setting offside trap this way doesn't work too well (original comment, see there)
            if (backXBound * team.GetSide() > GetOffsideTrapX() * team.GetSide()) backXBound = GetOffsideTrapX();

            float xFocus = 0.0f;
            float xFocusStrength = 0.0f;
            float yFocus = ballY * 1.0f;
            float yFocusStrength = 0.5f * possessionBias +
                                   0.2f * (1.0f - possessionBias); // todo: make dynamic/configurable

            float defendFactor = (1.0f - AI_GetMindSet(role)) * (1.0f - possessionBias);
            Vector3 microFocus = focalPoint;
            Vector3 defensiveFocusPos = new Vector3(clamp(microFocus.x + team.GetSide() * 2.0f, -pitchHalfW, backXBound * team.GetSide()), microFocus.y * 0.9f, 0);
            microFocus = (new Vector3(clamp(microFocus.x - team.GetSide() * 1.0f, -pitchHalfW, pitchHalfW), microFocus.y * 0.9f, 0)) * possessionBias +
                         (defensiveFocusPos) * (1.0f - possessionBias);
            float microFocusStrength = (offense_microFocusStrength * possessionBias +
                                        defense_microFocusStrength * (1.0f - possessionBias));

            // on own half in possession: little microfocus strength. on own half not in possession: lots of microfocus.
            // other half: the other way around.
            float microFocusSideBias = NormalizedClamp((ballX / pitchHalfW) * -team.GetSide(), -0.7f, 0.7f); // ball on own half == lower values
            microFocusSideBias = microFocusSideBias * 0.7f + 0.3f;
            float autoMicroFocusStrength = (MathF.Pow(microFocusSideBias, 0.8f) * possessionBias +
                                           (MathF.Pow(1.0f - microFocusSideBias, 0.6f)) * (1.0f - possessionBias));
            microFocusStrength = microFocusStrength * (0.2f + 0.8f * autoMicroFocusStrength);

            // midfield focus. higher == more on opponent's half
            float manualMidfieldFocus = (offense_midfieldFocus * possessionBias +
                                         defense_midfieldFocus * (1.0f - possessionBias));
            float autoMidfieldFocus = NormalizedClamp((ballX / pitchHalfW) * -team.GetSide(), -0.8f, 0.8f); // midfield follows ball
            float midfieldFocus = manualMidfieldFocus * 0.7f + autoMidfieldFocus * 0.3f;
            float midfieldFocusStrength = (offense_midfieldFocusStrength * possessionBias +
                                           defense_midfieldFocusStrength * (1.0f - possessionBias));
            if (!toggle_yFocus) yFocusStrength = 0.0f;
            if (!toggle_microFocus) microFocusStrength = 0.0f;
            if (!toggle_midfieldFocus) midfieldFocusStrength = 0.0f;

            Vector3 desiredPos = AI_GetAdaptedFormationPosition(team.GetMatch(), player, backXBound, frontXBound, lowYBound, highYBound, xFocus, xFocusStrength, yFocus, yFocusStrength, microFocus, microFocusStrength, midfieldFocus, midfieldFocusStrength, useDynamicFormationPosition);

            desiredPos.x = clamp(desiredPos.x, -pitchHalfW, pitchHalfW);
            desiredPos.y = clamp(desiredPos.y, -pitchHalfH, pitchHalfH);

            return desiredPos;
        }

        public void CalculateDynamicRoles()
        {
            List<Player> players = new List<Player>();
            team.GetActivePlayers(players);

            // the original's loop never advances its iterator: it removes the goalie when he is the first active player
            // (always, unless he was sent off) and would hang otherwise; the port then removes nothing.
            if (players.Count > 0 && players[0].GetFormationEntry().role == e_PlayerRole_GK) players.RemoveAt(0);

            int playerNum = players.Count;

            // collect adapted formation positions
            List<Vector3> adaptedFormationPositions = new List<Vector3>();
            for (int y = 0; y < playerNum; y++)
            {
                adaptedFormationPositions.Add(GetAdaptedFormationPosition(players[y], false));
            }

            // first make a sorted list on all possible distances between players and formation targets
            List<int> distances = new List<int>();
            for (int x = 0; x < playerNum; x++)
            {
                for (int y = 0; y < playerNum; y++)
                {
                    Vector3 playerPos = players[x].GetPosition() + players[x].GetMovement() * 0.5f;
                    Vector3 formationPos = adaptedFormationPositions[y];
                    float distance = (playerPos - formationPos).GetLength();
                    distances.Add((int)MathF.Round(distance * 10, MidpointRounding.AwayFromZero));
                }
            }

            distances.Sort();

            for (int i = playerNum; i < distances.Count; i += 5)
            {
                // libhungarian by Cyrill Stachniss, 2004
                HungarianProblem p = new HungarianProblem();

                int[] r = new int[playerNum * playerNum];

                for (int x = 0; x < playerNum; x++)
                {
                    for (int y = 0; y < playerNum; y++)
                    {
                        Vector3 playerPos = players[x].GetPosition() + players[x].GetMovement() * 0.5f;
                        Vector3 formationPos = adaptedFormationPositions[y];
                        float cost = (playerPos - formationPos).GetLength();
                        int intCost = (int)MathF.Round(cost * 10, MidpointRounding.AwayFromZero);
                        if (intCost >= distances[i]) intCost = 50000;
                        r[x + y * playerNum] = intCost;
                    }
                }

                int[][] m = HungarianProblem.array_to_matrix(r, playerNum, playerNum);

                // initialize the hungarian_problem using the cost matrix
                p.hungarian_init(m, playerNum, playerNum, HungarianProblem.HUNGARIAN_MODE_MINIMIZE_COST);

                // solve the assignement problem
                int totalCost = p.hungarian_solve();

                bool ready = false;
                if (totalCost < 50000 || i >= distances.Count - 5)
                {
                    // assign dynamic role with best cost
                    for (int x = 0; x < playerNum; x++)
                    {
                        for (int y = 0; y < playerNum; y++)
                        {
                            if (p.assignment[y][x] == 1)
                            {
                                FormationEntry formationEntry = players[y].GetFormationEntry();
                                players[x].SetDynamicFormationEntry(formationEntry);
                            }
                        }
                    }

                    ready = true;
                }

                if (ready) break;
            }
        }

        public float CalculateMarkingQuality(Player player, Player opp)
        {
            Vector3 oppPosition = opp.GetPosition() + opp.GetMovement() * 0.1f;
            Vector3 playerPosition = player.GetPosition() + player.GetMovement() * 0.1f;

            // draw virtual line from 'left' to 'right' of player, perpendicular to the goal. anything 'above' this line
            // he can catch up with. well, not if it's too much to the side of this line / closer to goal; there just
            // isn't enough time then to catch up. (original comment)

            Vector3 goalPos = new Vector3(pitchHalfW * team.GetSide(), 0, 0);
            Vector3 toGoal = goalPos - playerPosition;
            float lineLength = clamp((toGoal).GetLength(), 4.0f, 14.0f);
            Line line = new Line();
            Vector3 toGoalNorm = toGoal.GetNormalized(new Vector3(team.GetSide(), 0, 0));
            Vector3 safetyVec = -toGoalNorm * 0.5f;
            line.SetVertex(0, playerPosition + safetyVec + toGoalNorm.GetRotated2D((float)(-0.5 * pi)) * lineLength); // left of player (seen from goal)
            line.SetVertex(1, playerPosition + safetyVec + toGoalNorm.GetRotated2D((float)(0.5 * pi)) * lineLength); // right of player (seen from goal)

            bool oppIsOnRightSideOfLine = line.WhatSide(oppPosition); // notice the descriptive variable name
            float oppFromLineDistance = line.GetDistanceToPoint(oppPosition, out float u); // 'position' on line, v0 == 0 .. v1 == 1

            float adaptedOppFromLineDistance = oppFromLineDistance;
            if (oppIsOnRightSideOfLine) adaptedOppFromLineDistance = MathF.Abs(oppFromLineDistance - 2.0f); // we put the 'best spot' a bit further away from the line

            float oppFromLineDistanceFactor = FastApprox.fastpow(NormalizedClamp(adaptedOppFromLineDistance, 0.0f, 60.0f), 0.5f);
            float oppOnLineDistanceFactor = FastApprox.fastpow(clamp(MathF.Abs(u * 2.0f - 1.0f), 0.0f, 1.0f), 0.5f);

            float result = 1.0f;

            // opponent further away from the line == bad
            result -= oppFromLineDistanceFactor * 0.5f;
            // opponent further away on the line == bad
            result -= oppOnLineDistanceFactor * 0.5f;

            result = clamp(result, 0.0f, 1.0f);

            // argh, he's passed us already!
            if (!oppIsOnRightSideOfLine) result *= 0.6f;

            // now add a bit of good old fashioned distancerating so that there'll still be some definition if result is now 0.0f
            float oppDistance = (float)(1.0 - NormalizedClamp((playerPosition - oppPosition).GetLength(), 0.0f, pitchHalfW * 2.0f));
            result = result * 0.8f + oppDistance * 0.2f;

            return result;
        }

        public void CalculateManMarking()
        {
            int numMarkedOpponents = 3;

            List<TacticalOpponentInfo> oppInfo = GetTacticalOpponentInfo();

            List<Player> players = new List<Player>();
            team.GetActivePlayers(players);

            // reset previous man marking
            for (int i = 0; i < players.Count; i++)
            {
                players[i].SetManMarkingID(-1);
            }

            // most dangerous opponent gets closest player to cover him, and so on
            for (int opp = 0; opp < Math.Min(oppInfo.Count, numMarkedOpponents); opp++)
            {
                Player closestPlayer = null;
                float bestMarkingQuality = -1.0f;
                int closestPlayerIter = -1;

                Player oppPlayer = oppInfo[opp].player;

                // find closest player for this opponent
                for (int iter = 0; iter < players.Count; iter++)
                {
                    if (players[iter].GetFormationEntry().role != e_PlayerRole_GK)
                    {
                        float markingQuality = CalculateMarkingQuality(players[iter], oppPlayer);

                        if (markingQuality > bestMarkingQuality)
                        {
                            closestPlayer = players[iter];
                            bestMarkingQuality = markingQuality;
                            closestPlayerIter = iter;
                        }
                    }
                }

                if (closestPlayer != null)
                {
                    closestPlayer.SetManMarkingID(oppPlayer.GetID());
                    players.RemoveAt(closestPlayerIter);
                }

                if (players.Count == 0) break;
            }
        }

        public void ApplyOffsideTrap(ref Vector3 position)
        {
            // smooth version

            // area, centered around offsideTrapX, that will be compressed.
            // so the area from [offsideTrapX - areaLength .. offsideTrapX + areaLength] will be compressed into
            // [offsideTrapX .. offsideTrapX + areaLength]
            float areaHalfLength = 2.0f;
            float absPosX = position.x * team.GetSide();
            float absOffsideTrapX = offsideTrapX * team.GetSide();

            if (absPosX > absOffsideTrapX - areaHalfLength)
            {
                float areaFront = absOffsideTrapX - areaHalfLength;
                float posFromAreaFront = absPosX - areaFront;
                float posFactor = posFromAreaFront / (areaHalfLength * 2.0f);
                posFactor = clamp(posFactor, 0.0f, 1.0f); // 0.0f == most forward, 1.0f == deepest players

                float absResultPosX = areaFront + areaHalfLength * posFactor; // this compresses the 2 * areaHalfLength into 1 * areaHalfLength

                position.x = absResultPosX * team.GetSide();
            }
        }

        public void PrepareSetPiece(e_SetPiece setPiece, int takerTeamID = -1)
        {
            setPieceType = setPiece;

            if (setPieceType == e_SetPiece_None) return;

            List<Player> players = new List<Player>();
            team.GetActivePlayers(players);
            for (int iter = 0; iter < players.Count;)
            {
                if (players[iter].GetFormationEntry().role == e_PlayerRole_GK)
                {
                    players[iter].ResetPosition(new Vector3((float)((double)(pitchHalfW * team.GetSide()) * 0.98), 0, 0), match.GetBall().Predict(0).Get2D());
                    players.RemoveAt(iter);
                }
                else
                {
                    iter++;
                }
            }

            int side = team.GetSide();
            bool isTakerTeam = takerTeamID == team.GetID() ? true : false;

            if (isTakerTeam) team.SetFadingTeamPossessionAmount(1.5f);
            else team.SetFadingTeamPossessionAmount(0.5f);

            switch (setPiece)
            {
                case e_SetPiece_KickOff:
                    for (int i = 0; i < players.Count; i++)
                    {
                        Vector3 basePos = players[i].GetFormationEntry().position * new Vector3((float)((double)(-side * pitchHalfW) * 0.6), (float)((double)(-side * pitchHalfH) * 0.6), 0);
                        basePos.y += random(-2.0f, 2.0f); // to stop people from bumping into each other and such
                        basePos.x = (float)(basePos.x * 0.5);
                        basePos.x = (float)(basePos.x + (pitchHalfW * 0.2) * side);
                        if (basePos.x * side < 0.5) basePos.x = (float)(0.5 * side); // not allowed to stand on opp side
                        if (basePos.GetLength() < 9.4)
                        { // not allowed to stand in center spot
                            basePos.Normalize(new Vector3(side, 0, 0));
                            basePos *= (float)9.4;
                        }
                        players[i].ResetPosition(basePos, match.GetBall().Predict(0).Get2D());

                        // supporting players
                        if (isTakerTeam)
                        {
                            List<Player> result = new List<Player>();
                            AI_GetClosestPlayers(team, new Vector3(0), false, result, 2);
                            for (int j = 0; j < result.Count; j++)
                            {
                                result[j].ResetPosition(new Vector3(0, (float)((uint)j * 1.4 * side), 0), match.GetBall().Predict(0).Get2D());
                            }
                        }
                    }
                    break;

                case e_SetPiece_GoalKick:
                    for (int i = 0; i < players.Count; i++)
                    {
                        float backXBound, frontXBound, lowYBound, highYBound;
                        if (isTakerTeam)
                        {
                            backXBound = (float)((double)(side * pitchHalfW) * 0.5);
                            frontXBound = (float)((double)(-side * pitchHalfW) * 0.2);
                        }
                        else
                        {
                            backXBound = (float)((double)(side * pitchHalfW) * 0.4);
                            frontXBound = (float)((double)(-side * pitchHalfW) * 0.1);
                        }
                        lowYBound = (float)((double)-pitchHalfH * 0.7);
                        highYBound = (float)((double)pitchHalfH * 0.7);
                        Vector3 basePos = AI_GetAdaptedFormationPosition(match, players[i], backXBound, frontXBound, lowYBound, highYBound, 0, 0, 0, 0, new Vector3(0), 0, 0, 0, false);
                        players[i].ResetPosition(basePos, match.GetBall().Predict(0).Get2D());
                    }
                    break;

                case e_SetPiece_Corner:
                    for (int i = 0; i < players.Count; i++)
                    {
                        float backXBound, frontXBound, lowYBound, highYBound, xFocus, xFocusStrength, yFocus, yFocusStrength, midfieldFocus, midfieldFocusStrength;
                        Vector3 ballPos = match.GetBall().Predict(0).Get2D();
                        if (isTakerTeam)
                        {
                            backXBound = (float)((double)(-side * pitchHalfW) * 0.2);
                            frontXBound = (float)((double)(-side * pitchHalfW) * 0.96);
                            xFocus = (float)(frontXBound * 0.85);
                            xFocusStrength = 0.7f;
                            yFocus = ballPos.y * 0.1f;
                            yFocusStrength = 0.7f;
                            midfieldFocus = 0.9f;
                            midfieldFocusStrength = 0.5f;
                        }
                        else
                        {
                            backXBound = (float)((double)(side * pitchHalfW) * 0.98);
                            frontXBound = (float)((double)(side * pitchHalfW) * 0.5);
                            xFocus = (float)(backXBound * 0.94);
                            xFocusStrength = 0.8f;
                            yFocus = ballPos.y * 0.1f;
                            yFocusStrength = 0.9f;
                            midfieldFocus = 0.1f;
                            midfieldFocusStrength = 0.7f;
                        }
                        lowYBound = (float)((double)-pitchHalfH * 0.6);
                        highYBound = (float)((double)pitchHalfH * 0.6);
                        Vector3 basePos = AI_GetAdaptedFormationPosition(match, players[i], backXBound, frontXBound, lowYBound, highYBound, xFocus, xFocusStrength, yFocus, yFocusStrength, new Vector3(ballPos.x * 0.95f, ballPos.y * 0.1f, 0), (float)0.9, midfieldFocus, midfieldFocusStrength, false);
                        players[i].ResetPosition(basePos, match.GetBall().Predict(0).Get2D());
                    }
                    break;

                case e_SetPiece_ThrowIn:
                    for (int i = 0; i < players.Count; i++)
                    {
                        float backXBound, frontXBound, lowYBound, highYBound, xFocus, xFocusStrength, yFocus, yFocusStrength;
                        Vector3 ballPos = match.GetBall().Predict(0).Get2D();
                        if (isTakerTeam)
                        {
                            backXBound = clamp(ballPos.x + 30 * side, -pitchHalfW, pitchHalfW);
                            frontXBound = clamp(ballPos.x + 20 * -side, -pitchHalfW, pitchHalfW);
                            xFocus = clamp(ballPos.x + 4 * -side, -pitchHalfW, pitchHalfW);
                            xFocusStrength = (float)0.4;
                            yFocus = (float)(ballPos.y * 0.996);
                            yFocusStrength = (float)0.6;
                        }
                        else
                        {
                            backXBound = clamp(ballPos.x + 30 * side, -pitchHalfW, pitchHalfW);
                            frontXBound = clamp(ballPos.x + 15 * -side, -pitchHalfW, pitchHalfW);
                            xFocus = clamp(ballPos.x + 16 * side, -pitchHalfW, pitchHalfW);
                            xFocusStrength = (float)0.2;
                            yFocus = (float)(ballPos.y * 0.95);
                            yFocusStrength = (float)0.5;
                        }
                        lowYBound = -pitchHalfH * 0.75f + ballPos.y * 0.25f;
                        highYBound = pitchHalfH * 0.75f + ballPos.y * 0.25f;
                        Vector3 basePos = AI_GetAdaptedFormationPosition(match, players[i], backXBound, frontXBound, lowYBound, highYBound, xFocus, xFocusStrength, yFocus, yFocusStrength, ballPos, (float)0.7, 0, 0, false);
                        players[i].ResetPosition(basePos, match.GetBall().Predict(0).Get2D());
                    }
                    break;

                case e_SetPiece_FreeKick:
                    for (int i = 0; i < players.Count; i++)
                    {
                        float backXBound, frontXBound, lowYBound, highYBound, xFocus, xFocusStrength, yFocus, yFocusStrength;
                        Vector3 ballPos = match.GetBall().Predict(0).Get2D();
                        if (isTakerTeam)
                        {
                            float xOffset = (float)(clamp((ballPos.x * -side) / pitchHalfW, -1.0f, 1.0f) * 0.5 + 0.5); // 0 == close to our goal, 1 == far from our goal
                            backXBound = clamp((float)((double)(side * pitchHalfW) * (0.7 - xOffset * 0.7)), -pitchHalfW, pitchHalfW);
                            frontXBound = clamp((float)((double)(side * pitchHalfW) * (-0.3 - xOffset * 0.7)), -pitchHalfW, pitchHalfW);
                            xFocus = clamp(ballPos.x + 10 * -side, -pitchHalfW, pitchHalfW);
                            xFocusStrength = (float)(0.5 + xOffset * 0.2);
                            yFocus = (float)(ballPos.y * 0.4);
                            yFocusStrength = (float)(0.6 + xOffset * 0.2);
                        }
                        else
                        {
                            float xOffset = (float)(clamp((ballPos.x * -side) / pitchHalfW, -1.0f, 1.0f) * 0.5 + 0.5); // 0 == close to our goal, 1 == far from our goal
                            backXBound = clamp((float)((double)(side * pitchHalfW) * (1.0 - xOffset * 0.6)), -pitchHalfW, pitchHalfW);
                            frontXBound = clamp((float)((double)(side * pitchHalfW) * (0.5 - xOffset * 0.8)), -pitchHalfW, pitchHalfW);
                            xFocus = clamp(ballPos.x + 20 * side, -pitchHalfW, pitchHalfW);
                            xFocusStrength = (float)(0.6 - xOffset * 0.4);
                            yFocus = (float)(ballPos.y * 0.2);
                            yFocusStrength = (float)(0.8 - xOffset * 0.4);
                        }
                        lowYBound = (float)((double)-pitchHalfH * 0.7);
                        highYBound = (float)((double)pitchHalfH * 0.7);
                        Vector3 basePos = AI_GetAdaptedFormationPosition(match, players[i], backXBound, frontXBound, lowYBound, highYBound, xFocus, xFocusStrength, yFocus, yFocusStrength, ballPos, (float)0.4, 0, 0, false);

                        // keep distance
                        if (!isTakerTeam)
                        {
                            if ((basePos - match.GetBall().Predict(0).Get2D()).GetLength() < 9.15)
                            {
                                basePos = match.GetBall().Predict(0).Get2D() + (basePos - match.GetBall().Predict(0).Get2D()).GetNormalized() * (float)9.15;
                            }
                        }

                        players[i].ResetPosition(basePos, match.GetBall().Predict(0).Get2D());
                    }

                    // wall
                    if (!isTakerTeam && (match.GetBall().Predict(0).Get2D() - new Vector3(side * pitchHalfW, 0, 0)).GetLength() < 40.0)
                    {
                        List<Player> result = new List<Player>();
                        AI_GetClosestPlayers(team, match.GetBall().Predict(0).Get2D(), false, result, 3);
                        for (int i = 0; i < result.Count; i++)
                        {
                            Vector3 toGoal = (new Vector3(side * pitchHalfW, 0, 0) - match.GetBall().Predict(0).Get2D()).GetNormalized(0);
                            toGoal += new Vector3(0, (float)(1.0 - (uint)i), 0) * (float)0.07;
                            toGoal.Normalize();
                            result[i].ResetPosition(match.GetBall().Predict(0).Get2D() + toGoal * 9.15f, match.GetBall().Predict(0).Get2D());
                        }
                    }

                    break;

                case e_SetPiece_Penalty:
                    for (int i = 0; i < players.Count; i++)
                    {
                        float backXBound, frontXBound, lowYBound, highYBound, xFocus, xFocusStrength, yFocus, yFocusStrength;
                        Vector3 ballPos = match.GetBall().Predict(0).Get2D();
                        if (isTakerTeam)
                        {
                            backXBound = clamp(ballPos.x + 50 * side, -pitchHalfW, pitchHalfW);
                            frontXBound = clamp(ballPos.x + 10 * -side, -pitchHalfW, pitchHalfW);
                            xFocus = ballPos.x;
                            xFocusStrength = (float)0.6;
                            yFocus = (float)0.0;
                            yFocusStrength = (float)0.8;
                        }
                        else
                        {
                            backXBound = clamp(ballPos.x + 11 * side, -pitchHalfW, pitchHalfW);
                            frontXBound = clamp(ballPos.x + 20 * -side, -pitchHalfW, pitchHalfW);
                            xFocus = ballPos.x;
                            xFocusStrength = (float)1.0;
                            yFocus = (float)0.0;
                            yFocusStrength = (float)1.0;
                        }
                        lowYBound = (float)((double)-pitchHalfH * 0.8);
                        highYBound = (float)((double)pitchHalfH * 0.8);
                        Vector3 basePos = AI_GetAdaptedFormationPosition(match, players[i], backXBound, frontXBound, lowYBound, highYBound, xFocus, xFocusStrength, yFocus, yFocusStrength, new Vector3(0), 0, 0, 0, false);

                        // outside the box
                        int penaltySide = (match.GetBall().Predict(0).x < 0) ? -1 : 1;
                        if (basePos.x * penaltySide > pitchHalfW - 16.5 - 0.5) basePos.x = (float)((pitchHalfW - 16.5 - 0.5) * penaltySide);

                        // outside penalty arc as well
                        if ((basePos - match.GetBall().Predict(0).Get2D()).GetLength() < 9.15 + 0.5)
                        {
                            basePos = match.GetBall().Predict(0).Get2D() + (basePos - match.GetBall().Predict(0).Get2D()).GetNormalized() * (float)(9.15 + 0.5);
                        }

                        players[i].ResetPosition(basePos, match.GetBall().Predict(0).Get2D());
                    }
                    break;

                default:
                    for (int i = 0; i < players.Count; i++)
                    {
                        Vector3 basePos = players[i].GetFormationEntry().position * new Vector3((float)((double)(-side * pitchHalfW) * 0.7), (float)((double)(-side * pitchHalfH) * 0.7), 0);
                        players[i].ResetPosition(basePos, match.GetBall().Predict(0).Get2D());
                    }
                    break;
            }

            if (isTakerTeam)
            {
                taker = AI_GetClosestPlayer(team, match.GetBall().Predict(0).Get2D(), false);

                if (setPiece == e_SetPiece_ThrowIn || setPiece == e_SetPiece_KickOff)
                {
                    taker.ResetPosition(match.GetBall().Predict(0).Get2D() + match.GetBall().Predict(0).Get2D().GetNormalized(new Vector3(0, -side, 0)) * 0.3f, match.GetBall().Predict(0).Get2D());
                }
                else if (setPiece == e_SetPiece_FreeKick)
                {
                    taker.ResetPosition(match.GetBall().Predict(0).Get2D() + new Vector3(side, 0, 0) * 2.3f, match.GetBall().Predict(0).Get2D());
                }
                else
                {
                    taker.ResetPosition(match.GetBall().Predict(0).Get2D() + match.GetBall().Predict(0).Get2D().GetNormalized(new Vector3(0, -side, 0)) * 2.3f, match.GetBall().Predict(0).Get2D());
                }
                if (setPiece == e_SetPiece_ThrowIn)
                {
                    taker.SelectRetainAnim();
                }
                if (setPiece == e_SetPiece_Penalty)
                {
                    taker.ResetPosition(match.GetBall().Predict(0).Get2D() + new Vector3(side, 0, 0) * (float)3.0, match.GetBall().Predict(0).Get2D());
                }
            }
            else taker = null;

            // keep distance from ball
            float minDistance = 2.0f;
            if (!isTakerTeam) minDistance = 5.0f;
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i] != taker)
                {
                    Vector3 toBall = players[i].GetPosition() - match.GetBall().Predict(0).Get2D();
                    float ballDistance = (toBall).GetLength();
                    if (ballDistance < minDistance) players[i].ResetPosition(players[i].GetPosition() + toBall.GetNormalized(0) * minDistance, match.GetBall().Predict(0).Get2D());
                }
            }
        }

        public void ApplyAttackingRun(Player manualPlayer = null)
        {
            endApplyAttackingRun_ms = match.GetActualTime_ms() + 4000;
            attackingRunPlayer = manualPlayer ?? SelectAttackingRunPlayer(team);
        }

        public void ApplyTeamPressure()
        {
            endApplyTeamPressure_ms = match.GetActualTime_ms() + 500;

            Player opp = match.GetTeam(Math.Abs(team.GetID() - 1)).GetBestPossessionPlayer();
            Vector3 opponentPos = opp.GetPosition() + opp.GetMovement() * 0.24f;

            teamPressurePlayer = AI_GetClosestPlayer(team, opponentPos + new Vector3(team.GetSide() * 1.0f, 0, 0), true, team.GetGoalie());

            if (teamPressurePlayer != null)
            {
                // switch man marking
                teamPressurePlayer.SetManMarkingID(opp.GetID());
            }
        }

        public void ApplyKeeperRush()
        {
            endApplyKeeperRush_ms = match.GetActualTime_ms() + 300;
        }

        public void CalculateSituation()
        {
            teamHasPossession = team.HasPossession();
            teamHasUniquePossession = team.HasUniquePossession();
            oppTeamHasPossession = match.GetTeam(Math.Abs(team.GetID() - 1)).HasPossession();
            oppTeamHasUniquePossession = match.GetTeam(Math.Abs(team.GetID() - 1)).HasUniquePossession();
            teamHasBestPossession = match.GetBestPossessionTeamID() == team.GetID();
            teamPossessionAmount = team.GetTeamPossessionAmount();
            fadingTeamPossessionAmount = team.GetFadingTeamPossessionAmount();
            timeNeededToGetToBall = team.GetTimeNeededToGetToBall_ms();
            oppTimeNeededToGetToBall = match.GetTeam(Math.Abs(team.GetID() - 1)).GetTimeNeededToGetToBall_ms();
        }

        public void UpdateTactics()
        {
            TeamTactics teamTactics = team.GetTeamData().GetTactics();

            Properties userTacticsModifiers = teamTactics.userProperties;

            int goals = match.GetMatchData().GetGoalCount(team.GetID());
            int oppGoals = match.GetMatchData().GetGoalCount(Math.Abs(team.GetID() - 1));

            liveTeamTactics = baseTeamTactics.Clone();

            // when trailing, we need goals. when leading, defend lead
            float goalFactor = clamp((float)(0.5 + (oppGoals - goals) * 0.25f), 0.0f, 1.0f);
            // time still to play matters - get more desperate towards the end
            float timeFactor = 0.5f + 0.5f * clamp(match.GetMatchTime_ms() / 6300000.0f, 0.0f, 1.0f);

            float offenseBias = clamp(0.5f + (goalFactor - 0.5f) * (timeFactor * 1.0f), 0.0f, 1.0f);

            float possessionFactor = match.GetMatchData().GetPossessionFactor_60seconds();
            float recentPossessionBias = 1.0f - MathF.Abs(possessionFactor - team.GetID());

            offensivenessBias = offenseBias * 0.5f + recentPossessionBias * 0.5f;

            foreach (var mod in userTacticsModifiers.GetAll())
            {
                float multiplier = teamTacticsModMultipliers.GetReal(mod.Key, 0.0f);

                float userOffset = (float)StringUtils.atof(mod.Value);
                float offset = userOffset;

                offset = (offset - 0.5f) * 2.0f * multiplier;

                float baseValue = baseTeamTactics.GetReal(mod.Key, -1.0f);
                if (baseValue >= 0.0f)
                { // not all user mods from teamdata are used in this class (for example, individual settings like dribble stuff), ignore them
                    liveTeamTactics.Set(mod.Key, clamp(baseValue + offset, 0.0f, 1.0f));
                }
            }
        }

        public void Reset()
        {
            taker = null;

            setPieceType = e_SetPiece_None;

            offsideTrapX = 0;

            endApplyAttackingRun_ms = 0;
            attackingRunPlayer = null;
            endApplyTeamPressure_ms = 0;
            teamPressurePlayer = null;
            endApplyKeeperRush_ms = 0;

            teamHasPossession = false;
            teamHasUniquePossession = false;
            oppTeamHasPossession = false;
            oppTeamHasUniquePossession = false;
            teamHasBestPossession = false;
            teamPossessionAmount = 1.0f;
            fadingTeamPossessionAmount = 1.0f;
            timeNeededToGetToBall = 100;
            oppTimeNeededToGetToBall = 100;
        }
    }
}
