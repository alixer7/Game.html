using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Attrition.Simulation;
using Unity.Collections;
using Unity.Mathematics;

namespace Attrition.Headless
{
    /// <summary>
    /// Headless battle runner: AI vs AI matches with the real simulation code, used for balancing (match length,
    /// pacing), regression checks and CPU cost per stage. Numbers are from a desktop x86 CPU running managed .NET
    /// (no Burst, single thread) — they are NOT phone measurements.
    /// </summary>
    public static class Program
    {
        sealed class Options
        {
            public int Matches = 3;
            public uint Seed = 1;
            public int PerTeam = 250;
            public float MaxTime = 2400f;
            public string Json;
            public string Replay;
            public int ReplayEvery = 15;
            public bool Profile = true;
            public bool Quiet;
            public bool Diag;
        }

        public static int Main(string[] args)
        {
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
            if (Array.IndexOf(args, "--selftest") >= 0) return SelfTests.Run();
            var o = Parse(args);
            Console.WriteLine($"Attrition headless — {o.Matches} match(es), {o.PerTeam * 2} soldiers, seed {o.Seed}");
            var results = new List<MatchResult>();
            for (int m = 0; m < o.Matches; m++)
            {
                var r = RunMatch(o, o.Seed + (uint)m * 7919u, m == 0 ? o.Replay : null);
                results.Add(r);
                Console.WriteLine(r.Summary());
            }
            if (results.Count > 1)
            {
                var d = results.Select(r => r.Duration).OrderBy(x => x).ToArray();
                Console.WriteLine($"\nDuration  mean {d.Average() / 60f:F2} min | median {d[d.Length / 2] / 60f:F2} | min {d.First() / 60f:F2} | max {d.Last() / 60f:F2}");
                Console.WriteLine($"Winners   Blue {results.Count(r => r.Winner == "Blue")} | Red {results.Count(r => r.Winner == "Red")} | unfinished {results.Count(r => r.Winner == "none")}");
            }
            if (!string.IsNullOrEmpty(o.Json)) File.WriteAllText(o.Json, ToJson(o, results));
            return 0;
        }

        static Options Parse(string[] a)
        {
            var o = new Options();
            for (int i = 0; i < a.Length; i++)
            {
                switch (a[i])
                {
                    case "--matches": o.Matches = int.Parse(a[++i]); break;
                    case "--seed": o.Seed = uint.Parse(a[++i]); break;
                    case "--per-team": o.PerTeam = int.Parse(a[++i]); break;
                    case "--max-time": o.MaxTime = float.Parse(a[++i]); break;
                    case "--json": o.Json = a[++i]; break;
                    case "--replay": o.Replay = a[++i]; break;
                    case "--replay-every": o.ReplayEvery = int.Parse(a[++i]); break;
                    case "--no-profile": o.Profile = false; break;
                    case "--quiet": o.Quiet = true; break;
                    case "--diag": o.Diag = true; break;
                }
            }
            return o;
        }

        sealed class MatchResult
        {
            public uint Seed;
            public float Duration;
            public string Winner;
            public int BlueAlive, RedAlive, Shots, Hits, Deaths;
            public float FirstContact, FirstDeath;
            public double LoadMs;
            public double TickMeanMs, TickP95Ms, TickP99Ms, TickMaxMs;
            public double[] StageMeanMs;
            public double[] StageMaxMs;
            public int[] DeathsPerMinute;
            public int[] ShotsPerMinute;
            public int RegionCount, EdgeCount, CoverPoints;
            public long ManagedBytes;
            public Dictionary<string, int> IntentHistogram;

            public string Summary()
            {
                var sb = new StringBuilder();
                sb.Append($"seed {Seed,-6} winner {Winner,-5} duration {Duration / 60f:F2} min  alive B{BlueAlive}/R{RedAlive}  shots {Shots} hits {Hits} ");
                sb.Append($"contact {FirstContact:F0}s firstDeath {FirstDeath:F0}s | tick mean {TickMeanMs:F2} ms p95 {TickP95Ms:F2} p99 {TickP99Ms:F2} max {TickMaxMs:F2} | load {LoadMs:F0} ms");
                return sb.ToString();
            }
        }

