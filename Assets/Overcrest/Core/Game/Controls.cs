using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    /// <summary>Everything the player did since the last frame, as the engine layer reports it.</summary>
    public sealed class InputFrame
    {
        public readonly List<Finger> Fingers = new List<Finger>();
        public double PixelW = 1920, PixelH = 1080; public Box Safe = new Box(0, 0, 1920, 1080);
        /// <summary>Keyboard or stick, for the editor, tablets with keyboards and gamepads.</summary>
        public double Axis; public bool Gas, Brake;
        /// <summary>True in the frame in which the key went down.</summary>
        public bool Restart, Respawn, Back, Enter, Camera, Left, Right, Up, Down;
        /// <summary>How far the device is turned like a steering wheel, in g (positive = clockwise).</summary>
        public double Tilt;
    }

    /// <summary>
    /// Touch controls. The steering zone is anchored where the thumb lands and follows it once the lock is reached, so
    /// changing direction reacts at once however far the thumb has wandered. Pedals are zones, not buttons: nothing has to
    /// be aimed at.
    /// </summary>
    public sealed class Controls
    {
        public double Steer; public bool Gas, Brake; public bool Touch = true;
        private double _x0, _y0, _knob; private bool _steering; private double _tilt0; private bool _tiltSet;

        public void Release() { Steer = 0; Gas = Brake = false; _steering = false; _tiltSet = false; }

        /// <summary>Travel of the thumb for full lock.</summary>
        public static double Range(Settings s) { return DM.Lerp(230, 78, s.Sensitivity); }

        private static double Shape(double v, Settings s) { double a = Math.Min(1, Math.Abs(v)); a = a < 0.02 ? 0 : (a - 0.02) / 0.98; return Math.Sign(v) * DM.Pow(a, 1 + s.Curve * 0.9); }

        public VehicleInput Read(Ui ui, Settings s, InputFrame f)
        {
            double steer = 0; bool gas = s.AutoGas, brake = false, keys = Math.Abs(f.Axis) > 0.05 || f.Gas || f.Brake; if (keys) Touch = false; else if (ui.Touches > 0) Touch = true;
            Box left = new Box(0, 210, ui.W * 0.48, 870), right = new Box(ui.W * 0.52, 210, ui.W * 0.48, 870), wheel = s.Mirror ? right : left, pedals = s.Mirror ? left : right; _steering = false;
            if (s.Steer == SteerMode.Slide)
            {
                if (ui.Grab("steer", wheel)) { }
                if (ui.Held("steer", out double x, out double y, out double dx, out _, out _))
                {
                    double range = Range(s); if (Math.Abs(dx) > range) { ui.Anchor("steer", x - Math.Sign(dx) * range, y); dx = Math.Sign(dx) * range; } steer = Shape(dx / range, s); _steering = true; _x0 = x - dx; _y0 = y; _knob = dx / range;
                }
            }
            else if (s.Steer == SteerMode.Buttons)
            {
                ui.Grab("steerA", wheel); ui.Grab("steerB", wheel); double mid = ButtonsMiddle(ui, s, out _);
                for (int i = 0; i < 2; i++) if (ui.Held(i == 0 ? "steerA" : "steerB", out double x, out _, out _, out _, out _)) steer = x < mid ? -1 : 1;
            }
            else
            {
                if (!_tiltSet) { _tilt0 = DM.Clamp(f.Tilt, -0.35, 0.35) * 0; _tiltSet = true; } steer = Shape((f.Tilt - _tilt0) / DM.Lerp(0.75, 0.28, s.Sensitivity), s); if (ui.Grab("tiltA", wheel)) { } if (ui.Held("tiltA", out _, out _, out _, out _, out _)) brake = true;
            }
            // pedals: two fingers may be down at once, and one thumb can cover both pedals where they meet
            ui.Grab("pedalA", pedals); ui.Grab("pedalB", pedals);
            for (int i = 0; i < 2; i++) if (ui.Held(i == 0 ? "pedalA" : "pedalB", out double x, out _, out _, out _, out _))
            {
                if (s.AutoGas || s.Steer == SteerMode.Tilt) { if (s.AutoGas) brake = true; else gas = true; continue; }
                PedalSplit(ui, s, out double split, out double both); double d = (x - split) * (s.Mirror ? -1 : 1); if (d > -both) gas = true; if (d < both) brake = true;
            }
            if (keys || !Touch) { steer = Math.Abs(f.Axis) > 0.05 ? DM.Clamp(f.Axis, -1, 1) : steer; gas = f.Gas || !keys && s.AutoGas && ui.Touches > 0; brake |= f.Brake; }
            Steer = steer; Gas = gas; Brake = brake; return new VehicleInput(steer, gas, brake);
        }

        private static double Pad(Settings s) { return DM.Lerp(170, 270, s.ButtonSize); }
        private static double ButtonsMiddle(Ui ui, Settings s, out double size) { size = Pad(s); double edge = s.Mirror ? ui.Safe.R - 70 - size - 14 : ui.Safe.X + 70 + size + 14; return edge; }
        private static void PedalSplit(Ui ui, Settings s, out double split, out double both) { double p = Pad(s); split = s.Mirror ? ui.Safe.X + 60 + p + 12 : ui.Safe.R - 60 - p - 12; both = 34; }

        /// <summary>Draws hints of the zones: faint at rest, clear under a thumb.</summary>
        public void Draw(Ui ui, Settings s, double show)
        {
            if (!Touch) show *= 0; double k = ui.Anim("controls", show, 8); if (k < 0.01) return; double rest = DM.Lerp(0.10, 0.75, s.ButtonAlpha) * k, size = Pad(s), by = ui.H - 70; Ink w = Ink.White, dark = new Ink(0.02f, 0.03f, 0.05f);
            if (s.Steer == SteerMode.Slide)
            {
                double range = Range(s), on = ui.Anim("steerOn", _steering ? 1 : 0, _steering ? 30 : 7), hx = s.Mirror ? ui.Safe.R - 330 : ui.Safe.X + 330, cx = _steering ? _x0 : ui.Anim("steerX", hx, 6, hx), cy = _steering ? _y0 : ui.Anim("steerY", by - 130, 6, by - 130); if (_steering) { ui.SetAnim("steerX", cx); ui.SetAnim("steerY", cy); }
                double a = rest * DM.Lerp(0.55, 1, on), len = range + 62, h = 92; ui.Rect(Box.At(cx, cy, len * 2, h), dark.Fade(0.14 * k + 0.55 * a), h * 0.5); ui.Rect(Box.At(cx, cy, len * 2, h), w.Fade(0.42 * a), h * 0.5, 2.5);
                ui.Icon("back", cx - len + 44, cy, 40, w.Fade(a * (0.45 + 0.55 * Math.Max(0, -_knob * on)))); ui.Icon("next", cx + len - 44, cy, 40, w.Fade(a * (0.45 + 0.55 * Math.Max(0, _knob * on)))); ui.Rect(Box.At(cx, cy, 3, 26), w.Fade(0.5 * a), 1.5);
                double kx = cx + (_steering ? _knob * range : 0); ui.Rect(Box.At(kx, cy, 80, 80), Ink.Hex(ui.Accent, 0.95 * a * on), 40); ui.Rect(Box.At(kx, cy, 80, 80), dark.Fade(0.4 * a), 40); ui.Rect(Box.At(kx, cy, 80, 80), w.Fade(a * 0.85), 40, 4); ui.Icon("slide", kx, cy, 46, w.Fade(a * (1 - on)));
            }
            else if (s.Steer == SteerMode.Buttons)
            {
                double mid = ButtonsMiddle(ui, s, out size); for (int i = 0; i < 2; i++) { bool on = Math.Sign(Steer) == (i == 0 ? -1 : 1); Pedal(ui, new Box(i == 0 ? mid - size - 14 : mid + 14, by - size, size, size), i == 0 ? "left" : "right", ui.Anim("sb" + i, on ? 1 : 0, 26), rest, ui.Accent); }
            }
            else
            {
                double cx = ui.W * 0.5, r = 190; ui.Line(cx - r, 40, cx + r, 40, 8, dark.Fade(0.5 * k)); ui.Line(cx, 40, cx + r * Steer, 40, 8, Ink.Hex(ui.Accent, 0.9 * k)); Pedal(ui, new Box(s.Mirror ? ui.Safe.R - 60 - size : ui.Safe.X + 60, by - size, size, size), "brake", ui.Anim("tb", Brake ? 1 : 0, 26), rest, 0xFF4A3D);
            }
            if (s.AutoGas) Pedal(ui, new Box(s.Mirror ? ui.Safe.X + 60 : ui.Safe.R - 60 - size * 1.15, by - size * 1.15, size * 1.15, size * 1.15), "brake", ui.Anim("br", Brake ? 1 : 0, 26), rest, 0xFF4A3D);
            else if (s.Steer == SteerMode.Tilt) Pedal(ui, new Box(s.Mirror ? ui.Safe.X + 60 : ui.Safe.R - 60 - size, by - size, size, size), "gas", ui.Anim("ga", Gas ? 1 : 0, 26), rest, 0x3DE08A);
            else
            {
                PedalSplit(ui, s, out double split, out _); double g = s.Mirror ? split - 12 - size : split + 12, b = s.Mirror ? split + 12 : split - 12 - size; Pedal(ui, new Box(g, by - size * 1.12, size, size * 1.12), "gas", ui.Anim("ga", Gas ? 1 : 0, 26), rest, 0x3DE08A); Pedal(ui, new Box(b, by - size, size, size), "brake", ui.Anim("br", Brake ? 1 : 0, 26), rest, 0xFF4A3D);
            }
        }

        private static void Pedal(Ui ui, Box r, string icon, double on, double a, uint colour)
        {
            r = r.Grow(-6 * on); ui.Rect(r, new Ink(0.02f, 0.03f, 0.05f, (float)Math.Min(0.7, 0.12 + 0.55 * a)), 34); if (on > 0.01) ui.Rect(r, Ink.Hex(colour, 0.62 * on * Math.Min(1, a + 0.35)), 34); ui.Rect(r, Ink.White.Fade((0.42 + 0.5 * on) * a), 34, 3); ui.Icon(icon, r.CX, r.CY, Math.Min(r.W, r.H) * 0.44, Ink.White.Fade((0.75 + 0.25 * on) * Math.Min(1, a + 0.1)));
        }
    }
}
