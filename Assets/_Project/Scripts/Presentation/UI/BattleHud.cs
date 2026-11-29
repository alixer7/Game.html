using Attrition.Simulation;
using UnityEngine;
using UnityEngine.UIElements;

namespace Attrition.Presentation
{
    /// <summary>
    /// Minimal, military-style HUD (UI Toolkit, built in code): alive counts per team and match clock (top),
    /// body-zone injury diagram + health state + stamina bar (bottom-left), weapon and ammunition (bottom-right),
    /// action progress and context prompt (centre), damage direction, and control-transfer / end-of-match overlays.
    /// Updated at 10 Hz except the stamina bar and action progress (every frame) to keep UI cost low.
    /// </summary>
    public sealed class BattleHud : MonoBehaviour
    {
        public UIDocument Document;
        public WeaponDefinition[] Definitions = new WeaponDefinition[WeaponCatalog.Count];

        BattleBridge _bridge;
        Label _blue, _red, _clock, _ammo, _weapon, _state, _prompt, _overlay, _actionLabel;
        VisualElement _staminaFill, _actionBar, _actionFill, _damageArc, _root, _dot;
        readonly VisualElement[] _zones = new VisualElement[(int)BodyZone.Count];
        float _nextSlowUpdate;
        float _overlayUntil;
        float _damageAlpha;
        float _damageYaw;

        public void Initialize(BattleBridge bridge)
        {
            _bridge = bridge;
            if (Document == null) Document = GetComponent<UIDocument>();
            Build(Document.rootVisualElement);
            bridge.OnEvent += OnEvent;
        }

        void OnDestroy() { if (_bridge != null) _bridge.OnEvent -= OnEvent; }

        static Label MakeLabel(string text, int size, TextAnchor anchor)
        {
            var l = new Label(text) { pickingMode = PickingMode.Ignore };
            l.style.fontSize = size;
            l.style.color = new Color(0.9f, 0.92f, 0.86f, 0.95f);
            l.style.unityTextAlign = anchor;
            l.style.unityFontStyleAndWeight = FontStyle.Bold;
            return l;
        }

        static VisualElement Box(float w, float h, Color c)
        {
            var v = new VisualElement { pickingMode = PickingMode.Ignore };
            v.style.width = w; v.style.height = h; v.style.backgroundColor = c;
            return v;
        }

