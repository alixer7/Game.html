using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine.Rendering;

namespace UnityEngine
{
    public enum LightType { Spot, Directional, Point }
    public enum LightShadows { None, Hard, Soft }
    public enum CameraClearFlags { Skybox = 1, SolidColor = 2, Depth = 3, Nothing = 4 }
    public enum MotionVectorGenerationMode { Camera, Object, ForceNoMotion }
    public enum FilterMode { Point, Bilinear, Trilinear }
    public enum TextureWrapMode { Repeat, Clamp }
    public enum TextureFormat { RGBA32 = 4, RGBAHalf = 17 }
    public enum CubemapFace { PositiveX, NegativeX, PositiveY, NegativeY, PositiveZ, NegativeZ }
    public enum MeshTopology { Triangles }
    public enum RenderMode { ScreenSpaceOverlay, ScreenSpaceCamera, WorldSpace }
    [Flags] public enum AdditionalCanvasShaderChannels { None = 0, TexCoord1 = 1, TexCoord2 = 2, TexCoord3 = 4, Normal = 8, Tangent = 16 }

    public sealed class Shader : Object
    {
        public static readonly Dictionary<string, Vector4> GlobalVectors = new Dictionary<string, Vector4>();
        public static readonly Dictionary<string, Texture> GlobalTextures = new Dictionary<string, Texture>();
        internal static readonly List<string> Names = new List<string>();
        internal static readonly Dictionary<string, Shader> Known = new Dictionary<string, Shader>();

        public static int PropertyToID(string name) { int i = Names.IndexOf(name); if (i >= 0) return i; Names.Add(name); return Names.Count - 1; }
        public static void SetGlobalVector(int id, Vector4 v) => GlobalVectors[Names[id]] = v;
        public static void SetGlobalTexture(int id, Texture t) => GlobalTextures[Names[id]] = t;
        public static Shader Find(string name) => Known.TryGetValue(name, out Shader s) ? s : null;
    }

    public sealed class Material : Object
    {
        public readonly Dictionary<string, Vector4> Vectors = new Dictionary<string, Vector4>();
        public readonly Dictionary<string, float> Floats = new Dictionary<string, float>();
        public readonly Dictionary<string, Texture> Textures = new Dictionary<string, Texture>();
        public readonly List<string> Keywords = new List<string>();

        public Material(Shader shader) { if (shader == null) throw new ArgumentNullException(nameof(shader)); this.shader = shader; name = shader.name; }
        public Shader shader { get; }
        public int renderQueue { get; set; } = -1;
        public void EnableKeyword(string k) { Alive(); if (!Keywords.Contains(k)) Keywords.Add(k); }
        public void SetVector(string n, Vector4 v) { Alive(); Vectors[n] = v; }
        public void SetVector(int id, Vector4 v) => SetVector(Shader.Names[id], v);
        public void SetFloat(string n, float v) { Alive(); Floats[n] = v; }
        public void SetTexture(string n, Texture t) { Alive(); Textures[n] = t; }
    }

    public class Texture : Object
    {
        public int width { get; protected set; }
        public int mipmapCount { get; protected set; } = 1;
        public FilterMode filterMode { get; set; }
        public TextureWrapMode wrapMode { get; set; }
    }

    public sealed class Texture2D : Texture
    {
        private static Texture2D _white;
        /// <summary>Where the picture lies in the project.</summary>
        public string Path;
        /// <summary>The pixels of a picture that the game made itself.</summary>
        public byte[] Data;
        private readonly int _size;
        public Texture2D() { }
        public Texture2D(int width, int height, TextureFormat format, bool mipChain, bool linear) { if (format != TextureFormat.RGBA32) throw new NotSupportedException(format.ToString()); this.width = width; _size = width * height * 4; }
        public void SetPixelData<T>(T[] data, int mipLevel, int sourceDataStartIndex = 0) where T : struct { Alive(); byte[] b = MemoryMarshal.AsBytes(data.AsSpan(sourceDataStartIndex)).ToArray(); if (mipLevel != 0 || b.Length != _size) throw new ArgumentException("wrong amount of pixel data"); Data = b; }
        public void Apply(bool updateMipmaps, bool makeNoLongerReadable) { if (Data == null) throw new InvalidOperationException("never written"); }
        public static Texture2D whiteTexture => _white != null ? _white : _white = new Texture2D { name = "white" };
    }

    public sealed class Cubemap : Texture
    {
        public readonly byte[][] Faces;
        public Cubemap(int width, TextureFormat format, int mipCount) { this.width = width; mipmapCount = mipCount; Faces = new byte[mipCount * 6][]; }

