using Attrition.Simulation;
using UnityEngine;

namespace Attrition.Presentation
{
    /// <summary>Per-frame state the viewmodel needs (all of it comes from the simulation snapshot or the player body).</summary>
    public struct ViewmodelInput
    {
        public int WeaponId;
        public float Ads;                 // 0..1 from the simulation (already follows the weapon's ADS time)
        public ActionState Action;
        public float ActionProgress;      // 0..1
        public int Mag;
        public Vector3 Velocity;          // world, m/s
        public bool Grounded;
        public MoveMode Mode;
        public Stance Stance;
        public TraversalType Traversal;
        public Vector2 LookDelta;         // degrees this frame
        public float Breath;              // 0..1 breathlessness
        public float Mobility;            // 0..1 (injury)
        public HealthState Health;
        public TeamId Team;
        public bool Alive;
    }

    /// <summary>
    /// First-person arms + weapon. The weapon is placed procedurally in eye space every frame (hip / ADS blend,
    /// look sway, movement inertia, footstep-synchronised bob, breathing, recoil springs, sprint and lowered poses,
    /// wall retraction), then both arms are solved with two-bone IK onto the weapon's grip points and the fingers
    /// are curled around the grips. Reloads, bolt / pump cycles, weapon switches, pick-ups and treatment are
    /// procedural timelines driven by the simulation's action progress, so their timing always matches the rules.
    /// Rendered by an overlay camera on its own layer (no clipping into walls, independent field of view).
    /// </summary>
    [DefaultExecutionOrder(200)]
    public sealed class FirstPersonViewmodel : MonoBehaviour
    {
        [Header("Rig")]
        public Transform Eye;                       // camera pivot; this component's transform is its child
        public Camera WorldCamera;
        public Camera ViewCamera;                   // overlay camera (viewmodel layer only)
        public Transform ArmsRoot;                  // first-person arms (Biped skeleton)
        public Renderer[] ArmsRenderers;
        public Material[] ArmsTeamMaterials;        // index = TeamId
        public WeaponDefinition[] Definitions = new WeaponDefinition[WeaponCatalog.Count];
        public WeaponModel[] WeaponPrefabs = new WeaponModel[WeaponCatalog.Count];
        public Transform MedicalProp;               // bandage roll held during treatment (optional)
        public int ViewmodelLayer = 9;
        public LayerMask RetractMask = ~0;

        [Header("Feel (multiplied by the player's settings)")]
        public float SwayAmount = 0.55f;
        public float BobAmount = 1f;
        public float ViewFieldOfView = 52f;

        readonly WeaponModel[] _models = new WeaponModel[WeaponCatalog.Count];
        WeaponModel _cur;
        WeaponDefinition _def;
        int _curId = -1, _shownId = -1;
        ArmRig _r, _l;
        ViewmodelInput _in;
        bool _hasInput;

        Spring3 _swayRot, _swayPos, _inertia, _kickPos, _kickRot, _dip, _retract;
        Vector3 _lastLocalVel;
        float _bobPhase, _breathT, _sprintW, _lowerW, _switchT = 1f, _cycleT = 1f, _cycleLen = 1f, _lastShot = -10f;
        bool _lastGrounded = true;
        Stance _lastStance;
        bool _emptyReload;
        ActionState _lastAction;
        TeamId _team = (TeamId)255;

        public bool ScopeView { get; private set; }
        public WeaponModel Current => _cur;
        public Vector3 MuzzlePosition => _cur != null && _cur.Muzzle != null ? _cur.Muzzle.position : (Eye != null ? Eye.position + Eye.forward : transform.position);

        void Awake()
        {
            if (ArmsRoot != null)
            {
                _r = ArmRig.FromBiped(ArmsRoot, true);
                _l = ArmRig.FromBiped(ArmsRoot, false);
                if (!_r.Valid || !_l.Valid) Debug.LogWarning("FirstPersonViewmodel: arm bones not found on " + ArmsRoot.name);
                _r.CaptureRest(); _l.CaptureRest();
                // the arms move far from their bind pose: keep the skinned bounds correct (one small mesh)
                foreach (var smr in ArmsRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true)) smr.updateWhenOffscreen = true;
            }
            SetLayerRecursive(transform, ViewmodelLayer);
            ConfigureCameras();
        }