        void Build(VisualElement host)
        {
            _root = new VisualElement { pickingMode = PickingMode.Ignore };
            _root.style.position = Position.Absolute;
            _root.style.left = 0; _root.style.right = 0; _root.style.top = 0; _root.style.bottom = 0;
            _root.style.opacity = GameSettings.Current.HudOpacity;
            host.Add(_root);

            // top bar
            var top = new VisualElement { pickingMode = PickingMode.Ignore };
            top.style.position = Position.Absolute; top.style.top = 12; top.style.left = Length.Percent(35); top.style.right = Length.Percent(35);
            top.style.flexDirection = FlexDirection.Row; top.style.justifyContent = Justify.SpaceBetween;
            top.style.backgroundColor = new Color(0f, 0f, 0f, 0.35f);
            top.style.paddingLeft = 12; top.style.paddingRight = 12; top.style.paddingTop = 4; top.style.paddingBottom = 4;
            _blue = MakeLabel("250", 26, TextAnchor.MiddleLeft); _blue.style.color = new Color(0.55f, 0.75f, 1f);
            _clock = MakeLabel("00:00", 24, TextAnchor.MiddleCenter);
            _red = MakeLabel("250", 26, TextAnchor.MiddleRight); _red.style.color = new Color(1f, 0.55f, 0.5f);
            top.Add(_blue); top.Add(_clock); top.Add(_red);
            _root.Add(top);

            // body diagram (bottom-left)
            var body = new VisualElement { pickingMode = PickingMode.Ignore };
            body.style.position = Position.Absolute; body.style.left = 24; body.style.bottom = 24;
            body.style.width = 90; body.style.height = 150;
            AddZone(body, BodyZone.Head, 36, 0, 18, 18);
            AddZone(body, BodyZone.Neck, 40, 19, 10, 6);
            AddZone(body, BodyZone.Thorax, 30, 26, 30, 30);
            AddZone(body, BodyZone.Abdomen, 31, 57, 28, 16);
            AddZone(body, BodyZone.Pelvis, 31, 74, 28, 12);
            AddZone(body, BodyZone.LeftArm, 16, 27, 12, 46);
            AddZone(body, BodyZone.RightArm, 62, 27, 12, 46);
            AddZone(body, BodyZone.LeftLeg, 31, 87, 13, 60);
            AddZone(body, BodyZone.RightLeg, 46, 87, 13, 60);
            _root.Add(body);
            _state = MakeLabel("", 18, TextAnchor.MiddleLeft);
            _state.style.position = Position.Absolute; _state.style.left = 124; _state.style.bottom = 64;
            _root.Add(_state);
            var staminaBg = Box(220, 8, new Color(0f, 0f, 0f, 0.45f));
            staminaBg.style.position = Position.Absolute; staminaBg.style.left = 124; staminaBg.style.bottom = 40;
            _staminaFill = Box(220, 8, new Color(0.85f, 0.85f, 0.7f, 0.9f));
            staminaBg.Add(_staminaFill);
            _root.Add(staminaBg);

            // weapon (bottom-right, above the fire button cluster)
            _weapon = MakeLabel("", 18, TextAnchor.MiddleRight);
            _weapon.style.position = Position.Absolute; _weapon.style.right = 24; _weapon.style.top = Length.Percent(40);
            _ammo = MakeLabel("", 30, TextAnchor.MiddleRight);
            _ammo.style.position = Position.Absolute; _ammo.style.right = 24; _ammo.style.top = Length.Percent(44);
            _root.Add(_weapon); _root.Add(_ammo);

            // centre: dot, action progress, prompt, overlay
            _dot = Box(4, 4, new Color(1f, 1f, 1f, 0.55f));
            _dot.style.position = Position.Absolute; _dot.style.left = Length.Percent(50); _dot.style.top = Length.Percent(50);
            _dot.style.marginLeft = -2; _dot.style.marginTop = -2;
            _root.Add(_dot);
            _actionBar = Box(200, 6, new Color(0f, 0f, 0f, 0.5f));
            _actionBar.style.position = Position.Absolute; _actionBar.style.left = Length.Percent(50); _actionBar.style.top = Length.Percent(58); _actionBar.style.marginLeft = -100;
            _actionFill = Box(0, 6, new Color(0.9f, 0.9f, 0.75f, 0.9f));
            _actionBar.Add(_actionFill);
            _actionLabel = MakeLabel("", 16, TextAnchor.MiddleCenter);
            _actionLabel.style.position = Position.Absolute; _actionLabel.style.left = 0; _actionLabel.style.right = 0; _actionLabel.style.top = Length.Percent(60);
            _root.Add(_actionBar); _root.Add(_actionLabel);
            _prompt = MakeLabel("", 18, TextAnchor.MiddleCenter);
            _prompt.style.position = Position.Absolute; _prompt.style.left = 0; _prompt.style.right = 0; _prompt.style.top = Length.Percent(66);
            _root.Add(_prompt);
            _damageArc = Box(160, 6, new Color(0.85f, 0.1f, 0.05f, 0f));
            _damageArc.style.position = Position.Absolute; _damageArc.style.left = Length.Percent(50); _damageArc.style.top = Length.Percent(50);
            _damageArc.style.marginLeft = -80;
            _root.Add(_damageArc);
            _overlay = MakeLabel("", 30, TextAnchor.MiddleCenter);
            _overlay.style.position = Position.Absolute; _overlay.style.left = 0; _overlay.style.right = 0; _overlay.style.top = Length.Percent(28);
            _overlay.style.whiteSpace = WhiteSpace.Normal;
            _root.Add(_overlay);
            BuildScope(host);
        }

        // ------------------------------------------------------------------ scope view (high magnification optics)
        VisualElement _scope;
        bool _scopeShown;
        /// <summary>Set every frame by the bootstrap: true while a high-magnification optic is fully aimed.</summary>
        public bool ScopeView { get; set; }

