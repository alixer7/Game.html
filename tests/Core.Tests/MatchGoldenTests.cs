// Full match against the ORIGINAL C++ code (tools/reference/match_ref.cpp): same database, teams, seed and step
// loop; every step's match state (time, phase, possession, referee, ball, camera) and a hash of every player's
// state (animation, frame, position, movement, directions, possession numbers, man marking, dynamic role) must be
// bit-identical. Full player dumps every 100 steps help locate a divergence.

using System;
using System.Collections.Generic;
using System.Globalization;
using GameplayFootball;
using GameplayFootball.Blunted;
using NUnit.Framework;
using BVector3 = GameplayFootball.Blunted.Vector3;
using BQuaternion = GameplayFootball.Blunted.Quaternion;

namespace GameplayFootball.Tests
{
    public class MatchGoldenTests
    {
        static readonly string[] TFields =
        {
            "step", "actualTime", "matchTime", "phase", "inPlay", "inSetPiece", "goalScored", "designated", "bestTeam",
            "retainer", "score0", "score1", "refActive", "refSetPiece", "refTeam", "ball.x", "ball.y", "ball.z",
            "ballMom.x", "ballMom.y", "ballMom.z", "fading0", "fading1", "cam.x", "cam.y", "cam.z", "playersHash",
        };

        ulong hash;
        void H(uint v) { for (int i = 0; i < 4; i++) { hash ^= (v >> (i * 8)) & 0xff; hash *= 1099511628211UL; } }
        void H(int v) { H(unchecked((uint)v)); }
        void HF(float f) { H(BitConverter.SingleToUInt32Bits(f)); }
        void HV(BVector3 v) { HF(v.x); HF(v.y); HF(v.z); }

        void HashPlayer(PlayerBase p)
        {
            H(p.GetID());
            H(p.GetCurrentAnim().id);
            H(p.GetFrameNum());
            H((int)p.GetCurrentFunctionType());
            HV(p.GetPosition());
            HV(p.GetMovement());
            HV(p.GetDirectionVec());
            HV(p.GetBodyDirectionVec());
        }

        static string Fs(float f) { return BitConverter.SingleToUInt32Bits(f).ToString("x8"); }

        static List<string> PlayerRecord(PlayerBase p, Player player)
        {
            var r = new List<string> { p.GetID().ToString(), p.GetCurrentAnim().id.ToString(), p.GetFrameNum().ToString(), ((int)p.GetCurrentFunctionType()).ToString() };
            foreach (BVector3 v in new[] { p.GetPosition(), p.GetMovement(), p.GetDirectionVec(), p.GetBodyDirectionVec() }) { r.Add(Fs(v.x)); r.Add(Fs(v.y)); r.Add(Fs(v.z)); }
            if (player != null)
            {
                r.Add(player.GetTimeNeededToGetToBall_ms().ToString()); r.Add(player.HasPossession() ? "1" : "0");
                r.Add(player.GetManMarkingID().ToString()); r.Add(((int)player.GetDynamicFormationEntry().role).ToString());
            }
            else { r.Add("0"); r.Add("0"); r.Add("-1"); r.Add("-1"); }
            return r;
        }

        // floats are written with %.9g (round trip); they are compared as float bits
        static string Normalize(string goldenField, bool isFloat)
        {
            return isFloat ? Fs(GoldenData.F(goldenField)) : goldenField;
        }

        // t record (after "t"): fields 15..25 are floats; p record (after "p;step"): fields 4..15
        static bool TFieldIsFloat(int f) { return f >= 15 && f <= 25; }
        static bool PFieldIsFloat(int f) { return f >= 4 && f <= 15; }

