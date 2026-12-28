using System;

namespace Overcrest.Core
{
    /// <summary>The race screen: clock, splits, speed, progress. Everything sits at the edges, away from the road.</summary>
    public sealed class Hud
    {
        private double _split, _splitTime, _splitAge = 99; private bool _splitDelta; private double _shown, _goAge = 99, _offAge = 99, _missAge = 99, _tip; private int _tipAt = -1;
        private static readonly Ink Ahead = Ink.Hex(0x38E08C), Behind = Ink.Hex(0xFF5347), Plate = Ink.Hex(0x070B12, 0.58);

        public void Reset() { _splitAge = _goAge = _offAge = _missAge = 99; _shown = 0; }

        public void Draw(Ui ui, Race race, Settings s, Profile profile, double dt, double show)
        {
            var sim = race.Sim; var e = race.Now; ui.Alpha = show; Span<char> b = stackalloc char[24]; _splitAge += dt; _goAge += dt; _offAge += dt; _missAge += dt; double cx = ui.W * 0.5; if (e.Restarted) { _splitAge = 99; _goAge = 99; _missAge = 99; } if (e.Missed) { _missAge = 0; _splitAge = 99; } if (e.Go) _goAge = 0; if (e.OutOfBounds) _offAge = 0; if (e.Respawned) { _offAge = 99; _missAge = 99; }
            if (e.Checkpoint) { _split = e.SplitDelta; _splitTime = e.Split; _splitDelta = e.HasDelta; _splitAge = 0; }
            // clock
            Box plate = Box.At(cx, 64, 356, 88); ui.Rect(plate, Plate, 14, 0, 0, Widgets.Lean); int n = Fmt.Time(b, race.Clock); ui.Text(b.Slice(0, n), cx, 64, 74, Ink.White, Face.Digits, 0.5, 0.08);
            // progress with the rival
            double len = Math.Max(1, race.Track.Data.Routes[0].Length), at = DM.Clamp01(sim.Tracker.Position.Distance / len); Box bar = new Box(cx - 178, 116, 356, 7); ui.Rect(bar, new Ink(0, 0, 0, 0.45f), 3.5); ui.Rect(new Box(bar.X, bar.Y, bar.W * at, bar.H), Ink.Hex(ui.Accent), 3.5); foreach (var g in race.Track.Data.Gates) if (g.Kind == GateKind.Checkpoint) ui.Rect(Box.At(bar.X + bar.W * DM.Clamp01(g.Progress / len), bar.CY, 4, 15), Ink.White.Fade(0.8), 2);
            if (race.Ghosts[0].Run != null && s.Ghost != GhostChoice.None) { double gx = bar.X + bar.W * DM.Clamp01(race.Ghosts[0].Frame.Distance / len); ui.Icon("ghost", gx, bar.CY + 22, 26, Ink.White.Fade(0.8), 0.5); }
            // the opponent: ghost, splits and live difference all refer to this time
            if (race.Reference != null && sim.Phase != RacePhase.Finished) { double y = 64, x = plate.X - 34; bool medal = race.ReferenceTier > Medal.None; ui.Icon(medal ? "medal" : "flag", x, y, medal ? 44 : 36, medal ? Widgets.Medals(race.ReferenceTier) : Ink.White.Fade(0.92), 0.5); n = Fmt.Time(b, race.Reference.Time); ui.Halo(b.Slice(0, n), x - 32, y, 34, Ink.White.Fade(0.92), Face.Bold, 1); }
            // live difference
            if (s.LiveDelta && race.HasLive && _splitAge > 2.4) { n = Fmt.Delta(b, race.LiveDelta, 2); ui.Halo(b.Slice(0, n), plate.R + 32, 64, 38, race.LiveDelta <= 0 ? Ahead : Behind, Face.Bold, 0); }
            // checkpoint splash
            if (_splitAge < 2.4)
            {
                double k = DM.Smooth(_splitAge / 0.16) * DM.Smooth((2.4 - _splitAge) / 0.3), grow = 1 + 0.22 * Math.Exp(-_splitAge * 11); ui.Alpha = show * k; if (_splitDelta) { Ink c = _split <= 0 ? Ahead : Behind; n = Fmt.Delta(b, _split); Box p = Box.At(cx, 192, 330 * grow, 84 * grow); ui.Rect(p, new Ink(c.r * 0.55f, c.g * 0.55f, c.b * 0.55f, 0.88f), 14, 0, 0, Widgets.Lean); ui.Text(b.Slice(0, n), cx, 192, 62 * grow, Ink.White, Face.Digits, 0.5, 0.08); n = Fmt.Time(b, _splitTime); ui.Halo(b.Slice(0, n), cx, 258, 34, Ink.White.Fade(0.9), Face.Bold, 0.5); }
                else { n = Fmt.Time(b, _splitTime); Box p = Box.At(cx, 192, 300 * grow, 80 * grow); ui.Rect(p, Ink.Hex(ui.Accent, 0.75), 14, 0, 0, Widgets.Lean); ui.Text(b.Slice(0, n), cx, 192, 58 * grow, Ink.Hex(0x06121A), Face.Digits, 0.5, 0.08); } ui.Alpha = show;
            }
            Speed(ui, race, s, dt, b); Start(ui, race, show, cx);
            if (_offAge < 0.7) { double k = DM.Smooth(_offAge / 0.12); ui.Halo("OFF TRACK", cx, 420, 96, Behind.Fade(k), Face.Bold, 0.5, 0.12, 0.06); }
            if (_missAge < 2.6) { double k = DM.Smooth(_missAge / 0.14) * DM.Smooth((2.6 - _missAge) / 0.35), grow = 1 + 0.18 * Math.Exp(-_missAge * 10); ui.Alpha = show * k; Box p = Box.At(cx, 206, 620 * grow, 92 * grow); ui.Rect(p, Behind.Fade(0.92), 14, 0, 0, Widgets.Lean); ui.Text("CHECKPOINT MISSED", cx, 206, 56 * grow, Ink.White, Face.Bold, 0.5, 0.12, 0.05); ui.Alpha = show; }
            if (s.Tips && profile.For(race.Track.Info.Id).Runs < 3) Tips(ui, race, s, dt, show); ui.Alpha = 1;
        }

