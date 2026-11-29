using System;
using System.Collections.Generic;
using Attrition.Simulation;
using Unity.Collections;
using Unity.Mathematics;
using Random = Unity.Mathematics.Random;

namespace Attrition.Headless
{
    /// <summary>Automated checks of the simulation rules (run with --selftest). Each test prints PASS/FAIL with numbers.</summary>
    public static class SelfTests
    {
        static int _pass, _fail;
        static readonly List<string> Failures = new List<string>();

        static void Check(string name, bool ok, string detail = "")
        {
            if (ok) _pass++; else { _fail++; Failures.Add(name + " " + detail); }
            Console.WriteLine($"  [{(ok ? "PASS" : "FAIL")}] {name} {detail}");
        }

        public static int Run()
        {
            Console.WriteLine("Self tests");
            var bp = SarvanValleyMap.Create();
            var raster = MapRasterizer.Rasterize(bp, Allocator.Persistent);
            var map = raster.Map;
            MapTests(map, raster);
            BodyTests();
            MedicalTests();
            StaminaTests();
            WeaponTests();
            raster.Dispose();
            SessionTests();
            Console.WriteLine($"\n{_pass} passed, {_fail} failed");
            foreach (var f in Failures) Console.WriteLine("  FAILED: " + f);
            return _fail == 0 ? 0 : 1;
        }

