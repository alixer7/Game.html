// Port of src/data/teamdata.{hpp,cpp}: a team's database record, formation, tactics and players.
// Original: written by bastiaan konings schuiling 2008 - 2015, public domain.

using System;
using System.Collections.Generic;
using System.Text;
using GameplayFootball.Blunted;
using static GameplayFootball.Blunted.BluntMath;
using static GameplayFootball.GameDefines;
using Vector3 = GameplayFootball.Blunted.Vector3;

namespace GameplayFootball
{
    public sealed class TeamTactics
    {
        public readonly Properties factoryProperties = new Properties();
        public readonly Properties userProperties = new Properties();
        public readonly Properties humanReadableNames = new Properties();
        public readonly Properties descriptions = new Properties();
    }

    public sealed class TeamData
    {
        readonly int databaseID;
        string name = "";
        string shortName = "";
        string logo_url = "";
        string kit_url = "";
        Vector3 color1, color2;
        readonly TeamTactics tactics = new TeamTactics();
        readonly FormationEntry[] formation = new FormationEntry[playerNum];
        readonly List<PlayerData> playerData = new List<PlayerData>();

        public static Vector3 GetDefaultRolePosition(e_PlayerRole role)
        {
            switch (role)
            {
                case e_PlayerRole.e_PlayerRole_GK: return new Vector3((float)-1.0, (float)0.0, 0);
                case e_PlayerRole.e_PlayerRole_CB: return new Vector3((float)-1.0, (float)0.0, 0);
                case e_PlayerRole.e_PlayerRole_LB: return new Vector3((float)-0.8, (float)0.8, 0);
                case e_PlayerRole.e_PlayerRole_RB: return new Vector3((float)-0.8, (float)-0.8, 0);
                case e_PlayerRole.e_PlayerRole_DM: return new Vector3((float)-0.5, (float)0.0, 0);
                case e_PlayerRole.e_PlayerRole_CM: return new Vector3((float)0.0, (float)0.0, 0);
                case e_PlayerRole.e_PlayerRole_LM: return new Vector3((float)0.0, (float)1.0, 0);
                case e_PlayerRole.e_PlayerRole_RM: return new Vector3((float)0.0, (float)-1.0, 0);
                case e_PlayerRole.e_PlayerRole_AM: return new Vector3((float)0.5, (float)0.0, 0);
                case e_PlayerRole.e_PlayerRole_CF: return new Vector3((float)1.0, (float)0.0, 0);
                default: return new Vector3((float)0.0, (float)0.0, 0);
            }
        }

        static readonly string[,] tacticTexts =
        {
            { "position_offense_depth_factor", "attacking: team depth", "how much vertical space the team takes up, during possession" },
            { "position_defense_depth_factor", "defending: team depth", "how much vertical space the team takes up, while defending" },
            { "position_offense_width_factor", "attacking: team width", "horizontal team width during possession" },
            { "position_defense_width_factor", "defending: team width", "horizontal team width while defending" },
            { "position_offense_midfieldfocus", "attacking: midfield joins attack", "lower values: midfield stays back. higher values: midfield joins attack" },
            { "position_defense_midfieldfocus", "defending: midfield stays high up", "lower values: midfield stays back. higher values: midfield stays higher up" },
            { "position_offense_sidefocus_strength", "attacking: forward drive", "" },
            { "position_defense_sidefocus_strength", "defending: backward drive", "" },
            { "position_offense_microfocus_strength", "attacking: compactness around ball", "" },
            { "position_defense_microfocus_strength", "defending: compactness around ball", "" },
            { "dribble_offensiveness", "CPU player on the ball: offensiveness", "higher values mean more forward drive for the CPU player in possession." },
            { "dribble_centermagnet", "CPU player on the ball: prefer center", "lower values: hug the sidelines more often. higher values: prefer dribbling through the middle of the pitch" },
        };

