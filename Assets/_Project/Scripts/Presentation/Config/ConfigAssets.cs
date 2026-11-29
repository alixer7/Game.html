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
        [Tooltip("Reload / handling layers, triggered by the first-person action timeline")]
        public AudioClip MagOut, MagIn, Charge, ShellIn, Pump, Equip;

        [Header("First person (camera space: +Z forward, +Y up, +X right)")]
        [Tooltip("Where the weapon's Sight point sits relative to the eye when firing from the hip")]
        public Vector3 HipSightOffset = new Vector3(0.10f, -0.11f, 0.30f);
        [Tooltip("Eye-to-sight distance when aiming down sights (optic eye relief)")] public float EyeRelief = 0.075f;
        [Tooltip("Full-screen scope view when aiming (high magnification optics)")] public bool ScopeOverlay;
        [Tooltip("kg - heavier weapons have slower, larger sway and inertia")] public float Mass = 3.5f;
        public float ViewKickBack = 0.035f, ViewKickPitch = 3.2f, ViewKickRoll = 1.5f;
        public ReloadStyle Reload = ReloadStyle.Magazine;
        public CycleStyle Cycle = CycleStyle.None;

        [Header("Hands (weapon frame: +Z barrel, +Y up, +X right)")]
        public Vector3 RightFingers = new Vector3(-0.22f, -0.35f, 0.91f);
        public Vector3 RightPalm = new Vector3(-1f, 0f, 0.08f);
        public Vector3 LeftFingers = new Vector3(0.55f, 0.22f, 0.8f);
        public Vector3 LeftPalm = new Vector3(0.32f, 0.95f, 0f);
        [Range(0, 90)] public float RightCurl = 62f, LeftCurl = 52f;
        [Range(0, 1)] public float TriggerFingerCurl = 0.45f;

        [Header("Stats")]
        public bool OverrideStats;
        public WeaponStats Stats;
    }

    public enum ReloadStyle : byte { Magazine = 0, Belt = 1, Shells = 2, Rounds = 3 }
    public enum CycleStyle : byte { None = 0, Bolt = 1, Pump = 2 }

    /// <summary>Visual setup shared by soldiers of one team (LOD meshes, animator, far-crowd instancing material).</summary>
    [CreateAssetMenu(menuName = "Attrition/Soldier Visual Profile", fileName = "SoldierVisuals")]
    public sealed class SoldierVisualProfile : ScriptableObject
    {
        [Tooltip("Full rig: 60+ bones, IK, facial (render tier 0)")] public SoldierVisual Tier0Prefab;
        [Tooltip("Reduced rig: ~30 bones, no IK (render tier 1)")] public SoldierVisual Tier1Prefab;
        [Tooltip("Ragdoll copy used for near deaths (pooled, budgeted)")] public GameObject RagdollPrefab;
        [Header("Realistic soldiers: variants per team (index = TeamId). Each variant is a full LODGroup prefab.")]
        public SoldierVisual[] BlueVariants, RedVariants;
        [Tooltip("Ragdoll per variant (same skeleton), aligned with the variant arrays")] public GameObject[] BlueRagdolls, RedRagdolls;
        [Tooltip("Third-person weapon models, index = weapon id")] public WeaponModel[] WeaponModels = new WeaponModel[WeaponCatalog.Count];
        public WeaponDefinition[] WeaponDefinitions = new WeaponDefinition[WeaponCatalog.Count];
        [Tooltip("Far crowd material per team (vertex animation texture shader), index = TeamId")] public Material[] CrowdMaterials;
        [Tooltip("Tier-3 crowd material per team (low mesh VAT), index = TeamId")] public Material[] CrowdMaterialsLow;
        [Tooltip("Arm / foot IK and finger curl for tier 0 within this distance (m)")] public float FullRigDistance = 35f;

        public SoldierVisual[] Variants(TeamId team) => team == TeamId.Blue ? BlueVariants : RedVariants;
        public GameObject[] Ragdolls(TeamId team) => team == TeamId.Blue ? BlueRagdolls : RedRagdolls;
        [Header("Far crowd (GPU instanced, vertex animation texture)")]
        public Mesh CrowdMesh;
        public Material CrowdMaterial;           // must enable GPU instancing; samples _AnimFrame, _Stance, _Team
        public Mesh CrowdMeshLow;                // tier 3 (impostor-like low poly)
        public int Tier0Budget = 24, Tier1Budget = 64;
        public Color[] TeamTints = { new Color(0.42f, 0.47f, 0.36f), new Color(0.48f, 0.42f, 0.33f) };
    }
}
