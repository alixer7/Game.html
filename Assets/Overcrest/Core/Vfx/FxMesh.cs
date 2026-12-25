using System;
using System.Runtime.InteropServices;

namespace Overcrest.Core
{
    /// <summary>Vertex of every effect: place, picture, light. Colour is linear and premultiplied; alpha 0 means purely additive.</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct FxVertex { public F3 P; public F2 Uv; public F4 C; }

    /// <summary>Quads written fresh every frame (four vertices each, fixed index pattern).</summary>
    public sealed class FxMesh
    {
        public readonly FxVertex[] V; public int Quads; public readonly int Max;
        public FxMesh(int maxQuads) { Max = maxQuads; V = new FxVertex[maxQuads * 4]; }
        public void Clear() { Quads = 0; }

        public static int[] Indices(int quads) { var x = new int[quads * 6]; for (int i = 0; i < quads; i++) { x[i * 6] = i * 4; x[i * 6 + 1] = i * 4 + 1; x[i * 6 + 2] = i * 4 + 2; x[i * 6 + 3] = i * 4; x[i * 6 + 4] = i * 4 + 2; x[i * 6 + 5] = i * 4 + 3; } return x; }

        /// <summary>Quad a (u0,v0), b (u0,v1), c (u1,v1), d (u1,v0) with a colour per side.</summary>
        public void Add(in F3 a, in F3 b, in F3 c, in F3 d, float u0, float v0, float u1, float v1, in F4 near, in F4 far)
        {
            if (Quads >= Max) return; int i = Quads++ * 4;
            V[i] = new FxVertex { P = a, Uv = new F2(u0, v0), C = near }; V[i + 1] = new FxVertex { P = b, Uv = new F2(u0, v1), C = far }; V[i + 2] = new FxVertex { P = c, Uv = new F2(u1, v1), C = far }; V[i + 3] = new FxVertex { P = d, Uv = new F2(u1, v0), C = near };
        }

        /// <summary>The same with a sprite tile of the 4 x 4 atlas.</summary>
        public void Tile(in F3 a, in F3 b, in F3 c, in F3 d, int tile, in F4 near, in F4 far) { float u = (tile & 3) * 0.25f, v = 0.75f - (tile >> 2) * 0.25f; const float e = 0.002f; Add(a, b, c, d, u + e, v + e, u + 0.25f - e, v + 0.25f - e, near, far); }
    }

    /// <summary>
    /// Tyre marks. A ring of quads that stay where they were laid until newer ones need the space, across restarts too: the
    /// marks of earlier attempts show the line.
    /// </summary>
    public sealed class Skids
    {
        public const int Max = 2400; public readonly FxMesh Mesh = new FxMesh(Max);
        /// <summary>Quads changed since the engine layer last looked.</summary>
        public int DirtyFrom = -1, DirtyTo;
        private int _next; private readonly F3[] _l = new F3[4], _r = new F3[4]; private readonly V3[] _p = new V3[4]; private readonly float[] _a = new float[4], _run = new float[4]; private readonly bool[] _on = new bool[4];

        public Skids() { Mesh.Quads = Max; }
        public void Lift() { for (int i = 0; i < 4; i++) _on[i] = false; }
        public void Wipe() { Array.Clear(Mesh.V, 0, Mesh.V.Length); DirtyFrom = 0; DirtyTo = Max; Lift(); }

        /// <summary>One wheel, once per tick. strength 0 lifts the pen.</summary>
        public void Wheel(int i, in V3 p, in V3 n, in V3 dir, double width, double strength, bool rut, in F3 colour, double spacing)
        {
            if (strength < 0.03) { _on[i] = false; return; } V3 side = V3.Cross(n, dir); if (side.LengthSq < 0.01) { _on[i] = false; return; } side = side.Normalized * (width * 0.5); V3 q = p + n * 0.014; F3 l = new F3(q - side), r = new F3(q + side); float a = (float)strength;
            if (!_on[i]) { _on[i] = true; _l[i] = l; _r[i] = r; _p[i] = p; _a[i] = 0; return; }
            double d = (p - _p[i]).Length; if (d < spacing) return; if (d > spacing * 5 + 4) { _l[i] = l; _r[i] = r; _p[i] = p; _a[i] = a; return; }
            float v0 = _run[i], v1 = v0 + (float)(d / 1.9); _run[i] = v1 - (float)Math.Floor(v1); float u0 = rut ? 0.505f : 0.005f, u1 = rut ? 0.995f : 0.495f; F4 c0 = new F4(colour.x * _a[i], colour.y * _a[i], colour.z * _a[i], _a[i]), c1 = new F4(colour.x * a, colour.y * a, colour.z * a, a);
            int quads = Mesh.Quads; Mesh.Quads = _next; Mesh.Add(_l[i], l, r, _r[i], u0, v0, u1, v1, c0, c1); Mesh.Quads = quads; if (DirtyFrom < 0 || _next < DirtyFrom) DirtyFrom = _next; DirtyTo = Math.Max(DirtyTo, _next + 1); _next = (_next + 1) % Max; if (_next == 0) { DirtyFrom = 0; DirtyTo = Max; }
            _l[i] = l; _r[i] = r; _p[i] = p; _a[i] = a;
        }
    }

    /// <summary>A ribbon that follows a point: vapour from the wing tips, light from the tail lamps.</summary>
    public sealed class Trail
    {
        private const int N = 40; private readonly V3[] _p = new V3[N]; private readonly float[] _a = new float[N], _t = new float[N]; private int _n; private double _life;
        public Trail(double life) { _life = life; }
        public void Clear() { _n = 0; }

        public void Update(in V3 p, double strength, double dt, double step)
        {
            for (int i = 0; i < _n; i++) _t[i] += (float)dt; while (_n > 0 && _t[_n - 1] > _life) _n--; if (_n > 0 && (_p[0] - p).LengthSq > 900) _n = 0;
            if (_n == 0 || (_p[Math.Min(1, _n - 1)] - p).Length > step || _n == 1) { if (_n == 0 && strength < 0.01) return; int m = Math.Min(_n, N - 1); Array.Copy(_p, 0, _p, 1, m); Array.Copy(_a, 0, _a, 1, m); Array.Copy(_t, 0, _t, 1, m); _n = m + 1; }
            _p[0] = p; _a[0] = (float)strength; _t[0] = 0;
        }

        public void Draw(FxMesh m, in V3 eye, double w0, double w1, in F4 colour, double reach)
        {
            F3 la = default(F3), lb = default(F3); F4 lc = default(F4); bool have = false;
            for (int i = 0; i < _n; i++)
            {
                V3 d = i + 1 < _n ? _p[i] - _p[i + 1] : _p[Math.Max(0, i - 1)] - _p[i]; V3 side = V3.Cross(d, _p[i] - eye); if (side.LengthSq < 1e-9) continue; double k = Math.Min(1 - _t[i] / _life, 1 - (_p[i] - _p[0]).Length / reach); if (k <= 0) { have = false; if (i > 0) break; continue; } side = side.Normalized * DM.Lerp(w1, w0, k) * 0.5; float a = (float)(_a[i] * k * k); F3 x = new F3(_p[i] - side), y = new F3(_p[i] + side); F4 c = new F4(colour.x * a, colour.y * a, colour.z * a, colour.w * a);
                if (have && a + lc.w + lc.x > 0.002) m.Add(la, x, y, lb, 0.505f, 0.375f, 0.745f, 0.376f, lc, c); la = x; lb = y; lc = c; have = true;
            }
        }
    }
}
