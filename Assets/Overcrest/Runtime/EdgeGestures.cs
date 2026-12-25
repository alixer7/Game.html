using UnityEngine;

namespace Overcrest
{
    /// <summary>
    /// Keeps Android's "back" gesture away from the edges of the display while somebody is driving, because the steering thumb
    /// slides there. In menus and during a pause the gesture works as usual.
    /// </summary>
    internal sealed class EdgeGestures
    {
        private bool _held;

        public void Hold(bool hold)
        {
            if (hold == _held) return;
            _held = hold;
#if UNITY_ANDROID && !UNITY_EDITOR
            try { Tell(hold); }
            catch (AndroidJavaException problem) { Debug.LogWarning("Overcrest: edge gestures stay on: " + problem.Message); }
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private const int FirstVersion = 29;
        private readonly bool _known = SystemVersion() >= FirstVersion;

        private static int SystemVersion()
        {
            using (var version = new AndroidJavaClass("android.os.Build$VERSION")) return version.GetStatic<int>("SDK_INT");
        }

        private void Tell(bool hold)
        {
            if (!_known) return;
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            {
                AndroidJavaObject activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                activity.Call("runOnUiThread", new AndroidJavaRunnable(() =>
                {
                    using (activity)
                    using (var window = activity.Call<AndroidJavaObject>("getWindow"))
                    using (var view = window.Call<AndroidJavaObject>("getDecorView"))
                    using (var areas = new AndroidJavaObject("java.util.ArrayList"))
                    {
                        if (hold)
                        {
                            using (var all = new AndroidJavaObject("android.graphics.Rect", 0, 0, view.Call<int>("getWidth"), view.Call<int>("getHeight")))
                                areas.Call<bool>("add", all);
                        }
                        view.Call("setSystemGestureExclusionRects", areas);
                    }
                }));
            }
        }
#endif
    }
}
