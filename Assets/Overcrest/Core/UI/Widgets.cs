using System;

namespace Overcrest.Core
{
    /// <summary>The controls all screens share, so that every button in the game looks and answers the same way.</summary>
    public static class Widgets
    {
        public static readonly Ink Panel = Ink.Hex(0x0A0F17, 0.80), PanelLight = Ink.Hex(0x1A2331, 0.86), Soft = Ink.Hex(0xAEBACB), Dim = Ink.Hex(0x7C8A9E), Hair = new Ink(1, 1, 1, 0.13f); public const double Lean = 0.14;

        public static Ink Medals(int tier, double alpha = 1) { return Ink.Hex(Medal.Colours[tier], alpha); }

        public static void Card(Ui ui, Box r, double radius = 26) { ui.Rect(new Box(r.X, r.Y + 10, r.W, r.H), Ink.Black.Fade(0.35), radius, 0, 26); ui.Rect(r, Panel, radius); ui.Rect(r, Hair, radius, 2); }

        /// <summary>Main action: a leaning, solid bar in the accent colour.</summary>
        public static bool Primary(Ui ui, string id, Box r, string label, string icon = null, bool on = true, double busy = -1)
        {
            bool click = ui.Press(id, r, out double d) && on; Box b = r.Grow(-5 * d); Ink a = Ink.Hex(ui.Accent), ink = Ink.Hex(0x06121A); if (!on) { a = PanelLight; ink = Soft; } ui.Rect(new Box(b.X, b.Y + 8, b.W, b.H), Ink.Black.Fade(0.35), 18, 0, 22, Lean); ui.Rect(b, Ink.Lerp(a, Ink.White, 0.16 + 0.2 * d), a, 18, 0, 0, Lean, false);
            if (busy >= 0) { double t = ui.Time * 1.1 % 1.4 - 0.2; ui.Rect(new Box(b.X + 10 + (b.W - 20) * DM.Clamp01(t - 0.2), b.B - 14, (b.W - 20) * (DM.Clamp01(t + 0.2) - DM.Clamp01(t - 0.2)), 6), Ink.Hex(ui.Accent), 3); }
            double size = Math.Min(b.H * 0.46, 74), w = ui.Measure(label, size, Face.Bold, 0.03), iw = icon != null ? size * 1.25 : 0, x = b.CX - (w + iw) * 0.5; if (icon != null) ui.Icon(icon, x + size * 0.42, b.CY, size * 0.92, ink); ui.Text(label, x + iw, b.CY, size, ink, Face.Bold, 0, 0.12, 0.03, b.W - iw - 50); return click;
        }

        public static bool Secondary(Ui ui, string id, Box r, string label, string icon = null, double size = 40)
        {
            bool click = ui.Press(id, r, out double d); Box b = r.Grow(-4 * d); ui.Rect(b, Ink.Lerp(PanelLight, Ink.Hex(ui.Accent, 0.9), d * 0.7), 16, 0, 0, Lean); ui.Rect(b, new Ink(1, 1, 1, 0.2f), 16, 2.5, 0, Lean); double w = ui.Measure(label, size, Face.Bold, 0.03), iw = icon != null ? size * 1.35 : 0, x = b.CX - (w + iw) * 0.5; if (icon != null) ui.Icon(icon, x + size * 0.45, b.CY, size, Ink.White); ui.Text(label, x + iw, b.CY, size, Ink.White, Face.Bold, 0, 0.12, 0.03); return click;
        }

        public static bool Round(Ui ui, string id, double cx, double cy, double size, string icon, double alpha = 1, bool lit = false)
        {
            Box r = Box.At(cx, cy, size, size); bool click = ui.Press(id, r.Grow(14), out double d); r = r.Grow(-4 * d); ui.Rect(r, Ink.Hex(0x0A0F17, 0.5 * alpha), size * 0.30); if (lit || d > 0.01) ui.Rect(r, Ink.Hex(ui.Accent, (lit ? 0.9 : 0.75 * d) * alpha), size * 0.30); ui.Rect(r, new Ink(1, 1, 1, (float)(0.22 * alpha)), size * 0.30, 2.5); ui.Icon(icon, cx, cy, size * 0.50, Ink.White.Fade(alpha)); return click;
        }

