using Attrition.Simulation;
using UnityEngine;

namespace Attrition.Presentation
{
    /// <summary>
    /// Maps the 500 simulated soldiers onto a small number of visual representations, every frame:
    ///   render tier 0 → full rig GameObject (pooled, budgeted), tier 1 → same rig with reduced animation rate,
    ///   tier 2/3 → GPU-instanced crowd meshes, tier 4 → nothing (still fully simulated).
    /// Realistic soldiers come in several model variants per team (Profile.BlueVariants / RedVariants); the variant of
    /// a soldier is fixed by its visual seed so it never changes appearance when it changes tier.
    /// Positions are interpolated between the last two simulation ticks. Switching representation never changes
    /// a soldier's simulated state; a short cross-fade hides the swap. Near deaths use pooled ragdolls (budgeted)
    /// that freeze into a static corpse once they settle.
    /// </summary>
    public sealed class SoldierPresentationManager : MonoBehaviour
    {
        public SoldierVisualProfile Profile;
        public Transform Viewer;
        public float CrossFadeTime = 0.25f;
        public int MaxActiveRagdolls = 8;
        public float RagdollSettleTime = 3.5f;
        public int PrewarmPerVariant = 5;

        BattleBridge _bridge;
        GameObjectPool _tier0Pool, _tier1Pool, _ragdollPool;     // legacy single-prefab path
        GameObjectPool[][] _variantPools, _ragdollPools;           // [team][variant]
        SoldierVisual[] _bound;           // per soldier: current proxy (or null)
        byte[] _boundTier;
        short[] _boundPool;               // team * 64 + variant (-1 legacy)
        float[] _fade;
        int _playerSoldier = -1;
        readonly InstancedCrowdRenderer[] _crowd = { new InstancedCrowdRenderer(), new InstancedCrowdRenderer() };
        readonly InstancedCrowdRenderer[] _crowdLow = { new InstancedCrowdRenderer(), new InstancedCrowdRenderer() };
        GameObject[] _ragdolls;
        short[] _ragdollPoolId;
        float[] _ragdollTime;
        int[] _ragdollSoldier;
        Transform _root;
        float _presentationSimTime;
        int _t0, _t1;
        int _budget0 = -1, _budget1 = -1;

        /// <summary>Adaptive quality: how many soldiers get a full / reduced rig (the rest use the crowd renderer).</summary>
        public void SetBudgets(int tier0, int tier1) { _budget0 = tier0; _budget1 = tier1; }
        int Budget0 => _budget0 > 0 ? Mathf.Min(_budget0, Profile.Tier0Budget) : Profile.Tier0Budget;
        int Budget1 => _budget1 > 0 ? Mathf.Min(_budget1, Profile.Tier1Budget) : Profile.Tier1Budget;

        public int ActiveTier0 { get; private set; }
        public int ActiveTier1 { get; private set; }
        public int InstancedCount => _crowd[0].DrawnLastFrame + _crowd[1].DrawnLastFrame + _crowdLow[0].DrawnLastFrame + _crowdLow[1].DrawnLastFrame;
        bool UseVariants => Profile != null && Profile.BlueVariants != null && Profile.BlueVariants.Length > 0 && Profile.RedVariants != null && Profile.RedVariants.Length > 0;

