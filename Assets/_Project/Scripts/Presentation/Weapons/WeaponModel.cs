using UnityEngine;

namespace Attrition.Presentation
{
    /// <summary>
    /// Runtime handle of a weapon model (first-person viewmodel or third-person / dropped). The prefab root defines
    /// the weapon frame: +Z barrel, +Y up, +X right. Attach points are the empties authored in the art pipeline
    /// (Muzzle, Grip_R, Grip_L, Sight, MagWell, Eject) and the separately animated parts (_Mag, _Bolt).
    /// Moving parts are animated in the root frame so the FBX node orientations do not matter.
    /// </summary>
    public sealed class WeaponModel : MonoBehaviour
    {
        public int WeaponId;
        public Transform Muzzle, GripR, GripL, Sight, MagWell, Eject, Mag, Bolt;
        public ParticleSystem MuzzleFlash, MuzzleSmoke, ShellEject;
        public Light FlashLight;
        [Tooltip("Bolt / charging handle / pump travel (m, toward the stock)")] public float BoltTravel = 0.07f;
        public Renderer[] Renderers;

        Vector3 _magPos, _boltPos; Quaternion _magRot, _boltRot;
        float _flashUntil;
        bool _captured;

        /// <summary>Rear-most point of the model in the weapon frame (butt plate) - shouldered against the soldier.</summary>
        public Vector3 ButtLocal { get; private set; }
        public float Length { get; private set; }

        void Awake() => Capture();

        public void Capture()
        {
            if (_captured) return;
            _captured = true;
            Muzzle = Muzzle ? Muzzle : FindDeep("Muzzle");
            GripR = GripR ? GripR : FindDeep("Grip_R");
            GripL = GripL ? GripL : FindDeep("Grip_L");
            Sight = Sight ? Sight : FindDeep("Sight");
            MagWell = MagWell ? MagWell : FindDeep("MagWell");
            Eject = Eject ? Eject : FindDeep("Eject");
            Mag = Mag ? Mag : FindSuffix("_Mag");
            Bolt = Bolt ? Bolt : FindSuffix("_Bolt");
            if (Renderers == null || Renderers.Length == 0) Renderers = GetComponentsInChildren<Renderer>(true);
            if (Mag != null) { _magPos = transform.InverseTransformPoint(Mag.position); _magRot = Quaternion.Inverse(transform.rotation) * Mag.rotation; }
            if (Bolt != null) { _boltPos = transform.InverseTransformPoint(Bolt.position); _boltRot = Quaternion.Inverse(transform.rotation) * Bolt.rotation; }
            float zmin = 0f, zmax = 0.5f;
            bool any = false;
            foreach (var r in Renderers)
            {
                if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;
                var mf = r.GetComponent<MeshFilter>();
                var mesh = mf != null ? mf.sharedMesh : (r as SkinnedMeshRenderer)?.sharedMesh;
                if (mesh == null) continue;
                var b = mesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    Vector3 p = transform.InverseTransformPoint(r.transform.TransformPoint(corner));
                    if (!any) { zmin = zmax = p.z; any = true; }
                    zmin = Mathf.Min(zmin, p.z); zmax = Mathf.Max(zmax, p.z);
                }
            }
            float sightY = Sight != null ? transform.InverseTransformPoint(Sight.position).y : 0.05f;
            ButtLocal = new Vector3(0f, sightY - 0.06f, zmin);
            Length = zmax - zmin;
        }

        Transform FindDeep(string n) => ArmRig.Find(transform, n);

        Transform FindSuffix(string suffix)
        {
            foreach (var t in GetComponentsInChildren<Transform>(true))
                if (t.name.EndsWith(suffix)) return t;
            return null;
        }

        /// <summary>Magazine pose relative to its seated position, in the weapon frame (reload animation).</summary>
        public void SetMag(Vector3 offset, Quaternion rotation, bool visible)
        {
            if (Mag == null) return;
            Mag.position = transform.TransformPoint(_magPos + offset);
            Mag.rotation = transform.rotation * rotation * _magRot;
            if (Mag.gameObject.activeSelf != visible) Mag.gameObject.SetActive(visible);
        }

        /// <summary>Places the magazine at a world pose (held in the hand away from the gun).</summary>
        public void SetMagWorld(Vector3 position, Quaternion rotation)
        {
            if (Mag == null) return;
            Mag.SetPositionAndRotation(position, rotation * _magRot);
            if (!Mag.gameObject.activeSelf) Mag.gameObject.SetActive(true);
        }

        /// <summary>0 = forward / closed, 1 = fully back. Moves along the bore axis toward the stock.</summary>
        public void SetBolt(float t, float lift = 0f)
        {
            if (Bolt == null) return;
            Bolt.position = transform.TransformPoint(_boltPos + new Vector3(0f, lift * 0.01f, -BoltTravel * Mathf.Clamp01(t)));
            Bolt.rotation = transform.rotation * Quaternion.AngleAxis(lift * 70f, Vector3.forward) * _boltRot;
        }

        public Vector3 SeatedMagWorld => transform.TransformPoint(_magPos);
        public Vector3 BoltWorld => Bolt != null ? Bolt.position : (Eject != null ? Eject.position : transform.position);

        public void PlayShot(bool smoke)
        {
            if (MuzzleFlash != null) MuzzleFlash.Play(true);
            if (ShellEject != null) ShellEject.Play(true);
            if (smoke && MuzzleSmoke != null) MuzzleSmoke.Play(true);
            if (FlashLight != null) { FlashLight.enabled = true; _flashUntil = Time.time + 0.045f; }
        }

        void LateUpdate()
        {
            if (FlashLight != null && FlashLight.enabled && Time.time > _flashUntil) FlashLight.enabled = false;
        }

        public void SetLayer(int layer)
        {
            foreach (var t in GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        }

        public void SetShadows(UnityEngine.Rendering.ShadowCastingMode mode)
        {
            foreach (var r in Renderers) if (r != null) r.shadowCastingMode = mode;
        }
    }
}
