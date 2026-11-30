// FullbodyModel (Core, prepared exactly like HumanoidBase::PrepareFullbodyModel) -> skinned UnityEngine.Mesh.
//
// The original deforms the BAKED mesh on the CPU with
//     v = sum_b w_b * ( R_b * (v_baked - origPos_b * z) + P_b * z )
// Unity's GPU skinning computes  v = sum_b w_b * boneMatrix_b * bindpose_b * v_mesh, so with
//     v_mesh      = v_baked (converted to Unity axes)
//     bindpose_b  = Translate(-origPos_b * z)
//     boneMatrix_b = TRS(P_b * z, R_b)        (set every frame by HumanoidView)
// the GPU result equals the original CPU skinning (positions exactly; normals are normalised per pixel instead of
// with the original's FastNormalize - invisible).
// Bone weights are used as the original computed them (weights <= 0.01 dropped, the rest divided by the total of all 3).

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using BVector3 = GameplayFootball.Blunted.Vector3;
using UVector3 = UnityEngine.Vector3;

namespace GameplayFootball.Runtime
{
    public static class FullbodyMeshBuilder
    {
        public static Mesh Build(FullbodyModel model, string name)
        {
            var positions = new List<UVector3>();
            var normals = new List<UVector3>();
            var uvs = new List<Vector2>();
            var tangents = new List<Vector4>();
            var boneWeights = new List<BoneWeight>();
            var subMeshTriangles = new List<int[]>();

            for (int s = 0; s < model.fullbodySubgeomCount; s++)
            {
                float[] u = model.uniqueFullbodyMesh[s];
                int block = u.Length / Blunted.GeometryData.TriangleMeshElementCount;
                List<WeightedVertex> weighted = model.weightedVerticesVec[s];
                int baseIndex = positions.Count;

                for (int v = 0; v < weighted.Count; v++)
                {
                    int o = weighted[v].vertexID * 3;
                    BVector3 n = GeometryMeshBuilder.Read(u, o + block);
                    positions.Add(GeometryMeshBuilder.Conv(GeometryMeshBuilder.Read(u, o)));
                    normals.Add(GeometryMeshBuilder.Conv(n));
                    uvs.Add(new Vector2(u[o + block * 2], -u[o + block * 2 + 1]));
                    tangents.Add(GeometryMeshBuilder.Tangent(n, GeometryMeshBuilder.Read(u, o + block * 3), GeometryMeshBuilder.Read(u, o + block * 4)));

                    var bw = new BoneWeight();
                    List<WeightedBone> bones = weighted[v].bones;
                    if (bones.Count > 0) { bw.boneIndex0 = bones[0].jointID; bw.weight0 = bones[0].weight; }
                    if (bones.Count > 1) { bw.boneIndex1 = bones[1].jointID; bw.weight1 = bones[1].weight; }
                    if (bones.Count > 2) { bw.boneIndex2 = bones[2].jointID; bw.weight2 = bones[2].weight; }
                    boneWeights.Add(bw);
                }

                int[] indices = model.uniqueIndicesVec[s];
                int[] tris = new int[indices.Length];
                for (int i = 0; i < indices.Length; i++) tris[i] = baseIndex + indices[i];
                GeometryMeshBuilder.FlipWinding(tris);
                subMeshTriangles.Add(tris);
            }

            var bindposes = new Matrix4x4[model.joints.Count];
            for (int j = 0; j < model.joints.Count; j++)
            {
                bindposes[j] = Matrix4x4.Translate(-GeometryMeshBuilder.Conv(model.joints[j].origPos * model.zMultiplier));
            }

            var mesh = new Mesh { name = name };
            if (positions.Count > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(positions);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTangents(tangents);
            mesh.subMeshCount = subMeshTriangles.Count;
            for (int s = 0; s < subMeshTriangles.Count; s++) mesh.SetTriangles(subMeshTriangles[s], s);
            mesh.boneWeights = boneWeights.ToArray();
            mesh.bindposes = bindposes;
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
