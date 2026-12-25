using System;
using System.Collections.Generic;
using System.Linq;
using Overcrest.Core;

namespace Overcrest.Lab
{
    /// <summary>
    /// The Overcrest prototype: closed canopy, free standing front fenders, side pods that grow into the rear arches, fin
    /// and a high wing. Built in metres with the ground at y = 0, nose towards +z, then moved so that the origin is the
    /// centre of mass the physics uses.
    /// </summary>
    public sealed class CarModel
    {
        public const double Ride = 0.5011, WX = 0.80, ZF = 1.38, ZR = -1.30, R = 0.34;
        public readonly MeshSet Body = new MeshSet(), WheelF = new MeshSet(), WheelR = new MeshSet(), HubF = new MeshSet(), HubR = new MeshSet();
        MeshSet _m; readonly int _lv; readonly double _st;

        enum Trim { Carbon, Black, Rubber, Rim, Metal, Accent, Disc, Mesh, Tread, White }
        static (C32 c, F4 a) Of(Trim t) => t switch
        {
            // colour (linear), aux: metallic, roughness, pattern (1 weave, 2 tread, 3 mesh), special (1 accent colour, 2 brake heat)
            Trim.Carbon => (Sq(0.020, 0.021, 0.024), new F4(0, 0.30f, 1, 0)),
            Trim.Black => (Sq(0.014, 0.014, 0.016), new F4(0, 0.55f, 0, 0)),
            Trim.Rubber => (Sq(0.016, 0.016, 0.017), new F4(0, 0.82f, 0, 0)),
            Trim.Tread => (Sq(0.020, 0.020, 0.021), new F4(0, 0.86f, 2, 0)),
            Trim.Rim => (Sq(0.20, 0.205, 0.215), new F4(0.9f, 0.32f, 0, 0)),
            Trim.Metal => (Sq(0.50, 0.51, 0.53), new F4(1, 0.30f, 0, 0)),
            Trim.Accent => (Sq(1, 1, 1), new F4(0, 0.35f, 0, 1)),
            Trim.Disc => (Sq(0.30, 0.30, 0.31), new F4(1, 0.38f, 0, 2)),
            Trim.Mesh => (Sq(0.030, 0.031, 0.034), new F4(0.4f, 0.5f, 3, 0)),
            _ => (Sq(0.72, 0.72, 0.73), new F4(0, 0.4f, 0, 0)),
        };

        static C32 Sq(double r, double g, double b) => C32.From(Math.Sqrt(r), Math.Sqrt(g), Math.Sqrt(b), 1);

        public CarModel(int detail)
        {
            _lv = detail >= 2 ? 3 : 2; _st = detail >= 2 ? 0.072 : 0.13;
            _m = Body; Fuselage(); Canopy(); FrontFender(); SidePod(); Floor(); Nose(); Tail(); Occluders = Copy(Body); Wing(); Details(); if (detail >= 2) Decals();
            foreach (var p in Body.Parts) Shift(p, new V3(0, -Ride, 0));
            _m = WheelF; Wheel(0.27, detail); _m = WheelR; Wheel(0.33, detail); _m = HubF; Hub(1); _m = HubR; Hub(-1);
        }

        /// <summary>The large shapes only. Thin parts would leave dirty spots in the ambient shading.</summary>
        public readonly MeshSet Occluders;
        /// <summary>Vertices that hardly see any light but do show, so the bake must not remove their triangles.</summary>
        public readonly List<(MeshPart part, int from, int count)> Keep = new List<(MeshPart, int, int)>();
        static MeshSet Copy(MeshSet m) { var r = new MeshSet(); foreach (var p in m.Parts) { var q = r.Fresh(p.Material); q.Pos.AddRange(p.Pos); q.Idx.AddRange(p.Idx); } return r; }

        // ---------------------------------------------------------------- decals: patches laid onto the finished body

        CollisionMesh _skin; readonly int[] _stack = new int[256];
        static (double u0, double v0, double u1, double v1) Px(double x, double y, double w, double h) => (x / 1024, 1 - (y + h) / 512, (x + w) / 1024, 1 - y / 512);
        static (double, double, double, double) Sponsor(int i) => Px((i & 3) * 256 + 1, 128 + (i >> 2) * 64 + 1, 254, 62);
        static readonly (double, double, double, double) Team = Px(120, 4, 790, 120), Zero = Px(1, 257, 100, 190), Solid = Px(8, 456, 100, 48), Fuel = Px(130, 449, 124, 62), Arrow = Px(258, 449, 124, 62), Mark = Px(770, 449, 124, 62), Lift = Px(514, 449, 124, 62);

        bool Touch(V3 o, V3 d, double max, out V3 p, out V3 n)
        {
            p = o; n = -d; if (!_skin.Raycast(o, d, max, _stack, out int tri, out double t, out double u, out double v)) return false; p = o + d * t; n = _skin.SmoothNormal(tri, u, v); if (n.LengthSq < 0.5) n = _skin.FaceNormal(tri); return true;
        }

        /// <summary>Lays a picture onto the body: centre, viewing direction, direction of reading, size. ink: 0 contrasts with the paint, 1 white, 2 accent, 3 black.</summary>
        void Decal((double u0, double v0, double u1, double v1) r, V3 c, V3 dir, V3 right, double w, double h, int ink, int digit = 0, double reach = 0.35, double lift = 0.0018)
        {
            dir = dir.Normalized; right = V3.Reject(right, dir).Normalized; V3 up = V3.Cross(dir, right); int nx = Math.Max(2, (int)Math.Ceiling(w / 0.05)), ny = Math.Max(2, (int)Math.Ceiling(h / 0.04)); var m = _m.Part(Mat.CarDecal); var id = new int[(nx + 1) * (ny + 1)];
            for (int j = 0; j <= ny; j++) for (int i = 0; i <= nx; i++)
            {
                double a = i / (double)nx, b = j / (double)ny; V3 o = c + right * ((a - 0.5) * w) + up * ((b - 0.5) * h) - dir * reach; id[j * (nx + 1) + i] = Touch(o, dir, reach * 2, out V3 p, out V3 n) ? MeshSet.V(m, p + n * lift, n, right, 1, DM.Lerp(r.u0, r.u1, a), DM.Lerp(r.v0, r.v1, b), new F4(ink, digit, 0, 0), MeshSet.White) : -1;
            }
            for (int j = 0; j < ny; j++) for (int i = 0; i < nx; i++) { int q = j * (nx + 1) + i, a = id[q], b = id[q + nx + 1], e = id[q + nx + 2], d = id[q + 1]; if (a < 0 || b < 0 || e < 0 || d < 0) continue; if (((V3)m.Pos[a] - (V3)m.Pos[e]).Length > 0.35) continue; MeshSet.T(m, a, b, e); MeshSet.T(m, a, e, d); }
        }