        public void Initialize(BattleBridge bridge)
        {
            _bridge = bridge;
            int n = bridge.Session.World.SoldierCount;
            _bound = new SoldierVisual[n];
            _boundTier = new byte[n];
            _boundPool = new short[n];
            _fade = new float[n];
            _root = new GameObject("SoldierPools").transform;
            _root.SetParent(transform, false);
            if (Profile != null)
            {
                int budget = Profile.Tier0Budget + Profile.Tier1Budget;
                if (UseVariants)
                {
                    _variantPools = new GameObjectPool[2][];
                    _ragdollPools = new GameObjectPool[2][];
                    for (int t = 0; t < 2; t++)
                    {
                        var vs = Profile.Variants((TeamId)t);
                        var rs = Profile.Ragdolls((TeamId)t);
                        _variantPools[t] = new GameObjectPool[vs.Length];
                        _ragdollPools[t] = new GameObjectPool[vs.Length];
                        for (int v = 0; v < vs.Length; v++)
                        {
                            if (vs[v] != null) _variantPools[t][v] = new GameObjectPool(vs[v].gameObject, _root, PrewarmPerVariant, budget);
                            if (rs != null && v < rs.Length && rs[v] != null) _ragdollPools[t][v] = new GameObjectPool(rs[v], _root, 1, MaxActiveRagdolls);
                        }
                    }
                }
                else
                {
                    if (Profile.Tier0Prefab != null) _tier0Pool = new GameObjectPool(Profile.Tier0Prefab.gameObject, _root, Profile.Tier0Budget, Profile.Tier0Budget);
                    if (Profile.Tier1Prefab != null) _tier1Pool = new GameObjectPool(Profile.Tier1Prefab.gameObject, _root, Profile.Tier1Budget / 2, Profile.Tier1Budget);
                    if (Profile.RagdollPrefab != null) _ragdollPool = new GameObjectPool(Profile.RagdollPrefab, _root, MaxActiveRagdolls, MaxActiveRagdolls);
                }
            }
            _ragdolls = new GameObject[MaxActiveRagdolls];
            _ragdollPoolId = new short[MaxActiveRagdolls];
            _ragdollTime = new float[MaxActiveRagdolls];
            _ragdollSoldier = new int[MaxActiveRagdolls];
            for (int i = 0; i < MaxActiveRagdolls; i++) _ragdollSoldier[i] = -1;
            bridge.OnEvent += OnSimEvent;
        }

        void OnDestroy()
        {
            if (_bridge != null) _bridge.OnEvent -= OnSimEvent;
        }

        /// <summary>The soldier whose eyes the camera uses is never drawn in third person.</summary>
        public void SetPlayerSoldier(int soldier) => _playerSoldier = soldier;

        public void SetPresentationTime(float simTime) => _presentationSimTime = simTime;

        void LateUpdate()
        {
            if (_bridge == null || Profile == null) return;
            var view = _bridge.View;
            float alpha = view.Alpha(_presentationSimTime);
            float dt = Time.deltaTime;
            int frame = Time.frameCount;
            var cam = Viewer != null ? Viewer : (Camera.main != null ? Camera.main.transform : null);
            if (cam != null) SoldierVisual.ViewerPosition = cam.position;
            for (int t = 0; t < 2; t++)
            {
                var mat = Profile.CrowdMaterials != null && t < Profile.CrowdMaterials.Length && Profile.CrowdMaterials[t] != null ? Profile.CrowdMaterials[t] : Profile.CrowdMaterial;
                var low = Profile.CrowdMaterialsLow != null && t < Profile.CrowdMaterialsLow.Length && Profile.CrowdMaterialsLow[t] != null ? Profile.CrowdMaterialsLow[t] : mat;
                _crowd[t].Begin(Profile.CrowdMesh, mat);
                _crowdLow[t].Begin(Profile.CrowdMeshLow != null ? Profile.CrowdMeshLow : Profile.CrowdMesh, Profile.CrowdMeshLow != null ? low : mat);
            }
            _t0 = 0; _t1 = 0;
            for (int i = 0; i < _bound.Length; i++)
            {
                var a = view.Previous[i];
                var b = view.Current[i];
                byte tier = b.RenderTier;
                if (i == _playerSoldier) tier = 4;
                if (b.Health == HealthState.Dead && IsRagdolled(i)) tier = 4;
                bool wantGo = tier <= 1;
                var current = _bound[i];
                if (wantGo)
                {
                    if (current == null || _boundTier[i] != tier)
                    {
                        if (current != null) Release(i);
                        current = Acquire(i, tier, b);
                    }
                    if (current != null)
                    {
                        if (_boundTier[i] == 0) _t0++; else _t1++;
                        // animation LOD: tier 1 animators evaluate every other frame. The flag the aim rig sees is
                        // the state the animator had during THIS frame's evaluation (set last frame).
                        bool animateNext = _boundTier[i] == 0 || ((frame + i) & 1) == 0 || b.Health == HealthState.Dead;
                        current.AnimatedThisFrame = current.Animator == null || current.Animator.enabled;
                        if (current.Animator != null) current.Animator.enabled = animateNext;
                        current.Apply(a, b, alpha, _boundTier[i] == 0 ? dt : dt * 2f, b.Firing != 0 && a.Firing == 0);
                        if (_fade[i] < 1f) { _fade[i] = Mathf.Min(1f, _fade[i] + dt / CrossFadeTime); current.SetFade(_fade[i]); }
                    }
                    else wantGo = false; // budget exhausted: fall back to the crowd renderer
                }
                else if (current != null) Release(i);

                if (!wantGo && tier <= 3)
                {
                    Vector3 p = Vector3.Lerp(V(a.Position), V(b.Position), alpha);
                    float yaw = Mathf.LerpAngle(a.Yaw * Mathf.Rad2Deg, b.Yaw * Mathf.Rad2Deg, alpha);
                    float clip = CrowdClip(b);
                    float speed = Mathf.Sqrt(b.Velocity.x * b.Velocity.x + b.Velocity.z * b.Velocity.z);
                    float animFrame = (Time.time * CrowdClipRate(clip, speed) + (b.VisualSeed & 255) / 255f) % 1f;
                    Color tint = Profile.TeamTints[(int)b.Team % Profile.TeamTints.Length];
                    int team = (int)b.Team & 1;
                    if (tier == 3) _crowdLow[team].Add(p, yaw, clip, animFrame, tint);
                    else _crowd[team].Add(p, yaw, clip, animFrame, tint);
                }
            }
            for (int t = 0; t < 2; t++) { _crowd[t].End(); _crowdLow[t].End(); }
            ActiveTier0 = _t0; ActiveTier1 = _t1;
            UpdateRagdolls(dt);
        }

