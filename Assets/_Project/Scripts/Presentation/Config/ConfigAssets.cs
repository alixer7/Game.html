using Attrition.Simulation;
using UnityEngine;

namespace Attrition.Presentation
{
    /// <summary>All simulation tunables as an asset (designers tweak values without code; baked into SimConfig at start).</summary>
    [CreateAssetMenu(menuName = "Attrition/Battle Config", fileName = "BattleConfig")]
    public sealed class BattleConfigAsset : ScriptableObject
    {
        public SimConfig Config = SimConfig.CreateDefault();

        [ContextMenu("Reset To Defaults")]
        void ResetToDefaults() => Config = SimConfig.CreateDefault();
    }

    /// <summary>Presentation + optional stat override for one of the eight weapons (index = WeaponStats.Id).</summary>
    [CreateAssetMenu(menuName = "Attrition/Weapon Definition", fileName = "Weapon")]
    public sealed class WeaponDefinition : ScriptableObject
    {
        [Range(0, 7)] public int WeaponId;
        public string DisplayName = "AR-5 Warden";
        [TextArea] public string Description;
        public Sprite Icon;

        [Header("Models")]
        public GameObject FirstPersonPrefab;     // arms + weapon viewmodel (LOD0 only)
        public GameObject WorldPrefab;           // third person / dropped weapon (with LODGroup)
        public Vector3 ViewOffset = new Vector3(0.12f, -0.16f, 0.32f);
        public Vector3 AdsOffset = new Vector3(0f, -0.085f, 0.22f);
        public float AdsFieldOfView = 48f;

        [Header("Effects")]
        public ParticleSystem MuzzleFlash;
        public ParticleSystem MuzzleSmoke;
        public ParticleSystem ShellEject;
        public float SmokeHeatThreshold = 0.35f;

        [Header("Audio")]
        public AudioClip[] ShotNear;
        public AudioClip[] ShotFar;              // distant report (> 150 m), mixed by distance
        public AudioClip ShotTailOutdoor, ShotTailIndoor;
        public AudioClip ReloadClip, EmptyClick, BoltCycle;

        [Header("Stats")]
        public bool OverrideStats;
        public WeaponStats Stats;
    }

    /// <summary>Visual setup shared by soldiers of one team (LOD meshes, animator, far-crowd instancing material).</summary>
    [CreateAssetMenu(menuName = "Attrition/Soldier Visual Profile", fileName = "SoldierVisuals")]
    public sealed class SoldierVisualProfile : ScriptableObject
    {
        [Tooltip("Full rig: 60+ bones, IK, facial (render tier 0)")] public SoldierVisual Tier0Prefab;
        [Tooltip("Reduced rig: ~30 bones, no IK (render tier 1)")] public SoldierVisual Tier1Prefab;
        [Tooltip("Ragdoll copy used for near deaths (pooled, budgeted)")] public GameObject RagdollPrefab;
        [Header("Far crowd (GPU instanced, vertex animation texture)")]
        public Mesh CrowdMesh;
        public Material CrowdMaterial;           // must enable GPU instancing; samples _AnimFrame, _Stance, _Team
        public Mesh CrowdMeshLow;                // tier 3 (impostor-like low poly)
        public int Tier0Budget = 24, Tier1Budget = 64;
        public Color[] TeamTints = { new Color(0.42f, 0.47f, 0.36f), new Color(0.48f, 0.42f, 0.33f) };
    }
}
