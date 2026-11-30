// Port of blunted2/src/base/math/quaternion.{hpp,cpp}
// Original: written by bastiaan konings schuiling 2008 - 2014, public domain.
// "most of the formulas derived from ogre3d, lots of credit to the ogre3d crew!"
//
// !!! PORTING PITFALL !!!
// The C++ default constructor produces the IDENTITY quaternion (0, 0, 0, 1).
// A C# struct's default value is (0, 0, 0, 0). Every field, array element or local that
// is default-constructed in C++ MUST be initialised with Quaternion.Identity in C#.
//
// Mapping: elements[0..3] -> x, y, z, w.

using System;
using System.Globalization;

namespace GameplayFootball.Blunted
{
    [Serializable]
    public struct Quaternion
    {
        public float x, y, z, w;

        /// <summary>C++ QUATERNION_IDENTITY</summary>
        public static readonly Quaternion Identity = new Quaternion(0, 0, 0, 1);

        public Quaternion(float x, float y, float z, float w)
        {
            this.x = x; this.y = y; this.z = z; this.w = w;
        }

        public Quaternion(float[] values)
        {
            x = values[0]; y = values[1]; z = values[2]; w = values[3];
        }

        public float this[int i]
        {
            get
            {
                switch (i)
                {
                    case 0: return x;
                    case 1: return y;
                    case 2: return z;
                    case 3: return w;
                    default: throw new IndexOutOfRangeException();
                }
            }
            set
            {
                switch (i)
                {
                    case 0: x = value; break;
                    case 1: y = value; break;
                    case 2: z = value; break;
                    case 3: w = value; break;
                    default: throw new IndexOutOfRangeException();
                }
            }
        }

        public bool IsZero => x == 0 && y == 0 && z == 0 && w == 0;

        public void Set(float x, float y, float z, float w)
        {
            this.x = x; this.y = y; this.z = z; this.w = w;
        }

        public void Set(Quaternion quat)
        {
            x = quat.x; y = quat.y; z = quat.z; w = quat.w;
        }

        public void Set(Matrix3 mat)
        {
            // http://www.euclideanspace.com/maths/geometry/rotations/conversions/matrixToQuaternion/forum.htm
            float n4; // the norm of quaternion multiplied by 4
            Matrix3 tmp = mat;
            float tr = tmp.m0 + tmp.m4 + tmp.m8; // trace of matrix
            if (tr > 0.0f)
            {
                Set(tmp.m7 - tmp.m5, tmp.m2 - tmp.m6, tmp.m3 - tmp.m1, tr + 1.0f);
                n4 = w;
            }
            else if ((tmp.m0 > tmp.m4) && (tmp.m0 > tmp.m8))
            {
                Set(1.0f + tmp.m0 - tmp.m4 - tmp.m8, tmp.m1 + tmp.m3,
                    tmp.m2 + tmp.m6, tmp.m7 - tmp.m5);
                n4 = x;
            }
            else if (tmp.m4 > tmp.m8)
            {
                Set(tmp.m1 + tmp.m3, 1.0f + tmp.m4 - tmp.m0 - tmp.m8,
                    tmp.m5 + tmp.m7, tmp.m2 - tmp.m6);
                n4 = y;
            }
            else
            {
                Set(tmp.m2 + tmp.m6, tmp.m5 + tmp.m7,
                    1.0f + tmp.m8 - tmp.m0 - tmp.m4, tmp.m3 - tmp.m1);
                n4 = z;
            }
            scale(0.5f / MathF.Sqrt(n4));
        }

        /// <summary>C++ `void operator = (const Vector3 &amp;vec)`: orientation looking along vec.</summary>
        public static Quaternion FromVector(Vector3 vec)
        {
            Vector3 zz = vec;
            zz.Normalize();
            Vector3 yy = new Vector3(0, -1, 0);
            Vector3 xx = yy.GetCrossProduct(zz); // x = y cross z
            xx.Normalize();
            yy = zz.GetCrossProduct(xx); // y = z cross x
            Matrix3 mat = new Matrix3(xx.x, xx.y, xx.z,
                                      yy.x, yy.y, yy.z,
                                      zz.x, zz.y, zz.z);
            Quaternion q = Identity;
            q.Set(mat);
            return q;
        }

        // ----- operator overloading

