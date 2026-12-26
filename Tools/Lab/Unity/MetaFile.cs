using System;
using System.IO;
using System.Text;

namespace Overcrest.Lab.UnityProject
{
    /// <summary>Import settings of an asset, chosen by the kind of file and the naming rules of the project.</summary>
    internal static class MetaFile
    {
        private const string Ending = "  userData: \n  assetBundleName: \n  assetBundleVariant: \n";

        public static string Text(string path, bool folder, string guid)
        {
            string head = "fileFormatVersion: 2\nguid: " + guid + "\n";
            if (folder) return head + "folderAsset: yes\n" + Importer("DefaultImporter");

            string extension = Path.GetExtension(path).ToLowerInvariant();
            switch (extension)
            {
                case ".cs":
                    return head + Importer("MonoImporter", "  serializedVersion: 2\n  defaultReferences: []\n  executionOrder: 0\n  icon: {instanceID: 0}\n");
                case ".asmdef":
                    return head + Importer("AssemblyDefinitionImporter");
                case ".shader":
                    return head + Importer("ShaderImporter", "  defaultTextures: []\n  nonModifiableTextures: []\n  preprocessorOverride: 0\n");
                case ".hlsl":
                    return head + Importer("ShaderIncludeImporter");
                case ".bytes":
                case ".txt":
                case ".csv":
                case ".json":
                    return head + Importer("TextScriptImporter");
                case ".asset":
                    return head + Importer("NativeFormatImporter", "  mainObjectFileID: 11400000\n");
                case ".unity":
                    return head + Importer("DefaultImporter");
                case ".wav":
                case ".ogg":
                    return head + Sound(Path.GetFileNameWithoutExtension(path));
                case ".png":
                case ".jpg":
                    return head + Texture(path);
                default:
                    throw new InvalidOperationException("no import settings for " + path);
            }
        }

        private static string Importer(string name, string body = "")
        {
            return name + ":\n  externalObjects: {}\n" + body + Ending;
        }

        /// <summary>
        /// Short sounds are unpacked when they are loaded, so they start without delay. Places stay compressed in memory, music
        /// is read from storage while it plays.
        /// </summary>
        private static string Sound(string name)
        {
            const int Unpacked = 0, Compressed = 1, Streamed = 2, Vorbis = 1, Adpcm = 2;

            bool music = name.StartsWith("Music", StringComparison.Ordinal), place = name.StartsWith("Ambience", StringComparison.Ordinal);
            int loading = music ? Streamed : place ? Compressed : Unpacked;
            int format = music || place ? Vorbis : Adpcm;
            string quality = music ? "0.7" : "0.55";
            return "AudioImporter:\n  externalObjects: {}\n  serializedVersion: 6\n  defaultSettings:\n"
                + "    loadType: " + loading + "\n    sampleRateSetting: 0\n    sampleRateOverride: 44100\n    compressionFormat: " + format + "\n    quality: " + quality + "\n    conversionMode: 0\n"
                + "  platformSettingOverrides: {}\n  forceToMono: 0\n  normalize: 0\n  preloadAudioData: 1\n  loadInBackground: " + (music ? 1 : 0) + "\n  ambisonic: 0\n  3D: 0\n" + Ending;
        }

        private static string Texture(string path)
        {
            TextureRules rules = TextureRules.For(path);
            var text = new StringBuilder();
            text.Append("TextureImporter:\n  internalIDToNameTable: []\n  externalObjects: {}\n  serializedVersion: 13\n  mipmaps:\n    mipMapMode: 0\n");
            text.Append("    enableMipMap: ").Append(rules.Mips ? 1 : 0).Append("\n    sRGBTexture: ").Append(rules.Colour ? 1 : 0).Append('\n');
            text.Append("    linearTexture: 0\n    fadeOut: 0\n    borderMipMap: 0\n    mipMapsPreserveCoverage: ").Append(rules.Cutout ? 1 : 0).Append("\n    alphaTestReferenceValue: 0.5\n");
            text.Append("    mipMapFadeDistanceStart: 1\n    mipMapFadeDistanceEnd: 3\n");
            text.Append("  bumpmap:\n    convertToNormalMap: 0\n    externalNormalMap: 0\n    heightScale: 0.25\n    normalMapFilter: 0\n    flipGreenChannel: 0\n");
            text.Append("  isReadable: 0\n  streamingMipmaps: 0\n  streamingMipmapsPriority: 0\n  vTOnly: 0\n  ignoreMipmapLimit: 0\n  grayScaleToAlpha: 0\n");
            text.Append("  generateCubemap: 6\n  cubemapConvolution: 0\n  seamlessCubemap: 0\n  textureFormat: 1\n  maxTextureSize: ").Append(rules.Size).Append('\n');
            text.Append("  textureSettings:\n    serializedVersion: 2\n    filterMode: ").Append(rules.Mips ? 2 : 1).Append("\n    aniso: ").Append(rules.Anisotropy).Append("\n    mipBias: 0\n");
            text.Append("    wrapU: ").Append(rules.WrapU).Append("\n    wrapV: ").Append(rules.WrapV).Append("\n    wrapW: 0\n");
            text.Append("  nPOTScale: 0\n  lightmap: 0\n  compressionQuality: 50\n  spriteMode: 0\n  spriteExtrude: 1\n  spriteMeshType: 1\n  alignment: 0\n");
            text.Append("  spritePivot: {x: 0.5, y: 0.5}\n  spritePixelsToUnits: 100\n  spriteBorder: {x: 0, y: 0, z: 0, w: 0}\n  spriteGenerateFallbackPhysicsShape: 1\n");
            text.Append("  alphaUsage: 1\n  alphaIsTransparency: 0\n  spriteTessellationDetail: -1\n  textureType: 0\n  textureShape: 1\n  singleChannelComponent: 0\n");
            text.Append("  flipbookRows: 1\n  flipbookColumns: 1\n  maxTextureSizeSet: 0\n  compressionQualitySet: 0\n  textureFormatSet: 0\n  ignorePngGamma: 1\n  applyGammaDecoding: 0\n");
            text.Append("  swizzle: 50462976\n  cookieLightType: 0\n  platformSettings:\n");
            Platform(text, "DefaultTexturePlatform", rules, 0);
            Platform(text, "Standalone", rules, rules.Compressed ? 0 : rules.Format);
            Platform(text, "Android", rules, rules.Format);
            Platform(text, "iOS", rules, rules.Format);
            text.Append("  spriteSheet:\n    serializedVersion: 2\n    sprites: []\n    outline: []\n    physicsShape: []\n    bones: []\n    spriteID: \n    internalID: 0\n    vertices: []\n    indices: \n    edges: []\n    weights: []\n    secondaryTextures: []\n    nameFileIdTable: {}\n");
            text.Append("  mipmapLimitGroupName: \n  pSDRemoveMatte: 0\n").Append(Ending);
            return text.ToString();
        }

