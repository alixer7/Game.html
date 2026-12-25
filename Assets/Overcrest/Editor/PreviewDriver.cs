using System;
using UnityEditor;
using UnityEngine;

namespace Overcrest.EditorTools
{
    /// <summary>
    /// Keeps the preview of a track going while the game is not running, because Unity does not update a scene by itself in
    /// edit mode. The first time a track appears, the Scene view is moved to the start line.
    /// </summary>
    [InitializeOnLoad]
    internal static class PreviewDriver
    {
        private const string AlignedKey = "Overcrest.SceneViewAligned";

        private static bool _failed;

        static PreviewDriver()
        {
            EditorApplication.update += Update;
        }

        /// <summary>True while scenes belong to the person working on them, and not to a build, an import or a running game.</summary>
        internal static bool Idle
        {
            get
            {
                return !EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling && !EditorApplication.isUpdating
                    && !BuildPipeline.isBuildingPlayer && !Application.isBatchMode;
            }
        }

        /// <summary>Puts the Scene view where the camera of the game is.</summary>
        internal static void LookThroughCamera()
        {
            Camera camera = Camera.main;
            SceneView view = SceneView.lastActiveSceneView;
            if (camera == null || view == null) return;

            const float Distance = 12;
            Transform eye = camera.transform;
            view.LookAt(eye.position + eye.forward * Distance, eye.rotation, Distance * 0.5f, false, true);
        }

        private static void Update()
        {
            if (_failed || !Idle) return;
            Stage stage = Stage.Current;
            if (stage == null) return;

            try
            {
                if (!stage.StepPreview()) return;
            }
            catch (Exception exception)
            {
                // Once is enough: the same message a hundred times per second would bury the reason.
                _failed = true;
                Debug.LogException(exception, stage);
                return;
            }

            if (!SessionState.GetBool(AlignedKey, false))
            {
                SessionState.SetBool(AlignedKey, true);
                LookThroughCamera();
            }
            EditorApplication.QueuePlayerLoopUpdate();
            SceneView.RepaintAll();
        }
    }
}
