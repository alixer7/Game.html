using System;
using UnityEngine;
#if ATTRITION_URP
using UnityEngine.Rendering.Universal;
#endif

namespace Attrition.Presentation
{
    /// <summary>
    /// Keeps the game near 60 FPS on phones by moving along a quality ladder, one step at a time, using CPU and GPU
    /// frame times (FrameTimingManager), frame-time spikes and the thermal forecast. Hysteresis (separate up/down
    /// thresholds) and cooldowns prevent oscillation. It never touches gameplay rules: it only changes rendering
    /// cost, effect/audio budgets and the LOD pressure that schedules *how often* distant AI thinks — symmetrically
    /// for both teams, with engagement coupling in the simulation keeping fights fair.
    /// </summary>
    public sealed class AdaptivePerformanceManager : MonoBehaviour
    {
        [Serializable]
        public struct QualityStep
        {
            public string Name;
            public float RenderScale;
            public float ShadowDistance;
            public int ShadowCascades;
            public float LodBias;
            public int ParticleBudget;
            public int AudioVoices;
            public float SimLodPressure;   // 0..1 → ViewContext.PerfPressure
            public int Tier0Budget, Tier1Budget;   // full-rig / reduced-rig soldiers (presentation only)
            public float FullRigDistance;          // arm + foot IK and finger curl range (m)
            public float TreeDistance;             // terrain tree draw distance (m)
        }

        public QualityStep[] Ladder =
        {
            new QualityStep { Name = "Ultra",  RenderScale = 1.0f,  ShadowDistance = 90f, ShadowCascades = 2, LodBias = 1.4f, ParticleBudget = 32, AudioVoices = 28, SimLodPressure = 0f, Tier0Budget = 24, Tier1Budget = 64, FullRigDistance = 35f, TreeDistance = 1200f },
            new QualityStep { Name = "High",   RenderScale = 0.9f,  ShadowDistance = 70f, ShadowCascades = 2, LodBias = 1.2f, ParticleBudget = 28, AudioVoices = 24, SimLodPressure = 0.1f, Tier0Budget = 20, Tier1Budget = 56, FullRigDistance = 30f, TreeDistance = 1000f },
            new QualityStep { Name = "Medium", RenderScale = 0.8f,  ShadowDistance = 50f, ShadowCascades = 1, LodBias = 1.0f, ParticleBudget = 22, AudioVoices = 20, SimLodPressure = 0.3f, Tier0Budget = 16, Tier1Budget = 48, FullRigDistance = 24f, TreeDistance = 800f },
            new QualityStep { Name = "Low",    RenderScale = 0.7f,  ShadowDistance = 35f, ShadowCascades = 1, LodBias = 0.8f, ParticleBudget = 16, AudioVoices = 16, SimLodPressure = 0.6f, Tier0Budget = 12, Tier1Budget = 40, FullRigDistance = 16f, TreeDistance = 600f },
            new QualityStep { Name = "Minimum",RenderScale = 0.6f,  ShadowDistance = 20f, ShadowCascades = 1, LodBias = 0.6f, ParticleBudget = 10, AudioVoices = 12, SimLodPressure = 1f, Tier0Budget = 8, Tier1Budget = 32, FullRigDistance = 10f, TreeDistance = 450f },
        };

        public SoldierPresentationManager Soldiers;
        public float TargetFrameMs = 16.67f;
        [Tooltip("Step down when the smoothed frame time exceeds target * this")] public float DownThreshold = 1.06f;
        [Tooltip("Step up when the smoothed frame time is below target * this")] public float UpThreshold = 0.78f;
        public float DownCooldown = 2f, UpCooldown = 12f;
        public int StartStep = 1;

        public int CurrentStep { get; private set; }
        public float SmoothedCpuMs { get; private set; }
        public float SmoothedGpuMs { get; private set; }
        public float SmoothedFrameMs { get; private set; }
        public float P95FrameMs { get; private set; }
        public float WorstFrameMs { get; private set; }
        public ThermalMonitor Thermal { get; private set; }
        public float PerfPressure => Ladder.Length > 0 ? Ladder[CurrentStep].SimLodPressure : 0f;
        public event Action<QualityStep> OnStepChanged;

