using Attrition.Simulation;
using NUnit.Framework;
using Unity.Collections;
using Unity.Mathematics;

namespace Attrition.Tests
{
    /// <summary>
    /// Runs the simulation through Unity's real job system (Burst + worker threads) — the counterpart of
    /// Tools/HeadlessSim --selftest, which runs the same code synchronously outside Unity.
    /// </summary>
    public class SimulationTests
    {
        static BattleSession NewSession(uint seed, bool player = false)
            => BattleSession.Create(SarvanValleyMap.Create(), SimConfig.CreateDefault(),
                new BattleSetup { HasPlayer = player, PlayerTeam = TeamId.Blue, PlayerWeapon = WeaponCatalog.AR5, Seed = seed });

        static ulong Hash(BattleSession s)
        {
            ulong h = 1469598103934665603UL;
            for (int i = 0; i < s.World.SoldierCount; i++)
            {
                var k = s.World.Kinematics[i];
                h = (h ^ (ulong)math.asuint(k.Position.x)) * 1099511628211UL;
                h = (h ^ (ulong)math.asuint(k.Position.z)) * 1099511628211UL;
                h = (h ^ (ulong)math.asuint(s.World.Health[i].BloodLoss)) * 1099511628211UL;
            }
            return h;
        }

        [Test]
        public void FiveHundredSoldiersAreCreatedAndMirrored()
        {
            using var s = NewSession(1);
            Assert.AreEqual(500, s.World.SoldierCount);
            Assert.AreEqual(250, s.World.Teams[0].Alive);
            Assert.AreEqual(250, s.World.Teams[1].Alive);
            for (int i = 0; i < 250; i++)
            {
                var a = s.World.Kinematics[i].Position; var b = s.World.Kinematics[i + 250].Position;
                Assert.Less(math.abs(a.x - (1000f - b.x)), 3f);
                Assert.Less(math.abs(a.z - (1000f - b.z)), 3f);
            }
        }

        [Test]
        public void JobsRunAndSoldiersAdvance()
        {
            using var s = NewSession(2);
            float3 start = s.World.Kinematics[0].Position;
            for (int t = 0; t < 30 * 20; t++) s.TickImmediate();
            Assert.Greater(math.distance(start, s.World.Kinematics[0].Position), 10f, "soldiers should deploy towards objectives");
            Assert.AreEqual(500, s.World.Teams[0].Alive + s.World.Teams[1].Alive);
        }

        [Test]
        public void ParallelJobsAreDeterministic()
        {
            using var a = NewSession(3);
            using var b = NewSession(3);
            for (int t = 0; t < 30 * 30; t++) { a.TickImmediate(); b.TickImmediate(); }
            Assert.AreEqual(Hash(a), Hash(b));
        }

        [Test]
        public void ControlTransfersToNearestTeammateOnDeath()
        {
            using var s = NewSession(4, player: true);
            int p = s.Match.PlayerSoldier;
            Assert.GreaterOrEqual(p, 0);
            var h = s.World.Health[p]; MedicalModel.Kill(ref h, 0f); s.World.Health[p] = h;
            s.TickImmediate();
            int q = s.Match.PlayerSoldier;
            Assert.AreNotEqual(p, q);
            Assert.AreEqual(s.World.Identity[p].Team, s.World.Identity[q].Team);
            Assert.AreEqual(1, s.World.Identity[q].IsPlayer);
        }

        [Test]
        public void MapIsPointSymmetric()
        {
            var r = MapRasterizer.Rasterize(SarvanValleyMap.Create(), Allocator.Persistent);
            try
            {
                var map = r.Map; int mismatch = 0;
                for (int z = 0; z < map.Depth; z++)
                    for (int x = 0; x < map.Width; x++)
                    {
                        var a = map.Cells[map.Index(x, z)];
                        var b = map.Cells[map.Index(map.Width - 1 - x, map.Depth - 1 - z)];
                        if (a.Ground != b.Ground || a.S0Hi != b.S0Hi || a.S1Hi != b.S1Hi) mismatch++;
                    }
                Assert.Less(mismatch, map.Width * map.Depth / 500);
            }
            finally { r.Dispose(); }
        }
    }
}
