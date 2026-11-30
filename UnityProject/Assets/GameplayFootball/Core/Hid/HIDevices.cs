// Port of src/hid/ihidevice.hpp, keyboard.{hpp,cpp}, gamepad.{hpp,cpp}: button functions mapped onto devices.
// Original: written by bastiaan konings schuiling 2008 - 2015, public domain.
//
// Key mappings are SDL 1.2 key symbols, stored in the configuration under the original names ("input_keyboard_N",
// "input_gamepad_<identifier>_..."). The touch controls of the Android version are another IHIDevice (Runtime).

using GameplayFootball.Blunted;
using static GameplayFootball.GameDefines;

namespace GameplayFootball
{
    public enum e_HIDeviceType
    {
        e_HIDeviceType_Keyboard,
        e_HIDeviceType_Gamepad
    }

    public enum e_ButtonFunction
    {
        e_ButtonFunction_Up,
        e_ButtonFunction_Right,
        e_ButtonFunction_Down,
        e_ButtonFunction_Left,
        e_ButtonFunction_LongPass,
        e_ButtonFunction_HighPass,
        e_ButtonFunction_ShortPass,
        e_ButtonFunction_Shot,
        e_ButtonFunction_KeeperRush,
        e_ButtonFunction_Sliding,
        e_ButtonFunction_Pressure,
        e_ButtonFunction_TeamPressure,
        e_ButtonFunction_Switch,
        e_ButtonFunction_Special,
        e_ButtonFunction_Sprint,
        e_ButtonFunction_Dribble,
        e_ButtonFunction_Select,
        e_ButtonFunction_Start,
        e_ButtonFunction_Size
    }

    public enum e_ControllerButton
    {
        e_ControllerButton_Up,
        e_ControllerButton_Right,
        e_ControllerButton_Down,
        e_ControllerButton_Left,
        e_ControllerButton_Y,
        e_ControllerButton_B,
        e_ControllerButton_A,
        e_ControllerButton_X,
        e_ControllerButton_L1,
        e_ControllerButton_L2,
        e_ControllerButton_R1,
        e_ControllerButton_R2,
        e_ControllerButton_Select,
        e_ControllerButton_Start,
        e_ControllerButton_Size
    }

    public abstract class IHIDevice
    {
        protected e_HIDeviceType deviceType;
        protected string identifier = "";
        protected readonly object mutex = new object();

        public abstract void LoadConfig();
        public abstract void SaveConfig();

        public abstract void Process();

        public abstract bool GetButton(e_ButtonFunction buttonFunction);
        public abstract float GetButtonValue(e_ButtonFunction buttonFunction); // for analog support
        public abstract void SetButton(e_ButtonFunction buttonFunction, bool state);
        public abstract bool GetPreviousButtonState(e_ButtonFunction buttonFunction);
        public abstract Vector3 GetDirection();

        public e_HIDeviceType GetDeviceType() { return deviceType; }
        public string GetIdentifier() { return identifier; }
    }

    public static class SDLKeys
    {
        public const int SDLK_RETURN = 13;
        public const int SDLK_a = 97, SDLK_c = 99, SDLK_d = 100, SDLK_e = 101, SDLK_q = 113, SDLK_s = 115, SDLK_w = 119, SDLK_z = 122;
        public const int SDLK_UP = 273, SDLK_DOWN = 274, SDLK_RIGHT = 275, SDLK_LEFT = 276;
        public const int SDLK_F1 = 282;

        /// <summary>gamedefines.hpp defaultKeyIDs</summary>
        public static readonly int[] defaultKeyIDs = { SDLK_UP, SDLK_RIGHT, SDLK_DOWN, SDLK_LEFT, SDLK_w, SDLK_a, SDLK_s, SDLK_d, SDLK_w, SDLK_a, SDLK_s, SDLK_d, SDLK_q, SDLK_z, SDLK_e, SDLK_c, SDLK_F1, SDLK_RETURN };
    }

    public sealed class HIDKeyboard : IHIDevice
    {
        readonly bool[] functionButtonState = new bool[(int)e_ButtonFunction.e_ButtonFunction_Size];
        readonly bool[] previousFunctionButtonState = new bool[(int)e_ButtonFunction.e_ButtonFunction_Size];
        readonly int[] functionMapping = new int[(int)e_ButtonFunction.e_ButtonFunction_Size];

