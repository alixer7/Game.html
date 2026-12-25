using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Overcrest.Lab.UnityProject
{
    /// <summary>
    /// The files in ProjectSettings and the package list. Only what the game depends on is written down; Unity fills in the
    /// rest with its defaults the first time it saves the settings.
    /// </summary>
    internal static class ProjectSettingsFiles
    {
        private const string Icons = "Assets/Overcrest/Icons/";

        public static Dictionary<string, string> All()
        {
            return new Dictionary<string, string>
            {
                ["ProjectVersion.txt"] = "m_EditorVersion: " + UnityFiles.EditorVersion + "\n",
                ["ProjectSettings.asset"] = Player(),
                ["GraphicsSettings.asset"] = Graphics(),
                ["QualitySettings.asset"] = Quality(),
                ["EditorBuildSettings.asset"] = Scenes(),
                ["EditorSettings.asset"] = Editor(),
                ["TagManager.asset"] = Layers(),
                ["InputManager.asset"] = Input(),
                ["TimeManager.asset"] = Head(5, "TimeManager") + "  Fixed Timestep: 0.02\n  Maximum Allowed Timestep: 0.1\n  m_TimeScale: 1\n  Maximum Particle Timestep: 0.03\n",
                ["AudioManager.asset"] = Sound(),
                ["URPProjectSettings.asset"] = RenderPipelineState()
            };
        }

        public static string Manifest()
        {
            string[] modules = { "androidjni", "animation", "assetbundle", "audio", "imageconversion", "imgui", "jsonserialize", "particlesystem", "physics", "screencapture", "terrain", "ui", "uielements" };
            var text = new StringBuilder("{\n  \"dependencies\": {\n    \"com.unity.render-pipelines.universal\": \"17.0.3\",\n    \"com.unity.ugui\": \"2.0.0\"");
            foreach (string module in modules) text.Append(",\n    \"com.unity.modules.").Append(module).Append("\": \"1.0.0\"");
            return text.Append("\n  }\n}\n").ToString();
        }

        private static string Head(int type, string name)
        {
            return "%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!" + type + " &1\n" + name + ":\n  m_ObjectHideFlags: 0\n";
        }

        private static string Player()
        {
            var text = new StringBuilder(Head(129, "PlayerSettings"));
            text.Append("  serializedVersion: 28\n  productGUID: ").Append(UnityFiles.Guid("product")).Append('\n');
            text.Append("  AndroidProfiler: 0\n  AndroidFilterTouchesWhenObscured: 0\n  AndroidEnableSustainedPerformanceMode: 0\n");
            text.Append("  defaultScreenOrientation: 4\n  targetDevice: 2\n  useOnDemandResources: 0\n  accelerometerFrequency: 60\n");
            text.Append("  companyName: Overcrest\n  productName: Overcrest\n  defaultCursor: {fileID: 0}\n  cursorHotspot: {x: 0, y: 0}\n");
            text.Append("  m_SplashScreenBackgroundColor: {r: 0.039215688, g: 0.05882353, b: 0.09019608, a: 1}\n  m_ShowUnitySplashScreen: 0\n  m_ShowUnitySplashLogo: 0\n");
            text.Append("  defaultScreenWidth: 1920\n  defaultScreenHeight: 1080\n  m_StereoRenderingPath: 0\n  m_ActiveColorSpace: 1\n  unsupportedMSAAFallback: 1\n  m_MTRendering: 1\n");
            text.Append("  m_StackTraceTypes: 010000000100000001000000010000000100000001000000\n");
            text.Append("  allowedAutorotateToPortrait: 0\n  allowedAutorotateToPortraitUpsideDown: 0\n  allowedAutorotateToLandscapeRight: 1\n  allowedAutorotateToLandscapeLeft: 1\n  useOSAutorotation: 1\n");
            text.Append("  use32BitDisplayBuffer: 1\n  preserveFramebufferAlpha: 0\n  disableDepthAndStencilBuffers: 0\n");
            text.Append("  androidStartInFullscreen: 1\n  androidRenderOutsideSafeArea: 1\n  androidUseSwappy: 1\n  androidBlitType: 0\n  androidResizeableActivity: 0\n  androidFullscreenMode: 1\n");
            text.Append("  androidAutoRotationBehavior: 1\n  androidPredictiveBackSupport: 0\n  androidApplicationEntry: 1\n");
            text.Append("  defaultIsNativeResolution: 1\n  macRetinaSupport: 1\n  runInBackground: 0\n  muteOtherAudioSources: 0\n  submitAnalytics: 0\n  usePlayerLog: 1\n");
            text.Append("  forceSingleInstance: 1\n  useFlipModelSwapchain: 1\n  resizableWindow: 1\n  gpuSkinning: 0\n  visibleInBackground: 0\n  allowFullscreenSwitch: 1\n  fullscreenMode: 1\n");
            text.Append("  vulkanNumSwapchainBuffers: 3\n  vulkanEnableSetSRGBWrite: 0\n  vulkanEnablePreTransform: 0\n  vulkanEnableLateAcquireNextImage: 0\n  vulkanEnableCommandBufferRecycling: 1\n");
            text.Append("  bundleVersion: 0.1\n  preloadedAssets: []\n  androidSupportedAspectRatio: 1\n  androidMaxAspectRatio: 2.4\n  androidMinAspectRatio: 1\n");
            text.Append("  applicationIdentifier:\n    Android: com.overcrest.racing\n    Standalone: com.overcrest.racing\n    iPhone: com.overcrest.racing\n");
            text.Append("  buildNumber:\n    Standalone: 1\n    iPhone: 1\n  overrideDefaultApplicationIdentifier: 1\n");
            text.Append("  AndroidBundleVersionCode: 1\n  AndroidMinSdkVersion: 26\n  AndroidTargetSdkVersion: 0\n  AndroidPreferredInstallLocation: 0\n");
            text.Append("  stripEngineCode: 1\n  ForceInternetPermission: 0\n  ForceSDCardPermission: 0\n  keepLoadedShadersAlive: 0\n  StripUnusedMeshComponents: 0\n  strictShaderVariantMatching: 0\n");
            text.Append("  VertexChannelCompressionMask: 0\n  iPhoneSdkVersion: 988\n  iOSTargetOSVersionString: 13.0\n  uIRequiresFullScreen: 1\n  uIStatusBarHidden: 1\n  uIStatusBarStyle: 0\n");
            text.Append("  metalEditorSupport: 1\n  metalAPIValidation: 1\n  appleEnableAutomaticSigning: 1\n  appleEnableProMotion: 1\n  shaderPrecisionModel: 0\n");
            text.Append("  templateDefaultScene: ").Append(SceneFile.Path).Append('\n');
            text.Append("  AndroidTargetArchitectures: 2\n  AndroidSplashScreenScale: 0\n  androidSplashScreen: {fileID: 0}\n  AndroidKeystoreName: \n  AndroidKeyaliasName: \n");
            text.Append("  AndroidBuildApkPerCpuArchitecture: 0\n  AndroidTVCompatibility: 0\n  AndroidIsGame: 1\n  androidEnableBanner: 0\n  androidUseCustomKeystore: 0\n");
            text.Append("  androidGamepadSupportLevel: 0\n  AndroidMinifyRelease: 0\n  AndroidMinifyDebug: 0\n  AndroidValidateAppBundleSize: 1\n  AndroidAppBundleSizeToValidate: 200\n");
            AppendIcons(text);
            text.Append("  m_BuildTargetBatching:\n");
            foreach (string target in new[] { "Standalone", "Android", "iPhone" }) text.Append("  - m_BuildTarget: ").Append(target).Append("\n    m_StaticBatching: 0\n    m_DynamicBatching: 0\n");
            text.Append("  m_BuildTargetGraphicsAPIs:\n  - m_BuildTarget: AndroidPlayer\n    m_APIs: 150000000b000000\n    m_Automatic: 0\n");
            text.Append("  openGLRequireES31: 1\n  openGLRequireES31AEP: 0\n  openGLRequireES32: 0\n");
            text.Append("  mobileMTRendering:\n    Android: 1\n    iPhone: 1\n");
            text.Append("  m_BuildTargetDefaultTextureCompressionFormat:\n  - serializedVersion: 3\n    m_BuildTarget: Android\n    m_Formats: 03000000\n");
            text.Append("  scriptingDefineSymbols: {}\n  scriptingBackend:\n    Android: 1\n  il2cppCompilerConfiguration: {}\n  managedStrippingLevel: {}\n  suppressCommonWarnings: 1\n  allowUnsafeCode: 0\n  useDeterministicCompilation: 1\n");
            text.Append("  gcIncremental: 1\n  apiCompatibilityLevel: 6\n  activeInputHandler: 0\n  insecureHttpOption: 0\n");
            return text.ToString();
        }

        /// <summary>One picture for everything, and for Android its two layers, which the phone cuts into its own shape.</summary>
        private static void AppendIcons(StringBuilder text)
        {
            const int Adaptive = 2, Round = 1, Square = 0;

            text.Append("  m_BuildTargetIcons:\n  - m_BuildTarget: \n    m_Icons:\n    - serializedVersion: 2\n      m_Icon: ").Append(UnityFiles.Reference(Icons + "Icon.png")).Append("\n      m_Width: 128\n      m_Height: 128\n      m_Kind: 0\n");
            text.Append("  m_BuildTargetPlatformIcons:\n  - m_BuildTarget: Android\n    m_Icons:\n");
            foreach (int size in new[] { 432, 324, 216, 162, 108, 81 }) AppendIcon(text, size, Adaptive, "IconBack.png", "IconFront.png");
            foreach (int size in new[] { 192, 144, 96, 72, 48, 36 }) AppendIcon(text, size, Round, "IconRound.png");
            foreach (int size in new[] { 192, 144, 96, 72, 48, 36 }) AppendIcon(text, size, Square, "Icon.png");
        }

        private static void AppendIcon(StringBuilder text, int size, int kind, params string[] layers)
        {
            text.Append("    - m_Textures:\n");
            foreach (string layer in layers) text.Append("      - ").Append(UnityFiles.Reference(Icons + layer)).Append('\n');
            text.Append("      m_Width: ").Append(size).Append("\n      m_Height: ").Append(size).Append("\n      m_Kind: ").Append(kind).Append("\n      m_SubKind: \n");
        }

        private static string Graphics()
        {
            var text = new StringBuilder(Head(30, "GraphicsSettings"));
            text.Append("  serializedVersion: 16\n");
            var builtIn = new (string Name, int Shader)[] { ("m_Deferred", 69), ("m_DeferredReflections", 74), ("m_ScreenSpaceShadows", 64), ("m_DepthNormals", 62), ("m_MotionVectors", 75), ("m_LightHalo", 105), ("m_LensFlare", 102) };
            foreach ((string name, int shader) in builtIn) text.Append("  ").Append(name).Append(":\n    m_Mode: 1\n    m_Shader: ").Append(BuiltIn(shader)).Append('\n');
            text.Append("  m_VideoShadersIncludeMode: 2\n  m_AlwaysIncludedShaders:\n");
            foreach (int shader in new[] { 7, 15104, 15105, 15106, 10753, 10770, 10783 }) text.Append("  - ").Append(BuiltIn(shader)).Append('\n');
            text.Append("  m_PreloadedShaders: []\n  m_PreloadShadersBatchTimeLimit: -1\n  m_SpritesDefaultMaterial: ").Append(BuiltIn(10754)).Append('\n');
            text.Append("  m_CustomRenderPipeline: ").Append(UnityFiles.Reference(PipelineLevel.Folder + "/High.asset")).Append('\n');
            text.Append("  m_TransparencySortMode: 0\n  m_TransparencySortAxis: {x: 0, y: 0, z: 1}\n  m_DefaultRenderingPath: 1\n  m_DefaultMobileRenderingPath: 1\n  m_TierSettings: []\n");
            text.Append("  m_LightmapStripping: 0\n  m_FogStripping: 0\n  m_InstancingStripping: 0\n  m_BrgStripping: 0\n  m_LogWhenShaderIsCompiled: 0\n");
            text.Append("  m_LightsUseLinearIntensity: 1\n  m_LightsUseColorTemperature: 1\n");
            return text.ToString();
        }

        private static string BuiltIn(int id)
        {
            return "{fileID: " + id + ", guid: 0000000000000000f000000000000000, type: 0}";
        }

        private static string Quality()
        {
            var text = new StringBuilder(Head(47, "QualitySettings"));
            text.Append("  serializedVersion: 5\n  m_CurrentQuality: 3\n  m_QualitySettings:\n");
            foreach (PipelineLevel level in PipelineLevel.All)
            {
                text.Append("  - serializedVersion: 4\n    name: ").Append(level.Name).Append("\n    pixelLightCount: 0\n    shadows: 2\n    shadowResolution: 2\n    shadowProjection: 1\n    shadowCascades: ").Append(level.CascadeCount).Append('\n');
                text.Append("    shadowDistance: ").Append(level.ShadowDistance.ToString(CultureInfo.InvariantCulture)).Append("\n    shadowNearPlaneOffset: 3\n    shadowCascade2Split: 0.33333334\n    shadowCascade4Split: {x: 0.06666667, y: 0.2, z: 0.46666667}\n");
                text.Append("    shadowmaskMode: 0\n    skinWeights: 2\n    globalTextureMipmapLimit: 0\n    textureMipmapLimitSettings: []\n    anisotropicTextures: 1\n    antiAliasing: 0\n    softParticles: 0\n    softVegetation: 0\n");
                text.Append("    realtimeReflectionProbes: 0\n    billboardsFaceCameraPosition: 0\n    useLegacyDetailDistribution: 0\n    adaptiveVsync: 0\n    vSyncCount: 0\n    realtimeGICPUUsage: 25\n    lodBias: 1\n    maximumLODLevel: 0\n");
                text.Append("    enableLODCrossFade: 0\n    streamingMipmapsActive: 0\n    streamingMipmapsAddAllCameras: 1\n    streamingMipmapsMemoryBudget: 512\n    streamingMipmapsRenderersPerFrame: 512\n    streamingMipmapsMaxLevelReduction: 2\n");
                text.Append("    streamingMipmapsMaxFileIORequests: 1024\n    particleRaycastBudget: 64\n    asyncUploadTimeSlice: 2\n    asyncUploadBufferSize: 16\n    asyncUploadPersistentBuffer: 1\n    resolutionScalingFixedDPIFactor: 1\n");
                text.Append("    customRenderPipeline: ").Append(UnityFiles.Reference(level.AssetPath)).Append("\n    terrainQualityOverrides: 0\n    excludedTargetPlatforms: []\n");
            }
            text.Append("  m_TextureMipmapLimitGroupNames: []\n  m_PerPlatformDefaultQuality:\n    Android: 1\n    Standalone: 3\n    iPhone: 2\n");
            return text.ToString();
        }

        private static string Scenes()
        {
            return Head(1045, "EditorBuildSettings") + "  serializedVersion: 2\n  m_Scenes:\n  - enabled: 1\n    path: " + SceneFile.Path + "\n    guid: " + UnityFiles.Guid(SceneFile.Path) + "\n  m_configObjects: {}\n";
        }

        private static string Editor()
        {
            return Head(159, "EditorSettings")
                + "  serializedVersion: 12\n  m_SerializationMode: 2\n  m_LineEndingsForNewScripts: 0\n  m_DefaultBehaviorMode: 0\n  m_PrefabRegularEnvironment: {fileID: 0}\n  m_PrefabUIEnvironment: {fileID: 0}\n"
                + "  m_SpritePackerMode: 0\n  m_EtcTextureCompressorBehavior: 1\n  m_EtcTextureFastCompressor: 1\n  m_EtcTextureNormalCompressor: 2\n  m_EtcTextureBestCompressor: 4\n"
                + "  m_ProjectGenerationIncludedExtensions: txt;xml;fnt;cd;asmdef;asmref;rsp\n  m_ProjectGenerationRootNamespace: \n  m_AsyncShaderCompilation: 1\n"
                + "  m_EnterPlayModeOptionsEnabled: 0\n  m_EnterPlayModeOptions: 0\n  m_AssetPipelineMode: 1\n  m_CacheServerMode: 0\n";
        }

        private static string Layers()
        {
            var text = new StringBuilder("%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!78 &1\nTagManager:\n  serializedVersion: 3\n  tags: []\n  layers:\n");
            string[] names = { "Default", "TransparentFX", "Ignore Raycast", "", "Water", "UI", "", "", "Detail" };
            for (int i = 0; i < 32; i++) text.Append("  - ").Append(i < names.Length ? names[i] : "").Append('\n');
            text.Append("  m_SortingLayers:\n  - name: Default\n    uniqueID: 0\n    locked: 0\n  m_RenderingLayers:\n  - Default\n");
            return text.ToString();
        }

        /// <summary>Unity's usual axes, which its own user interface expects, and four for a gamepad.</summary>
        private static string Input()
        {
            const int Button = 0, Stick = 2;

            var text = new StringBuilder(Head(13, "InputManager"));
            text.Append("  serializedVersion: 2\n  m_Axes:\n");
            Axis(text, "Horizontal", "left", "right", "a", "d", Button, 0, 3, 0.001, 3, true);
            Axis(text, "Vertical", "down", "up", "s", "w", Button, 0, 3, 0.001, 3, true);
            Axis(text, "Submit", "", "return", "", "joystick button 0", Button, 0, 1000, 0.001, 1000);
            Axis(text, "Submit", "", "enter", "", "space", Button, 0, 1000, 0.001, 1000);
            Axis(text, "Cancel", "", "escape", "", "joystick button 1", Button, 0, 1000, 0.001, 1000);

            Axis(text, "Pad Stick", "", "", "", "", Stick, 0, 0, 0.08, 1);
            // The same control has different numbers on Windows, on Linux and on Android; the strongest one wins.
            Axis(text, "Pad Cross", "", "", "", "", Stick, 5, 0, 0.2, 1);
            Axis(text, "Pad Cross", "", "", "", "", Stick, 4, 0, 0.2, 1);
            Axis(text, "Pad Gas", "", "", "", "", Stick, 9, 0, 0.05, 1);
            Axis(text, "Pad Gas", "", "", "", "", Stick, 11, 0, 0.05, 1);
            Axis(text, "Pad Brake", "", "", "", "", Stick, 8, 0, 0.05, 1);
            Axis(text, "Pad Brake", "", "", "", "", Stick, 12, 0, 0.05, 1);
            text.Append("  m_UsePhysicalKeys: 0\n");
            return text.ToString();
        }

        private static void Axis(StringBuilder text, string name, string negative, string positive, string otherNegative, string otherPositive, int type, int axis, double gravity, double dead, double sensitivity, bool snap = false)
        {
            text.Append("  - serializedVersion: 3\n    m_Name: ").Append(name).Append("\n    descriptiveName: \n    descriptiveNegativeName: \n    negativeButton: ").Append(negative).Append("\n    positiveButton: ").Append(positive);
            text.Append("\n    altNegativeButton: ").Append(otherNegative).Append("\n    altPositiveButton: ").Append(otherPositive).Append("\n    gravity: ").Append(gravity.ToString(CultureInfo.InvariantCulture));
            text.Append("\n    dead: ").Append(dead.ToString(CultureInfo.InvariantCulture)).Append("\n    sensitivity: ").Append(sensitivity.ToString(CultureInfo.InvariantCulture)).Append("\n    snap: ").Append(snap ? 1 : 0);
            text.Append("\n    invert: 0\n    type: ").Append(type).Append("\n    axis: ").Append(axis).Append("\n    joyNum: 0\n");
        }

        private static string Sound()
        {
            return Head(11, "AudioManager") + "  serializedVersion: 2\n  m_Volume: 1\n  Rolloff Scale: 1\n  Doppler Factor: 0\n  Default Speaker Mode: 2\n  m_SampleRate: 0\n  m_DSPBufferSize: 512\n"
                + "  m_VirtualVoiceCount: 64\n  m_RealVoiceCount: 32\n  m_SpatializerPlugin: \n  m_AmbisonicDecoderPlugin: \n  m_DisableAudio: 0\n  m_VirtualizeEffects: 1\n  m_RequestedDSPBufferSize: 512\n";
        }

        /// <summary>Tells the render pipeline that no materials have to be converted from an older version.</summary>
        private static string RenderPipelineState()
        {
            return "%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!114 &1\nMonoBehaviour:\n  m_ObjectHideFlags: 61\n  m_CorrespondingSourceObject: {fileID: 0}\n  m_PrefabInstance: {fileID: 0}\n  m_PrefabAsset: {fileID: 0}\n"
                + "  m_GameObject: {fileID: 0}\n  m_Enabled: 1\n  m_EditorHideFlags: 0\n  m_Script: {fileID: 11500000, guid: 247994e1f5a72c2419c26a37e9334c01, type: 3}\n  m_Name: \n  m_EditorClassIdentifier: \n  m_LastMaterialVersion: 9\n";
        }
    }
}
