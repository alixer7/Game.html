using Attrition.Simulation;
using UnityEngine;

namespace Attrition.Presentation
{
    [System.Serializable]
    public sealed class SurfaceEffect
    {
        public SurfaceMaterial Material;
        public ParticleSystem Particles;
        public Material DecalMaterial;
        public float DecalSize = 0.12f;
    }

    /// <summary>
    /// Visual consequences of simulated bullets: surface impacts, blood spray oriented by the bullet direction and
    /// the hit zone, blood decals that stick to the ground/walls behind or below the victim, pooled tracers and
    /// distant muzzle flashes. Everything is pooled and budgeted; cost scales with distance and visibility
    /// (full effects < 60 m, simplified < 180 m or through a scope, nothing beyond).
    /// </summary>
    public sealed class ImpactEffectsManager : MonoBehaviour
    {
        public Camera ViewCamera;
        public SurfaceEffect[] Surfaces;
        public ParticleSystem BloodSprayPrefab, BloodMistPrefab, DustPuffPrefab, MuzzleFlashFarPrefab;
        public Material BloodDecalMaterial, BloodPoolMaterial;
        public LineRenderer TracerPrefab;
        public int ParticlePoolSize = 24, DecalBudget = 160, TracerPoolSize = 32;
        public float NearDistance = 60f, FarDistance = 180f;
        public int TracerEvery = 4;
        public LayerMask DecalSurfaces = ~0;

        BattleBridge _bridge;
        RingPool<ParticleSystem> _blood, _mist, _dust, _flashes;
        RingPool<ParticleSystem>[] _surface;
        RingPool<Transform> _decals;
        RingPool<LineRenderer> _tracers;
        float[] _tracerEnd;
        int _shotCounter;
        Transform _root;
        Mesh _quad;
        float _zoom = 1f;

        public int ActiveTracers { get; private set; }

        public void Initialize(BattleBridge bridge)
        {
            _bridge = bridge;
            _root = new GameObject("EffectPools").transform;
            _root.SetParent(transform, false);
            if (BloodSprayPrefab != null) _blood = new RingPool<ParticleSystem>(BloodSprayPrefab, _root, ParticlePoolSize);
            if (BloodMistPrefab != null) _mist = new RingPool<ParticleSystem>(BloodMistPrefab, _root, ParticlePoolSize / 2);
            if (DustPuffPrefab != null) _dust = new RingPool<ParticleSystem>(DustPuffPrefab, _root, ParticlePoolSize / 2);
            if (MuzzleFlashFarPrefab != null) _flashes = new RingPool<ParticleSystem>(MuzzleFlashFarPrefab, _root, ParticlePoolSize);
            _surface = new RingPool<ParticleSystem>[16];
            if (Surfaces != null)
                foreach (var s in Surfaces)
                    if (s != null && s.Particles != null) _surface[(int)s.Material] = new RingPool<ParticleSystem>(s.Particles, _root, ParticlePoolSize / 2);
            _quad = BuildQuad();
            var decalProto = new GameObject("Decal");
            decalProto.AddComponent<MeshFilter>().sharedMesh = _quad;
            var mr = decalProto.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = true;
            _decals = new RingPool<Transform>(decalProto.transform, _root, DecalBudget);
            Destroy(decalProto);
            if (TracerPrefab != null)
            {
                _tracers = new RingPool<LineRenderer>(TracerPrefab, _root, TracerPoolSize);
                _tracerEnd = new float[TracerPoolSize];
            }
            bridge.OnEvent += OnEvent;
        }

        void OnDestroy() { if (_bridge != null) _bridge.OnEvent -= OnEvent; }

        public void SetZoom(float zoom) => _zoom = Mathf.Max(1f, zoom);

        static Mesh BuildQuad()
        {
            var m = new Mesh { name = "DecalQuad" };
            m.vertices = new[] { new Vector3(-0.5f, -0.5f, 0), new Vector3(0.5f, -0.5f, 0), new Vector3(-0.5f, 0.5f, 0), new Vector3(0.5f, 0.5f, 0) };
            m.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
            m.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            m.RecalculateNormals();
            return m;
        }

        /// <summary>0 = full effect, 1 = simplified, 2 = skip. Scoped views extend the range.</summary>
        int DetailFor(Vector3 p)
        {
            if (ViewCamera == null) return 2;
            Vector3 d = p - ViewCamera.transform.position;
            float dist = d.magnitude / _zoom;
            if (dist > FarDistance) return 2;
            Vector3 vp = ViewCamera.WorldToViewportPoint(p);
            bool onScreen = vp.z > 0f && vp.x > -0.1f && vp.x < 1.1f && vp.y > -0.1f && vp.y < 1.1f;
            if (!onScreen && dist > 8f) return 2;
            return dist < NearDistance ? 0 : 1;
        }

