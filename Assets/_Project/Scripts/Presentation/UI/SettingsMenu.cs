using UnityEngine;
using UnityEngine.UIElements;

namespace Attrition.Presentation
{
    /// <summary>
    /// In-game settings (UI Toolkit, built in code): sensitivities (look / ADS / scope / gyro), gyroscope options,
    /// comfort (fields of view, head bob, weapon sway / bob, camera shake), control behaviour (toggle / hold), HUD
    /// opacity, touch layout editing (drag buttons; per-button size and opacity), audio volumes, graphics quality.
    /// The battle keeps running while the panel is open (there is no pause in a live battle).
    /// </summary>
    public sealed class SettingsMenu : MonoBehaviour
    {
        public UIDocument Document;
        public TouchControls Touch;
        public AdaptivePerformanceManager Performance;

        VisualElement _root, _panel, _editBar;
        Slider _btnSize, _btnOpacity;
        Label _btnLabel;
        bool _open;

        static readonly Color Panel = new Color(0.07f, 0.08f, 0.07f, 0.94f);
        static readonly Color Accent = new Color(0.74f, 0.7f, 0.52f, 1f);

        void OnEnable()
        {
            if (Document == null) Document = GetComponent<UIDocument>();
            if (Document == null) return;
            Build(Document.rootVisualElement);
        }

        void Build(VisualElement host)
        {
            _root = new VisualElement { pickingMode = PickingMode.Ignore };
            _root.style.position = Position.Absolute; _root.style.left = 0; _root.style.right = 0; _root.style.top = 0; _root.style.bottom = 0;
            host.Add(_root);
            var gear = new Button(Toggle) { text = "≡" };
            gear.style.position = Position.Absolute; gear.style.right = 18; gear.style.top = 14; gear.style.width = 64; gear.style.height = 54;
            gear.style.fontSize = 30; gear.style.backgroundColor = new Color(0.08f, 0.09f, 0.08f, 0.6f); gear.style.color = Accent;
            _root.Add(gear);

            _panel = new ScrollView(ScrollViewMode.Vertical);
            _panel.style.position = Position.Absolute; _panel.style.left = Length.Percent(18); _panel.style.right = Length.Percent(18);
            _panel.style.top = Length.Percent(6); _panel.style.bottom = Length.Percent(6);
            _panel.style.backgroundColor = Panel; _panel.style.paddingLeft = 28; _panel.style.paddingRight = 28; _panel.style.paddingTop = 18;
            _panel.style.display = DisplayStyle.None;
            _root.Add(_panel);

            var s = GameSettings.Current;
            Title("CONTROLS");
            Slide("Look sensitivity", 0.2f, 3f, s.LookSensitivity, v => s.LookSensitivity = v);
            Slide("Aim (ADS) sensitivity", 0.1f, 2f, s.AdsSensitivity, v => s.AdsSensitivity = v);
            Slide("Scope sensitivity", 0.05f, 1.5f, s.ScopeSensitivity, v => s.ScopeSensitivity = v);
            Check("Invert vertical look", s.InvertY, v => s.InvertY = v);
            Check("Aim: toggle (off = hold)", s.AdsToggle, v => s.AdsToggle = v);
            Check("Crouch: toggle", s.CrouchToggle, v => s.CrouchToggle = v);
            Check("Sprint: toggle", s.SprintToggle, v => s.SprintToggle = v);
            Title("GYROSCOPE");
            Check("Use gyroscope", s.Gyroscope, v => s.Gyroscope = v);
            Check("Only while aiming", s.GyroOnlyWhileAiming, v => s.GyroOnlyWhileAiming = v);
            Slide("Gyro sensitivity", 0.2f, 3f, s.GyroSensitivity, v => s.GyroSensitivity = v);
            Check("Gyro invert horizontal", s.GyroInvertX, v => s.GyroInvertX = v);
            Check("Gyro invert vertical", s.GyroInvertY, v => s.GyroInvertY = v);
            Title("COMFORT");
            Slide("Field of view", 60f, 90f, s.FieldOfView, v => s.FieldOfView = v);
            Slide("Weapon field of view", 40f, 70f, s.ViewmodelFov, v => s.ViewmodelFov = v);
            Slide("Head bob", 0f, 1f, s.HeadBob, v => s.HeadBob = v);
            Slide("Weapon bob", 0f, 1f, s.WeaponBob, v => s.WeaponBob = v);
            Slide("Weapon sway", 0f, 1.5f, s.WeaponSway, v => s.WeaponSway = v);
            Slide("Camera shake", 0f, 1f, s.CameraShake, v => s.CameraShake = v);
            Title("HUD & BUTTONS");
            Slide("HUD opacity", 0.2f, 1f, s.HudOpacity, v => s.HudOpacity = v);
            Slide("All buttons: size", 0.6f, 1.6f, 1f, v => { foreach (var b in s.Buttons) b.Size = Mathf.Clamp(b.Size / Mathf.Max(0.01f, _lastGlobalSize) * v, 0.4f, 2.2f); _lastGlobalSize = v; Touch?.ApplyLayout(); });
            Slide("All buttons: opacity", 0.1f, 1f, s.Buttons.Length > 0 ? s.Buttons[0].Opacity : 0.55f, v => { foreach (var b in s.Buttons) b.Opacity = v; Touch?.ApplyLayout(); });
            var edit = new Button(() => SetEditing(true)) { text = "EDIT BUTTON LAYOUT (drag buttons)" };
            StyleButton(edit); _panel.Add(edit);
            var reset = new Button(() => { s.Buttons = GameSettings.DefaultLayout(); Touch?.ApplyLayout(); s.Save(); }) { text = "RESET BUTTON LAYOUT" };
            StyleButton(reset); _panel.Add(reset);
            Title("AUDIO");
            Slide("Master", 0f, 1f, s.MasterVolume, v => { s.MasterVolume = v; AudioListener.volume = v; });
            Slide("Effects", 0f, 1f, s.EffectsVolume, v => s.EffectsVolume = v);
            Slide("Ambience", 0f, 1f, s.AmbienceVolume, v => s.AmbienceVolume = v);
            Slide("Voice / breathing", 0f, 1f, s.VoiceVolume, v => s.VoiceVolume = v);
            Title("GRAPHICS");
            var q = new SliderInt("Quality (0 low - 3 ultra)", 0, 3) { value = s.QualityLevel };
            q.RegisterValueChangedCallback(e => { s.QualityLevel = e.newValue; QualitySettings.SetQualityLevel(Mathf.Clamp(e.newValue, 0, QualitySettings.names.Length - 1), true); });
            StyleField(q); _panel.Add(q);
            Check("Adaptive performance (thermal / frame time)", s.AdaptivePerformance, v => s.AdaptivePerformance = v);
            Check("Show performance overlay", s.ShowPerformanceOverlay, v => s.ShowPerformanceOverlay = v);
            var close = new Button(Toggle) { text = "RESUME" };
            StyleButton(close); close.style.marginTop = 18; close.style.marginBottom = 24; _panel.Add(close);

            // layout edit bar (visible while dragging buttons)
            _editBar = new VisualElement();
            _editBar.style.position = Position.Absolute; _editBar.style.left = Length.Percent(30); _editBar.style.right = Length.Percent(30); _editBar.style.top = 10;
            _editBar.style.backgroundColor = Panel; _editBar.style.paddingLeft = 14; _editBar.style.paddingRight = 14; _editBar.style.paddingTop = 8; _editBar.style.paddingBottom = 8;
            _editBar.style.display = DisplayStyle.None;
            _btnLabel = new Label("Touch a button, then drag it"); _btnLabel.style.color = Accent; _btnLabel.style.fontSize = 18;
            _editBar.Add(_btnLabel);
            _btnSize = new Slider("Size", 0.4f, 2.2f); StyleField(_btnSize); _editBar.Add(_btnSize);
            _btnOpacity = new Slider("Opacity", 0.1f, 1f); StyleField(_btnOpacity); _editBar.Add(_btnOpacity);
            _btnSize.RegisterValueChangedCallback(e => { var b = Selected(); if (b != null) { b.Size = e.newValue; Touch?.ApplyLayout(); } });
            _btnOpacity.RegisterValueChangedCallback(e => { var b = Selected(); if (b != null) { b.Opacity = e.newValue; Touch?.ApplyLayout(); } });
            var done = new Button(() => SetEditing(false)) { text = "DONE" }; StyleButton(done); _editBar.Add(done);
            _root.Add(_editBar);
        }

