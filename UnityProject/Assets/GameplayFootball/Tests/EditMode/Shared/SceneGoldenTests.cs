// Replays tests/golden/scene.txt.gz, produced by the ORIGINAL scene graph, .object/.ase loaders, vertex colour
// reader, Animation::Apply and AnimCollection (tools/reference/scene_ref.cpp), against the C# port.
// The C# side performs exactly the same sequence of operations as the harness.

using System;
using System.Collections.Generic;
using System.Globalization;
using GameplayFootball.Blunted;
using NUnit.Framework;
using Vector3 = GameplayFootball.Blunted.Vector3;
using Quaternion = GameplayFootball.Blunted.Quaternion;

namespace GameplayFootball.Tests
{
    public class SceneGoldenTests
    {
        static Dictionary<string, List<string[]>> golden;
        static string dataRoot;

        static List<string[]> G(string kind)
        {
            if (golden == null)
            {
                golden = new Dictionary<string, List<string[]>>();
                foreach (string[] r in GoldenData.Records("scene.txt.gz"))
                {
                    if (!golden.TryGetValue(r[0], out var list)) golden[r[0]] = list = new List<string[]>();
                    list.Add(r);
                }
                dataRoot = GoldenData.FixtureDirectory("data");
            }
            return golden.TryGetValue(kind, out var l) ? l : new List<string[]>();
        }

        static float F(string s) { return GoldenData.F(s); }

        static void V(DeviationTracker t, string what, string[] r, int k, Vector3 v, string ctx)
        {
            t.Add(what, F(r[k]), v.x, ctx + ".x");
            t.Add(what, F(r[k + 1]), v.y, ctx + ".y");
            t.Add(what, F(r[k + 2]), v.z, ctx + ".z");
        }

        static void Q(DeviationTracker t, string what, string[] r, int k, Quaternion q, string ctx)
        {
            t.Add(what, F(r[k]), q.x, ctx + ".x");
            t.Add(what, F(r[k + 1]), q.y, ctx + ".y");
            t.Add(what, F(r[k + 2]), q.z, ctx + ".z");
            t.Add(what, F(r[k + 3]), q.w, ctx + ".w");
        }

        static void AssertExact(DeviationTracker tracker)
        {
            TestContext.WriteLine(tracker.Report());
            foreach (var kv in tracker.MaxAbs)
            {
                // bit-exact expected on glibc; tolerance only for libm ulp differences on other platforms
                Assert.LessOrEqual(kv.Value, 1e-5, kv.Key + ": " + tracker.Worst[kv.Key]);
            }
        }

        static ulong Fnv(ulong h, float f)
        {
            uint bits = unchecked((uint)BitConverter.SingleToInt32Bits(f));
            for (int i = 0; i < 4; i++) { h ^= (bits >> (i * 8)) & 0xff; h *= 1099511628211UL; }
            return h;
        }

        static Node LoadPlayer(ResourceCache resources)
        {
            Node playerNode = new ObjectLoader(resources).LoadObject("media/objects/players/player.object");
            playerNode.SetName("player");
            playerNode.SetLocalMode(e_LocalMode.e_LocalMode_Absolute);
            return playerNode;
        }

