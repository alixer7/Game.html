// Replays tests/golden/anim.txt.gz (dumped by the ORIGINAL blunted2 Animation loader, see
// tools/reference/anim_ref.cpp) against the C# Animation port, for every animation file, plain and
// mirrored, loaded the way AnimCollection::Load does it.

using System;
using System.Collections.Generic;
using System.IO;
using GameplayFootball.Blunted;
using NUnit.Framework;
using Vector3 = GameplayFootball.Blunted.Vector3;
using Quaternion = GameplayFootball.Blunted.Quaternion;

namespace GameplayFootball.Tests
{
    public class AnimationGoldenTests
    {
        sealed class Loaded
        {
            public Animation animation;
            public FootballAnimationExtension extension;
        }

        static Loaded Load(string root, string rel, bool mirror)
        {
            var animation = new Animation();
            var extension = new FootballAnimationExtension(animation);
            animation.AddExtension("football", extension);
            string contents = File.ReadAllText(Path.Combine(root, rel));
            animation.Load(root + "/" + rel, contents);
            if (mirror) animation.Mirror();
            return new Loaded { animation = animation, extension = extension };
        }

        [Test]
        public void AnimationLoaderMatchesOriginalCpp()
        {
            string root = GoldenData.FixtureDirectory("data") + "/media/animations";
            var tracker = new DeviationTracker();
            var loaded = new Dictionary<string, Loaded>();
            int anims = 0, touches = 0, keys = 0, vars = 0;
            var mismatches = new List<string>();

            Loaded Get(string rel, string mirror)
            {
                string id = rel + "|" + mirror;
                if (!loaded.TryGetValue(id, out Loaded l))
                {
                    l = Load(root, rel, mirror == "1");
                    loaded[id] = l;
                }
                return l;
            }

            void Exact(string what, string expected, string actual)
            {
                if (expected != actual && mismatches.Count < 50) mismatches.Add(what + ": expected '" + expected + "' actual '" + actual + "'");
            }

            foreach (string[] r in GoldenData.Records("anim.txt.gz"))
            {
                Loaded l = Get(r[1], r[2]);
                Animation a = l.animation;
                string ctx = r[1] + (r[2] == "1" ? " (mirror)" : "");
                switch (r[0])
                {
                    case "anim":
                    {
                        anims++;
                        string name = a.GetName().Substring(root.Length + 1);
                        Exact(ctx + " name", r[3], name);
                        Exact(ctx + " frameCount", r[4], a.GetFrameCount().ToString());
                        Exact(ctx + " effectiveFrameCount", r[5], a.GetEffectiveFrameCount().ToString());
                        Exact(ctx + " type", r[6], a.GetAnimType());
                        Exact(ctx + " currentFoot", r[7], ((int)a.GetCurrentFoot()).ToString());
                        Exact(ctx + " outgoingFoot", r[8], ((int)a.GetOutgoingFoot()).ToString());
                        break;
                    }
                    case "derived":
                    {
                        int k = 3;
                        void V(string what, Vector3 v)
                        {
                            tracker.Add(what, GoldenData.F(r[k]), v.x, ctx + " " + what + ".x");
                            tracker.Add(what, GoldenData.F(r[k + 1]), v.y, ctx + " " + what + ".y");
                            tracker.Add(what, GoldenData.F(r[k + 2]), v.z, ctx + " " + what + ".z");
                            k += 3;
                        }
                        void F(string what, float f) { tracker.Add(what, GoldenData.F(r[k]), f, ctx + " " + what); k++; }
                        V("translation", a.GetTranslation());
                        V("incomingMovement", a.GetIncomingMovement());
                        F("incomingVelocity", a.GetIncomingVelocity());
                        V("outgoingMovement", a.GetOutgoingMovement());
                        F("outgoingVelocity", a.GetOutgoingVelocity());
                        V("rangedOutgoingMovement", a.GetRangedOutgoingMovement());
                        V("outgoingDirection", a.GetOutgoingDirection());
                        F("outgoingAngle", a.GetOutgoingAngle());
                        F("incomingBodyAngle", a.GetIncomingBodyAngle());
                        F("outgoingBodyAngle", a.GetOutgoingBodyAngle());
                        V("incomingBodyDirection", a.GetIncomingBodyDirection());
                        V("outgoingBodyDirection", a.GetOutgoingBodyDirection());
                        break;
                    }
                    case "var":
                        vars++;
                        Exact(ctx + " var " + r[3], r.Length > 4 ? r[4] : "", a.GetVariable(r[3]));
                        break;
                    case "touch":
                    {
                        touches++;
                        int index = int.Parse(r[3]);
                        Assert.IsTrue(l.extension.GetTouch(index, out Vector3 pos, out int frame), ctx + " touch " + index);
                        Exact(ctx + " touch frame " + index, r[4], frame.ToString());
                        tracker.Add("touchPosition", GoldenData.F(r[5]), pos.x, ctx + " touch.x");
                        tracker.Add("touchPosition", GoldenData.F(r[6]), pos.y, ctx + " touch.y");
                        tracker.Add("touchPosition", GoldenData.F(r[7]), pos.z, ctx + " touch.z");
                        break;
                    }
                    case "key":
                    {
                        keys++;
                        string node = r[3];
                        int frame = int.Parse(r[4]);
                        bool exact = a.GetKeyFrame(node, frame, out Quaternion q, out Vector3 p);
                        string kctx = ctx + " " + node + "@" + frame;
                        Exact(kctx + " exact", r[5], exact ? "1" : "0");
                        tracker.Add("keyOrientation", GoldenData.F(r[6]), q.x, kctx + " qx");
                        tracker.Add("keyOrientation", GoldenData.F(r[7]), q.y, kctx + " qy");
                        tracker.Add("keyOrientation", GoldenData.F(r[8]), q.z, kctx + " qz");
                        tracker.Add("keyOrientation", GoldenData.F(r[9]), q.w, kctx + " qw");
                        tracker.Add("keyPosition", GoldenData.F(r[10]), p.x, kctx + " px");
                        tracker.Add("keyPosition", GoldenData.F(r[11]), p.y, kctx + " py");
                        tracker.Add("keyPosition", GoldenData.F(r[12]), p.z, kctx + " pz");
                        break;
                    }
                }
            }

            TestContext.WriteLine("animations: " + anims + " (incl. mirrored), touches: " + touches + ", variables: " + vars + ", sampled keys: " + keys);
            TestContext.WriteLine(tracker.Report());

            Assert.IsEmpty(mismatches, string.Join("\n", mismatches));
            Assert.Greater(anims, 500);
            Assert.Greater(touches, 100);
            foreach (var kv in tracker.MaxAbs)
            {
                // expected bit-exact on glibc; the tolerance only allows for libm ulp differences on other platforms
                Assert.LessOrEqual(kv.Value, 1e-5, kv.Key + ": " + tracker.Worst[kv.Key]);
            }
        }
    }
}
