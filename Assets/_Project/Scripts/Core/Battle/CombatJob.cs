using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Attrition.Simulation
{
    /// <summary>
    /// Single-threaded, deterministic combat resolution: spawns projectiles from this tick's shot requests (in soldier
    /// order), advances every bullet with gravity and drag, resolves cover penetration, analytic hit zones, wounds,
    /// suppression, gunshot noise and kill credit. Identical for every soldier regardless of LOD.
    /// </summary>
    [BurstCompile]
    public struct CombatJob : IJob
    {
        public BattleWorld W;
        public float Time;
        public float Dt;
        public float NoiseCellSize;

        public void Execute()
        {
            SpawnShots();
            StepProjectiles();
        }

        void SpawnShots()
        {
            var m = W.Match[0];
            int cursor = W.ProjectileCursor[0];
            int generation = W.ProjectileCursor[1];
            int cap = W.Projectiles.Length;
            int bucket = math.min((int)(Time / 10f), W.Timeline.Length - 1);
            // alternate which team's shots are spawned (and therefore stepped) first each tick
            int first = (m.Tick & 1) * (W.SoldierCount / 2);
            for (int k0 = 0; k0 < W.SoldierCount; k0++)
            {
                int i = (first + k0) % W.SoldierCount;
                var c = W.Combat[i];
                if (c.PendingShots == 0) continue;
                var id = W.Identity[i];
                for (int s = 0; s < c.PendingShots; s++)
                {
                    var req = W.ShotRequests[i * BattleWorld.MaxShotsPerTick + s];
                    var w = W.Weapons[req.WeaponId];
                    var brain = W.Brain[i];
                    int pellets = math.max(1, (int)w.Pellets);
                    for (int p = 0; p < pellets; p++)
                    {
                        float3 dir = req.Direction;
                        if (pellets > 1) dir = WeaponRules.Disperse(dir, math.radians(w.PelletSpreadMoa / 60f * 0.5f), ref brain.Rng);
                        // find a free slot (ring search)
                        int slot = -1;
                        for (int k = 0; k < cap; k++)
                        {
                            int idx = (cursor + k) % cap;
                            if (W.Projectiles[idx].Active == 0) { slot = idx; cursor = (idx + 1) % cap; break; }
                        }
                        if (slot < 0) { slot = cursor; cursor = (cursor + 1) % cap; }
                        generation++;
                        W.Projectiles[slot] = WeaponRules.CreateProjectile(w, i, id.Team, req.Origin, dir, (byte)(pellets > 1 ? 1 : 0), generation);
                    }
                    W.Brain[i] = brain;
                    W.Events.Add(new SimEvent { Type = SimEventType.ShotFired, A = i, Position = req.Origin, Direction = req.Direction, Param = req.WeaponId });
                    // gunshot noise for the enemy's hearing
                    int nIdx = (int)id.Team * W.NoiseX * W.NoiseZ + W.NoiseIndex(req.Origin, NoiseCellSize);
                    W.Noise[nIdx] = new NoiseCell { Time = Time, Position = req.Origin, Radius = w.SoundRadius, Source = i };
                    m.TotalShots++;
                    var tb = W.Timeline[bucket]; tb.Shots++; W.Timeline[bucket] = tb;
                }
                c.PendingShots = 0;
                W.Combat[i] = c;
            }
            W.ProjectileCursor[0] = cursor;
            W.ProjectileCursor[1] = generation;
            W.Match[0] = m;
        }

        void StepProjectiles()
        {
            var mc = W.Config.Medical;
            int bucket = math.min((int)(Time / 10f), W.Timeline.Length - 1);
            for (int pi = 0; pi < W.Projectiles.Length; pi++)
            {
                var p = W.Projectiles[pi];
                if (p.Active == 0) continue;
                var w = W.Weapons[p.WeaponId];
                float3 p0 = p.Position;
                float3 v = p.Velocity;
                v.y -= MathX.Gravity * Dt;
                float3 p1 = p0 + (p.Velocity + v) * 0.5f * Dt;
                float segLen = math.distance(p0, p1);
                if (segLen < 1e-4f) { p.Active = 0; W.Projectiles[pi] = p; continue; }
                float3 dir = (p1 - p0) / segLen;

                float pen = p.Penetration;
                RayHit mapHit = W.Map.TraceBullet(p0, p1, ref pen);
                float mapDist = mapHit.T * segLen;

                // soldiers along the segment (spatial grid)
                float2 mn = math.min(p0, p1).xz - 1.5f, mx = math.max(p0, p1).xz + 1.5f;
                int x0 = math.clamp((int)(mn.x / W.Grid.CellSize), 0, W.Grid.Width - 1), x1 = math.clamp((int)(mx.x / W.Grid.CellSize), 0, W.Grid.Width - 1);
                int z0 = math.clamp((int)(mn.y / W.Grid.CellSize), 0, W.Grid.Depth - 1), z1 = math.clamp((int)(mx.y / W.Grid.CellSize), 0, W.Grid.Depth - 1);
                int hitSoldier = -1; float hitDist = mapDist; BodyZone hitZone = BodyZone.Thorax;
                for (int cz = z0; cz <= z1; cz++)
                    for (int cx = x0; cx <= x1; cx++)
                    {
                        int cell = cz * W.Grid.Width + cx;
                        for (int it = W.Grid.Start(cell); it < W.Grid.End(cell); it++)
                        {
                            int j = W.Grid.Items[it];
                            if (j == p.Shooter) continue;
                            var hj = W.Health[j];
                            if (hj.Alive == 0) continue;
                            var kj = W.Kinematics[j];
                            float3 center = kj.Position + new float3(0, 0.9f, 0);
                            float dsq = MathX.PointSegmentDistSq(center, p0, p1, out float segT);
                            if (dsq > 9f) continue;
                            Stance st = BodyModel.EffectiveStance(kj, hj);
                            float t = BodyModel.Raycast(kj, st, p0, dir, hitDist, out BodyZone z);
                            if (t >= 0f && t < hitDist) { hitDist = t; hitSoldier = j; hitZone = z; }
                        }
                    }

                // near misses (suppression) for soldiers the bullet passed before stopping
                float travelled = hitSoldier >= 0 ? hitDist : mapDist;
                float3 pEnd = p0 + dir * travelled;
                for (int cz = z0; cz <= z1; cz++)
                    for (int cx = x0; cx <= x1; cx++)
                    {
                        int cell = cz * W.Grid.Width + cx;
                        for (int it = W.Grid.Start(cell); it < W.Grid.End(cell); it++)
                        {
                            int j = W.Grid.Items[it];
                            if (j == p.Shooter || j == hitSoldier) continue;
                            if (W.Identity[j].Team == p.Team) continue;
                            var hj = W.Health[j];
                            if (hj.Alive == 0) continue;
                            float3 head = W.Kinematics[j].Position + new float3(0, 1.2f, 0);
                            float dsq = MathX.PointSegmentDistSq(head, p0, pEnd, out float segT);
                            if (dsq > 6.25f || segT <= 0f) continue;
                            float d = math.sqrt(dsq);
                            var mo = W.Morale[j];
                            if (Time - mo.LastSuppressedTime < 0.05f && mo.SuppressorId == p.Shooter) continue;
                            float amount = w.SuppressionPower * (1f - d / 2.5f) * 0.5f;
                            MoraleModel.Suppress(ref mo, amount, p.Origin, p.Shooter, Time, W.Identity[j].Skill, W.Config.Morale);
                            if (mo.Stress > W.Config.Morale.PinnedStressThreshold && W.Identity[j].IsPlayer == 0 && mo.Pinned == 0)
                            {
                                var bj = W.Brain[j];
                                if (bj.Rng.NextFloat() < 0.35f * (1f - W.Identity[j].Skill.Courage))
                                {
                                    mo.Pinned = 1; mo.PinnedUntil = Time + bj.Rng.NextFloat(2.5f, 6f);
                                }
                                bj.WakeRequested = 1;
                                W.Brain[j] = bj;
                            }
                            W.Morale[j] = mo;
                            if (W.Identity[j].IsPlayer != 0)
                                W.Events.Add(new SimEvent { Type = SimEventType.NearMiss, A = j, B = p.Shooter, Position = W.Kinematics[j].Position, Direction = dir, Value = d, Param = p.WeaponId });
                        }
                    }

                if (hitSoldier >= 0)
                {
                    float energy = p.Energy * WeaponCatalog.EnergyAt(w, p.Traveled + hitDist);
                    if (mapHit.Penetrated > 0 && mapHit.FirstPenetrationT * segLen < hitDist) energy *= math.pow(0.6f, mapHit.Penetrated);
                    ApplyHit(p, hitSoldier, hitZone, energy, dir, p0 + dir * hitDist, bucket, mc);
                    p.Active = 0;
                }
                else if (mapHit.T < 1f)
                {
                    W.Events.Add(new SimEvent { Type = SimEventType.BulletImpact, A = p.Shooter, Position = mapHit.Position, Direction = mapHit.Normal, Param = (byte)mapHit.Material, Param2 = p.WeaponId, Value = math.length(v) });
                    p.Active = 0;
                }
                else
                {
                    if (mapHit.Penetrated > 0) { p.Energy *= math.pow(0.6f, mapHit.Penetrated); p.Penetration = pen; }
                    p.Position = p1;
                    p.Traveled += segLen;
                    // linear velocity decay (drag) towards the weapon's terminal profile
                    float speedTarget = w.MuzzleVelocity * math.max(0.3f, 1f - w.DragFactor * p.Traveled / 100f);
                    p.Velocity = math.normalize(v) * math.min(math.length(v), speedTarget);
                    if (p.Traveled > p.MaxRange || p.Position.y < -5f) p.Active = 0;
                }
                W.Projectiles[pi] = p;
            }
        }

        void ApplyHit(in Projectile p, int j, BodyZone zone, float energy, float3 dir, float3 point, int bucket, in MedicalConfig mc)
        {
            var hj = W.Health[j];
            var kj = W.Kinematics[j];
            var brain = W.Brain[j];
            float2 fwd = MathX.YawToDir(kj.AimYaw);
            bool fromFront = math.dot(dir.xz, fwd) < 0f;
            var w = W.Weapons[p.WeaponId];
            bool wasIncap = hj.State == HealthState.Incapacitated;
            var res = MedicalModel.ApplyHit(ref hj, W.Wounds, j, zone, energy, w.Penetration, fromFront, p.Shooter, Time, ref brain.Rng, mc);
            brain.WakeRequested = 1;
            W.Brain[j] = brain;
            W.Health[j] = hj;

            var mo = W.Morale[j];
            if (res.ArmorStopped == 0 && res.Killed == 0) MoraleModel.OnWounded(ref mo, res.Severity, W.Identity[j].Skill, W.Config.Morale);
            else if (res.ArmorStopped != 0) mo.Stress = math.saturate(mo.Stress + 0.2f);
            W.Morale[j] = mo;

            var shooter = W.Combat[p.Shooter];
            shooter.Hits++;
            if (res.Killed != 0 || (res.Incapacitated != 0 && !wasIncap))
            {
                if (res.Killed != 0) shooter.Kills++;
                var sm = W.Morale[p.Shooter];
                MoraleModel.OnKill(ref sm, W.Config.Morale);
                W.Morale[p.Shooter] = sm;
            }
            W.Combat[p.Shooter] = shooter;

            var tb = W.Timeline[bucket]; tb.Hits++; W.Timeline[bucket] = tb;
            W.Events.Add(new SimEvent
            {
                Type = SimEventType.SoldierHit, A = j, B = p.Shooter, Position = point, Direction = dir, Value = energy,
                Param = (byte)zone, Param2 = (byte)(res.Killed != 0 ? 2 : res.ArmorStopped != 0 ? 1 : 0)
            });
        }
    }
}