        public TeamData(int teamDatabaseID)
        {
            databaseID = teamDatabaseID;
            DatabaseResult result = GameGlobals.GetDB().Query("select teams.name, teams.logo_url, teams.kit_url, teams.formation_xml, teams.formation_factory_xml, teams.tactics_xml, teams.tactics_factory_xml, teams.shortname, teams.color1, teams.color2 from teams, leagues where teams.id = " + StringUtils.int_to_str(databaseID) + " and leagues.id = teams.league_id limit 1");

            string formationString = "";
            string factoryFormationString = "";
            string factoryTacticsString = "";
            string tacticsString = "";

            color1.Set(0, 0, 0);
            color2.Set(255, 255, 255);

            bool national = false;

            for (int c = 0; c < result.data[0].Count; c++)
            {
                string header = result.header[c];
                string value = result.data[0][c];
                if (header == "national") national = (StringUtils.atoi(value) == 0) ? false : true;
                if (header == "name") name = value;
                if (header == "logo_url") logo_url = value;
                if (header == "kit_url") kit_url = value;
                if (header == "formation_xml") formationString = value;
                if (header == "formation_factory_xml") factoryFormationString = value;
                if (header == "tactics_xml") tacticsString = value;
                if (header == "tactics_factory_xml") factoryTacticsString = value;
                if (header == "shortname") shortName = value;
                if (header == "color1") color1 = StringUtils.GetVectorFromString(value);
                if (header == "color2") color2 = StringUtils.GetVectorFromString(value);
            }

            if (shortName == "")
            {
                var sb = new StringBuilder();
                foreach (char ch in name) if (!(ch == ' ' || ch == '\t' || ch == '\n' || ch == '\v' || ch == '\f' || ch == '\r')) sb.Append(ch); // isspace
                shortName = sb.ToString();
                shortName = shortName.Substring(0, Math.Min(3, shortName.Length)).ToUpperInvariant();
            }

            logo_url = "databases/default/" + logo_url;
            kit_url = "databases/default/" + kit_url;

            // team formation
            XMLLoader loader = new XMLLoader();
            XMLTree tree = loader.Load(formationString);
            foreach (KeyValuePair<string, XMLTree> child in tree.children)
            {
                for (int num = 0; num < playerNum; num++)
                {
                    if (child.Key == "p" + StringUtils.int_to_str(num + 1))
                    {
                        formation[num].databasePosition = StringUtils.GetVectorFromString(child.Value.FindChild("position").value);
                        formation[num].role = GameUtils.GetRoleFromString(child.Value.FindChild("role").value);
                        // combine custom positions with hardcoded formation positions belonging to certain roles.
                        // this way, more extreme user formation settings are 'normalized' somewhat. (original comment)
                        formation[num].position = formation[num].databasePosition * 0.6f +
                                                  GetDefaultRolePosition(formation[num].role) * 0.4f;
                    }
                }
            }

            // make sure players have some personal space, don't step in each other's aura ;) (original comment)
            float minDistanceFraction = 0.5f; // remember the range is 2 (-1 to 1)
            int maxIterations = 10;
            int iterations = 0;
            bool changed = true;
            while (changed && iterations < maxIterations)
            {
                Vector3[] offset = new Vector3[playerNum];
                changed = false;
                for (int p1 = 0; p1 < playerNum - 1; p1++)
                {
                    if (formation[p1].role == e_PlayerRole.e_PlayerRole_GK) continue;
                    for (int p2 = p1 + 1; p2 < playerNum; p2++)
                    {
                        if (formation[p2].role == e_PlayerRole.e_PlayerRole_GK) continue;
                        Vector3 diff = (formation[p1].position - formation[p2].position);
                        if (diff.GetLength() < minDistanceFraction)
                        {
                            changed = true;
                            float distanceFactor = 1.0f - (diff.GetLength() / minDistanceFraction);
                            offset[p1] += diff.GetNormalized(new Vector3(0, 1, 0)) * minDistanceFraction * distanceFactor * 0.5f;
                            offset[p2] -= diff.GetNormalized(new Vector3(0, 1, 0)) * minDistanceFraction * distanceFactor * 0.5f;
                        }
                    }
                }
                if (changed)
                {
                    for (int p = 0; p < playerNum; p++)
                    {
                        formation[p].position += offset[p];
                        formation[p].position.x = clamp(formation[p].position.x, -1, 1);
                        formation[p].position.y = clamp(formation[p].position.y, -1, 1);
                    }
                }
                iterations++;
            }

            // team tactics
            tree = loader.Load(tacticsString);
            foreach (KeyValuePair<string, XMLTree> child in tree.children)
            {
                tactics.userProperties.Set(child.Key, (float)StringUtils.atof(child.Value.value));
                for (int t = 0; t < tacticTexts.GetLength(0); t++)
                {
                    if (child.Key == tacticTexts[t, 0])
                    {
                        tactics.humanReadableNames.Set(child.Key, tacticTexts[t, 1]);
                        tactics.descriptions.Set(child.Key, tacticTexts[t, 2]);
                        break;
                    }
                }
            }

            // factory tactics
            tree = loader.Load(factoryTacticsString);
            foreach (KeyValuePair<string, XMLTree> child in tree.children)
            {
                tactics.factoryProperties.Set(child.Key, (float)StringUtils.atof(child.Value.value));
            }

            // load players
            string order = "formationorder";
            if (national) order = "nationalformationorder";
            result = GameGlobals.GetDB().Query("select id from players where team_id = " + StringUtils.int_to_str(teamDatabaseID) + " or nationalteam_id = " + StringUtils.int_to_str(teamDatabaseID) + " order by " + order);
            for (int r = 0; r < result.data.Count; r++)
            {
                int playerDatabaseID = StringUtils.atoi(result.data[r][0]);
                playerData.Add(new PlayerData(playerDatabaseID));
            }
        }

