// Compile-check-only stand-ins for the few URP types the editor tools touch outside #if UNITY_2022_1_OR_NEWER.
// NOT part of the game: Unity compiles against the real com.unity.render-pipelines.universal package.
namespace UnityEngine.Rendering.Universal
{
    public class ScriptableRendererData : ScriptableObject { }
    public class UniversalRendererData : ScriptableRendererData { }
    public class UniversalRenderPipelineAsset : RenderPipelineAsset
    {
        public static UniversalRenderPipelineAsset Create(ScriptableRendererData rendererData = null) => null;
        public bool supportsHDR { get; set; }
        public int msaaSampleCount { get; set; }
        public float renderScale { get; set; }
        public float shadowDistance { get; set; }
        public int shadowCascadeCount { get; set; }
        public bool supportsCameraDepthTexture { get; set; }
        public bool supportsCameraOpaqueTexture { get; set; }
        public bool supportsSoftShadows { get; set; }
        public int maxAdditionalLightsCount { get; set; }
        public bool useSRPBatcher { get; set; }
        public bool supportsDynamicBatching { get; set; }
        public int mainLightShadowmapResolution { get; set; }
        public int additionalLightsShadowmapResolution { get; set; }
        public float cascade2Split { get; set; }
        public override RenderPipeline CreatePipeline() => null;
    }
}