        static MatchResult RunMatch(Options o, uint seed, string replayPath)
        {
            var cfg = SimConfig.CreateDefault();
            cfg.Battle.SoldiersPerTeam = o.PerTeam;
            var sw = Stopwatch.StartNew();
            var bp = SarvanValleyMap.Create();
            var session = BattleSession.Create(bp, cfg, new BattleSetup { HasPlayer = false, PlayerTeam = TeamId.Blue, PlayerWeapon = 0, Seed = seed });
            double loadMs = sw.Elapsed.TotalMilliseconds;

            int stages = SimulationPipeline.StageNames.Length;
            var stageTotal = new double[stages];
            var stageMax = new double[stages];
            var stageWatch = new Stopwatch();
            double lastMark = 0;
            if (o.Profile)
            {
                SimulationPipeline.HeadlessStageHook = idx =>
                {
                    double now = stageWatch.Elapsed.TotalMilliseconds;
                    double dtMs = now - lastMark;
                    lastMark = now;
                    stageTotal[idx] += dtMs;
                    if (dtMs > stageMax[idx]) stageMax[idx] = dtMs;
                };
            }
            else SimulationPipeline.HeadlessStageHook = null;

            var tickTimes = new List<double>(80000);
            var intents = new Dictionary<string, int>();
            var replay = replayPath != null ? new ReplayWriter(session, o.ReplayEvery) : null;
            int ticks = 0;
            int maxTicks = (int)(o.MaxTime / session.Dt);
            var tickWatch = new Stopwatch();
            while (ticks < maxTicks)
            {
                stageWatch.Restart(); lastMark = 0;
                tickWatch.Restart();
                session.TickImmediate();
                tickWatch.Stop();
                tickTimes.Add(tickWatch.Elapsed.TotalMilliseconds);
                ticks++;
                replay?.Capture(ticks);
                if (ticks % 30 == 0)
                {
                    for (int i = 0; i < session.World.SoldierCount; i++)
                    {
                        if (session.World.Health[i].Alive == 0) continue;
                        string key = session.World.Brain[i].Intent.ToString();
                        intents.TryGetValue(key, out int c); intents[key] = c + 1;
                    }
                }
                if (!o.Quiet && ticks % (int)(60f / session.Dt) == 0)
                {
                    var t = session.World.Teams;
                    Console.WriteLine($"  t={session.SimTime / 60f:F1} min  Blue {t[0].Alive} ({t[0].Able} able)  Red {t[1].Alive} ({t[1].Able} able)  posture B{t[0].Posture} R{t[1].Posture}  shots {session.Match.TotalShots}");
                }
                if (o.Diag && ticks % (int)(120f / session.Dt) == 0) Diagnostics.Print(session);
                if (session.Match.Ended != 0) break;
            }
            SimulationPipeline.HeadlessStageHook = null;
            var m = session.Match;
            var sorted = tickTimes.OrderBy(x => x).ToArray();
            var r = new MatchResult
            {
                Seed = seed,
                Duration = m.Ended != 0 ? m.EndTime : session.SimTime,
                Winner = m.Ended != 0 ? m.Winner.ToString() : "none",
                BlueAlive = session.World.Teams[0].Alive, RedAlive = session.World.Teams[1].Alive,
                Shots = m.TotalShots, Deaths = m.TotalDeaths,
                FirstContact = m.FirstContactTime, FirstDeath = m.FirstDeathTime,
                LoadMs = loadMs,
                TickMeanMs = sorted.Average(), TickP95Ms = sorted[(int)(sorted.Length * 0.95)], TickP99Ms = sorted[(int)(sorted.Length * 0.99)], TickMaxMs = sorted.Last(),
                StageMeanMs = stageTotal.Select(x => x / Math.Max(1, ticks)).ToArray(),
                StageMaxMs = stageMax,
                RegionCount = session.World.Nav.RegionCount, EdgeCount = session.World.Nav.Edges.Length, CoverPoints = session.World.Cover.Count,
                ManagedBytes = GC.GetTotalMemory(false),
                IntentHistogram = intents,
            };
            int minutes = (int)Math.Ceiling(r.Duration / 60f) + 1;
            r.DeathsPerMinute = new int[minutes];
            r.ShotsPerMinute = new int[minutes];
            for (int b = 0; b < session.World.Timeline.Length; b++)
            {
                int minute = b / 6;
                if (minute >= minutes) break;
                var tb = session.World.Timeline[b];
                r.DeathsPerMinute[minute] += tb.BlueDeaths + tb.RedDeaths;
                r.ShotsPerMinute[minute] += tb.Shots;
                r.Hits += tb.Hits;
            }
            if (!o.Quiet && o.Profile)
            {
                Console.WriteLine("  stage                mean ms   max ms");
                for (int s = 0; s < stages; s++)
                    Console.WriteLine($"  {SimulationPipeline.StageNames[s],-20} {r.StageMeanMs[s],8:F3} {r.StageMaxMs[s],8:F2}");
                Console.WriteLine("  deaths/min: " + string.Join(" ", r.DeathsPerMinute));
                Console.WriteLine("  intents:    " + string.Join(", ", intents.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key} {kv.Value}")));
                Console.WriteLine($"  nav regions {r.RegionCount}, edges {r.EdgeCount}, cover points {r.CoverPoints}");
            }
            replay?.Write(replayPath);
            session.Dispose();
            return r;
        }

        static string ToJson(Options o, List<MatchResult> results)
        {
            var sb = new StringBuilder();
            sb.Append("{\"soldiers\":").Append(o.PerTeam * 2).Append(",\"matches\":[");
            for (int i = 0; i < results.Count; i++)
            {
                var r = results[i];
                if (i > 0) sb.Append(',');
                sb.Append('{');
                sb.Append($"\"seed\":{r.Seed},\"duration\":{r.Duration:F1},\"winner\":\"{r.Winner}\",\"blueAlive\":{r.BlueAlive},\"redAlive\":{r.RedAlive},");
                sb.Append($"\"shots\":{r.Shots},\"hits\":{r.Hits},\"deaths\":{r.Deaths},\"firstContact\":{r.FirstContact:F1},\"firstDeath\":{r.FirstDeath:F1},");
                sb.Append($"\"loadMs\":{r.LoadMs:F1},\"tickMeanMs\":{r.TickMeanMs:F3},\"tickP95Ms\":{r.TickP95Ms:F3},\"tickP99Ms\":{r.TickP99Ms:F3},\"tickMaxMs\":{r.TickMaxMs:F3},");
                sb.Append("\"stageMeanMs\":{");
                for (int s = 0; s < r.StageMeanMs.Length; s++) { if (s > 0) sb.Append(','); sb.Append($"\"{SimulationPipeline.StageNames[s]}\":{r.StageMeanMs[s]:F4}"); }
                sb.Append("},\"deathsPerMinute\":[").Append(string.Join(",", r.DeathsPerMinute)).Append("]");
                sb.Append(",\"shotsPerMinute\":[").Append(string.Join(",", r.ShotsPerMinute)).Append("]");
                sb.Append('}');
            }
            sb.Append("]}");
            return sb.ToString();
        }
    }

