using Overcrest.Core;
using UnityEngine;
using Pose = Overcrest.Core.Pose;

namespace Overcrest
{
    /// <summary>The simulation has its own double precision types. These methods turn them into Unity's.</summary>
    internal static class Conversions
    {
        public static Vector3 ToUnity(this V3 v)
        {
            return new Vector3((float)v.x, (float)v.y, (float)v.z);
        }

        public static Vector3 ToUnity(this F3 v)
        {
            return new Vector3(v.x, v.y, v.z);
        }

        public static Vector4 ToUnity(this F4 v)
        {
            return new Vector4(v.x, v.y, v.z, v.w);
        }

        public static Quaternion ToUnity(this Qd q)
        {
            return new Quaternion((float)q.x, (float)q.y, (float)q.z, (float)q.w);
        }

        public static void Place(this Transform transform, in Pose pose)
        {
            transform.SetPositionAndRotation(pose.p.ToUnity(), pose.q.ToUnity());
        }
    }
}