        /// <summary>Panel gap along a path of points above the body, seen from dir.</summary>
        void Seam(V3 dir, double width, int ink, params V3[] path)
        {
            dir = dir.Normalized; var pts = new List<(V3 p, V3 n)>(); for (int i = 0; i + 1 < path.Length; i++) { int k = Math.Max(1, (int)Math.Ceiling((path[i + 1] - path[i]).Length / 0.03)); for (int j = i == 0 ? 0 : 1; j <= k; j++) if (Touch(V3.Lerp(path[i], path[i + 1], j / (double)k) - dir * 0.5, dir, 1.2, out V3 p, out V3 n)) pts.Add((p, n)); }
            var m = _m.Part(Mat.CarDecal); int last = -1; double u = (Solid.Item1 + Solid.Item3) * 0.5, v = (Solid.Item2 + Solid.Item4) * 0.5;
            for (int i = 0; i < pts.Count; i++) { V3 t = (pts[Math.Min(pts.Count - 1, i + 1)].p - pts[Math.Max(0, i - 1)].p).Normalized, s = V3.Cross(pts[i].n, t).Normalized * (width * 0.5), p = pts[i].p + pts[i].n * 0.0012; bool jump = i > 0 && (pts[i].p - pts[i - 1].p).Length > 0.09; int a = MeshSet.V(m, p - s, pts[i].n, t, 1, u, v, new F4(ink, 0, 0, 0), MeshSet.White); MeshSet.V(m, p + s, pts[i].n, t, 1, u, v, new F4(ink, 0, 0, 0), MeshSet.White); if (last >= 0 && !jump) { V3 g = V3.Cross((V3)m.Pos[a] - (V3)m.Pos[last], (V3)m.Pos[last + 1] - (V3)m.Pos[last]); if (V3.Dot(g, pts[i].n) > 0) { MeshSet.T(m, last, a, a + 1); MeshSet.T(m, last, a + 1, last + 1); } else { MeshSet.T(m, last, a + 1, a); MeshSet.T(m, last, last + 1, a + 1); } } last = a; }
        }

        void Decals()
        {
            var b = new CollisionMesh.Builder(); foreach (var q in Body.Parts) if (q.Material == Mat.CarPaint || q.Material == Mat.CarGlass) for (int i = 0; i < q.Idx.Count; i += 3) { int x = q.Idx[i], y = q.Idx[i + 1], z = q.Idx[i + 2]; b.Tri((V3)q.Pos[x], (V3)q.Pos[y], (V3)q.Pos[z], (V3)q.Nrm[x], (V3)q.Nrm[y], (V3)q.Nrm[z], Surf.Barrier); } _skin = b.Build();
            V3 dn = -V3.Up, rt = V3.Right, fw = V3.Forward;
            Decal(Team, new V3(0, 1.1, -1.955), dn, rt, 1.06, 0.16, 1, 0, 0.12); Decal(Mark, new V3(0, 0.55, 1.88), new V3(0, -1, -0.35), -rt, 0.10, 0.05, 0);
            Both(s =>
            {
                V3 side = new V3(-s, 0, 0), read = fw * s; // text on the left runs to the back, on the right to the front
                Decal(Team, new V3(s, 0.452, 0.02), side, read, 0.80, 0.118, 0); Decal(Sponsor(0), new V3(s * 0.80, 0.8, -1.72), new V3(-s * 0.15, -1, 0), rt, 0.30, 0.075, 0, 0, 0.5); Decal(Sponsor(3), new V3(s * 0.70, 0.62, -0.02), new V3(-s * 0.2, -1, 0), rt, 0.26, 0.065, 0, 0, 0.12); Decal(Sponsor(7), new V3(s, 0.255, -0.25), side, read, 0.40, 0.10, 1); Decal(Sponsor(4), new V3(s, 0.255, 0.28), side, read, 0.34, 0.085, 1);
                Decal(Sponsor(2), new V3(s, 0.42, 1.93), side, new V3(0, -0.60, 1) * s, 0.22, 0.055, 0); Decal(Sponsor(6), new V3(s, 0.50, -1.83), side, read, 0.30, 0.075, 0); Decal(Sponsor(5), new V3(s, 1.03, -2.06), side, read, 0.30, 0.075, 1, 0, 0.12);
                for (int d = 0; d < 2; d++) { Decal(Zero, new V3(s * 0.5, 0.875, -0.73) + read * ((d - 0.5) * 0.098), new V3(-s, -0.25, 0), read, 0.095, 0.165, 0, d + 1, 0.4); Decal(Zero, new V3(s * 0.79 - (d - 0.5) * 0.088, 0.9, 1.52), new V3(0, -1, -0.45), -rt, 0.085, 0.15, 0, d + 1, 0.4); }
                Decal(Fuel, new V3(s * 0.52, 0.8, -0.40), new V3(-s * 0.4, -1, 0), rt, 0.11, 0.055, 3, 0, 0.25); Decal(Lift, new V3(s, 0.325, -1.98), side, read, 0.09, 0.045, 1);
                // panel gaps
                V3 dg = new V3(-s, -0.9, 0); V3 D(double x, double y, double z) => new V3(s * x, y, z);
                Seam(dg, 0.006, 3, D(0.45, 0.78, 0.52), D(0.80, 0.68, 0.55), D(1.0, 0.45, 0.42), D(1.0, 0.34, 0.36)); Seam(dg, 0.006, 3, D(0.42, 0.82, -0.36), D(0.80, 0.70, -0.40), D(1.0, 0.45, -0.46), D(1.0, 0.34, -0.50));
                Seam(dn, 0.006, 3, D(0.0, 0.9, 1.06), D(0.18, 0.9, 1.05), D(0.40, 0.9, 0.98)); Seam(dn, 0.006, 3, D(0.10, 1, -1.50), D(0.45, 1, -1.56), D(0.99, 1, -1.62)); Seam(side, 0.006, 3, D(1, 0.74, -1.62), D(1, 0.40, -1.72)); Seam(new V3(0, -1, -0.5), 0.006, 3, D(0.61, 1, 1.77), D(0.98, 1, 1.77)); Seam(side, 0.006, 3, D(1, 0.55, 1.77), D(1, 0.32, 1.79));
            });
        }

        static void Shift(MeshPart p, V3 d) { for (int i = 0; i < p.Pos.Count; i++) p.Pos[i] = new F3((V3)p.Pos[i] + d); p.Min = new F3((V3)p.Min + d); p.Max = new F3((V3)p.Max + d); }

        /// <summary>Runs geometry code and gives everything it adds the look of one trim material.</summary>
        void As(Trim t, Action<Mat> a) { var (c, x) = Of(t); As(Mat.CarTrim, c, x, a); } // trim colours are stored as square roots
        void As(Mat mat, C32 c, F4 aux, Action<Mat> a) { var p = _m.Part(mat); int n = p.Pos.Count; a(mat); for (int i = n; i < p.Pos.Count; i++) { p.Col[i] = c; p.Aux[i] = aux; } }
        void Skinned(Skin k, Mat mat, bool flip, bool mirror, C32 c, F4 aux, Func<V3, V3, bool> keep = null) => k.Emit(_m.Part(mat), flip, mirror, c, aux, keep);
        void Skinned(Skin k, Trim t, bool flip, bool mirror, Func<V3, V3, bool> keep = null) { var (c, a) = Of(t); k.Emit(_m.Part(Mat.CarTrim), flip, mirror, c, a, keep); }
        void Paint(Skin k, bool mirror = true, Func<V3, V3, bool> keep = null) => Skinned(k, Mat.CarPaint, false, mirror, MeshSet.White, new F4(0, 0, 0, 0), keep);
        /// <summary>Both halves of a symmetrical piece.</summary>
        static void Both(Action<double> a) { a(1); a(-1); }
        static double Tip(double z, double tip, double len) { double t = DM.Clamp01((tip - z) / len); return Math.Sqrt(Math.Max(0, 1 - (1 - t) * (1 - t))); }

