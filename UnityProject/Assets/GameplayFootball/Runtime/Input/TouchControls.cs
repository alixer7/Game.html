// On-screen controls for phones and tablets, as an IHIDevice with the gamepad's button functions.
//
//  * Left side: a floating analog stick that appears where the thumb lands. It reports its deflection (0..1) in the
//    analog mode (modern profile: a half pushed stick jogs, a full one runs, with sprint it sprints) and follows the
//    thumb when it is dragged further than the stick's reach, so a direction change never needs the thumb to travel
//    back across the centre. Any angle, no snapping to 8 directions.
//  * Right side: the action buttons (pass, shoot, lob, through ball; when defending press, team press, slide,
//    keeper) with the same functions as the gamepad's face buttons, plus sprint, dribble and switch player. A finger
//    stays on the button it pressed until it is lifted, so holding a button to charge a pass / shot never breaks
//    off when the thumb drifts.
//  * Every size is in millimetres (DeviceLayout), inside the safe area: on a 6.8" 19.5:9 phone (about 157 x 72 mm)
//    the main buttons are 15 mm wide, the stick 26 mm.
//
// Multi-touch through the Input System when active, the legacy input manager otherwise; the mouse acts as one finger
// (editor and desktop).

using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif
using BVector3 = GameplayFootball.Blunted.Vector3;

namespace GameplayFootball.Runtime
{
    public sealed class TouchHIDevice : IHIDevice
    {
        readonly bool[] pending = new bool[(int)e_ButtonFunction.e_ButtonFunction_Size];
        readonly bool[] state = new bool[(int)e_ButtonFunction.e_ButtonFunction_Size];
        readonly bool[] previous = new bool[(int)e_ButtonFunction.e_ButtonFunction_Size];
        BVector3 pendingDirection, direction;

        public TouchHIDevice()
        {
            deviceType = e_HIDeviceType.e_HIDeviceType_Gamepad;
            identifier = "touch";
        }

        /// <summary>Set by TouchControls every frame; taken over at the next Process (simulation step).</summary>
        public void SetPending(e_ButtonFunction b, bool down) { pending[(int)b] = down; }
        public void SetPendingDirection(BVector3 d) { pendingDirection = d; }

        public override void LoadConfig() { }
        public override void SaveConfig() { }
        public override void Process()
        {
            for (int i = 0; i < state.Length; i++) { previous[i] = state[i]; state[i] = pending[i]; }
            direction = pendingDirection;
        }
        public override bool GetButton(e_ButtonFunction buttonFunction) { return state[(int)buttonFunction]; }
        public override float GetButtonValue(e_ButtonFunction buttonFunction) { return state[(int)buttonFunction] ? 1.0f : 0.0f; }
        public override void SetButton(e_ButtonFunction buttonFunction, bool newState) { state[(int)buttonFunction] = newState; }
        public override bool GetPreviousButtonState(e_ButtonFunction buttonFunction) { return previous[(int)buttonFunction]; }
        public override BVector3 GetDirection() { return direction; }
    }

    public sealed class TouchControls
    {
        public readonly TouchHIDevice device = new TouchHIDevice();
        public bool visible;
        /// <summary>Whether our team has the ball (labels only; the controller decides by itself).</summary>
        public bool attacking = true;
        /// <summary>true: report the stick's deflection (modern profile); false: a normalized direction (the original
        /// expects digital-like input with a 0.75 dead zone).</summary>
        public bool analog = true;

        /// <summary>The stick right now (screen up = +y), deflection 0..1; for the on-pitch direction arrow.</summary>
        public Vector2 Stick { get; private set; }
        public bool StickActive => stickFinger != NoFinger;

        struct Finger { public int id; public Vector2 pos; } // pos: GUI pixels (top-left origin)

        sealed class Button
        {
            public string attack, defend;
            public e_ButtonFunction attackFunction, defendFunction;
            public Vector2 offsetMm; public float radiusMm;
            public Vector2 center; public float radius;   // pixels, after Layout
            public Color color;
            public bool down;
        }

        const int NoFinger = int.MinValue;
        const float StickReachMm = 13.0f;
        const float StickDeadZone = 0.1f;

        readonly List<Button> buttons = new List<Button>();
        readonly Dictionary<int, Button> fingerButton = new Dictionary<int, Button>();
        readonly HashSet<int> ignoredFingers = new HashSet<int>();
        readonly HashSet<int> seen = new HashSet<int>();
        int stickFinger = NoFinger;
        Vector2 stickCenter, stickPos;
        float pxPerMm = 4;
        Rect safe;