        public HIDKeyboard()
        {
            deviceType = e_HIDeviceType.e_HIDeviceType_Keyboard;
            identifier = "keyboard";
            LoadConfig();
        }

        public override void LoadConfig()
        {
            lock (mutex)
            {
                for (int i = 0; i < (int)e_ButtonFunction.e_ButtonFunction_Size; i++)
                {
                    functionButtonState[i] = false;
                    previousFunctionButtonState[i] = false;
                    functionMapping[i] = GameGlobals.GetConfiguration().GetInt("input_keyboard_" + i, SDLKeys.defaultKeyIDs[i]);
                }
            }
        }

        public override void SaveConfig()
        {
            lock (mutex)
            {
                for (int i = 0; i < (int)e_ButtonFunction.e_ButtonFunction_Size; i++)
                {
                    GameGlobals.GetConfiguration().Set("input_keyboard_" + i, functionMapping[i].ToString());
                }
            }
            GameGlobals.SaveConfiguration();
        }

        public override void Process()
        {
            lock (mutex)
            {
                for (int i = 0; i < (int)e_ButtonFunction.e_ButtonFunction_Size; i++)
                {
                    previousFunctionButtonState[i] = functionButtonState[i];
                    functionButtonState[i] = UserEventManager.GetInstance().GetKeyboardState(functionMapping[i]);
                }
            }
        }

        public override bool GetButton(e_ButtonFunction buttonFunction) { lock (mutex) return functionButtonState[(int)buttonFunction]; }
        public override float GetButtonValue(e_ButtonFunction buttonFunction) { lock (mutex) return functionButtonState[(int)buttonFunction] ? 1.0f : 0.0f; }
        public override void SetButton(e_ButtonFunction buttonFunction, bool state) { lock (mutex) functionButtonState[(int)buttonFunction] = state; }
        public override bool GetPreviousButtonState(e_ButtonFunction buttonFunction) { lock (mutex) return previousFunctionButtonState[(int)buttonFunction]; }

        public override Vector3 GetDirection()
        {
            Vector3 inputDirection = new Vector3();
            if (GetButton(e_ButtonFunction.e_ButtonFunction_Left)) inputDirection.x -= 1;
            if (GetButton(e_ButtonFunction.e_ButtonFunction_Right)) inputDirection.x += 1;
            if (GetButton(e_ButtonFunction.e_ButtonFunction_Up)) inputDirection.y += 1;
            if (GetButton(e_ButtonFunction.e_ButtonFunction_Down)) inputDirection.y -= 1;
            inputDirection.Normalize(0);
            return inputDirection;
        }

        public void SetFunctionMapping(int index, int key) { lock (mutex) functionMapping[index] = key; }
        public int GetFunctionMapping(e_ButtonFunction buttonFunction) { lock (mutex) return functionMapping[(int)buttonFunction]; }
    }

    public sealed class HIDGamepad : IHIDevice
    {
        readonly int gamepadID;
        readonly float[] controllerButtonState = new float[(int)e_ControllerButton.e_ControllerButton_Size];
        readonly float[] previousControllerButtonState = new float[(int)e_ControllerButton.e_ControllerButton_Size];
        readonly e_ControllerButton[] functionMapping = new e_ControllerButton[(int)e_ButtonFunction.e_ButtonFunction_Size];
        readonly int[] controllerMapping = new int[(int)e_ControllerButton.e_ControllerButton_Size];

        public HIDGamepad(int gamepadID)
        {
            this.gamepadID = gamepadID;
            deviceType = e_HIDeviceType.e_HIDeviceType_Gamepad;
            identifier = UserEventManager.GetInstance().GetJoystickName(gamepadID) + " #" + gamepadID;
            LoadConfig();
        }

        public int GetGamepadID() { return gamepadID; }

