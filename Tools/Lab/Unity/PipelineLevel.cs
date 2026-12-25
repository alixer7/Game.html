using System.Globalization;

namespace Overcrest.Lab.UnityProject
{
    /// <summary>
    /// The four quality levels. Each has a render pipeline asset of its own; the resolution is chosen by the game itself (see
    /// Picture.cs), so the assets only decide what a frame consists of.
    /// </summary>
    internal sealed class PipelineLevel
    {
        public const string Folder = "Assets/Overcrest/Settings";

        // Identifiers of files inside the packages of the render pipeline.
        private const string PipelineScript = "bf2edee5c58d82540a51f03df9d42094", RendererScript = "de640fe3d0db1804a85f9fc8f5cadab6";
        private const string PostProcessData = "41439944d30ece34e96484bdb6645b55";

        public static readonly PipelineLevel[] All =
        {
            new PipelineLevel("Fast", samples: 2, shadowMap: 1024, softness: 1, 14, 50),
            new PipelineLevel("Balanced", samples: 2, shadowMap: 2048, softness: 1, 20, 90),
            new PipelineLevel("High", samples: 4, shadowMap: 2048, softness: 2, 14, 45, 130),
            new PipelineLevel("Ultra", samples: 4, shadowMap: 4096, softness: 3, 15, 55, 180)
        };

        private readonly int _samples, _shadowMap, _softness;
        private readonly double[] _cascades;

        /// <param name="samples">Samples per pixel. Leaves and fences need at least two, as their edges are made of them.</param>
        /// <param name="softness">1 low, 2 medium, 3 high.</param>
        /// <param name="cascades">Where each part of the shadow ends, in metres.</param>
        private PipelineLevel(string name, int samples, int shadowMap, int softness, params double[] cascades)
        {
            Name = name;
            _samples = samples;
            _shadowMap = shadowMap;
            _softness = softness;
            _cascades = cascades;
        }

        public string Name { get; }

        public string AssetPath
        {
            get { return Folder + "/" + Name + ".asset"; }
        }

        public double ShadowDistance
        {
            get { return _cascades[^1]; }
        }

        public int CascadeCount
        {
            get { return _cascades.Length; }
        }