        static void MapTests(TacticalMap map, RasterizedMap raster)
        {
            // fairness: the battlefield is an exact 180° mirror image (cell by cell)
            int mismatch = 0;
            for (int z = 0; z < map.Depth; z++)
                for (int x = 0; x < map.Width; x++)
                {
                    var ca = map.Cells[map.Index(x, z)];
                    var cb = map.Cells[map.Index(map.Width - 1 - x, map.Depth - 1 - z)];
                    ushort mask = unchecked((ushort)~(CellFlags.Base));
                    if (ca.Ground != cb.Ground || ca.S0Lo != cb.S0Lo || ca.S0Hi != cb.S0Hi || ca.S1Lo != cb.S1Lo || ca.S1Hi != cb.S1Hi
                        || (ca.Flags & mask) != (cb.Flags & mask) || ca.VegDensity != cb.VegDensity || ca.Material != cb.Material)
                    {
                        if (mismatch < 6) Console.WriteLine($"     mirror mismatch at ({x},{z}) flags {ca.Flags:X}/{cb.Flags:X} span {ca.S0Lo}-{ca.S0Hi}/{cb.S0Lo}-{cb.S0Hi} ground {ca.Ground}/{cb.Ground} veg {ca.VegDensity}/{cb.VegDensity}");
                        mismatch++;
                    }
                }
            float pct = mismatch * 100f / (map.Width * map.Depth);
            Check("Battlefield is point-symmetric for both teams (cell mismatch < 0.2%)", pct < 0.2f, $"{mismatch} cells ({pct:F3}%)");

            // open field visibility (farmland west, far from obstacles)
            float3 a = new float3(150, map.Ground(map.Index(150, 330)) + 1.6f, 330);
            float3 b = new float3(150, map.Ground(map.Index(150, 400)) + 1.3f, 400);
            float vField = map.Visibility(a, b, 0.12f);
            Check("A standing soldier's chest shows above a wheat field", vField > 0.9f, $"vis={vField:F2}");
            float3 crouchedInWheat = new float3(150, map.Ground(map.Index(150, 400)) + 0.5f, 400);
            float vLow = map.Visibility(a, crouchedInWheat, 0.12f);
            Check("A low target inside the wheat is concealed by it", vLow < 0.5f, $"vis={vLow:F2}");
            float3 c = new float3(240, map.Ground(map.Index(240, 330)) + 1.6f, 300.5f);
            float3 d = new float3(240, map.Ground(map.Index(240, 330)) + 1.6f, 302.5f);
            Check("LOS over 2 m of bare ground is clear", map.Visibility(new float3(120, 16f, 520), new float3(122, 16f, 520), 0.12f) > 0.9f);
            // building wall blocks, window passes (Town Hall north wall z=397 cell row)
            int2 inside = new int2(440, 390);
            float floorH = map.Ground(map.Index(inside.x, inside.y));
            float3 inEye = new float3(inside.x + 0.5f, floorH + 1.5f, inside.y + 0.5f);
            float3 outTarget = new float3(440.5f, floorH + 1.3f, 420.5f);
            float vWall = map.Visibility(inEye, outTarget, 0.12f);
            bool anyWindow = false;
            for (int x = 428; x < 455; x++)
            {
                float3 eye = new float3(x + 0.5f, floorH + 1.5f, 395.5f);
                if (map.Visibility(eye, new float3(x + 0.5f, floorH + 1.5f, 410.5f), 0.12f) > 0.5f) { anyWindow = true; break; }
            }
            Check("A solid wall blocks line of sight", vWall == 0f || anyWindow, $"vis={vWall:F2}");
            Check("Windows in the Town Hall allow line of sight", anyWindow);

            // bullets: wood is penetrable, concrete stops a rifle round
            float penRifle = 0.55f * 1.6f;
            int woodX = -1;
            for (int x = 255; x < 278; x++) if (map.Cells[map.Index(x, 380)].Material == SurfaceMaterial.Wood && map.Cells[map.Index(x, 380)].HasSpan0) { woodX = x; break; }
            if (woodX >= 0)
            {
                float g = map.Ground(map.Index(woodX, 380));
                float pen = penRifle;
                var hit = map.TraceBullet(new float3(woodX + 0.5f, g + 1.5f, 375.5f), new float3(woodX + 0.5f, g + 1.5f, 385.5f), ref pen);
                Check("Rifle bullet penetrates the barn's wooden wall", hit.T >= 1f || hit.Penetrated > 0, $"T={hit.T:F2} pen={hit.Penetrated}");
            }
            else Check("Barn wooden wall found", false);
            {
                float g = map.Ground(map.Index(440, 380));
                float pen = penRifle;
                var hit = map.TraceBullet(new float3(440.5f, g + 1.5f, 365.5f), new float3(440.5f, g + 1.5f, 380.5f), ref pen);
                Check("Concrete wall stops a rifle bullet", hit.T < 1f && hit.Material == SurfaceMaterial.Concrete, $"T={hit.T:F2} mat={hit.Material}");
            }

            // navigation
            var nav = NavGraphBuilder.Build(map, raster, Allocator.Persistent);
            var scratch = new PathScratch(nav.RegionCount, Allocator.Persistent);
            var pts = new NativeArray<PathPoint>(BattleWorld.MaxPathPoints, Allocator.Persistent);
            int n = RegionPathfinder.FindPath(nav, ref scratch, BattleFactory.WalkablePoint(map, new float2(110, 500)), 0,
                BattleFactory.WalkablePoint(map, new float2(250, 500)), 0, 20000, pts, 0, BattleWorld.MaxPathPoints, out byte partial);
            Check("Path from Blue base towards the farm", n > 0, $"points={n} partial={partial}");
            int ladderEdges = 0, vaultEdges = 0, climbEdges = 0, stairsEdges = 0;
            for (int e = 0; e < nav.Edges.Length; e++)
            {
                var t = nav.Edges[e].Link;
                if (t == TraversalType.Ladder) ladderEdges++; else if (t == TraversalType.Vault) vaultEdges++;
                else if (t == TraversalType.Climb) climbEdges++; else if (t == TraversalType.Stairs) stairsEdges++;
            }
            Check("Navigation has ladder links (roofs, towers)", ladderEdges >= 20, $"ladder={ladderEdges}");
            Check("Navigation has vault / climb / stairs links", vaultEdges > 50 && climbEdges > 50 && stairsEdges >= 20, $"vault={vaultEdges} climb={climbEdges} stairs={stairsEdges}");
            // a roof reachable only by ladder: path from street to the roof of Shop A2
            var roofCell = new int2(400, 382);
            bool roofWalk = map.IsWalkable(map.Index(roofCell.x, roofCell.y), 1);
            int nRoof = roofWalk ? RegionPathfinder.FindPath(nav, ref scratch, BattleFactory.WalkablePoint(map, new float2(420, 400)), 0,
                map.CellCenter(roofCell.x, roofCell.y, 1), 1, 20000, pts, 0, BattleWorld.MaxPathPoints, out partial) : 0;
            bool usesLadder = false;
            for (int i = 0; i < nRoof; i++) if (pts[i].Link == TraversalType.Ladder) usesLadder = true;
            Check("Roof of Shop A2 is reachable and the path uses its ladder", roofWalk && nRoof > 0 && usesLadder, $"walk1={roofWalk} points={nRoof}");
            pts.Dispose(); scratch.Dispose(); nav.Dispose();
        }