        public override void LoadConfig()
        {
            Properties config = GameGlobals.GetConfiguration();
            lock (mutex)
            {
                for (int i = 0; i < (int)e_ControllerButton.e_ControllerButton_Size; i++)
                {
                    controllerButtonState[i] = 0;
                    previousControllerButtonState[i] = 0;
                }

                for (int i = 0; i < UserEventManager._JOYSTICK_MAXAXES; i++)
                {
                    float min = config.GetReal("input_gamepad_" + GetIdentifier() + "_calibration_" + i + "_min", -32768);
                    float max = config.GetReal("input_gamepad_" + GetIdentifier() + "_calibration_" + i + "_max", 32767);
                    float rest = config.GetReal("input_gamepad_" + GetIdentifier() + "_calibration_" + i + "_rest", 0);
                    UserEventManager.GetInstance().SetJoystickAxisCalibration(GetGamepadID(), i, min, max, rest);
                }

                for (int i = 0; i < (int)e_ControllerButton.e_ControllerButton_Size; i++)
                {
                    // xbox controller defaults
                    int defaultButton = 0;
                    if (i == 0) defaultButton = -3;
                    else if (i == 1) defaultButton = -2;
                    else if (i == 2) defaultButton = -4;
                    else if (i == 3) defaultButton = -1;
                    else if (i == 4) defaultButton = 3;
                    else if (i == 5) defaultButton = 1;
                    else if (i == 6) defaultButton = 0;
                    else if (i == 7) defaultButton = 2;
                    else if (i == 8) defaultButton = 4;
                    else if (i == 9) defaultButton = -6;
                    else if (i == 10) defaultButton = 5;
                    else if (i == 11) defaultButton = -5;
                    else if (i == 12) defaultButton = 6;
                    else if (i == 13) defaultButton = 7;

                    controllerMapping[i] = config.GetInt("input_gamepad_" + GetIdentifier() + "_" + i, defaultButton);
                }

                for (int i = 0; i < (int)e_ButtonFunction.e_ButtonFunction_Size; i++)
                {
                    e_ControllerButton defaultMapping = 0;
                    switch ((e_ButtonFunction)i)
                    {
                        case e_ButtonFunction.e_ButtonFunction_Up: defaultMapping = e_ControllerButton.e_ControllerButton_Up; break;
                        case e_ButtonFunction.e_ButtonFunction_Right: defaultMapping = e_ControllerButton.e_ControllerButton_Right; break;
                        case e_ButtonFunction.e_ButtonFunction_Down: defaultMapping = e_ControllerButton.e_ControllerButton_Down; break;
                        case e_ButtonFunction.e_ButtonFunction_Left: defaultMapping = e_ControllerButton.e_ControllerButton_Left; break;
                        case e_ButtonFunction.e_ButtonFunction_LongPass: defaultMapping = e_ControllerButton.e_ControllerButton_Y; break;
                        case e_ButtonFunction.e_ButtonFunction_HighPass: defaultMapping = e_ControllerButton.e_ControllerButton_B; break;
                        case e_ButtonFunction.e_ButtonFunction_ShortPass: defaultMapping = e_ControllerButton.e_ControllerButton_A; break;
                        case e_ButtonFunction.e_ButtonFunction_Shot: defaultMapping = e_ControllerButton.e_ControllerButton_X; break;
                        case e_ButtonFunction.e_ButtonFunction_KeeperRush: defaultMapping = e_ControllerButton.e_ControllerButton_Y; break;
                        case e_ButtonFunction.e_ButtonFunction_Sliding: defaultMapping = e_ControllerButton.e_ControllerButton_B; break;
                        case e_ButtonFunction.e_ButtonFunction_Pressure: defaultMapping = e_ControllerButton.e_ControllerButton_A; break;
                        case e_ButtonFunction.e_ButtonFunction_TeamPressure: defaultMapping = e_ControllerButton.e_ControllerButton_X; break;
                        case e_ButtonFunction.e_ButtonFunction_Switch: defaultMapping = e_ControllerButton.e_ControllerButton_L1; break;
                        case e_ButtonFunction.e_ButtonFunction_Special: defaultMapping = e_ControllerButton.e_ControllerButton_L2; break;
                        case e_ButtonFunction.e_ButtonFunction_Sprint: defaultMapping = e_ControllerButton.e_ControllerButton_R1; break;
                        case e_ButtonFunction.e_ButtonFunction_Dribble: defaultMapping = e_ControllerButton.e_ControllerButton_R2; break;
                        case e_ButtonFunction.e_ButtonFunction_Start: defaultMapping = e_ControllerButton.e_ControllerButton_Start; break;
                        case e_ButtonFunction.e_ButtonFunction_Select: defaultMapping = e_ControllerButton.e_ControllerButton_Select; break;
                    }
                    functionMapping[i] = (e_ControllerButton)config.GetInt("input_gamepad_" + GetIdentifier() + "_mapping_" + i, (int)defaultMapping);
                }
            }
        }

