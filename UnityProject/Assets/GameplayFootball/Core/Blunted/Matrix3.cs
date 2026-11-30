// Port of blunted2/src/base/math/matrix3.{hpp,cpp}
// Original: written by bastiaan konings schuiling 2008 - 2014, public domain.
//
// "column major, row minor matrix" (comment from the original).
// Stored as 9 separate fields (NOT a float[]): an array inside a struct would be shared
// between copies, breaking C++ value semantics.

using System;

namespace GameplayFootball.Blunted
{
    [Serializable]
    public struct Matrix3
    {
        public float m0, m1, m2, m3, m4, m5, m6, m7, m8;

        public static readonly Matrix3 ZERO = new Matrix3(0, 0, 0, 0, 0, 0, 0, 0, 0);
        public static readonly Matrix3 IDENTITY = new Matrix3(1, 0, 0, 0, 1, 0, 0, 0, 1);

        public Matrix3(float v1, float v2, float v3, float v4, float v5, float v6, float v7, float v8, float v9)
        {
            m0 = v1; m1 = v2; m2 = v3;
            m3 = v4; m4 = v5; m5 = v6;
            m6 = v7; m7 = v8; m8 = v9;
        }

        public Matrix3(float[] values)
        {
            m0 = values[0]; m1 = values[1]; m2 = values[2];
            m3 = values[3]; m4 = values[4]; m5 = values[5];
            m6 = values[6]; m7 = values[7]; m8 = values[8];
        }

        public float this[int i]
        {
            get
            {
                switch (i)
                {
                    case 0: return m0; case 1: return m1; case 2: return m2;
                    case 3: return m3; case 4: return m4; case 5: return m5;
                    case 6: return m6; case 7: return m7; case 8: return m8;
                    default: throw new IndexOutOfRangeException();
                }
            }
            set
            {
                switch (i)
                {
                    case 0: m0 = value; break; case 1: m1 = value; break; case 2: m2 = value; break;
                    case 3: m3 = value; break; case 4: m4 = value; break; case 5: m5 = value; break;
                    case 6: m6 = value; break; case 7: m7 = value; break; case 8: m8 = value; break;
                    default: throw new IndexOutOfRangeException();
                }
            }
        }

        public static Matrix3 operator *(Matrix3 a, Matrix3 multiplier)
        {
            Matrix3 result = new Matrix3();
            for (int r = 0; r < 3; r++)
            {
                for (int c = 0; c < 3; c++)
                {
                    result[r * 3 + c] =
                        a[r * 3 + 0] * multiplier[0 + c] +
                        a[r * 3 + 1] * multiplier[3 + c] +
                        a[r * 3 + 2] * multiplier[6 + c];
                }
            }
            return result;
        }

        public static Vector3 operator *(Matrix3 a, Vector3 multiplier)
        {
            Vector3 result = new Vector3();
            for (int r = 0; r < 3; r++)
            {
                result[r] =
                    a[r * 3 + 0] * multiplier.x +
                    a[r * 3 + 1] * multiplier.y +
                    a[r * 3 + 2] * multiplier.z;
            }
            return result;
        }

        public void Transpose()
        {
            Matrix3 temp = new Matrix3();
            for (int x = 0; x < 3; x++)
            {
                for (int y = 0; y < 3; y++)
                {
                    temp[y + x * 3] = this[x + y * 3];
                }
            }
            this = temp;
        }
    }
}