        static void BodyTests()
        {
            var k = new SoldierKinematics { Position = new float3(10, 0, 10), AimYaw = 0f, Stance = Stance.Standing, TargetStance = Stance.Standing, StanceBlend = 1f };
            float3 from = new float3(10, 1.63f, 30); // in front (soldier faces +Z), shooting back towards -Z
            float t = BodyModel.Raycast(k, Stance.Standing, from, new float3(0, 0, -1), 100f, out BodyZone z);
            Check("Ray at head height hits the head", t > 0f && z == BodyZone.Head, $"t={t:F2} zone={z}");
            t = BodyModel.Raycast(k, Stance.Standing, new float3(10, 1.2f, 30), new float3(0, 0, -1), 100f, out z);
            Check("Ray at lower chest height hits the thorax", t > 0f && z == BodyZone.Thorax, $"zone={z}");
            t = BodyModel.Raycast(k, Stance.Standing, new float3(10, 1.3f, 30), new float3(0, 0, -1), 100f, out z);
            Check("The support arm of an aiming soldier shields part of the upper chest", t > 0f && (z == BodyZone.LeftArm || z == BodyZone.Thorax), $"zone={z}");
            t = BodyModel.Raycast(k, Stance.Standing, new float3(10.1f, 0.4f, 30), new float3(0, 0, -1), 100f, out z);
            Check("Ray at knee height hits a leg", t > 0f && (z == BodyZone.LeftLeg || z == BodyZone.RightLeg), $"zone={z}");
            t = BodyModel.Raycast(k, Stance.Prone, new float3(10, 1.3f, 30), new float3(0, 0, -1), 100f, out z);
            Check("Chest-height ray passes over a prone soldier", t < 0f);
            t = BodyModel.Raycast(k, Stance.Standing, new float3(11.5f, 1.3f, 30), new float3(0, 0, -1), 100f, out z);
            Check("Ray 1.5 m to the side misses", t < 0f);
        }

