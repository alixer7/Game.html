using UnityEngine;

namespace Attrition.Presentation
{
    /// <summary>Per-frame player intentions gathered from touch / gyro / gamepad (see TouchControls).</summary>
    public struct PlayerInputState
    {
        public Vector2 Move;          // -1..1 joystick
        public Vector2 LookDelta;     // degrees this frame (sensitivity already applied)
        public bool FireHeld, FirePressed;
        public bool AdsHeld;
        public bool SprintHeld;
        public bool JumpPressed;
        public bool CrouchPressed, PronePressed;
        public bool ReloadPressed, InteractPressed, HealPressed, WeaponPressed;
    }
}
