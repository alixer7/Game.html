using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    public sealed partial class Scenery
    {
        // Pad colours are the same everywhere: a player reads them long before reaching them.
        public static readonly C32 BoostColour = Lin(0xFFB014), SuperColour = Lin(0xFF2440), CoastColour = Lin(0x7A52FF), ResetColour = Lin(0xE8F4FF);
        private static C32 Lin(uint c) { return Kit.Paint(c, 1); }
        private C32 Accent { get { return Lin(_theme.Accent); } }
        private C32 Accent2 { get { return Lin(_theme.Accent2); } }

        private static EdgeDef EdgeAt(Road r, double s, bool right, out Span sp) { sp = r.SpanAt(s, out bool gap); if (gap) sp = null; return sp == null ? EdgeDef.Open : right ? sp.Right : sp.Left; }

        /// <summary>How far the road body reaches beyond the lane on one side.</summary>
        private static double Reach(in EdgeDef e, Span sp)
        {
            if (sp != null && sp.Tunnel > 0) return 1.3;
            switch (e.Kind) { case EdgeKind.Quarter: return e.SlopeReach + 0.45; case EdgeKind.Shoulder: return e.Size + Math.Max(1, e.Extend) + 0.6; case EdgeKind.None: return 0; default: return 0.85; }
        }

        // ---------------------------------------------------------------- pads and paint

        private void Pads()
        {
            foreach (var p in _d.Pads)
            {
                C32 col = p.Kind == PadKind.Boost ? BoostColour : p.Kind == PadKind.Super ? SuperColour : p.Kind == PadKind.Coast ? CoastColour : ResetColour;
                if (p.Gate) EngineGate(p); double s0 = p.S - p.HalfLength, s1 = p.S + p.HalfLength; int n = Math.Max(2, (int)Math.Ceiling((s1 - s0) / 1.5 - 1e-6)); const int M = 4;
                _m.At(p.Pose.p); var part = _m.Part(Mat.Pad); int first = part.Pos.Count;
                for (int i = 0; i <= n; i++) for (int j = 0; j <= M; j++)
                {
                    double u = j / (double)M * 2 - 1, v = i / (double)n * 2 - 1; Pose q = p.Road.At(p.S + v * p.HalfLength, p.X + u * p.HalfWidth, 0.03);
                    MeshSet.V(part, q.p, q.q.Up, q.q.Right, -1f, u * p.HalfWidth, v * p.HalfLength, new F4((float)u, (float)v, (float)(s1 - s0), p.Kind == PadKind.Super ? 1 : 0), col);
                }
                for (int i = 0; i < n; i++) for (int j = 0; j < M; j++) { int k = first + i * (M + 1) + j; MeshSet.T(part, k, k + M + 1, k + M + 2); MeshSet.T(part, k, k + M + 2, k + 1); }
            }
        }

        /// <summary>Paints a rectangle on the road surface.</summary>
        private void Paint(Road r, double s0, double s1, double x0, double x1, Mat m, C32 col, double lift = 0.012)
        {
            int n = Math.Max(1, (int)Math.Ceiling((s1 - s0) / 2.0 - 1e-6)); int k = Math.Max(1, (int)Math.Ceiling((x1 - x0) / 2.5 - 1e-6)); _m.At(r.At((s0 + s1) * 0.5).p);
            for (int i = 0; i < n; i++) for (int j = 0; j < k; j++)
            {
                double a = s0 + (s1 - s0) * i / n, b = s0 + (s1 - s0) * (i + 1) / n, c = x0 + (x1 - x0) * j / k, d = x0 + (x1 - x0) * (j + 1) / k;
                _m.Quad(m, r.At(a, c, lift).p, r.At(b, c, lift).p, r.At(b, d, lift).p, r.At(a, d, lift).p, col);
            }
        }

        // ---------------------------------------------------------------- gates

        private void Gates()
        {
            int cp = 0;
            foreach (var g in _d.Gates)
            {
                if (!g.Visual) continue;
                var n = g.Road.Sample(g.S); var el = EdgeAt(g.Road, g.S - 0.5, false, out Span sp); var er = EdgeAt(g.Road, g.S - 0.5, true, out _); var sp2 = g.Road.SpanAt(g.S + 0.5, out _);
                bool tunnel = sp != null && sp.Tunnel > 0 || sp2 != null && sp2.Tunnel > 0; double l = n.WL + Reach(el, sp) + 0.75, rr = n.WR + Reach(er, sp) + 0.75, h = tunnel ? 9.6 : 7.6;
                if (tunnel) { l += 0.6; rr += 0.6; }
                bool open = g.Left > 0; if (open) { l = g.Left; rr = g.Right; }
                if (g.Kind != GateKind.Checkpoint) BigGate(g, l, rr, open ? l : n.WL, open ? rr : n.WR);
                else if (open) OpenGate(g, cp++);
                else CheckpointGate(g.Pose, l, rr, h, cp++);
            }
        }

        /// <summary>Portal across the whole road. Violet: the engine dies here. White: it works again.</summary>
        private void EngineGate(Pad p)
        {
            var n = p.Road.Sample(p.S); var el = EdgeAt(p.Road, p.S, false, out Span sp); var er = EdgeAt(p.Road, p.S, true, out _); Pose g = p.Road.At(p.S); bool cut = p.Kind == PadKind.Coast; C32 col = cut ? CoastColour : ResetColour; Mat glow = Mat.LightWhite;
            double l = n.WL + Reach(el, sp) + 0.7, r = n.WR + Reach(er, sp) + 0.7, h = Math.Max(7.4, p.Top + 0.6), mid = (r - l) * 0.5; V3 f = g.q.Forward; _m.At(g.p);
            for (int s = -1; s <= 1; s += 2)
            {
                double x = s < 0 ? -l : r; V3 a = g.TransformPoint(new V3(x, -0.8, 0)), b = g.TransformPoint(new V3(x, h, 0)); _m.Beam(Mat.PanelDark, a, b, f, 0.55, 1.3, Kit.W, 0.1);
                for (int e = -1; e <= 1; e += 2) _m.Beam(glow, g.TransformPoint(new V3(x - s * 0.31, 0.4, e * 0.38)), g.TransformPoint(new V3(x - s * 0.31, h - 0.3, e * 0.38)), f, 0.05, 0.13, col);
                Solid(new Pose(g.TransformPoint(new V3(x, h * 0.3, 0)), g.q), new V3(0.3, h * 0.35, 0.65));
            }
            V3 u = g.TransformPoint(new V3(-l - 0.28, h + 0.3, 0)), v = g.TransformPoint(new V3(r + 0.28, h + 0.3, 0)); _m.Beam(Mat.PanelDark, u, v, f, 0.7, 1.3, Kit.W, 0.1);
            for (int e = -1; e <= 1; e += 2) _m.Beam(glow, g.TransformPoint(new V3(-l + 0.3, h - 0.07, e * 0.38)), g.TransformPoint(new V3(r - 0.3, h - 0.07, e * 0.38)), f, 0.05, 0.13, col);
            var back = g.q * Qd.AxisAngle(V3.Up, DM.PI); for (int i = -1; i <= 1; i++) if (cut) Kit.Board(_m, Mat.Screen, new Pose(g.TransformPoint(new V3(mid + i * 3.4, h + 2.0, -0.1)), back), 2.6, 2.6, Signs.EngineOff, col, 0.22); else Kit.Board(_m, Mat.Screen, new Pose(g.TransformPoint(new V3(mid + i * 3.4, h + 1.7, -0.1)), back), 2.9, 2.0, Signs.Onward, col, 0.22);
        }

        private void Solid(in Pose pose, in V3 half) { _b.Collision.Box(pose, half, Surf.Barrier); }

        /// <summary>How far the land lies below or above a gate's own level at its side. 0 for gates on a road.</summary>
        private double Drop(Gate gate, in Pose g, double x) { if (gate.Left <= 0) return 0; V3 p = g.TransformPoint(new V3(x, 0, 0)); return LandAt(p.x, p.z, p.y) - p.y; }

        /// <summary>Two posts on the land, a slender arch between them and a line of light on the ground from one to the other.</summary>
        private void OpenGate(Gate gate, int index)
        {
            Pose g = gate.Pose; double l = gate.Left, r = gate.Right, w = l + r; V3 f = new V3(g.q.Forward.x, 0, g.q.Forward.z).Normalized, side = new V3(f.z, 0, -f.x); _m.At(g.p);
            V3 On(double x, double up) { V3 p = g.p + side * x; return new V3(p.x, LandAt(p.x, p.z, g.p.y) + up, p.z); }
            V3 a = On(-l, 7.2), b = On(r, 7.2); double rise = 2.2 + w * 0.035, need = 0; int n = Math.Max(8, (int)(w / 5)); n += n & 1; V3 Arc(double t) { return V3.Lerp(a, b, t) + V3.Up * (4 * rise * t * (1 - t)); }
            // Where the land swells between the posts the arch keeps its distance.
            for (int i = 1; i < n; i++) { double t = i / (double)n; V3 q = Arc(t); need = Math.Max(need, (On(-l + w * t, 7.4).y - q.y) / Math.Max(0.3, 4 * t * (1 - t))); } rise += need;
            for (int s = -1; s <= 1; s += 2)
            {
                V3 foot = On(s < 0 ? -l : r, 0), top = s < 0 ? a : b; var pose = new Pose(foot - V3.Up * 1.2, Qd.Look(f, V3.Up)); Kit.Prism(_m, Mat.PanelLight, pose, 0.62, 1.15, 0.36, 0.62, top.y - foot.y + 1.2, 0.2, Kit.W, true, false, -s * 0.0);
                for (int e = -1; e <= 1; e += 2) _m.Beam(Mat.Holo, foot + V3.Up * 0.3 + f * (e * 1.06) , top - V3.Up * 0.3 + f * (e * 0.60), side, 0.30, 0.05, Kit.W);
                _m.Beam(Mat.Holo, foot + V3.Up * 0.3 - side * (s * 0.60), top - V3.Up * 0.2 - side * (s * 0.35), f, 0.05, 0.5, Kit.W); Solid(new Pose(foot + V3.Up * 3, Qd.Look(f, V3.Up)), new V3(0.5, 3.4, 0.9));
            }
            for (int i = 0; i < n; i++)
            {
                V3 p = Arc(i / (double)n), q = Arc((i + 1) / (double)n), d = (q - p).Normalized; bool mid = Math.Abs(i + 0.5 - n * 0.5) < n * 0.22; _m.Beam(mid ? Mat.PanelDark : Mat.PanelLight, p - d * 0.05, q + d * 0.05, f, 0.5, 0.9, Kit.W, 0.1); V3 dn = V3.Cross(f, d).Normalized; if (dn.y > 0) dn = -dn;
                _m.Beam(Mat.Holo, p + dn * 0.27, q + dn * 0.27, f, 0.05, 0.36, Kit.W); _m.Beam(Mat.Holo, p - f * 0.47, q - f * 0.47, dn, 0.10, 0.04, Kit.W);
            }
            double sw = Math.Min(w * 0.45, 15), sh = sw / 8.2; Kit.Board(_m, Mat.Screen, new Pose(Arc(0.5) + V3.Up * (0.45 + sh * 0.5) - f * 0.1, Qd.Look(-f, V3.Up)), sw, sh, Signs.Checkpoint, Accent2, 0.3);
            var line = _m.Part(Mat.Holo); int first = line.Pos.Count, m = Math.Max(4, (int)(w / 1.6)); var no = new F4(0, 0, 0, 0);
            for (int i = 0; i <= m; i++) for (int k = 0; k < 2; k++) { V3 p = g.p + side * (-l + 0.8 + (w - 1.6) * i / m) + f * (k * 0.45 - 0.225); p.y = LandAt(p.x, p.z, g.p.y) + 0.02; MeshSet.V(line, p, LandNormal(p.x, p.z), side, 1f, i * 0.5, k, no, Kit.W); }
            for (int i = 0; i < m; i++) { int q = first + i * 2; MeshSet.T(line, q, q + 1, q + 3); MeshSet.T(line, q, q + 3, q + 2); }
        }

        /// <summary>Angular arch with a light seam on the inside and a screen on top.</summary>
        private void CheckpointGate(in Pose g, double l, double r, double h, int index)
        {
            _m.At(g.p);
            V3[] c = { new V3(-l, -0.8, 0), new V3(-l, h * 0.62, 0), new V3(-l + 2.6, h, 0), new V3(r - 2.6, h, 0), new V3(r, h * 0.62, 0), new V3(r, -0.8, 0) };
            for (int i = 0; i < 5; i++)
            {
                V3 a = g.TransformPoint(c[i]), b = g.TransformPoint(c[i + 1]), dir = (b - a).Normalized, fwd = g.q.Forward; double ext = 0.12;
                _m.Beam(i == 2 ? Mat.PanelDark : Mat.PanelLight, a - dir * ext, b + dir * ext, fwd, 0.62, 1.15, Kit.W, 0.12);
                V3 inner = V3.Cross(dir, fwd).Normalized; if (V3.Dot(inner, g.TransformPoint(new V3((r - l) * 0.5, h * 0.4, 0)) - a) < 0) inner = -inner;
                _m.Beam(Mat.Holo, a + inner * 0.33, b + inner * 0.33, fwd, 0.05, 0.42, Kit.W);
                _m.Beam(Mat.Holo, a - fwd * 0.60, b - fwd * 0.60, inner, 0.10, 0.04, Kit.W);
            }
            double w = Math.Min(l + r - 6.4, 13), sh = w / 8.2; var back = g.q * Qd.AxisAngle(V3.Up, DM.PI);
            Kit.Board(_m, Mat.Screen, new Pose(g.TransformPoint(new V3((r - l) * 0.5, h + 0.55 + sh * 0.5, -0.1)), back), w, sh, Signs.Checkpoint, Accent2, 0.3);
            for (int s = -1; s <= 1; s += 2) Solid(new Pose(g.TransformPoint(new V3(s < 0 ? -l : r, h * 0.3, 0)), g.q), new V3(0.35, h * 0.35, 0.6));
        }

        private void BigGate(Gate gate, double l, double r, double wl, double wr)
        {
            bool start = gate.Kind == GateKind.Start; Pose g = gate.Pose; Road road = gate.Road; const double H = 9.2; _m.At(g.p);
            l += 0.6; r += 0.6; double z = start ? 5.5 : 0; g = road.At(gate.S + z); Qd back = g.q * Qd.AxisAngle(V3.Up, DM.PI);
            for (int s = -1; s <= 1; s += 2)
            {
                double x = s < 0 ? -l - 0.5 : r + 0.5, low = Math.Min(0, Drop(gate, g, x));
                Kit.Prism(_m, Mat.PanelDark, new Pose(g.TransformPoint(new V3(x, low - 2.6, 0)), g.q), 1.15, 1.75, 1.0, 1.5, 3.2 - low, 0.35, Kit.W);
                Kit.Prism(_m, Mat.PanelLight, new Pose(g.TransformPoint(new V3(x, 0.6, 0)), g.q), 0.85, 1.35, 0.62, 1.0, H + 1.6, 0.28, Kit.W, true, false, -s * 0.5);
                _m.Beam(Mat.LightAccent, g.TransformPoint(new V3(x - s * 0.86, 0.9, -0.55)), g.TransformPoint(new V3(x - s * 1.13, H + 1.0, -0.45)), g.q.Forward, 0.05, 0.16, Kit.W);
                _m.Beam(Mat.LightAccent, g.TransformPoint(new V3(x - s * 0.86, 0.9, 0.55)), g.TransformPoint(new V3(x - s * 1.13, H + 1.0, 0.45)), g.q.Forward, 0.05, 0.16, Kit.W);
                // sponsor totems on the outside
                Kit.Board(_m, Mat.Sign, new Pose(g.TransformPoint(new V3(x + s * 1.75, 4.6, -1.3)), back * Qd.AxisAngle(V3.Forward, DM.HALF_PI)), 7.4, 1.8, Signs.Banner(start ? (s < 0 ? 0 : 3) : (s < 0 ? 2 : 7)), Kit.W, 0.2);
                Solid(new Pose(g.TransformPoint(new V3(x, (H + low) * 0.5, 0)), g.q), new V3(0.9, (H - low) * 0.5, 1.4));
            }
            V3 a = g.TransformPoint(new V3(-l - 0.4, H + 0.9, 0)), b = g.TransformPoint(new V3(r + 0.4, H + 0.9, 0));
            Kit.Truss(_m, Mat.Steel, a, b, g.q.Up, 1.9, 0.16, Kit.W);
            double w = Math.Min(l + r - 2.5, 18), sh = w / 8.2;
            Kit.Board(_m, Mat.Screen, new Pose(g.TransformPoint(new V3((r - l) * 0.5, H + 0.95, -1.25)), back), w, sh, start ? Signs.Name : Signs.Finish, start ? Accent : Lin(0xFFFFFF), 0.35, false, 0.14);
            Kit.Board(_m, Mat.Screen, new Pose(g.TransformPoint(new V3((r - l) * 0.5, H + 0.95, 1.25)), g.q), w, sh, Signs.Motto, Accent2, 0.35, false, 0.14);
            for (double x = -l + 1.5; x < r - 1; x += 3.1)
            {
                // floodlights under the truss
                Kit.Prism(_m, Mat.PanelDark, new Pose(g.TransformPoint(new V3(x, H - 0.55, -0.4)), g.q), 0.32, 0.26, 0.22, 0.2, 0.4, 0.05, Kit.W); _m.Box(Mat.LightWhite, new Pose(g.TransformPoint(new V3(x, H - 0.58, -0.4)), g.q), new V3(0.26, 0.02, 0.2), Kit.W);
                if (_theme.Env.Night > 0) _d.Lamps.Add(new Lamp { P = g.TransformPoint(new V3(x, H - 0.8, -0.4)), Dir = -g.q.Up, Colour = new F4(9, 8.6f, 8, 1), Cone = 62, Range = 26 });
            }
            // paint on the road
            if (start)
            {
                Paint(road, gate.S - 0.35, gate.S + 0.35, -wl + 0.6, wr - 0.6, Mat.PanelLight, Kit.Grey(1.0));
                for (int row = 0; row < 2; row++) for (int s = -1; s <= 1; s += 2)
                {
                    double s0 = gate.S - 5.4 - row * 8 - (s > 0 ? 4 : 0), xc = s * 3.2; if (s0 < 1) continue;
                    Paint(road, s0, s0 + 0.18, xc - 1.4, xc + 1.4, Mat.PanelLight, Kit.W); Paint(road, s0 - 2.2, s0, xc - 1.4, xc - 1.22, Mat.PanelLight, Kit.W); Paint(road, s0 - 2.2, s0, xc + 1.22, xc + 1.4, Mat.PanelLight, Kit.W);
                }
            }
            else
            {
                int cols = Math.Max(6, (int)Math.Round((wl + wr - 1.2) / 1.15)); double cw = (wl + wr - 1.2) / cols;
                for (int row = 0; row < 3; row++) for (int c = 0; c < cols; c++) Paint(road, gate.S - 1.7 + row * 1.15, gate.S - 1.7 + (row + 1) * 1.15, -wl + 0.6 + c * cw, -wl + 0.6 + (c + 1) * cw, ((row + c) & 1) == 0 ? Mat.PanelLight : Mat.Rubber, Kit.W);
            }
        }

        // ---------------------------------------------------------------- corner boards

        private struct Bend { public double S0, S1, Rmin, Deg; public int Side; }

        private static List<Bend> Bends(Road r)
        {
            var l = new List<Bend>(); var n = r.Nodes; int i = 0;
            while (i < n.Count)
            {
                double k = n[i].Kh; if (Math.Abs(k) < 1 / 170.0) { i++; continue; }
                int j = i; double max = 0, ang = 0; while (j < n.Count && n[j].Kh * k > 0 && Math.Abs(n[j].Kh) >= 1 / 170.0) { max = Math.Max(max, Math.Abs(n[j].Kh)); if (j > i) ang += Math.Abs(n[j].Kh) * (n[j].S - n[j - 1].S); j++; }
                if (n[Math.Min(j, n.Count - 1)].S - n[i].S > 14) l.Add(new Bend { S0 = n[i].S, S1 = n[Math.Min(j, n.Count - 1)].S, Rmin = 1 / max, Deg = ang * DM.RAD2DEG, Side = k > 0 ? 1 : -1 });
                i = Math.Max(j, i + 1);
            }
            return l;
        }

        /// <summary>A board at the outside of the road that faces oncoming cars.</summary>
        private bool RoadBoard(Road r, double s, int side, double w, double h, double lift, in Signs sign, C32 tint, double turnIn = 0.45, double extra = 0.9, Mat face = Mat.Screen)
        {
            var e = EdgeAt(r, s, side > 0, out Span sp); if (sp == null || sp.Tunnel > 0 || e.Kind == EdgeKind.None) return false;
            var n = r.Sample(s); if (n.U.y < 0.55 && face == Mat.Screen && lift < 6) return false;
            if (e.Fence == EdgeKind.Glass) lift += 1.6; double rise = 0; if (e.Kind == EdgeKind.Quarter) e.OnSlope(e.Slope * (side > 0 ? n.KR : n.KL), side > 0 ? n.QR : n.QL, out _, out rise, out _, out _); if (rise > 6) return false;
            double x = (side > 0 ? n.WR : -n.WL) + side * (Reach(e, sp) + extra + w * 0.25); V3 up = V3.Lerp(V3.Up, n.U, 0.35).Normalized;
            V3 basePt = n.Point(x, n.Dish + Math.Max(0, rise - 0.4)), p = basePt + up * (lift + h * 0.5), look = (-n.T - n.R * (side * turnIn)).Normalized;
            if (!_field.Clear(p.x, p.z, w * 0.5, p.y - 1, p.y + h, 0.2, r, s - 30, s + 30)) return false;
            var pose = new Pose(p, Qd.Look(look, up)); _m.At(p); Kit.Board(_m, face, pose, w, h, sign, tint, 0.18);
            V3 inner = n.Point((side > 0 ? n.WR : -n.WL) + side * (Reach(e, sp) - 0.35), n.Dish - 0.7 + Math.Max(0, rise - 0.4));
            for (int k = -1; k <= 1; k += 2) { V3 q = p + pose.q.Right * (k * w * 0.32) - up * (h * 0.5); _m.Beam(Mat.PanelDark, q + up * 0.2, basePt + pose.q.Right * (k * w * 0.32) - up * 0.8, pose.q.Forward, 0.11, 0.11, Kit.W); }
            _m.Beam(Mat.PanelDark, basePt - up * 0.75, inner, up, 0.5, 0.16, Kit.W);
            return true;
        }

        private void CornerBoards()
        {
            foreach (var r in _d.Roads)
                foreach (var b in Bends(r))
                {
                    if (b.Deg < 24) continue; double step = DM.Clamp(b.Rmin * 0.2, 7, 17), a = b.S0 + (b.S1 - b.S0) * 0.16, z = b.S0 + (b.S1 - b.S0) * 0.86; bool hard = b.Rmin < 48;
                    var sign = b.Side > 0 ? Signs.Chevron : Signs.Chevron.Mirrored; double w = hard ? 2.3 : 1.9;
                    for (double s = a; s <= z; s += step) RoadBoard(r, s, -b.Side, w, w * 0.86, 0.75, sign, hard ? SuperColour : Accent);
                    if (b.Rmin < 62 && b.Deg > 70)
                    {
                        // braking references, always at the same distance
                        RoadBoard(r, b.S0 - 100, -b.Side, 1.7, 1.7, 0.9, Signs.Hundred, Kit.W, 0.12); RoadBoard(r, b.S0 - 50, -b.Side, 1.7, 1.7, 0.9, Signs.Fifty, Kit.W, 0.12);
                        if (b.Deg > 130) RoadBoard(r, b.S0 - 125, -b.Side, 2.6, 2.6, 1.0, b.Side > 0 ? Signs.Hairpin : Signs.Hairpin.Mirrored, BoostColour, 0.12);
                    }
                }
            foreach (var r in _d.Roads)
                foreach (var j in r.Jumps)
                {
                    RoadBoard(r, j.S0 - 70, 1, 2.3, 2.3, 1.0, j.Kmh > 200 ? Signs.Jump : Signs.GapAhead, BoostColour, 0.12); RoadBoard(r, j.S0 - 70, -1, 2.3, 2.3, 1.0, j.Kmh > 200 ? Signs.Jump : Signs.GapAhead, BoostColour, 0.12);
                    // lip markers glow at the edge of nothing
                    var n = r.Sample(j.S0 - 0.3); for (int s = -1; s <= 1; s += 2) { Pose p = r.At(j.S0 - 0.8, s < 0 ? -n.WL - 0.45 : n.WR + 0.45); _m.At(p.p); Kit.Prism(_m, Mat.Hazard, p, 0.22, 0.7, 0.16, 0.5, 1.5, 0.06, Kit.W); _m.Box(Mat.LightAccent, new Pose(p.p + p.q.Up * 1.56, p.q), new V3(0.17, 0.06, 0.48), Kit.W); }
                }
            foreach (var p in _d.Pads) if (p.Kind == PadKind.Coast) { RoadBoard(p.Road, p.S - 45, 1, 2.3, 2.3, 1.0, Signs.EngineOff, CoastColour, 0.12); RoadBoard(p.Road, p.S - 45, -1, 2.3, 2.3, 1.0, Signs.EngineOff, CoastColour, 0.12); }
        }

        // ---------------------------------------------------------------- supports

        private double Ground(double x, double z) { return _lots == null ? LandAt(x, z) : Math.Max(LandAt(x, z), RoofAt(x, z)); }

        private void Supports(double spacing, Action<V3, double, double, double, double> pier)
        {
            foreach (var r in _d.Roads)
            {
                double s = 10;
                while (s < r.Length - 4)
                {
                    double next = spacing; var sp = r.SpanAt(s, out bool gap);
                    if (gap || sp == null || sp.Grounded) { s += 6; continue; }
                    double[] shifts = { 0, 5, -5, 10, -10, 15 }; bool done = false;
                    foreach (double d in shifts)
                    {
                        double q = s + d; if (q < 2 || q > r.Length - 2) continue; var spq = r.SpanAt(q, out bool g2); if (g2 || spq != sp && (spq == null || spq.Grounded)) continue;
                        if (Support(r, q, sp, pier)) { done = true; next = spacing + d; break; }
                    }
                    s += done ? next : 12;
                }
            }
        }

        private bool Support(Road r, double s, Span sp, Action<V3, double, double, double, double> pier)
        {
            var n = r.Sample(s); double yaw = DM.Atan2(n.T.x, n.T.z);
            if (n.U.y > 0.62)
            {
                double lean = n.WL * 0.5 - n.WR * 0.5; V3 top = n.Point(-lean, 0) - n.U * (sp.Body == BodyKind.Thin ? 0.35 : 2.45); double g = Ground(top.x, top.z), h = top.y - g; if (h < 1.0) return true;
                if (!_field.Clear(top.x, top.z, 1.5, g, top.y - 2.5, 1.6, r, s - 16, s + 16)) return false;
                pier(top, g, yaw, n.WL + n.WR, DM.Asin(DM.Clamp(n.R.y, -1, 1))); return true;
            }
            _m.At(n.P); V3 horiz = new V3(-n.U.x, 0, -n.U.z); if (horiz.LengthSq < 1e-4) horiz = n.R; horiz = horiz.Normalized;
            if (n.U.y > -0.35)
            {
                // Steep wall: masts stand behind it and hold it with two struts each.
                double w = n.WL + n.WR; bool leftUp = n.R.y < 0; V3 hi = n.Point(leftUp ? -n.WL * 0.55 : n.WR * 0.55, -1.4), lo = n.Point(leftUp ? n.WR * 0.35 : -n.WL * 0.35, -1.4);
                V3 foot = new V3(lo.x, 0, lo.z) + horiz * (4.5 + w * 0.12); double g = Ground(foot.x, foot.z); if (!_field.Clear(foot.x, foot.z, 1.0, g, hi.y, 1.2, r, s - 22, s + 22)) return false;
                V3 a = new V3(foot.x, g - 1, foot.z), b = new V3(foot.x, hi.y + 1.2, foot.z);
                Kit.Prism(_m, Mat.PanelLight, new Pose(a, Qd.AxisAngle(V3.Up, yaw)), 1.0, 1.0, 0.55, 0.55, b.y - a.y, 0.2, Kit.W);
                _m.Beam(Mat.PanelDark, b - V3.Up * 0.8, hi, V3.Up, 0.7, 0.5, Kit.W, 0.08); _m.Beam(Mat.PanelDark, new V3(foot.x, lo.y - 1.5, foot.z), lo, V3.Up, 0.7, 0.5, Kit.W, 0.08); _m.Beam(Mat.Steel, new V3(foot.x, lo.y - 1.5, foot.z), hi, V3.Up, 0.28, 0.28, Kit.W);
                _m.Box(Mat.LightAccent, new Pose(b + V3.Up * 0.06, Qd.AxisAngle(V3.Up, yaw)), new V3(0.36, 0.06, 0.36), Kit.W);
                return true;
            }
            {
                // Overhead: a portal carries the road from above.
                V3 side = new V3(n.R.x, 0, n.R.z).Normalized; double hw = Math.Max(n.WL, n.WR) + 3.4, y = n.P.y + 4.4; V3 c = n.P;
                V3 l = c - side * hw, q = c + side * hw; double gl = Ground(l.x, l.z), gr = Ground(q.x, q.z);
                if (!_field.Clear(l.x, l.z, 1.0, gl, y, 1.0, r, s - 40, s + 40) || !_field.Clear(q.x, q.z, 1.0, gr, y, 1.0, r, s - 40, s + 40)) return false;
                var rot = Qd.AxisAngle(V3.Up, yaw);
                Kit.Prism(_m, Mat.PanelLight, new Pose(new V3(l.x, gl - 1, l.z), rot), 1.1, 1.3, 0.6, 0.9, y - gl + 1, 0.24, Kit.W); Kit.Prism(_m, Mat.PanelLight, new Pose(new V3(q.x, gr - 1, q.z), rot), 1.1, 1.3, 0.6, 0.9, y - gr + 1, 0.24, Kit.W);
                _m.Beam(Mat.PanelLight, new V3(l.x, y - 0.6, l.z) - side, new V3(q.x, y - 0.6, q.z) + side, V3.Up, 1.5, 1.3, Kit.W, 0.2); _m.Beam(Mat.LightAccent, new V3(l.x, y - 1.3, l.z), new V3(q.x, y - 1.3, q.z), V3.Up, 0.2, 0.1, Kit.W);
                for (int k = -1; k <= 1; k++) { V3 t = c + side * (k * hw * 0.45); _m.Beam(Mat.Steel, new V3(t.x, y - 0.8, t.z), t - n.U * 1.3, side, 0.3, 0.3, Kit.W); }
                return true;
            }
        }

        /// <summary>Default pier: a chamfered column with a hammer head, or an A-shaped tower when it gets tall.</summary>
        private void Pier(V3 top, double ground, double yaw, double width, double bank)
        {
            _m.At(top); var rot = Qd.AxisAngle(V3.Up, yaw); double h = top.y - ground; double head = Math.Min(1.7, h * 0.5), hx = Math.Min(width * 0.36, 4.4);
            var tilt = rot * Qd.AxisAngle(V3.Forward, bank);
            Kit.Prism(_m, Mat.PanelLight, new Pose(top - V3.Up * head, rot * Qd.AxisAngle(V3.Forward, bank * 0.5)), 1.15, 0.85, hx, 1.05, head, 0.3, Kit.W, false, true);
            _m.Box(Mat.PanelDark, new Pose(top, tilt), new V3(hx * 0.9, 0.18, 0.9), Kit.W);
            if (h < 34)
            {
                Kit.Prism(_m, Mat.Concrete, new Pose(new V3(top.x, ground - 1.5, top.z), rot), 2.2, 1.7, 1.9, 1.4, 2.3, 0.4, Kit.W);
                Kit.Prism(_m, Mat.PanelLight, new Pose(new V3(top.x, ground + 0.8, top.z), rot), 1.25 + h * 0.012, 0.95 + h * 0.01, 1.1, 0.8, Math.Max(0.1, h - head - 0.8), 0.34, Kit.W, false);
                if (h > 9) for (int k = -1; k <= 1; k += 2) _m.Box(Mat.LightAccent, new Pose(new V3(top.x, top.y - head - 2.6, top.z) + rot * new V3(0, 0, k * (0.82 + 2.6 * 0.01)), rot), new V3(0.07, 1.6, 0.05), Kit.W, false);
                return;
            }
            double spread = Math.Min(9, 2.2 + h * 0.055);
            for (int k = -1; k <= 1; k += 2)
            {
                V3 a = new V3(top.x, ground - 3, top.z) + rot * new V3(k * spread, 0, 0), b = top - V3.Up * (head + 0.2) + rot * new V3(k * 1.0, 0, 0);
                _m.Beam(Mat.PanelLight, a, b, rot * V3.Forward, 1.7, 1.45, Kit.W, 0.3); V3 o = rot * new V3(k * 0.76, 0, 0); _m.Beam(Mat.LightAccent, V3.Lerp(a, b, 0.55) + o, V3.Lerp(a, b, 0.98) + o, rot * V3.Forward, 0.14, 0.12, Kit.W);
            }
            for (double y = ground + 16; y < top.y - 14; y += 24) { double t = (y - ground + 3) / (h + 3 - head); double x = DM.Lerp(spread, 1.0, t); V3 c = new V3(top.x, y, top.z); _m.Beam(Mat.PanelDark, c - rot * new V3(x, 0, 0), c + rot * new V3(x, 0, 0), V3.Up, 1.0, 1.3, Kit.W, 0.15); }
        }

        // ---------------------------------------------------------------- people and light

        /// <summary>Stand for spectators. The pose is the front edge at ground level, forward points at the road.</summary>
        private void Stand(in Pose p, double length, int tiers, bool roof = true)
        {
            _m.At(p.p); double hw = length * 0.5; V3 r = p.q.Right, u = p.q.Up, f = p.q.Forward; const double D = 0.95, H = 0.62, Y = 1.5; double depth = tiers * D;
            _m.Box(Mat.PanelDark, new Pose(p.p + u * (Y * 0.5) - f * 0.12, p.q), new V3(hw, Y * 0.5, 0.12), Kit.W); Kit.Sheet(_m, Mat.Sign, p.p - r * -hw + u * 0.15 + f * 0.015, p.p + r * hw + u * (Y - 0.1) + f * 0.015, p.p - r * hw + u * (Y - 0.1) + f * 0.015, p.p - r * hw + u * 0.15 + f * 0.015, Signs.Banner(_rng.Range(0, 8)), Kit.W);
            for (int i = 0; i < tiers; i++)
            {
                V3 b = p.p + u * (Y + i * H) - f * (i * D); _m.Quad(Mat.Concrete, b + r * hw, b + r * hw - f * D, b - r * hw - f * D, b - r * hw, Kit.W); _m.Quad(Mat.Concrete, b + r * hw - f * D, b + r * hw - f * D + u * H, b - r * hw - f * D + u * H, b - r * hw - f * D, Kit.W);
                int blocks = Math.Max(1, (int)Math.Round(length / 16)); double bw = length / blocks;
                for (int k = 0; k < blocks; k++)
                {
                    double x0 = -hw + k * bw + 0.7, x1 = -hw + (k + 1) * bw - 0.7; V3 c = b - f * (D * 0.55); var s = Signs.Crowd(_rng.Range(0, 4), _rng.Next(), x1 - x0);
                    Kit.Sheet(_m, Mat.Sign, c + r * x1, c + r * x1 + u * 1.15, c + r * x0 + u * 1.15, c + r * x0, s, Kit.W);
                }
            }
            double top = Y + tiers * H; V3 bk = p.p - f * depth;
            _m.Box(Mat.PanelLight, new Pose(bk + u * (top * 0.5 + 0.5) - f * 0.15, p.q), new V3(hw + 0.2, top * 0.5 + 0.5, 0.15), Kit.W);
            for (int s = -1; s <= 1; s += 2) _m.Box(Mat.PanelLight, new Pose(p.p + r * (s * (hw + 0.1)) + u * (top * 0.32) - f * (depth * 0.5), p.q), new V3(0.12, top * 0.32, depth * 0.5), Kit.W);
            if (!roof) return;
            int n = Math.Max(2, (int)Math.Round(length / 9)); double rh = top + 4.2;
            for (int i = 0; i <= n; i++) { V3 c = bk + r * (-hw + length * i / n) - f * 0.4; _m.Beam(Mat.Steel, c, c + u * rh, f, 0.3, 0.34, Kit.W); _m.Beam(Mat.Steel, c + u * rh, c + u * (rh + 0.9) + f * (depth + 2.6), u, 0.22, 0.34, Kit.W); _m.Beam(Mat.Steel, c + u * (rh - 2.2), c + u * (rh + 0.35) + f * (depth * 0.5), u, 0.14, 0.14, Kit.W); }
            V3 ra = bk + u * (rh + 0.2) - f * 0.8, rb = bk + u * (rh + 1.15) + f * (depth + 2.8); V3 mid = (ra + rb) * 0.5; _m.Box(Mat.PanelLight, new Pose(mid, Qd.Look((rb - ra).Normalized, u)), new V3(hw + 1, 0.12, (rb - ra).Length * 0.5), Kit.W); _m.Box(Mat.LightAccent, new Pose(rb + f * 0.05, p.q), new V3(hw + 1, 0.09, 0.05), Kit.W);
            if (_theme.Env.Night > 0) for (int i = 0; i < n; i++) { V3 c = mid + r * (-hw + length * (i + 0.5) / n) - u * 0.4; _m.Box(Mat.LightWhite, new Pose(c, p.q), new V3(1.2, 0.04, 0.12), Kit.W); _d.Lamps.Add(new Lamp { P = c - u * 0.2, Dir = -u, Colour = new F4(4.5f, 4.2f, 3.8f, 1), Cone = 75, Range = 18 }); }
        }

        /// <summary>Tall light mast beside the road. Contributes to the bake at night.</summary>
        private void Mast(Road r, double s, int side, double height, F4 colour, double arm = 5)
        {
            var n = r.Sample(s); var e = EdgeAt(r, s, side > 0, out Span sp); if (sp == null || n.U.y < 0.6) return; double x = (side > 0 ? n.WR : -n.WL) + side * (Reach(e, sp) + 1.1); V3 b = n.Point(x, 0), inward = (n.R * -side); inward = new V3(inward.x, 0, inward.z).Normalized;
            double g = Math.Max(Ground(b.x, b.z), double.IsNaN(_land.Water) ? -1e9 : _land.Water - 2), top = n.P.y + height; if (!_field.Clear(b.x, b.z, 0.4, g, top, 0.4, r, s - 14, s + 14)) return; V3 head = new V3(b.x, top, b.z) + inward * arm; if (!_field.Clear(head.x, head.z, 1.2, top - 1, top + 1, 0.5, r, s - 14, s + 14)) return;
            bool low = b.y - g > 8; double y0 = low ? b.y - 1.6 : g - 0.5; _m.At(b); Kit.Prism(_m, Mat.PanelDark, new Pose(new V3(b.x, y0, b.z), Qd.Look(inward, V3.Up)), 0.26, 0.26, 0.14, 0.14, top - y0, 0.08, Kit.W); if (low) _m.Beam(Mat.PanelDark, new V3(b.x, y0 + 0.3, b.z), n.Point((side > 0 ? n.WR : -n.WL) + side * 0.2, -0.8), V3.Up, 0.5, 0.3, Kit.W);
            _m.Beam(Mat.PanelDark, new V3(b.x, top - 0.1, b.z), head + V3.Up * 0.25, V3.Up, 0.16, 0.2, Kit.W); var hp = new Pose(head + V3.Up * 0.1, Qd.Look(inward, V3.Up)); _m.Bevel(Mat.PanelDark, hp, new V3(0.42, 0.10, 1.0), 0.05, Kit.W); _m.Box(Mat.LightWhite, new Pose(hp.p - V3.Up * 0.11, hp.q), new V3(0.32, 0.02, 0.86), Kit.W);
            _d.Lamps.Add(new Lamp { P = head - V3.Up * 0.2, Dir = -V3.Up, Colour = colour, Cone = 64, Range = height * 2.6 });
        }

        /// <summary>Little lamps set along both edges.</summary>
        /// <summary>Where the whole floor is missing its frame is still there, well below the car: steel that shows what the walls hang on.</summary>
        private void Girders(double step, Mat m)
        {
            foreach (var r in _d.Roads) foreach (var z in r.Zones)
            {
                if (!z.Hole) continue; var a = r.Sample((z.S0 + z.S1) * 0.5); if (z.X0 > -a.WL + 0.6 || z.X1 < a.WR - 0.6) continue;
                int n = Math.Max(1, (int)Math.Round((z.S1 - z.S0) / step));
                for (int i = 0; i < n; i++)
                {
                    var q = r.Sample(z.S0 + (z.S1 - z.S0) * (i + 0.5) / n); V3 l = q.Point(-q.WL - 0.1, -0.95), t = q.Point(q.WR + 0.1, -0.95), c = q.Point(0, -2.6); _m.At(c);
                    _m.Beam(m, l, t, q.U, 0.22, 0.34, Kit.W, 0); _m.Beam(m, l, c, q.U, 0.14, 0.14, Kit.W, 0); _m.Beam(m, c, t, q.U, 0.14, 0.14, Kit.W, 0); _m.Beam(m, (l + t) * 0.5, c, q.T, 0.14, 0.14, Kit.W, 0);
                    if (i > 0) { var o = r.Sample(z.S0 + (z.S1 - z.S0) * (i - 0.5) / n); _m.Beam(m, o.Point(0, -2.6), c, q.U, 0.18, 0.18, Kit.W, 0); }
                }
            }
        }

        /// <summary>Ribs behind tall walls. Without them the shell looks like a toy from the stands and from the roads below.</summary>
        private void WallRibs(double step, Mat m)
        {
            const int N = 8;
            foreach (var r in _d.Roads) for (double s = step * 0.5; s < r.Length; s += step) for (int side = -1; side <= 1; side += 2)
            {
                var e = EdgeAt(r, s, side > 0, out Span sp); if (sp == null || e.Kind != EdgeKind.Quarter || e.Angle < 60) continue;
                var n = r.Sample(s); double w = side > 0 ? n.WR : n.WL, q = side > 0 ? n.QR : n.QL, k = side > 0 ? n.KR : n.KL; if (q < 0.7 || k < 0.5 || Math.Abs(r.EdgeTilt(n, side)) > 0.02) continue;
                double len = e.Slope * k, y0 = r.HeightAt(n, side * w); var c = new V3[N + 1]; var size = new double[(N + 1) * 2];
                for (int i = 0; i <= N; i++)
                {
                    e.OnSlope(len * (0.05 + 0.93 * i / N), q, out double x, out double y, out double nx, out double ny);
                    double depth = DM.Lerp(0.95, 0.32, i / (double)N), off = 0.34 + depth * 0.5;
                    c[i] = n.Point(side * (w + x - nx * off), y0 + y - ny * off); size[i * 2] = 0.32; size[i * 2 + 1] = depth;
                }
                _m.At(c[N / 2]); Kit.Loft(_m, m, c, n.T, size, Kit.W);
            }
        }

        private void EdgeStuds(double step, Mat m)
        {
            foreach (var r in _d.Roads) for (double s = 6; s < r.Length - 2; s += step) for (int side = -1; side <= 1; side += 2)
            {
                var e = EdgeAt(r, s, side > 0, out Span sp); if (sp == null || sp.Tunnel > 0 || e.Kind != EdgeKind.Curb && e.Kind != EdgeKind.Open) continue; var n = r.Sample(s); double x = (side > 0 ? n.WR + 0.45 : -n.WL - 0.45);
                Pose p = new Pose(n.Point(x, n.Dish + 0.08), n.Rotation); _m.At(p.p, true); _m.Box(m, p, new V3(0.09, 0.03, 0.22), Kit.W, false);
            }
        }
    }
}
