// Port of the skinned-body part of src/onthepitch/player/humanoid/humanoidbase.cpp:
// HumanoidBase::PrepareFullbodyModel() and HumanoidBase::UpdateFullbodyModel().
// Original: written by bastiaan konings schuiling 2008 - 2015, public domain.
//
// What the original does (and therefore what Unity must reproduce):
//  1. pose the humanoid skeleton with base.anim.util (frame 0, no position): the pose the fullbody mesh was modelled in
//  2. merge duplicate vertices (same position AND texcoord), read 3 bone weights per vertex from the vertex colours
//     (jointID * 10 + weight * 9), drop weights <= 0.01, scale positions by zMultiplier (player height)
//  3. pose the skeleton with straight.anim.util and BAKE the mesh into that pose (UpdateFullbodyModel(true))
//  4. at runtime: v = sum_b w_b * ( R_b * (v_baked - P_straight_b * z) + P_b * z )   (R_b/P_b: joint derived rotation/position)
//
// Step 4 is standard linear blend skinning of the BAKED mesh with bind pose "translation by -P_straight * z", so Unity's
// SkinnedMeshRenderer reproduces it exactly (see Runtime/Humanoid/FullbodyMeshBuilder.cs).

using System;
using System.Collections.Generic;
using GameplayFootball.Blunted;
using Vector3 = GameplayFootball.Blunted.Vector3;
using Quaternion = GameplayFootball.Blunted.Quaternion;

namespace GameplayFootball
{
    public struct Joint
    {
        public Node node;
        public Vector3 position;
        public Quaternion orientation;
        public Vector3 origPos;
    }

    public struct WeightedBone
    {
        public int jointID;
        public float weight;
    }

    public sealed class WeightedVertex
    {
        public int vertexID;
        public readonly List<WeightedBone> bones = new List<WeightedBone>(3);
    }

    public sealed class FullbodyModel
    {
        public const string BaseAnimFile = "media/animations/base.anim.util";
        public const string StraightAnimFile = "media/animations/straight.anim.util";

        readonly Node humanoidNode;
        readonly Node fullbodyNode;
        readonly Dictionary<string, Node> nodeMap;

        public readonly float zMultiplier;
        public readonly List<Joint> joints = new List<Joint>();
        /// <summary>per sub mesh: unique vertices, element-major blocks [pos][normal][uv][tangent][bitangent] (FloatArray)</summary>
        public readonly List<float[]> uniqueFullbodyMesh = new List<float[]>();
        public readonly List<List<WeightedVertex>> weightedVerticesVec = new List<List<WeightedVertex>>();
        public readonly List<int[]> uniqueIndicesVec = new List<int[]>();
        public int fullbodySubgeomCount;

        /// <param name="humanoidNode">this player's skeleton (copy of player.object, absolute local mode)</param>
        /// <param name="fullbodyNode">this player's copy of fullbody.object (contains the "fullbody" geometry, deep copied)</param>
        public FullbodyModel(Node humanoidNode, Node fullbodyNode, Dictionary<string, Node> nodeMap, float zMultiplier)
        {
            this.humanoidNode = humanoidNode;
            this.fullbodyNode = fullbodyNode;
            this.nodeMap = nodeMap;
            this.zMultiplier = zMultiplier;
        }

        public GeometryData GetGeometryData()
        {
            return ((Geometry)fullbodyNode.GetObject("fullbody")).GetGeometryData();
        }

        public static void ApplyUtilityAnim(IGameFileSystem fileSystem, string file, Dictionary<string, Node> nodeMap)
        {
            Animation anim = new Animation();
            anim.Load(file, fileSystem.ReadAllText(file));
            // C++: anim->Apply(nodeMap, 0, 0, smooth=false, smoothFactor=0, position=0, orientation=0, offsets, movementHistory=0, timeDiff=false(0), noPos=true)
            anim.Apply(nodeMap, 0, 0, false, 0.0f, new Vector3(0), 0, new Dictionary<string, BiasedOffset>(), null, 0, true, true);
        }

