using UnityEngine;

namespace Overcrest
{
    /// <summary>
    /// The only component that has to be in a scene. While playing it runs the game; in the editor it shows a track on the
    /// start line.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [AddComponentMenu("Overcrest/Stage")]
    public sealed class Stage : MonoBehaviour
    {
        [SerializeField] private Camera _camera;
        [SerializeField] private Light _sun;
        [SerializeField] private string _previewTrack = "first-light";

        private Game _game;
        private Preview _preview;

        internal static Stage Current { get; private set; }

        internal Preview Preview
        {
            get { return _preview; }
        }

        /// <summary>Lets the editor preview do some work. Returns true when there is something new to see.</summary>
        internal bool StepPreview()
        {
            return _preview != null && _preview.Step(_previewTrack);
        }

        private void OnEnable()
        {
            if (Current != null && Current != this)
            {
                Debug.LogWarning("Overcrest: a scene needs only one stage. This one stays idle.", this);
                return;
            }
            Current = this;
            GeneratedRoot.RemoveLeftovers();
            if (Application.isPlaying) _game = new Game(_camera, _sun);
            else _preview = new Preview(_camera, _sun);
        }

        private void OnDisable()
        {
            if (Current != this) return;
            Current = null;
            if (_game != null) _game.Dispose();
            if (_preview != null) _preview.Dispose();
            _game = null;
            _preview = null;
        }

        private void Update()
        {
            if (_game != null) _game.Frame();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused && _game != null) _game.Suspend();
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused && _game != null && !Application.isEditor) _game.Suspend();
        }

        /// <summary>Pressing Play works in any scene: if it has no stage, it gets one.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AddMissingStage()
        {
            if (Current == null) new GameObject("Stage").AddComponent<Stage>();
        }
    }
}
