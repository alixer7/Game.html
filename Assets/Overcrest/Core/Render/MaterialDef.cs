using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    /// <summary>
    /// Engine independent description of a material: which shader, which keyword, which numbers and textures. The Unity
    /// layer turns it into a Material and the lab turns it into GL state, so both draw the same thing.
    /// </summary>
    public sealed class MaterialDef
    {
        public string Name, Shader;
        public string[] Keywords = new string[0];
        public readonly Dictionary<string, F4> Vectors = new Dictionary<string, F4>();
        public readonly Dictionary<string, float> Floats = new Dictionary<string, float>();
        public readonly Dictionary<string, string> Textures = new Dictionary<string, string>();
        public bool CastShadows = true, Transparent;
        /// <summary>Drawing order when the shader's own is not right, -1 otherwise.</summary>
        public int Queue = -1;
        /// <summary>Multiplies the distance at which the renderer drops this material.</summary>
        public float Range = 1;

        public MaterialDef(string name, string shader, params string[] keywords) { Name = name; Shader = shader; Keywords = keywords; }
        public MaterialDef Set(string n, float v) { Floats[n] = v; return this; }
        public MaterialDef Set(string n, float x, float y, float z, float w = 1) { Vectors[n] = new F4(x, y, z, w); return this; }
        public MaterialDef Set(string n, F4 v) { Vectors[n] = v; return this; }
        /// <summary>Colour from an sRGB hex code, stored linear and optionally scaled for HDR.</summary>
        public MaterialDef Hex(string n, uint rgb, float scale = 1, float alpha = 1) { Vectors[n] = Colour(rgb, scale, alpha); return this; }
        public MaterialDef Tex(string n, string path) { Textures[n] = path; return this; }
        public MaterialDef Key(params string[] keywords) { Keywords = keywords; return this; }
        public MaterialDef NoShadow() { CastShadows = false; return this; }
        public MaterialDef Order(int queue) { Queue = queue; return this; }
        public MaterialDef Alpha() { Transparent = true; CastShadows = false; return this; }

        public static float ToLinear(double c) { return (float)(c <= 0.04045 ? c / 12.92 : DM.Pow((c + 0.055) / 1.055, 2.4)); }
        public static F4 Colour(uint rgb, float scale = 1, float alpha = 1)
        {
            return new F4(ToLinear(((rgb >> 16) & 255) / 255.0) * scale, ToLinear(((rgb >> 8) & 255) / 255.0) * scale, ToLinear((rgb & 255) / 255.0) * scale, alpha);
        }
    }

    /// <summary>How a texture file must be read. The lab writes Unity import settings from this list.</summary>
    public struct TextureDef
    {
        public string Path; public bool Srgb, Clamp, Alpha, NoMips; public int MaxSize; public int Aniso;
        public TextureDef(string path, bool srgb, int max = 1024, bool clamp = false, bool alpha = false, bool noMips = false, int aniso = 4) { Path = path; Srgb = srgb; MaxSize = max; Clamp = clamp; Alpha = alpha; NoMips = noMips; Aniso = aniso; }
    }
}