        public string Pipeline()
        {
            string half = Number(_cascades[0] / ShadowDistance), middle = Number(_cascades.Length > 2 ? _cascades[1] / ShadowDistance : 0.4);
            return Head(PipelineScript, Name)
                + "  k_AssetVersion: 12\n  k_AssetPreviousVersion: 12\n  m_RendererType: 1\n  m_RendererData: {fileID: 0}\n"
                + "  m_RendererDataList:\n  - " + UnityFiles.Reference(Folder + "/Renderer.asset") + "\n  m_DefaultRendererIndex: 0\n"
                + "  m_RequireDepthTexture: 0\n  m_RequireOpaqueTexture: 0\n  m_OpaqueDownsampling: 1\n  m_SupportsTerrainHoles: 0\n"
                + "  m_SupportsHDR: 1\n  m_HDRColorBufferPrecision: 0\n  m_MSAA: " + _samples + "\n  m_RenderScale: 1\n  m_UpscalingFilter: 1\n"
                + "  m_FsrOverrideSharpness: 0\n  m_FsrSharpness: 0.92\n  m_EnableLODCrossFade: 0\n  m_LODCrossFadeDitheringType: 1\n  m_ShEvalMode: 0\n"
                + "  m_LightProbeSystem: 0\n  m_ProbeVolumeMemoryBudget: 1024\n  m_ProbeVolumeBlendingMemoryBudget: 256\n  m_ProbeVolumeSHBands: 1\n"
                + "  m_MainLightRenderingMode: 1\n  m_MainLightShadowsSupported: 1\n  m_MainLightShadowmapResolution: " + _shadowMap + "\n"
                + "  m_AdditionalLightsRenderingMode: 0\n  m_AdditionalLightsPerObjectLimit: 4\n  m_AdditionalLightShadowsSupported: 0\n  m_AdditionalLightsShadowmapResolution: 512\n"
                + "  m_AdditionalLightsShadowResolutionTierLow: 128\n  m_AdditionalLightsShadowResolutionTierMedium: 256\n  m_AdditionalLightsShadowResolutionTierHigh: 512\n"
                + "  m_ReflectionProbeBlending: 0\n  m_ReflectionProbeBoxProjection: 0\n"
                + "  m_ShadowDistance: " + Number(ShadowDistance) + "\n  m_ShadowCascadeCount: " + CascadeCount + "\n  m_Cascade2Split: " + half + "\n"
                + "  m_Cascade3Split: {x: " + half + ", y: " + middle + "}\n  m_Cascade4Split: {x: 0.067, y: 0.2, z: 0.467}\n  m_CascadeBorder: 0.12\n"
                + "  m_ShadowDepthBias: 1\n  m_ShadowNormalBias: 1\n  m_AnyShadowsSupported: 1\n  m_SoftShadowsSupported: 1\n  m_ConservativeEnclosingSphere: 1\n"
                + "  m_NumIterationsEnclosingSphere: 64\n  m_SoftShadowQuality: " + _softness + "\n"
                + "  m_AdditionalLightsCookieResolution: 2048\n  m_AdditionalLightsCookieFormat: 3\n  m_UseSRPBatcher: 1\n  m_SupportsDynamicBatching: 0\n"
                + "  m_MixedLightingSupported: 0\n  m_SupportsLightCookies: 0\n  m_SupportsLightLayers: 0\n  m_DebugLevel: 0\n  m_StoreActionsOptimization: 0\n"
                + "  m_UseAdaptivePerformance: 0\n  m_ColorGradingMode: 1\n  m_ColorGradingLutSize: 32\n  m_AllowPostProcessAlphaOutput: 0\n  m_UseFastSRGBLinearConversion: 0\n"
                + "  m_SupportDataDrivenLensFlare: 0\n  m_SupportScreenSpaceLensFlare: 0\n  m_GPUResidentDrawerMode: 0\n  m_SmallMeshScreenPercentage: 0\n"
                + "  m_GPUResidentDrawerEnableOcclusionCullingInCameras: 0\n  m_ShadowType: 1\n  m_LocalShadowsSupported: 0\n  m_LocalShadowsAtlasResolution: 256\n"
                + "  m_MaxPixelLights: 0\n  m_ShadowAtlasResolution: 256\n  m_VolumeFrameworkUpdateMode: 0\n  m_VolumeProfile: {fileID: 0}\n  m_ShaderVariantLogLevel: 0\n  m_ShadowCascades: 0\n";
        }

        /// <summary>How a frame is drawn: forward, without copies of depth or colour. The same for all levels.</summary>
        public static string Renderer()
        {
            return Head(RendererScript, "Renderer")
                + "  m_RendererFeatures: []\n  m_RendererFeatureMap: \n  m_UseNativeRenderPass: 0\n"
                + "  postProcessData: {fileID: 11400000, guid: " + PostProcessData + ", type: 2}\n  m_AssetVersion: 2\n"
                + "  m_OpaqueLayerMask:\n    serializedVersion: 2\n    m_Bits: 4294967295\n  m_TransparentLayerMask:\n    serializedVersion: 2\n    m_Bits: 4294967295\n"
                + "  m_DefaultStencilState:\n    overrideStencilState: 0\n    stencilReference: 0\n    stencilCompareFunction: 8\n    passOperation: 2\n    failOperation: 0\n    zFailOperation: 0\n"
                + "  m_ShadowTransparentReceive: 1\n  m_RenderingMode: 0\n  m_DepthPrimingMode: 0\n  m_CopyDepthMode: 1\n  m_AccurateGbufferNormals: 0\n  m_IntermediateTextureMode: 0\n";
        }

        private static string Head(string script, string name)
        {
            return "%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!114 &11400000\nMonoBehaviour:\n  m_ObjectHideFlags: 0\n  m_CorrespondingSourceObject: {fileID: 0}\n"
                + "  m_PrefabInstance: {fileID: 0}\n  m_PrefabAsset: {fileID: 0}\n  m_GameObject: {fileID: 0}\n  m_Enabled: 1\n  m_EditorHideFlags: 0\n"
                + "  m_Script: {fileID: 11500000, guid: " + script + ", type: 3}\n  m_Name: " + name + "\n  m_EditorClassIdentifier: \n";
        }

        private static string Number(double value)
        {
            return value.ToString("0.#####", CultureInfo.InvariantCulture);
        }
    }
}