        [TestCase("match_1_2_2024.txt.gz", 1, 2, 2024u, 0)]
        [TestCase("match_2_1_7_human.txt.gz", 2, 1, 7u, -1)]
        [TestCase("match_2_1_99_human.txt.gz", 2, 1, 99u, -1)]
        public void MatchesOriginal(string goldenFile, int team1, int team2, uint seed, int humanSide)
        {
            var golden = new List<string[]>();
            foreach (string[] rec in GoldenData.Records(goldenFile)) golden.Add(rec);

            var controllers = new List<IHIDevice> { new ScriptedHIDevice() };
            var setup = new List<SideSelection>();
            if (humanSide != 0) setup.Add(new SideSelection { controllerID = 0, side = humanSide });
            Match match = MatchTestWorld.CreateMatch(team1, team2, seed, null, controllers, setup);

            int g = 0;
            int steps = 0;
            while (g < golden.Count && golden[g][0] != "end")
            {
                string[] t = golden[g];
                Assert.AreEqual("t", t[0]);
                int step = int.Parse(t[1]);
                // GameTask::ProcessPhase: the controllers, then the match
                foreach (IHIDevice c in controllers) c.Process();
                match.Step();
                steps++;
                Assert.AreEqual(steps, step);

                var players = new List<Player>();
                match.GetActiveTeamPlayers(0, players);
                match.GetActiveTeamPlayers(1, players);
                var officials = new List<PlayerBase>();
                match.GetOfficialPlayers(officials);

                hash = 14695981039346656037UL;
                foreach (Player p in players)
                {
                    HashPlayer(p);
                    H(p.GetTimeNeededToGetToBall_ms());
                    H(p.HasPossession() ? 1 : 0);
                    H(p.GetManMarkingID());
                    H((int)p.GetDynamicFormationEntry().role);
                }
                foreach (PlayerBase o in officials) HashPlayer(o);

                RefereeBuffer buffer = match.GetRefereeBuffer();
                Player designated = match.GetDesignatedPossessionPlayer();
                Player retainer = match.GetBallRetainer();
                match.GetCamera(out BQuaternion _, out BQuaternion _, out BVector3 camPos, out float _, out float _, out float _);
                BVector3 ball = match.GetBall().Predict(0);
                BVector3 mom = match.GetBall().GetMovement();
                var mine = new List<string>
                {
                    step.ToString(), match.GetActualTime_ms().ToString(), match.GetMatchTime_ms().ToString(), ((int)match.GetMatchPhase()).ToString(),
                    match.IsInPlay() ? "1" : "0", match.IsInSetPiece() ? "1" : "0", match.IsGoalScored() ? "1" : "0",
                    (designated != null ? designated.GetID() : -1).ToString(), match.GetBestPossessionTeamID().ToString(),
                    (retainer != null ? retainer.GetID() : -1).ToString(), match.GetScore(0).ToString(), match.GetScore(1).ToString(),
                    buffer.active ? "1" : "0", ((int)buffer.desiredSetPiece).ToString(), buffer.teamID.ToString(),
                    Fs(ball.x), Fs(ball.y), Fs(ball.z), Fs(mom.x), Fs(mom.y), Fs(mom.z),
                    Fs(match.GetTeam(0).GetFadingTeamPossessionAmount()), Fs(match.GetTeam(1).GetFadingTeamPossessionAmount()),
                    Fs(camPos.x), Fs(camPos.y), Fs(camPos.z), hash.ToString("x16"),
                };
                for (int f = 0; f < mine.Count; f++)
                {
                    string expected = Normalize(t[f + 1], TFieldIsFloat(f));
                    if (expected != mine[f])
                    {
                        Assert.Fail($"step {step}: {TFields[f]} differs: original {t[f + 1]} ({expected}), port {mine[f]}\n" +
                                    $"original: {string.Join(";", t)}\nport:     {string.Join(";", mine)}");
                    }
                }
                g++;

                // full player dumps
                var all = new List<(PlayerBase, Player)>();
                foreach (Player p in players) all.Add((p, p));
                foreach (PlayerBase o in officials) all.Add((o, null));
                int k = 0;
                while (g < golden.Count && golden[g][0] == "p")
                {
                    string[] pr = golden[g];
                    List<string> port = PlayerRecord(all[k].Item1, all[k].Item2);
                    for (int f = 0; f < port.Count; f++)
                    {
                        string expected = Normalize(pr[f + 2], PFieldIsFloat(f));
                        if (expected != port[f]) Assert.Fail($"step {step}: player record {k} field {f} differs\noriginal: {string.Join(";", pr)}\nport:     {string.Join(";", port)}");
                    }
                    k++;
                    g++;
                }
            }

            Assert.AreEqual("end", golden[g][0]);
            Assert.AreEqual(Fs(GoldenData.F(golden[g][1])), Fs(BluntMath.random(0.0f, 1.0f)), "random generator state after the match");
            TestContext.WriteLine($"{steps} steps identical; score {match.GetScore(0)} - {match.GetScore(1)}, match time {match.GetMatchTime_ms() / 1000} s");
        }
    }
}
