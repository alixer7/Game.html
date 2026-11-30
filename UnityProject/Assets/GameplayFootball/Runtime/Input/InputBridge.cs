// Unity input -> the original input layer.
//
//  * Keyboard: the key states go into UserEventManager under their SDL 1.2 key symbols (the original's
//    "input_keyboard_N" configuration and defaults: arrows move, S/A/D/W = short pass / high pass / shot / long pass
//    (pressure / sliding / team pressure / keeper rush when defending), E sprint, C dribble, Q switch player).
//  * Gamepads: buttons and axes go into UserEventManager in the SDL joystick numbering the original's default
//    mapping expects (Xbox layout: A=0 B=1 X=2 Y=3 LB=4 RB=5 Back=6 Start=7; axis 0/1 = left stick, axis 2 =
//    triggers: LT positive, RT negative), read by HIDGamepad.
//  * Touch: TouchControls (an IHIDevice).
// MergedHIDevice combines them into one device, so one person = one human gamer whatever they use.
//
// Uses the Input System package when it is active (ENABLE_INPUT_SYSTEM), the legacy input manager otherwise.

using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif
using BVector3 = GameplayFootball.Blunted.Vector3;

namespace GameplayFootball.Runtime
{
    public static class InputBridge
    {
        // SDL 1.2 key symbols the game can be configured with (UnityEngine.KeyCode has the same numbers)
        static readonly int[] sdlKeys = BuildKeyList();

        static int[] BuildKeyList()
        {
            var keys = new List<int> { 8, 9, 13, 27, 32 };                          // backspace, tab, return, escape, space
            for (int k = 48; k <= 57; k++) keys.Add(k);                              // 0-9
            for (int k = 97; k <= 122; k++) keys.Add(k);                             // a-z
            for (int k = 273; k <= 276; k++) keys.Add(k);                            // up, down, right, left
            for (int k = 282; k <= 293; k++) keys.Add(k);                            // F1-F12
            for (int k = 303; k <= 308; k++) keys.Add(k);                            // shift, ctrl, alt (right/left)
            return keys.ToArray();
        }

#if ENABLE_INPUT_SYSTEM
        static Key ToKey(int sdl)
        {
            if (sdl >= 97 && sdl <= 122) return Key.A + (sdl - 97);
            if (sdl >= 49 && sdl <= 57) return Key.Digit1 + (sdl - 49);
            if (sdl >= 282 && sdl <= 293) return Key.F1 + (sdl - 282);
            switch (sdl)
            {
                case 48: return Key.Digit0;
                case 8: return Key.Backspace;
                case 9: return Key.Tab;
                case 13: return Key.Enter;
                case 27: return Key.Escape;
                case 32: return Key.Space;
                case 273: return Key.UpArrow;
                case 274: return Key.DownArrow;
                case 275: return Key.RightArrow;
                case 276: return Key.LeftArrow;
                case 303: return Key.RightShift;
                case 304: return Key.LeftShift;
                case 305: return Key.RightCtrl;
                case 306: return Key.LeftCtrl;
                case 307: return Key.RightAlt;
                case 308: return Key.LeftAlt;
                default: return Key.None;
            }
        }
#endif

