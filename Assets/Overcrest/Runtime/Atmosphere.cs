using System;
using System.Collections.Generic;
using Overcrest.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Overcrest
{
    /// <summary>Everything that gives a location its light: sun, sky, air, reflections and the grading of the picture.</summary>
    internal sealed class Atmosphere
    {
        private static readonly int SkyId = Shader.PropertyToID("_OcSky");
        private static readonly int NoiseId = Shader.PropertyToID("_OcNoise");
        private static readonly int GlowId = Shader.PropertyToID("_OcGlowMap");
        private static readonly int GlowRectId = Shader.PropertyToID("_OcGlowRect");
        private static readonly int GlowSpanId = Shader.PropertyToID("_OcGlowSpan");
        private static readonly int SkyParamsId = Shader.PropertyToID("_OcSkyParams");
        private static readonly int FogId = Shader.PropertyToID("_OcFog");
        private static readonly int FogTintId = Shader.PropertyToID("_OcFogTint");
        private static readonly int FogSunId = Shader.PropertyToID("_OcFogSun");
        private static readonly int AmbientSkyId = Shader.PropertyToID("_OcAmbSky");
        private static readonly int AmbientGroundId = Shader.PropertyToID("_OcAmbGround");
        private static readonly int AccentId = Shader.PropertyToID("_OcAccent");
        private static readonly int Accent2Id = Shader.PropertyToID("_OcAccent2");
        private static readonly int WorldId = Shader.PropertyToID("_OcWorld");
        private static readonly int[] LampIds = System.Array.ConvertAll(Headlights.Names, Shader.PropertyToID);

        private const int DomeColumns = 48, DomeRows = 24;

        private readonly Light _sun;
        private readonly Bag _bag;
        private readonly MaterialFactory _materials;
        private readonly Dictionary<string, Cubemap> _reflections = new Dictionary<string, Cubemap>();
        private readonly Material _sky;

        private readonly Bloom _bloom;
        private readonly ColorAdjustments _adjustments;
        private readonly Vignette _vignette;

        private Texture2D _glow;
        private EnvDef _environment;
        private bool _baked;

        public Atmosphere(Transform parent, Light sun, Bag bag, MaterialFactory materials)
        {
            _sun = sun;
            _bag = bag;
            _materials = materials;

            _sky = materials.Create(new MaterialDef("Sky", "Overcrest/Sky"), bag);
            MeshRenderer dome = bag.Renderer("Sky", parent, bag.Keep(Dome()), _sky, false);
            dome.receiveShadows = false;

            VolumeProfile profile = bag.Keep(ScriptableObject.CreateInstance<VolumeProfile>());
            _bloom = bag.Keep(profile.Add<Bloom>(true));
            _adjustments = bag.Keep(profile.Add<ColorAdjustments>(true));
            _vignette = bag.Keep(profile.Add<Vignette>(true));
            bag.Keep(profile.Add<Tonemapping>(true)).mode.value = TonemappingMode.Neutral;

            var volume = bag.Child("Grading", parent).AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 100;
            volume.sharedProfile = profile;
        }

        /// <summary>Loads the reflections of a location ahead of time, as reading them takes a few milliseconds.</summary>
        public void Prepare(Theme theme)
        {
            FindReflection(theme.Env.Sky);
            _materials.FindTexture(theme.Env.Sky);
            _materials.FindTexture("Noise");
        }

        public void Apply(Theme theme, GlowMap glow, bool baked)
        {
            _environment = theme.Env;
            _baked = baked;
            ApplyGlow(glow);
            ApplySun();
            ApplySky();
            ApplyGrading();
            Shader.SetGlobalVector(AccentId, MaterialDef.Colour(theme.Accent).ToUnity());
            Shader.SetGlobalVector(Accent2Id, MaterialDef.Colour(theme.Accent2).ToUnity());
            Animate(0);
        }

        /// <summary>The light of a place's lanterns, null = none.</summary>
        private void ApplyGlow(GlowMap glow)
        {
            if (glow != null)
            {
                if (_glow == null)
                {
                    _glow = _bag.Keep(new Texture2D(GlowMap.N, GlowMap.N, TextureFormat.RGBA32, false, true));
                    _glow.name = "Glow";
                    _glow.filterMode = FilterMode.Bilinear;
                    _glow.wrapMode = TextureWrapMode.Clamp;
                }
                _glow.SetPixelData(glow.Pixels, 0);
                _glow.Apply(false, false);
            }
            Shader.SetGlobalTexture(GlowId, glow != null ? _glow : Texture2D.whiteTexture);
            Shader.SetGlobalVector(GlowRectId, glow != null ? glow.Rect.ToUnity() : default);
            Shader.SetGlobalVector(GlowSpanId, glow != null ? glow.Span.ToUnity() : default);
        }

        /// <summary>Moves clouds, water and lights to a point in time.</summary>
        public void Animate(double seconds)
        {
            if (_environment == null) return;
            Shader.SetGlobalVector(WorldId, new Vector4((float)seconds, _environment.Night, _environment.Wet, _environment.Snow));
        }

        /// <summary>Points the headlights. A default value switches them off.</summary>
        public void Light(in Headlights lamps)
        {
            for (int i = 0; i < LampIds.Length; i++) Shader.SetGlobalVector(LampIds[i], lamps[i].ToUnity());
        }

        private void ApplySun()
        {
            EnvDef e = _environment;
            float strength = Mathf.Max(e.Sun.x, Mathf.Max(e.Sun.y, e.Sun.z));
            _sun.type = LightType.Directional;
            _sun.useColorTemperature = false;
            _sun.color = new Color(e.Sun.x / strength, e.Sun.y / strength, e.Sun.z / strength).gamma;
            _sun.intensity = strength;
            _sun.transform.rotation = Quaternion.LookRotation(-e.SunDir.ToUnity(), Vector3.up);

            // The moon is too weak to pay for a shadow map. Strength 0 tells the shaders to rely on the baked light alone.
            bool shadows = e.Night < 0.5f;
            _sun.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            _sun.shadowStrength = shadows ? 1 : 0;
        }

        private void ApplySky()
        {
            EnvDef e = _environment;
            var sky = new MaterialDef("Sky", "Overcrest/Sky").Tex("_MainTex", e.Sky)
                .Set("_Exposure", e.SkyScale, 0, 0.47f, 1)
                .Set("_SunDisc", e.Sun.x * e.SunDisc.x, e.Sun.y * e.SunDisc.y, e.Sun.z * e.SunDisc.z, e.SunDisc.w)
                .Set("_Ground", e.GroundTint);
            _materials.Update(_sky, sky);

            Cubemap reflection = FindReflection(e.Sky);
            float sharpest = reflection != null ? reflection.mipmapCount - 1 : 0;
            if (reflection != null) Shader.SetGlobalTexture(SkyId, reflection);
            Shader.SetGlobalTexture(NoiseId, _materials.FindTexture("Noise"));
            Shader.SetGlobalVector(SkyParamsId, new Vector4(sharpest, e.Reflection, 1, _baked ? 1 : 0));
            Shader.SetGlobalVector(FogId, e.Fog.ToUnity());
            Shader.SetGlobalVector(FogTintId, e.FogTint.ToUnity());
            Shader.SetGlobalVector(FogSunId, e.FogSun.ToUnity());
            Shader.SetGlobalVector(AmbientSkyId, e.AmbSky.ToUnity());
            Shader.SetGlobalVector(AmbientGroundId, e.AmbGround.ToUnity());
        }

        /// <summary>The numbers of a location are linear; these conversions undo what URP does with its own settings.</summary>
        private void ApplyGrading()
        {
            EnvDef e = _environment;
            _bloom.threshold.value = Mathf.LinearToGammaSpace(e.BloomThreshold);
            _bloom.intensity.value = e.BloomIntensity;
            _bloom.scatter.value = Mathf.InverseLerp(0.05f, 0.95f, e.BloomScatter);
            _bloom.clamp.value = 60;
            _adjustments.postExposure.value = Mathf.Log(e.Exposure, 2);
            _adjustments.contrast.value = (e.Contrast - 1) * 100;
            _adjustments.saturation.value = (e.Saturation - 1) * 100;
            _adjustments.colorFilter.value = new Color(e.Filter.x, e.Filter.y, e.Filter.z).gamma;
            _vignette.intensity.value = e.Vignette * 2 / 3;
            _vignette.smoothness.value = 0.32f;
        }

        /// <summary>
        /// The prefiltered sky: a header of three numbers (mark, width, mip levels), then all faces of every level in half
        /// precision.
        /// </summary>
        private Cubemap FindReflection(string name)
        {
            if (_reflections.TryGetValue(name, out Cubemap cube) && cube != null) return cube;
            var file = Resources.Load<TextAsset>("Sky/" + name);
            if (file == null)
            {
                Debug.LogError("Overcrest: reflections of '" + name + "' are missing from the Resources folder.");
                return null;
            }

            byte[] data = file.bytes;
            Resources.UnloadAsset(file);
            int width = BitConverter.ToInt32(data, 4), levels = BitConverter.ToInt32(data, 8), offset = 12;
            cube = _bag.Keep(new Cubemap(width, TextureFormat.RGBAHalf, levels));
            cube.name = "Reflection " + name;
            cube.filterMode = FilterMode.Trilinear;
            cube.wrapMode = TextureWrapMode.Clamp;
            for (int level = 0; level < levels; level++)
            {
                int size = (width >> level) * (width >> level) * 8;
                for (int face = 0; face < 6; face++)
                {
                    cube.SetPixelData(data, level, (CubemapFace)face, offset);
                    offset += size;
                }
            }
            cube.Apply(false, true);
            return _reflections[name] = cube;
        }

        /// <summary>A unit sphere seen from inside. The shader keeps it around the camera and at the far end of the depth range.</summary>
        private static Mesh Dome()
        {
            var points = new Vector3[(DomeColumns + 1) * (DomeRows + 1)];
            var indices = new int[DomeColumns * DomeRows * 6];
            for (int row = 0, p = 0; row <= DomeRows; row++)
            {
                float height = (row / (float)DomeRows - 0.5f) * Mathf.PI;
                for (int column = 0; column <= DomeColumns; column++)
                {
                    float angle = column * Mathf.PI * 2 / DomeColumns;
                    points[p++] = new Vector3(Mathf.Sin(angle) * Mathf.Cos(height), Mathf.Sin(height), Mathf.Cos(angle) * Mathf.Cos(height));
                }
            }
            for (int row = 0, i = 0; row < DomeRows; row++)
            {
                for (int column = 0; column < DomeColumns; column++)
                {
                    int a = row * (DomeColumns + 1) + column, b = a + DomeColumns + 1;
                    indices[i++] = a;
                    indices[i++] = a + 1;
                    indices[i++] = b + 1;
                    indices[i++] = a;
                    indices[i++] = b + 1;
                    indices[i++] = b;
                }
            }
            var mesh = new Mesh { name = "Sky dome" };
            mesh.SetVertices(points);
            mesh.SetTriangles(indices, 0, false);
            mesh.bounds = MeshFactory.Everywhere;
            return mesh;
        }
    }
}