        [Test]
        public void ObjectLoaderAndSceneGraphMatchOriginalCpp()
        {
            G("node");
            var resources = new ResourceCache(new DirectoryFileSystem(dataRoot));
            Node player = LoadPlayer(resources);
            var tracker = new DeviationTracker();

            // nodes, depth-first in GetNodes order (= joint order of the skinned mesh)
            var order = new List<(Node node, string parent)>();
            void Walk(Node n, string parent)
            {
                order.Add((n, parent));
                var children = new List<Node>();
                n.GetNodes(children, false);
                foreach (Node c in children) Walk(c, n.GetName());
            }
            Walk(player, "");
            List<string[]> nodes = G("node");
            Assert.AreEqual(nodes.Count, order.Count, "node count");
            for (int i = 0; i < nodes.Count; i++)
            {
                string[] r = nodes[i];
                Node n = order[i].node;
                Assert.AreEqual(r[1], n.GetName(), "node order");
                Assert.AreEqual(r[2], order[i].parent, "parent of " + r[1]);
                Assert.AreEqual(r[3], ((int)n.GetLocalMode()).ToString(), "local mode of " + r[1]);
                V(tracker, "nodePos", r, 4, n.GetPosition(), r[1]);
                Q(tracker, "nodeRot", r, 7, n.GetRotation(), r[1]);
                V(tracker, "nodeDerivedPos", r, 11, n.GetDerivedPosition(), r[1]);
                Q(tracker, "nodeDerivedRot", r, 14, n.GetDerivedRotation(), r[1]);
            }

            var bodyParts = new List<Geometry>();
            player.GetObjects(e_ObjectType.e_ObjectType_Geometry, bodyParts, true);
            List<string[]> objs = G("obj");
            Assert.AreEqual(objs.Count, bodyParts.Count, "body part count");
            for (int i = 0; i < objs.Count; i++)
            {
                string[] r = objs[i];
                Geometry g = bodyParts[i];
                Assert.AreEqual(r[1], g.GetName(), "body part order");
                Assert.AreEqual(r[2], g.GetParent().GetName(), "body part parent");
                V(tracker, "objPos", r, 3, g.GetPosition(), r[1]);
                Q(tracker, "objRot", r, 6, g.GetRotation(), r[1]);
                V(tracker, "objDerivedPos", r, 10, g.GetDerivedPosition(), r[1]);
                Q(tracker, "objDerivedRot", r, 13, g.GetDerivedRotation(), r[1]);
                AABB a = g.GetAABB();
                V(tracker, "objAABB", r, 17, a.minxyz, r[1] + ".min");
                V(tracker, "objAABB", r, 20, a.maxxyz, r[1] + ".max");
            }
            string[] na = G("nodeaabb")[0];
            AABB pa = player.GetAABB();
            V(tracker, "nodeAABB", na, 2, pa.minxyz, "player.min");
            V(tracker, "nodeAABB", na, 5, pa.maxxyz, "player.max");

            AssertExact(tracker);
        }

        [Test]
        public void AseLoaderMatchesOriginalCpp()
        {
            G("mesh");
            var resources = new ResourceCache(new DirectoryFileSystem(dataRoot));
            var tracker = new DeviationTracker();

            foreach (string[] r in G("mesh"))
            {
                GeometryData data = resources.FetchGeometry(r[1]);
                int m = int.Parse(r[2]);
                MaterializedTriangleMesh mesh = data.GetTriangleMeshesRef()[m];
                string ctx = r[1] + "#" + m;
                Assert.AreEqual(int.Parse(r[3]), mesh.TriangleCount, ctx + " triangles");
                Assert.AreEqual(r[4], mesh.material.diffuseTexture ?? "", ctx + " diffuse");
                Assert.AreEqual(r[5], mesh.material.normalTexture ?? "", ctx + " normal map");
                Assert.AreEqual(r[6], mesh.material.specularTexture ?? "", ctx + " specular map");
                Assert.AreEqual(r[7], mesh.material.illuminationTexture ?? "", ctx + " illumination map");
                tracker.Add("material", F(r[8]), mesh.material.shininess, ctx + " shininess");
                tracker.Add("material", F(r[9]), mesh.material.specular_amount, ctx + " specular");
                ulong h = 1469598103934665603UL;
                for (int i = 0; i < mesh.verticesDataSize; i++) h = Fnv(h, mesh.vertices[i]);
                Assert.AreEqual(r[13], h.ToString("x16"), ctx + " vertex data hash (positions, normals, uv, tangents, bitangents)");
            }

            foreach (string[] r in G("tri"))
            {
                MaterializedTriangleMesh mesh = resources.FetchGeometry(r[1]).GetTriangleMeshesRef()[int.Parse(r[2])];
                int t = int.Parse(r[3]);
                int triangles = mesh.TriangleCount;
                int k = 4;
                for (int e = 0; e < 5; e++)
                    for (int v = 0; v < 9; v++)
                        tracker.Add("triangleData", F(r[k++]), mesh.vertices[e * triangles * 9 + t * 9 + v], r[1] + " tri " + t + " element " + e);
            }

            foreach (string[] r in G("gaabb"))
            {
                AABB a = resources.FetchGeometry(r[1]).GetAABB();
                V(tracker, "geometryAABB", r, 2, a.minxyz, r[1] + ".min");
                V(tracker, "geometryAABB", r, 5, a.maxxyz, r[1] + ".max");
            }

            AssertExact(tracker);
        }

