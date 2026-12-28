using System;
using Overcrest.Core;

namespace Overcrest.Phone
{
    /// <summary>4x4 matrices as sixteen doubles, row by row, written in place so that a frame makes no garbage.</summary>
    internal static class Matrix
    {
        public static void Multiply(double[] a, double[] b, double[] r)
        {
            for (int i = 0; i < 4; i++)
                for (int j = 0; j < 4; j++)
                    r[i * 4 + j] = a[i * 4] * b[j] + a[i * 4 + 1] * b[4 + j] + a[i * 4 + 2] * b[8 + j] + a[i * 4 + 3] * b[12 + j];
        }

        /// <summary>Object to world.</summary>
        public static void Place(in Pose p, double scale, double[] r)
        {
            V3 x = p.q.Right * scale, y = p.q.Up * scale, z = p.q.Forward * scale;
            r[0] = x.x; r[1] = y.x; r[2] = z.x; r[3] = p.p.x;
            r[4] = x.y; r[5] = y.y; r[6] = z.y; r[7] = p.p.y;
            r[8] = x.z; r[9] = y.z; r[10] = z.z; r[11] = p.p.z;
            r[12] = r[13] = r[14] = 0; r[15] = 1;
        }

        /// <summary>World to object.</summary>
        public static void Unplace(in Pose p, double scale, double[] r)
        {
            Row(p.q.Right * (1 / scale), p.p, r, 0);
            Row(p.q.Up * (1 / scale), p.p, r, 4);
            Row(p.q.Forward * (1 / scale), p.p, r, 8);
            r[12] = r[13] = r[14] = 0; r[15] = 1;
        }

        /// <summary>World to a camera that looks along -z.</summary>
        public static void View(in Pose p, double[] r)
        {
            Row(p.q.Right, p.p, r, 0);
            Row(p.q.Up, p.p, r, 4);
            Row(-p.q.Forward, p.p, r, 8);
            r[12] = r[13] = r[14] = 0; r[15] = 1;
        }

        private static void Row(in V3 axis, in V3 origin, double[] r, int at)
        {
            r[at] = axis.x; r[at + 1] = axis.y; r[at + 2] = axis.z; r[at + 3] = -V3.Dot(axis, origin);
        }

        public static void Perspective(double fovY, double aspect, double near, double far, double[] r)
        {
            Array.Clear(r, 0, 16);
            double f = 1 / DM.Tan(fovY * 0.5);
            r[0] = f / aspect; r[5] = f; r[10] = (far + near) / (near - far); r[11] = 2 * far * near / (near - far); r[14] = -1;
        }

        public static void Orthographic(double halfW, double halfH, double near, double far, double[] r)
        {
            Array.Clear(r, 0, 16);
            r[0] = 1 / halfW; r[5] = 1 / halfH; r[10] = -2 / (far - near); r[11] = -(far + near) / (far - near); r[15] = 1;
        }

        public static void Columns(double[] m, float[] v)
        {
            for (int c = 0; c < 4; c++)
                for (int r = 0; r < 4; r++)
                    v[c * 4 + r] = (float)m[r * 4 + c];
        }
    }

    /// <summary>Six planes to test boxes against.</summary>
    internal struct Frustum
    {
        private readonly float[] _p;

        public Frustum(int unused) { _p = new float[24]; }

        public void From(double[] vp)
        {
            for (int i = 0; i < 6; i++)
            {
                int row = i / 2 * 4;
                double sign = (i & 1) == 0 ? 1 : -1;
                double x = vp[12] + sign * vp[row], y = vp[13] + sign * vp[row + 1], z = vp[14] + sign * vp[row + 2], w = vp[15] + sign * vp[row + 3];
                double l = 1 / Math.Sqrt(x * x + y * y + z * z);
                _p[i * 4] = (float)(x * l); _p[i * 4 + 1] = (float)(y * l); _p[i * 4 + 2] = (float)(z * l); _p[i * 4 + 3] = (float)(w * l);
            }
        }

        /// <summary>Takes the near plane away.</summary>
        public void Open() { _p[16] = _p[17] = _p[18] = 0; _p[19] = 1e9f; }

        public bool Sees(in F3 c, in F3 e)
        {
            float[] p = _p;
            for (int i = 0; i < 24; i += 4)
            {
                float reach = Math.Abs(p[i]) * e.x + Math.Abs(p[i + 1]) * e.y + Math.Abs(p[i + 2]) * e.z;
                if (p[i] * c.x + p[i + 1] * c.y + p[i + 2] * c.z + p[i + 3] < -reach) return false;
            }
            return true;
        }
    }
}