        // ---------------------------------------------------------------- body

        static readonly Key FyB = new Key(2.20, 0.215, 2.10, 0.175, 1.90, 0.15, 1.60, 0.13, 1.10, 0.115, 0, 0.11, -1.5, 0.12, -2.05, 0.30);
        static readonly Key FwB = new Key(2.20, 0.12, 2.05, 0.19, 1.90, 0.225, 1.38, 0.27, 1.10, 0.33, 0.80, 0.44, 0.40, 0.52, 0, 0.54, -0.5, 0.54, -1.2, 0.46, -2.05, 0.40);
        static readonly Key FwM = new Key(2.20, 0.17, 2.05, 0.235, 1.90, 0.265, 1.60, 0.295, 1.38, 0.315, 1.10, 0.38, 0.80, 0.50, 0.40, 0.60, 0, 0.63, -0.5, 0.60, -1.2, 0.50, -2.05, 0.42);
        static readonly Key FwS = new Key(2.20, 0.15, 2.05, 0.205, 1.90, 0.23, 1.60, 0.255, 1.38, 0.27, 1.10, 0.325, 0.80, 0.42, 0.40, 0.52, 0, 0.55, -0.5, 0.52, -1.2, 0.42, -2.05, 0.34);
        static readonly Key FyS = new Key(2.20, 0.295, 2.05, 0.36, 1.90, 0.41, 1.60, 0.485, 1.38, 0.535, 1.10, 0.60, 0.80, 0.655, 0.40, 0.69, 0, 0.70, -0.5, 0.71, -1.2, 0.72, -2.05, 0.66);
        static readonly Key FyT = new Key(2.20, 0.315, 2.05, 0.385, 1.90, 0.44, 1.60, 0.53, 1.38, 0.59, 1.10, 0.665, 0.80, 0.72, 0.40, 0.75, 0, 0.76, -0.5, 0.78, -1.2, 0.78, -2.05, 0.68);
        /// <summary>Raised spine that runs from the nose into the windscreen.</summary>
        static readonly Key FwSpine = new Key(2.20, 0.05, 1.90, 0.075, 1.38, 0.11, 0.95, 0.19, 0.6, 0.30, -2.05, 0.2);

        void Fuselage()
        {
            Cp[] S(double z)
            {
                double t = Tip(z, 2.225, 0.10), yc = 0.255; double Y(double y) => DM.Lerp(yc, y, t); double W(double w) => w * DM.Lerp(0.55, 1, t); double yb = FyB[z], wb = FwB[z], wm = FwM[z], ws = FwS[z], ys = FyS[z], yt = FyT[z], sp = FwSpine[z], ym = DM.Lerp(yb, ys, 0.52);
                return new[] { new Cp(0, Y(yb), z), new Cp(W(wb * 0.7), Y(yb), z), new Cp(W(wb), Y(yb + 0.005), z, 1.2), new Cp(W(wm), Y(ym), z, 0.2), new Cp(W(ws), Y(ys), z, 1.6), new Cp(W(DM.Lerp(ws, sp, 0.6)), Y(DM.Lerp(ys, yt, 0.35)), z), new Cp(W(sp), Y(yt - 0.012), z, 1.4), new Cp(0, Y(yt), z) };
            }
            var st = Skin.Span(-2.05, 2.05, _st * 1.3); st.AddRange(new[] { 2.10, 2.145, 2.18, 2.205, 2.219, 2.2249 }); var k = Skin.Loft(st, S, _lv); Paint(k); Cap(k, 0, Trim.Carbon, true);
        }

        static readonly Key CwC = new Key(1.02, 0.14, 0.90, 0.27, 0.70, 0.375, 0.45, 0.44, 0.10, 0.465, -0.25, 0.45, -0.60, 0.405, -1.00, 0.325, -1.40, 0.24, -1.80, 0.155, -2.06, 0.10);
        static readonly Key CyT = new Key(1.02, 0.69, 0.90, 0.765, 0.70, 0.875, 0.45, 0.99, 0.15, 1.065, -0.10, 1.08, -0.40, 1.065, -0.80, 1.00, -1.20, 0.925, -1.60, 0.845, -2.06, 0.74);
        static double CanopyFade(double z) => 0;

        void Canopy()
        {
            Cp[] S(double z)
            {
                double w = CwC[z], yt = CyT[z], y0 = 0.60, h = yt - y0, sh = DM.Smooth((-0.2 - z) / 0.9); // the glass is round, the engine cover behind it has shoulders
                return new[] { new Cp(w * 1.05, y0, z), new Cp(w * 1.02, y0 + h * 0.36, z), new Cp(w * DM.Lerp(0.86, 0.84, sh), y0 + h * DM.Lerp(0.80, 0.84, sh), z, DM.Lerp(0.15, 0.9, sh)), new Cp(w * DM.Lerp(0.50, 0.45, sh), y0 + h * 0.99, z), new Cp(0, y0 + h * 1.01, z) };
            }
            var st = Skin.Span(-2.05, 0.98, _st, 0.98); st.AddRange(new[] { 1.0, 1.015, 1.0199 }); var k = Skin.Loft(st, S, _lv);
            // glass in front of a raked line, a dark frame along it, bodywork behind
            double Edge(V3 p) => p.z + 0.42 - (p.y - 0.60) * 0.55; var (fc, fa) = Of(Trim.Black); var none = new F4(0, 0, 0, 0);
            Cap(k, 0, Trim.Carbon, true); k.EmitCut(_m.Part(Mat.CarGlass), false, true, MeshSet.White, none, Edge); k.EmitCut(_m.Part(Mat.CarTrim), false, true, fc, fa, p => -Edge(p), p => Edge(p) + 0.055); k.EmitCut(_m.Part(Mat.CarPaint), false, true, MeshSet.White, none, p => -Edge(p) - 0.055);
        }

        const double ArchF = 0.372, ArchR = 0.376;
        static double Arch(double z, double zc, double r, double sill) { double d = Math.Abs(z - zc); return d >= r ? sill : Math.Max(sill, 0.34 + Math.Sqrt(r * r - d * d)); }
        static IEnumerable<double> ArchStations(double zc, double r, int n) { for (int i = 0; i <= n; i++) yield return zc - r * Math.Cos(Math.PI * i / n) * 0.99999; }

        static readonly Key Fxo = new Key(2.16, 0.90, 2.05, 0.945, 1.90, 0.972, 1.70, 0.985, 1.38, 0.99, 1.10, 0.985, 0.90, 0.965, 0.76, 0.93);
        static readonly Key Fxi = new Key(2.16, 0.70, 2.05, 0.645, 1.90, 0.615, 1.70, 0.60, 1.38, 0.595, 1.10, 0.60, 0.90, 0.635, 0.76, 0.70);
        static readonly Key Fyt = new Key(2.16, 0.335, 2.05, 0.43, 1.90, 0.55, 1.70, 0.69, 1.50, 0.785, 1.32, 0.815, 1.12, 0.79, 0.95, 0.73, 0.78, 0.64);
        static readonly Key Fys = new Key(2.16, 0.27, 2.05, 0.345, 1.90, 0.46, 1.70, 0.61, 1.50, 0.715, 1.34, 0.748, 1.12, 0.71, 0.95, 0.63, 0.78, 0.53);

