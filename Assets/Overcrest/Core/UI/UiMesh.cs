using System;

namespace Overcrest.Core
{
    /// <summary>Colour with alpha, kept in sRGB; the shader converts it.</summary>
    public struct Ink
    {
        public float r, g, b, a;
        public Ink(float r, float g, float b, float a = 1) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public static Ink Hex(uint c, double alpha = 1) { return new Ink(((c >> 16) & 255) / 255f, ((c >> 8) & 255) / 255f, (c & 255) / 255f, (float)alpha); }
        public Ink Fade(double k) { return new Ink(r, g, b, (float)(a * k)); }
        public static Ink Lerp(Ink x, Ink y, double t) { float k = (float)DM.Clamp01(t); return new Ink(x.r + (y.r - x.r) * k, x.g + (y.g - x.g) * k, x.b + (y.b - x.b) * k, x.a + (y.a - x.a) * k); }
        public static readonly Ink White = new Ink(1, 1, 1), Black = new Ink(0, 0, 0), Clear = new Ink(0, 0, 0, 0);
    }

    /// <summary>
    /// All interface geometry of one frame. Every quad carries what the shader needs to draw a crisp shape at any
    /// resolution: A = local position and half size (or texture place), B = radius, border, softness, mode, C = colour.
    /// </summary>
    public sealed class UiMesh
    {
        public F3[] Pos = new F3[2048]; public F4[] A = new F4[2048], B = new F4[2048], C = new F4[2048]; public int[] Idx = new int[3072];
        public int Verts, Count;

        public void Clear() { Verts = 0; Count = 0; }

        public void Reserve(int quads)
        {
            int v = Verts + quads * 4, i = Count + quads * 6;
            if (v > Pos.Length) { int n = Math.Max(v, Pos.Length * 2); Array.Resize(ref Pos, n); Array.Resize(ref A, n); Array.Resize(ref B, n); Array.Resize(ref C, n); }
            if (i > Idx.Length) Array.Resize(ref Idx, Math.Max(i, Idx.Length * 2));
        }

        public void Vert(double x, double y, F4 a, F4 b, Ink c) { int i = Verts++; Pos[i] = new F3((float)x, (float)y, 0); A[i] = a; B[i] = b; C[i] = new F4(c.r, c.g, c.b, c.a); }
        /// <summary>Indices for the four vertices written last: bottom left, top left, top right, bottom right.</summary>
        public void Quad() { int v = Verts - 4, i = Count; Idx[i] = v; Idx[i + 1] = v + 1; Idx[i + 2] = v + 2; Idx[i + 3] = v; Idx[i + 4] = v + 2; Idx[i + 5] = v + 3; Count += 6; }
    }
}
