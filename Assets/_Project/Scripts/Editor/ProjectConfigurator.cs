using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Attrition.EditorTools
{
    /// <summary>
    /// One-click (and first-open) project configuration for the target platform: Android, IL2CPP, ARM64,
    /// Vulkan with OpenGL ES 3 fallback, ASTC, optimized frame pacing, linear colour, incremental GC and a
    /// mobile-tuned URP asset (SRP Batcher on, HDR off, 2x MSAA, two shadow cascades).
    /// </summary>
    [InitializeOnLoad]
    public static class ProjectConfigurator
    {
        const string DoneKey = "Attrition.ProjectConfigured.v1";
        const string UrpAssetPath = "Assets/_Project/Settings/URP_Mobile.asset";
        const string UrpRendererPath = "Assets/_Project/Settings/URP_Mobile_Renderer.asset";

        static ProjectConfigurator()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorPrefs.GetBool(DoneKey + Application.dataPath, false)) return;
                Configure();
                EditorPrefs.SetBool(DoneKey + Application.dataPath, true);
            };
        }

        [MenuItem("Attrition/Configure Project (Android + URP)", priority = 1)]
        /// <summary>Names the layers the game uses (TagManager): 9 Viewmodel (first-person arms + weapon, overlay camera).</summary>
        public static void ConfigureLayers()
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            if (assets == null || assets.Length == 0) return;
            var so = new SerializedObject(assets[0]);
            var layers = so.FindProperty("layers");
            if (layers == null || layers.arraySize <= 9) return;
            var l9 = layers.GetArrayElementAtIndex(9);
            if (string.IsNullOrEmpty(l9.stringValue)) { l9.stringValue = "Viewmodel"; so.ApplyModifiedProperties(); }
        }

        public static void Configure()
        {
            ConfigureLayers();
            var android = NamedBuildTarget.Android;
            PlayerSettings.companyName = "Attrition Studio";
            PlayerSettings.productName = "Attrition";
            PlayerSettings.SetApplicationIdentifier(android, "com.attrition.battle");
            PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetManagedStrippingLevel(android, ManagedStrippingLevel.Medium);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel29;
            PlayerSettings.Android.optimizedFramePacing = true;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan, GraphicsDeviceType.OpenGLES3 });
            EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.gcIncremental = true;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
#if UNITY_2022_2_OR_NEWER
            PlayerSettings.meshDeformation = MeshDeformation.GPUBatched;
#else
            PlayerSettings.gpuSkinning = true;
#endif
            QualitySettings.vSyncCount = 0;
            ConfigureUrp();
            AssetDatabase.SaveAssets();
            Debug.Log("Attrition: project configured for Android (IL2CPP/ARM64/Vulkan/ASTC) with the mobile URP asset.");
        }

        static void ConfigureUrp()
        {
            var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(UrpAssetPath);
            if (asset == null)
            {
                System.IO.Directory.CreateDirectory("Assets/_Project/Settings");
                var rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(rendererData, UrpRendererPath);
                asset = UniversalRenderPipelineAsset.Create(rendererData);
                AssetDatabase.CreateAsset(asset, UrpAssetPath);
            }
            asset.useSRPBatcher = true;
            asset.supportsHDR = false;
            asset.msaaSampleCount = 2;
            asset.renderScale = 1f;
            asset.shadowDistance = 70f;
            asset.shadowCascadeCount = 2;
            asset.supportsCameraDepthTexture = false;
            asset.supportsCameraOpaqueTexture = false;
            EditorUtility.SetDirty(asset);
            GraphicsSettings.defaultRenderPipeline = asset;
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = asset;
            }
        }
    }
}
