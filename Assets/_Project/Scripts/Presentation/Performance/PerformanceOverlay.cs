using UnityEngine;

namespace Attrition.Presentation
{
    /// <summary>Optional on-device overlay (Settings → Show performance) with the numbers needed for profiling sessions.</summary>
    public sealed class PerformanceOverlay : MonoBehaviour
    {
        public AdaptivePerformanceManager Performance;
        public SoldierPresentationManager Soldiers;
        public BattleAudioDirector Audio;
        public ImpactEffectsManager Effects;
        GUIStyle _style;

        void OnGUI()
        {
            if (!GameSettings.Current.ShowPerformanceOverlay || Performance == null) return;
            if (_style == null) _style = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(14, Screen.height / 50) };
            var p = Performance;
            string text = $"frame {p.SmoothedFrameMs:F1} ms (p95 {p.P95FrameMs:F1}, worst {p.WorstFrameMs:F1})\n" +
                          $"cpu {p.SmoothedCpuMs:F1}  gpu {p.SmoothedGpuMs:F1}  step {p.Ladder[p.CurrentStep].Name}\n" +
                          $"thermal headroom {p.Thermal?.Headroom:F2} status {p.Thermal?.Status}\n" +
                          (Soldiers != null ? $"soldiers T0 {Soldiers.ActiveTier0}  T1 {Soldiers.ActiveTier1}  inst {Soldiers.InstancedCount}\n" : "") +
                          (Audio != null ? $"audio voices {Audio.ActiveVoices}  " : "") +
                          (Effects != null ? $"tracers {Effects.ActiveTracers}" : "") +
                          $"\nmem {System.GC.GetTotalMemory(false) / (1024 * 1024)} MB managed";
            GUI.Label(new Rect(10, 10, Screen.width * 0.5f, Screen.height * 0.3f), text, _style);
        }
    }
}
