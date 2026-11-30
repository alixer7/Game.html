// Replays tests/golden/humanoid.txt.gz: the ORIGINAL HumanoidBase / Humanoid / humanoid_utils / MentalImage
// (tools/reference/humanoid_ref.cpp, built with clang) against the C# port, step by step, in 7 scenarios
// (run, dribble, trap, short pass, high pass, shot, goalkeeper deflect + ball retain).
//
// Every step compares: animation id / frame / touch frame / function type, position, angle, movement, body
// direction, ball position + momentum, action smuggle, rotation smuggle, retainer, last touch, and a hash over the
// complete skeleton pose after Put() (all node derived positions + rotations). Exact equality is required.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using GameplayFootball.Blunted;
using NUnit.Framework;
using Vector3 = GameplayFootball.Blunted.Vector3;
using Quaternion = GameplayFootball.Blunted.Quaternion;

namespace GameplayFootball.Tests
{
    public class HumanoidGoldenTests
    {
        static ulong Fnv(ulong h, uint bits) { for (int i = 0; i < 4; i++) { h ^= (bits >> (i * 8)) & 0xff; h *= 1099511628211UL; } return h; }
        static ulong FnvF(ulong h, float f) { return Fnv(h, unchecked((uint)BitConverter.SingleToInt32Bits(f))); }

        static ulong PoseHash(Humanoid humanoid)
        {
            Dictionary<string, Node> nodeMap = humanoid.GetNodeMap();
            var names = new List<string>(nodeMap.Keys);
            names.Sort(string.CompareOrdinal); // std::map<std::string, ...> order
            ulong hash = 1469598103934665603UL;
            foreach (string name in names)
            {
                Vector3 p = nodeMap[name].GetDerivedPosition();
                Quaternion q = nodeMap[name].GetDerivedRotation();
                hash = FnvF(hash, p.x); hash = FnvF(hash, p.y); hash = FnvF(hash, p.z);
                hash = FnvF(hash, q.x); hash = FnvF(hash, q.y); hash = FnvF(hash, q.z); hash = FnvF(hash, q.w);
            }
            return hash;
        }

        sealed class Mismatch
        {
            public readonly List<string> fields = new List<string>();
        }

        static void Cmp(Mismatch m, string field, string expected, float actual)
        {
            float e = GoldenData.F(expected);
            if (!(e == actual || (float.IsNaN(e) && float.IsNaN(actual))))
                m.fields.Add(field + " expected=" + expected + " actual=" + actual.ToString("R", CultureInfo.InvariantCulture));
        }

        static void CmpV(Mismatch m, string field, string[] r, int index, Vector3 actual)
        {
            Cmp(m, field + ".x", r[index], actual.x);
            Cmp(m, field + ".y", r[index + 1], actual.y);
            Cmp(m, field + ".z", r[index + 2], actual.z);
        }

        static void CmpI(Mismatch m, string field, string expected, long actual)
        {
            if (long.Parse(expected, CultureInfo.InvariantCulture) != actual) m.fields.Add(field + " expected=" + expected + " actual=" + actual);
        }

