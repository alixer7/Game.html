// GeometryData (original layout, original axes) -> UnityEngine.Mesh.
//
// Conversions (see Core/Utils/AxisConversion.cs):
//  * positions/normals/tangents: (x, y, z) -> (x, z, y)
//  * swapping two axes mirrors the mesh, so the triangle winding is reversed to keep front faces
//  * texcoords: the loader stores -v (the original uploads images top-down); Unity textures are bottom-up -> v_unity = -v_stored
//  * tangent.w (Unity handedness) is computed from the original bitangent in Unity space

using System.Collections.Generic;
using GameplayFootball.Blunted;
using GameplayFootball.Utils;
using UnityEngine;
using UnityEngine.Rendering;
using BVector3 = GameplayFootball.Blunted.Vector3;
using UVector3 = UnityEngine.Vector3;

namespace GameplayFootball.Runtime
{
    public static class GeometryMeshBuilder
    {
        internal static UVector3 Conv(BVector3 v) { BVector3 u = AxisConversion.ToUnityAxes(v); return new UVector3(u.x, u.y, u.z); }

        internal static BVector3 Read(float[] data, int offset) { return new BVector3(data[offset], data[offset + 1], data[offset + 2]); }

        internal static Vector4 Tangent(BVector3 normal, BVector3 tangent, BVector3 bitangent)
        {
            UVector3 n = Conv(normal), t = Conv(tangent), b = Conv(bitangent);
            float w = UVector3.Dot(UVector3.Cross(n, t), b) < 0.0f ? -1.0f : 1.0f;
            return new Vector4(t.x, t.y, t.z, w);
        }

        /// <summary>Builds one Unity mesh with one sub mesh per original triangle mesh.</summary>
        public static Mesh Build(GeometryData data, string name)
        {
            List<MaterializedTriangleMesh> meshes = data.GetTriangleMeshesRef();
            var positions = new List<UVector3>();
            var normals = new List<UVector3>();
            var uvs = new List<Vector2>();
            var tangents = new List<Vector4>();
            var subMeshTriangles = new List<int[]>();

            foreach (MaterializedTriangleMesh m in meshes)
            {
                int block = m.verticesDataSize / GeometryData.TriangleMeshElementCount;
                int vertexCount = block / 3;
                int baseIndex = positions.Count;
                for (int v = 0; v < vertexCount; v++)
                {
                    int o = v * 3;
                    BVector3 n = Read(m.vertices, o + block);
                    positions.Add(Conv(Read(m.vertices, o)));
                    normals.Add(Conv(n));
                    uvs.Add(new Vector2(m.vertices[o + block * 2], -m.vertices[o + block * 2 + 1]));
                    tangents.Add(Tangent(n, Read(m.vertices, o + block * 3), Read(m.vertices, o + block * 4)));
                }

                int[] tris;
                if (m.indices.Length > 0)
                {
                    tris = new int[m.indices.Length];
                    for (int i = 0; i < m.indices.Length; i++) tris[i] = baseIndex + m.indices[i];
                }
                else
                {
                    tris = new int[vertexCount];
                    for (int i = 0; i < vertexCount; i++) tris[i] = baseIndex + i;
                }
                FlipWinding(tris);
                subMeshTriangles.Add(tris);
            }

            var mesh = new Mesh { name = name };
            if (positions.Count > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(positions);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTangents(tangents);
            mesh.subMeshCount = subMeshTriangles.Count;
            for (int s = 0; s < subMeshTriangles.Count; s++) mesh.SetTriangles(subMeshTriangles[s], s);
            mesh.RecalculateBounds();
            return mesh;
        }

        internal static void FlipWinding(int[] tris)
        {
            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                int tmp = tris[i + 1];
                tris[i + 1] = tris[i + 2];
                tris[i + 2] = tmp;
            }
        }

        public static UnityEngine.Material[] BuildMaterials(GeometryData data, TextureLibrary textures, string name)
        {
            List<MaterializedTriangleMesh> meshes = data.GetTriangleMeshesRef();
            var result = new UnityEngine.Material[meshes.Count];
            for (int i = 0; i < meshes.Count; i++) result[i] = MaterialFactory.Create(meshes[i].material, textures, name + "#" + i);
            return result;
        }
    }
}