        public TouchControls()
        {
            // offsets in mm from the safe area's bottom-right corner; the most used buttons nearest to the thumb
            Add("PASS", "PRESS", e_ButtonFunction.e_ButtonFunction_ShortPass, e_ButtonFunction.e_ButtonFunction_Pressure, new Vector2(-30, -14), 7.5f, new Color(0.30f, 0.85f, 0.40f));
            Add("SHOOT", "TEAM\nPRESS", e_ButtonFunction.e_ButtonFunction_Shot, e_ButtonFunction.e_ButtonFunction_TeamPressure, new Vector2(-13, -27), 7.5f, new Color(0.95f, 0.35f, 0.30f));
            Add("LOB", "SLIDE", e_ButtonFunction.e_ButtonFunction_HighPass, e_ButtonFunction.e_ButtonFunction_Sliding, new Vector2(-12, -10), 6.2f, new Color(1.00f, 0.62f, 0.20f));
            Add("THROUGH", "KEEPER", e_ButtonFunction.e_ButtonFunction_LongPass, e_ButtonFunction.e_ButtonFunction_KeeperRush, new Vector2(-30, -32), 6.2f, new Color(1.00f, 0.85f, 0.25f));
            Add("SPRINT", "SPRINT", e_ButtonFunction.e_ButtonFunction_Sprint, e_ButtonFunction.e_ButtonFunction_Sprint, new Vector2(-48, -12), 7.0f, new Color(0.40f, 0.75f, 1.00f));
            Add("SKILL", "JOCKEY", e_ButtonFunction.e_ButtonFunction_Dribble, e_ButtonFunction.e_ButtonFunction_Dribble, new Vector2(-48, -29), 5.2f, new Color(0.75f, 0.75f, 0.80f));
            Add("SWITCH", "SWITCH", e_ButtonFunction.e_ButtonFunction_Switch, e_ButtonFunction.e_ButtonFunction_Switch, new Vector2(-13, -44), 5.2f, new Color(0.75f, 0.75f, 0.80f));
        }

        void Add(string attack, string defend, e_ButtonFunction a, e_ButtonFunction d, Vector2 offsetMm, float radiusMm, Color color)
        {
            buttons.Add(new Button { attack = attack, defend = defend, attackFunction = a, defendFunction = d, offsetMm = offsetMm, radiusMm = radiusMm, color = color });
        }

        void Layout()
        {
            safe = DeviceLayout.SafeAreaGui;
            pxPerMm = DeviceLayout.PxPerMm;
            // very small screens: shrink the cluster so it still fits (it is ~57 x 51 mm)
            float fit = Mathf.Min(1.0f, (safe.height / pxPerMm) / 62.0f, (safe.width / pxPerMm) / 130.0f);
            float k = pxPerMm * fit;
            Vector2 corner = new Vector2(safe.xMax - 2.0f * k, safe.yMax - 2.0f * k);
            foreach (Button b in buttons)
            {
                b.center = corner + b.offsetMm * k;
                b.radius = b.radiusMm * k;
            }
        }

        /// <summary>The stick may start here: the left part of the screen below the scoreboard.</summary>
        bool InStickZone(Vector2 p)
        {
            return p.x < safe.x + safe.width * 0.5f && p.y > safe.y + safe.height * 0.2f;
        }

        static void ReadFingers(List<Finger> fingers)
        {
            fingers.Clear();
            float h = Screen.height;
#if ENABLE_INPUT_SYSTEM
            Touchscreen touchscreen = Touchscreen.current;
            if (touchscreen != null)
            {
                foreach (var t in touchscreen.touches)
                {
                    if (!t.isInProgress) continue;
                    Vector2 p = t.position.ReadValue();
                    fingers.Add(new Finger { id = t.touchId.ReadValue(), pos = new Vector2(p.x, h - p.y) });
                }
            }
            Mouse mouse = Mouse.current;
            if (fingers.Count == 0 && mouse != null && mouse.leftButton.isPressed)
            {
                Vector2 p = mouse.position.ReadValue();
                fingers.Add(new Finger { id = -100, pos = new Vector2(p.x, h - p.y) });
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch t = Input.GetTouch(i);
                if (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled) continue;
                fingers.Add(new Finger { id = t.fingerId, pos = new Vector2(t.position.x, h - t.position.y) });
            }
            if (fingers.Count == 0 && Input.GetMouseButton(0))
            {
                Vector2 p = Input.mousePosition;
                fingers.Add(new Finger { id = -100, pos = new Vector2(p.x, h - p.y) });
            }
#endif
        }

        readonly List<Finger> fingers = new List<Finger>();