    /// <summary>
    /// Compact replay for the HTML battle viewer: 2 m map raster (category + height), soldier frames
    /// (5 bytes per soldier: x, z in decimetres + packed state) every N ticks, sampled shots and deaths.
    /// </summary>
    sealed class ReplayWriter
    {
        readonly BattleSession _s;
        readonly int _every;
        readonly List<string> _frames = new List<string>();
        readonly List<float> _frameTimes = new List<float>();
        readonly List<int[]> _alive = new List<int[]>();
        readonly StringBuilder _shots = new StringBuilder();
        readonly StringBuilder _deaths = new StringBuilder();
        readonly byte[] _buf;
        int _shotCount;

        public ReplayWriter(BattleSession s, int every)
        {
            _s = s; _every = Math.Max(1, every);
            _buf = new byte[s.World.SoldierCount * 5];
        }

        static int IntentGroup(Intent i)
        {
            switch (i)
            {
                case Intent.Engage: case Intent.Suppress: return 1;
                case Intent.TakeCover: case Intent.HoldPosition: case Intent.Reload: return 2;
                case Intent.SelfAid: case Intent.BuddyAid: return 3;
                case Intent.Retreat: case Intent.Pinned: return 4;
                case Intent.Resupply: case Intent.Scavenge: return 5;
                case Intent.Flank: case Intent.Investigate: return 6;
                default: return 0;
            }
        }

