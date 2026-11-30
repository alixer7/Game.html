// COMPILE CHECK ONLY - never part of the Unity project.
// The subset of the Input System package (com.unity.inputsystem 1.11) used by Runtime/Input, with the member names
// and types of the real package (Devices/Keyboard.cs, Gamepad.cs, Touchscreen.cs, Mouse.cs, Controls/*.cs), so the
// ENABLE_INPUT_SYSTEM code paths are type-checked. Unity compiles against the real package.
#if ENABLE_INPUT_SYSTEM
#pragma warning disable CS1591
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine.InputSystem.Utilities
{
    public struct ReadOnlyArray<TValue> : IReadOnlyList<TValue>
    {
        public int Count => 0;
        public TValue this[int index] => default;
        public IEnumerator<TValue> GetEnumerator() { yield break; }
        IEnumerator IEnumerable.GetEnumerator() { return GetEnumerator(); }
    }
}

namespace UnityEngine.InputSystem.Controls
{
    public abstract class InputControl<TValue> where TValue : struct
    {
        public TValue ReadValue() { return default; }
        public string displayName => "";
    }
    public class AxisControl : InputControl<float> { }
    public class ButtonControl : AxisControl { public bool isPressed => false; public bool wasPressedThisFrame => false; }
    public class KeyControl : ButtonControl { }
    public class Vector2Control : InputControl<Vector2> { }
    public class StickControl : Vector2Control { }
    public class DpadControl : Vector2Control { }
    public class IntegerControl : InputControl<int> { }
    public class TouchControl
    {
        public IntegerControl touchId { get; set; }
        public Vector2Control position { get; set; }
        public bool isInProgress => false;
    }
}

namespace UnityEngine.InputSystem
{
    using UnityEngine.InputSystem.Controls;
    using UnityEngine.InputSystem.Utilities;

    public enum Key
    {
        None, Space, Enter, Tab, Backquote, Quote, Semicolon, Comma, Period, Slash, Backslash, LeftBracket, RightBracket, Minus, Equals,
        A, B, C, D, E, F, G, H, I, J, K, L, M, N, O, P, Q, R, S, T, U, V, W, X, Y, Z,
        Digit1, Digit2, Digit3, Digit4, Digit5, Digit6, Digit7, Digit8, Digit9, Digit0,
        LeftShift, RightShift, LeftAlt, RightAlt, LeftCtrl, RightCtrl, LeftMeta, RightMeta, ContextMenu, Escape,
        LeftArrow, RightArrow, UpArrow, DownArrow, Backspace, PageDown, PageUp, Home, End, Insert, Delete, CapsLock, NumLock,
        PrintScreen, ScrollLock, Pause, NumpadEnter, NumpadDivide, NumpadMultiply, NumpadPlus, NumpadMinus, NumpadPeriod,
        NumpadEquals, Numpad0, Numpad1, Numpad2, Numpad3, Numpad4, Numpad5, Numpad6, Numpad7, Numpad8, Numpad9,
        F1, F2, F3, F4, F5, F6, F7, F8, F9, F10, F11, F12,
    }

    public class InputDevice { public string displayName => ""; }

    public class Keyboard : InputDevice
    {
        public static Keyboard current { get; private set; }
        public KeyControl this[Key key] => null;
    }

    public class Gamepad : InputDevice
    {
        public static Gamepad current { get; private set; }
        public static ReadOnlyArray<Gamepad> all => default;
        public ButtonControl buttonSouth { get; protected set; }
        public ButtonControl buttonEast { get; protected set; }
        public ButtonControl buttonWest { get; protected set; }
        public ButtonControl buttonNorth { get; protected set; }
        public ButtonControl leftShoulder { get; protected set; }
        public ButtonControl rightShoulder { get; protected set; }
        public ButtonControl leftTrigger { get; protected set; }
        public ButtonControl rightTrigger { get; protected set; }
        public ButtonControl startButton { get; protected set; }
        public ButtonControl selectButton { get; protected set; }
        public StickControl leftStick { get; protected set; }
        public DpadControl dpad { get; protected set; }
    }

    public class Pointer : InputDevice { public Vector2Control position { get; protected set; } }
    public class Mouse : Pointer
    {
        public static Mouse current { get; private set; }
        public ButtonControl leftButton { get; protected set; }
    }
    public class Touchscreen : Pointer
    {
        public static Touchscreen current { get; private set; }
        public ReadOnlyArray<TouchControl> touches { get; protected set; }
    }
}
#endif
