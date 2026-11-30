// The globals of the original's main.hpp that gameplay code uses: GetDB(), GetConfiguration(), IsReleaseVersion().
// The Runtime layer (or a test) sets them up before a match is created.

using GameplayFootball.Blunted;

namespace GameplayFootball
{
    public static class GameGlobals
    {
        static Database database;
        static Properties configuration = new Properties();

        public static void SetDB(Database db) { database = db; }
        public static void SetConfiguration(Properties config) { configuration = config ?? new Properties(); }

        public static Database GetDB() { return database; }
        public static Properties GetConfiguration() { return configuration; }

        /// <summary>GetConfiguration()->SaveFile(GetConfigFilename()): the Runtime layer installs the writer.</summary>
        public static System.Action<Properties> configurationSaver;
        public static void SaveConfiguration() { configurationSaver?.Invoke(configuration); }

        static e_DebugMode debugMode = e_DebugMode.e_DebugMode_Off;
        public static void SetDebugMode(e_DebugMode mode) { debugMode = mode; }
        public static e_DebugMode GetDebugMode() { return debugMode; }

        static IGameFileSystem fileSystem;
        /// <summary>The game data (the original reads paths relative to its data directory).</summary>
        public static void SetFileSystem(IGameFileSystem fs) { fileSystem = fs; }
        public static IGameFileSystem GetFileSystem() { return fileSystem; }

        /// <summary>MenuTask::GetTeamKitNum: the kit chosen for each team of the queued fixture (menu defaults 1 / 2).</summary>
        static readonly int[] teamKitNums = { 1, 2 };
        public static void SetTeamKitNum(int teamID, int num) { teamKitNums[teamID] = num; }
        public static int GetTeamKitNum(int teamID) { return teamKitNums[teamID]; }

        /// <summary>The port always behaves like the original's release build.</summary>
        public static bool IsReleaseVersion() { return true; }
    }
}
