using System.Reflection;
using Overcrest.Core;
using UnityEngine;

namespace Overcrest
{
    /// <summary>Lets the lab look at the inside of the Unity layer. Not part of the game.</summary>
    public static class Backstage
    {
        /// <summary>Builds the shipped scene: a camera, a sun and the stage.</summary>
        public static Stage OpenScene(string previewTrack)
        {
            var camera = new GameObject("Main Camera").AddComponent<Camera>();
            camera.gameObject.AddComponent<AudioListener>();
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;

            var holder = new GameObject("Stage");
            holder.SetActive(false);
            var stage = holder.AddComponent<Stage>();
            Set(stage, "_camera", camera);
            Set(stage, "_sun", sun);
            Set(stage, "_previewTrack", previewTrack);
            holder.SetActive(true);
            return stage;
        }

        public static void Choose(Stage stage, string previewTrack)
        {
            Set(stage, "_previewTrack", previewTrack);
        }

        public static bool StepPreview(Stage stage)
        {
            return stage.StepPreview();
        }

        /// <summary>The game behind the picture, either the running one or the editor preview.</summary>
        public static App AppOf(Stage stage)
        {
            object owner = Get(stage, "_game") ?? Get(stage, "_preview");
            return owner != null ? (App)Get(owner, "_app") : null;
        }

        private static void Set(object target, string field, object value)
        {
            target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
        }

        private static object Get(object target, string field)
        {
            return target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
        }
    }
}