        void ConfigureCameras()
        {
            if (WorldCamera != null) WorldCamera.cullingMask &= ~(1 << ViewmodelLayer);
            if (ViewCamera == null) return;
            ViewCamera.cullingMask = 1 << ViewmodelLayer;
            ViewCamera.nearClipPlane = 0.01f;
            ViewCamera.farClipPlane = 4f;
            ViewCamera.fieldOfView = ViewFieldOfView;
#if ATTRITION_URP
            var vd = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(ViewCamera);
            vd.renderType = UnityEngine.Rendering.Universal.CameraRenderType.Overlay;
            vd.renderShadows = false;
            if (WorldCamera != null)
            {
                var wd = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(WorldCamera);
                if (!wd.cameraStack.Contains(ViewCamera)) wd.cameraStack.Add(ViewCamera);
            }
#else
            ViewCamera.clearFlags = CameraClearFlags.Depth;
            ViewCamera.depth = WorldCamera != null ? WorldCamera.depth + 1 : 1;
#endif
        }

        static void SetLayerRecursive(Transform t, int layer)
        {
            t.gameObject.layer = layer;
            for (int i = 0; i < t.childCount; i++) SetLayerRecursive(t.GetChild(i), layer);
        }

        public void SetInput(in ViewmodelInput input) { _in = input; _hasInput = true; }

        /// <summary>Local shot feedback: recoil springs, muzzle flash, smoke, shell, bolt/pump cycle.</summary>
        public void OnShot(in WeaponStats w, float heat)
        {
            if (_def == null) return;
            var s = GameSettings.Current;
            float mass = Mathf.Max(1.5f, _def.Mass);
            float ads = _in.Ads;
            float kick = (0.6f + w.RecoilVertical * 0.35f) * Mathf.Lerp(1f, 0.55f, ads) * (3.5f / mass + 0.5f) * 0.5f;
            _kickPos.Impulse(new Vector3(Random.Range(-0.15f, 0.15f) * _def.ViewKickBack, 0.12f * _def.ViewKickBack, -_def.ViewKickBack) * 22f * kick);
            _kickRot.Impulse(new Vector3(-_def.ViewKickPitch, Random.Range(-1f, 1f) * _def.ViewKickPitch * 0.35f, Random.Range(-1f, 1f) * _def.ViewKickRoll) * 14f * kick);
            _lastShot = Time.time;
            if (_cur != null) _cur.PlayShot(heat > 0.35f);
            if (_def.Cycle != CycleStyle.None) { _cycleT = 0f; _cycleLen = Mathf.Max(0.35f, w.CycleTime * 0.85f); }
        }

        WeaponModel Model(int id)
        {
            if (id < 0 || id >= _models.Length) return null;
            if (_models[id] == null && WeaponPrefabs[id] != null)
            {
                _models[id] = Instantiate(WeaponPrefabs[id], transform);
                _models[id].name = WeaponPrefabs[id].name;
                _models[id].Capture();
                _models[id].SetLayer(ViewmodelLayer);
                // the muzzle-flash light must light the WORLD: lights on a layer the world camera culls are skipped
                if (_models[id].FlashLight != null) _models[id].FlashLight.gameObject.layer = 0;
                _models[id].SetShadows(UnityEngine.Rendering.ShadowCastingMode.Off);
                _models[id].gameObject.SetActive(false);
            }
            return _models[id];
        }

        void Show(int id)
        {
            if (_shownId == id) return;
            if (_shownId >= 0 && _models[_shownId] != null) _models[_shownId].gameObject.SetActive(false);
            _shownId = id;
            _cur = Model(id);
            _def = id >= 0 && id < Definitions.Length ? Definitions[id] : null;
            if (_cur != null) { _cur.gameObject.SetActive(true); _cur.SetMag(Vector3.zero, Quaternion.identity, true); _cur.SetBolt(0f); }
        }

