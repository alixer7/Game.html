using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Overcrest.EditorTools
{
    /// <summary>
    /// The project comes with all of its settings. They can still get lost, for example when only the Assets folder is copied
    /// into another project. This puts back the few the game cannot do without and says so in the console.
    /// </summary>
    [InitializeOnLoad]
    internal static class ProjectGuard
    {
        private const string DefaultPipeline = "Assets/Overcrest/Settings/High.asset";

        static ProjectGuard()
        {
            EditorApplication.delayCall += Check;
        }

        private static void Check()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            CheckPipeline();
            CheckColours();
            CheckScene();
#if !ENABLE_LEGACY_INPUT_MANAGER
            Debug.LogError("Overcrest reads touches and keys through the Input Manager, which is switched off. Please set Edit > Project Settings > Player > Active Input Handling to 'Input Manager (Old)' or 'Both'.");
#endif
        }

        private static void CheckPipeline()
        {
            if (GraphicsSettings.defaultRenderPipeline is UniversalRenderPipelineAsset) return;
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(DefaultPipeline);
            if (pipeline == null) return;
            GraphicsSettings.defaultRenderPipeline = pipeline;
            Debug.Log("Overcrest: switched the project to the game's render pipeline.", pipeline);
        }

        private static void CheckColours()
        {
            if (PlayerSettings.colorSpace == ColorSpace.Linear) return;
            PlayerSettings.colorSpace = ColorSpace.Linear;
            Debug.Log("Overcrest: switched the project to linear colours.");
        }

        private static void CheckScene()
        {
            EditorBuildSettingsScene[] scenes = EditorBuildSettings.scenes;
            if (scenes.Any(scene => scene.path == SceneOpener.GameScene)) return;
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(SceneOpener.GameScene) == null) return;
            EditorBuildSettings.scenes = scenes.Prepend(new EditorBuildSettingsScene(SceneOpener.GameScene, true)).ToArray();
            Debug.Log("Overcrest: added the game's scene to the build.");
        }
    }
}
