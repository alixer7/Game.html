using System.Collections.Generic;
using System.IO;
using System.Linq;
using Attrition.Presentation;
using Attrition.Simulation;
using Unity.Collections;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Rendering;

namespace Attrition.EditorTools
{
    /// <summary>
    /// Turns the imported art (Assets/_Project/Art) into game-ready assets under Assets/_Project/Generated/Art:
    /// URP materials, first-person and third-person weapon prefabs (WeaponModel + effects), team-variant soldier
    /// prefabs (Humanoid + AC_Soldier + SoldierAimRig + LODGroup), matching ragdolls, first-person arms, impact /
    /// blood / muzzle effects, weapon definitions (presentation tuning + audio) and the SoldierVisualProfile.
    /// Idempotent: run it again after changing the art. Called by BattlefieldBuilder.
    /// </summary>
    public static class ArtAssetBuilder
    {
        public const string Art = "Assets/_Project/Art";
        public const string Gen = "Assets/_Project/Generated/Art";
        public static readonly string[] WeaponIds = { "AR5", "BR7", "SMG9", "CB4", "DMR8", "SR3", "LMG6", "SG12" };       // == WeaponCatalog ids
        public static readonly string[] WeaponNames = { "AR-5 Warden", "BR-7 Hammer", "SMG-9 Viper", "CB-4 Kestrel", "DMR-8 Longbow", "SR-3 Sentinel", "LMG-6 Bulwark", "SG-12 Breacher" };
        public static readonly string[] Avatars = { "Military_Male_01", "Military_Male_02", "Military_Male_03", "Military_Male_04", "Military_Male_05", "Military_Male_06", "Military_Female_01", "Military_Female_02" };
        public const int ViewmodelLayer = 9;

        public sealed class Result
        {
            public bool Valid;
            public WeaponDefinition[] Weapons;
            public SoldierVisualProfile Profile;
            public GameObject ArmsPrefab;
            public Material[] ArmsMaterials;
            public WeaponModel[] FirstPersonWeapons;
            public EffectSet Effects;
            public GameObject MedicalProp;
        }

        public sealed class EffectSet
        {
            public ParticleSystem MuzzleFlash, MuzzleSmoke, ShellEject, BloodSpray, BloodMist, Dust, MuzzleFlashFar, Sparks, WoodChips, Water;
            public Material BloodDecal, BloodPool, HoleConcrete, HoleWood, HoleMetal, HoleEarth;
            public LineRenderer Tracer;
        }

        [MenuItem("Attrition/Art/Build Art Assets (materials, prefabs, animator)", priority = 20)]
        public static Result BuildAll()
        {
            var r = new Result();
            if (!File.Exists($"{Art}/Weapons/AR5/AR5.fbx") || !File.Exists($"{Art}/Characters/Soldiers/Military_Male_01/Military_Male_01.fbx"))
            {
                Debug.LogWarning("ArtAssetBuilder: art not found under " + Art + " - placeholders will be used.");
                return r;
            }
            foreach (var d in new[] { Gen, Gen + "/Materials", Gen + "/Weapons", Gen + "/Soldiers", Gen + "/Effects" }) Directory.CreateDirectory(d);
            AssetDatabase.Refresh();
            var ac = SoldierAnimatorBuilder.Build();
            r.Effects = BuildEffects();
            r.MedicalProp = BuildMedicalProp();

            // ---- weapons
            var stats = WeaponCatalog.CreateDefault(Allocator.Temp);
            r.Weapons = new WeaponDefinition[WeaponIds.Length];
            r.FirstPersonWeapons = new WeaponModel[WeaponIds.Length];
            var world = new WeaponModel[WeaponIds.Length];
            for (int i = 0; i < WeaponIds.Length; i++)
            {
                var mats = WeaponMaterials(WeaponIds[i]);
                r.FirstPersonWeapons[i] = BuildWeaponPrefab(i, true, mats, r.Effects);
                world[i] = BuildWeaponPrefab(i, false, mats, r.Effects);
                r.Weapons[i] = BuildWeaponDefinition(i, stats[i], r.FirstPersonWeapons[i], world[i], r.Effects);
            }
            stats.Dispose();

            // ---- soldiers
            var profile = LoadOrCreate<SoldierVisualProfile>($"{Gen}/SoldierVisuals.asset");
            var blue = new List<SoldierVisual>(); var red = new List<SoldierVisual>();
            var blueRag = new List<GameObject>(); var redRag = new List<GameObject>();
            foreach (var av in Avatars)
            {
                for (int t = 0; t < 2; t++)
                {
                    var team = (TeamId)t;
                    var mat = SoldierMaterial(av, team);
                    if (mat == null) continue;
                    var v = BuildSoldierPrefab(av, team, ac, mat);
                    if (v == null) continue;
                    var rag = BuildRagdollPrefab(av, team, mat);
                    (t == 0 ? blue : red).Add(v);
                    (t == 0 ? blueRag : redRag).Add(rag);
                }
            }
            profile.BlueVariants = blue.ToArray(); profile.RedVariants = red.ToArray();
            profile.BlueRagdolls = blueRag.ToArray(); profile.RedRagdolls = redRag.ToArray();
            profile.Tier0Prefab = blue.Count > 0 ? blue[0] : null;
            profile.Tier1Prefab = profile.Tier0Prefab;
            profile.RagdollPrefab = blueRag.Count > 0 ? blueRag[0] : null;
            profile.WeaponModels = world;
            profile.WeaponDefinitions = r.Weapons;
            profile.Tier0Budget = 24; profile.Tier1Budget = 64;
            CrowdAssets.Apply(profile);
            EditorUtility.SetDirty(profile);
            r.Profile = profile;

            // ---- first-person arms (sleeves follow the team camouflage)
            r.ArmsMaterials = new[] { SoldierMaterial("Military_Male_01", TeamId.Blue), SoldierMaterial("Military_Male_01", TeamId.Red) };
            r.ArmsPrefab = BuildArmsPrefab(r.ArmsMaterials[0]);
            AssetDatabase.SaveAssets();
            r.Valid = blue.Count > 0 && red.Count > 0 && r.ArmsPrefab != null;
            Debug.Log($"Attrition: art assets built - {blue.Count}+{red.Count} soldier variants, {WeaponIds.Length} weapons, arms={(r.ArmsPrefab != null)}");
            return r;
        }