        public void SetPixelData<T>(T[] data, int mipLevel, CubemapFace face, int sourceDataStartIndex = 0) where T : struct
        {
            int size = (width >> mipLevel) * (width >> mipLevel) * 8, unit = Marshal.SizeOf<T>();
            if (sourceDataStartIndex * unit + size > data.Length * unit) throw new ArgumentException("not enough pixel data");
            Faces[mipLevel * 6 + (int)face] = MemoryMarshal.AsBytes(data.AsSpan(sourceDataStartIndex)).Slice(0, size).ToArray();
        }

        public void Apply(bool updateMipmaps, bool makeNoLongerReadable) { foreach (byte[] f in Faces) if (f == null) throw new InvalidOperationException("a face was never written"); }
    }

    public sealed class Mesh : Object
    {
        public VertexAttributeDescriptor[] Layout;
        public byte[] Vertices;
        public byte[] Indices;
        public IndexFormat IndexFormat;
        public SubMeshDescriptor SubMesh;
        public int Stride, Version;
        public bool Uploaded;
        /// <summary>Written through the simple interface instead of raw buffers.</summary>
        public Vector3[] Points;
        public readonly Vector4[][] Channels = new Vector4[3][];
        public Color32[] Colours;
        public int[] Triangles;

        public Bounds bounds { get; set; }
        public int subMeshCount { get; set; } = 1;
        public int vertexCount => Vertices != null ? Vertices.Length / Stride : Points != null ? Points.Length : 0;

        private void Writable() { Alive(); if (Uploaded) throw new InvalidOperationException("mesh '" + name + "' is no longer readable"); Version++; }
        public void MarkDynamic() { }

        public void SetVertexBufferParams(int count, params VertexAttributeDescriptor[] attributes)
        {
            Writable();
            int last = -1;
            Stride = 0;
            foreach (VertexAttributeDescriptor a in attributes)
            {
                if ((int)a.attribute <= last) throw new ArgumentException("vertex attributes must be in the engine's order");
                last = (int)a.attribute;
                int size = a.dimension * SizeOf(a.format);
                if (size % 4 != 0) throw new ArgumentException("vertex attribute sizes must be multiples of four bytes");
                Stride += size;
            }
            Layout = attributes;
            Vertices = new byte[count * Stride];
        }

        public static int SizeOf(VertexAttributeFormat f) => f == VertexAttributeFormat.Float32 ? 4 : f == VertexAttributeFormat.Float16 || f == VertexAttributeFormat.SNorm16 || f == VertexAttributeFormat.UNorm16 ? 2 : 1;

        public void SetVertexBufferData<T>(T[] data, int dataStart, int meshBufferStart, int count, int stream = 0, MeshUpdateFlags flags = MeshUpdateFlags.Default) where T : struct
        {
            Writable();
            int unit = Marshal.SizeOf<T>();
            if (unit != Stride) throw new ArgumentException($"a vertex of '{name}' has {Stride} bytes, but {typeof(T).Name} has {unit}");
            MemoryMarshal.AsBytes(data.AsSpan(dataStart, count)).CopyTo(Vertices.AsSpan(meshBufferStart * unit));
        }

        public void SetIndexBufferParams(int count, IndexFormat format) { Writable(); IndexFormat = format; Indices = new byte[count * (format == IndexFormat.UInt16 ? 2 : 4)]; }

        public void SetIndexBufferData<T>(T[] data, int dataStart, int meshBufferStart, int count, MeshUpdateFlags flags = MeshUpdateFlags.Default) where T : struct
        {
            Writable();
            int unit = Marshal.SizeOf<T>();
            if (unit != (IndexFormat == IndexFormat.UInt16 ? 2 : 4)) throw new ArgumentException("index size does not match");
            MemoryMarshal.AsBytes(data.AsSpan(dataStart, count)).CopyTo(Indices.AsSpan(meshBufferStart * unit));
        }

        public void SetSubMesh(int index, SubMeshDescriptor d, MeshUpdateFlags flags = MeshUpdateFlags.Default)
        {
            Writable();
            if (index != 0 || (d.indexStart + d.indexCount) * (IndexFormat == IndexFormat.UInt16 ? 2 : 4) > Indices.Length) throw new ArgumentException("sub mesh does not fit");
            SubMesh = d;
        }

        public void UploadMeshData(bool markNoLongerReadable) { Writable(); Uploaded = markNoLongerReadable; }