        void FrontFender()
        {
            Cp[] S(double z)
            {
                double xo = Fxo[z], xi = Fxi[z], yt = Fyt[z], ys = Fys[z], yb = DM.Lerp(0.16, 0.13, DM.Smooth((2.16 - z) / 0.2));
                return new[] { new Cp(xo - 0.012, yb, z), new Cp(xo, DM.Lerp(yb, ys, 0.45), z), new Cp(xo - 0.006, ys, z, 1.3), new Cp(DM.Lerp(xo, xi, 0.20), DM.Lerp(ys, yt, 0.94), z, 0.2), new Cp(DM.Lerp(xo, xi, 0.74), yt, z, 0.4), new Cp(xi, ys + 0.02, z, 0.9), new Cp(xi, DM.Lerp(yb, ys, 0.45), z), new Cp(xi + 0.01, yb, z) };
            }
            var st = Skin.Span(0.78, 2.13, _st); st.AddRange(new[] { 2.15, 2.16 }); foreach (double z in ArchStations(ZF, ArchF, _st < 0.08 ? 18 : 10)) { st.RemoveAll(q => Math.Abs(q - z) < 0.018 && q < 2.1 && q > 0.8); st.Add(z); } st.Sort();
            var k = Skin.Loft(st, S, _lv); int C = k.Cols; k.Trim(z => Arch(z, ZF, ArchF, 0.12), 0, C / 2); k.Trim(z => Arch(z, ZF, ArchF, 0.12), C - 1, C / 2); Paint(k); Lip(k, 0, -1); Lip(k, C - 1, 1);
            Liner(ZF, ArchF, 0.612, 0.945); Screen(ZF, ArchF, 0.607); Cap(k, 0, Trim.Black, true); Cap(k, k.Rows - 1, Trim.Carbon, false);
        }

        static readonly Key Pxo = new Key(0.62, 0.915, 0.50, 0.94, 0.20, 0.925, -0.10, 0.91, -0.45, 0.925, -0.80, 0.965, -1.10, 0.995, -1.35, 1.0, -1.65, 0.99, -1.90, 0.965, -2.10, 0.92);
        static readonly Key Pyt = new Key(0.62, 0.575, 0.50, 0.60, 0.20, 0.605, -0.10, 0.61, -0.45, 0.665, -0.80, 0.765, -1.05, 0.82, -1.30, 0.838, -1.55, 0.82, -1.80, 0.765, -2.10, 0.675);
        static readonly Key Pys = new Key(0.62, 0.48, 0.50, 0.505, 0.20, 0.51, -0.10, 0.515, -0.45, 0.57, -0.80, 0.68, -1.05, 0.74, -1.30, 0.758, -1.55, 0.735, -1.80, 0.67, -2.10, 0.58);
        static readonly Key Pxi = new Key(0.62, 0.50, 0.40, 0.44, 0, 0.42, -0.5, 0.40, -1.0, 0.37, -1.6, 0.33, -2.10, 0.30);
        static readonly Key Pyb = new Key(0.62, 0.17, 0.30, 0.15, -0.80, 0.15, -1.75, 0.20, -2.10, 0.30);

        void SidePod()
        {
            Cp[] S(double z)
            {
                double xo = Pxo[z], xi = Pxi[z], yt = Pyt[z], ys = Pys[z], yb = Pyb[z], hollow = 0.045 * DM.Exp(-DM.Sq((z + 0.05) / 0.45)); // waist line pulled in between the wheels
                return new[] { new Cp(xo - 0.02, yb, z), new Cp(xo - hollow, DM.Lerp(yb, ys, 0.40), z), new Cp(xo - 0.004, ys, z, 1.5), new Cp(xo - 0.10, DM.Lerp(ys, yt, 0.90), z, 0.2), new Cp(DM.Lerp(xo, xi, 0.42), yt, z, 0.2), new Cp(DM.Lerp(xo, xi, 0.75), yt - 0.035, z), new Cp(xi, yt - 0.02, z) };
            }
            var st = Skin.Span(-2.10, 0.62, _st); foreach (double z in ArchStations(ZR, ArchR, _st < 0.08 ? 18 : 10)) { st.RemoveAll(q => Math.Abs(q - z) < 0.018 && q > -2.05); st.Add(z); } st.Sort();
            var k = Skin.Loft(st, S, _lv); k.Trim(z => Arch(z, ZR, ArchR, 0.10), 0, k.Cols / 2); foreach (var q in k.P) for (int i = 0; i < q.Length; i++) q[i].z += 0.42 * (q[i].y - 0.34) * DM.Smooth((q[i].z - 0.05) / 0.57); k.Normals(); Paint(k); Lip(k, 0, -1); Liner(ZR, ArchR, 0.45, 0.95);
            // intake: a lip, then a dark duct that narrows behind it
            var row = k.P[k.Rows - 1]; var duct = new Skin { P = new[] { row.Select(p => new V3(DM.Lerp(p.x, 0.70, 0.35), DM.Lerp(p.y, 0.36, 0.3), p.z - 0.35)).ToArray(), row.Select(p => new V3(DM.Lerp(p.x, 0.70, 0.10), DM.Lerp(p.y, 0.36, 0.10), p.z - 0.03)).ToArray(), row } }; duct.Normals(); Skinned(duct, Trim.Black, true, true); Cap(duct, 0, Trim.Mesh, false);
            As(Trim.Carbon, m => Both(s => { for (int i = 1; i <= 2; i++) { double y = 0.18 + i * 0.12, z = 0.55 + 0.42 * (y - 0.34); _m.Beam(m, new V3(s * 0.52, y, z), new V3(s * 0.905, y, z), V3.Up, 0.10, 0.012, Kit.W); } }));
        }

        /// <summary>Gives a trimmed edge thickness: a narrow painted return and a dark inside.</summary>
        void Lip(Skin k, int col, int dir)
        {
            var e = k.Column(col); var n = Enumerable.Range(0, k.Rows).Select(i => k.N[i][col]).ToArray(); var up = new V3[e.Length];
            for (int i = 0; i < e.Length; i++) { V3 t = (e[Math.Min(e.Length - 1, i + 1)] - e[Math.Max(0, i - 1)]); t = t.LengthSq > 1e-12 ? t.Normalized : V3.Forward; V3 o = V3.Cross(t, n[i]).Normalized; if (V3.Dot(o, V3.Up) < 0 && Math.Abs(o.y) > 0.3) o = -o; up[i] = o; }
            var a = new Skin { P = new[] { e, e.Select((p, i) => p - n[i] * 0.012 - up[i] * 0.004).ToArray(), e.Select((p, i) => p - n[i] * 0.05).ToArray() } }; var q = new Skin { P = Enumerable.Range(0, e.Length).Select(i => new[] { a.P[0][i], a.P[1][i], a.P[2][i] }).ToArray() }; q.Normals();
            Skinned(q, Trim.Carbon, false, true); Skinned(q, Trim.Carbon, true, true);
        }