        public override void SaveConfig()
        {
            Properties config = GameGlobals.GetConfiguration();
            lock (mutex)
            {
                for (int i = 0; i < (int)e_ControllerButton.e_ControllerButton_Size; i++)
                {
                    config.Set("input_gamepad_" + GetIdentifier() + "_" + i, controllerMapping[i].ToString());
                }
                for (int i = 0; i < (int)e_ButtonFunction.e_ButtonFunction_Size; i++)
                {
                    config.Set("input_gamepad_" + GetIdentifier() + "_mapping_" + i, ((int)functionMapping[i]).ToString());
                }
            }
            GameGlobals.SaveConfiguration();
        }

        public override void Process()
        {
            UserEventManager events = UserEventManager.GetInstance();
            lock (mutex)
            {
                for (int i = 0; i < (int)e_ControllerButton.e_ControllerButton_Size; i++)
                {
                    previousControllerButtonState[i] = controllerButtonState[i];
                    int buttonID = controllerMapping[i];
                    if (buttonID >= 0)
                    { // button
                        controllerButtonState[i] = events.GetJoyButtonState(gamepadID, buttonID) ? 1.0f : 0.0f;
                    }
                    else
                    { // axis
                        // decode
                        int axisID = -buttonID - 1;
                        int sign = ((axisID % 2) * 2) - 1;
                        axisID /= 2;
                        bool deadzone = true;
                        if (axisID < 2) deadzone = false;
                        float value = events.GetJoystickAxis(gamepadID, axisID, deadzone);
                        if ((sign < 0 && value < 0) || (sign > 0 && value > 0)) controllerButtonState[i] = System.Math.Abs(value);
                        else controllerButtonState[i] = 0;
                    }
                }
            }
        }

        public override bool GetButton(e_ButtonFunction buttonFunction) { lock (mutex) return controllerButtonState[(int)functionMapping[(int)buttonFunction]] > 0.0f; }
        public override float GetButtonValue(e_ButtonFunction buttonFunction) { lock (mutex) return controllerButtonState[(int)functionMapping[(int)buttonFunction]]; }
        public override void SetButton(e_ButtonFunction buttonFunction, bool state) { lock (mutex) controllerButtonState[(int)functionMapping[(int)buttonFunction]] = state ? 1 : 0; }
        public override bool GetPreviousButtonState(e_ButtonFunction buttonFunction) { lock (mutex) return previousControllerButtonState[(int)functionMapping[(int)buttonFunction]] != 0; }

        public override Vector3 GetDirection()
        {
            Vector3 inputDirection = new Vector3();
            inputDirection.x -= GetButtonValue(e_ButtonFunction.e_ButtonFunction_Left);
            inputDirection.x += GetButtonValue(e_ButtonFunction.e_ButtonFunction_Right);
            inputDirection.y += GetButtonValue(e_ButtonFunction.e_ButtonFunction_Up);
            inputDirection.y -= GetButtonValue(e_ButtonFunction.e_ButtonFunction_Down);
            if (inputDirection.GetLength() < analogStickDeadzone)
            {
                inputDirection = new Vector3(0);
            }
            else
            {
                inputDirection.Normalize(0);
            }
            return inputDirection;
        }

        public e_ControllerButton GetFunctionMapping(e_ButtonFunction buttonFunction) { lock (mutex) return functionMapping[(int)buttonFunction]; }
        public void SetFunctionMapping(e_ButtonFunction buttonFunction, e_ControllerButton controllerButton) { lock (mutex) functionMapping[(int)buttonFunction] = controllerButton; }
        public int GetControllerMapping(e_ControllerButton controllerButton) { lock (mutex) return controllerMapping[(int)controllerButton]; }
        public void SetControllerMapping(e_ControllerButton controllerButton, int id) { lock (mutex) controllerMapping[(int)controllerButton] = id; }
    }
}
