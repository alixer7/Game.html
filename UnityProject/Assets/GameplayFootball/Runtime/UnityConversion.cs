// Blunted (original game space) <-> UnityEngine types. See Core/Utils/AxisConversion.cs for the maths.

using GameplayFootball.Utils;
using BVector3 = GameplayFootball.Blunted.Vector3;
using BQuaternion = GameplayFootball.Blunted.Quaternion;

namespace GameplayFootball.Runtime
{
    public static class UnityConversion
    {
        public static UnityEngine.Vector3 ToUnity(this BVector3 v)
        {
            BVector3 u = AxisConversion.ToUnityAxes(v);
            return new UnityEngine.Vector3(u.x, u.y, u.z);
        }

        public static UnityEngine.Quaternion ToUnity(this BQuaternion q)
        {
            BQuaternion u = AxisConversion.ToUnityAxes(q);
            return new UnityEngine.Quaternion(u.x, u.y, u.z, u.w);
        }

        public static BVector3 ToGame(this UnityEngine.Vector3 v)
        {
            return AxisConversion.FromUnityAxes(new BVector3(v.x, v.y, v.z));
        }

        public static BQuaternion ToGame(this UnityEngine.Quaternion q)
        {
            return AxisConversion.FromUnityAxes(new BQuaternion(q.x, q.y, q.z, q.w));
        }
    }
}