        /// <summary>Dark inside of a wheel arch.</summary>
        void Liner(double zc, double r, double x0, double x1)
        {
            int n = 14; var rows = new List<V3[]>(); for (int i = 0; i <= n; i++) { double a = -0.35 + (Math.PI + 0.7) * i / n; double z = zc - Math.Cos(a) * (r + 0.004), y = 0.34 + Math.Sin(a) * (r + 0.004); rows.Add(new[] { new V3(x0, y, z), new V3(x1, y, z) }); } var k = new Skin { P = rows.ToArray() }; k.Normals(); Skinned(k, Trim.Black, false, true); Skinned(k, Trim.Black, true, true);
            // Inner wall, a ring that shows in the gap around the tyre. The wheel itself is closed.
            var (c, ax) = Of(Trim.Black); Both(s =>
            {
                var m = _m.Part(Mat.CarTrim); V3 nn = new V3(s, 0, 0); int f = m.Pos.Count; for (int i = 0; i <= n; i++) { double a = -0.35 + (Math.PI + 0.7) * i / n; for (int k2 = 0; k2 < 3; k2++) { double q = k2 == 0 ? 0.300 : k2 == 1 ? r - 0.014 : r + 0.01; MeshSet.V(m, new V3(s * x0, 0.34 + Math.Sin(a) * q, zc - Math.Cos(a) * q), nn, V3.Forward, 1, 0, 0, ax, c); } }
                Keep.Add((m, f, m.Pos.Count - f)); for (int i = 0; i < n; i++) for (int k2 = 0; k2 < 2; k2++) { int a = f + i * 3 + k2, b = a + 1, d = a + 3, e = a + 4; if (s < 0) { MeshSet.T(m, a, e, b); MeshSet.T(m, a, d, e); } else { MeshSet.T(m, a, b, e); MeshSet.T(m, a, e, d); } }
            });
        }

        /// <summary>Carbon panel that closes a front arch towards the nose, open below where the wishbones pass.</summary>
        void Screen(double zc, double r, double x)
        {
            const int N = 14; const double A0 = 0.06; var (c, ax) = Of(Trim.Carbon); Both(s =>
            {
                var m = _m.Part(Mat.CarTrim); V3 n = new V3(-s, 0, 0); V3 P(double a) => new V3(s * x, 0.34 + Math.Sin(a) * (r + 0.006), zc - Math.Cos(a) * (r + 0.006)); double low = 0.34 + Math.Sin(A0) * (r + 0.006);
                int f = MeshSet.V(m, new V3(s * x, low, zc), n, V3.Forward, 1, zc, low, ax, c); for (int i = 0; i <= N; i++) { V3 q = P(A0 + (Math.PI - 2 * A0) * i / N); MeshSet.V(m, q, n, V3.Forward, 1, q.z, q.y, ax, c); }
                for (int i = 0; i < N; i++) if (s > 0) MeshSet.T(m, f, f + 2 + i, f + 1 + i); else MeshSet.T(m, f, f + 1 + i, f + 2 + i);
            });
        }

        /// <summary>Closes the first or last row of a skin with a fan.</summary>
        void Cap(Skin k, int row, Trim t, bool back)
        {
            var (c, ax) = Of(t); var r = k.P[row]; V3 mid = V3.Zero; foreach (var p in r) mid += p; mid = mid / r.Length; Both(s =>
            {
                var m = _m.Part(Mat.CarTrim); V3 n = new V3(0, 0, back ? -1 : 1); V3 Q(V3 p) => new V3(p.x * s, p.y, p.z); int f = MeshSet.V(m, Q(mid), n, V3.Right, 1, mid.x, mid.y, ax, c); foreach (var p in r) MeshSet.V(m, Q(p), n, V3.Right, 1, p.x, p.y, ax, c); MeshSet.V(m, Q(r[0]), n, V3.Right, 1, r[0].x, r[0].y, ax, c);
                for (int i = 0; i < r.Length; i++) { V3 a = (V3)m.Pos[f + 1 + i] - (V3)m.Pos[f], b = (V3)m.Pos[f + 2 + i] - (V3)m.Pos[f]; V3 g = V3.Cross(a, b); if (g.LengthSq < 1e-14) continue; if (V3.Dot(g, n) > 0) MeshSet.T(m, f, f + 1 + i, f + 2 + i); else MeshSet.T(m, f, f + 2 + i, f + 1 + i); }
            });
        }

        /// <summary>Flat plate from an outline seen from above, listed clockwise, extruded downwards.</summary>
        void Plate(Mat m, List<V3> o, double thick, V3 up)
        {
            V3 c = V3.Zero; foreach (var p in o) c += p; c = c / o.Count; V3 d = up * -thick; int n = o.Count; for (int i = 0; i < n; i++) { V3 a = o[i], b = o[(i + 1) % n]; Face(m, c, a, b, up); Face(m, c + d, a + d, b + d, -up); V3 side = V3.Cross(b - a, up); if (V3.Dot(side, (a + b) * 0.5 - c) < 0) side = -side; V3 g = V3.Cross(b - a, a + d - a); if (V3.Dot(g, side) > 0) _m.Quad(m, a, b, b + d, a + d, Kit.W); else _m.Quad(m, b, a, a + d, b + d, Kit.W); }
        }
        void Face(Mat m, V3 a, V3 b, V3 c, V3 n) { if (V3.Dot(V3.Cross(b - a, c - a), n) > 0) _m.Tri(m, a, b, c, Kit.W); else _m.Tri(m, a, c, b, Kit.W); }

