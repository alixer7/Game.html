// Port of src/data/matchdata.{hpp,cpp}.
// Original: written by bastiaan konings schuiling 2008 - 2015, public domain.

namespace GameplayFootball
{
    public sealed class MatchData
    {
        readonly TeamData[] teamData = new TeamData[2];
        readonly int[] goalCount = new int[2];
        readonly ulong[] possessionTime_ms = new ulong[2];
        float possession60seconds; // -600 to 600 for possession of team 1 / 2 respectively
        readonly int[] shots = new int[2];

        public MatchData(int team1DatabaseID, int team2DatabaseID)
        {
            teamData[0] = new TeamData(team1DatabaseID);
            teamData[1] = new TeamData(team2DatabaseID);
            goalCount[0] = 0;
            goalCount[1] = 0;
            possessionTime_ms[0] = 0;
            possessionTime_ms[1] = 0;
            possession60seconds = 0.0f;
            shots[0] = 0;
            shots[1] = 0;
        }

        public TeamData GetTeamData(int id) { return teamData[id]; }
        public int GetGoalCount(int id) { return goalCount[id]; }
        public void SetGoalCount(int id, int amount) { goalCount[id] = amount; }

        public void AddPossessionTime_10ms(int teamID)
        {
            possessionTime_ms[teamID] += 10;
            if (teamID == 0) possession60seconds = System.Math.Max(possession60seconds - 0.01f, -60.0f);
            else if (teamID == 1) possession60seconds = System.Math.Min(possession60seconds + 0.01f, 60.0f);
        }

        public ulong GetPossessionTime_ms(int teamID) { return possessionTime_ms[teamID]; }
        /// <summary>REMEMBER THESE ARE IRL INGAME SECONDS (original comment)</summary>
        public float GetPossessionFactor_60seconds() { return possession60seconds / 60.0f * 0.5f + 0.5f; }
        public void AddShot(int teamID) { shots[teamID] += 1; }
        public int GetShots(int teamID) { return shots[teamID]; }
    }
}