        /// <summary>
        /// FAITHFUL BUG: the original compares fac.elements[0] with elements[1] in the second term.
        /// Preserved on purpose (see PORTING_NOTES.md, "Preserved original bugs").
        /// </summary>
        public static bool operator !=(Quaternion a, Quaternion fac)
        {
            if (fac.x != a.x ||
                fac.x != a.y ||
                fac.z != a.z ||
                fac.w != a.w)
            {
                return true;
            }
            else
            {
                return false;
            }
        }

        /// <summary>Not present in C++; defined as the negation of the (faithful) != so the pair is consistent.</summary>
        public static bool operator ==(Quaternion a, Quaternion b) { return !(a != b); }

        public override bool Equals(object obj)
        {
            return obj is Quaternion q && q.x == x && q.y == y && q.z == z && q.w == w;
        }

        public override int GetHashCode() { return x.GetHashCode() ^ (y.GetHashCode() * 397) ^ (z.GetHashCode() * 7919) ^ (w.GetHashCode() * 104729); }

        public static Quaternion operator *(Quaternion q, float scale)
        {
            return new Quaternion(q.x * scale, q.y * scale, q.z * scale, q.w * scale);
        }

        public static Vector3 operator *(Quaternion q, Vector3 fac)
        {
            // nVidia SDK implementation
            Vector3 qvec = new Vector3(q.x, q.y, q.z);
            Vector3 uv = qvec.GetCrossProduct(fac);
            Vector3 uuv = qvec.GetCrossProduct(uv);
            uv = uv * (2.0f * q.w);
            uuv = uuv * 2.0f;
            return fac + uv + uuv;
        }

        public static Quaternion operator *(Quaternion a, Quaternion fac)
        {
            Quaternion result;
            result.x = a.w * fac.x + a.x * fac.w + a.y * fac.z - a.z * fac.y;
            result.y = a.w * fac.y + a.y * fac.w + a.z * fac.x - a.x * fac.z;
            result.z = a.w * fac.z + a.z * fac.w + a.x * fac.y - a.y * fac.x;
            result.w = a.w * fac.w - a.x * fac.x - a.y * fac.y - a.z * fac.z;
            return result;
        }

        public static Quaternion operator +(Quaternion a, Quaternion q2)
        {
            return new Quaternion(a.x + q2.x, a.y + q2.y, a.z + q2.z, a.w + q2.w);
        }

        public static Quaternion operator -(Quaternion a, Quaternion q2)
        {
            return new Quaternion(a.x - q2.x, a.y - q2.y, a.z - q2.z, a.w - q2.w);
        }

        public static Quaternion operator -(Quaternion a)
        {
            return new Quaternion(-a.x, -a.y, -a.z, -a.w);
        }

        // ----- mathematics

        public Quaternion GetInverse()
        {
            float fnorm = GetMagnitude();
            if (fnorm < 0.000001f)
            {
                return Identity;
            }
            else
            {
                float finvnorm = (float)(1.0 / fnorm);
                return new Quaternion(-x * finvnorm, -y * finvnorm, -z * finvnorm, w * finvnorm);
            }
        }

        public void ConstructMatrix(ref Matrix3 rotation)
        {
            float xx = x * x;
            float xy = x * y;
            float xz = x * z;
            float xw = x * w;

            float yy = y * y;
            float yz = y * z;
            float yw = y * w;

            float zz = z * z;
            float zw = z * w;

            rotation.m0 = 1 - 2 * (yy + zz);
            rotation.m1 = 2 * (xy - zw);
            rotation.m2 = 2 * (xz + yw);

            rotation.m3 = 2 * (xy + zw);
            rotation.m4 = 1 - 2 * (xx + zz);
            rotation.m5 = 2 * (yz - xw);

            rotation.m6 = 2 * (xz - yw);
            rotation.m7 = 2 * (yz + xw);
            rotation.m8 = 1 - 2 * (xx + yy);
        }

