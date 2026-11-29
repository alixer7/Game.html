using UnityEngine;

namespace Attrition.Presentation
{
    /// <summary>
    /// Device thermal state without extra packages: Android PowerManager (API 29 thermal status, API 30 thermal
    /// headroom forecast) through JNI. Returns -1 when unavailable (editor, older devices) and the performance
    /// manager falls back to frame-time based detection only.
    /// </summary>
    public sealed class ThermalMonitor
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        AndroidJavaObject _powerManager;
        int _sdk;
#endif
        float _nextPoll;
        public float Headroom { get; private set; } = -1f;   // 0 = cool .. 1 = throttling (forecast 10 s ahead)
        public int Status { get; private set; } = -1;        // PowerManager.THERMAL_STATUS_* (0 none .. 6 shutdown)

        public ThermalMonitor()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var version = new AndroidJavaClass("android.os.Build$VERSION")) _sdk = version.GetStatic<int>("SDK_INT");
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                    _powerManager = activity.Call<AndroidJavaObject>("getSystemService", "power");
            }
            catch (System.Exception e) { Debug.LogWarning("Thermal API unavailable: " + e.Message); }
#endif
        }

        public void Poll()
        {
            if (Time.unscaledTime < _nextPoll) return;
            _nextPoll = Time.unscaledTime + 2f; // JNI calls are not free: poll slowly
#if UNITY_ANDROID && !UNITY_EDITOR
            if (_powerManager == null) return;
            try
            {
                if (_sdk >= 29) Status = _powerManager.Call<int>("getCurrentThermalStatus");
                if (_sdk >= 30)
                {
                    float h = _powerManager.Call<float>("getThermalHeadroom", 10);
                    Headroom = float.IsNaN(h) ? -1f : Mathf.Clamp01(h);
                }
            }
            catch (System.Exception) { _powerManager = null; }
#endif
        }
    }
}
