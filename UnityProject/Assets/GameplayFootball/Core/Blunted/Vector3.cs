// Port of blunted2/src/base/math/vector3.{hpp,cpp}
// Original: written by bastiaan konings schuiling 2008 - 2014, public domain.
//
// Value semantics: C++ Vector3 is a value type, so this is a mutable struct.
// Mutating methods (Normalize, Rotate2D, Set...) only work on variables, never on
// properties/readonly fields (C# would silently mutate a copy). Ported code keeps
// vectors in fields/locals for that reason.
//
// Mapping: coords[0] -> x, coords[1] -> y, coords[2] -> z (an indexer is available too).
// Coordinate system is the ORIGINAL one: Z up, right handed, X along pitch length.

using System;
using System.Globalization;

namespace GameplayFootball.Blunted
{
    [Serializable]
    public struct Vector3 : IEquatable<Vector3>, IComparable<Vector3>
    {
        public float x, y, z;

        public Vector3(float xyz) { x = xyz; y = xyz; z = xyz; }
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }

        // C++ allows implicit construction from a scalar: Vector3 v = 0; GetNormalized(0) ...
        public static implicit operator Vector3(float xyz) { return new Vector3(xyz); }

        public float this[int i]
        {
            get
            {
                switch (i)
                {
                    case 0: return x;
                    case 1: return y;
                    case 2: return z;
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
                    default: throw new IndexOutOfRangeException();
                }
            }
        }