        float _lastGlobalSize = 1f;
        string _shownSelection;

        ButtonLayout Selected() => Touch != null && Touch.SelectedButton != null ? GameSettings.Current.Button(Touch.SelectedButton) : null;

        void Update()
        {
            if (_editBar == null || _editBar.style.display == DisplayStyle.None || Touch == null) return;
            if (Touch.SelectedButton != _shownSelection)
            {
                _shownSelection = Touch.SelectedButton;
                var b = Selected();
                _btnLabel.text = b != null ? "Button: " + b.Id.ToUpperInvariant() : "Touch a button, then drag it";
                if (b != null) { _btnSize.SetValueWithoutNotify(b.Size); _btnOpacity.SetValueWithoutNotify(b.Opacity); }
            }
        }

        public void Toggle()
        {
            _open = !_open;
            _panel.style.display = _open ? DisplayStyle.Flex : DisplayStyle.None;
            if (!_open) GameSettings.Current.Save();
        }

        void SetEditing(bool on)
        {
            Touch?.SetEditMode(on);
            _editBar.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            if (on && _open) Toggle();
            if (!on) GameSettings.Current.Save();
        }

        void Title(string t)
        {
            var l = new Label(t); l.style.color = Accent; l.style.fontSize = 22; l.style.unityFontStyleAndWeight = FontStyle.Bold;
            l.style.marginTop = 16; l.style.marginBottom = 6;
            _panel.Add(l);
        }

        void Slide(string label, float min, float max, float value, System.Action<float> set)
        {
            var sl = new Slider(label, min, max) { value = value, showInputField = false };
            sl.RegisterValueChangedCallback(e => set(e.newValue));
            StyleField(sl); _panel.Add(sl);
        }

        void Check(string label, bool value, System.Action<bool> set)
        {
            var t = new Toggle(label) { value = value };
            t.RegisterValueChangedCallback(e => set(e.newValue));
            StyleField(t); _panel.Add(t);
        }

        static void StyleField(VisualElement e)
        {
            e.style.color = new Color(0.88f, 0.88f, 0.84f); e.style.fontSize = 18; e.style.marginBottom = 6; e.style.minHeight = 40;
        }

        static void StyleButton(Button b)
        {
            b.style.height = 52; b.style.fontSize = 18; b.style.marginTop = 6;
            b.style.backgroundColor = new Color(0.2f, 0.22f, 0.18f, 1f); b.style.color = Accent;
        }
    }
}