        // ================================================================== materials
        public static Texture2D Tex(string path) => AssetDatabase.LoadAssetAtPath<Texture2D>(path);

        public static Texture2D TexAny(string pathNoExt)
        {
            foreach (var ext in new[] { ".png", ".jpg", ".tga" })
            {
                var t = Tex(pathNoExt + ext);
                if (t != null) return t;
            }
            return null;
        }

        public static Material LitMaterial(string path, Texture2D baseMap, Texture2D normal, Texture2D metalSmooth, bool occlusionInGreen, Color tint, float smoothness = 1f, bool instancing = true)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            m.shader = shader;
            m.SetFloat("_WorkflowMode", 1f);
            if (baseMap != null) { m.SetTexture("_BaseMap", baseMap); m.mainTexture = baseMap; }
            m.SetColor("_BaseColor", tint); m.color = tint;
            if (normal != null) { m.SetTexture("_BumpMap", normal); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP"); }
            else m.DisableKeyword("_NORMALMAP");
            if (metalSmooth != null)
            {
                m.SetTexture("_MetallicGlossMap", metalSmooth);
                m.EnableKeyword("_METALLICSPECGLOSSMAP");
                m.SetFloat("_SmoothnessTextureChannel", 0f);
                m.SetFloat("_Smoothness", smoothness);
                m.SetFloat("_Metallic", 1f);
            }
            else { m.DisableKeyword("_METALLICSPECGLOSSMAP"); m.SetFloat("_Smoothness", 0.35f * smoothness); m.SetFloat("_Metallic", 0f); }
            if (occlusionInGreen && metalSmooth != null)
            {
                m.SetTexture("_OcclusionMap", metalSmooth); m.SetFloat("_OcclusionStrength", 0.85f); m.EnableKeyword("_OCCLUSIONMAP");
            }
            else m.DisableKeyword("_OCCLUSIONMAP");
            m.enableInstancing = instancing;
            EditorUtility.SetDirty(m);
            return m;
        }

        public static Material TransparentLit(string path, Texture2D tex, Color tint, float smoothness = 0.4f)
        {
            var m = LitMaterial(path, tex, null, null, false, tint, 1f);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)RenderQueue.Transparent;
            m.SetShaderPassEnabled("ShadowCaster", false);
            m.SetShaderPassEnabled("DepthOnly", false);
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material ParticleMaterial(string name, Texture2D tex, bool additive)
        {
            string path = $"{Gen}/Effects/{name}.mat";
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            m.shader = shader;
            m.SetTexture("_BaseMap", tex); m.mainTexture = tex;
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", additive ? 2f : 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)RenderQueue.Transparent;
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material[] WeaponMaterials(string id)
        {
            string dir = $"{Art}/Weapons/{id}";
            if (id == "SR3")
                return new[]
                {
                    LitMaterial($"{Gen}/Materials/M_SR3_Body.mat", TexAny($"{dir}/T_SR3_Body_BaseColor"), TexAny($"{dir}/T_SR3_Body_Normal"), TexAny($"{dir}/T_SR3_Body_MetalSmooth"), true, Color.white),
                    LitMaterial($"{Gen}/Materials/M_SR3_Acc.mat", TexAny($"{dir}/T_SR3_Acc_BaseColor"), TexAny($"{dir}/T_SR3_Acc_Normal"), TexAny($"{dir}/T_SR3_Acc_MetalSmooth"), true, Color.white),
                };
            return new[] { LitMaterial($"{Gen}/Materials/M_{id}.mat", TexAny($"{dir}/T_{id}_BaseColor"), TexAny($"{dir}/T_{id}_Normal"), TexAny($"{dir}/T_{id}_MetalSmooth"), true, Color.white) };
        }

        public static Material SoldierMaterial(string avatar, TeamId team)
        {
            string dir = $"{Art}/Characters/Soldiers/{avatar}/Textures";
            var bc = TexAny($"{dir}/T_{avatar}_BaseColor_{team}");
            if (bc == null) return null;
            return LitMaterial($"{Gen}/Materials/M_{avatar}_{team}.mat", bc, TexAny($"{dir}/T_{avatar}_Normal"), TexAny($"{dir}/T_{avatar}_MetalSmooth"), false, Color.white, 1f, false);
        }

        // ================================================================== weapons
        static GameObject InstantiateUnpacked(string path)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (model == null) return null;
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
            PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            return inst;
        }