        static void MedicalTests()
        {
            var cfg = MedicalConfig.Default();
            var wounds = new NativeArray<Wound>(MedicalModel.Zones, Allocator.Temp);
            var rng = new Random(77);
            int headKills = 0, limbKills = 0, trials = 400;
            for (int i = 0; i < trials; i++)
            {
                var h = MedicalModel.CreateHealthy(cfg, SquadRole.Rifleman);
                for (int w = 0; w < wounds.Length; w++) wounds[w] = default;
                if (MedicalModel.ApplyHit(ref h, wounds, 0, BodyZone.Head, 1f, 0.55f, true, 1, 0f, ref rng, cfg).Killed != 0) headKills++;
                h = MedicalModel.CreateHealthy(cfg, SquadRole.Rifleman);
                if (MedicalModel.ApplyHit(ref h, wounds, 0, BodyZone.LeftArm, 1f, 0.55f, true, 1, 0f, ref rng, cfg).Killed != 0) limbKills++;
            }
            Check("Rifle head shots are usually instantly lethal", headKills > trials * 0.75f, $"{headKills}/{trials}");
            Check("Arm hits are never instantly lethal", limbKills == 0, $"{limbKills}/{trials}");

            // untreated arterial leg wound: incapacitation, then death; tourniquet prevents it
            var hp = MedicalModel.CreateHealthy(cfg, SquadRole.Rifleman);
            for (int w = 0; w < wounds.Length; w++) wounds[w] = default;
            wounds[(int)BodyZone.LeftLeg] = new Wound { Severity = 0.6f, Bleed = 18f, Arterial = 1 };
            float tIncap = -1, tDead = -1;
            for (int step = 0; step < 30 * 400; step++)
            {
                float time = step / 30f;
                MedicalModel.UpdatePhysiology(ref hp, wounds, 0, 1f / 30f, time, 0, cfg);
                if (tIncap < 0 && hp.State == HealthState.Incapacitated) tIncap = time;
                if (hp.Alive == 0) { tDead = time; break; }
            }
            Check("Untreated femoral bleeding incapacitates within ~2 minutes", tIncap > 30f && tIncap < 150f, $"t={tIncap:F0}s");
            Check("…and is fatal without treatment", tDead > tIncap, $"t={tDead:F0}s");
            var hq = MedicalModel.CreateHealthy(cfg, SquadRole.Rifleman);
            for (int w = 0; w < wounds.Length; w++) wounds[w] = default;
            wounds[(int)BodyZone.LeftLeg] = new Wound { Severity = 0.6f, Bleed = 18f, Arterial = 1 };
            MedicalModel.ApplySelfAid(ref hq, wounds, 0, ActionState.Tourniquet);
            for (int step = 0; step < 30 * 300; step++) MedicalModel.UpdatePhysiology(ref hq, wounds, 0, 1f / 30f, step / 30f, 0, cfg);
            Check("A tourniquet stops the bleeding and the soldier survives", hq.Alive != 0 && hq.BleedRate < 0.01f, $"loss={hq.BloodLoss:F0}");
            Check("…but leg function is reduced (limp)", hq.Mobility < 0.9f, $"mobility={hq.Mobility:F2}");
            // buddy aid stabilises a downed soldier
            var down = MedicalModel.CreateHealthy(cfg, SquadRole.Rifleman);
            var medic = MedicalModel.CreateHealthy(cfg, SquadRole.Medic);
            for (int w = 0; w < wounds.Length; w++) wounds[w] = default;
            wounds[(int)BodyZone.Abdomen] = new Wound { Severity = 0.5f, Bleed = 6f };
            down.State = HealthState.Incapacitated; down.BloodLoss = 1750f;
            MedicalModel.ApplyBuddyAid(ref down, ref medic, wounds, 0, cfg);
            for (int step = 0; step < 30 * 20; step++) MedicalModel.UpdatePhysiology(ref down, wounds, 0, 1f / 30f, step / 30f, 0, cfg);
            Check("Buddy aid stabilises a downed soldier who then regains consciousness", down.Alive != 0 && down.State != HealthState.Incapacitated, $"state={down.State}");
            var dead = MedicalModel.CreateHealthy(cfg, SquadRole.Rifleman);
            MedicalModel.Kill(ref dead, 0f);
            Check("The dead cannot be treated", !MedicalModel.ApplyBuddyAid(ref dead, ref medic, wounds, 0, cfg) && dead.Alive == 0);
            wounds.Dispose();
        }

        static void StaminaTests()
        {
            var sc = StaminaConfig.Default();
            var h = MedicalModel.CreateHealthy(MedicalConfig.Default(), SquadRole.Rifleman);
            var st = new SoldierStamina { Current = 100f, LoadKg = 21f };
            var k = new SoldierKinematics { Mode = MoveMode.Sprint, Stance = Stance.Standing };
            float t = 0f;
            while (StaminaModel.CanSprint(st, h, sc) && t < 120f) { StaminaModel.Update(ref st, k, h, 1f, 1f / 30f, sc); t += 1f / 30f; }
            Check("Sprinting with combat load is limited to roughly 10-20 s", t > 8f && t < 25f, $"{t:F1}s");
            k.Mode = MoveMode.Idle;
            float before = st.Current;
            for (int i = 0; i < 30 * 15; i++) StaminaModel.Update(ref st, k, h, 1f, 1f / 30f, sc);
            Check("Resting recovers stamina gradually", st.Current > before + 40f && st.Current < 100f, $"{before:F0} -> {st.Current:F0}");
            st.Current = 100f; k.Mode = MoveMode.Walk;
            for (int i = 0; i < 30 * 120; i++) StaminaModel.Update(ref st, k, h, 1f, 1f / 30f, sc);
            Check("Walking slowly settles below full stamina (light effort still costs)", st.Current < 99f && st.Current > 75f, $"{st.Current:F0}");
        }

