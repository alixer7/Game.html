using UnityEngine;

namespace Overcrest
{
    /// <summary>Short vibrations of a chosen strength. Devices that only know on and off feel the strong ones.</summary>
    internal sealed class Haptics
    {
        private const float Pause = 0.045f;
        private float _next;

#if UNITY_ANDROID && !UNITY_EDITOR
        private readonly AndroidJavaObject _vibrator;
        private readonly AndroidJavaClass _effects;
        private readonly bool _graded;

        public Haptics()
        {
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                {
                    _vibrator = activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
                }
                if (_vibrator == null || !_vibrator.Call<bool>("hasVibrator")) return;
                _graded = _vibrator.Call<bool>("hasAmplitudeControl");
                _effects = new AndroidJavaClass("android.os.VibrationEffect");
            }
            catch (AndroidJavaException problem)
            {
                Debug.LogWarning("Overcrest: no vibration on this device: " + problem.Message);
                _effects = null;
            }
        }

        private void Vibrate(float strength, int milliseconds)
        {
            if (_effects == null)
            {
                // Also makes Unity ask for the permission to vibrate.
                if (strength > 0.8f) Handheld.Vibrate();
                return;
            }
            int amplitude = Mathf.Clamp(Mathf.RoundToInt(40 + strength * 215), 1, 255);
            long duration = _graded ? milliseconds : Mathf.RoundToInt(milliseconds * Mathf.Lerp(0.5f, 1, strength));
            using (var effect = _effects.CallStatic<AndroidJavaObject>("createOneShot", duration, _graded ? amplitude : -1))
            {
                _vibrator.Call("vibrate", effect);
            }
        }
#else
        private static void Vibrate(float strength, int milliseconds)
        {
#if UNITY_IOS && !UNITY_EDITOR
            if (strength > 0.8f) Handheld.Vibrate();
#endif
        }
#endif

        public void Play(float strength, int milliseconds)
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + Pause;
            Vibrate(Mathf.Clamp01(strength), milliseconds);
        }
    }
}