        void Floor()
        {
            As(Trim.Carbon, m =>
            {
                // tub floor and side skirts
                var o = new List<V3>(); void Add(double x, double z) => o.Add(new V3(x, 0.125, z)); Add(0.55, 0.98); Add(0.90, 0.92); Add(0.955, 0.80); Add(0.965, 0.2); Add(0.965, -0.70); Add(0.94, -0.84); Add(0.58, -0.88); Add(0.56, -1.70); for (int i = o.Count - 1; i >= 0; i--) o.Add(new V3(-o[i].x, o[i].y, o[i].z)); Plate(m, o, 0.03, V3.Up);
                Both(s => { _m.Beam(m, new V3(s * 0.955, 0.165, 0.72), new V3(s * 0.955, 0.165, -0.72), V3.Up, 0.016, 0.085, Kit.W, 0.004); _m.Beam(m, new V3(s * 0.90, 0.20, 0.97), new V3(s * 0.955, 0.165, 0.72), V3.Up, 0.016, 0.12, Kit.W, 0.004); });
                // splitter
                o = new List<V3>(); for (int i = -10; i <= 10; i++) { double x = i / 10.0; o.Add(new V3(x * 0.985, 0.098, 2.285 - 0.15 * Math.Pow(Math.Abs(x), 2.4))); } o.Add(new V3(0.985, 0.098, 1.83)); o.Add(new V3(0.55, 0.098, 1.78)); o.Add(new V3(0.50, 0.098, 0.95)); o.Add(new V3(-0.50, 0.098, 0.95)); o.Add(new V3(-0.55, 0.098, 1.78)); o.Add(new V3(-0.985, 0.098, 1.83)); Plate(m, o, 0.022, V3.Up);
            });
            As(Trim.Accent, m => { for (int i = -10; i < 10; i++) { double x = i / 10.0, y = (i + 1) / 10.0; V3 P(double q) => new V3(q * 0.987, 0.090, 2.288 - 0.15 * Math.Pow(Math.Abs(q), 2.4)); _m.Beam(m, P(x), P(y), V3.Up, 0.012, 0.012, Kit.W); } });
            As(Trim.Carbon, m =>
            {
                Both(s => { var o = new List<V3>(); foreach (var (z, y) in new[] { (2.12, 0.09), (2.05, 0.27), (1.92, 0.30), (1.78, 0.24), (1.76, 0.09) }) o.Add(new V3(s * 0.992, y, z)); Fin(m, o, 0.014); });
                // diffuser: ramp and fins
                V3 D(double x, double t) => new V3(x, DM.Lerp(0.115, 0.335, t * t * 0.6 + t * 0.4), DM.Lerp(-1.45, -2.19, t)); for (int i = 0; i < 8; i++) { double t0 = i / 8.0, t1 = (i + 1) / 8.0, w0 = DM.Lerp(0.56, 0.90, DM.Smooth(t0 * 3 - 1.1)), w1 = DM.Lerp(0.56, 0.90, DM.Smooth(t1 * 3 - 1.1)); _m.Quad(m, D(-w0, t0), D(w0, t0), D(w1, t1), D(-w1, t1), Kit.W); _m.Quad(m, D(w0, t0), D(-w0, t0), D(-w1, t1), D(w1, t1), Kit.W); }
                foreach (double x in new[] { -0.80, -0.50, -0.26, 0.26, 0.50, 0.80 }) { var o = new List<V3> { D(x, Math.Abs(x) > 0.6 ? 0.55 : 0.12), D(x, 0.5), D(x, 1), D(x, 1) + new V3(0, -0.17, 0.02), new V3(x, 0.135, -1.95), new V3(x, 0.085, -1.6 - (Math.Abs(x) > 0.6 ? 0.25 : 0)) }; Fin(m, o, 0.012); }
                _m.Beam(m, D(-0.91, 1), D(0.91, 1), V3.Up, 0.02, 0.03, Kit.W, 0.005);
            });
        }

        /// <summary>Thin plate standing in the plane x = const.</summary>
        void Fin(Mat m, List<V3> o, double thick)
        {
            V3 c = V3.Zero; foreach (var p in o) c += p; c = c / o.Count; V3 h = V3.Right * (thick * 0.5); int n = o.Count; for (int i = 0; i < n; i++) { V3 a = o[i], b = o[(i + 1) % n]; if ((a - b).LengthSq < 1e-9) continue; Face(m, c + h, a + h, b + h, V3.Right); Face(m, c - h, a - h, b - h, -V3.Right); V3 e = V3.Cross(b - a, V3.Right); if (V3.Dot(e, (a + b) * 0.5 - c) < 0) e = -e; V3 g = V3.Cross(b - a, V3.Right); if (V3.Dot(g, e) < 0) _m.Quad(m, a - h, b - h, b + h, a + h, Kit.W); else _m.Quad(m, a + h, b + h, b - h, a - h, Kit.W); }
        }

        static Cp[] Foil(double chord, double thick, double camber, double z0, double y0, double x, double pitch)
        {
            // closed section listed from the trailing edge over the top to the nose and back underneath
            (double t, double h)[] q = { (1, 0.0), (0.7, 0.55), (0.35, 0.95), (0.08, 0.62), (0, 0), (0.08, -0.45), (0.35, -0.55), (0.7, -0.25), (1, -0.02) }; DM.SinCos(pitch, out double s, out double c);
            return q.Select((p, i) => { double a = p.t * chord, b = p.h * thick - camber * 4 * p.t * (1 - p.t) * chord; return new Cp(x, y0 + b * c + a * s, z0 - a * c + b * s, i == 0 || i == 8 ? 2 : 0); }).ToArray();
        }

        void Nose()
        {
            // plane between nose and fenders
            var xs = Skin.Span(0.12, 0.70, 0.06); var k = Skin.Loft(xs, x => Foil(0.26, 0.022, 0.05, 2.13 - 0.10 * DM.Smooth((x - 0.2) / 0.5), 0.255 + 0.035 * DM.Smooth((x - 0.25) / 0.45), x, 0.16), 2); Skinned(k, Trim.Carbon, false, true);
            // suspension arms in the open channel
            As(Trim.Carbon, m => Both(s => { foreach (double dz in new[] { -0.16, 0.16 }) { _m.Beam(m, new V3(s * 0.28, 0.42, ZF + dz * 1.6), new V3(s * 0.68, 0.40, ZF + dz * 0.3), V3.Up, 0.045, 0.014, Kit.W, 0.004); _m.Beam(m, new V3(s * 0.27, 0.20, ZF + dz * 1.8), new V3(s * 0.68, 0.24, ZF + dz * 0.3), V3.Up, 0.045, 0.014, Kit.W, 0.004); } _m.Beam(m, new V3(s * 0.28, 0.33, ZF + 0.22), new V3(s * 0.68, 0.33, ZF + 0.12), V3.Up, 0.03, 0.018, Kit.W, 0.004); }));
            // light signature: a blade of light on each fender nose and a line across the nose plane
            As(Mat.CarLight, MeshSet.White, new F4(0, 0, 0, 0), m => Both(s =>
            {
                for (int r = 0; r < 3; r++) { V3 P(double t) => new V3(s * DM.Lerp(0.675, 0.915, t), 0.295 + r * 0.030 + 0.012 * t, 2.168 - r * 0.030 - 0.05 * t * t); for (int i = 0; i < 4; i++) _m.Beam(m, P(i / 4.0), P((i + 1) / 4.0), V3.Up, 0.02, 0.011, Kit.W); }
                _m.Beam(m, new V3(s * 0.17, 0.262, 2.135), new V3(s * 0.62, 0.292, 2.04), V3.Up, 0.008, 0.009, Kit.W);
            }));
        }

