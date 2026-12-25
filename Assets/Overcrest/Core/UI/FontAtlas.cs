using System;
using System.Collections.Generic;
using System.Globalization;

namespace Overcrest.Core
{
    public enum Face { Text, Bold, Digits }

    public struct Glyph { public float U0, V0, U1, V1, X, Top, W, H, Advance; public bool Drawn; }

    /// <summary>Metrics of the distance field atlas (Resources/UI/Font, built by Tools/Assets/font.cjs). Sizes are in em.</summary>
    public sealed class FontAtlas
    {
        public sealed class FaceData
        {
            /// <summary>Atlas pixels per em and the distance range around an edge in atlas pixels.</summary>
            public float Em, Spread, Cap;
            public readonly Dictionary<int, Glyph> Glyphs = new Dictionary<int, Glyph>();
            public readonly Dictionary<int, float> Kern = new Dictionary<int, float>();
            /// <summary>Widest digit: numbers are set on a fixed grid so that a running clock does not shiver.</summary>
            public float Digit;
        }

        public readonly FaceData[] Faces = { new FaceData(), new FaceData(), new FaceData() };
        public readonly Dictionary<string, Glyph> Icons = new Dictionary<string, Glyph>();
        public float IconEm = 64, IconSpread = 7;

        public FontAtlas(string metrics)
        {
            float w = 1, h = 1; FaceData f = Faces[0]; Func<string, float> N = s => float.Parse(s, CultureInfo.InvariantCulture);
            foreach (string line in metrics.Split('\n'))
            {
                var p = line.Trim().Split(' '); if (p.Length < 2) continue;
                switch (p[0])
                {
                    case "atlas": w = N(p[1]); h = N(p[2]); break;
                    case "face": if (p[1] == "icon") { IconEm = N(p[2]); IconSpread = N(p[3]); } else { f = Faces[p[1] == "text" ? 0 : p[1] == "bold" ? 1 : 2]; f.Em = N(p[2]); f.Spread = N(p[3]); f.Cap = N(p[4]); } break;
                    case "glyph":
                    {
                        var g = Rect(N(p[2]), N(p[3]), N(p[4]), N(p[5]), w, h); g.X = N(p[6]); g.Top = N(p[7]); g.W = N(p[4]) / f.Em; g.H = N(p[5]) / f.Em; g.Advance = N(p[8]); g.Drawn = N(p[4]) > 0; int c = int.Parse(p[1]); f.Glyphs[c] = g; if (c >= '0' && c <= '9') f.Digit = Math.Max(f.Digit, g.Advance); break;
                    }
                    case "kern": f.Kern[int.Parse(p[1]) << 16 | int.Parse(p[2])] = N(p[3]); break;
                    case "icon": { var g = Rect(N(p[2]), N(p[3]), N(p[4]), N(p[5]), w, h); g.W = N(p[4]) / IconEm; g.H = N(p[5]) / IconEm; g.Drawn = true; Icons[p[1]] = g; break; }
                }
            }
        }

        private static Glyph Rect(float x, float y, float gw, float gh, float w, float h) { return new Glyph { U0 = x / w, U1 = (x + gw) / w, V1 = 1 - y / h, V0 = 1 - (y + gh) / h }; }
    }
}
