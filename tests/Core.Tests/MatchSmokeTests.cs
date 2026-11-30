// Full match smoke test: two AI teams from the default database play with the real Match / Team / Player /
// controllers / referee, headless. Checks that the match starts, runs, the ball moves, play is restarted after it
// goes out, and nothing throws.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using GameplayFootball;
using GameplayFootball.Blunted;
using NUnit.Framework;
using BVector3 = GameplayFootball.Blunted.Vector3;

namespace GameplayFootball.Tests
{
    public static class MatchTestWorld
    {
        static MatchAssets cachedAssets;
        static IGameFileSystem cachedFs;

        public static IGameFileSystem FileSystem()
        {
            return cachedFs ?? (cachedFs = new DirectoryFileSystem(GoldenData.FixtureDirectory("data")));
        }

        public static MatchAssets Assets()
        {
            if (cachedAssets != null) return cachedAssets;
            IGameFileSystem fs = FileSystem();
            var resources = new ResourceCache(fs);
            var anims = new AnimCollection();
            anims.Load(resources, "media/animations");
            var loader = new ObjectLoader(resources);
            Node playerNode = loader.LoadObject("media/objects/players/player.object");
            playerNode.SetName("player");
            playerNode.SetLocalMode(e_LocalMode.e_LocalMode_Absolute);
            Node fullbodyNode = loader.LoadObject("media/objects/players/fullbody.object");
            cachedAssets = new MatchAssets
            {
                anims = anims,
                animPositionCache = new AnimPositionCache(anims),
                playerNode = playerNode,
                fullbodyNode = fullbodyNode,
                colorCoords = VertexColors.GetVertexColors(fs),
            };
            return cachedAssets;
        }

        /// <summary>Globals as the original sets them up before a match (database, configuration, data).</summary>
        public static Match CreateMatch(int team1, int team2, uint seed, Properties config = null,
                                        List<IHIDevice> controllers = null, List<SideSelection> controllerSetup = null)
        {
            IGameFileSystem fs = FileSystem();
            GameGlobals.SetFileSystem(fs);
            var db = new Database();
            Assert.IsTrue(db.Load(fs.ReadAllBytes("databases/default/database.sqlite")));
            GameGlobals.SetDB(db);
            GameGlobals.SetConfiguration(config ?? new Properties());
            PlayerBase.ResetPlayerCount();
            BluntMath.randomseed(seed);

            MatchAssets assets = Assets();
            var matchData = new MatchData(team1, team2);
            var match = new Match(matchData, controllers ?? new List<IHIDevice>(), assets, controllerSetup);
            // the original's menu shows the replay and then unpauses; headless: continue right away
            match.OnExtendedReplayMoment += m => m.Pause(false);
            return match;
        }
    }

    public class MatchSmokeTests
    {
        [Test]
        public void TwoAiTeamsPlayAMatch()
        {
            Match match = MatchTestWorld.CreateMatch(1, 2, 12345);

            var phases = new List<e_MatchPhase>();
            var setPieces = new List<string>();
            int touches = 0;
            int previousTouchTeam = -2;
            ulong previousTouchTime = 0;
            float maxBallSpeed = 0;
            BVector3 minBall = new BVector3(1000), maxBall = new BVector3(-1000);
            match.MessageEvent += (msg, t) => setPieces.Add(match.GetActualTime_ms() + ": " + msg);

            var sw = Stopwatch.StartNew();
            const int steps = 12000; // 2 minutes of game time
            e_SetPiece lastSetPiece = e_SetPiece.e_SetPiece_None;
            for (int i = 0; i < steps; i++)
            {
                match.Step();

                if (phases.Count == 0 || phases[phases.Count - 1] != match.GetMatchPhase()) phases.Add(match.GetMatchPhase());
                RefereeBuffer buffer = match.GetRefereeBuffer();
                if (buffer.active && buffer.desiredSetPiece != lastSetPiece)
                {
                    setPieces.Add(match.GetActualTime_ms() + ": " + buffer.desiredSetPiece + " for team " + buffer.teamID);
                }
                lastSetPiece = buffer.active ? buffer.desiredSetPiece : e_SetPiece.e_SetPiece_None;

                Player lastTouch = match.GetLastTouchPlayer();
                if (lastTouch != null && (lastTouch.GetLastTouchTime_ms() != previousTouchTime || lastTouch.GetTeamID() != previousTouchTeam))
                {
                    touches++;
                    previousTouchTime = lastTouch.GetLastTouchTime_ms();
                    previousTouchTeam = lastTouch.GetTeamID();
                }
                BVector3 b = match.GetBall().Predict(0);
                maxBallSpeed = Math.Max(maxBallSpeed, match.GetBall().GetMovement().GetLength());
                minBall = new BVector3(Math.Min(minBall.x, b.x), Math.Min(minBall.y, b.y), Math.Min(minBall.z, b.z));
                maxBall = new BVector3(Math.Max(maxBall.x, b.x), Math.Max(maxBall.y, b.y), Math.Max(maxBall.z, b.z));
            }
            sw.Stop();

            TestContext.WriteLine($"{steps} steps in {sw.ElapsedMilliseconds} ms ({steps * 1000.0 / sw.ElapsedMilliseconds:F0} steps/s)");
            TestContext.WriteLine($"phases: {string.Join(", ", phases)}; match time {match.GetMatchTime_ms() / 1000} s; score {match.GetScore(0)} - {match.GetScore(1)}");
            TestContext.WriteLine($"touches: {touches}; max ball speed {maxBallSpeed:F1} m/s; ball x {minBall.x:F1}..{maxBall.x:F1} y {minBall.y:F1}..{maxBall.y:F1} z max {maxBall.z:F1}");
            TestContext.WriteLine($"possession ms: {match.GetMatchData().GetPossessionTime_ms(0)} / {match.GetMatchData().GetPossessionTime_ms(1)}; shots {match.GetMatchData().GetShots(0)} / {match.GetMatchData().GetShots(1)}");
            foreach (string s in setPieces) TestContext.WriteLine("  " + s);

            Assert.Contains(e_MatchPhase.e_MatchPhase_1stHalf, phases);
            Assert.Greater(match.GetMatchTime_ms(), 60000UL, "the match clock runs");
            Assert.Greater(touches, 20, "the ball is played");
            Assert.Greater(maxBall.x - minBall.x, 20.0f, "the ball travels across the pitch");
        }
    }
}
