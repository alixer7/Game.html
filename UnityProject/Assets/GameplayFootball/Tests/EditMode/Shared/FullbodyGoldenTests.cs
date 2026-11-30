// Replays tests/golden/fullbody.txt.gz: the ORIGINAL HumanoidBase::PrepareFullbodyModel/UpdateFullbodyModel
// (tools/reference/fullbody_ref.cpp) against the C# FullbodyModel, for two player heights.

using System;
using System.Collections.Generic;
using GameplayFootball.Blunted;
using NUnit.Framework;
using Vector3 = GameplayFootball.Blunted.Vector3;
using Quaternion = GameplayFootball.Blunted.Quaternion;

namespace GameplayFootball.Tests
{
    public class FullbodyGoldenTests
    {
        static ulong Fnv(ulong h, uint bits) { for (int i = 0; i < 4; i++) { h ^= (bits >> (i * 8)) & 0xff; h *= 1099511628211UL; } return h; }
        static ulong FnvF(ulong h, float f) { return Fnv(h, unchecked((uint)BitConverter.SingleToInt32Bits(f))); }
        static ulong FnvI(ulong h, int v) { return Fnv(h, unchecked((uint)v)); }

        [Test]
        public void SkinnedFullbodyModelMatchesOriginalCpp()
        {
            var records = new Dictionary<string, List<string[]>>();
            foreach (string[] r in GoldenData.Records("fullbody.txt.gz"))
            {
                if (!records.TryGetValue(r[0], out var l)) records[r[0]] = l = new List<string[]>();
                l.Add(r);
            }

            var fs = new DirectoryFileSystem(GoldenData.FixtureDirectory("data"));
            var resources = new ResourceCache(fs);
            var loader = new ObjectLoader(resources);
            Node playerNode = loader.LoadObject("media/objects/players/player.object");
            playerNode.SetName("player");
            playerNode.SetLocalMode(e_LocalMode.e_LocalMode_Absolute);
            Node fullbodySource = loader.LoadObject("media/objects/players/fullbody.object");
            var colorCoords = VertexColors.GetVertexColors(fs);

            var tracker = new DeviationTracker();
            int jointRecord = 0, subRecord = 0, wvRecord = 0, uvRecord = 0;
            float[] heights = { 1.92f, 1.80f };
            for (int hi = 0; hi < heights.Length; hi++)
            {
                float zMultiplier = (1.0f / GameDefines.defaultPlayerHeight) * heights[hi];
                Node humanoidNode = new Node(playerNode, "");
                humanoidNode.SetLocalMode(e_LocalMode.e_LocalMode_Absolute);
                Node fullbodyNode = new Node(fullbodySource, (hi + 1).ToString());
                fullbodyNode.SetLocalMode(e_LocalMode.e_LocalMode_Absolute);
                var nodeMap = new Dictionary<string, Node>(StringComparer.Ordinal);
                AnimCollection.FillNodeMap(humanoidNode, nodeMap);

                var model = new FullbodyModel(humanoidNode, fullbodyNode, nodeMap, zMultiplier);
                model.PrepareFullbodyModel(colorCoords, fs);

                for (int j = 0; j < model.joints.Count; j++)
                {
                    string[] r = records["joint"][jointRecord++];
                    Assert.AreEqual(hi.ToString(), r[1]);
                    Assert.AreEqual(r[3], model.joints[j].node.GetName(), "joint order");
                    string ctx = "z" + hi + " " + r[3];
                    tracker.Add("joint.origPos", GoldenData.F(r[4]), model.joints[j].origPos.x, ctx);
                    tracker.Add("joint.origPos", GoldenData.F(r[5]), model.joints[j].origPos.y, ctx);
                    tracker.Add("joint.origPos", GoldenData.F(r[6]), model.joints[j].origPos.z, ctx);
                    tracker.Add("joint.position", GoldenData.F(r[7]), model.joints[j].position.x, ctx);
                    tracker.Add("joint.position", GoldenData.F(r[8]), model.joints[j].position.y, ctx);
                    tracker.Add("joint.position", GoldenData.F(r[9]), model.joints[j].position.z, ctx);
                    tracker.Add("joint.orientation", GoldenData.F(r[10]), model.joints[j].orientation.x, ctx);
                    tracker.Add("joint.orientation", GoldenData.F(r[11]), model.joints[j].orientation.y, ctx);
                    tracker.Add("joint.orientation", GoldenData.F(r[12]), model.joints[j].orientation.z, ctx);
                    tracker.Add("joint.orientation", GoldenData.F(r[13]), model.joints[j].orientation.w, ctx);
                }

                List<MaterializedTriangleMesh> meshes = model.GetGeometryData().GetTriangleMeshesRef();
                for (int s = 0; s < model.fullbodySubgeomCount; s++)
                {
                    string[] r = records["sub"][subRecord++];
                    string ctx = "z" + hi + " submesh " + s;
                    float[] u = model.uniqueFullbodyMesh[s];
                    List<WeightedVertex> wv = model.weightedVerticesVec[s];
                    ulong hu = 1469598103934665603UL, hw = hu, hidx = hu, hm = hu;
                    foreach (float f in u) hu = FnvF(hu, f);
                    foreach (WeightedVertex v in wv)
                    {
                        hw = FnvI(hw, v.vertexID); hw = FnvI(hw, v.bones.Count);
                        foreach (WeightedBone b in v.bones) { hw = FnvI(hw, b.jointID); hw = FnvF(hw, b.weight); }
                    }
                    foreach (int i in meshes[s].indices) hidx = FnvI(hidx, i);
                    for (int i = 0; i < meshes[s].verticesDataSize; i++) hm = FnvF(hm, meshes[s].vertices[i]);

                    Assert.AreEqual(int.Parse(r[3]), wv.Count, ctx + " unique vertex count");
                    Assert.AreEqual(int.Parse(r[4]), meshes[s].indices.Length, ctx + " index count");
                    Assert.AreEqual(r[6], hw.ToString("x16"), ctx + " bone weights");
                    Assert.AreEqual(r[7], hidx.ToString("x16"), ctx + " indices");
                    Assert.AreEqual(r[5], hu.ToString("x16"), ctx + " baked vertices (positions, normals, uv, tangents, bitangents)");
                    Assert.AreEqual(r[8], hm.ToString("x16"), ctx + " final mesh");

                    int uniqueElementOffset = u.Length / GeometryData.TriangleMeshElementCount;
                    for (int v = 0; v < wv.Count; v += 13)
                    {
                        string[] w = records["wv"][wvRecord++];
                        Assert.AreEqual(int.Parse(w[3]), wv[v].vertexID);
                        Assert.AreEqual(int.Parse(w[4]), wv[v].bones.Count);
                        for (int b = 0; b < wv[v].bones.Count; b++)
                        {
                            Assert.AreEqual(int.Parse(w[5 + b * 2]), wv[v].bones[b].jointID);
                            tracker.Add("weight", GoldenData.F(w[6 + b * 2]), wv[v].bones[b].weight, ctx + " v" + v);
                        }
                        string[] uvr = records["uv"][uvRecord++];
                        int k = 4;
                        for (int e = 0; e < 5; e++)
                            for (int c = 0; c < 3; c++)
                                tracker.Add("bakedVertex", GoldenData.F(uvr[k++]), u[wv[v].vertexID * 3 + e * uniqueElementOffset + c], ctx + " v" + v + " e" + e);
                    }
                }
            }

            Assert.AreEqual(records["joint"].Count, jointRecord);
            Assert.AreEqual(records["sub"].Count, subRecord);
            TestContext.WriteLine(tracker.Report());
            foreach (var kv in tracker.MaxAbs) Assert.LessOrEqual(kv.Value, 1e-5, kv.Key + ": " + tracker.Worst[kv.Key]);
        }
    }
}
