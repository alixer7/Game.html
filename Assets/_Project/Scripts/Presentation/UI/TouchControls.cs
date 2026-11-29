using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Attrition.Presentation
{
    /// <summary>
    /// Multi-touch controls built with UI Toolkit: floating move stick (left half), look pad (right half), and
    /// customizable buttons (position, size, opacity, hold/toggle) loaded from GameSettings. Optional gyroscope aim.
    /// Look input is converted to degrees using screen-height-normalised deltas so sensitivity is device independent.
    /// There is no aim assistance: the output is exactly what the thumbs and gyro did.
    /// </summary>
    public sealed class TouchControls : MonoBehaviour
    {
        public UIDocument Document;
        public float StickRadiusPx = 110f;
        public float BaseButtonPx = 120f;
        [Tooltip("Degrees of rotation for a swipe across the full screen height at sensitivity 1")]
        public float LookDegreesPerScreen = 150f;

        VisualElement _root, _stickBase, _stickKnob, _lookPad;
        readonly Dictionary<string, VisualElement> _buttons = new Dictionary<string, VisualElement>();
        readonly Dictionary<string, bool> _held = new Dictionary<string, bool>();
        readonly Dictionary<string, bool> _pressedThisFrame = new Dictionary<string, bool>();
        readonly Dictionary<string, bool> _toggled = new Dictionary<string, bool>();
        int _stickPointer = -1, _lookPointer = -1, _fireLookPointer = -1;
        Vector2 _stickOrigin, _stickVector;
        Vector2 _lookDelta;
        Vector2 _lastLookPos, _lastFireLookPos;
        bool _editMode;
        string _dragging;

        public bool AdsActive { get; set; }
        public float ZoomFactor { get; set; } = 1f;
        public bool EditMode => _editMode;

        void OnEnable()
        {
            if (Document == null) Document = GetComponent<UIDocument>();
            if (Document == null) return;
            Build(Document.rootVisualElement);
#if ENABLE_LEGACY_INPUT_MANAGER
            if (SystemInfo.supportsGyroscope) Input.gyro.enabled = true;
#elif ATTRITION_INPUT_SYSTEM
            var gyroDevice = UnityEngine.InputSystem.Gyroscope.current;
            if (gyroDevice != null)
            {
                UnityEngine.InputSystem.InputSystem.EnableDevice(gyroDevice);
                gyroDevice.samplingFrequency = 60f;   // match the frame rate target
            }
#endif
        }

        void Build(VisualElement host)
        {
            host.Clear();
            _root = new VisualElement { name = "touch-root", pickingMode = PickingMode.Position };
            _root.style.position = Position.Absolute;
            _root.style.left = 0; _root.style.top = 0; _root.style.right = 0; _root.style.bottom = 0;
            host.Add(_root);

            _lookPad = new VisualElement { name = "look-pad", pickingMode = PickingMode.Position };
            _lookPad.style.position = Position.Absolute;
            _lookPad.style.left = Length.Percent(42); _lookPad.style.right = 0; _lookPad.style.top = 0; _lookPad.style.bottom = 0;
            _root.Add(_lookPad);
            _lookPad.RegisterCallback<PointerDownEvent>(OnLookDown);
            _lookPad.RegisterCallback<PointerMoveEvent>(OnLookMove);
            _lookPad.RegisterCallback<PointerUpEvent>(OnLookUp);
            _lookPad.RegisterCallback<PointerCancelEvent>(e => { if (e.pointerId == _lookPointer) _lookPointer = -1; });

            var stickZone = new VisualElement { name = "stick-zone", pickingMode = PickingMode.Position };
            stickZone.style.position = Position.Absolute;
            stickZone.style.left = 0; stickZone.style.width = Length.Percent(42); stickZone.style.top = Length.Percent(30); stickZone.style.bottom = 0;
            _root.Add(stickZone);
            stickZone.RegisterCallback<PointerDownEvent>(OnStickDown);
            stickZone.RegisterCallback<PointerMoveEvent>(OnStickMove);
            stickZone.RegisterCallback<PointerUpEvent>(OnStickUp);
            stickZone.RegisterCallback<PointerCancelEvent>(e => { if (e.pointerId == _stickPointer) ResetStick(); });

            _stickBase = Circle(StickRadiusPx * 2f, new Color(1, 1, 1, 0.10f), new Color(1, 1, 1, 0.35f));
            _stickKnob = Circle(StickRadiusPx * 0.8f, new Color(1, 1, 1, 0.35f), new Color(1, 1, 1, 0.6f));
            _stickBase.pickingMode = PickingMode.Ignore; _stickKnob.pickingMode = PickingMode.Ignore;
            _stickBase.style.display = DisplayStyle.None; _stickKnob.style.display = DisplayStyle.None;
            _root.Add(_stickBase); _root.Add(_stickKnob);

            foreach (var layout in GameSettings.Current.Buttons) AddButton(layout);
        }

        static VisualElement Circle(float size, Color fill, Color border)
        {
            var v = new VisualElement();
            v.style.position = Position.Absolute;
            v.style.width = size; v.style.height = size;
            float r = size * 0.5f;
            v.style.borderTopLeftRadius = r; v.style.borderTopRightRadius = r; v.style.borderBottomLeftRadius = r; v.style.borderBottomRightRadius = r;
            v.style.backgroundColor = fill;
            v.style.borderTopWidth = 2; v.style.borderBottomWidth = 2; v.style.borderLeftWidth = 2; v.style.borderRightWidth = 2;
            v.style.borderTopColor = border; v.style.borderBottomColor = border; v.style.borderLeftColor = border; v.style.borderRightColor = border;
            return v;
        }

        static string Glyph(string id)
        {
            switch (id)
            {
                case "fire": case "fire_left": return "FIRE";
                case "ads": return "ADS";
                case "reload": return "R";
                case "jump": return "JUMP";
                case "crouch": return "C";
                case "prone": return "P";
                case "sprint": return ">>";
                case "interact": return "USE";
                case "heal": return "+";
                case "weapon": return "WPN";
                default: return id;
            }
        }

        void AddButton(ButtonLayout layout)
        {
            float size = BaseButtonPx * layout.Size;
            var b = Circle(size, new Color(0.08f, 0.09f, 0.08f, 0.45f), new Color(0.85f, 0.88f, 0.8f, 0.55f));
            b.name = "btn-" + layout.Id;
            b.style.opacity = layout.Opacity;
            var label = new Label(Glyph(layout.Id)) { pickingMode = PickingMode.Ignore };
            label.style.unityTextAlign = TextAnchor.MiddleCenter;
            label.style.color = new Color(0.92f, 0.94f, 0.9f, 0.9f);
            label.style.fontSize = size * 0.2f;
            label.style.flexGrow = 1;
            b.Add(label);
            Place(b, layout);
            string id = layout.Id;
            b.RegisterCallback<PointerDownEvent>(e => OnButtonDown(id, b, e));
            b.RegisterCallback<PointerUpEvent>(e => OnButtonUp(id, b, e));
            b.RegisterCallback<PointerMoveEvent>(e => OnButtonMove(id, b, e));
            b.RegisterCallback<PointerCancelEvent>(e => { _held[id] = false; if (id == "fire") _fireLookPointer = -1; });
            _root.Add(b);
            _buttons[id] = b;
            _held[id] = false;
            _toggled[id] = false;
        }

        void Place(VisualElement b, ButtonLayout layout)
        {
            float size = BaseButtonPx * layout.Size;
            b.style.left = Length.Percent(layout.X * 100f);
            b.style.bottom = Length.Percent(layout.Y * 100f);
            b.style.marginLeft = -size * 0.5f;
            b.style.marginBottom = -size * 0.5f;
        }

        // ------------------------------------------------------------------ pointer handling
        void OnStickDown(PointerDownEvent e)
        {
            if (_stickPointer >= 0) return;
            _stickPointer = e.pointerId;
            _stickOrigin = e.position;
            ((VisualElement)e.currentTarget).CapturePointer(e.pointerId);
            ShowStick(true);
            UpdateStick(e.position);
        }

        void OnStickMove(PointerMoveEvent e) { if (e.pointerId == _stickPointer) UpdateStick(e.position); }
        void OnStickUp(PointerUpEvent e) { if (e.pointerId == _stickPointer) { ((VisualElement)e.currentTarget).ReleasePointer(e.pointerId); ResetStick(); } }

        void UpdateStick(Vector2 pos)
        {
            Vector2 d = pos - _stickOrigin;
            if (d.magnitude > StickRadiusPx) { _stickOrigin += d - d.normalized * StickRadiusPx; d = pos - _stickOrigin; } // floating origin follows the thumb
            _stickVector = new Vector2(d.x, -d.y) / StickRadiusPx;
            if (_stickVector.magnitude < 0.08f) _stickVector = Vector2.zero;
            _stickBase.style.left = _stickOrigin.x - StickRadiusPx; _stickBase.style.top = _stickOrigin.y - StickRadiusPx;
            _stickKnob.style.left = _stickOrigin.x + d.x - StickRadiusPx * 0.4f; _stickKnob.style.top = _stickOrigin.y + d.y - StickRadiusPx * 0.4f;
        }

        void ResetStick() { _stickPointer = -1; _stickVector = Vector2.zero; ShowStick(false); }
        void ShowStick(bool on)
        {
            _stickBase.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            _stickKnob.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
        }

        void OnLookDown(PointerDownEvent e)
        {
            if (_lookPointer >= 0) return;
            _lookPointer = e.pointerId; _lastLookPos = e.position;
            _lookPad.CapturePointer(e.pointerId);
        }

        void OnLookMove(PointerMoveEvent e)
        {
            if (e.pointerId != _lookPointer) return;
            Vector2 p = e.position;
            AccumulateLook(p - _lastLookPos);
            _lastLookPos = p;
        }

        void OnLookUp(PointerUpEvent e) { if (e.pointerId == _lookPointer) { _lookPad.ReleasePointer(e.pointerId); _lookPointer = -1; } }

        void AccumulateLook(Vector2 deltaPx)
        {
            float screen = Mathf.Max(1f, _root.layout.height > 1f ? _root.layout.height : Screen.height);
            var s = GameSettings.Current;
            float sens = s.LookSensitivity * (AdsActive ? (ZoomFactor > 2f ? s.ScopeSensitivity : s.AdsSensitivity) : 1f);
            Vector2 deg = deltaPx / screen * LookDegreesPerScreen * sens;
            deg.y = s.InvertY ? -deg.y : deg.y;
            _lookDelta += new Vector2(deg.x, -deg.y);
        }

        void OnButtonDown(string id, VisualElement b, PointerDownEvent e)
        {
            b.CapturePointer(e.pointerId);
            if (_editMode) { _dragging = id; SelectedButton = id; return; }
            _held[id] = true;
            _pressedThisFrame[id] = true;
            var layout = GameSettings.Current.Button(id);
            if (layout != null && layout.Toggle) _toggled[id] = !_toggled[id];
            b.style.backgroundColor = new Color(0.6f, 0.65f, 0.55f, 0.55f);
            if (id == "fire" || id == "fire_left") { _fireLookPointer = e.pointerId; _lastFireLookPos = e.position; }
        }

        void OnButtonMove(string id, VisualElement b, PointerMoveEvent e)
        {
            if (_editMode && _dragging == id)
            {
                var layout = GameSettings.Current.Button(id);
                float w = Mathf.Max(1f, _root.layout.width), h = Mathf.Max(1f, _root.layout.height);
                layout.X = Mathf.Clamp01(e.position.x / w);
                layout.Y = Mathf.Clamp01(1f - e.position.y / h);
                Place(b, layout);
                return;
            }
            // the fire button doubles as a look pad (aim while shooting)
            if ((id == "fire" || id == "fire_left") && e.pointerId == _fireLookPointer)
            {
                Vector2 p = e.position;
                AccumulateLook(p - _lastFireLookPos);
                _lastFireLookPos = p;
            }
        }

        void OnButtonUp(string id, VisualElement b, PointerUpEvent e)
        {
            b.ReleasePointer(e.pointerId);
            if (_editMode) { _dragging = null; GameSettings.Current.Save(); return; }
            _held[id] = false;
            if (id == "fire" || id == "fire_left") _fireLookPointer = -1;
            b.style.backgroundColor = new Color(0.08f, 0.09f, 0.08f, 0.45f);
        }

        public void SetEditMode(bool on) { _editMode = on; if (!on) GameSettings.Current.Save(); }
        /// <summary>Button last touched in edit mode (its size / opacity are edited from the settings screen).</summary>
        public string SelectedButton { get; private set; }

        public void ApplyLayout()
        {
            foreach (var layout in GameSettings.Current.Buttons)
            {
                if (!_buttons.TryGetValue(layout.Id, out var b)) continue;
                float size = BaseButtonPx * layout.Size;
                b.style.width = size; b.style.height = size;
                float r = size * 0.5f;
                b.style.borderTopLeftRadius = r; b.style.borderTopRightRadius = r; b.style.borderBottomLeftRadius = r; b.style.borderBottomRightRadius = r;
                b.style.opacity = layout.Opacity;
                Place(b, layout);
            }
        }

        bool Held(string id) => _held.TryGetValue(id, out bool v) && v;
        bool Pressed(string id) => _pressedThisFrame.TryGetValue(id, out bool v) && v;
        bool Active(string id)
        {
            var layout = GameSettings.Current.Button(id);
            if (layout != null && layout.Toggle) return _toggled.TryGetValue(id, out bool t) && t;
            return Held(id);
        }

        /// <summary>Collects this frame's input and clears edge-triggered state.</summary>
        public PlayerInputState Collect(float dt)
        {
            var s = GameSettings.Current;
            Vector2 look = _lookDelta;
            _lookDelta = Vector2.zero;
            if (s.Gyroscope && (!s.GyroOnlyWhileAiming || AdsActive))
            {
                Vector3 rate = Vector3.zero; // rad/s, device space (landscape)
#if ENABLE_LEGACY_INPUT_MANAGER
                if (SystemInfo.supportsGyroscope) rate = Input.gyro.rotationRateUnbiased;
#elif ATTRITION_INPUT_SYSTEM
                var gyro = UnityEngine.InputSystem.Gyroscope.current;
                if (gyro != null && gyro.enabled) rate = gyro.angularVelocity.ReadValue();
#endif
                // device axes -> look axes depend on how the phone is held (the game runs in landscape)
                Vector2 g;
                switch (Screen.orientation)
                {
                    case ScreenOrientation.LandscapeLeft: g = new Vector2(-rate.x, rate.y); break;
                    case ScreenOrientation.LandscapeRight: g = new Vector2(rate.x, -rate.y); break;
                    default: g = new Vector2(-rate.y, -rate.x); break;
                }
                if (s.GyroInvertX) g.x = -g.x;
                if (s.GyroInvertY) g.y = -g.y;
                look += g * Mathf.Rad2Deg * dt * s.GyroSensitivity * (AdsActive ? s.AdsSensitivity / Mathf.Max(ZoomFactor, 1f) : 1f);
            }
            var state = new PlayerInputState
            {
                Move = _stickVector,
                LookDelta = look,
                FireHeld = Held("fire") || Held("fire_left"),
                FirePressed = Pressed("fire") || Pressed("fire_left"),
                AdsHeld = Active("ads"),
                SprintHeld = Held("sprint") || (_stickVector.y > 0.95f && _stickVector.magnitude > 1.0f),
                JumpPressed = Pressed("jump"),
                CrouchPressed = Pressed("crouch"),
                PronePressed = Pressed("prone"),
                ReloadPressed = Pressed("reload"),
                InteractPressed = Pressed("interact"),
                HealPressed = Pressed("heal"),
                WeaponPressed = Pressed("weapon"),
            };
            _pressedThisFrame.Clear();
            return state;
        }
    }
}
