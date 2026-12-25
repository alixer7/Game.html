using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    public struct Box
    {
        public double X, Y, W, H;
        public Box(double x, double y, double w, double h) { X = x; Y = y; W = w; H = h; }
        public double R { get { return X + W; } }
        public double B { get { return Y + H; } }
        public double CX { get { return X + W * 0.5; } }
        public double CY { get { return Y + H * 0.5; } }
        public bool Has(double x, double y) { return x >= X && x <= X + W && y >= Y && y <= Y + H; }
        public Box Grow(double d) { return new Box(X - d, Y - d, W + 2 * d, H + 2 * d); }
        public static Box At(double cx, double cy, double w, double h) { return new Box(cx - w * 0.5, cy - h * 0.5, w, h); }
    }

    public enum TouchPhase : byte { Began, Held, Ended }

    /// <summary>A finger (or the mouse) in screen pixels, origin at the bottom left like the engine reports it.</summary>
    public struct Finger { public int Id; public double X, Y; public TouchPhase Phase; }

    /// <summary>
    /// Immediate mode interface: every frame the screens describe themselves again and this class turns that into one
    /// mesh. Units are 1/1080 of the screen height with the origin at the top left, so layouts are the same everywhere.
    /// </summary>
    public sealed class Ui
    {
        public readonly UiMesh Mesh = new UiMesh();
        public readonly FontAtlas Font;
        public double W = 1920, H = 1080, Time, Dt;
        /// <summary>Part of the screen that is free of notches and rounded corners.</summary>
        public Box Safe = new Box(0, 0, 1920, 1080);
        /// <summary>Multiplies the opacity of everything drawn.</summary>
        public double Alpha = 1;
        /// <summary>Shift applied to everything drawn and touched, for sliding panels.</summary>
        public double OffX, OffY;
        public uint Accent = 0x35E0D0;

        private double _scale = 1;

        public Ui(FontAtlas font) { Font = font; }

        // ---------------------------------------------------------------- input

        private struct Hold { public int Id; public string Owner; public double X, Y, X0, Y0, T0; public bool Began, Ended, Moved; }
        private readonly List<Hold> _holds = new List<Hold>();
        private readonly Dictionary<string, double> _anim = new Dictionary<string, double>();
        /// <summary>What was clicked this frame, for sound and vibration.</summary>
        public bool Clicked;
        /// <summary>When false, widgets draw but do not react (a dialog is in front, a screen is on its way out).</summary>
        public bool Active = true;
        private Box _clip; private bool _clipped;

        public void Begin(double pixelW, double pixelH, Box safePixels, List<Finger> fingers, double dt)
        {
            Dt = dt; Time += dt; _scale = 1080 / Math.Max(1, pixelH); H = 1080; W = pixelW * _scale; Safe = new Box(safePixels.X * _scale, 0, safePixels.W * _scale, 1080); Mesh.Clear(); Alpha = 1; OffX = OffY = 0; Clicked = false; Active = true; _clipped = false;
            for (int i = _holds.Count - 1; i >= 0; i--) { var h = _holds[i]; if (h.Ended) { _holds.RemoveAt(i); continue; } h.Began = false; bool seen = false; for (int k = 0; k < fingers.Count; k++) seen |= fingers[k].Id == h.Id; if (!seen) h.Ended = true; _holds[i] = h; }
            for (int k = 0; k < fingers.Count; k++)
            {
                var f = fingers[k]; double x = f.X * _scale, y = 1080 - f.Y * _scale; int i = _holds.FindIndex(q => q.Id == f.Id && !q.Ended);
                if (i < 0) { if (f.Phase == TouchPhase.Ended) continue; _holds.Add(new Hold { Id = f.Id, X = x, Y = y, X0 = x, Y0 = y, T0 = Time, Began = true }); continue; }
                var h = _holds[i]; h.X = x; h.Y = y; if (Math.Abs(x - h.X0) + Math.Abs(y - h.Y0) > 26) h.Moved = true; if (f.Phase == TouchPhase.Ended) h.Ended = true; _holds[i] = h;
            }
        }

        public int Touches { get { return _holds.Count; } }

        /// <summary>Takes a finger that has just come down inside the box and belongs to nobody yet.</summary>
        public bool Grab(string id, Box r)
        {
            if (!Active) return false; r.X += OffX; r.Y += OffY;
            for (int i = 0; i < _holds.Count; i++) { var h = _holds[i]; if (!h.Began || h.Owner != null || !r.Has(h.X, h.Y) || _clipped && !_clip.Has(h.X, h.Y)) continue; h.Owner = id; _holds[i] = h; return true; }
            return false;
        }

        /// <summary>The finger a widget holds: position, movement since it came down, and whether it was lifted in this frame.</summary>
        public bool Held(string id, out double x, out double y, out double dx, out double dy, out bool ended)
        {
            for (int i = 0; i < _holds.Count; i++) if (_holds[i].Owner == id) { var h = _holds[i]; x = h.X - OffX; y = h.Y - OffY; dx = h.X - h.X0; dy = h.Y - h.Y0; ended = h.Ended; return true; }
            x = y = dx = dy = 0; ended = false; return false;
        }

        /// <summary>Hands a finger to another owner, used when a press turns out to be a swipe.</summary>
        public void Pass(string from, string to) { for (int i = 0; i < _holds.Count; i++) if (_holds[i].Owner == from) { var h = _holds[i]; h.Owner = to; _holds[i] = h; } }

        /// <summary>Moves the point from which a hold measures its movement.</summary>
        public void Anchor(string id, double x, double y) { for (int i = 0; i < _holds.Count; i++) if (_holds[i].Owner == id) { var h = _holds[i]; h.X0 = x + OffX; h.Y0 = y + OffY; _holds[i] = h; } }

        /// <summary>Any new finger that no widget wanted.</summary>
        public bool Tapped() { for (int i = 0; i < _holds.Count; i++) if (_holds[i].Began && _holds[i].Owner == null) return true; return false; }

        /// <summary>Touch behaviour of a button. down is 0..1 for the press animation. Returns true once when it is released inside.</summary>
        public bool Press(string id, Box r, out double down)
        {
            Grab(id, r); bool on = Held(id, out double x, out double y, out _, out _, out bool ended); bool inside = on && r.Grow(24).Has(x, y); bool click = on && ended && inside && Active;
            down = Anim("p:" + id, inside && !ended ? 1 : 0, inside ? 30 : 12); if (click) Clicked = true; return click;
        }

        /// <summary>A value that eases towards a target, remembered by name.</summary>
        public double Anim(string id, double target, double rate, double start = 0)
        {
            if (!_anim.TryGetValue(id, out double v)) v = start; v += (target - v) * (1 - Math.Exp(-rate * Dt)); if (Math.Abs(target - v) < 1e-4) v = target; _anim[id] = v; return v;
        }
        public void SetAnim(string id, double v) { _anim[id] = v; }

        public void Clip(Box r) { r.X += OffX; r.Y += OffY; _clip = r; _clipped = true; }
        public void NoClip() { _clipped = false; }

        // ---------------------------------------------------------------- shapes

        private static F4 F(double x, double y, double z, double w) { return new F4((float)x, (float)y, (float)z, (float)w); }

        /// <summary>
        /// Rounded box. border > 0 draws only a frame of that width, soft > 0 blurs the edge for shadows and glows, skew
        /// leans the box to the right by that many units per unit of height.
        /// </summary>
        public void Rect(Box r, Ink c, double radius = 0, double border = 0, double soft = 0, double skew = 0) { Rect(r, c, c, radius, border, soft, skew, false); }

        /// <summary>Box with a colour gradient from top to bottom, or left to right.</summary>
        public void Rect(Box r, Ink c0, Ink c1, double radius, double border, double soft, double skew, bool across)
        {
            if (c0.a * Alpha < 0.002 && c1.a * Alpha < 0.002 || r.W <= 0 || r.H <= 0) return; r.X += OffX; r.Y += OffY; double hx = r.W * 0.5, hy = r.H * 0.5, g = soft + 1.5, cx = r.X + hx, cy = r.Y + hy;
            if (_clipped && (cx + hx < _clip.X || cx - hx > _clip.R || cy + hy < _clip.Y || cy - hy > _clip.B)) return;
            Mesh.Reserve(1); var b = F(Math.Min(radius, Math.Min(hx, hy)), border, soft, 0); c0 = c0.Fade(Alpha); c1 = c1.Fade(Alpha);
            for (int i = 0; i < 4; i++)
            {
                double sx = i == 0 || i == 1 ? -1 : 1, sy = i == 1 || i == 2 ? -1 : 1, x = sx * (hx + g), y = sy * (hy + g); Ink k = across ? (sx < 0 ? c0 : c1) : (sy < 0 ? c0 : c1);
                double px = cx + x - y * skew, py = cy + y; if (_clipped) { double qy = DM.Clamp(py, _clip.Y, _clip.B), qx = DM.Clamp(px, _clip.X, _clip.R); x += qx - px; y += qy - py; px = qx; py = qy; } Mesh.Vert(px, H - py, F(x, y, hx, hy), b, k);
            }
            Mesh.Quad();
        }

        /// <summary>Straight stroke with round ends.</summary>
        public void Line(double ax, double ay, double bx, double by, double width, Ink c)
        {
            ax += OffX; bx += OffX; ay += OffY; by += OffY; double dx = bx - ax, dy = by - ay, l = Math.Sqrt(dx * dx + dy * dy); if (l < 1e-6) { dx = 1; dy = 0; l = 1e-6; } else { dx /= l; dy /= l; } double hw = width * 0.5, hx = l * 0.5 + hw, g = 1.5, mx = (ax + bx) * 0.5, my = (ay + by) * 0.5; Mesh.Reserve(1); c = c.Fade(Alpha);
            for (int i = 0; i < 4; i++) { double u = (i < 2 ? -1 : 1) * (hx + g), v = (i == 1 || i == 2 ? -1 : 1) * (hw + g); Mesh.Vert(mx + dx * u - dy * v, H - (my + dy * u + dx * v), F(u, v, hx, hw), F(hw, 0, 0, 0), c); }
            Mesh.Quad();
        }

        /// <summary>Part of a ring. Angles in turns, clockwise from the top.</summary>
        public void Arc(double cx, double cy, double radius, double width, double from, double to, Ink c)
        {
            if (to <= from) return; cx += OffX; cy += OffY; double g = radius + width * 0.5 + 2; Mesh.Reserve(1); double mid = (from + to) * 0.5 * DM.TAU, half = (to - from) * 0.5 * DM.TAU; c = c.Fade(Alpha);
            for (int i = 0; i < 4; i++) { double x = (i < 2 ? -1 : 1) * g, y = (i == 1 || i == 2 ? -1 : 1) * g; Mesh.Vert(cx + x, H - (cy + y), F(x, -y, mid, half), F(radius, width * 0.5, 0, 2), c); }
            Mesh.Quad();
        }

        // ---------------------------------------------------------------- text

        private void Sprite(double x, double y, double w, double h, in Glyph g, float spread, double skew, double pivotY, double weight, double soft, Ink c)
        {
            if (_clipped && (y + h < _clip.Y || y > _clip.B || x + w < _clip.X || x > _clip.R)) return; double u0 = g.U0, u1 = g.U1, v0 = g.V0, v1 = g.V1;
            if (_clipped) { if (y < _clip.Y) { double k = (_clip.Y - y) / h; v1 -= (v1 - v0) * k; h -= _clip.Y - y; y = _clip.Y; } if (y + h > _clip.B) { double k = (y + h - _clip.B) / h; v0 += (v1 - v0) * k; h = _clip.B - y; } }
            Mesh.Reserve(1); var b = F(weight, soft, spread, 1); double sb = (pivotY - y - h) * skew, st = (pivotY - y) * skew;
            Mesh.Vert(x + sb, H - y - h, F(u0, v0, 0, 0), b, c); Mesh.Vert(x + st, H - y, F(u0, v1, 0, 0), b, c); Mesh.Vert(x + w + st, H - y, F(u1, v1, 0, 0), b, c); Mesh.Vert(x + w + sb, H - y - h, F(u1, v0, 0, 0), b, c); Mesh.Quad();
        }

        public double Measure(ReadOnlySpan<char> s, double size, Face face = Face.Text, double track = 0)
        {
            var f = Font.Faces[(int)face]; double w = 0; int last = 0; for (int i = 0; i < s.Length; i++) { char c = s[i]; if (!f.Glyphs.TryGetValue(c, out Glyph g)) continue; if (last != 0 && f.Kern.TryGetValue(last << 16 | c, out float k)) w += k; w += (c >= '0' && c <= '9' ? f.Digit : g.Advance) + track; last = c; }
            return Math.Max(0, w - track) * size;
        }

        /// <summary>
        /// One line of text. y is the middle of the capital letters, align 0 = left, 0.5 = centred, 1 = right. Digits sit on a
        /// fixed grid. Returns the width.
        /// </summary>
        public double Text(ReadOnlySpan<char> s, double x, double y, double size, Ink c, Face face = Face.Text, double align = 0, double skew = 0, double track = 0, double maxWidth = 0)
        {
            var f = Font.Faces[(int)face]; double w = Measure(s, size, face, track); if (maxWidth > 0 && w > maxWidth) { size *= maxWidth / w; w = maxWidth; }
            double px = x + OffX - w * align, baseline = y + OffY + f.Cap * size * 0.5, mid = y + OffY; int last = 0; c = c.Fade(Alpha); if (c.a < 0.002f) return w;
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i]; if (!f.Glyphs.TryGetValue(ch, out Glyph g)) continue; if (last != 0 && f.Kern.TryGetValue(last << 16 | ch, out float k)) px += k * size; double adv = ch >= '0' && ch <= '9' ? f.Digit : g.Advance;
                if (g.Drawn) Sprite(px + (g.X + (adv - g.Advance) * 0.5) * size, baseline - g.Top * size, g.W * size, g.H * size, g, f.Spread, skew, mid, 0, 0, c); px += (adv + track) * size; last = ch;
            }
            return w;
        }
        public double Text(string s, double x, double y, double size, Ink c, Face face = Face.Text, double align = 0, double skew = 0, double track = 0, double maxWidth = 0) { return Text(s.AsSpan(), x, y, size, c, face, align, skew, track, maxWidth); }

        /// <summary>Text with a soft dark halo, readable on any background.</summary>
        public double Halo(ReadOnlySpan<char> s, double x, double y, double size, Ink c, Face face = Face.Text, double align = 0, double skew = 0, double track = 0, double dark = 0.55)
        {
            var f = Font.Faces[(int)face]; double w = Measure(s, size, face, track), px = x + OffX - w * align, oy = size * 0.035, baseline = y + OffY + f.Cap * size * 0.5 + oy, mid = y + OffY + oy; int last = 0; var k = new Ink(0.01f, 0.015f, 0.03f, (float)(c.a * dark * Alpha));
            if (k.a > 0.002f) for (int i = 0; i < s.Length; i++) { char ch = s[i]; if (!f.Glyphs.TryGetValue(ch, out Glyph g)) continue; if (last != 0 && f.Kern.TryGetValue(last << 16 | ch, out float kn)) px += kn * size; double adv = ch >= '0' && ch <= '9' ? f.Digit : g.Advance; if (g.Drawn) Sprite(px + (g.X + (adv - g.Advance) * 0.5) * size, baseline - g.Top * size, g.W * size, g.H * size, g, f.Spread, skew, mid, 0.18, 0.36, k); px += (adv + track) * size; last = ch; }
            return Text(s, x, y, size, c, face, align, skew, track);
        }
        public double Halo(string s, double x, double y, double size, Ink c, Face face = Face.Text, double align = 0, double skew = 0, double track = 0, double dark = 0.55) { return Halo(s.AsSpan(), x, y, size, c, face, align, skew, track, dark); }

        /// <summary>Breaks text into lines of a given width. Returns the height used.</summary>
        public double Paragraph(string s, double x, double y, double width, double size, Ink c, double leading = 1.35, double align = 0)
        {
            int start = 0, n = s.Length; double yy = y; while (start < n)
            {
                int end = start, fit = start; while (end < n && s[end] != '\n') { int next = end + 1; while (next < n && s[next] != ' ' && s[next] != '\n') next++; if (Measure(s.AsSpan(start, next - start), size) > width && fit > start) break; fit = next; end = next; }
                if (fit == start) fit = Math.Min(n, start + 1); Text(s.AsSpan(start, fit - start), x, yy, size, c, Face.Text, align); yy += size * leading; start = fit; while (start < n && (s[start] == ' ' || s[start] == '\n')) start++;
            }
            return yy - y;
        }

        public void Icon(string name, double cx, double cy, double size, Ink c, double shadow = 0)
        {
            if (!Font.Icons.TryGetValue(name, out Glyph g)) return; c = c.Fade(Alpha); double w = g.W * size, x = cx + OffX - w * 0.5, y = cy + OffY - w * 0.5; if (shadow > 0) Sprite(x, y + size * 0.03, w, w, g, Font.IconSpread, 0, 0, 0.2, 0.4, new Ink(0.01f, 0.015f, 0.03f, (float)(c.a * shadow))); if (c.a > 0.002f) Sprite(x, y, w, w, g, Font.IconSpread, 0, 0, 0, 0, c);
        }
    }

    /// <summary>Number formatting into caller supplied memory, so that the race screen creates no garbage.</summary>
    public static class Fmt
    {
        /// <summary>m:ss.mmm or ss.mmm. digits is the number of decimals.</summary>
        public static int Time(Span<char> o, double t, int digits = 3)
        {
            long ms = (long)Math.Floor(Math.Max(0, t) * 1000 + 1e-6); long m = ms / 60000, s = ms / 1000 % 60, f = ms % 1000; int n = 0; if (m > 0) { n = Int(o, m); o[n++] = ':'; o[n++] = (char)('0' + s / 10); } else if (s >= 10) o[n++] = (char)('0' + s / 10); o[n++] = (char)('0' + s % 10);
            if (digits > 0) { o[n++] = '.'; o[n++] = (char)('0' + f / 100); if (digits > 1) o[n++] = (char)('0' + f / 10 % 10); if (digits > 2) o[n++] = (char)('0' + f % 10); } return n;
        }
        public static string Time(double t, int digits = 3) { Span<char> b = stackalloc char[24]; int n = Time(b, t, digits); return new string(b.Slice(0, n)); }

        /// <summary>Difference with its sign: +0.123 or –0.123.</summary>
        public static int Delta(Span<char> o, double d, int digits = 3) { bool neg = d < 0; o[0] = neg ? '–' : '+'; return 1 + Time(o.Slice(1), Math.Abs(d), digits); }
        public static string Delta(double d, int digits = 3) { Span<char> b = stackalloc char[24]; int n = Delta(b, d, digits); return new string(b.Slice(0, n)); }

        public static int Int(Span<char> o, long v) { if (v < 0) { o[0] = '-'; return 1 + Int(o.Slice(1), -v); } int n = 0; long q = v; do { n++; q /= 10; } while (q > 0); for (int i = n - 1; i >= 0; i--) { o[i] = (char)('0' + v % 10); v /= 10; } return n; }
    }
}
