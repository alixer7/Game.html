// A gamepad whose buttons follow a fixed schedule: the human player of the golden match test (identical to
// ScriptedHIDevice in tools/reference/match_ref.cpp). Also used by tools/render.

using GameplayFootball;
using BVector3 = GameplayFootball.Blunted.Vector3;

namespace GameplayFootball.Tests
{
    /// <summary>A gamepad whose buttons follow a fixed schedule; identical to ScriptedHIDevice in
    /// tools/reference/match_ref.cpp.</summary>
    public sealed class ScriptedHIDevice : IHIDevice
    {
        static readonly float[,] dirs = { { 1, 0 }, { 0.70710677f, 0.70710677f }, { 0, 1 }, { -0.70710677f, 0.70710677f },
                                          { -1, 0 }, { -0.70710677f, -0.70710677f }, { 0, -1 }, { 0.70710677f, -0.70710677f } };
        int step;
        readonly bool[] state = new bool[(int)e_ButtonFunction.e_ButtonFunction_Size];
        readonly bool[] previous = new bool[(int)e_ButtonFunction.e_ButtonFunction_Size];
        BVector3 direction;

        public ScriptedHIDevice()
        {
            deviceType = e_HIDeviceType.e_HIDeviceType_Gamepad;
            identifier = "scripted";
        }

        static bool ScriptButton(int step, e_ButtonFunction b)
        {
            switch (b)
            {
                case e_ButtonFunction.e_ButtonFunction_Sprint: return (step / 300) % 3 == 1;
                case e_ButtonFunction.e_ButtonFunction_Dribble: return (step / 700) % 5 == 2;
                case e_ButtonFunction.e_ButtonFunction_ShortPass: return step % 230 < 6;
                case e_ButtonFunction.e_ButtonFunction_LongPass: return step % 610 < 25;
                case e_ButtonFunction.e_ButtonFunction_HighPass: return step % 870 >= 100 && step % 870 < 140;
                case e_ButtonFunction.e_ButtonFunction_Shot: return step % 1130 < 45;
                case e_ButtonFunction.e_ButtonFunction_Switch: return step % 410 >= 5 && step % 410 < 8;
                case e_ButtonFunction.e_ButtonFunction_Pressure: return (step / 150) % 4 == 3;
                case e_ButtonFunction.e_ButtonFunction_Sliding: return step % 1500 >= 700 && step % 1500 < 706;
                case e_ButtonFunction.e_ButtonFunction_TeamPressure: return step % 2000 >= 1000 && step % 2000 < 1100;
                case e_ButtonFunction.e_ButtonFunction_KeeperRush: return step % 2500 >= 1200 && step % 2500 < 1220;
                default: return false;
            }
        }

        public override void LoadConfig() { }
        public override void SaveConfig() { }
        public override void Process()
        {
            step++;
            for (int i = 0; i < state.Length; i++) { previous[i] = state[i]; state[i] = ScriptButton(step, (e_ButtonFunction)i); }
            if ((step / 500) % 4 == 0) direction = new BVector3(0);
            else { int d = (step / 250) % 8; direction = new BVector3(dirs[d, 0], dirs[d, 1], 0); }
        }
        public override bool GetButton(e_ButtonFunction buttonFunction) { return state[(int)buttonFunction]; }
        public override float GetButtonValue(e_ButtonFunction buttonFunction) { return state[(int)buttonFunction] ? 1.0f : 0.0f; }
        public override void SetButton(e_ButtonFunction buttonFunction, bool newState) { state[(int)buttonFunction] = newState; }
        public override bool GetPreviousButtonState(e_ButtonFunction buttonFunction) { return previous[(int)buttonFunction]; }
        public override BVector3 GetDirection() { return direction; }
    }
}