        public string GetName() { return name; }
        public string GetShortName() { return shortName; }
        public string GetLogoUrl() { return logo_url; }
        public string GetKitUrl() { return kit_url; }
        public Vector3 GetColor1() { return color1; }
        public Vector3 GetColor2() { return color2; }
        public int GetDatabaseID() { return databaseID; }
        public TeamTactics GetTactics() { return tactics; }
        public TeamTactics GetTacticsWritable() { return tactics; }

        public FormationEntry GetFormationEntry(int num) { return formation[num]; }
        public void SetFormationEntry(int num, FormationEntry entry) { formation[num] = entry; }

        public void SwitchPlayers(int databaseID1, int databaseID2)
        {
            int index1 = -1;
            int index2 = -1;
            for (int i = 0; i < playerData.Count; i++)
            {
                if (playerData[i].GetDatabaseID() == databaseID1) index1 = i;
                if (playerData[i].GetDatabaseID() == databaseID2) index2 = i;
            }
            PlayerData tmp = playerData[index1];
            playerData[index1] = playerData[index2];
            playerData[index2] = tmp;
        }

        /// <summary>vector index# is entry in formation[index#]</summary>
        public List<PlayerData> GetPlayerData() { return playerData; }
        public int GetPlayerNum() { return playerData.Count; }
        public PlayerData GetPlayerData(int num) { return playerData[num]; }

        public PlayerData GetPlayerDataByDatabaseID(int id)
        {
            for (int i = 0; i < playerData.Count; i++)
            {
                if (playerData[i].GetDatabaseID() == id) return playerData[i];
            }
            return null;
        }

        public void SaveLineup()
        {
        }

        /// <summary>Writes the user tactics back (UPDATE support of Database arrives with the league mode, phase 8).</summary>
        public void SaveTactics()
        {
            var tactics_xml = new StringBuilder();
            foreach (KeyValuePair<string, string> property in tactics.userProperties.GetAll())
            {
                string tacticName = property.Key;
                tactics_xml.Append("<" + tacticName + ">" + StringUtils.real_to_str(tactics.userProperties.GetReal(tacticName)) + "</" + tacticName + ">\n");
            }
            GameGlobals.GetDB().Query("update teams set tactics_xml = \"" + tactics_xml + "\" where id = " + StringUtils.int_to_str(GetDatabaseID()) + ";");
        }

        public void Save()
        {
            SaveLineup();
            SaveTactics();
        }
    }
}