        public void Clear() { Writable(); Points = null; Colours = null; Triangles = null; Array.Clear(Channels, 0, Channels.Length); }
        public void SetVertices(Vector3[] v) => SetVertices(v, 0, v.Length);
        public void SetVertices(Vector3[] v, int start, int length) { Writable(); Points = v.AsSpan(start, length).ToArray(); }
        public void SetUVs(int channel, Vector4[] v, int start, int length) { Writable(); if (length != Points.Length) throw new ArgumentException("uv count"); Channels[channel] = v.AsSpan(start, length).ToArray(); }
        public void SetColors(Color32[] c, int start, int length) { Writable(); if (length != Points.Length) throw new ArgumentException("colour count"); Colours = c.AsSpan(start, length).ToArray(); }
        public void SetTriangles(int[] t, int submesh, bool calculateBounds = true) => SetTriangles(t, 0, t.Length, submesh, calculateBounds);

        public void SetTriangles(int[] t, int start, int length, int submesh, bool calculateBounds = true, int baseVertex = 0)
        {
            Writable();
            Triangles = t.AsSpan(start, length).ToArray();
            foreach (int i in Triangles) if (i < 0 || i >= Points.Length) throw new ArgumentException("index out of range");
        }
    }

    public sealed class MeshFilter : Component { public Mesh sharedMesh { get; set; } }

    public class Renderer : Component
    {
        public bool enabled { get; set; } = true;
        public Material sharedMaterial { get; set; }
        public ShadowCastingMode shadowCastingMode { get; set; } = ShadowCastingMode.On;
        public bool receiveShadows { get; set; } = true;
        public LightProbeUsage lightProbeUsage { get; set; }
        public ReflectionProbeUsage reflectionProbeUsage { get; set; }
        public MotionVectorGenerationMode motionVectorGenerationMode { get; set; }
        public bool allowOcclusionWhenDynamic { get; set; }
    }

    public sealed class MeshRenderer : Renderer { }

    public sealed class Camera : Behaviour
    {
        private float[] _ranges = new float[32];
        public static Camera main => FindAnyObjectByType<Camera>();
        public bool orthographic { get; set; }
        public float fieldOfView { get; set; } = 60;
        public float nearClipPlane { get; set; } = 0.3f;
        public float farClipPlane { get; set; } = 1000;
        public CameraClearFlags clearFlags { get; set; } = CameraClearFlags.Skybox;
        public Color backgroundColor { get; set; }
        public bool allowHDR { get; set; } = true;
        public bool allowMSAA { get; set; } = true;
        public bool useOcclusionCulling { get; set; } = true;
        public bool layerCullSpherical { get; set; }
        public float[] layerCullDistances { get { return (float[])_ranges.Clone(); } set { if (value.Length != 32) throw new ArgumentException("needs 32 entries"); _ranges = (float[])value.Clone(); } }
    }

    public sealed class Light : Behaviour
    {
        public LightType type { get; set; } = LightType.Point;
        public Color color { get; set; } = Color.white;
        public float intensity { get; set; } = 1;
        public LightShadows shadows { get; set; }
        public float shadowStrength { get; set; } = 1;
        public bool useColorTemperature { get; set; }
    }

    public sealed class Canvas : Behaviour
    {
        public RenderMode renderMode { get; set; } = RenderMode.WorldSpace;
        public AdditionalCanvasShaderChannels additionalShaderChannels { get; set; }
        internal override void Attached() { if (!(transform is RectTransform)) gameObject.AddComponent<RectTransform>(); }
    }

    public sealed class CanvasRenderer : Component
    {
        public Material Material;
        public Mesh Mesh;
        public int materialCount { get; set; }
        public bool cullTransparentMesh { get; set; } = true;
        public void SetMaterial(Material material, Texture texture) { materialCount = Math.Max(1, materialCount); Material = material; material.SetTexture("_MainTex", texture); }
        public void SetMesh(Mesh mesh) { if (mesh.Uploaded) throw new InvalidOperationException("the canvas cannot read the mesh"); Mesh = mesh; }
    }

    public static class RenderSettings { public static Light sun { get; set; } }

    public static class QualitySettings
    {
        private static int _level = 2;
        public static RenderPipelineAsset[] Pipelines = new RenderPipelineAsset[4];
        public static string[] names => new[] { "Fast", "Balanced", "High", "Ultra" };
        public static int vSyncCount { get; set; } = 1;
        public static int GetQualityLevel() => _level;
        public static void SetQualityLevel(int index, bool applyExpensiveChanges) { if (index < 0 || index > 3) throw new ArgumentOutOfRangeException(); _level = index; }
    }
}

namespace UnityEngine.Rendering
{
    public enum VertexAttribute { Position, Normal, Tangent, Color, TexCoord0, TexCoord1, TexCoord2, TexCoord3 }
    public enum VertexAttributeFormat { Float32, Float16, UNorm8, SNorm8, UNorm16, SNorm16 }
    public enum IndexFormat { UInt16, UInt32 }
    [Flags] public enum MeshUpdateFlags { Default = 0, DontValidateIndices = 1, DontResetBoneBounds = 2, DontNotifyMeshUsers = 4, DontRecalculateBounds = 8 }
    public enum ShadowCastingMode { Off, On, TwoSided, ShadowsOnly }
    public enum LightProbeUsage { Off, BlendProbes }
    public enum ReflectionProbeUsage { Off, BlendProbes }