        [Test]
        public void VertexColorsMatchOriginalCpp()
        {
            G("vcolor");
            var colors = VertexColors.GetVertexColors(new DirectoryFileSystem(dataRoot));
            string[] summary = G("vcolor")[0];
            Assert.AreEqual(int.Parse(summary[1]), colors.Count, "vertex colour count");

            ulong h = 1469598103934665603UL;
            int n = 0;
            var samples = G("vc");
            int s = 0;
            foreach (var kv in colors)
            {
                h = Fnv(h, kv.Key.x); h = Fnv(h, kv.Key.y); h = Fnv(h, kv.Key.z);
                h = Fnv(h, kv.Value.x); h = Fnv(h, kv.Value.y); h = Fnv(h, kv.Value.z);
                if (n % 97 == 0)
                {
                    string[] r = samples[s++];
                    Assert.AreEqual(F(r[1]), kv.Key.x); Assert.AreEqual(F(r[2]), kv.Key.y); Assert.AreEqual(F(r[3]), kv.Key.z);
                    Assert.AreEqual(F(r[4]), kv.Value.x); Assert.AreEqual(F(r[5]), kv.Value.y); Assert.AreEqual(F(r[6]), kv.Value.z);
                }
                n++;
            }
            Assert.AreEqual(summary[2], h.ToString("x16"), "vertex colour map hash");
        }

