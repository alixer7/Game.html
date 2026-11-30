// Port of blunted2/src/base/geometry/triangle.{hpp,cpp}: the parts gameplay uses (vertices, normals, line
// intersection; Match::CheckForGoal tests the ball's path against the goal mouth).
// Original: written by bastiaan konings schuiling 2008 - 2014, public domain.

using System;

namespace GameplayFootball.Blunted
{
    public sealed class Triangle
    {
        readonly Vector3[] vertices = new Vector3[3];
        readonly Vector3[] normals = new Vector3[3];

        public Triangle() { }

        public Triangle(Vector3 v1, Vector3 v2, Vector3 v3)
        {
            SetVertex(0, v1);
            SetVertex(1, v2);
            SetVertex(2, v3);
        }

        public void SetVertex(int pos, float x, float y, float z) { vertices[pos] = new Vector3(x, y, z); }
        public void SetVertex(int pos, Vector3 vec) { vertices[pos] = vec; }
        public Vector3 GetVertex(int pos) { return vertices[pos]; }

        public void SetNormal(int pos, Vector3 vec) { normals[pos] = vec; }
        public void SetNormals(Vector3 vec) { for (int i = 0; i < 3; i++) normals[i] = vec; }
        public Vector3 GetNormal(int pos) { return normals[pos]; }

        public bool IntersectsLine(Line u_ray)
        {
            return IntersectsLine(u_ray, out Vector3 _);
        }

        public bool IntersectsLine(Line u_ray, out Vector3 intersectVec)
        {
            intersectVec = new Vector3(); // (C++: left untouched on early outs)

            // get triangle edge vectors and plane normal
            Vector3 u = vertices[1] - vertices[0];
            Vector3 v = vertices[2] - vertices[0];

            Vector3 dir = u_ray.GetVertex(1) - u_ray.GetVertex(0); // ray direction vector
            Vector3 w0 = u_ray.GetVertex(0) - vertices[0];
            float a = -normals[0].GetDotProduct(w0);
            float b = normals[0].GetDotProduct(dir);
            if (Math.Abs(b) < 0.000001f)
            { // ray is parallel to triangle plane
                return false;
            }

            // get intersect point of ray with triangle plane
            float r = a / b;
            // hack to make edges look better, should be < 0 and > 1 (original comment)
            if (r <= 0.0 || r >= 1.0) return false; // ray goes away from triangle => no intersect

            intersectVec = u_ray.GetVertex(0) + dir * r; // intersect point of ray and plane

            // is I inside T?
            float uu = u.GetDotProduct(u);
            float uv = u.GetDotProduct(v);
            float vv = v.GetDotProduct(v);
            Vector3 w = intersectVec - vertices[0];
            float wu = w.GetDotProduct(u);
            float wv = w.GetDotProduct(v);
            float D = uv * uv - uu * vv;

            // get and test parametric coords
            float s = (uv * wv - vv * wu) / D;
            if (s < 0.0 || s > 1.0) return false; // I is outside T
            float t = (uv * wu - uu * wv) / D;
            if (t < 0.0 || (s + t) > 1.0) return false; // I is outside T

            return true; // I is in T
        }
    }
}