        readonly FrameTiming[] _timings = new FrameTiming[1];
        readonly float[] _window = new float[120];
        readonly float[] _sorted = new float[120];
        int _windowIndex, _windowCount;
        float _lastChange;

        void Start()
        {
            Application.targetFrameRate = 60;
            QualitySettings.vSyncCount = 0;
            Thermal = new ThermalMonitor();
            CurrentStep = Mathf.Clamp(Mathf.Min(StartStep, 3 - GameSettings.Current.QualityLevel + 1), 0, Ladder.Length - 1);
            Apply();
        }

        void Update()
        {
            float frameMs = Time.unscaledDeltaTime * 1000f;
            FrameTimingManager.CaptureFrameTimings();
            float cpu = frameMs, gpu = 0f;
            if (FrameTimingManager.GetLatestTimings(1, _timings) > 0)
            {
                cpu = (float)_timings[0].cpuFrameTime;
                gpu = (float)_timings[0].gpuFrameTime;
            }
            const float k = 0.06f;
            SmoothedFrameMs = Mathf.Lerp(SmoothedFrameMs <= 0f ? frameMs : SmoothedFrameMs, frameMs, k);
            SmoothedCpuMs = Mathf.Lerp(SmoothedCpuMs <= 0f ? cpu : SmoothedCpuMs, cpu, k);
            if (gpu > 0f) SmoothedGpuMs = Mathf.Lerp(SmoothedGpuMs <= 0f ? gpu : SmoothedGpuMs, gpu, k);
            _window[_windowIndex] = frameMs;
            _windowIndex = (_windowIndex + 1) % _window.Length;
            _windowCount = Mathf.Min(_windowCount + 1, _window.Length);
            if ((Time.frameCount & 15) == 0) ComputePercentiles();
            Thermal.Poll();

            if (!GameSettings.Current.AdaptivePerformance) return;
            float since = Time.unscaledTime - _lastChange;
            float load = Mathf.Max(SmoothedFrameMs, Mathf.Max(SmoothedCpuMs, SmoothedGpuMs));
            bool hot = Thermal.Headroom >= 0.85f || Thermal.Status >= 3;
            bool warm = Thermal.Headroom >= 0.7f || Thermal.Status >= 2;
            bool spiky = P95FrameMs > TargetFrameMs * 1.35f;
            if ((load > TargetFrameMs * DownThreshold || spiky || hot) && since > DownCooldown && CurrentStep < Ladder.Length - 1)
            {
                CurrentStep++; Apply();
            }
            else if (load < TargetFrameMs * UpThreshold && !spiky && !warm && since > UpCooldown && CurrentStep > 0)
            {
                CurrentStep--; Apply();
            }
        }

        void ComputePercentiles()
        {
            Array.Copy(_window, _sorted, _windowCount);
            Array.Sort(_sorted, 0, _windowCount);
            P95FrameMs = _sorted[Mathf.Clamp((int)(_windowCount * 0.95f), 0, _windowCount - 1)];
            WorstFrameMs = _sorted[_windowCount - 1];
        }

        void Apply()
        {
            _lastChange = Time.unscaledTime;
            var s = Ladder[CurrentStep];
            QualitySettings.shadowDistance = s.ShadowDistance;
            QualitySettings.lodBias = s.LodBias;
#if ATTRITION_URP
            if (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                urp.renderScale = s.RenderScale;
                urp.shadowDistance = s.ShadowDistance;
                urp.shadowCascadeCount = s.ShadowCascades;
            }
#else
            QualitySettings.shadowCascades = s.ShadowCascades;
#endif
            // presentation-only detail: never changes what any soldier can see, hear or hit
            if (Soldiers != null && s.Tier0Budget > 0) Soldiers.SetBudgets(s.Tier0Budget, s.Tier1Budget);
            if (s.FullRigDistance > 0f) SoldierVisual.FullRigDistanceOverride = s.FullRigDistance;
            var terrain = Terrain.activeTerrain;
            if (terrain != null && s.TreeDistance > 0f) terrain.treeDistance = s.TreeDistance;
            OnStepChanged?.Invoke(s);
        }
    }
}