        void LateUpdate()
        {
            if (!_hasInput || Eye == null) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            var s = GameSettings.Current;
            if (ViewCamera != null) ViewCamera.fieldOfView = Mathf.Lerp(s.ViewmodelFov, s.ViewmodelFov * 0.82f, _in.Ads);

            // team arm sleeves
            if (_in.Team != _team && ArmsTeamMaterials != null && (int)_in.Team < ArmsTeamMaterials.Length)
            {
                _team = _in.Team;
                if (ArmsRenderers != null) foreach (var r in ArmsRenderers) if (r != null) r.sharedMaterial = ArmsTeamMaterials[(int)_team];
            }

            // ---- weapon switch: lower the old weapon, swap at the bottom, raise the new one
            if (_in.WeaponId != _curId)
            {
                if (_curId < 0) { _curId = _in.WeaponId; Show(_curId); _switchT = 1f; }
                else { _curId = _in.WeaponId; _switchT = 0f; }
            }
            if (_switchT < 1f)
            {
                _switchT = Mathf.Min(1f, _switchT + dt / 0.75f);
                if (_switchT >= 0.45f) Show(_curId);
            }
            if (_cur == null || _def == null) { ShowArms(false); return; }

            bool alive = _in.Alive && _in.Health != HealthState.Incapacitated && _in.Health != HealthState.Dead;
            bool traversal = _in.Traversal != TraversalType.None && _in.Traversal != TraversalType.Walk && _in.Traversal != TraversalType.Stairs;
            bool treating = _in.Action == ActionState.Bandaging || _in.Action == ActionState.Tourniquet || _in.Action == ActionState.Morphine || _in.Action == ActionState.TreatingOther;
            ScopeView = _def.ScopeOverlay && _in.Ads > 0.92f && alive;
            bool visible = alive && !ScopeView;
            ShowArms(visible);
            if (_cur.gameObject.activeSelf != visible) _cur.gameObject.SetActive(visible);
            if (!visible) return;

            // ---- state transitions
            if (_in.Action == ActionState.Reloading && _lastAction != ActionState.Reloading) _emptyReload = _in.Mag <= 0;
            _lastAction = _in.Action;
            if (_in.Stance != _lastStance) { _dip.Impulse(new Vector3(0f, _in.Stance > _lastStance ? -0.55f : 0.35f, 0f)); _lastStance = _in.Stance; }
            if (_in.Grounded && !_lastGrounded) _dip.Impulse(new Vector3(0f, -0.9f, 0f));
            _lastGrounded = _in.Grounded;

            float mass = Mathf.Max(1.5f, _def.Mass);
            float massK = Mathf.Sqrt(3.5f / mass);
            float ads = _in.Ads;
            float sprintTarget = _in.Mode == MoveMode.Sprint ? 1f : 0f;
            _sprintW = Mathf.MoveTowards(_sprintW, sprintTarget, dt * 4.5f);
            float lowerTarget = traversal ? 1f : treating ? 1f : _in.Action == ActionState.UsingCrate ? 0.55f : 0f;
            _lowerW = Mathf.MoveTowards(_lowerW, lowerTarget, dt * 3.2f);
            float switchLower = _switchT < 1f ? Mathf.Sin(_switchT * Mathf.PI) : 0f;
            if (_in.Action == ActionState.SwitchingWeapon || _in.Action == ActionState.PickingUp) switchLower = Mathf.Max(switchLower, Mathf.Sin(Mathf.Clamp01(_in.ActionProgress) * Mathf.PI));
            float lower = Mathf.Max(_lowerW, switchLower);

            // ---- look sway (rotational lag) and inertia (acceleration)
            float swayK = SwayAmount * s.WeaponSway * massK * Mathf.Lerp(1f, 0.35f, ads);
            Vector3 swayTarget = new Vector3(Mathf.Clamp(_in.LookDelta.y * 0.9f, -7f, 7f), Mathf.Clamp(-_in.LookDelta.x * 0.9f, -7f, 7f), Mathf.Clamp(_in.LookDelta.x * 0.6f, -5f, 5f)) * swayK;
            _swayRot.Step(swayTarget, 2.2f * massK + 1.2f, 0.62f, dt);
            _swayPos.Step(new Vector3(-_in.LookDelta.x, -_in.LookDelta.y, 0f) * 0.0011f * swayK, 3f, 0.7f, dt);
            Vector3 localVel = Eye.InverseTransformDirection(_in.Velocity);
            Vector3 accel = (localVel - _lastLocalVel) / Mathf.Max(dt, 1e-3f);
            _lastLocalVel = localVel;
            _inertia.Velocity += -Vector3.ClampMagnitude(accel, 25f) * 0.0006f * (mass / 3.5f) * Mathf.Lerp(1f, 0.4f, ads);
            _inertia.Step(Vector3.zero, 2.4f, 0.55f, dt);

            // ---- footstep-synchronised bob + breathing
            float speed = new Vector2(_in.Velocity.x, _in.Velocity.z).magnitude;
            float stride = _in.Stance == Stance.Prone ? 0.55f : _in.Stance == Stance.Crouched ? 1.05f : _in.Mode == MoveMode.Sprint ? 2.1f : 1.5f;
            if (_in.Grounded) _bobPhase += speed * dt / stride * Mathf.PI;
            float bobAmp = Mathf.Clamp01(speed / 4.5f) * BobAmount * s.WeaponBob * Mathf.Lerp(1f, 0.18f, ads) * (1f + (1f - _in.Mobility) * 0.8f);
            float sb = Mathf.Sin(_bobPhase), cb = Mathf.Cos(_bobPhase);
            Vector3 bobPos = new Vector3(cb * 0.011f, -Mathf.Abs(sb) * 0.016f, 0f) * bobAmp * (1f + _sprintW * 1.2f);
            Vector3 bobRot = new Vector3(Mathf.Abs(sb) * 1.4f, cb * 0.9f, cb * 1.8f) * bobAmp;
            _breathT += dt * (0.22f + _in.Breath * 0.75f);
            float breathAmp = (0.0022f + _in.Breath * 0.006f) * Mathf.Lerp(1f, 0.45f, ads);
            Vector3 breathPos = new Vector3(Mathf.Sin(_breathT * Mathf.PI) * breathAmp * 0.4f, Mathf.Sin(_breathT * 2f * Mathf.PI) * breathAmp, 0f);
            Vector3 breathRot = new Vector3(Mathf.Sin(_breathT * 2f * Mathf.PI + 0.6f) * 0.35f, 0f, 0f) * (1f + _in.Breath * 2f) * Mathf.Lerp(1f, 0.5f, ads);
            // injury tremor
            float tremor = (1f - _in.Mobility) * 0.6f + (_in.Health >= HealthState.SevereInjury ? 0.5f : 0f);
            Vector3 tremorRot = tremor > 0.01f ? new Vector3(Mathf.PerlinNoise(Time.time * 7f, 0.1f) - 0.5f, Mathf.PerlinNoise(0.3f, Time.time * 7f) - 0.5f, 0f) * tremor * 1.6f : Vector3.zero;

            _kickPos.Step(Vector3.zero, 9f, 0.5f, dt);
            _kickRot.Step(Vector3.zero, 8f, 0.48f, dt);
            _dip.Step(Vector3.zero, 3.2f, 0.55f, dt);

            // ---- base pose: hip / ADS, sprint, lowered
            Vector3 sight = Vector3.Lerp(_def.HipSightOffset, new Vector3(0f, 0f, _def.EyeRelief), Smooth(ads));
            Vector3 rot = Vector3.zero;
            sight += new Vector3(-0.03f, -0.045f, -0.05f) * _sprintW;
            rot += new Vector3(16f, -30f, 24f) * _sprintW;
            sight += new Vector3(0.02f, -0.22f, -0.06f) * lower;
            rot += new Vector3(38f, -6f, 14f) * lower;
            if (_in.Stance == Stance.Prone && speed > 0.15f) { sight += new Vector3(0f, -0.08f, -0.03f); rot += new Vector3(18f, 0f, 0f); }

            // ---- action timelines (reload / cycle / treatment) -> weapon offsets + left/right hand targets
            HandTargets hands = default;
            hands.LeftWeight = 1f; hands.RightWeight = 1f;
            ApplyAction(ref sight, ref rot, ref hands, dt);

            // ---- wall retraction
            float reach = 0f;
            if (_cur.Muzzle != null && _cur.Sight != null)
                reach = sight.z + (_cur.transform.InverseTransformPoint(_cur.Muzzle.position).z - _cur.transform.InverseTransformPoint(_cur.Sight.position).z);
            float retract = 0f;
            if (reach > 0.2f && Physics.SphereCast(Eye.position, 0.05f, Eye.forward, out var hit, reach, RetractMask, QueryTriggerInteraction.Ignore))
                retract = Mathf.Clamp(reach - hit.distance, 0f, 0.45f);
            _retract.Step(new Vector3(0f, 0f, retract), 6f, 0.9f, dt);
            float rt = _retract.Value.z;
            sight += new Vector3(0.02f, -0.03f, -rt * 0.8f) * 1f;
            rot += new Vector3(-rt * 70f, -rt * 25f, rt * 15f);

            // ---- compose
            Vector3 pos = sight + bobPos + breathPos + _swayPos.Value + _inertia.Value + _kickPos.Value + _dip.Value * 0.05f;
            Vector3 eul = rot + bobRot + breathRot + tremorRot + _swayRot.Value + _kickRot.Value + new Vector3(_dip.Value.y * 6f, 0f, 0f);
            Quaternion q = Quaternion.Euler(eul);
            Vector3 sightLocal = _cur.Sight != null ? _cur.transform.InverseTransformPoint(_cur.Sight.position) : new Vector3(0f, 0.08f, 0f);
            transform.localPosition = Vector3.zero; transform.localRotation = Quaternion.identity;
            _cur.transform.localRotation = q;
            _cur.transform.localPosition = pos - q * sightLocal;

            // ---- arms
            SolveArms(hands);
        }