        /// <summary>A slider row. Returns true while the value changes.</summary>
        public static bool Slider(Ui ui, string id, Box row, string label, ref double v, Func<double, string> show = null)
        {
            ui.Text(label, row.X, row.CY, 36, Ink.White); Box t = new Box(row.X + row.W * 0.42, row.CY - 6, row.W * 0.44, 12); bool change = false; ui.Grab(id, new Box(t.X - 30, row.Y, t.W + 60, row.H)); bool on = ui.Held(id, out double x, out _, out _, out _, out _); if (on) { double n = DM.Clamp01((x - t.X) / t.W); if (n != v) { v = n; change = true; } }
            double k = ui.Anim("s:" + id, on ? 1 : 0, 20); ui.Rect(t, new Ink(1, 1, 1, 0.18f), 6); ui.Rect(new Box(t.X, t.Y, t.W * v, t.H), Ink.Hex(ui.Accent), 6); double r = 34 + 10 * k; ui.Rect(Box.At(t.X + t.W * v, row.CY, r, r), Ink.White, r * 0.5); ui.Text(show != null ? show(v) : Math.Round(v * 100).ToString("0"), row.R, row.CY, 34, Soft, Face.Text, 1); return change;
        }

        public static bool Toggle(Ui ui, string id, Box row, string label, ref bool v)
        {
            bool click = ui.Press(id, row, out double d); if (click) v = !v; ui.Text(label, row.X, row.CY, 36, Ink.White); double k = ui.Anim("t:" + id, v ? 1 : 0, 16, v ? 1 : 0); Box t = new Box(row.R - 104, row.CY - 27, 104, 54); ui.Rect(t, Ink.Lerp(new Ink(1, 1, 1, 0.16f), Ink.Hex(ui.Accent), k), 27); ui.Rect(Box.At(t.X + 27 + 50 * k, t.CY, 42 - 4 * d, 42 - 4 * d), Ink.White, 21); return click;
        }

        public static bool Choice(Ui ui, string id, Box row, string label, string[] options, ref int v)
        {
            ui.Text(label, row.X, row.CY, 36, Ink.White); double w = Math.Min(row.W * 0.60, options.Length * 215), cw = w / options.Length, x = row.R - w; bool change = false; ui.Rect(new Box(x, row.CY - 33, w, 66), new Ink(1, 1, 1, 0.10f), 18); double at = ui.Anim("c:" + id, v, 18, v); ui.Rect(new Box(x + cw * at + 4, row.CY - 29, cw - 8, 58), Ink.Hex(ui.Accent), 15);
            for (int i = 0; i < options.Length; i++) { Box b = new Box(x + cw * i, row.CY - 33, cw, 66); if (ui.Press(id + i, b, out _) && v != i) { v = i; change = true; } ui.Text(options[i], b.CX, b.CY, 30, Ink.Lerp(Soft, Ink.Hex(0x06121A), DM.Clamp01(1 - Math.Abs(at - i) * 1.6)), Face.Text, 0.5, 0, 0, cw - 18); } return change;
        }

        /// <summary>The road seen from above, scaled into a box, with checkpoints and up to two markers.</summary>
        public static void Map(Ui ui, Box r, TrackData t, Ink line, double width, double at = -1, double ghost = -1)
        {
            var a = t.Min; var b = t.Max; double x0 = 1e9, x1 = -1e9, z0 = 1e9, z1 = -1e9; foreach (var road in t.Roads) for (double s = 0; s < road.Length; s += 12) { V3 p = road.Sample(s).P; x0 = Math.Min(x0, p.x); x1 = Math.Max(x1, p.x); z0 = Math.Min(z0, p.z); z1 = Math.Max(z1, p.z); }
            bool turn = (x1 - x0) / Math.Max(1, z1 - z0) < 1 != (r.W / r.H < 1); double wx = turn ? z1 - z0 : x1 - x0, wz = turn ? x1 - x0 : z1 - z0, k = Math.Min(r.W / Math.Max(1, wx), r.H / Math.Max(1, wz)), mx = (x0 + x1) * 0.5, mz = (z0 + z1) * 0.5; V3 P(V3 p) { double x = p.x - mx, z = p.z - mz; return turn ? new V3(r.CX + z * k, r.CY + x * k, 0) : new V3(r.CX + x * k, r.CY - z * k, 0); }
            for (int pass = 0; pass < 2; pass++) foreach (var road in t.Roads) { V3 last = P(road.Sample(0).P); double step = Math.Max(8, road.Length / 110); for (double s = step; s < road.Length + step; s += step) { V3 q = P(road.Sample(Math.Min(s, road.Length)).P); ui.Line(last.x, last.y, q.x, q.y, pass == 0 ? width + 5 : width, pass == 0 ? Ink.Black.Fade(0.35) : line); last = q; } }
            foreach (var g in t.Gates) { V3 q = P(g.Pose.p); ui.Rect(Box.At(q.x, q.y, width * 2.4, width * 2.4), g.Kind == GateKind.Checkpoint ? Ink.Hex(ui.Accent) : Ink.White, width * 1.2); }
        }
    }
}
