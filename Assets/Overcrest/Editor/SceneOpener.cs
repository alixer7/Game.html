using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

namespace Overcrest.EditorTools
{
    /// <summary>
    /// Unity greets a freshly downloaded project with an empty scene. This opens the game's scene instead, once per session
    /// and only if nothing else has been opened or changed.
    /// </summary>
    [InitializeOnLoad]
    internal static class SceneOpener
    {
        internal const string GameScene = "Assets/Overcrest/Scenes/Overcrest.unity";

        private const string DoneKey = "Overcrest.SceneOpened";

        static SceneOpener()
        {
            if (!SessionState.GetBool(DoneKey, false)) EditorApplication.update += Update;
        }

        private static void Update()
        {
            if (!PreviewDriver.Idle) return;
            EditorApplication.update -= Update;
            SessionState.SetBool(DoneKey, true);

            Scene scene = SceneManager.GetActiveScene();
            bool untouched = SceneManager.sceneCount == 1 && string.IsNullOrEmpty(scene.path) && !scene.isDirty;
            if (untouched && AssetDatabase.LoadAssetAtPath<SceneAsset>(GameScene) != null) EditorSceneManager.OpenScene(GameScene);
        }
    }
}
