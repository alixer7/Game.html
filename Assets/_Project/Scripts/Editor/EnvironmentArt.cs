using System.Collections.Generic;
using System.IO;
using System.Linq;
using Attrition.Simulation;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_2022_1_OR_NEWER
using UnityEngine.Rendering.Universal;
#endif

namespace Attrition.EditorTools
{
    /// <summary>
    /// Production environment assets for the battlefield generator: PBR materials for every simulation surface
    /// (with building wall variants), terrain layers, tree / rock / prop prefabs with LOD groups, foliage, water,
    /// sky (HDRI), fog, reflection probe and post-processing. Everything is optional: when the art is missing
    /// the generator keeps its greybox materials.
    /// </summary>
    public static class EnvironmentArt
    {
        const string Env = ArtAssetBuilder.Art + "/Environment";
        const string Tex = Env + "/Textures";
        const string Gen = ArtAssetBuilder.Gen + "/Environment";

        public static bool Available => File.Exists($"{Tex}/Wall_PlasterBrick/T_Wall_PlasterBrick_BaseColor.jpg");

        static void Dirs() { Directory.CreateDirectory(Gen); Directory.CreateDirectory(Gen + "/Prefabs"); }

        public static Material Surface(string key, float smoothness = 1f, Color? tint = null, float tile = 1f)
        {
            Dirs();
            string d = $"{Tex}/{key}";
            var m = ArtAssetBuilder.LitMaterial($"{Gen}/M_Env_{key}.mat", ArtAssetBuilder.TexAny($"{d}/T_{key}_BaseColor"),
                ArtAssetBuilder.TexAny($"{d}/T_{key}_Normal"), ArtAssetBuilder.TexAny($"{d}/T_{key}_MetalSmooth"), true, tint ?? Color.white, smoothness);
            m.SetTextureScale("_BaseMap", new Vector2(tile, tile));
            return m;
        }

        /// <summary>Wall variants for masonry buildings (picked per building; mirrored pairs share the variant).</summary>
        public static Material[] WallVariants() => new[]
        {
            Surface("Wall_PlasterBrick", 0.9f), Surface("Wall_PlasterDamaged", 0.9f), Surface("Wall_Stone", 0.85f),
        };

        public static Dictionary<SurfaceMaterial, Material> StructureMaterials(Dictionary<SurfaceMaterial, Material> greybox)
        {
            var d = new Dictionary<SurfaceMaterial, Material>(greybox);
            d[SurfaceMaterial.Brick] = Surface("Wall_PlasterBrick", 0.9f);
            d[SurfaceMaterial.Concrete] = Surface("Wall_ConcreteBlock", 0.9f);
            d[SurfaceMaterial.Wood] = Surface("Wood", 0.9f);
            d[SurfaceMaterial.Metal] = Surface("Metal", 1f);
            d[SurfaceMaterial.Sandbag] = Surface("Sandbag", 0.6f, new Color(0.78f, 0.72f, 0.58f));
            d[SurfaceMaterial.Rock] = Surface("Rock", 0.9f);
            d[SurfaceMaterial.Earth] = Surface("Ground_Dirt", 0.8f);
            d[SurfaceMaterial.Foliage] = LeafMaterial();
            d[SurfaceMaterial.Water] = WaterMaterial();
            return d;
        }

        public static Material FloorMaterial() => Surface("Concrete", 0.9f);
        public static Material RoofMaterial() => Surface("Roof", 0.9f);

        public static Material LeafMaterial()
        {
            Dirs();
            var m = ArtAssetBuilder.LitMaterial($"{Gen}/M_Env_Leaves.mat", ArtAssetBuilder.TexAny($"{Env}/Vegetation/T_LeafCluster_BaseColor"), null, null, false, new Color(0.85f, 0.92f, 0.8f), 0.4f);
            AlphaClip(m, 0.42f);
            return m;
        }