        void Tail()
        {
            // closing panel between the rear arches
            Cp[] S(double x) { double t = Math.Abs(x) / 0.92, y1 = 0.665 - 0.07 * t * t * t, y0 = 0.335; double z = -2.085 + 0.05 * t * t; return new[] { new Cp(x, y0, z + 0.02), new Cp(x, DM.Lerp(y0, y1, 0.35), z), new Cp(x, DM.Lerp(y0, y1, 0.75), z - 0.02), new Cp(x, y1, z + 0.015) }; }
            Skinned(Skin.Loft(Skin.Span(-0.915, 0.915, 0.08), S, 2), Trim.Mesh, true, false); Skinned(Skin.Loft(Skin.Span(-0.915, 0.915, 0.08), S, 2), Trim.Mesh, false, false);
            // light bar over the full width with hooked ends, brake blocks inside, rain light below
            V3 B(double t) => new V3(t * 0.905, 0.598 - 0.045 * Math.Pow(Math.Abs(t), 3), -2.125 + 0.055 * t * t);
            As(Trim.Black, m => { for (int i = -12; i < 12; i++) _m.Beam(m, B(i / 12.0) + V3.Forward * 0.012, B((i + 1) / 12.0) + V3.Forward * 0.012, V3.Up, 0.03, 0.062, Kit.W, 0.005); });
            As(Mat.CarLight, MeshSet.White, new F4(1, 0, 0, 0), m => { for (int i = -12; i < 12; i++) _m.Beam(m, B(i / 12.0), B((i + 1) / 12.0), V3.Up, 0.026, 0.016, Kit.W); Both(s => { V3 e = B(s); _m.Beam(m, e, e + new V3(-s * 0.02, -0.12, 0.01), V3.Forward, 0.016, 0.026, Kit.W); _m.Beam(m, e + new V3(-s * 0.02, -0.12, 0.01), e + new V3(-s * 0.16, -0.135, -0.01), V3.Up, 0.026, 0.016, Kit.W); }); });
            As(Mat.CarLight, MeshSet.White, new F4(2, 0, 0, 0), m => { Both(s => { for (int i = 0; i < 5; i++) { double t = 0.52 + i * 0.085; _m.Beam(m, B(s * t) + new V3(0, 0.027, 0), B(s * (t + 0.07)) + new V3(0, 0.027, 0), V3.Up, 0.026, 0.018, Kit.W); } }); for (int i = 0; i < 3; i++) _m.Beam(m, new V3(-0.045, 0.30 + i * 0.026, -2.175), new V3(0.045, 0.30 + i * 0.026, -2.175), V3.Up, 0.02, 0.014, Kit.W); });
            // twin exhaust
            var back = new Qd(0, 0, 0, 1); var pq = Qd.AxisAngle(V3.Right, -DM.HALF_PI); Both(s => { var o = new Pose(new V3(s * 0.115, 0.475, -2.02), pq); As(Trim.Metal, m => _m.Lathe(m, o, new double[] { 0.066, 0, 0.074, 0.06, 0.078, 0.145, 0.074, 0.155, 0.068, 0.15, 0.062, 0.05 }, 20, Kit.W)); As(Trim.Black, m => _m.Disc(m, new V3(s * 0.115, 0.475, -2.07), new V3(0, 0, -1), 0.066, 16, Kit.W)); As(Mat.CarLight, MeshSet.White, new F4(3, 0, 0, 0), m => _m.Disc(m, new V3(s * 0.115, 0.475, -2.085), new V3(0, 0, -1), 0.058, 16, Kit.W)); });
            As(Trim.Carbon, m => _m.Bevel(m, new Pose(new V3(0, 0.475, -2.09), Qd.Identity), new V3(0.235, 0.095, 0.03), 0.02, Kit.W));
        }

        void Wing()
        {
            const double W = 0.90; double Y(double x) => 1.055 - 0.05 * DM.Smooth((Math.Abs(x) - 0.45) / 0.45); double Z(double x) => -1.83 - 0.05 * DM.Sq(x / W);
            var xs = Skin.Span(-W, W, 0.10); var main = Skin.Loft(xs, x => Foil(0.27, 0.030, 0.085, Z(x), Y(x), x, 0.06), 2); Skinned(main, Mat.CarPaint, false, false, MeshSet.White, new F4(1, 0, 0, 0)); var flap = Skin.Loft(xs, x => Foil(0.135, 0.016, 0.07, Z(x) - 0.245, Y(x) + 0.045, x, 0.46), 2); Skinned(flap, Trim.Carbon, false, false);
            // end plates, dark with a bright leading edge
            var ep = new[] { (-1.79, 1.085), (-1.86, 1.125), (-2.24, 1.165), (-2.285, 1.13), (-2.25, 0.965), (-2.16, 0.86), (-2.06, 0.845), (-1.86, 0.945) };
            As(Mat.CarPaint, MeshSet.White, new F4(1, 0, 0, 0), m => Both(s => Fin(m, ep.Select(q => new V3(s * 0.905, q.Item2, q.Item1)).ToList(), 0.016)));
            As(Mat.CarPaint, MeshSet.White, new F4(2, 0, 0, 0), m => Both(s => { for (int i = 1; i < 3; i++) _m.Beam(m, new V3(s * 0.905, ep[i].Item2, ep[i].Item1), new V3(s * 0.905, ep[i + 1].Item2, ep[i + 1].Item1), V3.Up, 0.030, 0.012, Kit.W); for (int i = 4; i < 6; i++) _m.Beam(m, new V3(s * 0.905, ep[i].Item2, ep[i].Item1), new V3(s * 0.905, ep[i + 1].Item2, ep[i + 1].Item1), V3.Right, 0.012, 0.030, Kit.W); }));
            // swan necks
            As(Trim.Carbon, m => Both(s => { V3[] p = { new V3(s * 0.26, 0.76, -1.45), new V3(s * 0.27, 0.92, -1.56), new V3(s * 0.28, 1.06, -1.70), new V3(s * 0.28, 1.105, -1.84), new V3(s * 0.28, 1.07, -1.95) }; for (int i = 0; i < 4; i++) _m.Beam(m, p[i], p[i + 1] + (p[i + 1] - p[i]).Normalized * 0.01, V3.Right, 0.085 - i * 0.008, 0.016, Kit.W, 0.004); }));
            As(Mat.CarLight, MeshSet.White, new F4(1, 0, 0, 0), m => { for (int i = -8; i < 8; i++) { double a = i / 8.0 * 0.62, b = (i + 1) / 8.0 * 0.62; _m.Beam(m, new V3(a, Y(a) + 0.105, Z(a) - 0.372), new V3(b, Y(b) + 0.105, Z(b) - 0.372), V3.Up, 0.008, 0.009, Kit.W); } });
        }