        private void Speed(Ui ui, Race race, Settings s, double dt, Span<char> b)
        {
            double kmh = race.Car.Speed * 3.6 * (s.Mph ? 0.621371 : 1), cx = ui.W * 0.5, y = ui.H - 100; _shown += (kmh - _shown) * (1 - Math.Exp(-dt * 30)); ref VehicleState c = ref race.Sim.Car.S; double hot = DM.Clamp01(race.Car.Boost > 0 ? 1 : race.Car.Slipdrive); Ink col = Ink.Lerp(Ink.White, race.Car.Boost > 0 ? Ink.Hex(0xFFB52E) : Ink.Hex(0x59C8FF), ui.Anim("hot", hot, 14));
            ui.Rect(new Box(cx - 184, ui.H - 164, 368, 176), Plate.Fade(0.78), 18, 0, 0, Widgets.Lean); int n = Fmt.Int(b, (long)Math.Round(_shown)); ui.Halo(b.Slice(0, n), cx + 64, y, 108, col, Face.Digits, 1, 0.08, 0, 0.5); ui.Halo(s.Mph ? "mph" : "km/h", cx + 80, y + 22, 30, Ink.White.Fade(0.85), Face.Bold, 0, 0.08); char gear = (char)('1' + Math.Min(8, c.Gear)); b[0] = gear; ui.Halo(b.Slice(0, 1), cx + 82, y - 24, 42, Ink.Hex(ui.Accent), Face.Digits, 0, 0.08);
            // revs in segments, the last ones red
            const int N = 26; double rpm = DM.Clamp01((c.Rpm - 0.15) / 0.85), sw = 13, x0 = cx - N * sw * 0.5; for (int i = 0; i < N; i++) { double f = (i + 0.5) / N; bool on = f < rpm; Ink k = on ? (f > 0.86 ? Behind : f > 0.7 ? Ink.Hex(0xFFC93C) : Ink.White) : new Ink(0, 0, 0, 0.42f); double h = 9 + 9 * f; ui.Rect(new Box(x0 + i * sw, ui.H - 26 - h, sw - 4, h), k, 1.5, 0, 0, Widgets.Lean); }
            // What the tyres still carry, and whether the engine runs. The bar empties as they dry, thaw or as the engine comes back.
            double sy = ui.H - 142; State(ui, "off", "ENGINE OFF", c.EngineCut > 0 ? 1 : 0, Behind, cx + 206, ref sy); State(ui, "icy", "ICY TYRES", c.Icy, Ink.Hex(0x9BE7FF), cx + 206, ref sy); State(ui, "wet", "WET TYRES", c.Wet, Ink.Hex(0x3FA9FF), cx + 206, ref sy);
            // drift and slipdrive are the two techniques worth a word
            double dr = ui.Anim("drift", race.Car.Slide > 0.55 && race.Car.Ground > 0 && race.Car.Speed > 18 ? 1 : 0, 10), sl = ui.Anim("slipd", race.Car.Slipdrive > 0.25 ? 1 : 0, 10); if (sl > 0.02) ui.Halo("SLIPDRIVE", cx, y - 84, 32, Ink.Hex(0x59C8FF, sl), Face.Bold, 0.5, 0.12, 0.10); else if (dr > 0.02) ui.Halo("DRIFT", cx, y - 84, 28, Ink.White.Fade(dr * 0.85), Face.Bold, 0.5, 0.12, 0.14);
        }