        public void GetAngles(out float X, out float Y, out float Z)
        {
            // FAITHFUL: index remap x = 0, y = 2, z = 1
            float ex = x;   // elements[x] (x = 0)
            float ey = z;   // elements[y] (y = 2)
            float ez = y;   // elements[z] (z = 1)
            float ew = w;   // elements[3]

            float singularityTest = ex * ey + ez * ew;
            if (singularityTest > 0.49999 || singularityTest < -0.49999)
            { // north and south pole
                X = 0; Y = 0; Z = 0;
                if (singularityTest > 0)
                {
                    Z = 2 * MathF.Atan2(ex, ez);
                    Y = (float)(BluntMath.pi * 0.5);
                }
                if (singularityTest < 0)
                {
                    Z = -2 * MathF.Atan2(ex, ez);
                    Y = (float)(-BluntMath.pi * 0.5);
                }
                X = 0;
                return;
            }

            float sqx = ex * ex;
            float sqy = ey * ey;
            float sqz = ez * ez;

            Z = MathF.Atan2(2 * ey * ew - 2 * ex * ez, 1 - 2 * sqy - 2 * sqz);
            Y = MathF.Asin(2 * ex * ey + 2 * ez * ew);
            X = MathF.Atan2(2 * ex * ew - 2 * ey * ez, 1 - 2 * sqx - 2 * sqz);
        }

        public void SetAngles(float X, float Y, float Z)
        {
            // http://www.euclideanspace.com/maths/geometry/rotations/conversions/eulerToQuaternion/index.htm
            // assuming the angles are in radians.
            // (Y / 2.0 is a double expression -> double cos/sin, narrowed on assignment)
            float c1 = (float)Math.Cos(Y / 2.0);
            float s1 = (float)Math.Sin(Y / 2.0);
            float c2 = (float)Math.Cos(Z / 2.0);
            float s2 = (float)Math.Sin(Z / 2.0);
            float c3 = (float)Math.Cos(X / 2.0);
            float s3 = (float)Math.Sin(X / 2.0);
            float c1c2 = c1 * c2;
            float s1s2 = s1 * s2;
            w = c1c2 * c3 - s1s2 * s3;
            x = c1c2 * s3 + s1s2 * c3;
            y = s1 * c2 * c3 + c1 * s2 * s3;
            z = c1 * s2 * c3 - s1 * c2 * s3;
        }

        public void GetAngleAxis(out float rfangle, out Vector3 rkaxis)
        {
            // q = cos(A/2)+sin(A/2)*(x*i+y*j+z*k)
            // http://www.euclideanspace.com/maths/geometry/rotations/conversions/quaternionToAngle
            rfangle = 2.0f * MathF.Acos(w);
            double div = MathF.Sqrt(1.0f - w * w);
            rkaxis = new Vector3();
            if (div < 0.000001f)
            {
                rkaxis.x = x;
                rkaxis.y = y;
                rkaxis.z = z;
            }
            else
            {
                rkaxis.x = (float)(x / div);
                rkaxis.y = (float)(y / div);
                rkaxis.z = (float)(z / div);
            }
        }

        public void SetAngleAxis(float rfangle, Vector3 rkaxis)
        {
            // assert: rkaxis[] is unit length
            // q = cos(A/2)+sin(A/2)*(x*i+y*j+z*k)
            float fhalfangle = 0.5f * rfangle;
            float fsin = MathF.Sin(fhalfangle); // C++: sinf
            x = fsin * rkaxis.x;
            y = fsin * rkaxis.y;
            z = fsin * rkaxis.z;
            w = MathF.Cos(fhalfangle); // C++: cosf
        }

        public void conjugate()
        {
            x = -x;
            y = -y;
            z = -z;
        }

        public Quaternion conjugate_get()
        {
            return new Quaternion(-x, -y, -z, w);
        }

        public void scale(float fac)
        {
            x *= fac; y *= fac; z *= fac; w *= fac;
        }

        public float GetMagnitude()
        {
            if (x == 0.0f && y == 0.0f && z == 0.0f && w == 0.0f) return 0.0f;
            float magnitude = MathF.Sqrt(x * x + y * y + z * z + w * w);
            if (magnitude < 0.000001) return 0.0f;
            return magnitude;
        }

        public void Normalize()
        {
            // http://stackoverflow.com/questions/11667783/quaternion-and-normalization
            double qmagsq = x * x + y * y + z * z + w * w; // squared magnitude (float sum, widened)
            if (qmagsq < 0.000001f)
            {
                Set(Identity.x, Identity.y, Identity.z, Identity.w);
            }
            else
            {
                // PLATFORM NOTE: C++ calls unqualified abs(double). With libc++ (Android NDK) and MSVC this is
                // the double overload (= fabs). With libstdc++ (Linux GCC builds) it binds to int abs(int) and
                // truncates. The Android/libc++ behaviour is the one players of this game experience, so we
                // use it here. See PORTING_NOTES.md.
                if (Math.Abs(1.0 - qmagsq) < 2.107342e-08)
                {
                    scale((float)(2.0 / (1.0 + qmagsq)));
                }
                else
                {
                    scale((float)(1.0 / Math.Sqrt(qmagsq)));
                }
            }
        }

