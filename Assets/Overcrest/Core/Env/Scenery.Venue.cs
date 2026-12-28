using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    public sealed partial class Scenery
    {
        // ---------------------------------------------------------------- spectators beside the road

        /// <summary>Places a stand parallel to the road on its own podium. Returns false when there is no room for it.</summary>
        private bool StandBeside(Road r, double s, int side, double length, int tiers, double gap = 2.4, bool roof = true)
        {
            if (s - length * 0.5 < 0 || s + length * 0.5 > r.Length) return false; var e = EdgeAt(r, s, side > 0, out Span sp); if (sp == null || sp.Tunnel > 0) return false; var n = r.Sample(s); if (n.U.y < 0.92 || Math.Abs(n.T.y) > 0.16) return false;
            V3 o = new V3(n.R.x * side, 0, n.R.z * side).Normalized, along = V3.Cross(V3.Up, o); V3 p = n.Point((side > 0 ? n.WR : -n.WL) + side * (Reach(e, sp) + gap), 0); p.y = n.P.y - 1.0; double depth = tiers * 0.95 + 1.2, half = length * 0.5;
            for (double q = s - half - 6; q <= s + half + 6; q += 4) { if (q < 0 || q > r.Length) return false; var m = r.Sample(q); V3 w = m.Point((side > 0 ? m.WR : -m.WL) + side * Reach(EdgeAt(r, q, side > 0, out Span sq), sq), 0); if (V3.Dot(w - p, o) > -0.6) return false; if (Math.Abs(w.y - n.P.y) > 4) return false; }
            for (double a = -half; a <= half + 0.1; a += length / Math.Ceiling(length / 6)) for (double b = 0.5; b <= depth; b += 4) { V3 q = p + along * a + o * b; if (!_field.Clear(q.x, q.z, 1.5, p.y - 4, p.y + tiers * 0.62 + 8, 0.3, r, s - half - 20, s + half + 20)) return false; }
            Podium(p + o * (depth * 0.5), Qd.Look(-o, V3.Up), half + 1.2, depth * 0.5 + 0.6, 0.9); Stand(new Pose(p, Qd.Look(-o, V3.Up)), length, tiers, roof); return true;
        }

        /// <summary>Flat base that reaches the ground: solid when low, on columns when high or above water.</summary>
        private void Podium(in V3 top, in Qd q, double hx, double hz, double thick, Mat m = Mat.Concrete)
        {
            _m.At(top); double low = 1e9; for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) { V3 c = top + q * new V3(i * hx, 0, j * hz); low = Math.Min(low, Ground(c.x, c.z)); }
            double h = top.y - low; if (h < 0.3) h = 0.3;
            if (h < 9) { Kit.Prism(_m, m, new Pose(new V3(top.x, top.y - h - 0.8, top.z), q), hx, hz, hx, hz, h + 0.8, 0.3, Kit.W); return; }
            _m.Bevel(Mat.PanelLight, new Pose(top - V3.Up * (thick * 0.5), q), new V3(hx, thick * 0.5, hz), 0.15, Kit.W); int nx = Math.Max(2, (int)Math.Round(hx * 2 / 13)); int nz = hz > 6 ? 2 : 1;
            for (int i = 0; i < nx; i++) for (int j = 0; j < nz; j++) { V3 c = top + q * new V3((i + 0.5) / nx * hx * 2 - hx, 0, nz == 1 ? 0 : (j - 0.5) * hz * 1.1); double g = Ground(c.x, c.z); if (!_field.Clear(c.x, c.z, 0.8, g, top.y - 3, 0.6)) continue; Kit.Prism(_m, Mat.PanelLight, new Pose(new V3(c.x, g - 2, c.z), q), 0.75, 0.75, 0.6, 0.6, top.y - thick - g + 2, 0.2, Kit.W, false); }
        }

        /// <summary>Tries positions around the wanted one until a stand fits.</summary>
        private bool StandNear(Road r, double s, int side, double length, int tiers, bool roof = true)
        {
            for (int k = 0; k < 11; k++) { double q = s + ((k + 1) / 2) * 9 * ((k & 1) == 0 ? 1 : -1); if (StandBeside(r, q, side, length, tiers, _b.Open != null ? 15 : 2.4, roof)) return true; }
            return length > 26 && StandNear(r, s, side, length * 0.62, Math.Max(4, tiers - 2), roof);
        }

        private void Venue()
        {
            Road a = _d.Roads[0]; Gate fin = _d.Gates.Find(g => g.Kind == GateKind.Finish); double start = _d.Gates.Find(g => g.Kind == GateKind.Start).S;
            StandNear(a, start + 26, -1, 58, 9); StandNear(a, start + 26, 1, 58, 9); if (fin != null) { StandNear(fin.Road, fin.S - 34, 1, 48, 8); StandNear(fin.Road, fin.S - 34, -1, 48, 8); }
            if (_b.Open == null) SideBoards();
        }

        /// <summary>Low sponsor boards along straights. They flick past close to the car and make speed visible.</summary>
        private void SideBoards()
        {
            const double Step = 6.4; int run = 0, idx = 0;
            foreach (var r in _d.Roads)
            {
                double s = 46; run = 0;
                while (s < r.Length - 30)
                {
                    var n = r.Sample(s); var n2 = r.Sample(s + Step); bool straight = Math.Abs(n.Kh) < 1 / 420.0 && Math.Abs(n2.Kh) < 1 / 420.0 && n.U.y > 0.93 && Math.Abs(n.Kv) < 1 / 160.0;
                    if (!straight) { run = 0; s += Step; continue; }
                    run++; if (run < 3) { s += Step; continue; }
                    int group = run / 9; if (run % 9 < 6) for (int side = -1; side <= 1; side += 2) if (((group + (side > 0 ? 1 : 0)) & 1) == 0 || (idx & 3) == 3) SideBoard(r, s, side, idx * 3 + group);
                    if (run % 9 == 8) idx++; s += Step;
                }
                idx++;
            }
        }

        private void SideBoard(Road r, double s, int side, int banner)
        {
            var e = EdgeAt(r, s, side > 0, out Span sp); if (sp == null || sp.Tunnel > 0 || !(e.Kind == EdgeKind.Curb || e.Kind == EdgeKind.Open || e.Kind == EdgeKind.Rail || e.Kind == EdgeKind.Shoulder)) return; foreach (var g in _d.Gates) if (g.Road == r && Math.Abs(g.S - s) < 14) return;
            var n = r.Sample(s); double w = 5.6, h = 1.18, x = (side > 0 ? n.WR : -n.WL) + side * (Reach(e, sp) + 0.75); V3 b = n.Point(x, 0), p = b + n.U * (h * 0.5 + 0.18); if (_land != null && Ground(p.x, p.z) > b.y + 0.5) return; if (!_field.Clear(p.x, p.z, 2.4, p.y - 1, p.y + 1, 0, r, s - 16, s + 16)) return;
            V3 look = (n.R * -side - n.T * 0.05 + n.U * 0.16).Normalized; var pose = new Pose(p, Qd.Look(look, n.U)); _m.At(p); _m.Box(Mat.PanelDark, new Pose(p - look * 0.06, pose.q), new V3(w * 0.5, h * 0.5 + 0.03, 0.05), Kit.W);
            V3 rx = pose.q.Right * (w * 0.5), ry = pose.q.Up * (h * 0.5); Kit.Sheet(_m, Mat.Sign, p + rx - ry, p + rx + ry, p - rx + ry, p - rx - ry, Signs.Banner(banner), Kit.W);
            for (int k = -1; k <= 1; k += 2) _m.Beam(Mat.PanelDark, b + n.T * (k * w * 0.34) + n.R * (side * 0.35) + n.U * 0.75, b + n.T * (k * w * 0.34) - n.R * (side * 0.65) - n.U * 0.45, n.T, 0.12, 0.12, Kit.W);
        }

        /// <summary>Light masts for tracks driven in the dark, alternating sides.</summary>
        private void Masts(double step, double height, F4 colour)
        {
            foreach (var r in _d.Roads) { int k = 0; for (double s = 30; s < r.Length - 6; s += step) { k++; int side = (k & 1) == 0 ? 1 : -1; var n = r.Sample(s); if (Math.Abs(n.Kh) > 1 / 200.0) side = n.Kh > 0 ? -1 : 1; Mast(r, s, side, height, colour); } }
        }

        // ---------------------------------------------------------------- things that move

        private static Prop Bob(MeshSet m, in V3 p, double yaw, double height, double period, double phase) { return new Prop { Mesh = m, Base = new Pose(p, Qd.AxisAngle(V3.Up, yaw)), Swing = V3.Up * height, Period = period, Phase = phase }; }

        private MeshSet _rotor;
        private void Turbine(in V3 g, double h, double yaw)
        {
            _m.At(g); var pose = new Pose(g - V3.Up * 3, Qd.AxisAngle(V3.Up, yaw)); _m.Lathe(Mat.PanelLight, pose, new double[] { h * 0.030, 0, h * 0.016, h + 3 }, 14, Kit.W); V3 hub = g + V3.Up * (h + 1.4), f = pose.q.Forward;
            _m.Bevel(Mat.PanelLight, new Pose(hub - f * (h * 0.012), pose.q), new V3(h * 0.019, h * 0.019, h * 0.052), h * 0.006, Kit.W); _m.Box(Mat.LightAccent, new Pose(hub + V3.Up * (h * 0.022), pose.q), new V3(0.4, 0.3, 0.4), Kit.W);
            if (_rotor == null)
            {
                _rotor = new MeshSet(); _rotor.Lathe(Mat.PanelLight, new Pose(V3.Zero, Qd.AxisAngle(V3.Right, DM.HALF_PI)), new double[] { 1.5, -0.6, 1.5, 0.8, 1.0, 1.8, 0.05, 2.2 }, 12, Kit.W);
                for (int k = 0; k < 3; k++)
                {
                    var q = Qd.AxisAngle(V3.Forward, k * DM.TAU / 3); V3[] sec = null; var st = new double[] { 0.8, 0.9, 0.7, 5, 1.9, 0.55, 14, 1.5, 0.35, 28, 0.9, 0.2, 42, 0.18, 0.06 };
                    for (int i = 0; i < st.Length / 3; i++) { double y = st[i * 3], c = st[i * 3 + 1], t = st[i * 3 + 2], tw = 0.5 - 0.45 * i / 4.0; DM.SinCos(tw, out double sn, out double cs); V3 u = new V3(cs, 0, sn), v = new V3(-sn, 0, cs); var now = new[] { q * (V3.Up * y + u * c * 0.6), q * (V3.Up * y + v * t), q * (V3.Up * y - u * c), q * (V3.Up * y - v * t) }; if (sec != null) for (int e = 0; e < 4; e++) { int e2 = (e + 1) & 3; _rotor.Quad(Mat.PanelLight, sec[e], now[e], now[e2], sec[e2], Kit.W); _rotor.Quad(Mat.PanelLight, sec[e2], now[e2], now[e], sec[e], Kit.W); } sec = now; }
                }
            }
            _d.Props.Add(new Prop { Mesh = _rotor, Base = new Pose(hub + f * (h * 0.045), pose.q), Axis = V3.Forward, Spin = _rng.Range(0.75, 1.05), Phase = _rng.Next() });
        }

        private MeshSet _boat;
        private void Boat(in V3 p, double yaw)
        {
            if (_boat == null)
            {
                _boat = new MeshSet(); var m = _boat; int N = 10; var L = new V3[N + 1]; var R = new V3[N + 1]; var K = new V3[N + 1];
                for (int i = 0; i <= N; i++) { double t = i / (double)N, z = DM.Lerp(-5.2, 5.6, t), w = 1.75 * DM.Pow(DM.Sin(DM.PI * DM.Lerp(0.30, 1.0, t)), 0.75), y = 1.15 + 0.5 * t * t; L[i] = new V3(-w, y, z); R[i] = new V3(w, y, z); K[i] = new V3(0, -0.6 * (1 - t * t * t), z * 0.94); }
                for (int i = 0; i < N; i++) { m.Quad(Mat.PanelLight, K[i + 1], L[i + 1], L[i], K[i], Kit.W); m.Quad(Mat.PanelLight, K[i], R[i], R[i + 1], K[i + 1], Kit.W); m.Quad(Mat.Bark, L[i], L[i + 1], R[i + 1], R[i], Kit.W); }
                m.Quad(Mat.PanelLight, K[0], L[0], R[0], R[0], Kit.W); Kit.Prism(m, Mat.PanelLight, new Pose(new V3(0, 1.2, -0.6), Qd.Identity), 0.95, 2.1, 0.7, 1.6, 0.65, 0.2, Kit.W); m.Tube(Mat.Steel, new V3(0, 1, 0.9), new V3(0, 14.5, 0.7), 0.09, 0.05, 6, Kit.W); m.Tube(Mat.Steel, new V3(0, 2.4, 0.8), new V3(0.8, 2.3, -4.4), 0.07, 0.05, 6, Kit.W);
                Sail(m, new V3(0.05, 2.6, 0.75), new V3(0.05, 14.0, 0.68), new V3(0.82, 2.55, -4.3), 0.7, Kit.W); Sail(m, new V3(0.05, 1.9, 5.3), new V3(0.05, 12.6, 0.85), new V3(0.7, 2.1, 1.4), 0.5, Kit.Paint(0xFF6A3D, 1.1));
            }
            _d.Props.Add(Bob(_boat, p, yaw, 0.22, _rng.Range(4.5, 7), _rng.Next()));
        }

        /// <summary>Triangular cloth with a belly, visible from both sides.</summary>
        private static void Sail(MeshSet m, V3 tack, V3 head, V3 clew, double belly, C32 col)
        {
            const int N = 5; V3 n = V3.Cross(head - tack, clew - tack).Normalized; V3 P(int i, int j) { double u = i / (double)N, v = j / (double)N; V3 q = V3.Lerp(V3.Lerp(tack, clew, u), head, v); return q + n * (belly * 4 * u * (1 - u) * (1 - v * 0.8)); }
            for (int i = 0; i < N; i++) for (int j = 0; j < N; j++) { V3 a = P(i, j), b = P(i, j + 1), c = P(i + 1, j + 1), d = P(i + 1, j); m.Quad(Mat.Fabric, a, b, c, d, col); m.Quad(Mat.Fabric, d, c, b, a, col); }
        }

        private void Balloon(in V3 p, uint a, uint b, double size, double phase)
        {
            var m = new MeshSet(); const int N = 16, K = 11; C32 ca = Kit.Paint(a, 1.15), cb = Kit.Paint(b, 1.15); double R = size;
            for (int i = 0; i < N; i++) for (int k = 0; k < K; k++)
            {
                V3 Q(int ii, int kk) { double t = kk / (double)K, y = -1.25 + 2.25 * t, w = t < 0.42 ? DM.Lerp(0.22, 0.96, DM.Sin(t / 0.42 * DM.HALF_PI)) : Math.Sqrt(Math.Max(0, 1 - DM.Sq((t - 0.42) / 0.58) * 0.999)) * 0.98 + 0.0; DM.SinCos(ii * DM.TAU / N, out double s, out double c); double bulge = 1; return new V3(s * w * R * bulge, y * R, c * w * R * bulge); }
                bool band = k >= 5 && k <= 6; m.Quad(Mat.Fabric, Q(i, k), Q(i, k + 1), Q(i + 1, k + 1), Q(i + 1, k), band ? Kit.W : (i & 1) == 0 ? ca : cb);
            }
            m.Bevel(Mat.Bark, new Pose(new V3(0, -1.25 * R - 3.4, 0), Qd.Identity), new V3(0.9, 0.7, 0.9), 0.1, Kit.W); for (int i = 0; i < 4; i++) { double sx = (i & 1) == 0 ? -1 : 1, sz = i < 2 ? -1 : 1; m.Beam(Mat.Rubber, new V3(sx * 0.85, -1.25 * R - 2.7, sz * 0.85), new V3(sx * 0.2 * R, -1.24 * R, sz * 0.2 * R), V3.Up, 0.05, 0.05, Kit.W); }
            _d.Props.Add(new Prop { Mesh = m, Base = new Pose(p, Qd.Identity), Swing = new V3(6, 7, 4), Period = _rng.Range(38, 60), Phase = phase, Spin = 0.02 });
        }
    }
}