        public void Capture(int tick)
        {
            var w = _s.World;
            for (int e = 0; e < w.Events.Length; e++)
            {
                var ev = w.Events[e];
                if (ev.Type == SimEventType.SoldierDied)
                {
                    if (_deaths.Length > 0) _deaths.Append(',');
                    _deaths.Append($"[{_s.SimTime:F1},{ev.Position.x:F0},{ev.Position.z:F0},{(int)w.Identity[ev.A].Team}]");
                }
                else if (ev.Type == SimEventType.ShotFired && (_shotCount++ % 3) == 0)
                {
                    if (_shots.Length > 0) _shots.Append(',');
                    _shots.Append($"[{_s.SimTime:F1},{ev.Position.x:F0},{ev.Position.z:F0},{ev.Direction.x:F2},{ev.Direction.z:F2},{(int)w.Identity[ev.A].Team}]");
                }
            }
            if (tick % _every != 0) return;
            for (int i = 0; i < w.SoldierCount; i++)
            {
                var k = w.Kinematics[i]; var h = w.Health[i];
                int x = (int)math.clamp(k.Position.x * 10f, 0, 65535), z = (int)math.clamp(k.Position.z * 10f, 0, 65535);
                int hs = h.Alive == 0 ? 3 : h.State == HealthState.Incapacitated ? 2 : (h.State >= HealthState.LightInjury && h.State != HealthState.UnderTreatment ? 1 : 0);
                if (h.State == HealthState.UnderTreatment) hs = 1;
                int state = hs | ((int)k.Stance << 2) | (IntentGroup(w.Brain[i].Intent) << 4) | (w.Identity[i].IsPlayer != 0 ? 0x80 : 0);
                _buf[i * 5] = (byte)(x & 255); _buf[i * 5 + 1] = (byte)(x >> 8);
                _buf[i * 5 + 2] = (byte)(z & 255); _buf[i * 5 + 3] = (byte)(z >> 8);
                _buf[i * 5 + 4] = (byte)state;
            }
            _frames.Add(Convert.ToBase64String(_buf));
            _frameTimes.Add(_s.SimTime);
            _alive.Add(new[] { w.Teams[0].Alive, w.Teams[1].Alive });
        }