        [Test]
        public void AnimationApplyMatchesOriginalCpp()
        {
            G("apply");
            var fs = new DirectoryFileSystem(dataRoot);
            var resources = new ResourceCache(fs);
            Node player = LoadPlayer(resources);
            var bodyParts = new List<Geometry>();
            player.GetObjects(e_ObjectType.e_ObjectType_Geometry, bodyParts, true);
            var nodeMap = new Dictionary<string, Node>(StringComparer.Ordinal);
            AnimCollection.FillNodeMap(player, nodeMap);
            var tracker = new DeviationTracker();

            var applyRecords = new Dictionary<string, string[]>();
            foreach (string[] r in G("apply")) applyRecords[r[1] + "|" + r[2] + "|" + r[3]] = r;
            var objRecords = new Dictionary<string, string[]>();
            foreach (string[] r in G("applyobj")) objRecords[r[1] + "|" + r[2] + "|" + r[3]] = r;

            string[] applyAnims = { "media/animations/base.anim.util", "media/animations/straight.anim.util",
                "media/animations/shot/walk/090_2step.anim", "media/animations/pass/idle/000.anim", "media/animations/movement/sprint/000_idlelevel1.anim",
                "media/animations/ballcontrol/idle/045.anim", "media/animations/trap/walk/000.anim", "media/animations/sliding/sprint/000.anim" };
            int compared = 0;
            foreach (string file in applyAnims)
            {
                if (!fs.Exists(file)) continue;
                for (int mirror = 0; mirror < 2; mirror++)
                {
                    var anim = new Animation();
                    var ext = new FootballAnimationExtension(anim);
                    anim.AddExtension("football", ext);
                    anim.Load(file, fs.ReadAllText(file));
                    if (mirror == 1) anim.Mirror();
                    string name = file + (mirror == 1 ? "|m" : "");
                    ext.GetFirstTouch(out Vector3 tp, out int tf);
                    var frames = new SortedSet<int> { 0, anim.GetFrameCount() / 2, anim.GetFrameCount() - 1 };
                    if (ext.GetTouchCount() > 0) frames.Add(tf);
                    foreach (int frame in frames)
                    {
                        anim.Apply(nodeMap, frame, 0, false);
                        foreach (var kv in nodeMap)
                        {
                            string[] r = applyRecords[name + "|" + frame + "|" + kv.Key];
                            V(tracker, "applyDerivedPos", r, 4, kv.Value.GetDerivedPosition(), name + "@" + frame + " " + kv.Key);
                            Q(tracker, "applyDerivedRot", r, 7, kv.Value.GetDerivedRotation(), name + "@" + frame + " " + kv.Key);
                            compared++;
                        }
                        foreach (Geometry g in bodyParts)
                        {
                            string[] r = objRecords[name + "|" + frame + "|" + g.GetName()];
                            V(tracker, "applyBodyPartPos", r, 4, g.GetDerivedPosition(), name + "@" + frame + " " + g.GetName());
                        }
                    }
                }
            }
            Assert.AreEqual(G("apply").Count, compared, "all apply records compared");

            // smoothed in-game path: smoothing, base position/rotation, offsets, movement history
            {
                const string file = "media/animations/shot/walk/090_2step.anim";
                var anim = new Animation();
                anim.AddExtension("football", new FootballAnimationExtension(anim));
                anim.Load(file, fs.ReadAllText(file));
                var history = new List<MovementHistoryEntry>();
                var offsets = new Dictionary<string, BiasedOffset>();
                BiasedOffset off = BiasedOffset.Default; off.bias = 0.35f; off.orientation.SetAngleAxis(0.4f, new Vector3(0, 0, 1)); off.isRelative = true;
                offsets.Add("neck", off);
                BiasedOffset off2 = BiasedOffset.Default; off2.bias = 0.2f; off2.orientation.SetAngleAxis(-0.3f, new Vector3(1, 0, 0)); off2.isRelative = false;
                offsets.Add("middle", off2);

                var smoothRecords = new Dictionary<string, string[]>();
                foreach (string[] r in G("smooth")) smoothRecords[r[1] + "|" + r[2]] = r;
                int n = 0;
                for (int frame = 0; frame < anim.GetFrameCount() + 3; frame++)
                {
                    anim.Apply(nodeMap, frame, (frame * 3) % 11, true, 0.6f, new Vector3(3.0f, -2.0f, 0.0f), 0.7f, offsets, history, 10, false, true);
                    foreach (var kv in nodeMap)
                    {
                        string[] r = smoothRecords[frame + "|" + kv.Key];
                        V(tracker, "smoothPos", r, 3, kv.Value.GetPosition(), "smooth@" + frame + " " + kv.Key);
                        Q(tracker, "smoothRot", r, 6, kv.Value.GetRotation(), "smooth@" + frame + " " + kv.Key);
                        n++;
                    }
                }
                Assert.AreEqual(G("smooth").Count, n, "all smooth records compared");
            }

            AssertExact(tracker);
        }

        static AnimCollection collection;

        static AnimCollection Collection()
        {
            if (collection == null)
            {
                G("canim");
                collection = new AnimCollection();
                collection.Load(new ResourceCache(new DirectoryFileSystem(dataRoot)), "media/animations");
            }
            return collection;
        }

