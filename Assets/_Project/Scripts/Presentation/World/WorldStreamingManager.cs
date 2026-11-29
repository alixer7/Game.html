using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Attrition.Presentation
{
    /// <summary>
    /// Streams the visual part of the battlefield as additive sector scenes ("Sector_x_z", 125 m squares) around the
    /// camera, with prediction along the player's velocity and an extra ring when looking through an optic.
    /// Only rendering content is streamed: the simulation map, soldiers and their history never unload.
    /// Loading is asynchronous with a per-frame budget (one operation in flight) to avoid hitches.
    /// </summary>
    public sealed class WorldStreamingManager : MonoBehaviour
    {
        public Transform Viewer;
        public float SectorSize = 125f;
        public int SectorsX = 8, SectorsZ = 8;
        public float LoadRadius = 320f, UnloadRadius = 420f, PredictSeconds = 3f;
        public string ScenePrefix = "Sector_";
        public bool Enabled = false;   // off for the single-scene greybox build

        readonly HashSet<int> _loaded = new HashSet<int>();
        readonly HashSet<int> _requested = new HashSet<int>();
        AsyncOperation _inFlight;
        Vector3 _lastPos;
        float _zoom = 1f;

        public void SetZoom(float zoom) => _zoom = Mathf.Max(1f, zoom);

        /// <summary>Called before a long-distance control transfer: loads everything around the new soldier first.</summary>
        public void Prewarm(Vector3 position)
        {
            if (!Enabled) return;
            for (int z = 0; z < SectorsZ; z++)
                for (int x = 0; x < SectorsX; x++)
                    if (DistanceToSector(position, x, z) < LoadRadius) Request(x, z);
        }

        void Update()
        {
            if (!Enabled || Viewer == null) return;
            Vector3 pos = Viewer.position;
            Vector3 vel = (pos - _lastPos) / Mathf.Max(Time.deltaTime, 1e-3f);
            _lastPos = pos;
            Vector3 predicted = pos + Vector3.ClampMagnitude(vel, 8f) * PredictSeconds;
            float radius = LoadRadius * Mathf.Lerp(1f, 1.6f, Mathf.Clamp01((_zoom - 1f) / 4f));
            for (int z = 0; z < SectorsZ; z++)
                for (int x = 0; x < SectorsX; x++)
                {
                    float d = Mathf.Min(DistanceToSector(pos, x, z), DistanceToSector(predicted, x, z));
                    int key = z * SectorsX + x;
                    if (d < radius) Request(x, z);
                    else if (d > UnloadRadius * Mathf.Lerp(1f, 1.6f, Mathf.Clamp01((_zoom - 1f) / 4f)) && _loaded.Contains(key) && _inFlight == null)
                    {
                        _loaded.Remove(key);
                        _inFlight = SceneManager.UnloadSceneAsync(ScenePrefix + x + "_" + z);
                    }
                }
            if (_inFlight != null && _inFlight.isDone) _inFlight = null;
            if (_inFlight == null) StartNextLoad(pos);
        }

        float DistanceToSector(Vector3 p, int x, int z)
        {
            float cx = Mathf.Clamp(p.x, x * SectorSize, (x + 1) * SectorSize);
            float cz = Mathf.Clamp(p.z, z * SectorSize, (z + 1) * SectorSize);
            return Vector2.Distance(new Vector2(p.x, p.z), new Vector2(cx, cz));
        }

        void Request(int x, int z)
        {
            int key = z * SectorsX + x;
            if (_loaded.Contains(key)) return;
            _requested.Add(key);
        }

        void StartNextLoad(Vector3 pos)
        {
            int best = -1; float bestD = float.MaxValue;
            foreach (int key in _requested)
            {
                float d = DistanceToSector(pos, key % SectorsX, key / SectorsX);
                if (d < bestD) { bestD = d; best = key; }
            }
            if (best < 0) return;
            _requested.Remove(best);
            _loaded.Add(best);
            _inFlight = SceneManager.LoadSceneAsync(ScenePrefix + (best % SectorsX) + "_" + (best / SectorsX), LoadSceneMode.Additive);
            if (_inFlight != null) _inFlight.priority = Mathf.RoundToInt(1000f - bestD);
        }
    }
}