        /// <summary>Reads the fingers (every rendered frame).</summary>
        public void Update()
        {
            if (!visible) { Release(); return; }
            Layout();
            ReadFingers(fingers);

            seen.Clear();
            bool stickAlive = false;
            foreach (Finger f in fingers)
            {
                seen.Add(f.id);
                if (f.id == stickFinger) { stickAlive = true; stickPos = f.pos; continue; }
                if (fingerButton.ContainsKey(f.id) || ignoredFingers.Contains(f.id)) continue;

                // a new finger: the nearest button within reach, else the stick, else nothing
                Button best = null;
                float bestDistance = float.MaxValue;
                foreach (Button b in buttons)
                {
                    float d = (f.pos - b.center).magnitude;
                    if (d <= b.radius * 1.3f && d / b.radius < bestDistance) { best = b; bestDistance = d / b.radius; }
                }
                if (best != null) fingerButton[f.id] = best;
                else if (stickFinger == NoFinger && InStickZone(f.pos))
                {
                    stickFinger = f.id; stickCenter = f.pos; stickPos = f.pos; stickAlive = true;
                }
                else ignoredFingers.Add(f.id);
            }
            if (!stickAlive) stickFinger = NoFinger;
            RemoveLifted(fingerButton);
            ignoredFingers.RemoveWhere(id => !seen.Contains(id));

            // stick
            Vector2 stick = Vector2.zero;
            if (stickFinger != NoFinger)
            {
                float reach = StickReachMm * pxPerMm;
                Vector2 d = stickPos - stickCenter;
                if (d.magnitude > reach) { stickCenter = stickPos - d.normalized * reach; d = d.normalized * reach; } // the base follows the thumb
                stick = new Vector2(d.x, -d.y) / reach; // screen up = pitch +y
                if (stick.magnitude < StickDeadZone) stick = Vector2.zero;
            }
            Stick = stick;
            BVector3 dir = new BVector3(0);
            if (stick.sqrMagnitude > 0)
            {
                dir = new BVector3(stick.x, stick.y, 0);
                if (!analog) dir = dir.GetNormalized(0);
            }
            device.SetPendingDirection(dir);

            // buttons
            foreach (Button b in buttons) b.down = false;
            foreach (KeyValuePair<int, Button> kv in fingerButton) kv.Value.down = true;
            for (int i = 0; i < (int)e_ButtonFunction.e_ButtonFunction_Size; i++) device.SetPending((e_ButtonFunction)i, false);
            foreach (Button b in buttons)
            {
                if (!b.down) continue;
                // both meanings are the same physical button on a gamepad: the controller picks by context
                device.SetPending(b.attackFunction, true);
                device.SetPending(b.defendFunction, true);
            }
        }

        readonly List<int> lifted = new List<int>();
        void RemoveLifted(Dictionary<int, Button> map)
        {
            lifted.Clear();
            foreach (int id in map.Keys) if (!seen.Contains(id)) lifted.Add(id);
            foreach (int id in lifted) map.Remove(id);
        }

        void Release()
        {
            stickFinger = NoFinger;
            Stick = Vector2.zero;
            fingerButton.Clear();
            ignoredFingers.Clear();
            device.SetPendingDirection(new BVector3(0));
            for (int i = 0; i < (int)e_ButtonFunction.e_ButtonFunction_Size; i++) device.SetPending((e_ButtonFunction)i, false);
        }

        GUIStyle label;

        /// <summary>Draws the controls (call from OnGUI with an identity GUI matrix: pixels).</summary>
        public void Draw()
        {
            if (!visible) return;
            if (label == null)
            {
                label = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, wordWrap = false };
                label.normal.textColor = Color.white;
            }
            Layout();
            Color old = GUI.color;

            // stick
            float reach = StickReachMm * pxPerMm;
            float knob = 6.5f * pxPerMm;
            Vector2 center = stickFinger != NoFinger ? stickCenter : new Vector2(safe.x + 26 * pxPerMm, safe.yMax - 24 * pxPerMm);
            Vector2 knobPos = stickFinger != NoFinger ? stickCenter + Vector2.ClampMagnitude(stickPos - stickCenter, reach) : center;
            float alpha = stickFinger != NoFinger ? 1.0f : 0.45f;
            GUI.color = new Color(0, 0, 0, 0.22f * alpha);
            GUI.DrawTexture(new Rect(center.x - reach - knob * 0.3f, center.y - reach - knob * 0.3f, 2 * reach + knob * 0.6f, 2 * reach + knob * 0.6f), UiTextures.Disc);
            GUI.color = new Color(1, 1, 1, 0.35f * alpha);
            GUI.DrawTexture(new Rect(center.x - reach, center.y - reach, 2 * reach, 2 * reach), UiTextures.Ring);
            GUI.color = new Color(1, 1, 1, 0.75f * alpha);
            GUI.DrawTexture(new Rect(knobPos.x - knob, knobPos.y - knob, 2 * knob, 2 * knob), UiTextures.Disc);

            // buttons
            foreach (Button b in buttons)
            {
                float r = b.radius * (b.down ? 0.93f : 1.0f);
                Rect rect = new Rect(b.center.x - r, b.center.y - r, 2 * r, 2 * r);
                GUI.color = b.down ? new Color(b.color.r * 0.55f, b.color.g * 0.55f, b.color.b * 0.55f, 0.85f) : new Color(0.02f, 0.03f, 0.05f, 0.32f);
                GUI.DrawTexture(rect, UiTextures.Disc);
                GUI.color = new Color(b.color.r, b.color.g, b.color.b, b.down ? 1.0f : 0.9f);
                GUI.DrawTexture(rect, UiTextures.Ring);
                GUI.color = Color.white;
                string text = attacking ? b.attack : b.defend;
                float fontMm = text.Contains("\n") ? 1.8f : text.Length > 6 ? 1.9f : 2.3f;
                label.fontSize = Mathf.Max(8, Mathf.RoundToInt(fontMm * pxPerMm * Mathf.Min(1.0f, b.radiusMm / 6.2f)));
                GUI.Label(rect, text, label);
            }
            GUI.color = old;
        }
    }
}
