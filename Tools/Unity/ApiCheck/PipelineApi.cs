// Declarations of the few render pipeline types that the runtime uses, written down from the public API of URP 17. They
// contain no behaviour: this project only answers the question whether the Unity layer compiles.
using System.Collections.Generic;

namespace UnityEngine.Rendering
{
    public abstract class VolumeParameter
    {
        public bool overrideState;
    }

    public class VolumeParameter<T> : VolumeParameter
    {
        public virtual T value { get; set; }
    }

    public class BoolParameter : VolumeParameter<bool> { }
    public class FloatParameter : VolumeParameter<float> { }
    public class MinFloatParameter : FloatParameter { }
    public class ClampedFloatParameter : FloatParameter { }
    public class ColorParameter : VolumeParameter<Color> { }

    public class VolumeComponent : ScriptableObject
    {
        public bool active = true;
    }

    public sealed class VolumeProfile : ScriptableObject
    {
        public List<VolumeComponent> components = new List<VolumeComponent>();
        public T Add<T>(bool overrides = false) where T : VolumeComponent { return null; }
        public bool TryGet<T>(out T component) where T : VolumeComponent { component = null; return false; }
    }

    public class Volume : MonoBehaviour
    {
        public float priority;
        public float blendDistance;
        public float weight = 1;
        public VolumeProfile sharedProfile;
        public bool isGlobal { get; set; }
        public VolumeProfile profile { get; set; }
    }
}

namespace UnityEngine.Rendering.Universal
{
    public enum TonemappingMode { None, Neutral, ACES }
    public enum CameraOverrideOption { Off, On, UsePipelineSettings }
    public enum AntialiasingMode { None, FastApproximateAntialiasing, SubpixelMorphologicalAntiAliasing, TemporalAntiAliasing }

    public sealed class TonemappingModeParameter : VolumeParameter<TonemappingMode> { }

    public sealed class Bloom : VolumeComponent
    {
        public MinFloatParameter threshold, intensity, clamp;
        public ClampedFloatParameter scatter;
        public ColorParameter tint;
        public BoolParameter highQualityFiltering;
    }

    public sealed class ColorAdjustments : VolumeComponent
    {
        public FloatParameter postExposure;
        public ClampedFloatParameter contrast, hueShift, saturation;
        public ColorParameter colorFilter;
    }

    public sealed class Vignette : VolumeComponent
    {
        public ColorParameter color;
        public ClampedFloatParameter intensity, smoothness;
        public BoolParameter rounded;
    }

    public sealed class Tonemapping : VolumeComponent
    {
        public TonemappingModeParameter mode;
    }

    public abstract class ScriptableRendererData : ScriptableObject { }

    public class UniversalRenderPipelineAsset : RenderPipelineAsset
    {
        public float renderScale { get; set; }
        public float shadowDistance { get; set; }
        public int msaaSampleCount { get; set; }
        public override RenderPipeline CreatePipeline() { return null; }
        public static UniversalRenderPipelineAsset Create(ScriptableRendererData rendererData = null) { return null; }
    }

    public class UniversalRendererData : ScriptableRendererData { }

    public class UniversalAdditionalCameraData : MonoBehaviour
    {
        public bool renderPostProcessing { get; set; }
        public bool renderShadows { get; set; }
        public bool dithering { get; set; }
        public AntialiasingMode antialiasing { get; set; }
        public CameraOverrideOption requiresDepthOption { get; set; }
        public CameraOverrideOption requiresColorOption { get; set; }
        public LayerMask volumeLayerMask { get; set; }
    }

    public static class CameraExtensions
    {
        public static UniversalAdditionalCameraData GetUniversalAdditionalCameraData(this Camera camera) { return null; }
    }
}