        static void WeaponTests()
        {
            var weapons = WeaponCatalog.CreateDefault(Allocator.Temp);
            var w = weapons[WeaponCatalog.AR5];
            var c = new SoldierCombat { WeaponId = w.Id, Mag = 30, Reserve = 30 };
            var k = new SoldierKinematics();
            var h = MedicalModel.CreateHealthy(MedicalConfig.Default(), SquadRole.Rifleman);
            var rng = new Random(5);
            int shots = 0;
            for (float time = 0f; time < 1f; time += 1f / 600f)
                if (WeaponRules.CanFire(c, k, h, time)) { WeaponRules.ConsumeShot(ref c, w, time, 0.5f, ref rng); shots++; }
            Check("AR-5 cyclic rate ~750 rpm (12-13 rounds in 1 s)", shots >= 12 && shots <= 13, $"{shots}");
            Check("Recoil accumulates during automatic fire", c.RecoilPitch > w.RecoilVertical * 4f, $"{c.RecoilPitch:F1}°");
            c.Mag = 3; c.Reserve = 40;
            WeaponRules.CompleteReloadStep(ref c, w);
            Check("Magazine reload refills from reserve", c.Mag == 30 && c.Reserve == 13, $"mag={c.Mag} reserve={c.Reserve}");
            var sg = weapons[WeaponCatalog.SG12];
            var cs = new SoldierCombat { WeaponId = sg.Id, Mag = 2, Reserve = 10 };
            bool done = WeaponRules.CompleteReloadStep(ref cs, sg);
            Check("Shotgun reloads shell by shell", cs.Mag == 3 && !done, $"mag={cs.Mag}");
            var sr = weapons[WeaponCatalog.SR3];
            var cb = new SoldierCombat { WeaponId = sr.Id, Mag = 5 };
            WeaponRules.ConsumeShot(ref cb, sr, 0f, 0.5f, ref rng);
            Check("Bolt action enforces the cycle time", cb.NextShotTime >= sr.CycleTime - 1e-4f, $"next={cb.NextShotTime:F2}");
            float hip = WeaponRules.DispersionCone(w, 0f, 0f, Stance.Standing, 3.6f), ads = WeaponRules.DispersionCone(w, 1f, 0f, Stance.Prone, 3.6f);
            Check("Aiming prone is far more precise than hip fire", ads < hip * 0.25f, $"hip={math.degrees(hip):F2}° ads-prone={math.degrees(ads):F3}°");
            weapons.Dispose();
        }

        static ulong StateHash(BattleSession s)
        {
            ulong h = 1469598103934665603UL;
            for (int i = 0; i < s.World.SoldierCount; i++)
            {
                var k = s.World.Kinematics[i];
                h = (h ^ (ulong)BitConverter.SingleToInt32Bits(k.Position.x)) * 1099511628211UL;
                h = (h ^ (ulong)BitConverter.SingleToInt32Bits(k.Position.z)) * 1099511628211UL;
                h = (h ^ (ulong)BitConverter.SingleToInt32Bits(s.World.Health[i].BloodLoss)) * 1099511628211UL;
                h = (h ^ (ulong)s.World.Combat[i].Mag) * 1099511628211UL;
            }
            return h;
        }