        public void PrepareFullbodyModel(SortedDictionary<Vector3, Vector3> colorCoords, IGameFileSystem fileSystem)
        {
            // base anim with default angles - all anims' joints will be inversely rotated by the joints in this anim.
            // this way, the fullbody mesh doesn't need to have 0 degree angles
            ApplyUtilityAnim(fileSystem, BaseAnimFile, nodeMap);

            var jointsVec = new List<Node>();
            humanoidNode.GetNodes(jointsVec, true);

            // joints
            for (int i = 0; i < jointsVec.Count; i++)
            {
                Joint joint = new Joint();
                joint.node = jointsVec[i];
                joint.orientation = Quaternion.Identity;
                joint.origPos = jointsVec[i].GetDerivedPosition();
                joints.Add(joint);
            }

            List<MaterializedTriangleMesh> materializedTriangleMeshes = GetGeometryData().GetTriangleMeshesRef();
            fullbodySubgeomCount = materializedTriangleMeshes.Count;
            const int elementCount = GeometryData.TriangleMeshElementCount;

            for (int subgeom = 0; subgeom < fullbodySubgeomCount; subgeom++)
            {
                var weightedVertexVector = new List<WeightedVertex>();
                weightedVerticesVec.Add(weightedVertexVector);

                float[] meshRefData = materializedTriangleMeshes[subgeom].vertices;
                int meshRefSize = materializedTriangleMeshes[subgeom].verticesDataSize;

                int elementOffset = meshRefSize / elementCount; // was: fullbodyMeshSize

                // generate list of unique vertices and an array linking vertexIDs with uniqueVertexIDs
                var uniqueVertices = new List<Vector3[]>();
                int[] uniqueIndices = new int[elementOffset / 3];
                for (int v = 0; v < elementOffset; v += 3)
                {
                    var elementalVertex = new Vector3[elementCount];
                    for (int e = 0; e < elementCount; e++)
                    {
                        elementalVertex[e] = new Vector3(meshRefData[v + e * elementOffset], meshRefData[v + e * elementOffset + 1], meshRefData[v + e * elementOffset + 2]);
                    }

                    // see if this one already exists; if not, add
                    bool duplicate = false;
                    int index = 0;
                    for (int i = 0; i < uniqueVertices.Count; i++)
                    {
                        if (uniqueVertices[i][0] == elementalVertex[0] &&
                            uniqueVertices[i][2] == elementalVertex[2])
                        { // texcoord also needs to be shared
                            duplicate = true;
                            index = i;
                            break;
                        }
                    }
                    if (!duplicate)
                    {
                        uniqueVertices.Add(elementalVertex);
                        index = uniqueVertices.Count - 1;
                    }
                    uniqueIndices[v / 3] = index;
                }

                int uniqueSize = uniqueVertices.Count * 3 * elementCount;
                float[] uniqueMesh = new float[uniqueSize];
                int uniqueElementOffset = uniqueSize / elementCount;

                for (int v = 0; v < uniqueVertices.Count; v++)
                {
                    for (int e = 0; e < elementCount; e++)
                    {
                        uniqueMesh[v * 3 + e * uniqueElementOffset + 0] = uniqueVertices[v][e].x;
                        uniqueMesh[v * 3 + e * uniqueElementOffset + 1] = uniqueVertices[v][e].y;
                        uniqueMesh[v * 3 + e * uniqueElementOffset + 2] = uniqueVertices[v][e].z;
                    }
                }

                for (int v = 0; v < uniqueElementOffset; v += 3)
                {
                    Vector3 vertexPos = new Vector3(uniqueMesh[v], uniqueMesh[v + 1], uniqueMesh[v + 2]);

                    WeightedVertex weightedVertex = new WeightedVertex();
                    weightedVertex.vertexID = v / 3;

                    if (!colorCoords.TryGetValue(vertexPos, out Vector3 color))
                    {
                        Log.Fatal("HumanoidBase", "PrepareFullbodyModel", "color coord not found: " + vertexPos);
                    }
                    uniqueMesh[v + 0] *= zMultiplier;
                    uniqueMesh[v + 1] *= zMultiplier;
                    uniqueMesh[v + 2] *= zMultiplier;

                    float totalWeight = 0.0f;
                    WeightedBone[] weightedBones = new WeightedBone[3];
                    for (int c = 0; c < 3; c++)
                    {
                        int jointID = (int)Math.Floor(color[c] * 0.1);
                        float weight = (float)((color[c] - jointID * 10.0) / 9.0);

                        weightedBones[c].jointID = jointID;
                        weightedBones[c].weight = weight;

                        totalWeight += weight;
                    }

                    // total weight has to be 1.0;
                    for (int c = 0; c < 3; c++)
                    {
                        if (c == 0)
                        {
                            if (weightedBones[c].weight == 0.0f) Log.Fatal("HumanoidBase", "PrepareFullbodyModel", "offending jointID: " + weightedBones[c].jointID);
                        }
                        if (weightedBones[c].weight > 0.01f)
                        {
                            weightedBones[c].weight /= totalWeight;
                            weightedVertex.bones.Add(weightedBones[c]);
                        }
                    }

                    weightedVerticesVec[subgeom].Add(weightedVertex);
                }

                uniqueFullbodyMesh.Add(uniqueMesh);
                uniqueIndicesVec.Add(uniqueIndices);

                // update geometry object so that it uses indices & shared vertices
                MaterializedTriangleMesh mesh = materializedTriangleMeshes[subgeom];
                mesh.vertices = (float[])uniqueMesh.Clone();
                mesh.verticesDataSize = uniqueSize;
                int[] indices = new int[elementOffset / 3];
                for (int v = 0; v < elementOffset; v += 3)
                {
                    indices[v / 3] = uniqueIndices[v / 3];
                }
                mesh.indices = indices;
            } // subgeom

            for (int i = 0; i < joints.Count; i++)
            {
                Joint j = joints[i];
                j.orientation = jointsVec[i].GetDerivedRotation().GetInverse().GetNormalized();
                joints[i] = j;
            }

            ApplyUtilityAnim(fileSystem, StraightAnimFile, nodeMap);

            for (int i = 0; i < joints.Count; i++)
            {
                Joint j = joints[i];
                j.position = jointsVec[i].GetDerivedPosition(); // * zMultiplier;
                joints[i] = j;
            }

            UpdateFullbodyModel(true);

            for (int i = 0; i < joints.Count; i++)
            {
                Joint j = joints[i];
                j.origPos = jointsVec[i].GetDerivedPosition();
                joints[i] = j;
            }
        }