        void BuildScope(VisualElement host)
        {
            _scope = new VisualElement { pickingMode = PickingMode.Ignore };
            _scope.style.position = Position.Absolute;
            _scope.style.left = 0; _scope.style.right = 0; _scope.style.top = 0; _scope.style.bottom = 0;
            _scope.style.flexDirection = FlexDirection.Row;
            _scope.style.display = DisplayStyle.None;
            var lens = new VisualElement { pickingMode = PickingMode.Ignore };
            lens.style.height = Length.Percent(100);
            // square lens filling the screen height (aspect-ratio style is Unity 2023+; resize callback works everywhere)
            _scope.RegisterCallback<GeometryChangedEvent>(e => lens.style.width = e.newRect.height);
            lens.style.backgroundImage = new StyleBackground(ScopeTexture(512));
            var left = new VisualElement { pickingMode = PickingMode.Ignore }; left.style.flexGrow = 1; left.style.backgroundColor = Color.black;
            var right = new VisualElement { pickingMode = PickingMode.Ignore }; right.style.flexGrow = 1; right.style.backgroundColor = Color.black;
            _scope.Add(left); _scope.Add(lens); _scope.Add(right);
            host.Insert(0, _scope);   // under the HUD widgets (ammo, health stay readable)
        }

        /// <summary>Procedural optic: black housing with a soft edge, fine crosshair, mil-dots and thick outer posts.</summary>
        static Texture2D ScopeTexture(int n)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "ScopeReticle" };
            var px = new Color32[n * n];
            float c = (n - 1) * 0.5f, r = n * 0.48f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = x - c, dy = y - c, d = Mathf.Sqrt(dx * dx + dy * dy);
                    float edge = Mathf.Clamp01((d - r * 0.9f) / (r * 0.1f));       // vignette toward the tube wall
                    float a = d > r ? 1f : edge * edge * 0.92f;
                    float line = 0f;
                    float ax = Mathf.Abs(dx), ay = Mathf.Abs(dy);
                    if ((ax < 0.9f || ay < 0.9f) && d < r) line = 1f;                                  // fine crosshair
                    if (((ax < 3.2f && ay > r * 0.42f) || (ay < 3.2f && ax > r * 0.42f)) && d < r) line = 1f; // posts
                    for (int k = 1; k <= 4; k++)                                                   // mil dots
                    {
                        float m = k * r * 0.085f;
                        if ((ax < 2.2f && Mathf.Abs(ay - m) < 2.2f) || (ay < 2.2f && Mathf.Abs(ax - m) < 2.2f)) line = 1f;
                    }
                    a = Mathf.Max(a, line * 0.95f);
                    px[y * n + x] = new Color32(0, 0, 0, (byte)(a * 255f));
                }
            t.SetPixels32(px); t.Apply(false, true);
            return t;
        }

        void AddZone(VisualElement parent, BodyZone zone, float x, float y, float w, float h)
        {
            var v = Box(w, h, new Color(0.75f, 0.78f, 0.72f, 0.55f));
            v.style.position = Position.Absolute; v.style.left = x; v.style.top = y;
            parent.Add(v);
            _zones[(int)zone] = v;
        }

        void OnEvent(SimEvent e)
        {
            var view = _bridge.View;
            switch (e.Type)
            {
                case SimEventType.SoldierHit:
                    if (e.A == view.PlayerSoldier) { _damageAlpha = 1f; _damageYaw = Mathf.Atan2(-e.Direction.x, -e.Direction.z) * Mathf.Rad2Deg; }
                    break;
                case SimEventType.ControlTransferred:
                    if (e.A >= 0) ShowOverlay("KIA — control transferred\n" + RoleName(e.A), 3.5f);
                    else ShowOverlay("Your team has no soldiers left to command", 6f);
                    break;
                case SimEventType.MatchEnded:
                    bool won = (TeamId)e.A == view.Match.PlayerTeam;
                    ShowOverlay((won ? "VICTORY" : "DEFEAT") + $"\n{(int)(e.Value / 60f):00}:{(int)(e.Value % 60f):00}", 3600f);
                    break;
            }
        }

        string RoleName(int soldier)
        {
            var id = _bridge.View.Identity[soldier];
            return $"{id.Role} — squad {id.Squad % 25 + 1}";
        }

        void ShowOverlay(string text, float seconds) { _overlay.text = text; _overlayUntil = Time.time + seconds; }

        void Update()
        {
            if (_bridge == null) return;
            var view = _bridge.View;
            if (_scope != null && ScopeView != _scopeShown)
            {
                _scopeShown = ScopeView;
                _scope.style.display = ScopeView ? DisplayStyle.Flex : DisplayStyle.None;
                if (_dot != null) _dot.style.display = ScopeView ? DisplayStyle.None : DisplayStyle.Flex;
            }
            if (Time.time >= _overlayUntil) _overlay.text = string.Empty;

            // per frame: stamina + action progress + damage indicator
            var st = view.PlayerStamina;
            _staminaFill.style.width = 220f * Mathf.Clamp01(st.Current / 100f);
            _staminaFill.style.backgroundColor = st.Current < 22f ? new Color(0.9f, 0.45f, 0.3f, 0.95f) : new Color(0.85f, 0.85f, 0.7f, 0.9f);
            var c = view.PlayerCombat;
            bool acting = c.Action != ActionState.None && c.ActionDuration > 0f;
            _actionBar.style.display = acting ? DisplayStyle.Flex : DisplayStyle.None;
            _actionLabel.text = acting ? ActionName(c.Action) : string.Empty;
            if (acting) _actionFill.style.width = 200f * Mathf.Clamp01(c.ActionTimer / c.ActionDuration);
            _damageAlpha = Mathf.MoveTowards(_damageAlpha, 0f, Time.deltaTime * 0.8f);
            _damageArc.style.backgroundColor = new Color(0.85f, 0.1f, 0.05f, _damageAlpha * 0.8f);
            _damageArc.style.rotate = new Rotate(new Angle(_damageYaw - (Camera.main != null ? Camera.main.transform.eulerAngles.y : 0f), AngleUnit.Degree));
            _dot.style.display = c.Ads > 0.5f ? DisplayStyle.None : DisplayStyle.Flex;

            if (Time.time < _nextSlowUpdate) return;
            _nextSlowUpdate = Time.time + 0.1f;
            _blue.text = view.Blue.Alive.ToString();
            _red.text = view.Red.Alive.ToString();
            float t = view.Match.Ended != 0 ? view.Match.EndTime : view.CurrentTickTime;
            _clock.text = $"{(int)(t / 60f):00}:{(int)(t % 60f):00}";
            if (view.PlayerSoldier < 0) return;
            var w = _bridge.Session.World.Weapons[c.WeaponId];
            var def = c.WeaponId < Definitions.Length ? Definitions[c.WeaponId] : null;
            _weapon.text = (def != null ? def.DisplayName : w.Class.ToString()) + "  " + w.FireMode.ToString().ToUpperInvariant();
            _ammo.text = $"{c.Mag} / {c.Reserve}";
            var h = view.PlayerHealth;
            _state.text = StateName(h.State) + (h.BleedRate > 0.5f ? "  • BLEEDING" : string.Empty)
                          + $"   +{h.Bandages}  T{h.Tourniquets}  M{h.Morphine}";
            for (int z = 0; z < _zones.Length; z++)
            {
                var wd = view.PlayerWounds[z];
                float sev = Mathf.Clamp01(wd.Severity);
                bool bleeding = wd.Treatment == 0 && wd.Bleed > 0.4f;
                Color col = sev <= 0.01f ? new Color(0.75f, 0.78f, 0.72f, 0.55f)
                           : Color.Lerp(new Color(0.95f, 0.8f, 0.3f, 0.8f), new Color(0.85f, 0.1f, 0.05f, 0.95f), sev);
                if (bleeding && ((int)(Time.time * 3f) & 1) == 0) col.a *= 0.4f;
                if (wd.Treatment == 2) col = new Color(0.4f, 0.4f, 0.9f, 0.85f);
                _zones[z].style.backgroundColor = col;
            }
            _prompt.text = h.State == HealthState.Incapacitated
                ? (h.TreatedBy >= 0 ? "A teammate is treating you" : "Incapacitated — wait for a medic or tap USE to hand over command")
                : string.Empty;
        }

        static string StateName(HealthState s)
        {
            switch (s)
            {
                case HealthState.Healthy: return "HEALTHY";
                case HealthState.LightInjury: return "LIGHTLY WOUNDED";
                case HealthState.ModerateInjury: return "WOUNDED";
                case HealthState.SevereInjury: return "SEVERELY WOUNDED";
                case HealthState.Incapacitated: return "INCAPACITATED";
                case HealthState.UnderTreatment: return "UNDER TREATMENT";
                default: return "KIA";
            }
        }

        static string ActionName(ActionState a)
        {
            switch (a)
            {
                case ActionState.Reloading: return "Reloading";
                case ActionState.Bandaging: return "Applying bandage";
                case ActionState.Tourniquet: return "Applying tourniquet";
                case ActionState.Morphine: return "Morphine";
                case ActionState.TreatingOther: return "Treating teammate";
                case ActionState.UsingCrate: return "Resupplying";
                case ActionState.PickingUp: return "Picking up weapon";
                default: return string.Empty;
            }
        }
    }
}
