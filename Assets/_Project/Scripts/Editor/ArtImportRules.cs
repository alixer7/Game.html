using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Attrition.EditorTools
{
    /// <summary>
    /// Import settings for everything under Assets/_Project/Art, applied automatically on first import (and on
    /// re-import), so opening the project in Unity yields correctly configured assets without manual steps:
    ///  * soldiers: Humanoid avatar from the baked T-pose, no materials (assigned per team by ArtAssetBuilder),
    ///    4-bone skinning, LOD meshes named *_LODn so Unity builds the LODGroup
    ///  * first-person arms: Generic, no avatar (driven by IK)
    ///  * mocap clips: Humanoid, in-place (root XZ extracted and discarded), facing baked into the pose, frame 0
    ///    (T-pose reference) excluded, loops flagged, mirrored variants for strafes / deaths
    ///  * weapons / props: static, no animation, no materials
    ///  * textures: normal maps, linear masks, ASTC for Android with sizes per category, streaming mip maps
    ///  * audio: Vorbis, mono for 3D effects, streamed ambience
    /// </summary>
    public sealed class ArtImportRules : AssetPostprocessor
    {
        const string ArtRoot = "Assets/_Project/Art/";

        static bool Under(string path, string folder) => path.Replace('\\', '/').Contains("/Art/" + folder + "/");

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(ArtRoot)) return;
            var mi = (ModelImporter)assetImporter;
            mi.materialImportMode = ModelImporterMaterialImportMode.None;
            mi.importBlendShapes = false;
            mi.importVisibility = false;
            mi.importCameras = false;
            mi.importLights = false;
            mi.isReadable = false;
            mi.importNormals = ModelImporterNormals.Import;
            mi.importTangents = ModelImporterTangents.CalculateMikk;
            mi.useFileScale = true;
            mi.globalScale = 1f;
            mi.meshCompression = ModelImporterMeshCompression.Off;
            mi.optimizeMeshPolygons = true;
            mi.optimizeMeshVertices = true;
            mi.addCollider = false;
            if (Under(assetPath, "Characters/Soldiers"))
            {
                mi.animationType = ModelImporterAnimationType.Human;
                mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                mi.importAnimation = false;
                mi.skinWeights = ModelImporterSkinWeights.Standard;
                mi.optimizeGameObjects = false;      // IK, weapon holder and ragdoll need the bone transforms
            }
            else if (Under(assetPath, "Characters/FPArms"))
            {
                mi.animationType = ModelImporterAnimationType.Generic;
                mi.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
                mi.importAnimation = false;
                mi.skinWeights = ModelImporterSkinWeights.Standard;
            }
            else if (Under(assetPath, "Animations"))
            {
                mi.animationType = ModelImporterAnimationType.Human;
                mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                mi.importAnimation = true;
                mi.importConstraints = false;
                mi.animationCompression = ModelImporterAnimationCompression.Optimal;
                mi.animationRotationError = 0.4f;
                mi.animationPositionError = 0.4f;
                mi.resampleCurves = true;
            }
            else
            {
                mi.animationType = ModelImporterAnimationType.None;
                mi.importAnimation = false;
            }
        }

        /// <summary>Clip setup for the soldier mocap. Every file has a T-pose at frame 0 (avatar reference): skip it.</summary>
        void OnPreprocessAnimation()
        {
            if (!assetPath.StartsWith(ArtRoot) || !Under(assetPath, "Animations")) return;
            var mi = (ModelImporter)assetImporter;
            var defaults = mi.defaultClipAnimations;
            if (defaults == null || defaults.Length == 0) return;
            string name = Path.GetFileNameWithoutExtension(assetPath);
            var src = defaults[0];
            bool loop = SoldierClipTable.IsLoop(name);
            var list = new List<ModelImporterClipAnimation> { Make(src, name, loop, false) };
            string mirrored = SoldierClipTable.MirroredName(name);
            if (mirrored != null) list.Add(Make(src, mirrored, loop, true));
            mi.clipAnimations = list.ToArray();
        }

        static ModelImporterClipAnimation Make(ModelImporterClipAnimation src, string name, bool loop, bool mirror)
        {
            return new ModelImporterClipAnimation
            {
                takeName = src.takeName,
                name = name,
                firstFrame = Mathf.Max(src.firstFrame, 1f),
                lastFrame = src.lastFrame,
                loopTime = loop,
                loopPose = loop,
                // facing is baked into every file by the art pipeline (forward = +Z): keep it, do not rotate with the root
                lockRootRotation = true,
                keepOriginalOrientation = true,
                // vertical motion stays in the pose (crouch, prone, jumps, falls)
                lockRootHeightY = true,
                keepOriginalPositionY = true,
                // horizontal motion becomes root motion, which the soldiers never apply -> clips play in place
                lockRootPositionXZ = false,
                keepOriginalPositionXZ = false,
                mirror = mirror,
                wrapMode = loop ? WrapMode.Loop : WrapMode.ClampForever,
            };
        }

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(ArtRoot)) return;
            var ti = (TextureImporter)assetImporter;
            string file = Path.GetFileNameWithoutExtension(assetPath);
            bool normal = file.EndsWith("_Normal") || file.Contains("_nor_gl") || file.Contains("_NormalGL");
            bool mask = file.EndsWith("_MetalSmooth") || file.EndsWith("_Mask") || file.Contains("_Roughness") || file.Contains("_AO") || file.Contains("_arm");
            bool vat = Under(assetPath, "Crowd") && file.StartsWith("VAT_");
            ti.mipmapEnabled = !vat;
            ti.streamingMipmaps = !vat;
            ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.sRGBTexture = !(normal || mask || vat);
            ti.alphaSource = mask ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.FromGrayScale;
            if (!mask) ti.alphaSource = file.Contains("Decal") || file.Contains("Blood") || file.Contains("FX_") ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            ti.alphaIsTransparency = file.Contains("Decal") || file.Contains("Blood") || file.Contains("FX_") || file.Contains("Leaf") || file.Contains("Grass");
            int max = 2048, android = 1024;
            var fmt = TextureImporterFormat.ASTC_6x6;
            if (Under(assetPath, "Characters")) { max = 2048; android = 1024; }
            else if (Under(assetPath, "Weapons")) { max = 2048; android = 1024; fmt = normal ? TextureImporterFormat.ASTC_5x5 : TextureImporterFormat.ASTC_6x6; }
            else if (Under(assetPath, "Environment")) { max = 1024; android = 1024; ti.anisoLevel = 4; }
            else if (Under(assetPath, "Effects")) { max = 512; android = 256; fmt = TextureImporterFormat.ASTC_6x6; ti.wrapMode = TextureWrapMode.Clamp; }
            else if (Under(assetPath, "Sky")) { max = 2048; android = 2048; fmt = TextureImporterFormat.ASTC_HDR_6x6; ti.wrapModeU = TextureWrapMode.Repeat; ti.wrapModeV = TextureWrapMode.Clamp; ti.streamingMipmaps = false; }
            if (vat)
            {
                ti.filterMode = FilterMode.Point;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.npotScale = TextureImporterNPOTScale.None;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.maxTextureSize = 4096;
                ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Android", overridden = true, maxTextureSize = 4096, format = TextureImporterFormat.RGBAHalf });
                return;
            }
            ti.maxTextureSize = max;
            ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings
            {
                name = "Android", overridden = true, maxTextureSize = android, format = fmt, compressionQuality = 50,
            });
        }

        void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith(ArtRoot)) return;
            var ai = (AudioImporter)assetImporter;
            string p = assetPath.Replace('\\', '/');
            bool ambience = p.Contains("/Audio/Ambience/");
            ai.forceToMono = !ambience;
            ai.loadInBackground = ambience;
            var s = ai.defaultSampleSettings;
            s.loadType = ambience ? AudioClipLoadType.Streaming : AudioClipLoadType.DecompressOnLoad;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.quality = ambience ? 0.5f : 0.7f;
            s.sampleRateSetting = AudioSampleRateSetting.OptimizeSampleRate;
            ai.defaultSampleSettings = s;
        }
    }

    /// <summary>Which soldier clips loop and which get a mirrored copy (same file, mirror flag).</summary>
    public static class SoldierClipTable
    {
        static readonly HashSet<string> Loops = new HashSet<string>
        {
            "A_Idle", "A_IdleLook", "A_Walk", "A_WalkFast", "A_Jog", "A_Run", "A_Sprint", "A_WalkInjured", "A_RunInjured",
            "A_CrouchIdle", "A_WalkBack", "A_StrafeLeft", "A_CrouchWalk", "A_CrouchWalkBack", "A_CrouchStrafeRight",
            "A_Ladder", "A_ProneIdle", "A_ProneCrawl",
        };

        public static bool IsLoop(string clip) => Loops.Contains(clip);

        public static string MirroredName(string clip)
        {
            switch (clip)
            {
                case "A_StrafeLeft": return "A_StrafeRight";
                case "A_CrouchStrafeRight": return "A_CrouchStrafeLeft";
                case "A_DeathForward": return "A_DeathForwardMirror";
                case "A_DeathBackward": return "A_DeathBackwardMirror";
                default: return null;
            }
        }
    }
}