        [Test]
        public void HumanoidMatchesOriginalCppStepByStep()
        {
            var steps = new Dictionary<string, List<string[]>>();
            var ends = new Dictionary<string, string[]>();
            foreach (string[] r in GoldenData.Records("humanoid.txt.gz"))
            {
                if (r[0] == "h")
                {
                    if (!steps.TryGetValue(r[1], out var l)) steps[r[1]] = l = new List<string[]>();
                    l.Add(r);
                }
                else if (r[0] == "end") ends[r[1]] = r;
            }

            var fs = new DirectoryFileSystem(GoldenData.FixtureDirectory("data"));
            var resources = new ResourceCache(fs);
            var anims = new AnimCollection();
            anims.Load(resources, "media/animations");
            var positionCache = new AnimPositionCache(anims);

            var loader = new ObjectLoader(resources);
            Node playerNode = loader.LoadObject("media/objects/players/player.object");
            playerNode.SetName("player");
            playerNode.SetLocalMode(e_LocalMode.e_LocalMode_Absolute);

            var report = new StringBuilder();
            int failedScenarios = 0;
            int comparedSteps = 0;

            for (int s = 0; s < HumanoidScenario.All.Length; s++)
            {
                HumanoidScenario sc = HumanoidScenario.All[s];
                List<string[]> expected = steps[sc.name];
                Assert.AreEqual(sc.steps, expected.Count, sc.name + ": step count");

                BluntMath.randomseed((uint)(s + 1));

                var match = new TestMatch(positionCache);
                var home = new TestPlayer(match, match.teams[0], 0) { scenario = sc, role = sc.role };
                var opp = new TestPlayer(match, match.teams[1], 100) { scenario = sc, fixedPosition = sc.oppPos };
                match.players[0] = home;
                match.players[1] = opp;
                match.teams[0].designatedPlayer = home;
                match.teams[1].designatedPlayer = opp;
                match.teams[0].bestPossessionPlayerID = 0;
                match.teams[1].bestPossessionPlayerID = 100;
                match.designatedPossessionPlayer = home;

                // headless: no fullbody mesh (the skeleton receives the same preparation poses)
                var humanoid = new Humanoid(home, playerNode, null, null, anims, fs);
                home.humanoid = humanoid;
                humanoid.ResetPosition(sc.playerPos, sc.focusPos);

                match.ball.SetPosition(sc.ballPos);
                match.ball.SetMomentum(sc.ballMomentum);

                int touches = 0;
                ulong previousTouchTime = 0;
                Mismatch first = null;
                int firstStep = -1;
                for (int step = 0; step < sc.steps; step++)
                {
                    match.ball.Process();
                    match.TakeMentalImageSnapshot();
                    humanoid.Process();
                    match.actualTime_ms += 10;

                    ulong snapshotTime_ms = (ulong)(step + 1) * 10;
                    humanoid.PreparePutBuffers(snapshotTime_ms);
                    match.previousPutTime_ms = snapshotTime_ms;
                    humanoid.FetchPutBuffers(snapshotTime_ms);
                    humanoid.Put();

                    if (home.GetLastTouchTime_ms() != previousTouchTime) { touches++; previousTouchTime = home.GetLastTouchTime_ms(); }

                    string[] r = expected[step];
                    var m = new Mismatch();
                    Anim anim = humanoid.GetCurrentAnim();
                    CmpI(m, "animID", r[3], anim.id);
                    CmpI(m, "frame", r[4], anim.frameNum);
                    CmpI(m, "touchFrame", r[5], anim.touchFrame);
                    CmpI(m, "functionType", r[6], (int)anim.functionType);
                    CmpV(m, "position", r, 7, humanoid.GetPosition());
                    Cmp(m, "angle", r[10], humanoid.GetAngle());
                    CmpV(m, "movement", r, 11, humanoid.GetMovement());
                    CmpV(m, "bodyDirection", r, 14, humanoid.GetBodyDirectionVec());
                    CmpV(m, "ball.position", r, 17, match.ball.Predict(0));
                    CmpV(m, "ball.momentum", r, 20, match.ball.GetMovement());
                    CmpV(m, "actionSmuggleOffset", r, 23, anim.actionSmuggleOffset);
                    Cmp(m, "rotationSmuggleOffset", r[26], anim.rotationSmuggleOffset);
                    CmpI(m, "retained", r[27], match.GetBallRetainer() == home ? 1 : 0);
                    CmpI(m, "lastTouchTime", r[28], (long)home.GetLastTouchTime_ms());
                    CmpI(m, "lastTouchType", r[29], (int)home.GetLastTouchType());
                    ulong hash = PoseHash(humanoid);
                    if (ulong.Parse(r[30], CultureInfo.InvariantCulture) != hash) m.fields.Add("poseHash expected=" + r[30] + " actual=" + hash);
                    comparedSteps++;

                    if (m.fields.Count > 0 && first == null)
                    {
                        first = m;
                        firstStep = step;
                        // stop here: everything after the first divergence is a consequence of it
                        break;
                    }
                }

                string[] end = ends[sc.name];
                if (first == null)
                {
                    float rnd = BluntMath.random(0.0f, 1.0f);
                    if (GoldenData.F(end[2]) != rnd) { first = new Mismatch(); first.fields.Add("random state after scenario expected=" + end[2] + " actual=" + rnd.ToString("R", CultureInfo.InvariantCulture)); }
                    if (int.Parse(end[3], CultureInfo.InvariantCulture) != match.shots[0]) { first = first ?? new Mismatch(); first.fields.Add("shots"); }
                    if (int.Parse(end[4], CultureInfo.InvariantCulture) != touches) { first = first ?? new Mismatch(); first.fields.Add("touches"); }
                }

                if (first != null)
                {
                    failedScenarios++;
                    report.AppendLine(sc.name + ": first mismatch at step " + firstStep + " (anim " + humanoid.GetCurrentAnim().anim.GetName() + "):");
                    foreach (string f in first.fields) report.AppendLine("    " + f);
                }
                else
                {
                    report.AppendLine(sc.name + ": " + sc.steps + " steps identical, " + touches + " ball touches, shots " + match.shots[0]);
                }
            }

            TestContext.WriteLine(report.ToString());
            Assert.AreEqual(0, failedScenarios, report.ToString());
            Assert.Greater(comparedSteps, 2000);
        }
    }
}