        struct HandTargets
        {
            public bool LeftOverride, RightOverride;
            public Vector3 LeftPos, RightPos;   // world
            public float LeftWeight, RightWeight;
            public bool LeftHoldsMag, ShowProp;
        }

        static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }
        static float Window(float p, float a, float b) => Smooth((p - a) / Mathf.Max(b - a, 1e-4f));
        static float Bump(float p, float a, float b, float c, float d) => Window(p, a, b) * (1f - Window(p, c, d));

        void ApplyAction(ref Vector3 sight, ref Vector3 rot, ref HandTargets h, float dt)
        {
            var w = _cur;
            float p = Mathf.Clamp01(_in.ActionProgress);
            Vector3 down = -Eye.up, left = -Eye.right;
            w.SetMag(Vector3.zero, Quaternion.identity, true);
            if (_cycleT < 1f) _cycleT = Mathf.Min(1f, _cycleT + dt / _cycleLen);
            if (MedicalProp != null) MedicalProp.gameObject.SetActive(false);

            if (_in.Action == ActionState.Reloading)
            {
                switch (_def.Reload)
                {
                    case ReloadStyle.Shells:
                    {
                        // one shell per action cycle: hand to the belt, to the loading port, push
                        float tilt = Bump(p, 0f, 0.15f, 0.9f, 1f);
                        rot += new Vector3(6f, 8f, 38f) * tilt; sight += new Vector3(0.02f, -0.02f, 0f) * tilt;
                        Vector3 port = w.MagWell != null ? w.MagWell.position : w.SeatedMagWorld;
                        Vector3 pouch = Eye.position + down * 0.42f + left * 0.12f + Eye.forward * 0.15f;
                        float toPouch = Bump(p, 0.05f, 0.3f, 0.35f, 0.65f), toPort = Window(p, 0.4f, 0.65f) * (1f - Window(p, 0.85f, 1f));
                        Vector3 grip = w.GripL.position;
                        Vector3 target = Vector3.Lerp(Vector3.Lerp(grip, pouch, toPouch), port + w.transform.forward * Mathf.Lerp(0.05f, 0f, Window(p, 0.65f, 0.8f)), toPort);
                        h.LeftOverride = true; h.LeftPos = target;
                        if (w.Mag != null) { bool held = p > 0.3f && p < 0.8f; w.SetMag(Vector3.zero, Quaternion.identity, held); if (held) w.SetMagWorld(target, w.transform.rotation); }
                        break;
                    }
                    case ReloadStyle.Rounds:
                    {
                        // bolt open, push rounds in, bolt closed (right hand works the bolt)
                        float boltOpen = Window(p, 0.04f, 0.16f) * (1f - Window(p, 0.84f, 0.96f));
                        w.SetBolt(boltOpen, boltOpen);
                        h.RightOverride = boltOpen > 0.01f && (p < 0.2f || p > 0.8f);
                        h.RightPos = w.BoltWorld;
                        rot += new Vector3(4f, 6f, 22f) * Bump(p, 0f, 0.1f, 0.9f, 1f);
                        Vector3 port = w.MagWell != null ? w.MagWell.position : w.BoltWorld;
                        Vector3 pouch = Eye.position + down * 0.4f + left * 0.1f + Eye.forward * 0.2f;
                        float cyc = Mathf.Repeat((p - 0.2f) / 0.6f * 4f, 1f);
                        bool loading = p > 0.2f && p < 0.8f;
                        Vector3 target = loading ? Vector3.Lerp(pouch, port + Eye.up * 0.02f, Bump(cyc, 0.2f, 0.55f, 0.75f, 1f)) : w.GripL.position;
                        h.LeftOverride = loading; h.LeftPos = target;
                        if (w.Mag != null) { w.SetMag(Vector3.zero, Quaternion.identity, loading); if (loading) w.SetMagWorld(target, w.transform.rotation); }
                        break;
                    }
                    default: // Magazine / Belt
                    {
                        bool belt = _def.Reload == ReloadStyle.Belt;
                        float tilt = Bump(p, 0f, 0.14f, 0.86f, 1f);
                        rot += new Vector3(10f, -10f, belt ? -12f : -30f) * tilt; sight += new Vector3(-0.025f, -0.03f, 0.01f) * tilt;
                        Vector3 grip = w.GripL.position, mag = w.SeatedMagWorld;
                        Vector3 outPos = mag + down * 0.26f + left * 0.05f;
                        Vector3 pouch = Eye.position + down * 0.5f + left * 0.18f + Eye.forward * 0.1f;
                        // 0.10-0.24 hand to mag, 0.24-0.40 mag out, 0.40-0.58 to pouch, 0.58-0.74 new mag up, 0.74-0.80 seat
                        Vector3 target = grip;
                        Vector3 magOffsetLocal = Vector3.zero;
                        bool magVisible = true, magInHand = false;
                        if (p < 0.10f) target = grip;
                        else if (p < 0.24f) target = Vector3.Lerp(grip, mag, Window(p, 0.10f, 0.24f));
                        else if (p < 0.40f) { float k = Window(p, 0.24f, 0.40f); target = Vector3.Lerp(mag, outPos, k); magInHand = true; }
                        else if (p < 0.58f) { float k = Window(p, 0.40f, 0.58f); target = Vector3.Lerp(outPos, pouch, k); magInHand = k < 0.6f; magVisible = magInHand; }
                        else if (p < 0.74f) { float k = Window(p, 0.58f, 0.74f); target = Vector3.Lerp(pouch, mag + down * 0.06f, k); magInHand = k > 0.35f; magVisible = magInHand; }
                        else if (p < 0.80f) { float k = Window(p, 0.74f, 0.80f); target = Vector3.Lerp(mag + down * 0.06f, mag, k); magInHand = true; }
                        else if (_emptyReload && p < 0.93f)
                        {
                            float k = Bump(p, 0.80f, 0.85f, 0.88f, 0.93f);
                            target = Vector3.Lerp(mag, w.BoltWorld, Window(p, 0.80f, 0.85f));
                            w.SetBolt(Window(p, 0.85f, 0.88f) * (1f - Window(p, 0.88f, 0.91f)));
                            if (k < 0.01f) target = Vector3.Lerp(w.BoltWorld, grip, Window(p, 0.88f, 0.93f));
                        }
                        else target = Vector3.Lerp(_emptyReload ? w.BoltWorld : mag, grip, Window(p, _emptyReload ? 0.92f : 0.80f, 1f));
                        h.LeftOverride = true; h.LeftPos = target;
                        if (magInHand) w.SetMagWorld(target + w.transform.up * 0.02f, w.transform.rotation * Quaternion.Euler(0f, 0f, -20f));
                        else w.SetMag(magOffsetLocal, Quaternion.identity, magVisible);
                        if (p >= 0.80f) w.SetMag(Vector3.zero, Quaternion.identity, true);
                        break;
                    }
                }
                return;
            }

            if (_in.Action == ActionState.Bandaging || _in.Action == ActionState.Tourniquet || _in.Action == ActionState.Morphine || _in.Action == ActionState.TreatingOther)
            {
                // weapon lowered (pose applied by the caller); hands work on a dressing in front of the body
                Vector3 centre = Eye.position + Eye.forward * 0.36f + down * 0.26f;
                h.LeftOverride = h.RightOverride = true;
                h.LeftPos = centre + left * 0.04f;
                float a = p * Mathf.PI * (_in.Action == ActionState.Morphine ? 2f : 8f);
                h.RightPos = _in.Action == ActionState.Morphine
                    ? centre + Eye.right * 0.08f + down * (0.05f + 0.2f * Bump(p, 0.3f, 0.5f, 0.6f, 0.8f))
                    : centre + Eye.right * 0.06f + (Eye.right * Mathf.Cos(a) + down * Mathf.Sin(a)) * 0.05f;
                h.ShowProp = true;
                if (MedicalProp != null)
                {
                    MedicalProp.gameObject.SetActive(true);
                    MedicalProp.position = h.LeftPos + Eye.right * 0.03f;
                    MedicalProp.rotation = Eye.rotation * Quaternion.Euler(0f, 0f, 90f);
                }
                return;
            }

            if (_in.Action == ActionState.UsingCrate || _in.Action == ActionState.PickingUp)
            {
                float k = Bump(p, 0f, 0.3f, 0.7f, 1f);
                h.LeftOverride = true;
                h.LeftPos = Vector3.Lerp(w.GripL.position, Eye.position + Eye.forward * 0.55f + down * 0.45f + left * 0.1f, k);
                return;
            }

            // bolt / pump cycle after a shot
            if (_cycleT < 1f && _def.Cycle == CycleStyle.Bolt)
            {
                float c = _cycleT;
                float lift = Window(c, 0.1f, 0.25f) * (1f - Window(c, 0.75f, 0.88f));
                float back = Window(c, 0.25f, 0.45f) * (1f - Window(c, 0.5f, 0.72f));
                w.SetBolt(back, lift);
                h.RightOverride = c > 0.05f && c < 0.95f;
                h.RightPos = Vector3.Lerp(w.GripR.position, w.BoltWorld, Bump(c, 0.02f, 0.12f, 0.88f, 0.98f));
                rot += new Vector3(-3f, 4f, 10f) * Bump(c, 0f, 0.15f, 0.8f, 1f);
            }
            else if (_cycleT < 1f && _def.Cycle == CycleStyle.Pump)
            {
                float c = _cycleT;
                float back = Window(c, 0.1f, 0.4f) * (1f - Window(c, 0.45f, 0.8f));
                w.SetBolt(back);
                rot += new Vector3(-2f, 0f, 4f) * Bump(c, 0f, 0.2f, 0.7f, 1f);
            }
            else w.SetBolt(0f);
        }

        void SolveArms(in HandTargets h)
        {
            if (_r == null || !_r.Valid || !_l.Valid || _cur == null) return;
            _r.ResetToRest(); _l.ResetToRest();
            var wt = _cur.transform;
            Quaternion rRot = _r.HandRotation(wt.TransformDirection(_def.RightFingers.normalized), wt.TransformDirection(_def.RightPalm.normalized));
            Quaternion lRot = _l.HandRotation(wt.TransformDirection(_def.LeftFingers.normalized), wt.TransformDirection(_def.LeftPalm.normalized));
            Vector3 rTarget = h.RightOverride ? h.RightPos : (_cur.GripR != null ? _cur.GripR.position : wt.position);
            Vector3 lTarget = h.LeftOverride ? h.LeftPos : (_cur.GripL != null ? _cur.GripL.position : wt.position + wt.forward * 0.3f);
            if (_def.Cycle == CycleStyle.Pump && !h.LeftOverride && _cur.Bolt != null)
                lTarget = _cur.GripL.position + (_cur.BoltWorld - _cur.Bolt.position); // left hand rides the pump
            Vector3 down = -Eye.up;
            _r.Reach(rTarget, rRot, _r.Upper.position + down * 0.35f + Eye.right * 0.25f - Eye.forward * 0.1f, h.RightWeight);
            _l.Reach(lTarget, lRot, _l.Upper.position + down * 0.4f - Eye.right * 0.3f, h.LeftWeight);
            _r.Curl(h.RightOverride ? _def.RightCurl * 0.5f : _def.RightCurl, 25f, _def.TriggerFingerCurl);
            _l.Curl(h.LeftOverride ? _def.LeftCurl * 0.7f : _def.LeftCurl, 20f);
        }

        void ShowArms(bool on)
        {
            if (ArmsRenderers == null) return;
            foreach (var r in ArmsRenderers) if (r != null && r.enabled != on) r.enabled = on;
        }
    }
}
