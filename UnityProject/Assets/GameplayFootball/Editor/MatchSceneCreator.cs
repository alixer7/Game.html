// Menu "Gameplay Football > Create Match Scene": a scene with the playable match (MatchRunner) saved as
// Assets/Scenes/Match.unity and put first in the build settings.

using GameplayFootball.Runtime;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GameplayFootball.EditorTools
{
    public static class MatchSceneCreator
    {
        const string ScenePath = "Assets/Scenes/Match.unity";

        [MenuItem("Gameplay Football/Create Match Scene")]
        public static void Create()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Scenes")) AssetDatabase.CreateFolder("Assets", "Scenes");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            foreach (Light l in Object.FindObjectsOfType<Light>()) Object.DestroyImmediate(l.gameObject); // the match has its own sun
            new GameObject("Match").AddComponent<MatchRunner>();
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            EditorUtility.DisplayDialog("Gameplay Football", "Created " + ScenePath + " (first scene of the build). Press Play to start.", "OK");
        }
    }
}