        public Quaternion GetNormalized()
        {
            Quaternion tmp = this;
            tmp.Normalize();
            return tmp;
        }

        public float GetDotProduct(Quaternion subject)
        {
            return x * subject.x + y * subject.y + z * subject.z + w * subject.w;
        }

        /// <summary>bias &gt; 1 can extrapolate small angles in a hacky, incorrect way</summary>
        public Quaternion GetLerped(float bias, Quaternion to)
        {
            return (this * (1 - bias) + to * bias).GetNormalized();
        }

        public Quaternion GetSlerped(float bias, Quaternion to)
        {
            // http://www.euclideanspace.com/maths/algebra/realNormedAlgebra/quaternions/slerp/index.htm
            Quaternion qm = Identity;
            Quaternion qb = to;

            // Calculate angle between them.
            double cosHalfTheta = w * qb.w + x * qb.x + y * qb.y + z * qb.z;

            if (cosHalfTheta < 0)
            {
                qb = -qb;
                cosHalfTheta = -cosHalfTheta;
            }

            // if *this=to or *this=-to then theta = 0 and we can return *this
            if (Math.Abs(cosHalfTheta) >= 1.0)
            {
                qm.w = w;
                qm.x = x;
                qm.y = y;
                qm.z = z;
                return qm;
            }

            // Calculate temporary values.
            double halfTheta = Math.Acos(cosHalfTheta);
            double sinHalfTheta = Math.Sqrt(1.0 - cosHalfTheta * cosHalfTheta);

            // if theta = 180 degrees then result is not fully defined
            // we could rotate around any axis normal to *this or to
            if (Math.Abs(sinHalfTheta) < 0.000001f)
            {
                qm.w = (float)(w * 0.5 + qb.w * 0.5);
                qm.x = (float)(x * 0.5 + qb.x * 0.5);
                qm.y = (float)(y * 0.5 + qb.y * 0.5);
                qm.z = (float)(z * 0.5 + qb.z * 0.5);
                return qm;
            }

            double ratioA = Math.Sin((1 - bias) * halfTheta) / sinHalfTheta;
            double ratioB = Math.Sin(bias * halfTheta) / sinHalfTheta;

            //calculate Quaternion.
            qm.w = (float)(w * ratioA + qb.w * ratioB);
            qm.x = (float)(x * ratioA + qb.x * ratioB);
            qm.y = (float)(y * ratioA + qb.y * ratioB);
            qm.z = (float)(z * ratioA + qb.z * ratioB);
            return qm;
        }

        public Quaternion GetRotationTo(Quaternion to)
        {
            // http://stackoverflow.com/questions/8781129/when-i-have-two-orientation-quaternions-how-do-i-find-the-rotation-quaternion-n
            return to * this.GetInverse();
        }

        public Quaternion GetRotationMultipliedBy(float factor)
        {
            Quaternion result = Identity;
            GetAngleAxis(out float angle, out Vector3 axis);
            if (angle > BluntMath.pi) angle -= 2.0f * BluntMath.pi; // range -pi .. pi
            // C++ fmod(float, float) -> fmodf; C# % on float has exactly the same (truncating, exact) semantics
            angle = (angle * factor) % (2.0f * BluntMath.pi); // remove multiples of 2pi
            result.SetAngleAxis(angle, axis);
            return result.GetNormalized();
        }

        public float GetRotationAngle(Quaternion to)
        {
            return 2.0f * MathF.Acos(BluntMath.clamp(this.GetDotProduct(to), -1.0f, 1.0f));
        }

        /// <summary>returns dot product as added bonus! ;)</summary>
        public float MakeSameNeighborhood(Quaternion src)
        {
            float dot = GetDotProduct(src);
            if (dot < 0)
            {
                dot = -dot;
                this = -this;
            }
            return dot;
        }

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "{0:F6}, {1:F6}, {2:F6}, {3:F6}", (double)x, (double)y, (double)z, (double)w);
        }

        public void Print()
        {
            Console.WriteLine(ToString());
        }
    }
}
