// Menu: Gameplay Football > Import Game Data...
//
// Imports the ORIGINAL game data folder (the one that contains "media/", e.g. from League-Soccer-Android-Source.zip)
// into the Unity project without converting anything:
//   * images (bmp/png/jpg/tga)  -> Assets/GameplayFootball/GameData/Textures/<same relative path>  (Unity textures)
//   * everything else           -> <UnityProject>/GameData/<same relative path>                     (raw, read by Core)
// and builds Resources/TextureLibrary.asset (original texture path -> Unity texture).
// The raw folder lives OUTSIDE Assets on purpose: Unity would import the game's .anim files as AnimationClips.

using System;
using System.Collections.Generic;
using System.IO;
using GameplayFootball.Runtime;
using UnityEditor;
using UnityEngine;

namespace GameplayFootball.EditorTools
{
    public sealed class GameDataImporter : EditorWindow
    {
        public const string TextureFolder = "Assets/GameplayFootball/GameData/Textures";
        public const string ResourcesFolder = "Assets/GameplayFootball/Resources";
        const string PrefKey = "GameplayFootball.GameDataSource";

        static readonly HashSet<string> imageExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".bmp", ".png", ".jpg", ".jpeg", ".tga" };

        string source;

        [MenuItem("Gameplay Football/Import Game Data...")]
        static void Open()
        {
            GetWindow<GameDataImporter>("Game Data");
        }

        void OnEnable()
        {
            source = EditorPrefs.GetString(PrefKey, "");
        }

        void OnGUI()
        {
            EditorGUILayout.HelpBox("Select the game's data folder: the folder that CONTAINS 'media' (and usually 'databases').\n" +
                                    "Files are copied unchanged. Images become Unity textures, everything else goes to " +
                                    GameDataLocator.RawFolderName + "/ next to Assets (read by the ported game code).", MessageType.Info);
            source = EditorGUILayout.TextField("Data folder", source);
            if (GUILayout.Button("Browse..."))
            {
                string picked = EditorUtility.OpenFolderPanel("Game data folder (contains 'media')", source, "");
                if (!string.IsNullOrEmpty(picked)) source = picked;
            }

            bool valid = !string.IsNullOrEmpty(source) && Directory.Exists(Path.Combine(source, "media"));
            if (!valid) EditorGUILayout.HelpBox("The selected folder has no 'media' sub folder.", MessageType.Warning);
            GUI.enabled = valid;
            if (GUILayout.Button("Import"))
            {
                EditorPrefs.SetString(PrefKey, source);
                Import(source);
            }
            GUI.enabled = true;

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Raw data: " + (Directory.Exists(Path.Combine(GameDataLocator.RawFolder, "media")) ? "present" : "missing") + "  (" + GameDataLocator.RawFolder + ")");
            if (GUILayout.Button("Rebuild texture library")) BuildTextureLibrary();
            if (GUILayout.Button("Build data pack now (also done automatically before every build)")) GameDataPack.Build();
        }

        public static void Import(string sourceFolder)
        {
            string raw = GameDataLocator.RawFolder;
            string textures = Path.GetFullPath(Path.Combine(Application.dataPath, "..", TextureFolder));
            string[] files = Directory.GetFiles(sourceFolder, "*", SearchOption.AllDirectories);
            int copiedRaw = 0, copiedTextures = 0;
            try
            {
                for (int i = 0; i < files.Length; i++)
                {
                    string file = files[i];
                    string rel = file.Substring(sourceFolder.Length).Replace('\\', '/').TrimStart('/');
                    if (rel.StartsWith(".") || rel.Contains("/.")) continue; // hidden files/folders
                    if (i % 50 == 0) EditorUtility.DisplayProgressBar("Importing game data", rel, (float)i / files.Length);

                    bool image = imageExtensions.Contains(Path.GetExtension(file));
                    string target = Path.Combine(image ? textures : raw, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    File.Copy(file, target, true);
                    if (image) copiedTextures++; else copiedRaw++;
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            AssetDatabase.Refresh();
            BuildTextureLibrary();
            GameDataLocator.Reset();
            Debug.Log("Game data imported: " + copiedRaw + " data files -> " + raw + ", " + copiedTextures + " textures -> " + TextureFolder);
        }

        public static void BuildTextureLibrary()
        {
            if (!AssetDatabase.IsValidFolder(TextureFolder))
            {
                Debug.LogWarning("No textures imported yet (" + TextureFolder + ")");
                return;
            }
            var library = ScriptableObject.CreateInstance<TextureLibrary>();
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { TextureFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (texture == null) continue;
                library.entries.Add(new TextureLibrary.Entry { path = path.Substring(TextureFolder.Length + 1), texture = texture });
            }

            Directory.CreateDirectory(Path.GetFullPath(Path.Combine(Application.dataPath, "..", ResourcesFolder)));
            AssetDatabase.Refresh();
            string assetPath = ResourcesFolder + "/" + TextureLibrary.ResourceName + ".asset";
            AssetDatabase.DeleteAsset(assetPath);
            AssetDatabase.CreateAsset(library, assetPath);
            AssetDatabase.SaveAssets();
            Debug.Log("Texture library: " + library.entries.Count + " textures");
        }
    }
}
