// Port of blunted2/src/base/geometry/aabb.{hpp,cpp} (the parts used by the game).
// Original: written by bastiaan konings schuiling 2008 - 2014, public domain.

using System;

namespace GameplayFootball.Blunted
{
    public struct AABB
    {
        public Vector3 minxyz;
        public Vector3 maxxyz;

        // cached values (the C++ "mutable" members); copying a struct copies a still-valid cache
        float radius;
        Vector3 center;
        bool radius_valid;
        bool center_valid;

        public static AABB Empty
        {
            get { AABB a = new AABB(); a.Reset(); return a; }
        }

        /// <summary>operator +=</summary>
        public void Add(AABB add)
        {
            if (minxyz.x > add.minxyz.x) minxyz.x = add.minxyz.x;
            if (minxyz.y > add.minxyz.y) minxyz.y = add.minxyz.y;
            if (minxyz.z > add.minxyz.z) minxyz.z = add.minxyz.z;
            if (maxxyz.x < add.maxxyz.x) maxxyz.x = add.maxxyz.x;
            if (maxxyz.y < add.maxxyz.y) maxxyz.y = add.maxxyz.y;
            if (maxxyz.z < add.maxxyz.z) maxxyz.z = add.maxxyz.z;
            MakeDirty();
        }

        public static AABB operator +(AABB a, Vector3 vec)
        {
            AABB aabb = a;
            aabb.minxyz += vec;
            aabb.maxxyz += vec;
            aabb.MakeDirty();
            return aabb;
        }

        /// <summary>Rotates the 8 corners and takes their bounds (operator * (Quaternion)).</summary>
        public static AABB operator *(AABB a, Quaternion rot)
        {
            Vector3[] vecs =
            {
                new Vector3(a.minxyz.x, a.minxyz.y, a.minxyz.z),
                new Vector3(a.maxxyz.x, a.minxyz.y, a.minxyz.z),
                new Vector3(a.minxyz.x, a.maxxyz.y, a.minxyz.z),
                new Vector3(a.maxxyz.x, a.maxxyz.y, a.minxyz.z),
                new Vector3(a.minxyz.x, a.minxyz.y, a.maxxyz.z),
                new Vector3(a.maxxyz.x, a.minxyz.y, a.maxxyz.z),
                new Vector3(a.minxyz.x, a.maxxyz.y, a.maxxyz.z),
                new Vector3(a.maxxyz.x, a.maxxyz.y, a.maxxyz.z),
            };
            for (int i = 0; i < vecs.Length; i++) vecs[i] = rot * vecs[i];

            AABB aabb = a;
            aabb.Reset();
            for (int i = 0; i < vecs.Length; i++)
            {
                if (vecs[i].x < aabb.minxyz.x) aabb.minxyz.x = vecs[i].x;
                if (vecs[i].x > aabb.maxxyz.x) aabb.maxxyz.x = vecs[i].x;
                if (vecs[i].y < aabb.minxyz.y) aabb.minxyz.y = vecs[i].y;
                if (vecs[i].y > aabb.maxxyz.y) aabb.maxxyz.y = vecs[i].y;
                if (vecs[i].z < aabb.minxyz.z) aabb.minxyz.z = vecs[i].z;
                if (vecs[i].z > aabb.maxxyz.z) aabb.maxxyz.z = vecs[i].z;
            }
            aabb.MakeDirty();
            return aabb;
        }

        public void Reset()
        {
            minxyz.Set(float.MaxValue, float.MaxValue, float.MaxValue);
            maxxyz.Set(-float.MaxValue, -float.MaxValue, -float.MaxValue);
            MakeDirty();
        }

        public void SetMinXYZ(Vector3 min) { minxyz = min; MakeDirty(); }
        public void SetMaxXYZ(Vector3 max) { maxxyz = max; MakeDirty(); }

        public void MakeDirty()
        {
            radius_valid = false;
            center_valid = false;
        }

        public float GetRadius()
        {
            if (!radius_valid)
            {
                float x = maxxyz.x - minxyz.x;
                float y = maxxyz.y - minxyz.y;
                float z = maxxyz.z - minxyz.z;
                // C++: sqrt(pow(x, 2) + pow(y, 2)) -> pow(float, int) promotes to double
                float length = (float)Math.Sqrt((double)x * x + (double)y * y);
                radius = (float)(Math.Sqrt((double)length * length + (double)z * z) / 2.0);
                radius_valid = true;
            }
            return radius;
        }

        public void GetCenter(out Vector3 result)
        {
            if (!center_valid)
            {
                float x = (float)((minxyz.x + maxxyz.x) / 2.0);
                float y = (float)((minxyz.y + maxxyz.y) / 2.0);
                float z = (float)((minxyz.z + maxxyz.z) / 2.0);
                center.Set(x, y, z);
                center_valid = true;
            }
            result = center;
        }

        public bool Intersects(Vector3 center, float radius)
        {
            float s, d = 0;
            for (int i = 0; i < 3; i++)
            {
                if (center[i] < minxyz[i])
                {
                    s = center[i] - minxyz[i];
                    d += s * s;
                }
                else if (center[i] > maxxyz[i])
                {
                    s = center[i] - maxxyz[i];
                    d += s * s;
                }
            }
            return d <= radius * radius;
        }

        public bool Intersects(AABB src)
        {
            return (src.minxyz.x < maxxyz.x &&
                    src.minxyz.y < maxxyz.y &&
                    src.minxyz.z < maxxyz.z) &&
                   (src.maxxyz.x > minxyz.x &&
                    src.maxxyz.y > minxyz.y &&
                    src.maxxyz.z > minxyz.z);
        }
    }
}
