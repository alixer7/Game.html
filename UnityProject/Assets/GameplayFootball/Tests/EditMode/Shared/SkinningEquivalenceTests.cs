// Proves that the GPU skinning setup used in Unity (Runtime/Humanoid/FullbodyMeshBuilder.cs: baked mesh,
// bindpose = Translate(-origPos * z), bone = TRS((derivedPos - offset) * z, derivedRot)) reproduces the original
// CPU skinning (HumanoidBase::UpdateFullbodyNodes + UpdateFullbodyModel) for a posed player.

using System;
using System.Collections.Generic;
using GameplayFootball.Blunted;
using NUnit.Framework;
using Vector3 = GameplayFootball.Blunted.Vector3;

namespace GameplayFootball.Tests
{
    public class SkinningEquivalenceTests
    {
        [Test]
        public void GpuBindPoseSkinningEqualsOriginalCpuSkinning()
        {
            var fs = new DirectoryFileSystem(GoldenData.FixtureDirectory("data"));
            var resources = new ResourceCache(fs);
            var loader = new ObjectLoader(resources);
            Node template = loader.LoadObject("media/objects/players/player.object");
            template.SetName("player");
            template.SetLocalMode(e_LocalMode.e_LocalMode_Absolute);
            Node humanoid = new Node(template, "");
            humanoid.SetLocalMode(e_LocalMode.e_LocalMode_Absolute);
            var nodeMap = new Dictionary<string, Node>(StringComparer.Ordinal);
            AnimCollection.FillNodeMap(humanoid, nodeMap);
            Node fullbody = new Node(loader.LoadObject("media/objects/players/fullbody.object"), "1");
            fullbody.SetLocalMode(e_LocalMode.e_LocalMode_Absolute);
            float z = (1.0f / GameDefines.defaultPlayerHeight) * 1.83f;
            var model = new FullbodyModel(humanoid, fullbody, nodeMap, z);
            model.PrepareFullbodyModel(VertexColors.GetVertexColors(fs), fs);

            // pose: a shot at its ball touch frame, moved and rotated on the pitch
            const string file = "media/animations/shot/walk/090_2step.anim";
            var anim = new Blunted.Animation();
            anim.Load(file, fs.ReadAllText(file));
            anim.Apply(nodeMap, 28, 0, false, 0, new Vector3(12.5f, -7.25f, 0), 0.7f);

            Vector3 fullbodyOffset = humanoid.GetPosition().Get2D();
            model.UpdateFullbodyNodes(fullbodyOffset);
            model.UpdateFullbodyModel(false); // original CPU skinning -> GeometryData vertices

            List<MaterializedTriangleMesh> meshes = model.GetGeometryData().GetTriangleMeshesRef();
            double maxError = 0;
            int checkedVertices = 0;
            for (int s = 0; s < model.fullbodySubgeomCount; s++)
            {
                float[] baked = model.uniqueFullbodyMesh[s];
                foreach (WeightedVertex v in model.weightedVerticesVec[s])
                {
                    int o = v.vertexID * 3;
                    Vector3 src = new Vector3(baked[o], baked[o + 1], baked[o + 2]);
                    Vector3 gpu = new Vector3(0);
                    foreach (WeightedBone b in v.bones)
                    {
                        Joint j = model.joints[b.jointID];
                        Node node = j.node;
                        // boneMatrix * bindpose * v  (the formula Unity evaluates)
                        Vector3 local = src - j.origPos * z;                                     // bindpose
                        Vector3 world = node.GetDerivedRotation() * local + (node.GetDerivedPosition() - fullbodyOffset) * z; // bone
                        gpu += world * b.weight;
                    }
                    float[] cpu = meshes[s].vertices;
                    maxError = Math.Max(maxError, (gpu - new Vector3(cpu[o], cpu[o + 1], cpu[o + 2])).GetLength());
                    checkedVertices++;
                }
            }
            TestContext.WriteLine("vertices: " + checkedVertices + ", max deviation: " + maxError + " m");
            Assert.Greater(checkedVertices, 500);
            Assert.Less(maxError, 1e-5, "GPU skinning setup must reproduce the original CPU skinning (meters)");
        }
    }
}