        void Details()
        {
            // air box on the roof and the fin behind it
            Cp[] S(double z) { double t = DM.Smooth((0.02 - z) / 0.9), w = DM.Lerp(0.13, 0.05, t), y = CyT[z], h = DM.Lerp(0.115, 0.05, t); return new[] { new Cp(w * 1.15, y - 0.045, z), new Cp(w, y + h * 0.4, z), new Cp(w * 0.8, y + h * 0.95, z, 0.4), new Cp(0, y + h, z) }; }
            var k = Skin.Loft(Skin.Span(-1.25, -0.02, 0.09), S, 2); Paint(k); var row = k.P[k.Rows - 1]; var duct = new Skin { P = new[] { row.Select(p => new V3(p.x * 0.6, DM.Lerp(p.y, 1.10, 0.35), p.z - 0.2)).ToArray(), row } }; duct.Normals(); Skinned(duct, Trim.Black, true, true); Cap(duct, 0, Trim.Mesh, false);
            var top = new Key(-0.70, 1.02, -0.90, 1.065, -1.20, 1.075, -1.60, 1.045, -1.86, 1.0, -2.0, 0.90, -2.05, 0.76); const int F = 16; const double T = 0.009;
            As(Mat.CarPaint, MeshSet.White, new F4(3, 0, 0, 0), m => { V3 P(int i, double side, bool up) { double z = DM.Lerp(-0.70, -2.045, i / (double)F); double lo = CyT[z] - 0.03; return new V3(side * T * (up ? 0.6 : 1), up ? Math.Max(lo + 0.02, top[z]) : lo, z); } for (int i = 0; i < F; i++) { _m.Quad(m, P(i + 1, 1, false), P(i + 1, 1, true), P(i, 1, true), P(i, 1, false), Kit.W); _m.Quad(m, P(i, -1, false), P(i, -1, true), P(i + 1, -1, true), P(i + 1, -1, false), Kit.W); _m.Quad(m, P(i + 1, -1, true), P(i, -1, true), P(i, 1, true), P(i + 1, 1, true), Kit.W); } });
            // mirrors on stalks
            Both(s => { As(Trim.Carbon, m => _m.Beam(m, new V3(s * 0.44, 0.74, 0.60), new V3(s * 0.66, 0.875, 0.62), V3.Up, 0.05, 0.012, Kit.W, 0.004)); As(Mat.CarPaint, MeshSet.White, new F4(1, 0, 0, 0), m => _m.Bevel(m, new Pose(new V3(s * 0.70, 0.89, 0.625), Qd.AxisAngle(V3.Up, s * 0.12)), new V3(0.075, 0.038, 0.05), 0.022, Kit.W)); As(Trim.Black, m => _m.Bevel(m, new Pose(new V3(s * 0.703, 0.89, 0.578), Qd.AxisAngle(V3.Up, s * 0.12)), new V3(0.064, 0.028, 0.006), 0.003, Kit.W)); });
            // louvres over the front wheels, wiper, tow hooks, aerial
            As(Trim.Black, m => Both(s => { for (int i = 0; i < 5; i++) { double z = 1.30 - i * 0.062; _m.Beam(m, new V3(s * 0.70, Fyt[z] + 0.0035, z), new V3(s * 0.885, Fyt[z] - 0.004, z), V3.Up, 0.026, 0.006, Kit.W); } }));
            As(Trim.Accent, m => { _m.Beam(m, new V3(-0.33, 0.115, 2.10), new V3(-0.33, 0.115, 2.31), V3.Up, 0.022, 0.03, Kit.W, 0.008); _m.Beam(m, new V3(0.36, 0.35, -2.10), new V3(0.36, 0.35, -2.22), V3.Up, 0.022, 0.03, Kit.W, 0.008); });
            As(Trim.Black, m => _m.Tube(m, new V3(0.10, 1.05, -0.62), new V3(0.10, 1.24, -0.70), 0.006, 0.003, 6, Kit.W));
        }

        // ---------------------------------------------------------------- wheels: axle along x, outside towards +x

        void Wheel(double width, int detail)
        {
            double h = width * 0.5; int N = detail >= 2 ? 40 : 20; var o = new Pose(V3.Zero, Qd.AxisAngle(V3.Forward, -DM.HALF_PI));
            As(Trim.Rubber, m => { _m.Lathe(m, o, new double[] { 0.246, -h + 0.012, 0.272, -h, 0.305, -h + 0.002, 0.328, -h + 0.018 }, N, Kit.W); _m.Lathe(m, o, new double[] { 0.328, h - 0.018, 0.305, h - 0.002, 0.272, h, 0.246, h - 0.012 }, N, Kit.W); });
            As(Trim.Tread, m => _m.Lathe(m, o, new double[] { 0.328, -h + 0.018, 0.3365, -h + 0.045, 0.34, -h * 0.4, 0.34, h * 0.4, 0.3365, h - 0.045, 0.328, h - 0.018 }, N, Kit.W));
            As(Trim.Accent, m => { for (int k = 0; k < 4; k++) for (int i = 0; i < 5; i++) { double a = (k + i * 0.13) * DM.HALF_PI, b = a + 0.13 * DM.HALF_PI; V3 P(double r, double t) => new V3(h + 0.0012, r * Math.Cos(t), r * Math.Sin(t)); Face(m, P(0.284, a), P(0.297, a), P(0.297, b), V3.Right); Face(m, P(0.284, a), P(0.297, b), P(0.284, b), V3.Right); } });
            As(Trim.Rim, m =>
            {
                _m.Lathe(m, o, new double[] { 0.236, -h + 0.01, 0.228, -h * 0.5, 0.222, h * 0.35, 0.232, h - 0.018 }, N, Kit.W); _m.Lathe(m, o, new double[] { 0.232, h - 0.018, 0.222, h * 0.35, 0.228, -h * 0.5, 0.236, -h + 0.01 }, N, Kit.W); _m.Lathe(m, o, new double[] { 0.248, h - 0.013, 0.247, h - 0.004, 0.238, h - 0.004, 0.230, h - 0.02 }, N, Kit.W);
                int spokes = 10; for (int s = 0; s < spokes; s++) for (int side = 0; side < 1; side++)
                {
                    const int G = 5; V3[] A = new V3[G + 1], B = new V3[G + 1]; for (int i = 0; i <= G; i++) { double t = i / (double)G, r = DM.Lerp(0.045, 0.233, t), th = s * DM.TAU / spokes + 0.42 * t * t, w = DM.Lerp(0.20, 0.052, Math.Pow(t, 0.55)), x = DM.Lerp(h - 0.075, h - 0.020, t * t); A[i] = new V3(x + 0.004, r * Math.Cos(th - w * 0.5), r * Math.Sin(th - w * 0.5)); B[i] = new V3(x - 0.004, r * Math.Cos(th + w * 1.1), r * Math.Sin(th + w * 1.1)); }
                    V3 d = new V3(-0.035, 0, 0); for (int i = 0; i < G; i++) { Face(m, A[i], A[i + 1], B[i + 1], V3.Right); Face(m, A[i], B[i + 1], B[i], V3.Right); V3 sa = A[i] - B[i]; Face(m, A[i], A[i + 1], A[i + 1] + d, sa); Face(m, A[i], A[i + 1] + d, A[i] + d, sa); Face(m, B[i], B[i + 1], B[i + 1] + d, -sa); Face(m, B[i], B[i + 1] + d, B[i] + d, -sa); }
                }
                _m.Lathe(m, o, new double[] { 0.062, h - 0.10, 0.062, h - 0.072, 0.050, h - 0.062 }, 20, Kit.W);
            });
            As(Trim.Accent, m => _m.Lathe(m, o, new double[] { 0.040, h - 0.066, 0.036, h - 0.040, 0.028, h - 0.036, 0.0, h - 0.036 }, 6, Kit.W, true));
            As(Trim.Disc, m => _m.Lathe(m, o, new double[] { 0.085, -0.004, 0.190, -0.004, 0.190, 0.016, 0.085, 0.016 }, N, Kit.W, true)); As(Trim.Black, m => _m.Lathe(m, o, new double[] { 0.226, -h * 0.55, 0.0, -h * 0.5 }, N, Kit.W, true));
        }

        /// <summary>Caliper, does not turn with the wheel. Sits ahead of the rear axle and behind the front one.</summary>
        void Hub(double dir)
        {
            As(Trim.Accent, m => { for (int i = 0; i < 4; i++) { double a = -0.42 + i * 0.28, r = 0.158; _m.Bevel(m, new Pose(new V3(0.006, r * Math.Sin(a) + 0.01, -dir * r * Math.Cos(a)), Qd.AxisAngle(V3.Right, dir * a)), new V3(0.036, 0.026, 0.038), 0.008, Kit.W); } });
        }
    }
}
