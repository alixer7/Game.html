// The ONLY place where the original coordinate system (Z up, right-handed) meets Unity's
// (Y up, left-handed). Kept in Core (engine-agnostic, unit tested); Runtime copies the components
// into UnityEngine.Vector3/Quaternion.
//
// Swapping Y and Z is a reflection (determinant -1), which is exactly what turns a right-handed
// basis into a left-handed one. A reflection S maps a rotation (axis a, angle t) to (axis S*a, angle -t),
// hence q' = (w, -S*v):
//
//     position:  (x, y, z)     -> (x, z, y)
//     rotation:  (x, y, z, w)  -> (-x, -z, -y, w)
//
// Property (tested): ToUnity(q * v) == ToUnity(q) * ToUnity(v).

using GameplayFootball.Blunted;

namespace GameplayFootball.Utils
{
    public static class AxisConversion
    {
        /// <summary>Original-space position/direction -> Unity axes (components still stored in a Blunted.Vector3).</summary>
        public static Vector3 ToUnityAxes(Vector3 v)
        {
            return new Vector3(v.x, v.z, v.y);
        }

        public static Vector3 FromUnityAxes(Vector3 u)
        {
            return new Vector3(u.x, u.z, u.y);
        }

        /// <summary>Original-space rotation -> Unity axes.</summary>
        public static Quaternion ToUnityAxes(Quaternion q)
        {
            return new Quaternion(-q.x, -q.z, -q.y, q.w);
        }

        public static Quaternion FromUnityAxes(Quaternion u)
        {
            return new Quaternion(-u.x, -u.z, -u.y, u.w);
        }
    }
}
