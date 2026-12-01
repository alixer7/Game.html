// Measurements of the "modern" gameplay profile (GameplayProfile.Modern) against the original ("classic"):
//  * free 360-degree movement: the controlled player's direction error for stick directions all around the clock,
//  * responsiveness: time from a stick change until the player runs within 20 degrees of it,
//  * aim assistance: a pass goes where the stick points, with at most 10% pull towards a team mate,
//  * realistic top speeds and body masses,
//  * a full modern match with a scripted human runs without errors.
// Classic stays bit-exact with the original (MatchGoldenTests); these tests only use the modern profile or compare.

using System;
using System.Collections.Generic;
using System.Linq;
using GameplayFootball;
using GameplayFootball.Blunted;
using NUnit.Framework;
using BVector3 = GameplayFootball.Blunted.Vector3;

namespace GameplayFootball.Tests
{
    /// <summary>A gamepad / touch stick driven by the test: any analog direction and deflection, buttons on demand.</summary>
    public sealed class ProbeHIDevice : IHIDevice
    {
        readonly bool[] pending = new bool[(int)e_ButtonFunction.e_ButtonFunction_Size];
        readonly bool[] state = new bool[(int)e_ButtonFunction.e_ButtonFunction_Size];
        readonly bool[] previous = new bool[(int)e_ButtonFunction.e_ButtonFunction_Size];
        public BVector3 stick;

        public ProbeHIDevice()
        {
            deviceType = e_HIDeviceType.e_HIDeviceType_Gamepad;
            identifier = "probe";
        }

        public void Press(e_ButtonFunction b, bool down) { pending[(int)b] = down; }

        public override void LoadConfig() { }
        public override void SaveConfig() { }
        public override void Process()
        {
            for (int i = 0; i < state.Length; i++) { previous[i] = state[i]; state[i] = pending[i]; }
        }
        public override bool GetButton(e_ButtonFunction buttonFunction) { return state[(int)buttonFunction]; }
        public override float GetButtonValue(e_ButtonFunction buttonFunction) { return state[(int)buttonFunction] ? 1.0f : 0.0f; }
        public override void SetButton(e_ButtonFunction buttonFunction, bool newState) { state[(int)buttonFunction] = newState; }
        public override bool GetPreviousButtonState(e_ButtonFunction buttonFunction) { return previous[(int)buttonFunction]; }
        public override BVector3 GetDirection() { return stick; }
    }

    public class ModernControlTests
    {
        static Properties Config(string profile)
        {
            var config = new Properties();
            config.Set("gameplay_profile", profile);
            return config;
        }

        static Match CreateHumanMatch(string profile, ProbeHIDevice device, uint seed = 4242)
        {
            var controllers = new List<IHIDevice> { device };
            var setup = new List<SideSelection> { new SideSelection { controllerID = 0, side = -1 } };
            return MatchTestWorld.CreateMatch(1, 2, seed, Config(profile), controllers, setup);
        }

        /// <summary>One game step as the game loop does it: the controllers first (GameTask), then the match.</summary>
        static void Step(Match match, IHIDevice device)
        {
            device.Process();
            match.Step();
        }

        static HumanGamer Gamer(Match match)
        {
            for (int t = 0; t < 2; t++)
            {
                List<HumanGamer> gamers = match.GetTeam(t).GetHumanGamers();
                if (gamers.Count > 0) return gamers[0];
            }
            return null;
        }

        static float Deg(float rad) { return rad * 180.0f / (float)Math.PI; }

        static double Percentile(List<double> values, double p)
        {
            if (values.Count == 0) return double.NaN;
            var sorted = values.OrderBy(v => v).ToList();
            int i = (int)Math.Round((sorted.Count - 1) * p);
            return sorted[Math.Clamp(i, 0, sorted.Count - 1)];
        }

        /// <summary>The human team has to take its own set pieces: tap pass until the ball is in play again.</summary>
        static void ResumePlay(Match match, ProbeHIDevice device)
        {
            int guard = 0;
            while ((!match.IsInPlay() || match.IsInSetPiece()) && guard < 3000)
            {
                device.stick = new BVector3(0);
                device.Press(e_ButtonFunction.e_ButtonFunction_ShortPass, guard % 60 < 8);
                Step(match, device);
                guard++;
            }
            device.Press(e_ButtonFunction.e_ButtonFunction_ShortPass, false);
        }