        [Test]
        public void AnimCollectionMatchesOriginalCpp()
        {
            AnimCollection c = Collection();
            var tracker = new DeviationTracker();
            var mismatches = new List<string>();
            void Exact(string what, string expected, string actual)
            {
                if (expected != actual && mismatches.Count < 40) mismatches.Add(what + ": expected '" + expected + "' actual '" + actual + "'");
            }

            // quadrants
            foreach (string[] r in G("quadrant"))
            {
                Quadrant q = c.GetQuadrant(int.Parse(r[1]));
                Exact("quadrant " + r[1] + " velocity", r[2], ((int)q.velocity).ToString());
                tracker.Add("quadrantAngle", F(r[3]), q.angle, "quadrant " + r[1]);
                V(tracker, "quadrantPos", r, 4, q.position, "quadrant " + r[1]);
            }

            List<string[]> anims = G("canim");
            List<Animation> mine = c.GetAnimations();
            Assert.AreEqual(anims.Count, mine.Count, "number of animations in the collection (incl. mirrored and autogenerated)");

            foreach (string[] r in anims)
            {
                int i = int.Parse(r[1]);
                Animation a = mine[i];
                Exact("anim " + i + " name", r[2], a.GetName());
                Exact("anim " + i + " frameCount", r[3], a.GetFrameCount().ToString());
                Exact("anim " + i + " type", r[4], a.GetAnimType());
                Exact("anim " + i + " currentFoot", r[5], ((int)a.GetCurrentFoot()).ToString());
            }

            string[] vars = { "type", "touch_bodypart", "touchframe", "quadrant_id", "animdifficultyfactor", "priority", "balldirection",
                              "incomingballdirection", "bumpdirection", "outgoing_special_state", "incoming_special_state",
                              "outgoing_retain_state", "incoming_retain_state", "lastditch", "triptype", "specialvar1", "specialvar2",
                              "forcedfoot", "touchfoot", "baseanim", "idlelevel", "steps" };
            var expectedVars = new Dictionary<string, string>();
            foreach (string[] r in G("cvar")) expectedVars[r[1] + "|" + r[2]] = r.Length > 3 ? r[3] : "";
            for (int i = 0; i < mine.Count; i++)
            {
                foreach (string v in vars)
                {
                    expectedVars.TryGetValue(i + "|" + v, out string expected);
                    Exact("anim " + i + " (" + mine[i].GetName() + ") var " + v, expected ?? "", mine[i].GetVariable(v));
                }
            }

            int touches = 0;
            foreach (string[] r in G("ctouch"))
            {
                int i = int.Parse(r[1]);
                var ext = (FootballAnimationExtension)mine[i].GetExtension("football");
                Assert.IsTrue(ext.GetTouch(int.Parse(r[2]), out Vector3 pos, out int frame));
                Exact("anim " + i + " touch frame", r[3], frame.ToString());
                V(tracker, "touchPosition", r, 4, pos, "anim " + i + " touch");
                touches++;
            }

            foreach (string[] r in G("ckey"))
            {
                int i = int.Parse(r[1]);
                mine[i].GetKeyFrame(r[2], int.Parse(r[3]), out Quaternion q, out Vector3 p);
                Q(tracker, "autogenKeyRot", r, 4, q, "anim " + i + " " + r[2] + "@" + r[3]);
                V(tracker, "autogenKeyPos", r, 8, p, "anim " + i + " " + r[2] + "@" + r[3]);
            }

            foreach (string[] r in G("qid"))
            {
                int i = int.Parse(r[1]);
                Exact("GetQuadrantID " + i, r[2], c.GetQuadrantID(mine[i], mine[i].GetOutgoingMovement() * 0.9f, mine[i].GetOutgoingAngle()).ToString());
            }

            TestContext.WriteLine("animations: " + mine.Count + ", touches: " + touches + ", autogen key samples: " + G("ckey").Count);
            Assert.IsEmpty(mismatches, string.Join("\n", mismatches));
            AssertExact(tracker);
        }

