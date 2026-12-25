using System;
using System.Runtime.CompilerServices;

namespace Overcrest.Core
{
    /// <summary>Double precision quaternion with Unity's algebra and handedness.</summary>
    [Serializable]
    public struct Qd
    {
        public double x, y, z, w;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Qd(double x, double y, double z, double w) { this.x = x; this.y = y; this.z = z; this.w = w; }

        public static readonly Qd Identity = new Qd(0, 0, 0, 1);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Qd operator *(in Qd a, in Qd b)
        {
            return new Qd(
                a.w * b.x + a.x * b.w + a.y * b.z - a.z * b.y,
                a.w * b.y + a.y * b.w + a.z * b.x - a.x * b.z,
                a.w * b.z + a.z * b.w + a.x * b.y - a.y * b.x,
                a.w * b.w - a.x * b.x - a.y * b.y - a.z * b.z);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static V3 operator *(in Qd q, in V3 v)
        {
            double tx = 2 * (q.y * v.z - q.z * v.y);
            double ty = 2 * (q.z * v.x - q.x * v.z);
            double tz = 2 * (q.x * v.y - q.y * v.x);
            return new V3(
                v.x + q.w * tx + (q.y * tz - q.z * ty),
                v.y + q.w * ty + (q.z * tx - q.x * tz),
                v.z + q.w * tz + (q.x * ty - q.y * tx));
        }

        public Qd Conjugate { get { return new Qd(-x, -y, -z, w); } }

        /// <summary>Rotates v by the inverse of this unit quaternion.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public V3 InverseRotate(in V3 v) { return new Qd(-x, -y, -z, w) * v; }

        public V3 Right { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return new V3(1 - 2 * (y * y + z * z), 2 * (x * y + w * z), 2 * (x * z - w * y)); } }
        public V3 Up { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return new V3(2 * (x * y - w * z), 1 - 2 * (x * x + z * z), 2 * (y * z + w * x)); } }
        public V3 Forward { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return new V3(2 * (x * z + w * y), 2 * (y * z - w * x), 1 - 2 * (x * x + y * y)); } }

        public Qd Normalized
        {
            get
            {
                double l = Math.Sqrt(x * x + y * y + z * z + w * w);
                if (l < 1e-15) return Identity;
                l = 1.0 / l;
                return new Qd(x * l, y * l, z * l, w * l);
            }
        }

        public static double Dot(in Qd a, in Qd b) { return a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w; }

        public static Qd AxisAngle(in V3 axis, double angle)
        {
            DM.SinCos(angle * 0.5, out double s, out double c);
            return new Qd(axis.x * s, axis.y * s, axis.z * s, c);
        }

        /// <summary>Integrates a world space angular velocity over dt.</summary>
        public static Qd Integrate(in Qd q, in V3 w, double dt)
        {
            double a = w.Length * dt;
            if (a < 1e-12) return q;
            Qd d = AxisAngle(w.Normalized, a);
            return (d * q).Normalized;
        }

        /// <summary>Builds the rotation whose Forward is t and whose Up is as close as possible to u.</summary>
        public static Qd Look(in V3 t, in V3 u)
        {
            V3 f = t.Normalized;
            V3 r = V3.Cross(u, f);
            if (r.LengthSq < 1e-16) r = V3.Cross(Math.Abs(f.y) < 0.9 ? V3.Up : V3.Forward, f);
            r = r.Normalized;
            V3 up = V3.Cross(f, r);
            return FromAxes(r, up, f);
        }

        public static Qd FromAxes(in V3 r, in V3 u, in V3 f)
        {
            double m00 = r.x, m10 = r.y, m20 = r.z, m01 = u.x, m11 = u.y, m21 = u.z, m02 = f.x, m12 = f.y, m22 = f.z;
            double tr = m00 + m11 + m22;
            Qd q;
            if (tr > 0)
            {
                double s = Math.Sqrt(tr + 1.0) * 2;
                q = new Qd((m21 - m12) / s, (m02 - m20) / s, (m10 - m01) / s, 0.25 * s);
            }
            else if (m00 > m11 && m00 > m22)
            {
                double s = Math.Sqrt(1.0 + m00 - m11 - m22) * 2;
                q = new Qd(0.25 * s, (m01 + m10) / s, (m02 + m20) / s, (m21 - m12) / s);
            }
            else if (m11 > m22)
            {
                double s = Math.Sqrt(1.0 + m11 - m00 - m22) * 2;
                q = new Qd((m01 + m10) / s, 0.25 * s, (m12 + m21) / s, (m02 - m20) / s);
            }
            else
            {
                double s = Math.Sqrt(1.0 + m22 - m00 - m11) * 2;
                q = new Qd((m02 + m20) / s, (m12 + m21) / s, 0.25 * s, (m10 - m01) / s);
            }
            return q.Normalized;
        }

        /// <summary>Yaw about +Y, then pitch (positive = nose up), then roll (positive = right side down). Radians.</summary>
        public static Qd FromYawPitchRoll(double yaw, double pitch, double roll)
        {
            return (AxisAngle(V3.Up, yaw) * AxisAngle(V3.Right, -pitch) * AxisAngle(V3.Forward, -roll)).Normalized;
        }

        public static Qd Slerp(in Qd a, in Qd bIn, double t)
        {
            Qd b = bIn;
            double d = Dot(a, b);
            if (d < 0) { b = new Qd(-b.x, -b.y, -b.z, -b.w); d = -d; }
            double ka, kb;
            if (d > 0.9995) { ka = 1 - t; kb = t; }
            else
            {
                double th = DM.Acos(d);
                double inv = 1.0 / DM.Sin(th);
                ka = DM.Sin((1 - t) * th) * inv;
                kb = DM.Sin(t * th) * inv;
            }
            return new Qd(a.x * ka + b.x * kb, a.y * ka + b.y * kb, a.z * ka + b.z * kb, a.w * ka + b.w * kb).Normalized;
        }
    }

    /// <summary>Rigid transform.</summary>
    [Serializable]
    public struct Pose
    {
        public V3 p;
        public Qd q;
        public Pose(in V3 p, in Qd q) { this.p = p; this.q = q; }
        public static readonly Pose Identity = new Pose(V3.Zero, Qd.Identity);
        public V3 TransformPoint(in V3 v) { return p + q * v; }
        public V3 TransformDir(in V3 v) { return q * v; }
        public V3 InverseTransformPoint(in V3 v) { return q.InverseRotate(v - p); }
        public V3 InverseTransformDir(in V3 v) { return q.InverseRotate(v); }
        public static Pose operator *(in Pose a, in Pose b) { return new Pose(a.p + a.q * b.p, (a.q * b.q).Normalized); }
        public static Pose Lerp(in Pose a, in Pose b, double t) { return new Pose(V3.Lerp(a.p, b.p, t), Qd.Slerp(a.q, b.q, t)); }
    }
}