        sealed class DirectionStats
        {
            public readonly List<double> latency_ms = new List<double>();
            public readonly List<double> steadyError_deg = new List<double>();
            public readonly List<double> latencySmallTurn_ms = new List<double>(), latencyMediumTurn_ms = new List<double>(), latencyLargeTurn_ms = new List<double>();
            public readonly double[] binError = new double[12];
            public readonly int[] binCount = new int[12];
            public int trials, missed, reasonNotInPlay, reasonSetPiece, reasonSwitch;
            public readonly List<string> failures = new List<string>();
        }

        /// <summary>Holds the stick in random directions (continuous angles) for 1.2 s each and measures how fast and
        /// how exactly the controlled player follows.</summary>
        static DirectionStats MeasureDirections(string profile, bool sprint, int trialCount, uint seed)
        {
            var device = new ProbeHIDevice();
            Match match = CreateHumanMatch(profile, device, seed);
            var rng = new Random((int)seed);
            var stats = new DirectionStats();

            // until the kick off has been taken and play runs
            ResumePlay(match, device);
            for (int i = 0; i < 200; i++) Step(match, device);

            const int holdSteps = 120;  // 1.2 s
            const int steadyFrom = 80;  // steady state: the last 0.4 s
            for (int trial = 0; trial < trialCount; trial++)
            {
                ResumePlay(match, device);
                float angle = (float)(rng.NextDouble() * 2.0 * Math.PI);
                var target = new BVector3((float)Math.Cos(angle), (float)Math.Sin(angle), 0);
                device.stick = target;
                device.Press(e_ButtonFunction.e_ButtonFunction_Sprint, sprint);

                Player selected = Gamer(match).GetSelectedPlayer();
                bool valid = selected != null;
                BVector3 startDirection = selected != null ? selected.GetDirectionVec() : new BVector3(1, 0, 0);
                double latency = -1;
                double errorSum = 0;
                int errorCount = 0;
                for (int s = 0; s < holdSteps; s++)
                {
                    Step(match, device);
                    if (!valid) continue;
                    if (!match.IsInPlay()) { stats.reasonNotInPlay++; valid = false; continue; }
                    if (match.IsInSetPiece()) { stats.reasonSetPiece++; valid = false; continue; }
                    if (Gamer(match).GetSelectedPlayer() != selected) { stats.reasonSwitch++; valid = false; continue; }
                    BVector3 movement = selected.GetMovement();
                    if (movement.GetLength() < GameDefines.idleDribbleSwitch) continue;
                    float error = Math.Abs(Deg(movement.GetNormalized(0).GetAngle2D(target)));
                    if (latency < 0 && error < 20.0f) latency = (s + 1) * 10;
                    if (s >= steadyFrom) { errorSum += error; errorCount++; }
                }
                if (!valid) continue;
                stats.trials++;
                float turn = Math.Abs(Deg(startDirection.GetAngle2D(target)));
                if (latency < 0) { stats.missed++; latency = holdSteps * 10; }
                stats.latency_ms.Add(latency);
                (turn < 60 ? stats.latencySmallTurn_ms : turn < 120 ? stats.latencyMediumTurn_ms : stats.latencyLargeTurn_ms).Add(latency);
                if (errorCount > 0)
                {
                    double steady = errorSum / errorCount;
                    if (steady > 25 && stats.failures.Count < 12)
                    {
                        BVector3 ball = match.GetBall().Predict(0).Get2D();
                        stats.failures.Add($"angle {Deg(angle):F0} err {steady:F0} poss {selected.HasPossession()} designated {match.GetDesignatedPossessionPlayer() == selected} " +
                                           $"ballDist {(ball - selected.GetPosition()).GetLength():F1} func {selected.GetCurrentFunctionType()} velo {selected.GetMovement().GetLength():F1} " +
                                           $"moveDir {Deg(selected.GetMovement().GetNormalized(0).GetAngle2D(new BVector3(1, 0, 0))):F0} pos {selected.GetPosition().x:F0},{selected.GetPosition().y:F0}");
                    }
                    stats.steadyError_deg.Add(steady);
                    int bin = (int)(((angle / (2 * Math.PI)) * 12) % 12);
                    stats.binError[bin] += steady;
                    stats.binCount[bin]++;
                }
            }
            return stats;
        }

