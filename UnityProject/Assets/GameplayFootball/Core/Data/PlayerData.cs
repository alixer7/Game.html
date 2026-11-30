// Port of src/data/playerdata.{hpp,cpp}: a player's database record (name, roles, looks) and his stats, derived from
// the base stat, the profile and the age.
// Original: written by bastiaan konings schuiling 2008 - 2015, public domain.

using System;
using System.Collections.Generic;
using GameplayFootball.Blunted;
using static GameplayFootball.Blunted.BluntMath;

namespace GameplayFootball
{
    public class PlayerData
    {
        protected int databaseID;
        protected string firstName = "";
        protected string lastName = "";
        protected readonly List<e_PlayerRole> roles = new List<e_PlayerRole>();
        protected readonly Properties stats = new Properties();
        protected int skinColor;
        protected string hairStyle;
        protected string hairColor;
        protected float height;

        public PlayerData(int playerDatabaseID)
        {
            databaseID = playerDatabaseID;
            DatabaseResult result = GameGlobals.GetDB().Query("select firstname, lastname, role, base_stat, profile_xml, age, skincolor, hairstyle, haircolor, height from players where id = " + StringUtils.int_to_str(databaseID) + " limit 1");

            string roleString = "";
            string profileString = "";
            float baseStat = 0.0f;
            int age = 15;
            skinColor = (int)MathF.Round(random(1, 4), MidpointRounding.AwayFromZero);
            hairStyle = "short01";
            hairColor = "darkblonde";
            height = 1.8f;

            for (int c = 0; c < result.data[0].Count; c++)
            {
                string header = result.header[c];
                string value = result.data[0][c];
                if (header == "firstname") firstName = value;
                if (header == "lastname") lastName = value;
                if (header == "role") roleString = value;
                if (header == "base_stat") baseStat = (float)StringUtils.atof(value);
                if (header == "profile_xml") profileString = value;
                if (header == "age") age = StringUtils.atoi(value);
                if (header == "skincolor") skinColor = StringUtils.atoi(value);
                if (header == "hairstyle") hairStyle = value;
                if (header == "haircolor") hairColor = value;
                if (header == "height") height = (float)StringUtils.atof(value);
            }

            List<string> roleStrings = StringUtils.tokenize(roleString, " ");
            for (int i = 0; i < roleStrings.Count; i++)
            {
                roles.Add(GameUtils.GetRoleFromString(roleStrings[i]));
            }

            // get average stat for current age
            XMLLoader loader = new XMLLoader();
            XMLTree tree = loader.Load(profileString);
            foreach (KeyValuePair<string, XMLTree> child in tree.children)
            {
                float profileStat = (float)StringUtils.atof(child.Value.value); // profile value
                float value = GameUtils.CalculateStat(baseStat, profileStat, age, e_DevelopmentCurveType.e_DevelopmentCurveType_Normal);
                stats.Set(child.Key, value);
            }
        }

        /// <summary>officials, for example, use this constructor (original comment)</summary>
        public PlayerData()
        {
            skinColor = (int)MathF.Round(random(1, 4), MidpointRounding.AwayFromZero);
            hairStyle = "short01";
            hairColor = "darkblonde";
            height = 1.8f;
            foreach (string stat in AllStatNames) stats.Set(stat, (float)0.6);
        }

        /// <summary>The 22 stats, in the order PlayerBase averages them.</summary>
        public static readonly string[] AllStatNames =
        {
            "physical_balance", "physical_reaction", "physical_acceleration", "physical_velocity", "physical_stamina", "physical_agility", "physical_shotpower",
            "technical_standingtackle", "technical_slidingtackle", "technical_ballcontrol", "technical_dribble", "technical_shortpass", "technical_highpass",
            "technical_header", "technical_shot", "technical_volley",
            "mental_calmness", "mental_workrate", "mental_resilience", "mental_defensivepositioning", "mental_offensivepositioning", "mental_vision"
        };

        public string GetFirstName() { return firstName; }
        public string GetLastName() { return lastName; }
        public int GetDatabaseID() { return databaseID; }
        public List<e_PlayerRole> GetRoles() { return roles; }

        public float GetStat(string name)
        {
            if (!stats.Exists(name)) Log.Error("PlayerData", "GetStat", "Stat named '" + name + "' does not exist!");
            return stats.GetReal(name, 1.0f);
        }

        public int GetSkinColor() { return skinColor; }
        public string GetHairStyle() { return hairStyle; }
        public string GetHairColor() { return hairColor; }
        public float GetHeight() { return height; }
    }
}
