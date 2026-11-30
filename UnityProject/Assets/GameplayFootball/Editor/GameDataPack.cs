// Packs the raw game data folder (<UnityProject>/GameData, see GameDataLocator) into
// Assets/GameplayFootball/Resources/GameDataPack.bytes - a zip read by ZipFileSystem in player builds.
// Runs automatically before every build (GameDataBuildStep) and from the menu.

using System.IO;
using System.IO.Compression;
using GameplayFootball.Runtime;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace GameplayFootball.EditorTools
{
    public static class GameDataPack
    {
        public const string PackPath = GameDataImporter.ResourcesFolder + "/" + GameDataLocator.PackResourceName + ".bytes";

        [MenuItem("Gameplay Football/Build Data Pack")]
        public static void Build()
        {
            string raw = GameDataLocator.RawFolder;
            if (!Directory.Exists(raw))
            {
                Debug.LogWarning("No raw game data at " + raw + " - use 'Gameplay Football > Import Game Data...' first.");
                return;
            }

            string target = Path.GetFullPath(Path.Combine(Application.dataPath, "..", PackPath));
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            if (File.Exists(target)) File.Delete(target);

            int count = 0;
            using (FileStream stream = File.Create(target))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                foreach (string file in Directory.GetFiles(raw, "*", SearchOption.AllDirectories))
                {
                    string rel = file.Substring(raw.Length).Replace('\\', '/').TrimStart('/');
                    if (rel.StartsWith(".") || rel.Contains("/.")) continue;
                    ZipArchiveEntry entry = archive.CreateEntry(rel, System.IO.Compression.CompressionLevel.Optimal);
                    using (Stream entryStream = entry.Open())
                    using (FileStream input = File.OpenRead(file))
                    {
                        input.CopyTo(entryStream);
                    }
                    count++;
                }
            }

            AssetDatabase.ImportAsset(PackPath);
            Debug.Log("Game data pack: " + count + " files -> " + PackPath + " (" + (new FileInfo(target).Length / 1024) + " KB)");
        }
    }

    public sealed class GameDataBuildStep : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            GameDataPack.Build();
        }
    }
}