        static void Report(string name, DirectionStats s)
        {
            TestContext.WriteLine($"{name}: {s.trials} trials, latency (to within 20 deg) median {Percentile(s.latency_ms, 0.5):F0} ms, p90 {Percentile(s.latency_ms, 0.9):F0} ms, " +
                                  $"never reached {s.missed} (skipped: not in play {s.reasonNotInPlay}, set piece {s.reasonSetPiece}, switched {s.reasonSwitch}); steady error median {Percentile(s.steadyError_deg, 0.5):F1} deg, p90 {Percentile(s.steadyError_deg, 0.9):F1} deg");
            TestContext.WriteLine($"   latency median by turn: < 60 deg {Percentile(s.latencySmallTurn_ms, 0.5):F0} ms ({s.latencySmallTurn_ms.Count}), 60-120 deg {Percentile(s.latencyMediumTurn_ms, 0.5):F0} ms ({s.latencyMediumTurn_ms.Count}), > 120 deg {Percentile(s.latencyLargeTurn_ms, 0.5):F0} ms ({s.latencyLargeTurn_ms.Count})");
            var bins = new List<string>();
            for (int b = 0; b < 12; b++) bins.Add(s.binCount[b] > 0 ? $"{b * 30,3}:{s.binError[b] / s.binCount[b],5:F1}" : $"{b * 30,3}:  -  ");
            TestContext.WriteLine("   steady error per stick direction (deg): " + string.Join(" ", bins));
            foreach (string f in s.failures) TestContext.WriteLine("   off: " + f);
        }

        [Test]
        public void ModernMovementFollowsTheStickInEveryDirection()
        {
            DirectionStats classic = MeasureDirections("classic", false, 60, 7);
            DirectionStats modern = MeasureDirections("modern", false, 60, 7);
            DirectionStats modernSprint = MeasureDirections("modern", true, 60, 11);
            Report("classic (run)", classic);
            Report("modern  (run)", modern);
            Report("modern  (sprint)", modernSprint);

            Assert.Greater(modern.trials, 30, "not enough valid trials");
            Assert.Greater(modernSprint.trials, 30, "not enough valid trials");
            foreach (DirectionStats m in new[] { modern, modernSprint })
            {
                // free 360 degrees: the player ends up running where the stick points, whatever the angle
                Assert.Less(Percentile(m.steadyError_deg, 0.5), 3.0, "modern: median steady direction error");
                double within15 = m.steadyError_deg.Count(e => e < 15.0) / (double)m.steadyError_deg.Count;
                Assert.Greater(within15, 0.85, "modern: share of stick directions followed within 15 degrees");
                // responsive: much faster than the original
                Assert.Less(Percentile(m.latency_ms, 0.5), 0.7 * Percentile(classic.latency_ms, 0.5), "modern should turn clearly faster than classic");
            }
            Assert.Less(Percentile(modern.latency_ms, 0.9), Percentile(classic.latency_ms, 0.9), "modern: slowest turns faster than classic");
            Assert.Less(Percentile(modern.steadyError_deg, 0.9), Percentile(classic.steadyError_deg, 0.9), "modern: more exact than classic");
        }