        static void AlphaClip(Material m, float cutoff)
        {
            m.SetFloat("_AlphaClip", 1f); m.SetFloat("_Cutoff", cutoff); m.EnableKeyword("_ALPHATEST_ON");
            m.SetFloat("_Cull", (float)CullMode.Off);
            m.SetOverrideTag("RenderType", "TransparentCutout");
            m.renderQueue = (int)RenderQueue.AlphaTest;
            EditorUtility.SetDirty(m);
        }

        public static Material WaterMaterial()
        {
            Dirs();
            var m = ArtAssetBuilder.LitMaterial($"{Gen}/M_Env_Water.mat", null, ArtAssetBuilder.TexAny($"{Tex}/Ground_Mud/T_Ground_Mud_Normal"), null, false, new Color(0.08f, 0.12f, 0.11f), 1f);
            m.SetFloat("_Smoothness", 0.92f); m.SetFloat("_Metallic", 0.1f); m.SetFloat("_BumpScale", 0.25f);
            m.SetTextureScale("_BaseMap", new Vector2(8f, 8f));
            return m;
        }

        // ------------------------------------------------------------------ terrain
        /// <summary>Layers in the order used by BattlefieldBuilder: grass, dirt, paving, dry field, mud, forest floor, gravel, rock.</summary>
        public static TerrainLayer[] TerrainLayers()
        {
            Dirs();
            TerrainLayer L(string key, float tile)
            {
                string path = $"{Gen}/TL_{key}.terrainlayer";
                var l = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
                if (l == null) { l = new TerrainLayer(); AssetDatabase.CreateAsset(l, path); }
                string d = $"{Tex}/{key}";
                l.diffuseTexture = ArtAssetBuilder.TexAny($"{d}/T_{key}_BaseColor");
                l.normalMapTexture = ArtAssetBuilder.TexAny($"{d}/T_{key}_Normal");
                l.maskMapTexture = ArtAssetBuilder.TexAny($"{d}/T_{key}_MetalSmooth");   // R metallic, G AO, A smoothness
                l.tileSize = new Vector2(tile, tile);
                l.normalScale = 1f; l.smoothness = 1f; l.metallic = 0f;
                EditorUtility.SetDirty(l);
                return l;
            }
            return new[] { L("Ground_Grass", 3.2f), L("Ground_Dirt", 3f), L("Paving", 2.6f), L("Ground_Dry", 3.5f), L("Ground_Mud", 3f), L("Ground_Forest", 3f), L("Ground_Gravel", 2.2f), L("Rock", 5f) };
        }

        // ------------------------------------------------------------------ prefabs from art FBX (LOD groups + materials)
        static GameObject Prefab(string fbx, string name, Material[] mats, float[] lodHeights, Collider col = null, System.Action<GameObject> extra = null)
        {
            string path = $"{Gen}/Prefabs/P_{name}.prefab";
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
            if (model == null) return null;
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
            PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            inst.name = name;
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                var arr = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < arr.Length; i++) arr[i] = mats[Mathf.Min(i, mats.Length - 1)];
                r.sharedMaterials = arr;
                r.shadowCastingMode = r.name.EndsWith("_LOD2") ? ShadowCastingMode.Off : ShadowCastingMode.On;
            }
            var lg = inst.GetComponentInChildren<LODGroup>();
            if (lg != null && lodHeights != null)
            {
                var lods = lg.GetLODs();
                for (int i = 0; i < lods.Length && i < lodHeights.Length; i++) lods[i].screenRelativeTransitionHeight = lodHeights[i];
                lg.SetLODs(lods); lg.fadeMode = LODFadeMode.None; lg.RecalculateBounds();
            }
            extra?.Invoke(inst);
            GameObjectUtility.SetStaticEditorFlags(inst, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
            var prefab = PrefabUtility.SaveAsPrefabAsset(inst, path);
            Object.DestroyImmediate(inst);
            return prefab;
        }