        [Test]
        public void CrudeSelectionMatchesOriginalCpp()
        {
            AnimCollection c = Collection();
            e_FunctionType[] types = { e_FunctionType.e_FunctionType_Movement, e_FunctionType.e_FunctionType_BallControl, e_FunctionType.e_FunctionType_Trap,
                e_FunctionType.e_FunctionType_ShortPass, e_FunctionType.e_FunctionType_LongPass, e_FunctionType.e_FunctionType_HighPass,
                e_FunctionType.e_FunctionType_Shot, e_FunctionType.e_FunctionType_Deflect, e_FunctionType.e_FunctionType_Interfere,
                e_FunctionType.e_FunctionType_Trip, e_FunctionType.e_FunctionType_Sliding, e_FunctionType.e_FunctionType_Special };
            e_Velocity[] velos = { e_Velocity.e_Velocity_Idle, e_Velocity.e_Velocity_Dribble, e_Velocity.e_Velocity_Walk, e_Velocity.e_Velocity_Sprint };

            List<string[]> crude = G("crude");
            int queryID = 0, nonEmpty = 0;
            for (int t = 0; t < types.Length; t++)
            {
                for (int v = 0; v < 4; v++)
                {
                    for (int variant = 0; variant < 4; variant++)
                    {
                        var query = new CrudeSelectionQuery();
                        query.byFunctionType = true;
                        query.functionType = types[t];
                        query.byIncomingVelocity = true;
                        query.incomingVelocity = velos[v];
                        query.incomingVelocity_Strict = (variant & 1) != 0;
                        query.incomingVelocity_ForceLinearity = (variant & 2) != 0;
                        query.incomingVelocity_NoDribbleToIdle = variant == 2;
                        query.byIncomingBodyDirection = true;
                        query.incomingBodyDirection = new Vector3(0, -1, 0).GetRotated2D(variant * 0.4f - 0.6f);
                        query.incomingBodyDirection_Strict = variant == 1;
                        query.incomingBodyDirection_ForceLinearity = variant == 3;
                        query.byOutgoingVelocity = variant == 2;
                        query.outgoingVelocity = velos[(v + 1) % 4];
                        query.bySide = variant == 3;
                        query.lookAtVecRel = new Vector3(0.3f, -1, 0).GetNormalized();
                        query.byPickupBall = variant == 1;
                        query.pickupBall = (t % 2) == 0;
                        query.allowLastDitchAnims = variant == 0;
                        query.byIncomingBallDirection = (types[t] == e_FunctionType.e_FunctionType_Trap || types[t] == e_FunctionType.e_FunctionType_Deflect) && variant != 1;
                        query.incomingBallDirection = new Vector3(0.2f, 1, -0.3f * variant).GetNormalized();
                        query.byOutgoingBallDirection = (types[t] == e_FunctionType.e_FunctionType_ShortPass || types[t] == e_FunctionType.e_FunctionType_Shot) && variant >= 2;
                        query.outgoingBallDirection = new Vector3(-0.5f, -1, 0.1f).GetNormalized();
                        query.byTripType = types[t] == e_FunctionType.e_FunctionType_Trip;
                        query.tripType = 1 + variant % 3;
                        query.heedForcedFoot = variant == 2;
                        query.strongFoot = (v % 2) != 0 ? e_Foot.e_Foot_Left : e_Foot.e_Foot_Right;
                        if (variant == 3) query.properties.Set("incoming_retain_state", "retain");

                        var dataSet = new List<int>();
                        c.CrudeSelection(dataSet, query);
                        string[] r = crude[queryID];
                        var expected = new List<int>();
                        for (int k = 2; k < r.Length; k++) expected.Add(int.Parse(r[k]));
                        CollectionAssert.AreEqual(expected, dataSet, "crude selection query " + queryID);
                        if (expected.Count > 0) nonEmpty++;
                        queryID++;
                    }
                }
            }
            Assert.Greater(nonEmpty, 50, "queries must select something");
        }
    }
}