        byte[] MapRaster(out int size)
        {
            var map = _s.World.Map;
            size = map.Width / 2;
            var bytes = new byte[size * size * 2];
            for (int pz = 0; pz < size; pz++)
                for (int px = 0; px < size; px++)
                {
                    int cat = 0; float hsum = 0f;
                    for (int dz = 0; dz < 2; dz++)
                        for (int dx = 0; dx < 2; dx++)
                        {
                            var c = map.Cells[map.Index(px * 2 + dx, pz * 2 + dz)];
                            float g = c.Ground * TacticalMap.HeightScale;
                            hsum += g;
                            int k = 1; // grass
                            if (c.HasSpan0)
                            {
                                float top = (c.HasSpan1 ? c.S1Hi : c.S0Hi) * TacticalMap.HeightScale - g;
                                if ((c.Flags & CellFlags.Interior) != 0) k = 9;
                                else if (c.Material == SurfaceMaterial.Wood && top > 6f) k = 8;
                                else k = top > 1.8f ? 7 : 6;
                            }
                            else if ((c.Flags & CellFlags.Water) != 0) k = 5;
                            else if (c.GroundMaterial == SurfaceMaterial.Concrete) k = 4;
                            else if ((c.Flags & CellFlags.Road) != 0) k = 3;
                            else if (c.VegDensity > 90) k = c.VegTop >= 15 ? 2 : 10;
                            if (k > cat) cat = k;
                        }
                    float h = hsum / 4f;
                    bytes[(pz * size + px) * 2] = (byte)cat;
                    bytes[(pz * size + px) * 2 + 1] = (byte)math.clamp((h - 6f) * 6f, 0f, 255f);
                }
            return bytes;
        }