        private static void Platform(StringBuilder text, string name, TextureRules rules, int format)
        {
            text.Append("  - serializedVersion: 4\n    buildTarget: ").Append(name).Append("\n    maxTextureSize: ").Append(rules.Size).Append("\n    resizeAlgorithm: 0\n");
            text.Append("    textureFormat: ").Append(format > 0 ? format : -1).Append("\n    textureCompression: ").Append(!rules.Compressed ? 0 : rules.Colour ? 1 : 2).Append("\n    compressionQuality: 50\n");
            text.Append("    crunchedCompression: 0\n    allowsAlphaSplitting: 0\n    overridden: ").Append(format > 0 ? 1 : 0).Append("\n    ignorePlatformSupport: 0\n");
            text.Append("    androidETC2FallbackOverride: 0\n    forceMaximumCompressionQuality_BC6H_BC7: 0\n");
        }
    }

    /// <summary>
    /// What a texture is used for, read from its name: "_c" is colour, "_n" holds a surface (slope in red and green, roughness
    /// in blue, height in alpha), so it must not be treated as an ordinary normal map.
    /// </summary>
    internal readonly struct TextureRules
    {
        // Numbers of UnityEditor.TextureImporterFormat and UnityEngine.TextureWrapMode. The blocks are the same as in the phone player.
        private const int Rgba = 4, Grey = 63, Astc4 = 48, Astc5 = 49, Astc6 = 50, Repeat = 0, Clamp = 1;

        public readonly bool Colour, Mips, Cutout;
        public readonly int Size, Format, Anisotropy, WrapU, WrapV;

        private TextureRules(bool colour, int size, int format, int anisotropy = 4, bool mips = true, bool cutout = false, int wrapU = Repeat, int wrapV = Repeat)
        {
            Colour = colour;
            Size = size;
            Format = format;
            Anisotropy = anisotropy;
            Mips = mips;
            Cutout = cutout;
            WrapU = wrapU;
            WrapV = wrapV;
        }

        public bool Compressed
        {
            get { return Format >= Astc4 && Format <= Astc6; }
        }

        public static TextureRules For(string path)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            if (path.Contains("/Icons/")) return new TextureRules(true, 1024, Rgba, 1, mips: false, wrapU: Clamp, wrapV: Clamp);
            if (path.Contains("/Sky/")) return new TextureRules(false, 4096, Astc5, 1, mips: false, wrapV: Clamp);
            switch (name)
            {
                case "Font": return new TextureRules(false, 1024, Grey, 1, mips: false, wrapU: Clamp, wrapV: Clamp);
                case "Noise": return new TextureRules(false, 512, Rgba, 1);
                case "Water_n": return new TextureRules(false, 512, Astc4);
                case "Fx": return new TextureRules(true, 1024, Astc4, 1, wrapU: Clamp, wrapV: Clamp);
                case "Foliage": return new TextureRules(true, 2048, Astc4, cutout: true);
                case "Signs": return new TextureRules(true, 2048, Astc4);
                case "Crowd": return new TextureRules(true, 1024, Astc4, 8);
                case "Decals": return new TextureRules(true, 1024, Astc4);
                case "Skid": return new TextureRules(true, 256, Astc4, 8);
            }
            if (name.EndsWith("_c", StringComparison.Ordinal)) return new TextureRules(true, 1024, Astc6, 6);
            if (name.EndsWith("_n", StringComparison.Ordinal)) return new TextureRules(false, 1024, Astc5);
            throw new InvalidOperationException("no rule for the texture " + path);
        }
    }
}
