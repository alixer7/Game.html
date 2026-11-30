// Port of base/geometry/line.{hpp,cpp} (Blunted2).
// Original: written by bastiaan konings schuiling 2008 - 2014, public domain.

namespace GameplayFootball.Blunted
{
    public struct Line
    {
        Vector3 vertex0;
        Vector3 vertex1;

        public Line(Vector3 vec1, Vector3 vec2)
        {
            vertex0 = vec1;
            vertex1 = vec2;
        }

        public void SetVertex(int pos, float x, float y, float z) { SetVertex(pos, new Vector3(x, y, z)); }

        public void SetVertex(int pos, Vector3 vec)
        {
            if (pos == 0) vertex0 = vec; else vertex1 = vec;
        }

        public Vector3 GetVertex(int pos) { return pos == 0 ? vertex0 : vertex1; }

        public float GetLength() { return (vertex0 - vertex1).GetLength(); }

        /// <summary>returns offset from p1 towards p2 (0 == p1, 1 == p2); 2D (x, y)</summary>
        public float GetClosestToPoint(Vector3 point)
        {
            if (vertex0 == vertex1) return 0.0f;

            float lineDistance = (vertex1 - vertex0).GetLength();
            if (lineDistance < 0.000001f) return 0.0f;

            // u == where on the line is the intersection point, 0 == v1 and 1 == v2
            float u = ((point.x - vertex0.x) * (vertex1.x - vertex0.x) +
                       (point.y - vertex0.y) * (vertex1.y - vertex0.y)) /
                      (lineDistance * lineDistance);

            return u;
        }

        public float GetDistanceToPoint(Vector3 point, out float u)
        {
            u = GetClosestToPoint(point);
            Vector3 intersect = new Vector3(0);
            intersect.x = vertex0.x + u * (vertex1.x - vertex0.x);
            intersect.y = vertex0.y + u * (vertex1.y - vertex0.y);
            return (intersect - point).GetLength();
        }

        public Vector3 GetIntersectionPoint(Line line)
        {
            return GetIntersectionPoint(line, out float u);
        }

        public Vector3 GetIntersectionPoint(Line line, out float u)
        {
            u = 0; // (C++: left untouched when parallel)
            float divisor = (line.GetVertex(1).y - line.GetVertex(0).y) * (vertex1.x - vertex0.x) - (line.GetVertex(1).x - line.GetVertex(0).x) * (vertex1.y - vertex0.y);
            if (divisor == 0.0f) return vertex0;
            u = ((line.GetVertex(1).x - line.GetVertex(0).x) * (vertex0.y - line.GetVertex(0).y) - (line.GetVertex(1).y - line.GetVertex(0).y) * (vertex0.x - line.GetVertex(0).x)) /
                (divisor);
            return vertex0 + (vertex1 - vertex0) * u;
        }

        public bool WhatSide(Vector3 point)
        {
            return ((vertex1.x - vertex0.x) * (point.y - vertex0.y) - (vertex1.y - vertex0.y) * (point.x - vertex0.x)) > 0;
        }
    }
}
