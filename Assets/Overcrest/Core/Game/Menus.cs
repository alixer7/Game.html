using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    /// <summary>All screens outside the race itself.</summary>
    public sealed class Menus
    {
        private readonly App _a; private int _tab; private bool _options; private double _resultAge;
        private static readonly string[] Steering = { "Slide", "Buttons", "Tilt" }, GhostNames = { "None", "My best", "Next medal", "Crest" }, Cameras = { "Near", "Far", "Nose" }, Qualities = { "Auto", "Fast", "Balanced", "High", "Ultra" }, Rates = { "60", "90", "120" }, Tabs = { "Controls", "Race", "Picture", "Sound" }, Icons = { "wheel", "flag", "camera", "speaker" };

        // The track last looked at in each series, and every track's own colour.
        private readonly string[] _last = new string[Campaign.Series.Length]; private readonly Dictionary<string, uint> _colours = new Dictionary<string, uint>();
        private uint Colour(TrackInfo t) { if (!_colours.TryGetValue(t.Id, out uint c)) _colours[t.Id] = c = Theme.For(t).Accent; return c; }

        public Menus(App a) { _a = a; }

        public void Splash(Ui ui) { double k = 0.6 + 0.4 * DM.Sin(ui.Time * 4); ui.Icon("mark", ui.W * 0.5, ui.H * 0.42, 190, Ink.White.Fade(k)); ui.Text("OVERCREST", ui.W * 0.5, ui.H * 0.60, 92, Ink.White, Face.Bold, 0.5, 0.16, 0.12); Busy(ui, ui.W * 0.5, ui.H * 0.70, 360); }
        private static void Busy(Ui ui, double cx, double y, double w) { double t = ui.Time * 0.9 % 1.3 - 0.15, a = DM.Clamp01(t - 0.15), b = DM.Clamp01(t + 0.15); ui.Rect(Box.At(cx, y, w, 6), new Ink(1, 1, 1, 0.16f), 3); ui.Rect(new Box(cx - w * 0.5 + w * a, y - 3, w * (b - a), 6), Ink.Hex(ui.Accent), 3); }

        public void Draw(Ui ui, double dt)
        {
            Shade(ui); if (_a.Page == Page.Home) Home(ui, dt); else if (_a.Page == Page.Garage) Garage(ui, dt); else Options(ui, dt, false);
        }

        /// <summary>Darker edges behind text, clear in the middle.</summary>
        private void Shade(Ui ui) { Ink d = Ink.Hex(0x05080D); ui.Rect(new Box(-4, -4, ui.W + 8, 260), d.Fade(0.72), d.Fade(0), 0, 0, 0, 0, false); ui.Rect(new Box(-4, ui.H - 520, ui.W + 8, 524), d.Fade(0), d.Fade(0.88), 0, 0, 0, 0, false); ui.Rect(new Box(-4, 0, ui.W * 0.5, ui.H), d.Fade(0.72), d.Fade(0), 0, 0, 0, 0, true); }

        // ---------------------------------------------------------------- home

        private void Home(Ui ui, double dt)
        {
            var tracks = Campaign.Tracks; var sel = App.FindTrack(_a.Wanted); int at = Array.IndexOf(tracks, sel); double L = ui.Safe.X + 56, R = ui.Safe.R - 56; ui.Icon("mark", L + 40, 76, 86, Ink.White); ui.Text("OVERCREST", L + 104, 78, 56, Ink.White, Face.Bold, 0, 0.16, 0.10);
            int got = 0; foreach (var t in tracks) got += _a.MedalOf(t.Id); if (Widgets.Round(ui, "gear", R - 48, 76, 96, "gear")) { _tab = 0; _a.Go(Page.Options); } if (Widgets.Round(ui, "garage", R - 160, 76, 96, "car")) _a.Go(Page.Garage); double gw = ui.Text(got + " / " + tracks.Length * 4, R - 238, 76, 40, Ink.White, Face.Bold, 1); ui.Icon("trophy", R - 238 - gw - 40, 76, 50, Widgets.Medals(Medal.GoldTier));
            // the chosen track
            double slide = ui.Anim("home", at, 14, at), k = 1 - Math.Min(1, Math.Abs(slide - at) * 2); ui.Alpha = 0.25 + 0.75 * k; double x = L + 6 + (1 - k) * 40 * Math.Sign(at - slide); uint accent = Colour(sel); ui.Accent = accent;
            ui.Rect(new Box(x + 2, 354, 10, 36), Ink.Hex(accent), 2, 0, 0, Widgets.Lean); int set = Campaign.SeriesOf(sel); var row0 = Array.FindAll(tracks, t => Campaign.SeriesOf(t) == set); _last[set] = sel.Id;
            ui.Halo("TRACK " + (Array.IndexOf(row0, sel) + 1) + "  ·  " + Theme.Names[sel.Theme].ToUpperInvariant(), x + 28, 372, 32, Ink.White, Face.Bold, 0, 0, 0.10); double big = 150; ui.Text(sel.Name.ToUpperInvariant(), x - 4, 470, big, Ink.White, Face.Bold, 0, 0.12, 0.01, ui.W * 0.46); ui.Halo(sel.Tagline, x, 574, 40, Ink.White.Fade(0.92), Face.Text, 0);
            double cx = x; for (int i = 0; i < 5; i++) ui.Rect(new Box(cx + i * 40, 636, 30, 18), i < sel.Difficulty ? Ink.Hex(accent) : new Ink(1, 1, 1, 0.2f), 4, 0, 0, Widgets.Lean); cx += 5 * 40 + 26; foreach (string s in sel.Surfaces) { double w = ui.Measure(s, 27) + 36; ui.Rect(new Box(cx, 624, w, 42), new Ink(1, 1, 1, 0.14f), 21); ui.Text(s, cx + 18, 645, 27, Ink.White); cx += w + 12; } ui.Alpha = 1;
            // times
            double pw = 480; Box p = new Box(R - pw, 168, pw, 470); Widgets.Card(ui, p); double crest = _a.CrestTimes.TryGetValue(sel.Id, out double ct) ? ct : 0; _a.Profile.Records.TryGetValue(sel.Id, out Record rec); double best = rec != null ? rec.Best : 0; int have = _a.MedalOf(sel.Id); double y = p.Y + 62; ui.Text("BEST TIME", p.X + 34, y, 28, Widgets.Soft, Face.Bold, 0, 0, 0.06); ui.Text(best > 0 ? Fmt.Time(best) : "–", p.R - 34, y, 52, Ink.White, Face.Bold, 1, 0.08); y += 50; ui.Rect(new Box(p.X + 28, y, p.W - 56, 2), Widgets.Hair); y += 44;
            // whoever has the crest gets to see what is still faster
            bool apex = have == 4 && _a.ApexTimes.ContainsKey(sel.Id); double row = apex ? 53 : 64; if (apex) { double at5 = _a.ApexTimes[sel.Id]; bool on = best <= at5; y -= 8; ui.Icon("star", p.X + 58, y, 46, Ink.Hex(ui.Accent, on ? 1 : 0.5)); ui.Text("Apex", p.X + 100, y, 34, on ? Ink.White : Widgets.Dim); ui.Text(Fmt.Time(at5), p.R - 34, y, 36, on ? Ink.White : Widgets.Dim, Face.Bold, 1); y += row; }
            for (int t = 4; t >= 1; t--) { bool on = have >= t; ui.Icon("medal", p.X + 58, y, 50, Widgets.Medals(t, on ? 1 : 0.38)); ui.Text(Medal.Names[t], p.X + 100, y, 34, on ? Ink.White : Widgets.Dim); ui.Text(crest > 0 ? Fmt.Time(Medal.Time(crest, t), t == 4 ? 3 : 1) : "–", p.R - 34, y, 36, on ? Ink.White : Widgets.Dim, Face.Bold, 1); y += row; } ui.Text(rec != null && rec.Starts > 0 ? rec.Starts + (rec.Starts == 1 ? " start" : " starts") + "  ·  " + rec.Runs + (rec.Runs == 1 ? " finish" : " finishes") : "Not raced yet", p.CX, p.B - 36, 27, Widgets.Dim, Face.Text, 0.5);
            bool busy = _a.Loading; if (Widgets.Primary(ui, "race", new Box(R - pw + 10, 668, pw - 20, 138), busy ? "LOADING" : "RACE", busy ? null : "play", true, busy ? 1 : -1)) _a.Go(Page.Race);
            // the two series, and all tracks of the one that is open
            double gap = 18, cw = Math.Min(400, (R - L - gap * (row0.Length - 1)) / row0.Length), ch = 178, cy = ui.H - 44 - ch, tx = L;
            for (int i = 0; i < Campaign.Series.Length; i++)
            {
                bool on = i == set; int won = 0, all = 0; foreach (var t in tracks) if (Campaign.SeriesOf(t) == i) { won += _a.MedalOf(t.Id); all += 4; } string name = Campaign.Series[i].ToUpperInvariant(), count = won + "/" + all; double nw = ui.Measure(name, 34, Face.Bold, 0.08), w = nw + 22 + ui.Measure(count, 27); Box q = new Box(tx - 14, cy - 104, w + 28, 88);
                if (ui.Press("series" + i, q, out double d) && !on) { string id = _last[i]; if (id == null) foreach (var t in tracks) if (Campaign.SeriesOf(t) == i) { id = t.Id; break; } _a.Select(id); }
                double y1 = cy - 58; ui.Text(name, tx, y1, 34, on ? Ink.White : Widgets.Soft.Fade(0.75 + 0.25 * d), Face.Bold, 0, 0.12, 0.08); ui.Text(count, tx + nw + 22, y1 + 2, 27, on ? Ink.Hex(accent) : Widgets.Dim); double line = ui.Anim("series" + i, on ? 1 : 0, 14, on ? 1 : 0); if (line > 0.01) ui.Rect(new Box(tx, y1 + 26, w * line, 5), Ink.Hex(accent), 2); tx += w + 64;
            }
            for (int i = 0; i < row0.Length; i++)
            {
                var t = row0[i]; bool on = t == sel; double up = ui.Anim("card" + t.Id, on ? 1 : 0, 16, on ? 1 : 0); Box c = new Box(L + i * (cw + gap), cy - up * 14, cw, ch + up * 14); if (ui.Press("track" + t.Id, c, out double d)) { if (on) _a.Go(Page.Race); else _a.Select(t.Id); } c = c.Grow(-4 * d); Ink ac = Ink.Hex(Colour(t)); ui.Rect(c, Ink.Hex(0x0B111A, 0.86), 22); ui.Rect(c, ac.Fade(0.10 + 0.34 * up), ac.Fade(0), 22, 0, 0, 0, false); ui.Rect(c, on ? ac : Widgets.Hair, 22, on ? 4 : 2);
                ui.Text((i + 1).ToString(), c.X + 24, c.Y + 44, 40, ac, Face.Bold, 0, 0.12); int m = _a.MedalOf(t.Id); if (m > 0) ui.Icon("medal", c.R - 38, c.Y + 44, 46, Widgets.Medals(m)); ui.Text(t.Name, c.X + 22, c.Y + 100, 36, Ink.White, Face.Bold, 0, 0.06, 0, cw - 38); double b = _a.Profile.Records.TryGetValue(t.Id, out Record r) ? r.Best : 0; ui.Text(b > 0 ? Fmt.Time(b) : "no time yet", c.X + 22, c.Y + 144, 29, b > 0 ? Widgets.Soft : Widgets.Dim, Face.Text, 0, 0, 0, cw - 38);
            }
        }

        // ---------------------------------------------------------------- garage

        private void Garage(Ui ui, double dt)
        {
            double L = ui.Safe.X + 56, R = ui.Safe.R - 56; if (Widgets.Round(ui, "back", L + 48, 76, 96, "back")) _a.Go(Page.Home); ui.Text("GARAGE", L + 130, 78, 56, Ink.White, Face.Bold, 0, 0.16, 0.08); var looks = CarLook.All; int n = looks.Length; double s = Math.Min(150, (R - L - 80) / n - 18), w = n * (s + 18) - 18, x = ui.W * 0.5 - w * 0.5, y = ui.H - 90 - s; var set = _a.Profile.Set;
            ui.Text(looks[set.Look].Name.ToUpperInvariant(), ui.W * 0.5, y - 84, 72, Ink.White, Face.Bold, 0.5, 0.12, 0.04); ui.Text("No. " + looks[set.Look].Number, ui.W * 0.5, y - 32, 32, Widgets.Soft, Face.Text, 0.5);
            for (int i = 0; i < n; i++) { bool on = set.Look == i; double up = ui.Anim("look" + i, on ? 1 : 0, 16, on ? 1 : 0); Box b = new Box(x + i * (s + 18), y - up * 10, s, s); if (ui.Press("lk" + i, b, out double d) && !on) { set.Look = i; _a.Touch(); } b = b.Grow(-4 * d); ui.Rect(b, Ink.Hex(looks[i].Main), 26); ui.Rect(new Box(b.X, b.Y + s * 0.70, b.W, b.H - s * 0.70), Ink.Hex(looks[i].Second), 26); ui.Rect(new Box(b.X, b.Y + s * 0.62, b.W, s * 0.12), Ink.Hex(looks[i].Accent), 0); ui.Rect(b, on ? Ink.White : new Ink(1, 1, 1, 0.25f), 26, on ? 6 : 2); }
            ui.Grab("spin", new Box(0, 150, ui.W, y - 260));
        }

        // ---------------------------------------------------------------- settings

        private void Options(Ui ui, double dt, bool inRace)
        {
            var s = _a.Profile.Set; double L = ui.Safe.X + 56, R = ui.Safe.R - 56; ui.Rect(new Box(-4, -4, ui.W + 8, ui.H + 8), Ink.Hex(0x05080D, inRace ? 0.2 : 0.55)); if (Widgets.Round(ui, "back", L + 48, 76, 96, "back")) { if (inRace) _options = false; else _a.Go(Page.Home); _a.Flush(); } ui.Text("SETTINGS", L + 130, 78, 56, Ink.White, Face.Bold, 0, 0.16, 0.08);
            for (int i = 0; i < Tabs.Length; i++) { Box t = new Box(L, 190 + i * 118, 330, 100); bool on = _tab == i; if (ui.Press("tab" + i, t, out double d)) _tab = i; ui.Rect(t, on ? Ink.Hex(ui.Accent) : Widgets.PanelLight.Fade(0.8 + 0.2 * d), 20); Ink c = on ? Ink.Hex(0x06121A) : Ink.White; ui.Icon(Icons[i], t.X + 56, t.CY, 46, c); ui.Text(Tabs[i], t.X + 100, t.CY, 38, c, Face.Bold); }
            Box p = new Box(L + 366, 190, R - L - 366, 840); Widgets.Card(ui, p); double x = p.X + 44, w = p.W - 88, y = p.Y + 30, h = 90; Box Row() { var b = new Box(x, y, w, h); y += h; ui.Rect(new Box(x, y - 1, w, 2), new Ink(1, 1, 1, 0.06f)); return b; } bool ch = false;
            if (_tab == 0)
            {
                int m = (int)s.Steer; if (Widgets.Choice(ui, "o.steer", Row(), "Steering", Steering, ref m)) { s.Steer = (SteerMode)m; ch = true; } ch |= Widgets.Slider(ui, "o.sens", Row(), "Sensitivity", ref s.Sensitivity); ch |= Widgets.Slider(ui, "o.curve", Row(), "Fine control near centre", ref s.Curve); ch |= Widgets.Toggle(ui, "o.auto", Row(), "Automatic throttle", ref s.AutoGas); ch |= Widgets.Slider(ui, "o.size", Row(), "Pedal size", ref s.ButtonSize); ch |= Widgets.Slider(ui, "o.alpha", Row(), "Control visibility", ref s.ButtonAlpha); ch |= Widgets.Toggle(ui, "o.mirror", Row(), "Swap sides", ref s.Mirror); ch |= Widgets.Toggle(ui, "o.haptic", Row(), "Vibration", ref s.Haptics);
            }
            else if (_tab == 1)
            {
                int g = (int)s.Ghost; if (Widgets.Choice(ui, "o.ghost", Row(), "Race against", GhostNames, ref g)) { s.Ghost = (GhostChoice)g; ch = true; _a.Rivals(); } ch |= Widgets.Toggle(ui, "o.live", Row(), "Live time difference", ref s.LiveDelta); ch |= Widgets.Toggle(ui, "o.stand", Row(), "Respawn standing still", ref s.Standing); ch |= Widgets.Choice(ui, "o.cam", Row(), "Camera", Cameras, ref s.Camera); ch |= Widgets.Slider(ui, "o.shake", Row(), "Camera shake", ref s.Shake); ch |= Widgets.Toggle(ui, "o.mph", Row(), "Speed in mph", ref s.Mph); ch |= Widgets.Toggle(ui, "o.tips", Row(), "Tips on the first runs", ref s.Tips);
            }
            else if (_tab == 2)
            {
                int q = s.Quality + 1; if (Widgets.Choice(ui, "o.q", Row(), "Quality", Qualities, ref q)) { s.Quality = q - 1; ch = true; } int f = s.Fps >= 120 ? 2 : s.Fps >= 90 ? 1 : 0; if (Widgets.Choice(ui, "o.fps", Row(), "Frame rate", Rates, ref f)) { s.Fps = f == 2 ? 120 : f == 1 ? 90 : 60; ch = true; } double sc = (s.Scale - 0.5) * 2; if (Widgets.Slider(ui, "o.scale", Row(), "Resolution", ref sc, v => Math.Round(50 + v * 50).ToString("0") + "%")) { s.Scale = 0.5 + sc * 0.5; ch = true; } ch |= Widgets.Toggle(ui, "o.showfps", Row(), "Show frame rate", ref s.ShowFps); y += 24; ui.Paragraph("Auto picks a quality level that suits this device. A higher frame rate needs a display that supports it and drains the battery faster.", x, y + 20, w, 29, Widgets.Dim);
            }
            else { ch |= Widgets.Slider(ui, "o.master", Row(), "Everything", ref s.Master); ch |= Widgets.Slider(ui, "o.music", Row(), "Music", ref s.Music); ch |= Widgets.Slider(ui, "o.engine", Row(), "Engine", ref s.Engine); ch |= Widgets.Slider(ui, "o.fx", Row(), "Effects", ref s.Effects); }
            if (ch) { _a.Touch(); _a.SettingsChanged = true; }
        }

        /// <summary>Closes the settings if they are open on top of a race.</summary>
        public bool CloseOptions() { if (!_options) return false; _options = false; return true; }

        // ---------------------------------------------------------------- pause and results

        public void Pause(Ui ui, double dt)
        {
            ui.Rect(new Box(-4, -4, ui.W + 8, ui.H + 8), Ink.Hex(0x05080D, 0.62)); if (_options) { Options(ui, dt, true); return; } double cx = ui.W * 0.5, w = 520, h = 112, y = 330; ui.Text("PAUSED", cx, 220, 92, Ink.White, Face.Bold, 0.5, 0.14, 0.08); ui.Text(_a.Track.Info.Name, cx, 290, 36, Widgets.Soft, Face.Text, 0.5);
            if (Widgets.Primary(ui, "p.go", new Box(cx - w / 2, y + 20, w, h + 14), "RESUME", "play")) _a.Paused = false; y += h + 60; if (Widgets.Secondary(ui, "p.re", new Box(cx - w / 2, y, w, h), "RESTART", "restart")) _a.RestartRace(); y += h + 26; if (Widgets.Secondary(ui, "p.set", new Box(cx - w / 2, y, w, h), "SETTINGS", "gear")) { _options = true; _tab = 0; } y += h + 26; if (Widgets.Secondary(ui, "p.quit", new Box(cx - w / 2, y, w, h), "TRACKS", "home")) _a.Go(Page.Home);
        }

        public void OpenResults() { _resultAge = 0; }

        public void Results(Ui ui, double dt)
        {
            _resultAge += dt; double k = 1 - Math.Exp(-_resultAge * 7), R = ui.Safe.R - 56, w = 690; ui.OffX = (1 - k) * 320; ui.Alpha = DM.Clamp01(k * 1.3); Ink d = Ink.Hex(0x05080D); ui.Rect(new Box(R - w - 300, -4, ui.W - R + w + 700, ui.H + 8), d.Fade(0), d.Fade(0.85), 0, 0, 0, 0, true); Box p = new Box(R - w, 60, w, 720); Widgets.Card(ui, p); var t = _a.Track; double crest = t.Crest; int m = _a.FinalMedal; double x = p.X + 44, y = p.Y + 66;
            ui.Text(t.Info.Name.ToUpperInvariant(), x, y, 34, Ink.Hex(ui.Accent), Face.Bold, 0, 0, 0.06); if (_a.NewRecord) { double pl = 0.85 + 0.15 * DM.Sin(ui.Time * 6); string tx = _a.PreviousBest > 0 ? "NEW RECORD" : "FIRST TIME SET"; double tw = ui.Measure(tx, 28, Face.Bold, 0.04) + 40; ui.Rect(new Box(p.R - 40 - tw, y - 24, tw, 48), Ink.Hex(0x38E08C, pl), 12, 0, 0, Widgets.Lean); ui.Text(tx, p.R - 40 - tw / 2, y, 28, Ink.Hex(0x06121A), Face.Bold, 0.5, 0.1, 0.04); }
            y += 104; ui.Text(Fmt.Time(_a.FinalTime), x, y, 128, Ink.White, Face.Digits, 0, 0.08); if (_a.PreviousBest > 0) { double df = _a.FinalTime - _a.PreviousBest; ui.Text(Fmt.Delta(df), p.R - 40, y + 4, 46, df <= 0 ? Ink.Hex(0x38E08C) : Ink.Hex(0xFF5347), Face.Bold, 1); }
            y += 92; ui.Rect(new Box(x, y, w - 88, 2), Widgets.Hair); y += 58;
            for (int i = 4; i >= 1; i--) { bool on = m >= i, fresh = on && i > _a.PreviousMedal; double at = 0.35 + (i - 1) * 0.14, pop = fresh ? DM.Smooth((_resultAge - at) / 0.22) : 1, grow = fresh ? 1 + 0.9 * (1 - pop) : 1; double yy = y + (4 - i) * 66; if (fresh && pop > 0) ui.Rect(new Box(x - 14, yy - 31, w - 60, 62), Widgets.Medals(i, 0.16 * pop), 14); ui.Icon("medal", x + 28, yy, 52 * grow, Widgets.Medals(i, on ? pop : 0.32)); ui.Text(Medal.Names[i], x + 76, yy, 36, on ? Ink.White : Widgets.Dim, on ? Face.Bold : Face.Text); double need = Medal.Time(crest, i); ui.Text(Fmt.Time(need, i == 4 ? 3 : 1), x + 330, yy, 36, on ? Ink.White : Widgets.Dim, Face.Bold); if (!on && crest > 0) ui.Text(Fmt.Delta(_a.FinalTime - need, 2), p.R - 40, yy, 34, Ink.Hex(0xFF8A7A), Face.Text, 1); else if (on) ui.Icon("check", p.R - 60, yy, 38, Ink.Hex(0x38E08C)); }
            y += 4 * 66 + 6; ui.Rect(new Box(x, y, w - 88, 2), Widgets.Hair); y += 42; var rec = _a.Profile.For(t.Info.Id); double ax = m == 4 && _a.Track.Apex != null ? _a.FinalTime - _a.Track.Apex.Time : 0; string line = m == 4 && _a.Track.Apex != null ? (ax <= 0 ? "Faster than the apex run" : "Apex run " + Fmt.Time(_a.Track.Apex.Time) + ", " + Fmt.Delta(ax) + " to go") : _a.FinalPlace < 0 ? "Not among your best " + Record.Keep : _a.FinalPlace == 0 ? "Best of " + rec.Runs + (rec.Runs == 1 ? " run" : " runs") : "Your number " + (_a.FinalPlace + 1) + ", best is " + Fmt.Time(rec.Best); ui.Text(line, x, y, 32, Widgets.Soft);
            if (Widgets.Primary(ui, "r.go", new Box(R - w + 8, 806, w - 16, 128), "TRY AGAIN", "restart")) { ui.OffX = 0; _a.RestartRace(); return; } double bw = (w - 16 - 20) / 2; var all = Campaign.Tracks; int me = Array.IndexOf(all, t.Info); if (Widgets.Secondary(ui, "r.home", new Box(R - w + 8, 952, bw, 92), "TRACKS", "home", 36)) _a.Go(Page.Home); else if (Widgets.Secondary(ui, "r.next", new Box(R - w + 28 + bw, 952, bw, 92), "NEXT", "next", 36)) { _a.Go(Page.Home); _a.Select(all[(me + 1) % all.Length].Id); }
            ui.OffX = 0; ui.Alpha = 1;
        }
    }
}
