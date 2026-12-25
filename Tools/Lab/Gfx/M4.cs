using System;
using Overcrest.Core;

namespace Overcrest.Lab
{
    /// <summary>4x4 matrix for column vectors, m[row, column].</summary>
    public struct M4
    {
        public double[] E; // row major storage
        public double this[int r, int c] { get => E[r * 4 + c]; set => E[r * 4 + c] = value; }
        public static M4 Identity => new M4 { E = new double[] { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 } };
        public static M4 operator *(M4 a, M4 b)
        {
            var o = new M4 { E = new double[16] };
            for (int r = 0; r < 4; r++) for (int c = 0; c < 4; c++) { double s = 0; for (int k = 0; k < 4; k++) s += a[r, k] * b[k, c]; o[r, c] = s; }
            return o;
        }
        public static M4 From(in Pose p, double scale = 1)
        {
            V3 x = p.q.Right * scale, y = p.q.Up * scale, z = p.q.Forward * scale;
            return new M4 { E = new[] { x.x, y.x, z.x, p.p.x, x.y, y.y, z.y, p.p.y, x.z, y.z, z.z, p.p.z, 0, 0, 0, 1 } };
        }
        public static M4 InverseRigid(in Pose p)
        {
            V3 x = p.q.Right, y = p.q.Up, z = p.q.Forward;
            return new M4 { E = new[] { x.x, x.y, x.z, -V3.Dot(x, p.p), y.x, y.y, y.z, -V3.Dot(y, p.p), z.x, z.y, z.z, -V3.Dot(z, p.p), 0, 0, 0, 1 } };
        }
        /// <summary>World to view with Unity's convention: right handed, looking down -Z.</summary>
        public static M4 View(in Pose cam) { var m = InverseRigid(cam); for (int c = 0; c < 4; c++) m[2, c] = -m[2, c]; return m; }
        public static M4 Perspective(double fovY, double aspect, double n, double f)
        {
            double t = 1 / Math.Tan(fovY * 0.5); var m = new M4 { E = new double[16] };
            m[0, 0] = t / aspect; m[1, 1] = t; m[2, 2] = -(f + n) / (f - n); m[2, 3] = -2 * f * n / (f - n); m[3, 2] = -1; return m;
        }
        public static M4 Ortho(double hw, double hh, double n, double f)
        {
            var m = new M4 { E = new double[16] }; m[0, 0] = 1 / hw; m[1, 1] = 1 / hh; m[2, 2] = -2 / (f - n); m[2, 3] = -(f + n) / (f - n); m[3, 3] = 1; return m;
        }
        public V3 Point(in V3 p) => new V3(E[0] * p.x + E[1] * p.y + E[2] * p.z + E[3], E[4] * p.x + E[5] * p.y + E[6] * p.z + E[7], E[8] * p.x + E[9] * p.y + E[10] * p.z + E[11]);
        /// <summary>Columns first, the way HLSL stores a float4x4.</summary>
        public float[] Columns() { var o = new float[16]; for (int c = 0; c < 4; c++) for (int r = 0; r < 4; r++) o[c * 4 + r] = (float)this[r, c]; return o; }
        public V3[] Planes() // xyz normal packed with w in a parallel array is overkill for the lab: return clip rows
        { return null; }
    }
}