        [Test]
        public void ModernPassAssistIsAtMostTenPercent()
        {
            foreach (string profile in new[] { "classic", "modern" })
            {
                var device = new ProbeHIDevice();
                Match match = CreateHumanMatch(profile, device);
                for (int i = 0; i < 800; i++) Step(match, device);
                Player passer = Gamer(match).GetSelectedPlayer();
                Assert.NotNull(passer);
                GameplayProfile p = match.GetGameplayProfile();

                var pulls = new List<double>();
                var rng = new Random(3);
                for (int trial = 0; trial < 64; trial++)
                {
                    float angle = (float)(rng.NextDouble() * 2.0 * Math.PI);
                    var input = new BVector3((float)Math.Cos(angle), (float)Math.Sin(angle), 0);
                    float inputPower = (float)(0.15 + rng.NextDouble() * 0.7);
                    BVector3 direction = new BVector3(0);
                    float power = 0;
                    Player target = null;
                    AIfunctions.AI_GetPass(passer, e_FunctionType.e_FunctionType_ShortPass, input, inputPower,
                                           p.Assist(p.ShortPassAutoDirection, "gameplay_shortpass_autodirection", GameDefines._default_ShortPass_AutoDirection),
                                           p.Assist(p.ShortPassAutoPower, "gameplay_shortpass_autopower", GameDefines._default_ShortPass_AutoPower),
                                           ref direction, ref power, ref target);
                    if (target == null || target == passer) continue;
                    BVector3 toTarget = (target.GetPosition() - passer.GetPosition()).Get2D().GetNormalized(0);
                    float targetAngle = Math.Abs(toTarget.GetAngle2D(input));
                    if (targetAngle < 0.05f) continue;
                    float pull = Math.Abs(direction.Get2D().GetNormalized(0).GetAngle2D(input)); // how far the pass left the stick direction
                    pulls.Add(pull / targetAngle);
                }
                TestContext.WriteLine($"{profile}: pass direction pulled towards the team mate by median {Percentile(pulls, 0.5) * 100:F1}%, max {pulls.DefaultIfEmpty(0).Max() * 100:F1}% of the angle ({pulls.Count} passes)");
                if (profile == "modern")
                {
                    Assert.Greater(pulls.Count, 20);
                    // a 10% blend of unit vectors turns the direction by at most ~10% of the angle (+ rounding)
                    Assert.LessOrEqual(pulls.Max(), 0.11, "modern assistance must not exceed 10%");
                }
            }
        }

        [Test]
        public void ModernSpeedsAndMassesAreRealistic()
        {
            Match match = MatchTestWorld.CreateMatch(1, 2, 99, Config("modern"));
            var players = new List<Player>();
            match.GetActiveTeamPlayers(0, players);
            match.GetActiveTeamPlayers(1, players);
            var speeds = players.Select(p => (double)p.GetMaxVelocity() * 3.6).ToList();
            var masses = players.Select(p => (double)p.GetMass()).ToList();
            TestContext.WriteLine($"modern top speeds: {speeds.Min():F1} .. {speeds.Max():F1} km/h (median {Percentile(speeds, 0.5):F1}); masses {masses.Min():F0} .. {masses.Max():F0} kg (median {Percentile(masses, 0.5):F0})");

            Match classic = MatchTestWorld.CreateMatch(1, 2, 99, Config("classic"));
            var cplayers = new List<Player>();
            classic.GetActiveTeamPlayers(0, cplayers);
            var cspeeds = cplayers.Select(p => (double)p.GetMaxVelocity() * 3.6).ToList();
            TestContext.WriteLine($"classic top speeds: {cspeeds.Min():F1} .. {cspeeds.Max():F1} km/h");

            // professional match top speeds: roughly 27 .. 36 km/h; footballers 65 .. 90 kg
            Assert.GreaterOrEqual(speeds.Min(), 26.0);
            Assert.LessOrEqual(speeds.Max(), 36.0);
            Assert.That(Percentile(speeds, 0.5), Is.InRange(29.0, 33.5));
            Assert.GreaterOrEqual(masses.Min(), 60.0);
            Assert.LessOrEqual(masses.Max(), 95.0);
        }

        [Test]
        public void ModernMatchWithScriptedHumanRuns()
        {
            var controllers = new List<IHIDevice> { new ScriptedHIDevice() };
            var setup = new List<SideSelection> { new SideSelection { controllerID = 0, side = -1 } };
            Match match = MatchTestWorld.CreateMatch(2, 1, 7, Config("modern"), controllers, setup);
            int touches = 0;
            ulong lastTouch = 0;
            float maxBallSpeed = 0;
            for (int i = 0; i < 9000; i++)
            {
                Step(match, controllers[0]);
                Player p = match.GetLastTouchPlayer();
                if (p != null && p.GetLastTouchTime_ms() != lastTouch) { touches++; lastTouch = p.GetLastTouchTime_ms(); }
                maxBallSpeed = Math.Max(maxBallSpeed, match.GetBall().GetMovement().GetLength());
            }
            TestContext.WriteLine($"modern 90 s: score {match.GetScore(0)} - {match.GetScore(1)}, touches {touches}, max ball speed {maxBallSpeed:F1} m/s, shots {match.GetMatchData().GetShots(0)} / {match.GetMatchData().GetShots(1)}");
            Assert.Greater(touches, 30);
            Assert.Greater(maxBallSpeed, 10.0f);
        }
    }
}
