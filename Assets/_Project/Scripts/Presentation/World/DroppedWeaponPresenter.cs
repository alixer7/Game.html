using Attrition.Simulation;
using UnityEngine;

namespace Attrition.Presentation
{
    /// <summary>
    /// Shows dropped weapons near the camera using pooled world models (one pool per weapon type). The simulation
    /// owns the drop slots (state, 60 s lifetime, pickups); a slot's Generation tells when it was reused so the
    /// model is swapped. Far drops cost nothing (no physics: they rest at their simulated position).
    /// </summary>
    public sealed class DroppedWeaponPresenter : MonoBehaviour
    {
        public WeaponDefinition[] Definitions = new WeaponDefinition[WeaponCatalog.Count];
        public float ShowDistance = 70f;
        public int PoolPerWeapon = 12;
        public Transform Viewer;

        BattleBridge _bridge;
        GameObjectPool[] _pools;
        GameObject[] _shown;
        int[] _shownGeneration;
        byte[] _shownWeapon;

        public void Initialize(BattleBridge bridge)
        {
            _bridge = bridge;
            int n = bridge.Session.World.Drops.Length;
            _shown = new GameObject[n];
            _shownGeneration = new int[n];
            _shownWeapon = new byte[n];
            _pools = new GameObjectPool[WeaponCatalog.Count];
            var root = new GameObject("DroppedWeapons").transform;
            root.SetParent(transform, false);
            for (int w = 0; w < WeaponCatalog.Count; w++)
                if (w < Definitions.Length && Definitions[w] != null && Definitions[w].WorldPrefab != null)
                    _pools[w] = new GameObjectPool(Definitions[w].WorldPrefab, root, PoolPerWeapon / 2, PoolPerWeapon);
        }

        void LateUpdate()
        {
            if (_bridge == null || Viewer == null) return;
            var drops = _bridge.View.Drops;
            Vector3 cam = Viewer.position;
            for (int i = 0; i < drops.Length; i++)
            {
                var d = drops[i];
                Vector3 p = new Vector3(d.Position.x, d.Position.y, d.Position.z);
                bool want = d.Active != 0 && (p - cam).sqrMagnitude < ShowDistance * ShowDistance;
                if (_shown[i] != null && (!want || _shownGeneration[i] != d.Generation || _shownWeapon[i] != d.WeaponId)) Hide(i);
                if (!want || _shown[i] != null) continue;
                var pool = _pools[d.WeaponId];
                var go = pool?.Get();
                if (go == null) continue;
                uint h = MathX.Hash((uint)i, (uint)d.Generation);
                go.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, (h & 1023) * 0.35f, 90f));
                go.SetActive(true);
                _shown[i] = go; _shownGeneration[i] = d.Generation; _shownWeapon[i] = d.WeaponId;
            }
        }

        void Hide(int i)
        {
            _pools[_shownWeapon[i]]?.Release(_shown[i]);
            _shown[i] = null;
        }
    }
}