        static WeaponModel BuildWeaponPrefab(int index, bool firstPerson, Material[] mats, EffectSet fx)
        {
            string id = WeaponIds[index];
            var inst = InstantiateUnpacked($"{Art}/Weapons/{id}/{id}.fbx");
            if (inst == null) { Debug.LogWarning("missing weapon model " + id); return null; }
            var root = new GameObject(firstPerson ? $"FP_{id}" : $"W_{id}");
            inst.transform.SetParent(root.transform, false);
            // safety: the barrel must point along +Z of the weapon frame
            var muzzle = ArmRig.Find(inst.transform, "Muzzle");
            if (muzzle != null)
            {
                var lp = root.transform.InverseTransformPoint(muzzle.position); lp.y = 0f;
                if (lp.sqrMagnitude > 1e-4f && Vector3.Dot(lp.normalized, Vector3.forward) < 0.9f)
                {
                    inst.transform.rotation = Quaternion.FromToRotation(lp.normalized, Vector3.forward) * inst.transform.rotation;
                    Debug.Log($"{id}: rotated model so the barrel points +Z");
                }
            }
            foreach (var rend in inst.GetComponentsInChildren<Renderer>(true))
            {
                var arr = new Material[rend.sharedMaterials.Length];
                for (int s = 0; s < arr.Length; s++) arr[s] = mats[Mathf.Min(s, mats.Length - 1)];
                rend.sharedMaterials = arr;
                rend.shadowCastingMode = firstPerson ? ShadowCastingMode.Off : ShadowCastingMode.On;
                rend.receiveShadows = true;
            }
            var lg = inst.GetComponentInChildren<LODGroup>();
            if (firstPerson)
            {
                if (lg != null) Object.DestroyImmediate(lg);
                foreach (var t in inst.GetComponentsInChildren<Transform>(true).Where(t => t.name.EndsWith("_LOD1") || t.name.EndsWith("_LOD2")).ToArray())
                    Object.DestroyImmediate(t.gameObject);
            }
            else if (lg != null)
            {
                var lods = lg.GetLODs();
                float[] h = { 0.12f, 0.04f, 0.006f };
                for (int l = 0; l < lods.Length && l < h.Length; l++) lods[l].screenRelativeTransitionHeight = h[l];
                lg.SetLODs(lods); lg.fadeMode = LODFadeMode.None; lg.RecalculateBounds();
            }
            var wm = root.AddComponent<WeaponModel>();
            wm.WeaponId = index;
            wm.Muzzle = muzzle; wm.GripR = ArmRig.Find(inst.transform, "Grip_R"); wm.GripL = ArmRig.Find(inst.transform, "Grip_L");
            wm.Sight = ArmRig.Find(inst.transform, "Sight"); wm.MagWell = ArmRig.Find(inst.transform, "MagWell"); wm.Eject = ArmRig.Find(inst.transform, "Eject");
            wm.Mag = inst.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name.EndsWith("_Mag"));
            wm.Bolt = inst.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name.EndsWith("_Bolt"));
            wm.BoltTravel = id == "SG12" ? 0.09f : id == "SR3" ? 0.08f : id == "LMG6" ? 0.06f : 0.07f;
            if (muzzle != null && fx != null)
            {
                if (firstPerson)
                {
                    wm.MuzzleFlash = AttachFx(fx.MuzzleFlash, muzzle);
                    wm.MuzzleSmoke = AttachFx(fx.MuzzleSmoke, muzzle);
                    var lt = new GameObject("FlashLight").AddComponent<Light>();
                    lt.transform.SetParent(muzzle, false);
                    lt.type = LightType.Point; lt.range = 6f; lt.intensity = 3.5f; lt.color = new Color(1f, 0.78f, 0.45f);
                    lt.shadows = LightShadows.None; lt.enabled = false;
                    wm.FlashLight = lt;
                }
                else wm.MuzzleFlash = AttachFx(fx.MuzzleFlash, muzzle, 0.8f);
                if (wm.Eject != null && firstPerson) wm.ShellEject = AttachFx(fx.ShellEject, wm.Eject);
            }
            wm.Renderers = root.GetComponentsInChildren<Renderer>(true).Where(x => !(x is ParticleSystemRenderer)).ToArray();
            string path = $"{Gen}/Weapons/{(firstPerson ? "FP" : "W")}_{id}.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab.GetComponent<WeaponModel>();
        }

        static ParticleSystem AttachFx(ParticleSystem prefab, Transform parent, float scale = 1f)
        {
            if (prefab == null) return null;
            var ps = (ParticleSystem)PrefabUtility.InstantiatePrefab(prefab);
            PrefabUtility.UnpackPrefabInstance(ps.gameObject, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            ps.transform.SetParent(parent, false);
            ps.transform.localPosition = Vector3.zero;
            ps.transform.rotation = parent.parent != null ? Quaternion.LookRotation(parent.root.forward, parent.root.up) : Quaternion.identity;
            ps.transform.localScale = Vector3.one * scale;
            return ps;
        }

        static WeaponDefinition BuildWeaponDefinition(int i, WeaponStats stats, WeaponModel fp, WeaponModel world, EffectSet fx)
        {
            string id = WeaponIds[i];
            var d = LoadOrCreate<WeaponDefinition>($"{Gen}/Weapons/WD_{i}_{id}.asset");
            d.WeaponId = i; d.DisplayName = WeaponNames[i];
            d.FirstPersonPrefab = fp != null ? fp.gameObject : null;
            d.WorldPrefab = world != null ? world.gameObject : null;
            d.Stats = stats; d.OverrideStats = false;
            d.AdsFieldOfView = 70f / Mathf.Max(1f, stats.OpticZoom);
            // presentation tuning (feel), per weapon: mass, eye relief to the sight point, kick, reload / cycle style
            float[] mass = { 3.6f, 4.4f, 2.7f, 3.2f, 4.8f, 4.2f, 8.5f, 3.6f };
            float[] relief = { 0.26f, 0.085f, 0.13f, 0.15f, 0.085f, 0.085f, 0.14f, 0.16f };
            float[] kickBack = { 0.035f, 0.045f, 0.024f, 0.03f, 0.05f, 0.075f, 0.04f, 0.085f };
            float[] kickPitch = { 3.2f, 4.2f, 2.2f, 2.8f, 4.6f, 6.5f, 2.8f, 7.5f };
            d.Mass = mass[i]; d.EyeRelief = relief[i];
            // hip: lower-right and only slightly further than the aiming position, so the support hand stays within arm's reach
            d.HipSightOffset = new Vector3(0.105f, -0.12f, relief[i] + 0.05f);
            d.ViewKickBack = kickBack[i]; d.ViewKickPitch = kickPitch[i]; d.ViewKickRoll = kickPitch[i] * 0.45f;
            d.ScopeOverlay = id == "DMR8" || id == "SR3";
            d.Reload = id == "LMG6" ? ReloadStyle.Belt : id == "SG12" ? ReloadStyle.Shells : id == "SR3" ? ReloadStyle.Rounds : ReloadStyle.Magazine;
            d.Cycle = id == "SR3" ? CycleStyle.Bolt : id == "SG12" ? CycleStyle.Pump : CycleStyle.None;
            if (id == "SR3" || id == "SG12")
            {   // traditional stocks: the firing hand wraps the wrist of the stock, not a pistol grip
                d.RightFingers = new Vector3(-0.2f, -0.55f, 0.8f); d.RightPalm = new Vector3(-1f, 0.1f, 0f);
            }
            if (id == "SG12") { d.LeftFingers = new Vector3(0.6f, 0.3f, 0.75f); d.LeftPalm = new Vector3(0.3f, 0.95f, 0f); }
            d.MuzzleFlash = fp != null ? fp.MuzzleFlash : null;
            d.MuzzleSmoke = fp != null ? fp.MuzzleSmoke : null;
            d.ShellEject = fp != null ? fp.ShellEject : null;
            AudioAssets.ApplyWeapon(d, id);
            EditorUtility.SetDirty(d);
            return d;
        }

        // ================================================================== soldiers
        static Avatar AvatarOf(string fbx) => AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<Avatar>().FirstOrDefault();

        static SoldierVisual BuildSoldierPrefab(string avatar, TeamId team, AnimatorController ac, Material mat)
        {
            string fbx = $"{Art}/Characters/Soldiers/{avatar}/{avatar}.fbx";
            var inst = InstantiateUnpacked(fbx);
            if (inst == null) return null;
            inst.name = $"Soldier_{team}_{avatar}";
            var anim = inst.GetComponent<Animator>() ?? inst.AddComponent<Animator>();
            anim.avatar = AvatarOf(fbx);
            anim.runtimeAnimatorController = ac;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            if (anim.avatar == null || !anim.avatar.isHuman) Debug.LogWarning($"{avatar}: Humanoid avatar missing - check the import (ArtImportRules)");
            var smrs = inst.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            foreach (var s in smrs)
            {
                s.sharedMaterial = mat;
                s.quality = s.name.EndsWith("_LOD0") ? SkinQuality.Bone4 : s.name.EndsWith("_LOD1") ? SkinQuality.Bone2 : SkinQuality.Bone1;
                s.skinnedMotionVectors = false;
                s.updateWhenOffscreen = false;
                s.shadowCastingMode = s.name.EndsWith("_LOD2") ? ShadowCastingMode.Off : ShadowCastingMode.On;
            }
            var lg = inst.GetComponentInChildren<LODGroup>();
            if (lg == null) lg = inst.AddComponent<LODGroup>();
            var lods = new LOD[3];
            float[] h = { 0.22f, 0.07f, 0.008f };
            for (int l = 0; l < 3; l++) lods[l] = new LOD(h[l], smrs.Where(s => s.name.EndsWith("_LOD" + l)).Cast<Renderer>().ToArray());
            lg.SetLODs(lods); lg.fadeMode = LODFadeMode.None; lg.RecalculateBounds();
            var rig = inst.AddComponent<SoldierAimRig>();
            var holder = new GameObject("WeaponHolder").transform; holder.SetParent(inst.transform, false);
            rig.WeaponHolder = holder;
            rig.GroundMask = ~((1 << ViewmodelLayer) | (1 << 2));
            var vis = inst.AddComponent<SoldierVisual>();
            vis.Animator = anim; vis.Renderers = smrs; vis.AimRig = rig;
            var prefab = PrefabUtility.SaveAsPrefabAsset(inst, $"{Gen}/Soldiers/P_Soldier_{team}_{avatar}.prefab");
            Object.DestroyImmediate(inst);
            return prefab.GetComponent<SoldierVisual>();
        }

        static GameObject BuildRagdollPrefab(string avatar, TeamId team, Material mat)
        {
            string fbx = $"{Art}/Characters/Soldiers/{avatar}/{avatar}.fbx";
            var inst = InstantiateUnpacked(fbx);
            if (inst == null) return null;
            inst.name = $"Ragdoll_{team}_{avatar}";
            foreach (var s in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true)) { s.sharedMaterial = mat; s.updateWhenOffscreen = true; }
            var anim = inst.GetComponent<Animator>() ?? inst.AddComponent<Animator>();
            anim.avatar = AvatarOf(fbx);
            Transform B(HumanBodyBones b) => anim.avatar != null && anim.avatar.isHuman ? anim.GetBoneTransform(b) : null;
            var hips = B(HumanBodyBones.Hips); var spine = B(HumanBodyBones.Chest) ?? B(HumanBodyBones.Spine); var head = B(HumanBodyBones.Head);
            var lua = B(HumanBodyBones.LeftUpperArm); var lla = B(HumanBodyBones.LeftLowerArm); var lh = B(HumanBodyBones.LeftHand);
            var rua = B(HumanBodyBones.RightUpperArm); var rla = B(HumanBodyBones.RightLowerArm); var rh = B(HumanBodyBones.RightHand);
            var lul = B(HumanBodyBones.LeftUpperLeg); var lll = B(HumanBodyBones.LeftLowerLeg); var lf = B(HumanBodyBones.LeftFoot);
            var rul = B(HumanBodyBones.RightUpperLeg); var rll = B(HumanBodyBones.RightLowerLeg); var rf = B(HumanBodyBones.RightFoot);
            var neck = B(HumanBodyBones.Neck);
            if (hips == null || spine == null || head == null || lua == null || lul == null)
            {
                Debug.LogWarning(avatar + ": humanoid bones not found, ragdoll skipped");
                Object.DestroyImmediate(inst);
                return null;
            }
            var rbHips = Body(hips, 14f); CapsuleBetween(hips, lul, rul, 0.12f);
            var rbSpine = Body(spine, 18f); CapsuleTo(spine, neck != null ? neck : head, 0.14f, 1.0f);
            var rbHead = Body(head, 5.5f); var hc = head.gameObject.AddComponent<SphereCollider>(); hc.radius = 0.11f; hc.center = head.InverseTransformPoint(head.position + Vector3.up * 0.08f);
            Joint(spine, rbHips, 20f, 25f); Joint(head, rbSpine, 30f, 30f);
            foreach (var (u, l, e, side) in new[] { (lua, lla, lh, 1f), (rua, rla, rh, -1f) })
            {
                if (u == null || l == null) continue;
                var ru = Body(u, 2.5f); CapsuleTo(u, l, 0.055f, 1f); Joint(u, rbSpine, 70f, 50f);
                var rl = Body(l, 1.8f); CapsuleTo(l, e != null ? e : l, 0.045f, 1.25f); Joint(l, ru, 10f, 80f);
            }
            foreach (var (u, l, f) in new[] { (lul, lll, lf), (rul, rll, rf) })
            {
                if (u == null || l == null) continue;
                var ru = Body(u, 9f); CapsuleTo(u, l, 0.085f, 1f); Joint(u, rbHips, 40f, 35f);
                var rl = Body(l, 5f); CapsuleTo(l, f != null ? f : l, 0.065f, 1.1f); Joint(l, ru, 8f, 70f);
            }
            Object.DestroyImmediate(anim);
            var prefab = PrefabUtility.SaveAsPrefabAsset(inst, $"{Gen}/Soldiers/P_Ragdoll_{team}_{avatar}.prefab");
            Object.DestroyImmediate(inst);
            return prefab;
        }

        static Rigidbody Body(Transform t, float mass)
        {
            var rb = t.gameObject.AddComponent<Rigidbody>();
            rb.mass = mass; rb.isKinematic = true; rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.Discrete;
#if UNITY_6000_0_OR_NEWER
            rb.linearDamping = 0.05f; rb.angularDamping = 0.6f;
#else
            rb.drag = 0.05f; rb.angularDrag = 0.6f;
#endif
            return rb;
        }

        static void CapsuleTo(Transform bone, Transform child, float radius, float lengthScale)
        {
            var c = bone.gameObject.AddComponent<CapsuleCollider>();
            Vector3 d = bone.InverseTransformPoint(child.position);
            if (child == bone || d.magnitude < 0.02f) d = bone.InverseTransformDirection(Vector3.down) * 0.25f;
            d *= lengthScale;
            int axis = Mathf.Abs(d.x) > Mathf.Abs(d.y) ? (Mathf.Abs(d.x) > Mathf.Abs(d.z) ? 0 : 2) : (Mathf.Abs(d.y) > Mathf.Abs(d.z) ? 1 : 2);
            c.direction = axis; c.radius = radius; c.height = d.magnitude + radius; c.center = d * 0.5f;
        }

        static void CapsuleBetween(Transform bone, Transform a, Transform b, float radius)
        {
            var c = bone.gameObject.AddComponent<CapsuleCollider>();
            Vector3 pa = bone.InverseTransformPoint(a.position), pb = bone.InverseTransformPoint(b.position), d = pb - pa;
            int axis = Mathf.Abs(d.x) > Mathf.Abs(d.y) ? (Mathf.Abs(d.x) > Mathf.Abs(d.z) ? 0 : 2) : (Mathf.Abs(d.y) > Mathf.Abs(d.z) ? 1 : 2);
            c.direction = axis; c.radius = radius; c.height = d.magnitude + radius * 2f; c.center = (pa + pb) * 0.5f;
        }

        static void Joint(Transform t, Rigidbody parent, float swing, float twist)
        {
            var j = t.gameObject.AddComponent<CharacterJoint>();
            j.connectedBody = parent;
            Vector3 axis = t.childCount > 0 ? t.InverseTransformPoint(t.GetChild(0).position).normalized : Vector3.up;
            if (axis.sqrMagnitude < 0.5f) axis = Vector3.up;
            j.axis = axis;
            j.swingAxis = Vector3.Cross(axis, Mathf.Abs(Vector3.Dot(axis, Vector3.forward)) > 0.9f ? Vector3.right : Vector3.forward).normalized;
            j.lowTwistLimit = new SoftJointLimit { limit = -twist };
            j.highTwistLimit = new SoftJointLimit { limit = twist * 0.5f };
            j.swing1Limit = new SoftJointLimit { limit = swing };
            j.swing2Limit = new SoftJointLimit { limit = swing * 0.7f };
            j.enableProjection = true;
        }

        static GameObject BuildArmsPrefab(Material mat)
        {
            var inst = InstantiateUnpacked($"{Art}/Characters/FPArms/FP_Arms.fbx");
            if (inst == null) return null;
            inst.name = "FP_Arms";
            foreach (var s in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                s.sharedMaterial = mat; s.updateWhenOffscreen = true; s.shadowCastingMode = ShadowCastingMode.Off; s.quality = SkinQuality.Bone4;
            }
            var anim = inst.GetComponent<Animator>();
            if (anim != null) Object.DestroyImmediate(anim);
            var prefab = PrefabUtility.SaveAsPrefabAsset(inst, $"{Gen}/Soldiers/P_FP_Arms.prefab");
            Object.DestroyImmediate(inst);
            return prefab;
        }

        static GameObject BuildMedicalProp()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "BandageRoll";
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.localScale = new Vector3(0.055f, 0.03f, 0.055f);
            var m = LitMaterial($"{Gen}/Materials/M_Bandage.mat", null, null, null, false, new Color(0.86f, 0.84f, 0.78f));
            m.SetFloat("_Smoothness", 0.15f);
            go.GetComponent<Renderer>().sharedMaterial = m;
            go.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, $"{Gen}/Effects/P_BandageRoll.prefab");
            Object.DestroyImmediate(go);
            return prefab;
        }

        // ================================================================== effects
        static EffectSet BuildEffects()
        {
            string t = $"{Art}/Effects/Textures";
            var fx = new EffectSet();
            var flash = ParticleMaterial("M_FX_MuzzleFlash", Tex($"{t}/FX_MuzzleFlash.png"), true);
            var smoke = ParticleMaterial("M_FX_Smoke", Tex($"{t}/FX_Smoke.png"), false);
            var dust = ParticleMaterial("M_FX_Dust", Tex($"{t}/FX_Dust.png"), false);
            var spark = ParticleMaterial("M_FX_Spark", Tex($"{t}/FX_Spark.png"), true);
            var blood = ParticleMaterial("M_FX_Blood", Tex($"{t}/FX_BloodSpray.png"), false);
            var water = ParticleMaterial("M_FX_Water", Tex($"{t}/FX_Water.png"), false);
            var brass = LitMaterial($"{Gen}/Materials/M_Brass.mat", null, null, null, false, new Color(0.78f, 0.56f, 0.22f));
            brass.SetFloat("_Metallic", 1f); brass.SetFloat("_Smoothness", 0.7f);
            var shellMesh = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");

            fx.MuzzleFlash = SavePs("FX_MuzzleFlash", flash, p =>
            {
                var m = p.main; m.duration = 0.05f; m.loop = false; m.startLifetime = new ParticleSystem.MinMaxCurve(0.03f, 0.05f);
                m.startSpeed = 0f; m.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.24f); m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                m.simulationSpace = ParticleSystemSimulationSpace.Local; m.maxParticles = 6;
                Burst(p, 3); NoShape(p);
            });
            fx.MuzzleFlashFar = SavePs("FX_MuzzleFlashFar", flash, p =>
            {
                var m = p.main; m.duration = 0.06f; m.loop = false; m.startLifetime = 0.05f; m.startSpeed = 0f;
                m.startSize = new ParticleSystem.MinMaxCurve(0.5f, 0.8f); m.maxParticles = 2; Burst(p, 1); NoShape(p);
            });
            fx.MuzzleSmoke = SavePs("FX_MuzzleSmoke", smoke, p =>
            {
                var m = p.main; m.duration = 0.2f; m.loop = false; m.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
                m.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.6f); m.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.14f);
                m.startColor = new Color(1f, 1f, 1f, 0.35f); m.gravityModifier = -0.04f; m.simulationSpace = ParticleSystemSimulationSpace.World; m.maxParticles = 30;
                Burst(p, 4); Cone(p, 10f, 0.01f); GrowAndFade(p, 4f);
            });
            fx.ShellEject = SavePs("FX_ShellEject", brass, p =>
            {
                var m = p.main; m.duration = 0.1f; m.loop = false; m.startLifetime = 1.2f; m.startSpeed = new ParticleSystem.MinMaxCurve(1.8f, 2.6f);
                m.startSize3D = true; m.startSizeX = 0.009f; m.startSizeY = 0.022f; m.startSizeZ = 0.009f;
                m.startRotation3D = true; m.gravityModifier = 1f; m.simulationSpace = ParticleSystemSimulationSpace.World; m.maxParticles = 12;
                Burst(p, 1); Cone(p, 15f, 0.002f);
                var sh = p.shape; sh.rotation = new Vector3(0f, 90f, 0f);
                var rot = p.rotationOverLifetime; rot.enabled = true; rot.separateAxes = true; rot.x = new ParticleSystem.MinMaxCurve(8f, 20f); rot.z = new ParticleSystem.MinMaxCurve(5f, 15f);
                var r = p.GetComponent<ParticleSystemRenderer>(); r.renderMode = ParticleSystemRenderMode.Mesh; r.mesh = shellMesh; r.shadowCastingMode = ShadowCastingMode.Off;
            });
            fx.BloodSpray = SavePs("FX_BloodSpray", blood, p =>
            {
                var m = p.main; m.duration = 0.2f; m.loop = false; m.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.6f);
                m.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 4.5f); m.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.14f);
                m.gravityModifier = 0.9f; m.simulationSpace = ParticleSystemSimulationSpace.World; m.maxParticles = 40;
                Burst(p, 14); Cone(p, 22f, 0.02f); GrowAndFade(p, 1.4f);
            });
            fx.BloodMist = SavePs("FX_BloodMist", blood, p =>
            {
                var m = p.main; m.duration = 0.2f; m.loop = false; m.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.7f);
                m.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 1.2f); m.startSize = new ParticleSystem.MinMaxCurve(0.15f, 0.35f);
                m.startColor = new Color(1f, 1f, 1f, 0.5f); m.simulationSpace = ParticleSystemSimulationSpace.World; m.maxParticles = 10;
                Burst(p, 3); Cone(p, 35f, 0.05f); GrowAndFade(p, 2.5f);
            });
            fx.Dust = SavePs("FX_ImpactDust", dust, p =>
            {
                var m = p.main; m.duration = 0.2f; m.loop = false; m.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.4f);
                m.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 2.2f); m.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.35f);
                m.gravityModifier = 0.15f; m.simulationSpace = ParticleSystemSimulationSpace.World; m.maxParticles = 30;
                Burst(p, 6); Cone(p, 30f, 0.03f); GrowAndFade(p, 3f);
            });
            fx.Sparks = SavePs("FX_ImpactSparks", spark, p =>
            {
                var m = p.main; m.duration = 0.1f; m.loop = false; m.startLifetime = new ParticleSystem.MinMaxCurve(0.08f, 0.25f);
                m.startSpeed = new ParticleSystem.MinMaxCurve(3f, 9f); m.startSize = new ParticleSystem.MinMaxCurve(0.01f, 0.03f);
                m.gravityModifier = 1f; m.simulationSpace = ParticleSystemSimulationSpace.World; m.maxParticles = 30;
                Burst(p, 10); Cone(p, 40f, 0.01f);
                var r = p.GetComponent<ParticleSystemRenderer>(); r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = 0.04f; r.lengthScale = 1f;
            });
            fx.WoodChips = SavePs("FX_ImpactWood", dust, p =>
            {
                var m = p.main; m.duration = 0.1f; m.loop = false; m.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.9f);
                m.startSpeed = new ParticleSystem.MinMaxCurve(1f, 3.5f); m.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.06f);
                m.startColor = new Color(0.45f, 0.32f, 0.2f, 1f); m.gravityModifier = 1f; m.simulationSpace = ParticleSystemSimulationSpace.World; m.maxParticles = 20;
                Burst(p, 8); Cone(p, 35f, 0.02f);
            });
            fx.Water = SavePs("FX_ImpactWater", water, p =>
            {
                var m = p.main; m.duration = 0.1f; m.loop = false; m.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.8f);
                m.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 3.5f); m.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.15f);
                m.gravityModifier = 1.2f; m.simulationSpace = ParticleSystemSimulationSpace.World; m.maxParticles = 30;
                Burst(p, 12); Cone(p, 12f, 0.03f);
            });
            fx.BloodDecal = TransparentLit($"{Gen}/Effects/M_Decal_Blood.mat", Tex($"{t}/Decal_Blood0.png"), Color.white, 0.55f);
            fx.BloodPool = TransparentLit($"{Gen}/Effects/M_Decal_BloodPool.mat", Tex($"{t}/Decal_BloodPool.png"), Color.white, 0.75f);
            fx.HoleConcrete = TransparentLit($"{Gen}/Effects/M_Decal_HoleConcrete.mat", Tex($"{t}/Decal_HoleConcrete.png"), Color.white, 0.2f);
            fx.HoleWood = TransparentLit($"{Gen}/Effects/M_Decal_HoleWood.mat", Tex($"{t}/Decal_HoleWood.png"), Color.white, 0.2f);
            fx.HoleMetal = TransparentLit($"{Gen}/Effects/M_Decal_HoleMetal.mat", Tex($"{t}/Decal_HoleMetal.png"), Color.white, 0.6f);
            fx.HoleEarth = TransparentLit($"{Gen}/Effects/M_Decal_HoleEarth.mat", Tex($"{t}/Decal_HoleEarth.png"), Color.white, 0.1f);
            // tracer
            var tracerGo = new GameObject("FX_Tracer");
            var lr = tracerGo.AddComponent<LineRenderer>();
            lr.positionCount = 2; lr.useWorldSpace = true; lr.startWidth = 0.025f; lr.endWidth = 0.008f;
            lr.sharedMaterial = ParticleMaterial("M_FX_Tracer", Tex($"{t}/FX_Spark.png"), true);
            lr.startColor = new Color(1f, 0.85f, 0.5f, 0.9f); lr.endColor = new Color(1f, 0.6f, 0.3f, 0.0f);
            lr.shadowCastingMode = ShadowCastingMode.Off; lr.receiveShadows = false;
            fx.Tracer = PrefabUtility.SaveAsPrefabAsset(tracerGo, $"{Gen}/Effects/FX_Tracer.prefab").GetComponent<LineRenderer>();
            Object.DestroyImmediate(tracerGo);
            return fx;
        }

        static ParticleSystem SavePs(string name, Material mat, System.Action<ParticleSystem> setup)
        {
            var go = new GameObject(name);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main; main.playOnAwake = false; main.loop = false;
            var em = ps.emission; em.rateOverTime = 0f;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat; r.renderMode = ParticleSystemRenderMode.Billboard; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            setup(ps);
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, $"{Gen}/Effects/{name}.prefab");
            Object.DestroyImmediate(go);
            return prefab.GetComponent<ParticleSystem>();
        }

        static void Burst(ParticleSystem p, int n) { var e = p.emission; e.enabled = true; e.rateOverTime = 0f; e.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)n) }); }
        static void NoShape(ParticleSystem p) { var s = p.shape; s.enabled = false; }
        static void Cone(ParticleSystem p, float angle, float radius) { var s = p.shape; s.enabled = true; s.shapeType = ParticleSystemShapeType.Cone; s.angle = angle; s.radius = radius; }

        static void GrowAndFade(ParticleSystem p, float grow)
        {
            var sz = p.sizeOverLifetime; sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, grow));
            var col = p.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.6f, 0.4f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(g);
        }

        public static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            if (a != null) return a;
            a = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(a, path);
            return a;
        }
    }
}