    public struct VertexAttributeDescriptor
    {
        public VertexAttribute attribute { get; }
        public VertexAttributeFormat format { get; }
        public int dimension { get; }
        public VertexAttributeDescriptor(VertexAttribute attribute, VertexAttributeFormat format, int dimension, int stream = 0) { this.attribute = attribute; this.format = format; this.dimension = dimension; }
    }

    public struct SubMeshDescriptor
    {
        public Bounds bounds { get; set; }
        public int indexStart { get; set; }
        public int indexCount { get; set; }
        public int vertexCount { get; set; }
        public SubMeshDescriptor(int indexStart, int indexCount, MeshTopology topology = MeshTopology.Triangles) { bounds = default; this.indexStart = indexStart; this.indexCount = indexCount; vertexCount = 0; }
    }

    public abstract class RenderPipelineAsset : ScriptableObject { }

    public static class GraphicsSettings
    {
        public static RenderPipelineAsset defaultRenderPipeline;
        public static RenderPipelineAsset currentRenderPipeline => QualitySettings.Pipelines[QualitySettings.GetQualityLevel()] ?? defaultRenderPipeline;
    }

    public abstract class VolumeParameter { public bool overrideState = true; }
    public class VolumeParameter<T> : VolumeParameter { public virtual T value { get; set; } public VolumeParameter(T v = default) { Set(v); } private void Set(T v) => value = v; }
    public class BoolParameter : VolumeParameter<bool> { }
    public class FloatParameter : VolumeParameter<float> { public FloatParameter(float v) : base(v) { } }

    public class MinFloatParameter : FloatParameter
    {
        private readonly float _min;
        private float _value;
        public MinFloatParameter(float v, float min) : base(v) { _min = min; _value = v; }
        public override float value { get { return _value; } set { _value = Mathf.Max(value, _min); } }
    }

    public class ClampedFloatParameter : FloatParameter
    {
        private readonly float _min, _max;
        private float _value;
        public ClampedFloatParameter(float v, float min, float max) : base(v) { _min = min; _max = max; _value = v; }
        public override float value { get { return _value; } set { _value = Mathf.Clamp(value, _min, _max); } }
    }

    public class ColorParameter : VolumeParameter<Color> { public ColorParameter(Color v) : base(v) { } }
    public class VolumeComponent : ScriptableObject { public bool active = true; }

    public sealed class VolumeProfile : ScriptableObject
    {
        public readonly List<VolumeComponent> components = new List<VolumeComponent>();
        public T Add<T>(bool overrides = false) where T : VolumeComponent { T c = CreateInstance<T>(); components.Add(c); return c; }
        public bool TryGet<T>(out T component) where T : VolumeComponent { component = components.Find(c => c is T) as T; return component != null; }
    }

    public class Volume : MonoBehaviour
    {
        public float priority, blendDistance, weight = 1;
        public VolumeProfile sharedProfile;
        public bool isGlobal { get; set; } = true;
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
        public MinFloatParameter threshold = new MinFloatParameter(0.9f, 0), intensity = new MinFloatParameter(0, 0), clamp = new MinFloatParameter(65472, 0);
        public ClampedFloatParameter scatter = new ClampedFloatParameter(0.7f, 0, 1);
    }

    public sealed class ColorAdjustments : VolumeComponent
    {
        public FloatParameter postExposure = new FloatParameter(0);
        public ClampedFloatParameter contrast = new ClampedFloatParameter(0, -100, 100), saturation = new ClampedFloatParameter(0, -100, 100);
        public ColorParameter colorFilter = new ColorParameter(Color.white);
    }

    public sealed class Vignette : VolumeComponent
    {
        public ClampedFloatParameter intensity = new ClampedFloatParameter(0, 0, 1), smoothness = new ClampedFloatParameter(0.2f, 0.01f, 1);
    }

    public sealed class Tonemapping : VolumeComponent { public TonemappingModeParameter mode = new TonemappingModeParameter(); }

    public class UniversalRenderPipelineAsset : RenderPipelineAsset { public float renderScale { get; set; } = 1; }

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
        public static UniversalAdditionalCameraData GetUniversalAdditionalCameraData(this Camera camera)
        {
            var data = camera.gameObject.GetComponent<UniversalAdditionalCameraData>();
            return data != null ? data : camera.gameObject.AddComponent<UniversalAdditionalCameraData>();
        }
    }
}
