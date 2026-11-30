// Where the original game data (media/..., databases/...) comes from at runtime.
//
//  * In the Unity Editor: the raw folder  <UnityProject>/GameData  (outside Assets on purpose: Unity would try to
//    import the game's .anim files as its own AnimationClips).
//  * In player builds: Resources/GameDataPack.bytes, a zip of that folder generated automatically before every
//    build (Editor/GameDataBuildStep.cs). Works identically on Android, iOS and desktop.
// Textures are imported as regular Unity textures instead (see TextureLibrary).

using System.IO;
using GameplayFootball.Blunted;
using UnityEngine;

namespace GameplayFootball.Runtime
{
    public static class GameDataLocator
    {
        public const string RawFolderName = "GameData";
        public const string PackResourceName = "GameDataPack";

        static IGameFileSystem cached;

        /// <summary>&lt;project&gt;/GameData (Editor only).</summary>
        public static string RawFolder => Path.GetFullPath(Path.Combine(Application.dataPath, "..", RawFolderName));

        public static IGameFileSystem Open()
        {
            if (cached != null) return cached;

#if UNITY_EDITOR
            if (Directory.Exists(Path.Combine(RawFolder, "media")))
            {
                cached = new DirectoryFileSystem(RawFolder);
                return cached;
            }
#endif
            TextAsset pack = Resources.Load<TextAsset>(PackResourceName);
            if (pack != null)
            {
                cached = new ZipFileSystem(pack.bytes);
                Resources.UnloadAsset(pack);
                return cached;
            }

            throw new FileNotFoundException("Game data not found. Use the menu 'Gameplay Football > Import Game Data...' first " +
                                            "(expected " + RawFolder + "/media or Resources/" + PackResourceName + ".bytes).");
        }

        /// <summary>Drop the cached file system (e.g. after re-importing data in the editor).</summary>
        public static void Reset() { cached = null; }
    }
}
