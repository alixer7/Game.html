using UnityEngine;

namespace Attrition.Presentation
{
    /// <summary>
    /// Draws distant soldiers (render tiers 2 and 3) with GPU instancing: one draw per 1023 instances, no GameObjects.
    /// The material is expected to use a vertex-animation-texture shader reading per-instance _AnimFrame (looping
    /// clip time), _AnimClip (idle/walk/run/crouch/prone/dead row) and _TeamTint.
    /// </summary>
    public sealed class InstancedCrowdRenderer
    {
        const int Batch = 1023;
        readonly Matrix4x4[] _matrices = new Matrix4x4[Batch];
        readonly float[] _frames = new float[Batch];
        readonly float[] _clips = new float[Batch];
        readonly Vector4[] _tints = new Vector4[Batch];
        readonly MaterialPropertyBlock _mpb = new MaterialPropertyBlock();
        int _count;
        Mesh _mesh;
        Material _material;
        static readonly int FrameId = Shader.PropertyToID("_AnimFrame");
        static readonly int ClipId = Shader.PropertyToID("_AnimClip");
        static readonly int TintId = Shader.PropertyToID("_TeamTint");

        public int DrawnLastFrame { get; private set; }
        int _drawnThisFrame;

        public void Begin(Mesh mesh, Material material)
        {
            _mesh = mesh;
            _material = material;
            _count = 0;
            _drawnThisFrame = 0;
        }

        public void Add(Vector3 position, float yawDeg, float clip, float frame, Color tint)
        {
            if (_mesh == null || _material == null) return;
            _matrices[_count] = Matrix4x4.TRS(position, Quaternion.Euler(0f, yawDeg, 0f), Vector3.one);
            _frames[_count] = frame;
            _clips[_count] = clip;
            _tints[_count] = tint;
            _count++;
            if (_count == Batch) Flush();
        }

        public void End()
        {
            Flush();
            DrawnLastFrame = _drawnThisFrame;
        }

        void Flush()
        {
            if (_count == 0 || _mesh == null || _material == null) return;
            _mpb.Clear();
            _mpb.SetFloatArray(FrameId, _frames);
            _mpb.SetFloatArray(ClipId, _clips);
            _mpb.SetVectorArray(TintId, _tints);
#if UNITY_2022_1_OR_NEWER
            var rp = new RenderParams(_material) { matProps = _mpb, shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows = true };
            Graphics.RenderMeshInstanced(rp, _mesh, 0, _matrices, _count);
#else
            Graphics.DrawMeshInstanced(_mesh, 0, _material, _matrices, _count, _mpb, UnityEngine.Rendering.ShadowCastingMode.Off, true);
#endif
            _drawnThisFrame += _count;
            _count = 0;
        }
    }
}