        /// <summary>Row of the vertex-animation texture: 0 idle, 1 walk, 2 run, 2.5 sprint, 3 crouch, 3.5 crouch walk,
        /// 4 prone, 4.5 crawl, 5 incapacitated, 6 dead (see CrowdVatBaker).</summary>
        static float CrowdClip(in SoldierRenderState s)
        {
            if (s.Health == HealthState.Dead) return 6f;
            if (s.Health == HealthState.Incapacitated) return 5f;
            float speed = Mathf.Sqrt(s.Velocity.x * s.Velocity.x + s.Velocity.z * s.Velocity.z);
            if (s.Stance == Stance.Prone) return speed > 0.15f ? 4.5f : 4f;
            if (s.Stance == Stance.Crouched) return speed > 0.3f ? 3.5f : 3f;
            return speed > 4.5f ? 2.5f : speed > 2f ? 2f : speed > 0.3f ? 1f : 0f;
        }

        /// <summary>Cycles per second so the feet match the ground speed (stride lengths of the baked clips).</summary>
        static float CrowdClipRate(float clip, float speed)
        {
            if (clip >= 5f) return 0f;
            if (clip == 1f) return Mathf.Max(0.5f, speed / 1.45f);
            if (clip == 2f) return Mathf.Max(0.8f, speed / 2.9f);
            if (clip == 2.5f) return Mathf.Max(1f, speed / 3.6f);
            if (clip == 3.5f) return Mathf.Max(0.5f, speed / 1.1f);
            if (clip == 4.5f) return Mathf.Max(0.4f, speed / 0.6f);
            return 0.3f; // idle breathing
        }

        SoldierVisual Acquire(int soldier, byte tier, in SoldierRenderState s)
        {
            // hard budgets across all variants: tier 0 first, degrade to tier 1, then to the crowd renderer
            if (tier == 0 && _t0 >= Budget0) tier = 1;
            if (tier == 1 && _t1 >= Budget1) return null;
            GameObject go = null;
            short poolId = -1;
            if (UseVariants)
            {
                int team = (int)s.Team & 1;
                var pools = _variantPools[team];
                int v = (int)((s.VisualSeed >> 16) % (uint)pools.Length);
                if (pools[v] != null) { go = pools[v].Get(); poolId = (short)(team * 64 + v); }
            }
            else
            {
                var pool = tier == 0 ? _tier0Pool : _tier1Pool;
                if (pool == null) return null;
                go = pool.Get();
                if (go == null && tier == 0 && _tier1Pool != null) { tier = 1; go = _tier1Pool.Get(); }
            }
            if (go == null) return null;
            var vis = go.GetComponent<SoldierVisual>();
            vis.Tier = tier;
            vis.Profile = Profile;
            vis.Bind(soldier, s, Profile.TeamTints[(int)s.Team % Profile.TeamTints.Length]);
            _bound[soldier] = vis;
            _boundTier[soldier] = tier;
            _boundPool[soldier] = poolId;
            _fade[soldier] = 0f;
            vis.SetFade(0f);
            return vis;
        }