        public static Material PropMaterial(string folder, string name, float smoothness = 1f)
        {
            Dirs();
            string d = $"{Env}/{folder}/{name}";
            return ArtAssetBuilder.LitMaterial($"{Gen}/M_{name}.mat", ArtAssetBuilder.TexAny($"{d}/T_{name}_BaseColor"), ArtAssetBuilder.TexAny($"{d}/T_{name}_Normal"),
                ArtAssetBuilder.TexAny($"{d}/T_{name}_MetalSmooth"), true, Color.white, smoothness);
        }

        public static GameObject Rock(int variant)
        {
            string name = variant == 0 ? "boulder_01" : "namaqualand_boulder_02";
            return Prefab($"{Env}/Rocks/{name}/{name}.fbx", "Rock_" + name, new[] { PropMaterial("Rocks", name) }, new[] { 0.08f, 0.025f, 0.004f });
        }

        public static GameObject Prop(string folder, string name, float[] lods = null)
            => Prefab($"{Env}/{folder}/{name}/{name}.fbx", "Prop_" + name, new[] { PropMaterial(folder, name) }, lods ?? new[] { 0.06f, 0.02f, 0.004f });

        public static GameObject Plant(string name)
        {
            var m = PropMaterial("Vegetation", name, 0.7f);
            AlphaClip(m, 0.4f);
            return Prefab($"{Env}/Vegetation/{name}/{name}.fbx", "Plant_" + name, new[] { m }, new[] { 0.05f, 0.015f, 0.003f },
                extra: go => { foreach (var r in go.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off; });
        }

        public static GameObject Tree(int variant)
        {
            string name = $"Tree_Broadleaf_{variant}";
            var bark = ArtAssetBuilder.LitMaterial($"{Gen}/M_Bark.mat", ArtAssetBuilder.TexAny($"{Env}/Vegetation/T_Bark_BaseColor"), ArtAssetBuilder.TexAny($"{Env}/Vegetation/T_Bark_Normal"), null, false, Color.white, 0.6f);
            var leaves = LeafMaterial();
            var imp = ArtAssetBuilder.LitMaterial($"{Gen}/M_{name}_Impostor.mat", ArtAssetBuilder.TexAny($"{Env}/Vegetation/T_{name}_Impostor"), null, null, false, new Color(0.9f, 0.95f, 0.9f), 0.3f);
            AlphaClip(imp, 0.45f);
            return Prefab($"{Env}/Vegetation/{name}/{name}.fbx", name, new[] { bark, leaves }, new[] { 0.12f, 0.04f, 0.002f }, null, go =>
            {
                foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                    if (r.name.EndsWith("_LOD2")) { r.sharedMaterials = new[] { imp }; r.shadowCastingMode = ShadowCastingMode.Off; }
                // trunk collider: the simulation's tree is one solid 1 x 1 m cell, 9 m tall
                var cap = go.AddComponent<CapsuleCollider>(); cap.radius = 0.3f; cap.height = 9f; cap.center = new Vector3(0f, 4.5f, 0f);
            });
        }

        /// <summary>Two rails and rungs (0.3 m spacing), 0.45 m wide, from (0,0,0) to (0,h,0), facing +Z.</summary>
        public static Mesh LadderMesh(float h)
        {
            var v = new List<Vector3>(); var t = new List<int>(); var n = new List<Vector3>(); var uv = new List<Vector2>();
            void Box(Vector3 c, Vector3 s)
            {
                Vector3[] dirs = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
                foreach (var d in dirs)
                {
                    Vector3 a = d.x != 0 ? Vector3.up : Vector3.right, b = Vector3.Cross(d, a);
                    int s0 = v.Count;
                    for (int k = 0; k < 4; k++)
                    {
                        Vector3 p = c + Vector3.Scale(s * 0.5f, d + a * ((k & 1) == 0 ? -1 : 1) + b * ((k & 2) == 0 ? -1 : 1));
                        v.Add(p); n.Add(d); uv.Add(new Vector2(p.x + p.z, p.y));
                    }
                    t.AddRange(new[] { s0, s0 + 2, s0 + 1, s0 + 1, s0 + 2, s0 + 3 });
                }
            }
            Box(new Vector3(-0.22f, h * 0.5f, 0f), new Vector3(0.05f, h, 0.06f));
            Box(new Vector3(0.22f, h * 0.5f, 0f), new Vector3(0.05f, h, 0.06f));
            for (float y = 0.3f; y < h - 0.05f; y += 0.3f) Box(new Vector3(0f, y, 0f), new Vector3(0.44f, 0.03f, 0.03f));
            var m = new Mesh { name = "Ladder" };
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateNormals(); m.RecalculateBounds(); m.RecalculateTangents();
            return m;
        }

        // ------------------------------------------------------------------ sky, fog, probes, post
        public static void BuildSky(Light sun)
        {
            Dirs();
            var hdr = AssetDatabase.LoadAssetAtPath<Texture>($"{ArtAssetBuilder.Art}/Sky/belfast_open_field_2k.hdr");
            if (hdr != null)
            {
                var sky = new Material(Shader.Find("Skybox/Panoramic"));
                sky.SetTexture("_MainTex", hdr); sky.SetFloat("_Exposure", 1.05f); sky.SetFloat("_Mapping", 1f); sky.SetFloat("_ImageType", 0f);
                AssetDatabase.CreateAsset(sky, $"{Gen}/M_Sky.mat");
                RenderSettings.skybox = sky;
                RenderSettings.ambientMode = AmbientMode.Skybox;
                RenderSettings.ambientIntensity = 1f;
                RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            }
            sun.intensity = 1.6f; sun.color = new Color(1f, 0.94f, 0.84f);
            sun.shadows = LightShadows.Soft; sun.shadowStrength = 0.85f;
            RenderSettings.sun = sun;
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared; RenderSettings.fogDensity = 0.0014f;
            RenderSettings.fogColor = new Color(0.68f, 0.72f, 0.76f);
            // one baked reflection probe over the valley (box projection off: outdoor)
            var probe = new GameObject("ReflectionProbe").AddComponent<ReflectionProbe>();
            probe.transform.position = new Vector3(500f, 30f, 500f);
            probe.mode = ReflectionProbeMode.Baked; probe.size = new Vector3(1200f, 300f, 1200f); probe.resolution = 128; probe.importance = 0;
#if UNITY_2022_1_OR_NEWER
            // post-processing: filmic tonemapping, gentle bloom, slightly desaturated war palette, vignette
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, $"{Gen}/PostProfile.asset");
            var tone = profile.Add<Tonemapping>(true); tone.mode.Override(TonemappingMode.ACES);
            var bloom = profile.Add<Bloom>(true); bloom.threshold.Override(1.15f); bloom.intensity.Override(0.25f); bloom.highQualityFiltering.Override(false);
            var col = profile.Add<ColorAdjustments>(true); col.contrast.Override(8f); col.saturation.Override(-10f); col.postExposure.Override(0.1f);
            var vig = profile.Add<Vignette>(true); vig.intensity.Override(0.18f); vig.smoothness.Override(0.4f);
            foreach (var c in profile.components) AssetDatabase.AddObjectToAsset(c, profile);
            EditorUtility.SetDirty(profile);
            var vol = new GameObject("PostProcess").AddComponent<Volume>();
            vol.isGlobal = true; vol.sharedProfile = profile; vol.priority = 0;
#endif
        }

        /// <summary>Enables post-processing on the world camera (URP).</summary>
        public static void EnablePost(Camera cam)
        {
#if UNITY_2022_1_OR_NEWER
            var d = cam.GetUniversalAdditionalCameraData();
            d.renderPostProcessing = true;
            d.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
#endif
        }
    }
}