        public void Write(string path)
        {
            var w = _s.World;
            var sb = new StringBuilder();
            var raster = MapRaster(out int size);
            sb.Append("{\"version\":1,\"mapSize\":").Append(size).Append(",\"cell\":2,\"map\":\"").Append(Convert.ToBase64String(raster)).Append('"');
            sb.Append(",\"n\":").Append(w.SoldierCount).Append(",\"frameDt\":").Append((_every * _s.Dt).ToString("F3"));
            var m = _s.Match;
            sb.Append(",\"result\":{\"winner\":\"").Append(m.Ended != 0 ? m.Winner.ToString() : "none").Append("\",\"duration\":").Append((m.Ended != 0 ? m.EndTime : _s.SimTime).ToString("F1"))
              .Append(",\"firstContact\":").Append(m.FirstContactTime.ToString("F1")).Append(",\"shots\":").Append(m.TotalShots).Append('}');
            sb.Append(",\"teams\":\"");
            for (int i = 0; i < w.SoldierCount; i++) sb.Append((int)w.Identity[i].Team);
            sb.Append("\",\"roles\":\"");
            for (int i = 0; i < w.SoldierCount; i++) sb.Append((int)w.Identity[i].Role);
            sb.Append("\",\"objectives\":[");
            for (int o = 0; o < w.Objectives.Length; o++) { if (o > 0) sb.Append(','); sb.Append($"[{w.Objectives[o].Position.x:F0},{w.Objectives[o].Position.z:F0},{w.Objectives[o].Radius:F0}]"); }
            sb.Append("],\"crates\":[");
            for (int c = 0; c < w.Crates.Length; c++) { if (c > 0) sb.Append(','); sb.Append($"[{w.Crates[c].Position.x:F0},{w.Crates[c].Position.z:F0},{(int)w.Crates[c].Team}]"); }
            sb.Append("],\"times\":[").Append(string.Join(",", _frameTimes.Select(t => t.ToString("F1")))).Append(']');
            sb.Append(",\"alive\":[").Append(string.Join(",", _alive.Select(a => $"[{a[0]},{a[1]}]"))).Append(']');
            sb.Append(",\"frames\":[").Append(string.Join(",", _frames.Select(f => "\"" + f + "\""))).Append(']');
            sb.Append(",\"shots\":[").Append(_shots).Append("],\"deaths\":[").Append(_deaths).Append("]}");
            File.WriteAllText(path, sb.ToString());
            Console.WriteLine($"replay written: {path} ({new FileInfo(path).Length / 1024} KB, {_frames.Count} frames)");
        }
    }
}

namespace Attrition.Headless
{
    static class Diagnostics
    {
        public static void Print(BattleSession s)
        {
            var w = s.World;
            var intents = new Dictionary<Intent, int>();
            int stuck = 0, noContacts = 0, able = 0, farFromEnemy = 0, waitingPath = 0, moving = 0;
            double sumNearest = 0;
            var orders = new Dictionary<SquadOrder, int>();
            for (int q = 0; q < w.SquadCount; q++) if (w.Squads[q].Able > 0) { var o = w.Squads[q].Order; orders.TryGetValue(o, out int c); orders[o] = c + 1; }
            for (int i = 0; i < w.SoldierCount; i++)
            {
                var h = w.Health[i];
                if (h.Alive == 0 || h.State == HealthState.Incapacitated) continue;
                able++;
                var b = w.Brain[i]; var k = w.Kinematics[i]; var nav = w.NavState[i];
                intents.TryGetValue(b.Intent, out int ic); intents[b.Intent] = ic + 1;
                if (b.HasMoveGoal != 0 && k.Speed < 0.1f && w.Combat[i].Action == ActionState.None && k.Traversal == TraversalType.None) stuck++;
                if (b.HasMoveGoal != 0 && nav.PathRequested != 0) waitingPath++;
                if (k.Speed > 0.3f) moving++;
                bool any = false;
                for (int c = 0; c < BattleWorld.MaxContacts; c++) if (w.Contacts[i * BattleWorld.MaxContacts + c].SoldierId >= 0) any = true;
                if (!any) noContacts++;
                float best = 1e9f;
                for (int j = 0; j < w.SoldierCount; j++)
                {
                    if (w.Identity[j].Team == w.Identity[i].Team || w.Health[j].Alive == 0) continue;
                    best = Math.Min(best, math.distance(w.Kinematics[j].Position, k.Position));
                }
                sumNearest += best;
                if (best > 300f) farFromEnemy++;
            }
            Console.WriteLine($"    [diag] able {able} moving {moving} stuck {stuck} waitingPath {waitingPath} noContacts {noContacts} nearestEnemy avg {sumNearest / Math.Max(1, able):F0} m, >300m {farFromEnemy}");
            Console.WriteLine("    [diag] intents " + string.Join(", ", intents.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key} {kv.Value}")));
            Console.WriteLine("    [diag] orders  " + string.Join(", ", orders.Select(kv => $"{kv.Key} {kv.Value}")));
            int shown = 0;
            for (int i = 0; i < w.SoldierCount && shown < 6; i++)
            {
                var h = w.Health[i];
                if (h.Alive == 0) continue;
                var b = w.Brain[i]; var k = w.Kinematics[i]; var nav = w.NavState[i];
                bool stuckNow = b.HasMoveGoal != 0 && k.Speed < 0.1f && w.Combat[i].Action == ActionState.None && k.Traversal == TraversalType.None;
                if (!stuckNow && !(w.Teams[(int)w.Identity[i].Team].Alive <= 3)) continue;
                shown++;
                int region = w.Nav.RegionAt(k.Position, k.Level);
                float fd = nav.Mode == 1 && region >= 0 ? w.Flow.DistanceAt(nav.FlowField, region) : -1;
                Console.WriteLine($"      #{i} {w.Identity[i].Team} {h.State} pos {k.Position} L{k.Level} intent {b.Intent} mode {nav.Mode} field {nav.FlowField} region {region} fdist {fd:F0} goal {nav.FinalGoal} path {nav.PathIndex}/{nav.PathLength} req {nav.PathRequested} fail {nav.PathFailed} stamina {w.Stamina[i].Current:F0} cell walk0 {w.Map.IsWalkable(w.Map.IndexOf(k.Position),0)} treatedBy {h.TreatedBy} stab {h.Stabilised} stabT {h.StabiliseTimer:F1} shock {h.Shock:F2} bleed {h.BleedRate:F2} loss {h.BloodLoss:F0} pain {h.Pain:F2} morph {h.MorphineLevel:F2}");
            }
        }
    }
}
