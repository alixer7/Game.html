// Port of Blunted2 src/managers/usereventmanager.{hpp,cpp}: the raw input state (keys, joystick buttons and axes).
// Original: written by bastiaan konings schuiling 2008 - 2014, public domain.
//
// SDL fed this from its event queue; the Unity input layer (Runtime/Input) feeds it instead, with the same SDL 1.2
// key symbols (UnityEngine.KeyCode uses the same numbers) and raw axis values (-32768 .. 32767). The axis
// normalisation and calibration are the original's, so the stored gamepad configuration keeps its meaning.

using System;

namespace GameplayFootball
{
    public sealed class UserEventManager
    {
        public const int _JOYSTICK_MAX = 8;
        public const int _JOYSTICK_MAXBUTTONS = 32;
        public const int _JOYSTICK_MAXAXES = 8;
        public const int SDLK_LAST = 323;

        static UserEventManager instance;
        public static UserEventManager GetInstance() { return instance ?? (instance = new UserEventManager()); }

        struct KeyPress { public bool pressed; public ulong pressTime_ms; }

        readonly object keyPressedMutex = new object();
        readonly object joyButtonPressedMutex = new object();

        readonly KeyPress[] keyPressed = new KeyPress[SDLK_LAST];
        ulong lastKeyTime_ms;
        readonly bool[,] joyButtonPressed = new bool[_JOYSTICK_MAX, _JOYSTICK_MAXBUTTONS];
        readonly float[,] joyAxis = new float[_JOYSTICK_MAX, _JOYSTICK_MAXAXES];
        readonly float[,,] joyAxisCalibration = new float[_JOYSTICK_MAX, _JOYSTICK_MAXAXES, 3]; // min, max, rest
        readonly string[] joystickNames = new string[_JOYSTICK_MAX];
        int joystickCount;

        /// <summary>Wall clock used for key press times (EnvironmentManager::GetTime_ms).</summary>
        public Func<ulong> timeSource = () => (ulong)clock.ElapsedMilliseconds;
        static readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();

        public UserEventManager()
        {
            lastKeyTime_ms = 0;
            for (int j = 0; j < _JOYSTICK_MAX; j++)
            {
                for (int i = 0; i < _JOYSTICK_MAXAXES; i++)
                {
                    joyAxis[j, i] = 0.0f;
                    joyAxisCalibration[j, i, 0] = -32768.0f;
                    joyAxisCalibration[j, i, 1] = 32767.0f;
                    joyAxisCalibration[j, i, 2] = 0.0f;
                }
            }
        }

        // ----- feeding (SDL event handling in the original) -----

        public void SetJoysticks(string[] names)
        {
            joystickCount = Math.Min(names.Length, _JOYSTICK_MAX);
            for (int i = 0; i < _JOYSTICK_MAX; i++) joystickNames[i] = i < joystickCount ? names[i] : null;
        }

        public int GetJoystickCount() { return joystickCount; }
        public string GetJoystickName(int joyID) { return joystickNames[joyID] ?? ""; }

        public void SetJoystickAxisRaw(int joyID, int axisID, float value)
        {
            lock (joyButtonPressedMutex) joyAxis[joyID, axisID] = value;
        }

        // ----- original API -----

        public bool GetKeyboardState(int key)
        {
            if (key < 0 || key >= SDLK_LAST) return false;
            lock (keyPressedMutex) return keyPressed[key].pressed;
        }

        public void SetKeyboardState(int key, bool newState)
        {
            if (key < 0 || key >= SDLK_LAST) return;
            lock (keyPressedMutex)
            {
                if (newState && !keyPressed[key].pressed)
                {
                    keyPressed[key].pressTime_ms = timeSource();
                    lastKeyTime_ms = keyPressed[key].pressTime_ms;
                }
                keyPressed[key].pressed = newState;
            }
        }

        public ulong GetLastKeyPressDiff_ms()
        {
            lock (keyPressedMutex) return timeSource() - lastKeyTime_ms;
        }

        public ulong GetLastKeyPressDiff_ms(int key)
        {
            lock (keyPressedMutex) return timeSource() - keyPressed[key].pressTime_ms;
        }

        public bool GetJoyButtonState(int joyID, int sdlJoyButtonID)
        {
            lock (joyButtonPressedMutex) return joyButtonPressed[joyID, sdlJoyButtonID];
        }

        public void SetJoyButtonState(int joyID, int sdlJoyButtonID, bool newState)
        {
            lock (joyButtonPressedMutex) joyButtonPressed[joyID, sdlJoyButtonID] = newState;
        }

        public float GetJoystickAxis(int joyID, int axisID, bool deadzone)
        {
            lock (joyButtonPressedMutex)
            {
                float min = joyAxisCalibration[joyID, axisID, 0];
                float max = joyAxisCalibration[joyID, axisID, 1];
                float rest = joyAxisCalibration[joyID, axisID, 2];

                float value = joyAxis[joyID, axisID];

                if (value < min) value = min;
                if (value > max) value = max;
                float scale = max - min;
                if (scale == 0.0) scale = (float)0.01; // avoid division by zero, axis would be defunct though if scale evaluates to 0

                // bring value in range 0 .. 1
                value -= min;
                value /= scale;

                // bring rest in range 0 .. 1
                rest -= min;
                rest /= scale;

                // deadzone
                if (deadzone)
                    if (Math.Abs(rest - value) < 0.1) value = rest;

                if (value < rest)
                {
                    // bring value in range 0 .. -1
                    value /= rest;
                    value = (float)(value - 1.0);
                }
                else if (value > rest)
                {
                    // bring value in range 0 .. 1
                    scale = (float)(1.0 - rest);
                    value -= rest;
                    value /= scale;
                }
                else
                { // value == rest
                    value = 0.0f;
                }

                return value;
            }
        }

        public float GetJoystickAxisRaw(int joyID, int axisID)
        {
            lock (joyButtonPressedMutex) return joyAxis[joyID, axisID];
        }

        public float GetJoystickAxisCalibrationMin(int joyID, int axisID) { lock (joyButtonPressedMutex) return joyAxisCalibration[joyID, axisID, 0]; }
        public float GetJoystickAxisCalibrationMax(int joyID, int axisID) { lock (joyButtonPressedMutex) return joyAxisCalibration[joyID, axisID, 1]; }
        public float GetJoystickAxisCalibrationRest(int joyID, int axisID) { lock (joyButtonPressedMutex) return joyAxisCalibration[joyID, axisID, 2]; }

        public void SetJoystickAxisCalibration(int joyID, int axisID, float min, float max, float rest)
        {
            lock (joyButtonPressedMutex)
            {
                joyAxisCalibration[joyID, axisID, 0] = min;
                joyAxisCalibration[joyID, axisID, 1] = max;
                joyAxisCalibration[joyID, axisID, 2] = rest;

                // rest has to be within min/max range
                if (joyAxisCalibration[joyID, axisID, 2] < joyAxisCalibration[joyID, axisID, 0]) joyAxisCalibration[joyID, axisID, 2] = joyAxisCalibration[joyID, axisID, 0];
                if (joyAxisCalibration[joyID, axisID, 2] > joyAxisCalibration[joyID, axisID, 1]) joyAxisCalibration[joyID, axisID, 2] = joyAxisCalibration[joyID, axisID, 1];
                joyAxis[joyID, axisID] = rest;
            }
        }
    }
}