        void OnEvent(SimEvent e)
        {
            Vector3 pos = new Vector3(e.Position.x, e.Position.y, e.Position.z);
            Vector3 dir = new Vector3(e.Direction.x, e.Direction.y, e.Direction.z);
            switch (e.Type)
            {
                case SimEventType.BulletImpact:
                {
                    int detail = DetailFor(pos);
                    if (detail == 2) break;
                    var mat = (SurfaceMaterial)e.Param;
                    var pool = (int)mat < _surface.Length ? _surface[(int)mat] : null;
                    if (detail == 1) pool = _dust;
                    Play(pool, pos, dir);
                    if (detail == 0) PlaceDecal(pos, dir, SurfaceDecal(mat), SurfaceSize(mat));
                    break;
                }
                case SimEventType.SoldierHit:
                {
                    int detail = DetailFor(pos);
                    if (detail == 2) break;
                    // exit spray follows the bullet; heavier for vital zones and high energy
                    Vector3 bulletDir = dir.normalized;
                    var zone = (BodyZone)e.Param;
                    bool armour = e.Param2 == 1;
                    if (armour) { Play(_dust, pos, -bulletDir); break; }
                    if (detail == 0)
                    {
                        Play(_blood, pos, bulletDir);
                        float size = zone == BodyZone.Head || zone == BodyZone.Neck ? 0.55f : 0.4f;
                        if (Physics.Raycast(pos, bulletDir, out RaycastHit hit, 2.5f, DecalSurfaces, QueryTriggerInteraction.Ignore))
                            PlaceDecal(hit.point, -hit.normal, BloodDecalMaterial, size * Mathf.Lerp(0.8f, 1.3f, Mathf.Clamp01(e.Value)));
                        else if (Physics.Raycast(pos, Vector3.down, out hit, 2.2f, DecalSurfaces, QueryTriggerInteraction.Ignore))
                            PlaceDecal(hit.point + bulletDir * 0.4f, Vector3.down, BloodDecalMaterial, size);
                    }
                    else Play(_mist, pos, bulletDir);
                    break;
                }
                case SimEventType.SoldierDied:
                {
                    if (DetailFor(pos) == 0 && Physics.Raycast(pos + Vector3.up * 0.5f, Vector3.down, out RaycastHit hit, 2f, DecalSurfaces, QueryTriggerInteraction.Ignore))
                        PlaceDecal(hit.point, Vector3.down, BloodPoolMaterial, 1.1f);
                    break;
                }
                case SimEventType.ShotFired:
                {
                    if (e.A == _bridge.View.PlayerSoldier) { _shotCounter++; if (_shotCounter % TracerEvery == 0) Tracer(pos, dir); break; }
                    int detail = DetailFor(pos);
                    if (detail == 2) break;
                    if (detail == 1) Play(_flashes, pos, dir);
                    _shotCounter++;
                    if (_shotCounter % TracerEvery == 0) Tracer(pos, dir);
                    break;
                }
            }
        }

        Material SurfaceDecal(SurfaceMaterial m)
        {
            if (Surfaces == null) return null;
            foreach (var s in Surfaces) if (s != null && s.Material == m) return s.DecalMaterial;
            return null;
        }

        float SurfaceSize(SurfaceMaterial m)
        {
            if (Surfaces == null) return 0.12f;
            foreach (var s in Surfaces) if (s != null && s.Material == m) return s.DecalSize;
            return 0.12f;
        }

        static void Play(RingPool<ParticleSystem> pool, Vector3 pos, Vector3 dir)
        {
            if (pool == null) return;
            var ps = pool.Next();
            ps.transform.SetPositionAndRotation(pos, dir.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(dir) : Quaternion.identity);
            ps.gameObject.SetActive(true);
            ps.Play(true);
        }

        void PlaceDecal(Vector3 point, Vector3 intoSurface, Material mat, float size)
        {
            if (mat == null || _decals == null) return;
            var t = _decals.Next();
            t.gameObject.SetActive(true);
            t.position = point - intoSurface.normalized * 0.01f * -1f;
            t.rotation = Quaternion.LookRotation(intoSurface.normalized) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            t.localScale = Vector3.one * size * Random.Range(0.85f, 1.2f);
            var r = t.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
        }

        void Tracer(Vector3 origin, Vector3 dir)
        {
            if (_tracers == null) return;
            var lr = _tracers.Next();
            lr.gameObject.SetActive(true);
            lr.positionCount = 2;
            lr.SetPosition(0, origin + dir * 2f);
            lr.SetPosition(1, origin + dir * 40f);
            for (int i = 0; i < _tracers.Capacity; i++) if (_tracers[i] == lr) _tracerEnd[i] = Time.time + 0.06f;
        }

        void Update()
        {
            if (_tracers == null) return;
            int active = 0;
            for (int i = 0; i < _tracers.Capacity; i++)
            {
                var lr = _tracers[i];
                if (!lr.gameObject.activeSelf) continue;
                if (Time.time > _tracerEnd[i]) lr.gameObject.SetActive(false); else active++;
            }
            ActiveTracers = active;
        }
    }
}
