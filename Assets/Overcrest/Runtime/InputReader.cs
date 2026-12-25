using System;
using Overcrest.Core;
using UnityEngine;
using TouchPhase = Overcrest.Core.TouchPhase;

namespace Overcrest
{
    /// <summary>
    /// Collects touches, mouse, keyboard, gamepad and tilt once per frame. Touches are read directly, without an event
    /// system in between, so a finger acts in the very frame in which the system reports it.
    /// </summary>
    internal sealed class InputReader
    {
        private const int MouseId = 1000;
        private const float StickDeadZone = 0.12f, TriggerPoint = 0.35f;

        // Axes defined in ProjectSettings/InputManager.asset.
        private const string StickAxis = "Pad Stick", CrossAxis = "Pad Cross", GasAxis = "Pad Gas", BrakeAxis = "Pad Brake";

        private readonly InputFrame _frame = new InputFrame();
        private bool _padAxesWork = true, _crossLeft, _crossRight;

        public InputReader()
        {
            Input.multiTouchEnabled = true;
            Input.simulateMouseWithTouches = false;
        }

        public InputFrame Read()
        {
            _frame.PixelW = Screen.width;
            _frame.PixelH = Screen.height;
            Rect safe = Screen.safeArea;
            _frame.Safe = new Box(safe.x, safe.y, safe.width, safe.height);

            ReadFingers();
            ReadKeyboard();
            ReadPad();
            _frame.Tilt = ReadTilt();
            return _frame;
        }

        private void ReadFingers()
        {
            _frame.Fingers.Clear();
            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch touch = Input.GetTouch(i);
                _frame.Fingers.Add(new Finger { Id = touch.fingerId, X = touch.position.x, Y = touch.position.y, Phase = Convert(touch.phase) });
            }

            if (Input.touchCount > 0 || !Input.mousePresent) return;
            bool down = Input.GetMouseButtonDown(0), up = Input.GetMouseButtonUp(0);
            if (!down && !up && !Input.GetMouseButton(0)) return;
            Vector3 mouse = Input.mousePosition;
            _frame.Fingers.Add(new Finger { Id = MouseId, X = mouse.x, Y = mouse.y, Phase = down ? TouchPhase.Began : up ? TouchPhase.Ended : TouchPhase.Held });
        }

        private static TouchPhase Convert(UnityEngine.TouchPhase phase)
        {
            switch (phase)
            {
                case UnityEngine.TouchPhase.Began: return TouchPhase.Began;
                case UnityEngine.TouchPhase.Ended:
                case UnityEngine.TouchPhase.Canceled: return TouchPhase.Ended;
                default: return TouchPhase.Held;
            }
        }

        private void ReadKeyboard()
        {
            bool left = Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.A);
            bool right = Input.GetKey(KeyCode.RightArrow) || Input.GetKey(KeyCode.D);
            _frame.Axis = (right ? 1 : 0) - (left ? 1 : 0);
            _frame.Gas = Input.GetKey(KeyCode.UpArrow) || Input.GetKey(KeyCode.W);
            _frame.Brake = Input.GetKey(KeyCode.DownArrow) || Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.Space);

            _frame.Back = Input.GetKeyDown(KeyCode.Escape);
            _frame.Enter = Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter);
            _frame.Respawn = _frame.Enter;
            _frame.Restart = Input.GetKeyDown(KeyCode.R) || Input.GetKeyDown(KeyCode.Delete) || Input.GetKeyDown(KeyCode.Backspace);
            _frame.Camera = Input.GetKeyDown(KeyCode.C);
            _frame.Left = Input.GetKeyDown(KeyCode.LeftArrow);
            _frame.Right = Input.GetKeyDown(KeyCode.RightArrow);
            _frame.Up = Input.GetKeyDown(KeyCode.UpArrow);
            _frame.Down = Input.GetKeyDown(KeyCode.DownArrow);
        }

        private void ReadPad()
        {
            _frame.Gas |= Input.GetKey(KeyCode.JoystickButton0);
            _frame.Brake |= Input.GetKey(KeyCode.JoystickButton2);
            _frame.Enter |= Input.GetKeyDown(KeyCode.JoystickButton0);
            _frame.Respawn |= Input.GetKeyDown(KeyCode.JoystickButton1);
            _frame.Restart |= Input.GetKeyDown(KeyCode.JoystickButton3);
            _frame.Back |= Input.GetKeyDown(PauseButton);
            if (!_padAxesWork) return;

            try
            {
                float stick = Input.GetAxisRaw(StickAxis), cross = Input.GetAxisRaw(CrossAxis);
                float steer = Mathf.Abs(cross) > 0.5f ? cross : Mathf.Abs(stick) > StickDeadZone ? Mathf.Sign(stick) * Mathf.InverseLerp(StickDeadZone, 0.95f, Mathf.Abs(stick)) : 0;
                if (steer != 0) _frame.Axis = steer;
                _frame.Gas |= Input.GetAxisRaw(GasAxis) > TriggerPoint;
                _frame.Brake |= Input.GetAxisRaw(BrakeAxis) > TriggerPoint;

                bool left = cross < -0.5f, right = cross > 0.5f;
                _frame.Left |= left && !_crossLeft;
                _frame.Right |= right && !_crossRight;
                _crossLeft = left;
                _crossRight = right;
            }
            catch (ArgumentException)
            {
                // The project's input settings were replaced. Everything but the analogue parts of a gamepad still works.
                _padAxesWork = false;
            }
        }

        private static KeyCode PauseButton
        {
            get { return Application.platform == RuntimePlatform.Android ? KeyCode.JoystickButton10 : KeyCode.JoystickButton7; }
        }

        /// <summary>The device is held like a steering wheel: the share of gravity along its long side.</summary>
        private static double ReadTilt()
        {
            Vector3 gravity = Input.acceleration;
            return gravity.sqrMagnitude > 0.05f ? gravity.normalized.x : 0;
        }
    }
}