        /// <summary>Copies the current keyboard and gamepad state into UserEventManager (once per rendered frame).</summary>
        public static void Poll()
        {
            UserEventManager events = UserEventManager.GetInstance();
#if ENABLE_INPUT_SYSTEM
            Keyboard keyboard = Keyboard.current;
            foreach (int sdl in sdlKeys)
            {
                Key key = ToKey(sdl);
                bool pressed = keyboard != null && key != Key.None && keyboard[key].isPressed;
                events.SetKeyboardState(sdl, pressed);
            }

            var names = new List<string>();
            int index = 0;
            foreach (Gamepad pad in Gamepad.all)
            {
                if (index >= UserEventManager._JOYSTICK_MAX) break;
                names.Add(pad.displayName ?? "gamepad");
                events.SetJoyButtonState(index, 0, pad.buttonSouth.isPressed);
                events.SetJoyButtonState(index, 1, pad.buttonEast.isPressed);
                events.SetJoyButtonState(index, 2, pad.buttonWest.isPressed);
                events.SetJoyButtonState(index, 3, pad.buttonNorth.isPressed);
                events.SetJoyButtonState(index, 4, pad.leftShoulder.isPressed);
                events.SetJoyButtonState(index, 5, pad.rightShoulder.isPressed);
                events.SetJoyButtonState(index, 6, pad.selectButton.isPressed);
                events.SetJoyButtonState(index, 7, pad.startButton.isPressed);
                Vector2 stick = pad.leftStick.ReadValue() + pad.dpad.ReadValue();
                stick = Vector2.ClampMagnitude(stick, 1.0f);
                events.SetJoystickAxisRaw(index, 0, stick.x * 32767.0f);
                events.SetJoystickAxisRaw(index, 1, -stick.y * 32767.0f);
                events.SetJoystickAxisRaw(index, 2, (pad.leftTrigger.ReadValue() - pad.rightTrigger.ReadValue()) * 32767.0f);
                index++;
            }
            events.SetJoysticks(names.ToArray());
#elif ENABLE_LEGACY_INPUT_MANAGER
            foreach (int sdl in sdlKeys) events.SetKeyboardState(sdl, Input.GetKey((KeyCode)sdl));

            string[] joysticks = Input.GetJoystickNames();
            int count = Mathf.Min(joysticks.Length, UserEventManager._JOYSTICK_MAX);
            for (int j = 0; j < count; j++)
            {
                for (int b = 0; b < 8; b++)
                {
                    events.SetJoyButtonState(j, b, Input.GetKey((KeyCode)((int)KeyCode.Joystick1Button0 + j * 20 + b)));
                }
            }
            // the legacy input manager has no per-pad axes without project setup: the first pad's stick through the
            // default "Horizontal" / "Vertical" axes (which also follow the keyboard)
            if (count > 0)
            {
                events.SetJoystickAxisRaw(0, 0, Input.GetAxisRaw("Horizontal") * 32767.0f);
                events.SetJoystickAxisRaw(0, 1, -Input.GetAxisRaw("Vertical") * 32767.0f);
            }
            events.SetJoysticks(joysticks);
#endif
        }
    }

    /// <summary>
    /// Several devices acting as one (keyboard + gamepads + touch): a button is down when it is down on any device;
    /// the direction comes from the device that was used last. Reports the type of that device (the original treats
    /// keyboard shots differently: full auto direction).
    /// </summary>
    public sealed class MergedHIDevice : IHIDevice
    {
        readonly List<IHIDevice> sources;
        readonly bool[] state = new bool[(int)e_ButtonFunction.e_ButtonFunction_Size];
        readonly bool[] previous = new bool[(int)e_ButtonFunction.e_ButtonFunction_Size];
        BVector3 direction;
        IHIDevice lastUsed;

        public MergedHIDevice(List<IHIDevice> sources)
        {
            this.sources = sources;
            deviceType = e_HIDeviceType.e_HIDeviceType_Gamepad;
            identifier = "merged";
            lastUsed = sources.Count > 0 ? sources[0] : null;
        }

        public override void LoadConfig() { foreach (IHIDevice s in sources) s.LoadConfig(); }
        public override void SaveConfig() { foreach (IHIDevice s in sources) s.SaveConfig(); }

        public override void Process()
        {
            foreach (IHIDevice s in sources) s.Process();
            for (int i = 0; i < state.Length; i++)
            {
                previous[i] = state[i];
                bool down = false;
                foreach (IHIDevice s in sources)
                {
                    if (s.GetButton((e_ButtonFunction)i))
                    {
                        down = true;
                        if (!s.GetPreviousButtonState((e_ButtonFunction)i)) lastUsed = s;
                    }
                }
                state[i] = down;
            }
            direction = new BVector3(0);
            foreach (IHIDevice s in sources)
            {
                BVector3 d = s.GetDirection();
                if (d.GetLength() > 0.0f)
                {
                    if (direction.GetLength() == 0.0f || s == lastUsed) direction = d;
                    if (lastUsed == null || lastUsed.GetDirection().GetLength() == 0.0f) lastUsed = s;
                }
            }
            if (lastUsed != null) deviceType = lastUsed.GetDeviceType();
        }

        public override bool GetButton(e_ButtonFunction buttonFunction) { return state[(int)buttonFunction]; }
        public override float GetButtonValue(e_ButtonFunction buttonFunction) { return state[(int)buttonFunction] ? 1.0f : 0.0f; }
        public override void SetButton(e_ButtonFunction buttonFunction, bool newState) { state[(int)buttonFunction] = newState; }
        public override bool GetPreviousButtonState(e_ButtonFunction buttonFunction) { return previous[(int)buttonFunction]; }
        public override BVector3 GetDirection() { return direction; }
    }
}
