using Attrition.Simulation;
using UnityEngine;

namespace Attrition.Presentation
{
    /// <summary>
    /// Maps the 500 simulated soldiers onto a small number of visual representations, every frame:
    ///   render tier 0 → full rig GameObject (pooled, budgeted), tier 1 → reduced rig GameObject,
    ///   tier 2/3 → GPU-instanced crowd meshes, tier 4 → nothing (still fully simulated).
    /// Positions are interpolated between the last two simulation ticks. Switching representation never changes
    /// a soldier's simulated state; a short cross-fade hides the swap. Near deaths use pooled ragdolls (budgeted)
    /// that freeze into a static corpse once they settle.
    /// </summary>
    public sealed class SoldierPresentationManager : MonoBehaviour
    {
        public SoldierVisualProfile Profile;
        public float CrossFadeTime = 0.25f;
        public int MaxActiveRagdolls = 8;
        public float RagdollSettleTime = 3.5f;

        BattleBridge _bridge;
        GameObjectPool _tier0Pool, _tier1Pool, _ragdollPool;
        SoldierVisual[] _bound;           // per soldier: current proxy (or null)
        byte[] _boundTier;
        float[] _fade;
        int _playerSoldier = -1;
        readonly InstancedCrowdRenderer _crowd = new InstancedCrowdRenderer();
        readonly InstancedCrowdRenderer _crowdLow = new InstancedCrowdRenderer();
        GameObject[] _ragdolls;
        float[] _ragdollTime;
        int[] _ragdollSoldier;
        Transform _root;
        float _presentationSimTime;

        public int ActiveTier0 { get; private set; }
        public int ActiveTier1 { get; private set; }
        public int InstancedCount => _crowd.DrawnLastFrame + _crowdLow.DrawnLastFrame;

        public void Initialize(BattleBridge bridge)
        {
            _bridge = bridge;
            int n = bridge.Session.World.SoldierCount;
            _bound = new SoldierVisual[n];
            _boundTier = new byte[n];
            _fade = new float[n];
            _root = new GameObject("SoldierPools").transform;
            _root.SetParent(transform, false);
            if (Profile != null)
            {
                if (Profile.Tier0Prefab != null) _tier0Pool = new GameObjectPool(Profile.Tier0Prefab.gameObject, _root, Profile.Tier0Budget, Profile.Tier0Budget);
                if (Profile.Tier1Prefab != null) _tier1Pool = new GameObjectPool(Profile.Tier1Prefab.gameObject, _root, Profile.Tier1Budget / 2, Profile.Tier1Budget);
                if (Profile.RagdollPrefab != null) _ragdollPool = new GameObjectPool(Profile.RagdollPrefab, _root, MaxActiveRagdolls, MaxActiveRagdolls);
            }
            _ragdolls = new GameObject[MaxActiveRagdolls];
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
            _crowd.Begin(Profile.CrowdMesh, Profile.CrowdMaterial);
            _crowdLow.Begin(Profile.CrowdMeshLow != null ? Profile.CrowdMeshLow : Profile.CrowdMesh, Profile.CrowdMaterial);
            int t0 = 0, t1 = 0;
            for (int i = 0; i < _bound.Length; i++)
            {
                var a = view.Previous[i];
                var b = view.Current[i];
                byte tier = b.RenderTier;
                if (i == _playerSoldier) tier = 4;
                if (b.Health == HealthState.Dead && IsRagdolled(i)) tier = 4;
                // tier 1 animators update every other frame (animation LOD); tier 0 every frame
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
                        if (tier == 0) t0++; else t1++;
                        bool animateThisFrame = tier == 0 || ((frame + i) & 1) == 0;
                        current.Animator.enabled = animateThisFrame || b.Health == HealthState.Dead;
                        current.Apply(a, b, alpha, tier == 0 ? dt : dt * 2f, b.Firing != 0 && a.Firing == 0);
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
                    float animFrame = (Time.time * (0.6f + b.Velocity.x * b.Velocity.x * 0.0f) + (b.VisualSeed & 255) / 255f) % 1f;
                    Color tint = Profile.TeamTints[(int)b.Team % Profile.TeamTints.Length];
                    if (tier == 3) _crowdLow.Add(p, yaw, clip, animFrame, tint);
                    else _crowd.Add(p, yaw, clip, animFrame, tint);
                }
            }
            _crowd.End();
            _crowdLow.End();
            ActiveTier0 = t0; ActiveTier1 = t1;
            UpdateRagdolls(dt);
        }

        static float CrowdClip(in SoldierRenderState s)
        {
            if (s.Health == HealthState.Dead) return 6f;
            if (s.Health == HealthState.Incapacitated) return 5f;
            if (s.Stance == Stance.Prone) return 4f;
            float speed = Mathf.Sqrt(s.Velocity.x * s.Velocity.x + s.Velocity.z * s.Velocity.z);
            if (s.Stance == Stance.Crouched) return speed > 0.3f ? 3.5f : 3f;
            return speed > 4.5f ? 2.5f : speed > 2f ? 2f : speed > 0.3f ? 1f : 0f;
        }

        SoldierVisual Acquire(int soldier, byte tier, in SoldierRenderState s)
        {
            var pool = tier == 0 ? _tier0Pool : _tier1Pool;
            if (pool == null) return null;
            var go = pool.Get();
            if (go == null && tier == 0 && _tier1Pool != null) { pool = _tier1Pool; tier = 1; go = pool.Get(); }
            if (go == null) return null;
            var v = go.GetComponent<SoldierVisual>();
            v.Tier = tier;
            v.Bind(soldier, s, Profile.TeamTints[(int)s.Team % Profile.TeamTints.Length]);
            _bound[soldier] = v;
            _boundTier[soldier] = tier;
            _fade[soldier] = 0f;
            v.SetFade(0f);
            return v;
        }

        void Release(int soldier)
        {
            var v = _bound[soldier];
            if (v == null) return;
            var pool = _boundTier[soldier] == 0 ? _tier0Pool : _tier1Pool;
            v.Unbind();
            pool?.Release(v.gameObject);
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

        bool TrySpawnRagdoll(in SimEvent e)
        {
            if (_ragdollPool == null) return false;
            int slot = -1; float oldest = float.MaxValue;
            for (int r = 0; r < _ragdolls.Length; r++)
            {
                if (_ragdolls[r] == null) { slot = r; break; }
                if (_ragdollTime[r] < oldest) { oldest = _ragdollTime[r]; slot = r; }
            }
            if (slot < 0) return false;
            if (_ragdolls[slot] != null) { _ragdollPool.Release(_ragdolls[slot]); _ragdolls[slot] = null; }
            var go = _ragdollPool.Get();
            if (go == null) return false;
            var src = _bound[e.A].transform;
            go.transform.SetPositionAndRotation(src.position, src.rotation);
            CopyPose(src, go.transform);
            go.SetActive(true);
            var impulse = new Vector3(e.Direction.x, 0.15f, e.Direction.z) * 45f;
            foreach (var rb in go.GetComponentsInChildren<Rigidbody>())
            {
                rb.isKinematic = false;
                rb.AddForce(impulse * (rb.mass / 10f), ForceMode.Impulse);
            }
            _ragdolls[slot] = go;
            _ragdollTime[slot] = Time.time;
            _ragdollSoldier[slot] = e.A;
            return true;
        }

        static void CopyPose(Transform from, Transform to)
        {
            if (from.childCount != to.childCount) return;
            for (int c = 0; c < from.childCount; c++)
            {
                var f = from.GetChild(c); var t = to.GetChild(c);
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