        private static void State(Ui ui, string id, string word, double level, Ink col, double x, ref double y)
        {
            double k = ui.Anim(id, level > 0.04 ? 1 : 0, 11); if (k < 0.02) return; Box r = new Box(x + 14 * (1 - k), y, 218, 50); double was = ui.Alpha; ui.Alpha = was * k;
            ui.Rect(r, Plate.Fade(0.92), 10, 0, 0, Widgets.Lean); ui.Text(word, r.X + 18, r.Y + 20, 27, col, Face.Bold, 0, 0.06); ui.Rect(new Box(r.X + 16, r.Y + 36, r.W - 34, 6), new Ink(0, 0, 0, 0.45f), 3); ui.Rect(new Box(r.X + 16, r.Y + 36, (r.W - 34) * DM.Clamp01(level), 6), col, 3); ui.Alpha = was; y += 58 * k;
        }

        private void Start(Ui ui, Race race, double show, double cx)
        {
            var sim = race.Sim; if (sim.Phase == RacePhase.Countdown) { double t = (sim.Tick + race.Alpha + sim.CountdownTicks) / sim.CountdownTicks * 3; for (int i = 0; i < 3; i++) { double k = DM.Clamp01((t - i) * 9), pop = 1 + 0.25 * Math.Exp(-Math.Max(0, t - i) * 7) * k; Box r = Box.At(cx + (i - 1) * 118, 330, 96 * pop, 56 * pop); ui.Rect(r, Ink.Black.Fade(0.45), 10, 0, 0, Widgets.Lean); ui.Rect(r, Ink.Hex(0xFF4A3D, k), 10, 0, 0, Widgets.Lean); if (k > 0) ui.Rect(r.Grow(26), Ink.Hex(0xFF4A3D, 0.25 * k), 30, 0, 40, Widgets.Lean); } }
            else if (_goAge < 0.9) { double k = 1 - DM.Smooth((_goAge - 0.35) / 0.55), pop = 1 + 0.35 * Math.Exp(-_goAge * 9) + _goAge * 0.12; for (int i = 0; i < 3; i++) ui.Rect(Box.At(cx + (i - 1) * 118 * pop, 330, 96 * pop, 56 * pop), Ink.Hex(0x38E08C, k * 0.95), 10, 0, 0, Widgets.Lean); ui.Halo("GO", cx, 440, 120 * pop, Ink.White.Fade(k), Face.Bold, 0.5, 0.12, 0.05); }
        }

        /// <summary>Behind the pause menu no advice is shown.</summary>
        public bool Quiet;

        /// <summary>
        /// Advice on the first runs of a track. What is about a control stands beside it, everything else above the road, and always a moment
        /// before it is needed. Advice for the next place waits until the last one is behind the car, as long as there is time left to read it.
        /// </summary>
        private void Tips(Ui ui, Race race, Settings s, double dt, double show)
        {
            var tips = race.Track.Data.Tips; double d = race.Sim.Tracker.Position.Distance, v = race.Car.Speed; int want = -1; if (_tipAt >= tips.Count) _tipAt = -1;
            if (!Quiet && race.Sim.Phase != RacePhase.Finished) for (int i = 0; i < tips.Count; i++)
                {
                    double at = tips[i].Distance, from = at - Math.Max(60, v * 2.6); if (i > 0) from = Math.Max(from, Math.Min(tips[i - 1].Distance + v * 0.9, at - v * 1.3));
                    if (d > from && d < at + Math.Max(25, v * 0.9)) want = i;
                }
            if (want != _tipAt) { _tip -= dt * 5; if (_tip <= 0) { _tipAt = want; _tip = 0; } } else _tip = Math.Min(1, _tip + dt * 4);
            if (_tipAt < 0 || _tip <= 0) return;
            string icon = tips[_tipAt].Icon, a = tips[_tipAt].Text; double k = DM.Smooth(_tip), low = 1 - k; ui.Alpha = show * k; const double Size = 36;
            if (icon == null)
            {
                double w = ui.Measure(a, Size) + 76; Box r = Box.At(ui.W * 0.5, 326 - 18 * low, w, 72); ui.Rect(r, Plate.Fade(1.25), 12, 0, 0, Widgets.Lean); ui.Rect(new Box(r.X + 4, r.Y + 14, 8, r.H - 28), Ink.Hex(ui.Accent), 3, 0, 0, Widgets.Lean); ui.Text(a, r.CX + 6, r.CY, Size, Ink.White, Face.Bold, 0.5);
            }
            else
            {
                if (icon == "slide") a = s.Steer == SteerMode.Slide ? "Slide this thumb to steer" : s.Steer == SteerMode.Tilt ? "Turn the phone like a wheel" : "Steer with the arrows";
                bool top = icon == "restart", right = top || (icon == "brake") != s.Mirror; double w = ui.Measure(a, Size) + 122; Box r = new Box(right ? ui.Safe.R - 40 - w : ui.Safe.X + 40, (top ? 190 : 640) + 26 * low * (top ? -1 : 1), w, 78);
                ui.Rect(r, Ink.Hex(ui.Accent), 39); ui.Icon(icon, r.X + 48, r.CY, 40, Ink.Hex(0x06121A)); ui.Text(a, r.X + 86, r.CY, Size, Ink.Hex(0x06121A), Face.Bold);
            }
            ui.Alpha = show;
        }
    }
}