        /// <summary>
        /// Port of HumanoidBase::UpdateFullbodyNodes (minus the hairstyle): joint runtime transforms relative to the
        /// fullbody offset (the player's 2D position). Followed by UpdateFullbodyModel(false) for CPU skinning.
        /// </summary>
        public void UpdateFullbodyNodes(Vector3 fullbodyOffset)
        {
            for (int i = 0; i < joints.Count; i++)
            {
                Joint j = joints[i];
                j.orientation = j.node.GetDerivedRotation();
                j.position = j.node.GetDerivedPosition() - fullbodyOffset;
                joints[i] = j;
            }
        }

        static Vector3 Read(float[] data, int offset) { return new Vector3(data[offset], data[offset + 1], data[offset + 2]); }
        static void Write(float[] data, int offset, Vector3 v) { data[offset] = v.x; data[offset + 1] = v.y; data[offset + 2] = v.z; }

        /// <summary>CPU skinning exactly as the original (used for the bake, tests and as a reference for the GPU path).</summary>
        public void UpdateFullbodyModel(bool updateSrc)
        {
            List<MaterializedTriangleMesh> materializedTriangleMeshes = GetGeometryData().GetTriangleMeshesRef();

            for (int subgeom = 0; subgeom < fullbodySubgeomCount; subgeom++)
            {
                float[] uniqueMesh = uniqueFullbodyMesh[subgeom];
                List<WeightedVertex> weightedVertices = weightedVerticesVec[subgeom];
                int uniqueVertexCount = weightedVertices.Count;
                int uniqueElementOffset = uniqueMesh.Length / GeometryData.TriangleMeshElementCount;
                float[] target = materializedTriangleMeshes[subgeom].vertices;

                for (int v = 0; v < uniqueVertexCount; v++)
                {
                    int id3 = weightedVertices[v].vertexID * 3;
                    Vector3 origVertex = Read(uniqueMesh, id3);
                    Vector3 origNormal = Read(uniqueMesh, id3 + uniqueElementOffset);
                    Vector3 origTangent = Read(uniqueMesh, id3 + uniqueElementOffset * 3);
                    Vector3 origBitangent = Read(uniqueMesh, id3 + uniqueElementOffset * 4);

                    Vector3 resultVertex, resultNormal, resultTangent, resultBitangent;
                    List<WeightedBone> bones = weightedVertices[v].bones;

                    if (bones.Count == 1)
                    {
                        Joint j = joints[bones[0].jointID];
                        resultVertex = origVertex;
                        resultVertex -= j.origPos * zMultiplier;
                        resultVertex.Rotate(j.orientation);
                        resultVertex += j.position * zMultiplier;

                        resultNormal = origNormal;
                        resultNormal.Rotate(j.orientation);
                        resultTangent = origTangent;
                        resultTangent.Rotate(j.orientation);
                        resultBitangent = origBitangent;
                        resultBitangent.Rotate(j.orientation);
                    }
                    else
                    {
                        resultVertex = new Vector3(0);
                        resultNormal = new Vector3(0);
                        resultTangent = new Vector3(0);
                        resultBitangent = new Vector3(0);
                        for (int b = 0; b < bones.Count; b++)
                        {
                            Joint j = joints[bones[b].jointID];
                            float w = bones[b].weight;

                            Vector3 adaptedVertex = origVertex;
                            adaptedVertex -= j.origPos * zMultiplier;
                            adaptedVertex.Rotate(j.orientation);
                            adaptedVertex += j.position * zMultiplier;
                            resultVertex += adaptedVertex * w;

                            Vector3 adaptedNormal = origNormal;
                            adaptedNormal.Rotate(j.orientation);
                            resultNormal += adaptedNormal * w;

                            Vector3 adaptedTangent = origTangent;
                            adaptedTangent.Rotate(j.orientation);
                            resultTangent += adaptedTangent * w;

                            Vector3 adaptedBitangent = origBitangent;
                            adaptedBitangent.Rotate(j.orientation);
                            resultBitangent += adaptedBitangent * w;
                        }
                        resultNormal.FastNormalize();
                        resultTangent.FastNormalize();
                        resultBitangent.FastNormalize();
                    }

                    if (updateSrc)
                    {
                        Write(uniqueMesh, id3, resultVertex);
                        Write(uniqueMesh, id3 + uniqueElementOffset, resultNormal);
                        Write(uniqueMesh, id3 + uniqueElementOffset * 3, resultTangent);
                        Write(uniqueMesh, id3 + uniqueElementOffset * 4, resultBitangent);
                    }
                    Write(target, id3, resultVertex);
                    Write(target, id3 + uniqueElementOffset, resultNormal);
                    Write(target, id3 + uniqueElementOffset * 3, resultTangent);
                    Write(target, id3 + uniqueElementOffset * 4, resultBitangent);
                }
            }
        }
    }
}