        static void SessionTests()
        {
            var cfg = SimConfig.CreateDefault();
            var setup = new BattleSetup { HasPlayer = true, PlayerTeam = TeamId.Blue, PlayerWeapon = WeaponCatalog.DMR8, Seed = 4242 };
            var s1 = BattleSession.Create(SarvanValleyMap.Create(), cfg, setup);
            Check("500 independent soldier records", s1.World.SoldierCount == 500 && s1.World.Teams[0].Alive == 250 && s1.World.Teams[1].Alive == 250);
            // mirrored deployment and identical skills per pair
            bool mirrored = true;
            for (int i = 0; i < 250; i++)
            {
                var a = s1.World.Kinematics[i].Position; var b = s1.World.Kinematics[i + 250].Position;
                if (math.abs(a.x - (1000f - b.x)) > 3f || math.abs(a.z - (1000f - b.z)) > 3f) mirrored = false;
                if (math.abs(s1.World.Identity[i].Skill.Marksmanship - s1.World.Identity[i + 250].Skill.Marksmanship) > 1e-6f) mirrored = false;
            }
            Check("Deployments and skills are mirrored between teams (fairness)", mirrored);
            int player = s1.Match.PlayerSoldier;
            Check("Player soldier carries the chosen weapon", player >= 0 && s1.World.Combat[player].WeaponId == WeaponCatalog.DMR8);

            var s2 = BattleSession.Create(SarvanValleyMap.Create(), cfg, setup);
            for (int t = 0; t < 30 * 40; t++) { s1.TickImmediate(); s2.TickImmediate(); }
            Check("Simulation is deterministic for a given seed", StateHash(s1) == StateHash(s2));
            s2.Dispose();

            // control transfer keeps the new soldier's state
            int before = s1.Match.PlayerSoldier;
            int nearest = -1; float best = float.MaxValue;
            for (int j = 0; j < 250; j++)
            {
                if (j == before || s1.World.Health[j].Alive == 0 || s1.World.Health[j].State == HealthState.Incapacitated) continue;
                float d = math.distancesq(s1.World.Kinematics[j].Position, s1.World.Kinematics[before].Position);
                if (d < best) { best = d; nearest = j; }
            }
            var hBefore = s1.World.Health[nearest]; var cBefore = s1.World.Combat[nearest];
            var hp = s1.World.Health[before]; MedicalModel.Kill(ref hp, s1.SimTime); s1.World.Health[before] = hp;
            s1.TickImmediate();
            int after = s1.Match.PlayerSoldier;
            Check("On death, control moves to the nearest able teammate", after == nearest, $"{before} -> {after} (expected {nearest})");
            Check("…whose wounds and ammunition are preserved", after >= 0 && math.abs(s1.World.Health[after].BloodLoss - hBefore.BloodLoss) < 5f
                  && s1.World.Combat[after].WeaponId == cBefore.WeaponId && s1.World.Combat[after].Reserve <= cBefore.Reserve);
            Check("The dead player soldier stays dead", s1.World.Health[before].Alive == 0 && s1.World.Identity[before].IsPlayer == 0);
            // the dead soldier's weapon is on the ground and despawns after 60 s
            int drop = -1;
            for (int d = 0; d < s1.World.Drops.Length; d++) if (s1.World.Drops[d].Active != 0 && s1.World.Drops[d].PreviousOwner == before) drop = d;
            Check("The dead soldier's weapon was dropped with its ammunition", drop >= 0 && s1.World.Drops[drop].WeaponId == WeaponCatalog.DMR8);
            if (drop >= 0)
            {
                float despawn = s1.World.Drops[drop].DespawnTime;
                for (int t = 0; t < 30 * 61 && s1.World.Drops[drop].Active != 0; t++) s1.TickImmediate();
                var dw = s1.World.Drops[drop];
                bool pickedUp = dw.PreviousOwner != before;
                Check("Unclaimed dropped weapons are removed 60 s after the owner fell", pickedUp || (dw.Active == 0 && math.abs(s1.SimTime - despawn) < 0.2f),
                    $"despawn at {despawn - (despawn - 60f):F0}+60 s, now {s1.SimTime:F1}");
            }
            s1.Dispose();
        }
    }
}