        void Release(int soldier)
        {
            var v = _bound[soldier];
            if (v == null) return;
            v.Unbind();
            short id = _boundPool[soldier];
            if (id >= 0) _variantPools[id / 64][id % 64]?.Release(v.gameObject);
            else (_boundTier[soldier] == 0 ? _tier0Pool : _tier1Pool)?.Release(v.gameObject);
            _bound[soldier] = null;
        }

        void OnSimEvent(SimEvent e)
        {
            switch (e.Type)
            {
                case SimEventType.SoldierHit:
                    if (e.A >= 0 && e.A < _bound.Length && _bound[e.A] != null) _bound[e.A].PlayHit();
                    break;
                case SimEventType.SoldierDied:
                    if (e.A < 0 || e.A >= _bound.Length) break;
                    if (_bound[e.A] != null && _boundTier[e.A] == 0 && TrySpawnRagdoll(e)) Release(e.A);
                    else if (_bound[e.A] != null) _bound[e.A].PlayDeath();
                    break;
            }
        }

        bool IsRagdolled(int soldier)
        {
            for (int r = 0; r < _ragdollSoldier.Length; r++) if (_ragdollSoldier[r] == soldier) return true;
            return false;
        }

        GameObjectPool RagdollPool(short id) => id >= 0 ? (_ragdollPools != null ? _ragdollPools[id / 64][id % 64] : null) : _ragdollPool;

        bool TrySpawnRagdoll(in SimEvent e)
        {
            short poolId = _boundPool[e.A];
            var pool = RagdollPool(poolId);
            if (pool == null) return false;
            int slot = -1; float oldest = float.MaxValue;
            for (int r = 0; r < _ragdolls.Length; r++)
            {
                if (_ragdolls[r] == null) { slot = r; break; }
                if (_ragdollTime[r] < oldest) { oldest = _ragdollTime[r]; slot = r; }
            }
            if (slot < 0) return false;
            if (_ragdolls[slot] != null) { RagdollPool(_ragdollPoolId[slot])?.Release(_ragdolls[slot]); _ragdolls[slot] = null; }
            var go = pool.Get();
            if (go == null) return false;
            var src = _bound[e.A].transform;
            go.transform.SetPositionAndRotation(src.position, src.rotation);
            CopyPose(src, go.transform);
            go.SetActive(true);
            var impulse = new Vector3(e.Direction.x, 0.15f, e.Direction.z) * 45f;
            foreach (var rb in go.GetComponentsInChildren<Rigidbody>())
            {
                rb.isKinematic = false;
#if UNITY_6000_0_OR_NEWER
                rb.linearVelocity = Vector3.zero;
#else
                rb.velocity = Vector3.zero;
#endif
                rb.AddForce(impulse * (rb.mass / 10f), ForceMode.Impulse);
            }
            _ragdolls[slot] = go;
            _ragdollPoolId[slot] = poolId;
            _ragdollTime[slot] = Time.time;
            _ragdollSoldier[slot] = e.A;
            return true;
        }

        /// <summary>Copies the animated pose onto the ragdoll by bone name (the visual has extra children such as the
        /// weapon holder, so matching by child index would fail).</summary>
        static void CopyPose(Transform from, Transform to)
        {
            for (int c = 0; c < to.childCount; c++)
            {
                var t = to.GetChild(c);
                var f = from.Find(t.name);
                if (f == null) continue;
                t.localPosition = f.localPosition; t.localRotation = f.localRotation;
                CopyPose(f, t);
            }
        }

        void UpdateRagdolls(float dt)
        {
            for (int r = 0; r < _ragdolls.Length; r++)
            {
                var go = _ragdolls[r];
                if (go == null) continue;
                if (Time.time - _ragdollTime[r] < RagdollSettleTime) continue;
                // settled: freeze into a static corpse (no physics cost) until recycled
                foreach (var rb in go.GetComponentsInChildren<Rigidbody>())
                {
                    if (rb.isKinematic) continue;
                    rb.isKinematic = true;
                }
            }
        }

        static Vector3 V(Unity.Mathematics.float3 v) => new Vector3(v.x, v.y, v.z);
    }
}
