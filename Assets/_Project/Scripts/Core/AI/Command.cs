using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Attrition.Simulation
{
    public struct FlowRequest
    {
        public byte Active;
        public short Field;
        public float3 Goal;
        public float Radius;
    }

    /// <summary>
    /// Squad level (radio blackboard, leader succession, regrouping) and team level (commander assigning squads to
    /// objectives with a posture that follows the course of the battle). Commanders only use what their own soldiers
    /// perceived plus public information (alive counts shown on the HUD): no omniscience.
    /// </summary>
    [BurstCompile]
    public struct CommandJob : IJob
    {
        public BattleWorld W;
        public float Time;
        public float Dt;
        public NativeArray<FlowRequest> FlowRequests;   // 2 * DynamicFieldsPerTeam

        public void Execute()
        {
            UpdateSquads();
            UpdateIntel();
            for (int t = 0; t < 2; t++)
            {
                var team = W.Teams[t];
                if (Time - team.LastCommandTime >= W.Config.Battle.CommanderInterval || Time < 0.05f)
                {
                    team.LastCommandTime = Time;
                    W.Teams[t] = team;
                    Command((TeamId)t);
                }
            }
        }

        // ------------------------------------------------------------------------------------ squads
        void UpdateSquads()
        {
            int n = W.SoldierCount;
            for (int s = 0; s < W.SquadCount; s++)
            {
                var sq = W.Squads[s];
                sq.Alive = 0; sq.Able = 0; sq.Leader = -1; sq.Morale = 0f;
                sq.Centroid = float3.zero;
                W.Squads[s] = sq;
            }
            for (int i = 0; i < n; i++)
            {
                var id = W.Identity[i];
                if (id.Squad < 0) continue;
                var h = W.Health[i];
                if (h.Alive == 0) continue;
                var sq = W.Squads[id.Squad];
                sq.Alive++;
                if (h.State != HealthState.Incapacitated)
                {
                    sq.Able++;
                    sq.Centroid += W.Kinematics[i].Position;
                    sq.Morale += W.Morale[i].Morale;
                    if (sq.Leader < 0 || W.Identity[sq.Leader].SquadSlot > id.SquadSlot) sq.Leader = i;
                }
                W.Squads[id.Squad] = sq;
            }
            for (int s = 0; s < W.SquadCount; s++)
            {
                var sq = W.Squads[s];
                if (sq.Able > 0) { sq.Centroid /= sq.Able; sq.Morale /= sq.Able; }
                W.Squads[s] = sq;
            }

            // radio blackboard: members' fresh contacts become squad knowledge
            for (int i = 0; i < n; i++)
            {
                var id = W.Identity[i];
                if (id.Squad < 0 || W.Health[i].Alive == 0 || W.Health[i].State == HealthState.Incapacitated) continue;
                int cb = i * BattleWorld.MaxContacts;
                int sb = id.Squad * BattleWorld.SquadContactSlots;
                for (int k = 0; k < BattleWorld.MaxContacts; k++)
                {
                    var c = W.Contacts[cb + k];
                    if (c.SoldierId < 0 || Time - c.LastSeen > 2f || c.Accuracy < 0.45f) continue;
                    if (c.Source == ContactSource.Squad) continue; // do not echo
                    int slot = -1, oldest = sb; float oldestT = float.MaxValue;
                    for (int q = 0; q < BattleWorld.SquadContactSlots; q++)
                    {
                        var sc0 = W.SquadContacts[sb + q];
                        if (sc0.SoldierId == c.SoldierId) { slot = sb + q; break; }
                        float tt = sc0.SoldierId < 0 ? -1e9f : sc0.LastSeen;
                        if (tt < oldestT) { oldestT = tt; oldest = sb + q; }
                    }
                    if (slot < 0)
                    {
                        slot = oldest;
                        W.SquadContacts[slot] = new SquadContact { SoldierId = c.SoldierId, Position = c.Position, LastSeen = c.LastSeen, FirstReport = Time, Accuracy = c.Accuracy };
                    }
                    else
                    {
                        var sc = W.SquadContacts[slot];
                        if (c.LastSeen >= sc.LastSeen) { sc.Position = c.Position; sc.LastSeen = c.LastSeen; sc.Accuracy = c.Accuracy; }
                        W.SquadContacts[slot] = sc;
                    }
                    if (c.Visible != 0)
                    {
                        var sq = W.Squads[id.Squad];
                        sq.LastContactTime = Time;
                        W.Squads[id.Squad] = sq;
                        var team = W.Teams[(int)id.Team];
                        team.LastContactTime = Time;
                        W.Teams[(int)id.Team] = team;
                        var m = W.Match[0];
                        if (m.FirstContactTime <= 0f) { m.FirstContactTime = Time; W.Match[0] = m; }
                    }
                }
            }
            // drop dead contacts
            for (int q = 0; q < W.SquadContacts.Length; q++)
            {
                var sc = W.SquadContacts[q];
                if (sc.SoldierId >= 0 && (W.Health[sc.SoldierId].Alive == 0 || Time - sc.LastSeen > 45f))
                {
                    sc.SoldierId = -1;
                    W.SquadContacts[q] = sc;
                }
            }
        }

        void UpdateIntel()
        {
            int sectors = W.SectorsX * W.SectorsZ;
            for (int t = 0; t < 2; t++)
                for (int s = 0; s < sectors; s++)
                {
                    var si = W.Intel[t * sectors + s];
                    si.EnemyEstimate *= math.exp(-Dt / 90f);
                    W.Intel[t * sectors + s] = si;
                }
            for (int sq = 0; sq < W.SquadCount; sq++)
            {
                int t = (int)W.Squads[sq].Team;
                for (int q = 0; q < BattleWorld.SquadContactSlots; q++)
                {
                    var sc = W.SquadContacts[sq * BattleWorld.SquadContactSlots + q];
                    if (sc.SoldierId < 0 || Time - sc.LastSeen > 1f) continue;
                    int s = W.SectorIndex(sc.Position);
                    var si = W.Intel[t * sectors + s];
                    si.EnemyEstimate = math.min(si.EnemyEstimate + 0.08f, 40f);
                    si.LastSeen = Time;
                    si.LastPos = sc.Position;
                    W.Intel[t * sectors + s] = si;
                }
            }
        }

        // ------------------------------------------------------------------------------------ commander
        void Command(TeamId team)
        {
            int t = (int)team, e = 1 - t;
            var ts = W.Teams[t];
            var es = W.Teams[e];
            float ratio = (float)math.max(ts.Able, 1) / math.max(es.Able, 1);
            int ownBaseObj = team == TeamId.Blue ? W.BaseObjectiveBlue : W.BaseObjectiveRed;
            int enemyBaseObj = team == TeamId.Blue ? W.BaseObjectiveRed : W.BaseObjectiveBlue;
            float3 ownBase = W.Objectives[ownBaseObj].Position, enemyBase = W.Objectives[enemyBaseObj].Position;

            byte posture;
            bool hadContact = ts.LastContactTime > 0f;
            bool quiet = (hadContact && Time - ts.LastContactTime > 45f) || (!hadContact && Time > 360f);
            if (es.Alive <= 80 || quiet) posture = 3;
            else if (ratio > 1.2f) posture = 1;
            else if (ratio < 0.75f) posture = 2;
            else posture = 0;
            // battle tempo: the longer the battle, the further forward the balanced commander looks for objectives
            float tempo = math.saturate((Time - 60f) / 420f);
            float focus = 0.5f + 0.28f * tempo;
            ts.Posture = posture;
            W.Teams[t] = ts;

            int sectors = W.SectorsX * W.SectorsZ;
            int objCount = W.Objectives.Length;
            var weight = new NativeArray<float>(objCount, Allocator.Temp);
            var assigned = new NativeArray<int>(objCount, Allocator.Temp);
            var known = new NativeArray<float>(objCount, Allocator.Temp);
            for (int o = 0; o < objCount; o++)
            {
                var op = W.Objectives[o];
                float k = 0f;
                for (int s = 0; s < sectors; s++)
                {
                    var si = W.Intel[t * sectors + s];
                    if (si.EnemyEstimate < 0.05f || Time - si.LastSeen > 60f) continue;
                    if (math.distance(si.LastPos.xz, op.Position.xz) < op.Radius + 80f) k += si.EnemyEstimate;
                }
                known[o] = k;
                float dOwn = math.distance(op.Position.xz, ownBase.xz), dEnemy = math.distance(op.Position.xz, enemyBase.xz);
                float front = dOwn / math.max(dOwn + dEnemy, 1f);
                float wgt;
                switch (posture)
                {
                    case 1: wgt = op.Value * (0.45f + front * 0.9f) + math.min(k, 8f) * 0.06f; break;
                    case 2: wgt = op.Value * (1.35f - front) + (front < 0.35f ? 0.4f : 0f) + math.min(k, 8f) * 0.04f; break;
                    case 3: wgt = op.Value * (0.3f + front) + math.min(k, 8f) * 0.15f; break;
                    default:
                        // opening phase: both commanders race for the contested centre; later the focus moves forward
                        float spread = Time < 90f ? 1.5f : 0.9f;
                        wgt = op.Value * math.max(0.05f, 1f - math.abs(front - focus) * spread) + math.min(k, 8f) * 0.07f;
                        break;
                }
                if (o == ownBaseObj && posture != 2) wgt *= 0.25f;
                if (o == enemyBaseObj && posture != 3 && posture != 1) wgt *= 0.15f;
                weight[o] = math.max(wgt, 0.01f);
            }

            // dynamic sweep targets: most recent enemy sightings, refreshed through incremental flow fields
            int dynBase = W.DynamicFieldStart + t * BattleWorld.DynamicFieldsPerTeam;
            int dynCount = 0;
            if (posture == 3)
            {
                for (int slot = 0; slot < BattleWorld.DynamicFieldsPerTeam; slot++)
                {
                    float bestT = -1f; float3 bestP = enemyBase;
                    for (int s = 0; s < sectors; s++)
                    {
                        var si = W.Intel[t * sectors + s];
                        if (si.LastSeen <= 0f || si.LastSeen <= bestT) continue;
                        bool used = false;
                        for (int q = 0; q < slot; q++)
                            if (math.distance(W.Flow.Goal[dynBase + q].xz, si.LastPos.xz) < 120f) used = true;
                        if (used) continue;
                        bestT = si.LastSeen; bestP = si.LastPos;
                    }
                    if (bestT < 0f)
                    {
                        // no fresh intel: search enemy-side objectives in rotation (enemy base last)
                        int pick = (slot * 5 + (int)(Time / 45f)) % objCount;
                        for (int tries = 0; tries < objCount; tries++)
                        {
                            int o = (pick + tries) % objCount;
                            float dOwn = math.distance(W.Objectives[o].Position.xz, ownBase.xz), dEn = math.distance(W.Objectives[o].Position.xz, enemyBase.xz);
                            if (dOwn / math.max(dOwn + dEn, 1f) > 0.45f) { pick = o; break; }
                        }
                        bestP = W.Objectives[pick].Position;
                    }
                    RequestField(dynBase + slot, t * BattleWorld.DynamicFieldsPerTeam + slot, bestP);
                    dynCount++;
                }
            }

            // sweeping squads that reached their target without contact mark the area as checked
            if (posture == 3)
            {
                for (int s = 0; s < W.SquadCount; s++)
                {
                    var sq = W.Squads[s];
                    if (sq.Team != team || sq.Able == 0 || sq.Order != SquadOrder.Sweep) continue;
                    if (math.distance(sq.Centroid.xz, sq.Anchor.xz) > 35f || Time - sq.LastContactTime < 15f) continue;
                    for (int sec = 0; sec < sectors; sec++)
                    {
                        var si = W.Intel[t * sectors + sec];
                        if (si.LastSeen > 0f && math.distance(si.LastPos.xz, sq.Anchor.xz) < 90f)
                        {
                            si.LastSeen = 0f; si.EnemyEstimate = 0f;
                            W.Intel[t * sectors + sec] = si;
                        }
                    }
                }
            }

            // regroup: fold decimated squads into a nearby friendly squad
            for (int s = 0; s < W.SquadCount; s++)
            {
                var sq = W.Squads[s];
                if (sq.Team != team || sq.Able == 0 || sq.Able > 2) continue;
                int bestS = -1; float bestD = 300f;
                for (int o = 0; o < W.SquadCount; o++)
                {
                    if (o == s) continue;
                    var other = W.Squads[o];
                    if (other.Team != team || other.Able < 2 || other.Alive + sq.Alive > 10) continue;
                    float d = math.distance(other.Centroid, sq.Centroid);
                    if (d < bestD) { bestD = d; bestS = o; }
                }
                if (bestS >= 0) MergeSquad(s, bestS);
            }

            // assign squads (stable: engaged squads keep their task)
            for (int s = 0; s < W.SquadCount; s++)
            {
                var sq = W.Squads[s];
                if (sq.Team != team || sq.Able == 0) continue;
                bool engaged = Time - sq.LastContactTime < 12f && posture != 3;
                int bestO = sq.Objective; float bestScore = -1e9f;
                bool useDynamic = posture == 3 && dynCount > 0;
                if (useDynamic && !engaged)
                {
                    int slot = s % dynCount;
                    sq.Objective = -1;
                    sq.FlowField = (short)(dynBase + slot);
                    sq.Anchor = W.Flow.Goal[dynBase + slot];
                    sq.Order = SquadOrder.Sweep;
                    sq.UpperLevel = 0;
                }
                else
                {
                    if (!(engaged && sq.Objective >= 0))
                    {
                        for (int o = 0; o < objCount; o++)
                        {
                            float d = math.distance(sq.Centroid.xz, W.Objectives[o].Position.xz);
                            // a squad that has held a quiet objective for a while moves on (keeps pressure on the enemy)
                            bool current = o == sq.Objective;
                            bool quietHere = current && Time - sq.OrderTime > 35f && Time - sq.LastContactTime > 30f
                                             && math.distance(sq.Centroid.xz, W.Objectives[o].Position.xz) < W.Objectives[o].Radius + 30f;
                            float stick = current ? (quietHere ? -0.35f : 0.25f) : 0f;
                            float score = weight[o] / (1f + assigned[o] * 0.9f) - d / 700f + stick;
                            if (score > bestScore) { bestScore = score; bestO = o; }
                        }
                    }
                    if (bestO < 0) bestO = ownBaseObj;
                    var op = W.Objectives[bestO];
                    float dOwn = math.distance(op.Position.xz, ownBase.xz), dEnemy = math.distance(op.Position.xz, enemyBase.xz);
                    float front = dOwn / math.max(dOwn + dEnemy, 1f);
                    if (bestO != sq.Objective) sq.OrderTime = Time;
                    sq.Objective = (short)bestO;
                    sq.FlowField = op.FlowField;
                    sq.Anchor = op.Position;
                    sq.UpperLevel = op.PreferUpper;
                    if (posture == 2) sq.Order = front < 0.45f ? SquadOrder.Defend : SquadOrder.FallBack;
                    else if (front > 0.5f || posture == 1) sq.Order = SquadOrder.Assault;
                    else if (known[bestO] > 0.5f && front < 0.4f) sq.Order = SquadOrder.Hold;
                    else sq.Order = SquadOrder.Advance;
                }
                if (sq.Objective >= 0) assigned[sq.Objective] = assigned[sq.Objective] + 1;
                // facing: towards the nearest known enemy around the anchor, else towards the enemy base
                float2 face = math.normalizesafe(enemyBase.xz - sq.Anchor.xz, new float2(1, 0));
                float bestK = 1e9f;
                for (int q = 0; q < BattleWorld.SquadContactSlots; q++)
                {
                    var sc = W.SquadContacts[s * BattleWorld.SquadContactSlots + q];
                    if (sc.SoldierId < 0 || Time - sc.LastSeen > 30f) continue;
                    float d = math.distance(sc.Position.xz, sq.Anchor.xz);
                    if (d < bestK && d > 5f) { bestK = d; face = math.normalizesafe(sc.Position.xz - sq.Anchor.xz, face); }
                }
                sq.Facing = face;
                W.Squads[s] = sq;
            }
            weight.Dispose(); assigned.Dispose(); known.Dispose();
        }

        void MergeSquad(int from, int into)
        {
            // collect used slots of the target squad
            int used = 0;
            for (int i = 0; i < W.SoldierCount; i++)
            {
                var id = W.Identity[i];
                if (id.Squad == into && W.Health[i].Alive != 0) used |= 1 << id.SquadSlot;
            }
            for (int i = 0; i < W.SoldierCount; i++)
            {
                var id = W.Identity[i];
                if (id.Squad != from || W.Health[i].Alive == 0) continue;
                int slot = -1;
                for (int q = 0; q < 10; q++) if ((used & (1 << q)) == 0) { slot = q; break; }
                if (slot < 0) break;
                used |= 1 << slot;
                id.Squad = (short)into;
                id.SquadSlot = (byte)slot;
                W.Identity[i] = id;
                var b = W.Brain[i];
                b.WakeRequested = 1;
                W.Brain[i] = b;
            }
            var sq = W.Squads[from];
            sq.Able = 0; sq.Alive = 0;
            W.Squads[from] = sq;

        }

        void RequestField(int field, int requestSlot, float3 goal)
        {
            if (W.Flow.Valid[field] != 0 && math.distance(W.Flow.Goal[field].xz, goal.xz) < 40f) return;
            var r = FlowRequests[requestSlot];
            if (r.Active != 0 && math.distance(r.Goal.xz, goal.xz) < 40f) return;
            FlowRequests[requestSlot] = new FlowRequest { Active = 1, Field = (short)field, Goal = goal, Radius = 25f };
        }
    }

    /// <summary>
    /// Time-sliced Dijkstra for dynamic flow fields: at most `Budget` node expansions per tick so rebuilding a
    /// field never causes a frame-time spike. The finished field is swapped in atomically (scratch -> field).
    /// </summary>
    [BurstCompile]
    public struct IncrementalFlowJob : IJob
    {
        public NavGraph Nav;
        public FlowFieldSet Flow;
        public MinHeap Heap;
        public NativeArray<float> Scratch;
        public NativeArray<FlowRequest> Requests;
        public NativeArray<int> State;    // [0] active request index (-1 none), [1] heap count
        public int Budget;

        public void Execute()
        {
            int active = State[0];
            Heap.Count = State[1];
            if (active < 0)
            {
                // round-robin over the request slots so neither team's commander is always served first
                int startSlot = State.Length > 2 ? State[2] : 0;
                for (int k = 0; k < Requests.Length; k++)
                {
                    int r = (startSlot + k) % Requests.Length;
                    if (Requests[r].Active == 0) continue;
                    active = r;
                    if (State.Length > 2) State[2] = (r + 1) % Requests.Length;
                    var req = Requests[r];
                    for (int n = 0; n < Scratch.Length; n++) Scratch[n] = 1e9f;
                    Heap.Count = 0;
                    int seed = Nav.RegionNear(req.Goal, 0);
                    if (seed >= 0) { Scratch[seed] = 0f; Heap.Push(0f, seed); }
                    // a few extra seeds in the goal radius for smoother arrival
                    for (int dz = -1; dz <= 1; dz++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int rr = Nav.RegionNear(req.Goal + new float3(dx * 8f, 0, dz * 8f), 0);
                            if (rr >= 0 && Scratch[rr] > 5f) { Scratch[rr] = 4f; Heap.Push(4f, rr); }
                        }
                    break;
                }
                if (active < 0) { State[0] = -1; State[1] = 0; return; }
            }
            int pops = 0;
            while (pops < Budget && Heap.Pop(out float key, out int cur))
            {
                pops++;
                if (key > Scratch[cur] + 1e-4f) continue;
                int e0 = Nav.EdgeStart[cur], e1 = Nav.EdgeStart[cur + 1];
                for (int e = e0; e < e1; e++)
                {
                    var edge = Nav.Edges[e];
                    // reverse cost lookup (edge nb -> cur)
                    float back = 1e7f;
                    int b0 = Nav.EdgeStart[edge.To], b1 = Nav.EdgeStart[edge.To + 1];
                    for (int be = b0; be < b1; be++) if (Nav.Edges[be].To == cur && Nav.Edges[be].Cost < back) back = Nav.Edges[be].Cost;
                    float nd = key + back;
                    if (nd < Scratch[edge.To]) { Scratch[edge.To] = nd; Heap.Push(nd, edge.To); }
                }
            }
            if (Heap.Count == 0)
            {
                var req = Requests[active];
                int baseIdx = req.Field * Flow.RegionCount;
                for (int n = 0; n < Flow.RegionCount; n++) Flow.Dist[baseIdx + n] = Scratch[n];
                Flow.Goal[req.Field] = req.Goal;
                Flow.Valid[req.Field] = 1;
                Flow.Version[req.Field] = Flow.Version[req.Field] + 1;
                req.Active = 0;
                Requests[active] = req;
                State[0] = -1; State[1] = 0;
                return;
            }
            State[0] = active;
            State[1] = Heap.Count;
        }
    }
}