        public void Set(float xyz) { x = xyz; y = xyz; z = xyz; }
        public void Set(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public void Set(Vector3 vec) { x = vec.x; y = vec.y; z = vec.z; }

        // ----- operator overloading

        public static bool operator ==(Vector3 a, Vector3 b) { return a.x == b.x && a.y == b.y && a.z == b.z; }
        public static bool operator !=(Vector3 a, Vector3 b) { return !(a == b); }
        public bool Equals(Vector3 other) { return this == other; }
        public override bool Equals(object obj) { return obj is Vector3 v && this == v; }
        public override int GetHashCode() { return x.GetHashCode() ^ (y.GetHashCode() * 397) ^ (z.GetHashCode() * 7919); }

        /// <summary>C++ `void operator = (const Quaternion &amp;quat)`: the quaternion's forward (0, 0, -1) direction.</summary>
        public static Vector3 FromQuaternion(Quaternion quat)
        {
            // http://www.devmaster.net/forums/showthread.php?t=14097
            Quaternion blah = new Quaternion(0, 0, -1, 0);
            Quaternion result = quat * blah * quat.GetInverse();
            return new Vector3(result.x, result.y, result.z);
        }

        public static Vector3 operator *(Vector3 v, float scalar) { return new Vector3(v.x * scalar, v.y * scalar, v.z * scalar); }
        public static Vector3 operator *(Vector3 v, Vector3 s) { return new Vector3(v.x * s.x, v.y * s.y, v.z * s.z); }

        /// <summary>C++ `Vector3 &amp;operator *= (const Matrix3 &amp;mat)` (row vector times matrix).</summary>
        public static Vector3 operator *(Vector3 v, Matrix3 mat)
        {
            Vector3 tmp;
            tmp.x = v.x * mat.m0 + v.y * mat.m3 + v.z * mat.m6;
            tmp.y = v.x * mat.m1 + v.y * mat.m4 + v.z * mat.m7;
            tmp.z = v.x * mat.m2 + v.y * mat.m5 + v.z * mat.m8;
            return tmp;
        }

        public static Vector3 operator /(Vector3 v, float scalar) { return new Vector3(v.x / scalar, v.y / scalar, v.z / scalar); }
        public static Vector3 operator /(Vector3 v, Vector3 s) { return new Vector3(v.x / s.x, v.y / s.y, v.z / s.z); }

        public static Vector3 operator +(Vector3 a, Vector3 b) { return new Vector3(a.x + b.x, a.y + b.y, a.z + b.z); }
        public static Vector3 operator +(Vector3 a) { return a; }
        public static Vector3 operator +(Vector3 a, float value) { return new Vector3(a.x + value, a.y + value, a.z + value); }
        public static Vector3 operator -(Vector3 a, Vector3 b) { return new Vector3(a.x - b.x, a.y - b.y, a.z - b.z); }
        public static Vector3 operator -(Vector3 a) { return new Vector3(-a.x, -a.y, -a.z); }
        public static Vector3 operator -(Vector3 a, float value) { return new Vector3(a.x - value, a.y - value, a.z - value); }

        /// <summary>C++ operator &lt; (lexicographic), used for std::map keys.</summary>
        public static bool operator <(Vector3 a, Vector3 b)
        {
            if (a.x == b.x)
            {
                if (a.y == b.y)
                {
                    return a.z < b.z;
                }
                else return a.y < b.y;
            }
            else return a.x < b.x;
        }

        public static bool operator >(Vector3 a, Vector3 b) { return b < a; }

        public int CompareTo(Vector3 other)
        {
            if (this < other) return -1;
            if (other < this) return 1;
            return 0;
        }

        // ----- mathematics

        public Vector3 GetCrossProduct(Vector3 fac)
        {
            return new Vector3(y * fac.z - z * fac.y,
                               z * fac.x - x * fac.z,
                               x * fac.y - y * fac.x);
        }

        public float GetDotProduct(Vector3 fac)
        {
            return x * fac.x + y * fac.y + z * fac.z;
        }

        public void ConstructMatrix(ref Matrix3 mat)
        {
            mat.m0 = x;
            mat.m4 = y;
            mat.m8 = z;
        }

        public void FastNormalize()
        {
            // http://www.devmaster.net/forums/showthread.php?t=4460
            float fx = GetDotProduct(this);
            float xhalf = 0.5f * fx;
            int i = BitConverter.SingleToInt32Bits(fx); // get bits for floating value
            i = 0x5f3759df - (i >> 1);                   // give initial guess y0
            fx = BitConverter.Int32BitsToSingle(i);      // convert bits back to float
            fx *= 1.5f - xhalf * fx * fx;                // newton step
            x *= fx;
            y *= fx;
            z *= fx;
        }

        static bool IsNearZero(Vector3 v)
        {
            return Math.Abs(v.x) < 0.000001f && Math.Abs(v.y) < 0.000001f && Math.Abs(v.z) < 0.000001f;
        }

        public void Normalize(Vector3 ifNull)
        {
            if (IsNearZero(this))
            {
                x = ifNull.x;
                y = ifNull.y;
                z = ifNull.z;
            }
            else
            {
                float f = 1.0f / MathF.Sqrt(GetDotProduct(this));
                x *= f;
                y *= f;
                z *= f;
            }
        }

        public void Normalize()
        {
            if (IsNearZero(this))
            {
                Log.Warning("Vector3", "Normalize", "Trying to normalize 0-vector");
            }
            float f = 1.0f / MathF.Sqrt(GetDotProduct(this));
            x *= f;
            y *= f;
            z *= f;
        }

        public void NormalizeTo(float length)
        {
            if (IsNearZero(this)) Log.Warning("Vector3", "NormalizeTo", "Trying to normalize 0-vector");
            float f = length / MathF.Sqrt(GetDotProduct(this));
            x *= f;
            y *= f;
            z *= f;
        }

        public void NormalizeMax(float length)
        {
            if (GetLength() > length)
            {
                Normalize();
                this = this * length;
            }
        }

        public Vector3 GetNormalized(Vector3 ifNull)
        {
            Vector3 tmp = this;
            tmp.Normalize(ifNull);
            return tmp;
        }

        public Vector3 GetNormalized()
        {
            if (IsNearZero(this))
            {
                Log.Warning("Vector3", "GetNormalized", "Trying to normalize 0-vector");
            }
            Vector3 tmp = this;
            tmp.Normalize();
            return tmp;
        }

        public Vector3 GetNormalizedTo(float length)
        {
            if (IsNearZero(this)) Log.Warning("Vector3", "GetNormalizedTo", "Trying to normalize 0-vector");
            Vector3 tmp = this;
            tmp.NormalizeTo(length);
            return tmp;
        }

        public Vector3 GetNormalizedMax(float length)
        {
            if (GetLength() > length) return GetNormalized(0) * length; else return this;
        }

        public float GetDistance(Vector3 fac)
        {
            float v0 = x - fac.x;
            float v1 = y - fac.y;
            float v2 = z - fac.z;

            // premature optimization ;)
            if (v0 == 0.0f && v1 == 0.0f && v2 == 0.0f) return 0.0f;

            // C++: sqrt(pow(v[0], 2) + ...) - pow(float, int) promotes to double in C++11
            float length = (float)Math.Sqrt((double)v0 * v0 + (double)v1 * v1 + (double)v2 * v2);
            if (length < 0.000001) length = 0;
            return length;
        }

        public float GetLength()
        {
            // premature optimization ;)
            if (x == 0.0f && y == 0.0f && z == 0.0f) return 0.0f;
            // C++: sqrt(pow(x, 2) + pow(y, 2) + pow(z, 2)) -> double precision (pow(float, int) promotes)
            float length = (float)Math.Sqrt((double)x * x + (double)y * y + (double)z * z);
            if (length < 0.000001) length = 0;
            return length;
        }

        public float GetSquaredLength()
        {
            return (float)((double)x * x + (double)y * y + (double)z * z);
        }

        public float GetAngle2D()
        {
            float angle = MathF.Atan2(y, x);
            if (angle < 0) angle += 2 * BluntMath.pi;
            return angle;
        }

        /// <summary>both need to be normalized!</summary>
        public float GetAngle2D(Vector3 test)
        {
            float angle = -MathF.Atan2(x * test.y - y * test.x, x * test.x + y * test.y);
            angle = BluntMath.ModulateIntoRange(-BluntMath.pi, BluntMath.pi, angle);
            return angle;
        }

        /// <summary>
        /// Rotates by quat (standard q * v * q^-1, same result as Quaternion * Vector3 up to float rounding:
        /// the operations are ordered differently, which is kept for bit-exactness).
        /// </summary>
        public void Rotate(Quaternion quat)
        {
            // cross product
            float uvx = z * quat.y - y * quat.z;
            float uvy = x * quat.z - z * quat.x;
            float uvz = y * quat.x - x * quat.y;

            // cross product
            float uuvx = uvz * quat.y - uvy * quat.z;
            float uuvy = uvx * quat.z - uvz * quat.x;
            float uuvz = uvy * quat.x - uvx * quat.y;

            uvx *= 2.0f * quat.w;
            uvy *= 2.0f * quat.w;
            uvz *= 2.0f * quat.w;

            uuvx *= 2.0f;
            uuvy *= 2.0f;
            uuvz *= 2.0f;

            x += uvx + uuvx;
            y += uvy + uuvy;
            z += uvz + uuvz;
        }

        public void Rotate2D(float angle)
        {
            float c = MathF.Cos(angle), s = MathF.Sin(angle);
            float nx = (x * c) - (y * s);
            float ny = (y * c) + (x * s);
            x = nx;
            y = ny;
        }

        public Vector3 GetRotated2D(float angle)
        {
            float c = MathF.Cos(angle), s = MathF.Sin(angle);
            Vector3 result;
            result.x = (x * c) - (y * s);
            result.y = (y * c) + (x * s);
            result.z = z;
            return result;
        }

        public Vector3 Get2D()
        {
            return new Vector3(x, y, 0);
        }

        public bool Compare(Vector3 test)
        {
            return test.x == x && test.y == y && test.z == z;
        }

        public Vector3 GetAbsolute()
        {
            return new Vector3(Math.Abs(x), Math.Abs(y), Math.Abs(z));
        }

        public Vector3 EnforceMaximumDeviation(Vector3 deviant, float maxDeviation)
        {
            Vector3 result = this;
            Vector3 difference = deviant - this;
            float differenceDistance = difference.GetLength();
            if (differenceDistance > maxDeviation)
            {
                result += difference.GetNormalized() * (differenceDistance - maxDeviation);
            }
            if (maxDeviation == 0.0f) System.Diagnostics.Debug.Assert(deviant.GetDistance(result) < 0.001f);
            return result;
        }

        public Vector3 GetClamped2D(Vector3 v1, Vector3 v2)
        {
            Vector3 result = this;
            float v1_to_v2 = v2.GetAngle2D(v1);
            int direction = BluntMath.signSide(v1_to_v2);
            float v1_to_this = this.GetAngle2D(v1);
            float v2_to_this = this.GetAngle2D(v2);

            // wrong side! (make 2 cross sections through the virtual circle, one for each
            // parameter, and check if we are on the wrong side of either one)
            if (BluntMath.signSide(v1_to_this) != direction || BluntMath.signSide(v2_to_this) == direction)
            {
                // check to which parameter-vec we are the closest and clamp to that one
                if (Math.Abs(v1_to_this) < Math.Abs(v2_to_this))
                {
                    result = v1;
                }
                else
                {
                    result = v2;
                }
            }
            return result;
        }

        /// <summary>
        /// extrapolates a vector by a direction &amp; a time difference in the future (positive) or in the past (negative)
        /// assume direction vector to be units per sec, assume time to be in milliseconds
        /// </summary>
        public void Extrapolate(Vector3 direction, ulong time)
        {
            this += direction * (float)(time / 1000.0);
        }

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "{0:F6}, {1:F6}, {2:F6}", (double)x, (double)y, (double)z);
        }

        public void Print()
        {
            Console.WriteLine(ToString());
        }
    }
}
