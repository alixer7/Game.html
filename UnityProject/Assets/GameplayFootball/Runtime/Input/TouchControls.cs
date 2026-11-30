// On-screen controls for phones and tablets, as an IHIDevice with the gamepad's button functions:
//  * left half: a floating stick (appears where the thumb lands),
//  * right: the four face buttons (A bottom, B right, X left, Y top) whose meaning depends on possession exactly
//    like the gamepad's (pass / lob / shoot / through ball; when defending press / slide / team press / keeper),
//    plus sprint, dribble and switch player.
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

        struct Finger { public int id; public Vector2 pos; } // pos: GUI space (top-left origin)

        sealed class Button
        {
            public string attack, defend;
            public e_ButtonFunction attackFunction, defendFunction;
            public Vector2 center; public float radius;
            public Color color;
            public bool down;
        }

        readonly List<Button> buttons = new List<Button>();
        int stickFinger = -1;
        Vector2 stickCenter, stickPos;
        float scale = 1;

        public TouchControls()
        {
            // same functions as the gamepad's default mapping (HIDGamepad::LoadConfig)
            buttons.Add(new Button { attack = "PASS", defend = "PRESS", attackFunction = e_ButtonFunction.e_ButtonFunction_ShortPass, defendFunction = e_ButtonFunction.e_ButtonFunction_Pressure, color = new Color(0.25f, 0.75f, 0.3f) });
            buttons.Add(new Button { attack = "LOB", defend = "SLIDE", attackFunction = e_ButtonFunction.e_ButtonFunction_HighPass, defendFunction = e_ButtonFunction.e_ButtonFunction_Sliding, color = new Color(0.85f, 0.3f, 0.25f) });
            buttons.Add(new Button { attack = "SHOOT", defend = "TEAM\nPRESS", attackFunction = e_ButtonFunction.e_ButtonFunction_Shot, defendFunction = e_ButtonFunction.e_ButtonFunction_TeamPressure, color = new Color(0.25f, 0.45f, 0.9f) });
            buttons.Add(new Button { attack = "THROUGH", defend = "KEEPER", attackFunction = e_ButtonFunction.e_ButtonFunction_LongPass, defendFunction = e_ButtonFunction.e_ButtonFunction_KeeperRush, color = new Color(0.9f, 0.75f, 0.2f) });
            buttons.Add(new Button { attack = "SPRINT", defend = "SPRINT", attackFunction = e_ButtonFunction.e_ButtonFunction_Sprint, defendFunction = e_ButtonFunction.e_ButtonFunction_Sprint, color = new Color(0.6f, 0.6f, 0.65f) });
            buttons.Add(new Button { attack = "DRIBBLE", defend = "DRIBBLE", attackFunction = e_ButtonFunction.e_ButtonFunction_Dribble, defendFunction = e_ButtonFunction.e_ButtonFunction_Dribble, color = new Color(0.5f, 0.5f, 0.55f) });
            buttons.Add(new Button { attack = "SWITCH", defend = "SWITCH", attackFunction = e_ButtonFunction.e_ButtonFunction_Switch, defendFunction = e_ButtonFunction.e_ButtonFunction_Switch, color = new Color(0.5f, 0.5f, 0.55f) });
        }

        void Layout()
        {
            scale = Mathf.Max(0.6f, Screen.dpi > 0 ? Screen.dpi / 160.0f : Screen.height / 720.0f);
            float r = 38 * scale;
            float w = Screen.width, h = Screen.height;
            Vector2 diamond = new Vector2(w - 150 * scale, h - 150 * scale);
            buttons[0].center = diamond + new Vector2(0, 62 * scale); buttons[0].radius = r;        // A
            buttons[1].center = diamond + new Vector2(62 * scale, 0); buttons[1].radius = r;        // B
            buttons[2].center = diamond + new Vector2(-62 * scale, 0); buttons[2].radius = r;       // X
            buttons[3].center = diamond + new Vector2(0, -62 * scale); buttons[3].radius = r;       // Y
            buttons[4].center = diamond + new Vector2(-150 * scale, 75 * scale); buttons[4].radius = r * 1.05f; // sprint
            buttons[5].center = diamond + new Vector2(-150 * scale, -20 * scale); buttons[5].radius = r * 0.8f; // dribble
            buttons[6].center = diamond + new Vector2(10 * scale, -170 * scale); buttons[6].radius = r * 0.8f;  // switch
        }

        static List<Finger> ReadFingers()
        {
            var fingers = new List<Finger>();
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
            return fingers;
        }

        /// <summary>Reads the fingers (every rendered frame).</summary>
        public void Update()
        {
            if (!visible) { Release(); return; }
            Layout();
            List<Finger> fingers = ReadFingers();

            foreach (Button b in buttons) b.down = false;
            bool stickAlive = false;
            foreach (Finger f in fingers)
            {
                if (f.id == stickFinger) { stickAlive = true; stickPos = f.pos; continue; }
                bool onButton = false;
                foreach (Button b in buttons)
                {
                    if ((f.pos - b.center).magnitude <= b.radius * 1.15f) { b.down = true; onButton = true; }
                }
                if (!onButton && stickFinger == -1 && f.pos.x < Screen.width * 0.5f)
                {
                    stickFinger = f.id; stickCenter = f.pos; stickPos = f.pos; stickAlive = true;
                }
            }
            if (!stickAlive) stickFinger = -1;

            BVector3 dir = new BVector3(0);
            if (stickFinger != -1)
            {
                Vector2 d = (stickPos - stickCenter) / (60 * scale);
                if (d.magnitude > 1) { stickCenter = stickPos - d.normalized * 60 * scale; d = d.normalized; }
                if (d.magnitude > 0.2f) dir = new BVector3(d.x, -d.y, 0).GetNormalized(0); // screen up = pitch +y
            }
            device.SetPendingDirection(dir);

            for (int i = 0; i < (int)e_ButtonFunction.e_ButtonFunction_Size; i++) device.SetPending((e_ButtonFunction)i, false);
            foreach (Button b in buttons)
            {
                if (!b.down) continue;
                // both meanings are the same physical button on a gamepad: the controller picks by context
                device.SetPending(b.attackFunction, true);
                device.SetPending(b.defendFunction, true);
            }
        }

        void Release()
        {
            stickFinger = -1;
            device.SetPendingDirection(new BVector3(0));
            for (int i = 0; i < (int)e_ButtonFunction.e_ButtonFunction_Size; i++) device.SetPending((e_ButtonFunction)i, false);
        }

        static Texture2D circle;

        static Texture2D Circle()
        {
            if (circle != null) return circle;
            const int n = 128;
            circle = new Texture2D(n, n, TextureFormat.RGBA32, false);
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float d = new Vector2(x - n / 2 + 0.5f, y - n / 2 + 0.5f).magnitude / (n / 2);
                    float a = Mathf.Clamp01((1 - d) * n / 4);
                    circle.SetPixel(x, y, new Color(1, 1, 1, a));
                }
            }
            circle.Apply();
            return circle;
        }

        /// <summary>Draws the controls (call from OnGUI, unscaled GUI matrix).</summary>
        public void Draw()
        {
            if (!visible) return;
            Texture2D tex = Circle();
            var label = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = Mathf.RoundToInt(13 * scale) };
            label.normal.textColor = Color.white;

            if (stickFinger != -1)
            {
                GUI.color = new Color(1, 1, 1, 0.18f);
                GUI.DrawTexture(new Rect(stickCenter.x - 60 * scale, stickCenter.y - 60 * scale, 120 * scale, 120 * scale), tex);
                GUI.color = new Color(1, 1, 1, 0.55f);
                GUI.DrawTexture(new Rect(stickPos.x - 26 * scale, stickPos.y - 26 * scale, 52 * scale, 52 * scale), tex);
            }
            else
            {
                GUI.color = new Color(1, 1, 1, 0.08f);
                float r = 60 * scale;
                GUI.DrawTexture(new Rect(110 * scale - r, Screen.height - 130 * scale - r, 2 * r, 2 * r), tex);
            }

            foreach (Button b in buttons)
            {
                Color c = b.color;
                c.a = b.down ? 0.85f : 0.45f;
                GUI.color = c;
                GUI.DrawTexture(new Rect(b.center.x - b.radius, b.center.y - b.radius, 2 * b.radius, 2 * b.radius), tex);
                GUI.color = Color.white;
                GUI.Label(new Rect(b.center.x - b.radius, b.center.y - b.radius, 2 * b.radius, 2 * b.radius), attacking ? b.attack : b.defend, label);
            }
            GUI.color = Color.white;
        }
    }
}
