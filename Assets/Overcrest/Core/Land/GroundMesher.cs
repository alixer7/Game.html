using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace Overcrest.Core
{
    /// <summary>Look of the open land at a place: material specific numbers and vertex colour.</summary>
    public delegate void LandLook(double x, double z, double y, in V3 normal, out F4 aux, out C32 colour);

    public sealed partial class Ground
    {
        /// <summary>Region of the map the mesh covers, in whole blocks.</summary>
        public double X0 { get; private set; }
        public double Z0 { get; private set; }
        public double X1 { get; private set; }
        public double Z1 { get; private set; }
        public bool Covers(double x, double z) { return x >= X0 && x <= X1 && z >= Z0 && z <= Z1; }

        /// <summary>Squares per side of a block (also the longest square), blocks per side of a chunk.</summary>
        private const int K = 8, C = 8;
        /// <summary>How far a triangle may stray from the true shape before its square is divided (m).</summary>
        private const double Tolerance = 0.014;

        /// <summary>Heights of one sheet at the corners of the finest squares, worked out when somebody asks.</summary>
        private sealed class Field
        {
            public Ground G; public Sheet S; public int I0, J0, NI, NJ; public float[] H;
            public double At(int i, int j)
            {
                int a = i - I0, b = j - J0; if (a < 0 || b < 0 || a >= NI || b >= NJ) return G.Height(S, G.X0 + i * G.Cell, G.Z0 + j * G.Cell);
                int q = b * NI + a; float h = H[q]; if (float.IsNaN(h)) H[q] = h = (float)G.Height(S, G.X0 + i * G.Cell, G.Z0 + j * G.Cell); return h;
            }
        }

        /// <summary>What a block has to be cut with: parts of sheets and paints that reach into it.</summary>
        private sealed class Cuts { public readonly List<KeyValuePair<Sheet, Area.Part>> Sheets = new List<KeyValuePair<Sheet, Area.Part>>(); public readonly List<KeyValuePair<Paint, Area.Part>> Paints = new List<KeyValuePair<Paint, Area.Part>>(); public readonly List<KeyValuePair<Pond, Area.Part>> Ponds = new List<KeyValuePair<Pond, Area.Part>>(); public bool Any; }

        private Field[] _fields; private byte[] _size; private Cuts[] _cuts; private int _bx, _bz, _nx, _nz; private Dictionary<Paint, int> _paintNo;

        private bool[] _kept;
        /// <summary>Whether the mesh has ground at a place (in whole blocks).</summary>
        public bool Meshed(double x, double z) { if (_kept == null) return Covers(x, z); double b = Cell * K; int i = (int)Math.Floor((x - X0) / b), j = (int)Math.Floor((z - Z0) / b); return i >= 0 && j >= 0 && i < _bx && j < _bz && _kept[j * _bx + i]; }
        /// <summary>
        /// Set where another height field goes on beyond the last blocks: length of its squares, in squares of this mesh. Along the seam the
        /// ground then keeps to the straight edges of that field.
        /// </summary>
        public int Seam;
        /// <summary>Level of the sea; ground below it cannot be driven on. NaN: none.</summary>
        public double Sea = double.NaN;
        /// <summary>Up to this height above the sea the open land is beach: loose sand.</summary>
        public double Beach;

        /// <summary>There is no land at all, only what is built, standing in open water.</summary>
        public bool Afloat;
        /// <summary>Outline of everything that is built on this ground, grown by so many metres.</summary>
        internal void Extent(double grow, ref double x0, ref double z0, ref double x1, ref double z1)
        {
            for (int k = 1; k < Sheets.Count; k++) { Box(Sheets[k].Area, grow, out double a, out double b, out double c, out double d); if (a > c) continue; x0 = Math.Min(x0, a); z0 = Math.Min(z0, b); x1 = Math.Max(x1, c); z1 = Math.Max(z1, d); }
        }

        private double NodeX(int i) { return X0 + i * Cell; }
        private double NodeZ(int j) { return Z0 + j * Cell; }

        /// <summary>
        /// Builds the ground between two corners of the map. keep says where land is needed at all; look dresses the open land.
        /// </summary>
        public void Mesh(MeshSet set, CollisionMesh.Builder col, double x0, double z0, double x1, double z1, Func<double, double, bool> keep, LandLook look)
        {
            double block = Cell * K, chunk = block * C; X0 = Math.Floor(x0 / chunk) * chunk; Z0 = Math.Floor(z0 / chunk) * chunk; int cx = (int)Math.Ceiling((x1 - X0) / chunk), cz = (int)Math.Ceiling((z1 - Z0) / chunk); X1 = X0 + cx * chunk; Z1 = Z0 + cz * chunk;
            _bx = cx * C; _bz = cz * C; _nx = _bx * K; _nz = _bz * K; _size = new byte[_nx * _nz]; _cuts = new Cuts[_bx * _bz]; _fields = new Field[Sheets.Count]; _paintNo = new Dictionary<Paint, int>(); for (int i = 0; i < Paints.Count; i++) _paintNo[Paints[i]] = i + 1;
            for (int k = 0; k < Sheets.Count; k++)
            {
                var f = new Field { G = this, S = Sheets[k], NI = _nx + 1, NJ = _nz + 1 };
                if (k > 0) { Box(Sheets[k].Area, Cell * 3, out double a, out double b, out double c, out double d); f.I0 = Math.Max(0, (int)Math.Floor((a - X0) / Cell)); f.J0 = Math.Max(0, (int)Math.Floor((b - Z0) / Cell)); f.NI = Math.Max(1, Math.Min(_nx + 1, (int)Math.Ceiling((c - X0) / Cell)) - f.I0 + 1); f.NJ = Math.Max(1, Math.Min(_nz + 1, (int)Math.Ceiling((d - Z0) / Cell)) - f.J0 + 1); }
                f.H = new float[f.NI * f.NJ]; for (int i = 0; i < f.H.Length; i++) f.H[i] = float.NaN; _fields[k] = f;
            }
            Rows.Run(_bz, j => { for (int i = 0; i < _bx; i++) Divide(i, j, keep); });
            _kept = new bool[_bx * _bz]; for (int j = 0; j < _bz; j++) for (int i = 0; i < _bx; i++) _kept[j * _bx + i] = _size[j * K * _nx + i * K] > 0; if (Seam > 0) Join();
            Balance();
            var chunks = new Builder[cx * cz]; var desks = new ConcurrentBag<Desk>();
            Rows.Run(cx * cz, q => { if (!desks.TryTake(out var desk)) desk = new Desk(); var b = new Builder(this, look, q % cx, q / cx, desk); b.Run(); chunks[q] = b; desk.Clear(); desks.Add(desk); });
            for (int q = 0; q < chunks.Length; q++) { set.Take(chunks[q].Set); col.Take(chunks[q].Col); chunks[q] = null; }
            _fields = null; _size = null; _cuts = null;
        }

        /// <summary>Puts the points along the rim of the mesh on the straight edges of the field that goes on there.</summary>
        private void Join()
        {
            var f = _fields[0]; bool Kept(int i, int j) => i >= 0 && j >= 0 && i < _bx && j < _bz && _kept[j * _bx + i];
            void Line(int i, int j, int di, int dj) { for (int a = 0; a < K; a += Seam) { double h0 = f.At(i + di * a, j + dj * a), h1 = f.At(i + di * (a + Seam), j + dj * (a + Seam)); for (int q = 1; q < Seam; q++) { int x = i + di * (a + q) - f.I0, z = j + dj * (a + q) - f.J0; if (x >= 0 && z >= 0 && x < f.NI && z < f.NJ) f.H[z * f.NI + x] = (float)DM.Lerp(h0, h1, q / (double)Seam); } } }
            for (int j = 0; j <= _bz; j++) for (int i = 0; i <= _bx; i++) { if (i < _bx && Kept(i, j) != Kept(i, j - 1)) Line(i * K, j * K, 1, 0); if (j < _bz && Kept(i, j) != Kept(i - 1, j)) Line(i * K, j * K, 0, 1); }
        }

        /// <summary>Lists what cuts through a block and divides it into squares: small ones along borders and where the land bends.</summary>
        private void Divide(int bi, int bj, Func<double, double, bool> keep)
        {
            double b = Cell * K, x = X0 + (bi + 0.5) * b, z = Z0 + (bj + 0.5) * b, r = b * 0.7072; var c = new Cuts(); _cuts[bj * _bx + bi] = c;
            if (keep != null && !keep(x, z) && !keep(x - b / 2, z - b / 2) && !keep(x + b / 2, z - b / 2) && !keep(x - b / 2, z + b / 2) && !keep(x + b / 2, z + b / 2)) return;
            bool Near(Area.Part p) => p.X1 >= x - b / 2 && p.X0 <= x + b / 2 && p.Z1 >= z - b / 2 && p.Z0 <= z + b / 2 && p.At(x, z) <= r * 1.25;
            for (int k = Sheets.Count - 1; k > 0; k--) foreach (var p in Sheets[k].Area.Parts) if (Near(p)) c.Sheets.Add(new KeyValuePair<Sheet, Area.Part>(Sheets[k], p));
            for (int k = Paints.Count - 1; k >= 0; k--) foreach (var p in Paints[k].Area.Parts) if (Near(p)) c.Paints.Add(new KeyValuePair<Paint, Area.Part>(Paints[k], p));
            foreach (var w in Ponds) foreach (var p in w.Area.Parts) if (Near(p)) c.Ponds.Add(new KeyValuePair<Pond, Area.Part>(w, p));
            c.Any = c.Sheets.Count + c.Paints.Count + c.Ponds.Count > 0; if (Afloat && c.Sheets.Count == 0) return; Split(c, bi * K, bj * K, K);
        }

        private void Split(Cuts c, int i, int j, int k)
        {
            if (k > 1 && Fine(c, i, j, k)) { int h = k / 2; Split(c, i, j, h); Split(c, i + h, j, h); Split(c, i, j + h, h); Split(c, i + h, j + h, h); return; }
            for (int b = j; b < j + k; b++) for (int a = i; a < i + k; a++) _size[b * _nx + a] = (byte)k;
        }

        private bool Fine(Cuts c, int i, int j, int k)
        {
            double x = X0 + (i + k * 0.5) * Cell, z = Z0 + (j + k * 0.5) * Cell, r = Cell * k * 0.7072; Sheet top = Land;
            foreach (var p in c.Sheets) { double d = p.Value.At(x, z); if (Math.Abs(d) <= r * 1.15) return true; if (d < 0 && top == Land && p.Key.Thick <= 0) { top = p.Key; } }
            foreach (var p in c.Paints)
            {
                double d = p.Value.At(x, z); if (Math.Abs(d) <= r * 1.15) return true;
                if (d < 0 && p.Key.Road != null) { if (k > 4) return true; if (k > 1) foreach (var q in p.Key.Road.Reliefs) if (q.S1 > p.Key.S0 && q.S0 < p.Key.S1 && p.Key.Road.Plan.Nearest(x, z, p.Key.S0, p.Key.S1, 60, out var at) && at.S > q.S0 - r && at.S < q.S1 + r) return true; }
            }
            foreach (var p in c.Ponds) if (Math.Abs(p.Value.At(x, z)) <= r * 1.15) return true;
            var f = _fields[top.Index]; int h = k / 2; double a00 = f.At(i, j), a10 = f.At(i + k, j), a01 = f.At(i, j + k), a11 = f.At(i + k, j + k);
            double e = Math.Abs(f.At(i + h, j) - (a00 + a10) * 0.5); e = Math.Max(e, Math.Abs(f.At(i + h, j + k) - (a01 + a11) * 0.5)); e = Math.Max(e, Math.Abs(f.At(i, j + h) - (a00 + a01) * 0.5)); e = Math.Max(e, Math.Abs(f.At(i + k, j + h) - (a10 + a11) * 0.5));
            double m = f.At(i + h, j + h); e = Math.Max(e, Math.Min(Math.Abs(m - (a00 + a11) * 0.5), Math.Abs(m - (a10 + a01) * 0.5))); return e > Tolerance * (k > 2 ? 1 : 1.6);
        }

        /// <summary>Neighbouring squares may differ by one step only, so that every edge can be closed with a single point in its middle.</summary>
        private void Balance()
        {
            for (bool again = true; again;)
            {
                again = false;
                for (int k = K; k > 2; k /= 2) for (int j = 0; j < _nz; j += k) for (int i = 0; i < _nx; i += k)
                {
                    if (_size[j * _nx + i] != k) continue; bool split = false;
                    for (int q = 0; q < k && !split; q++) split = Small(i - 1, j + q, k) || Small(i + k, j + q, k) || Small(i + q, j - 1, k) || Small(i + q, j + k, k);
                    if (!split) continue; for (int b = j; b < j + k; b++) for (int a = i; a < i + k; a++) _size[b * _nx + a] = (byte)(k / 2); again = true;
                }
            }
        }
        private bool Small(int i, int j, int k) { if (i < 0 || j < 0 || i >= _nx || j >= _nz) return false; int s = _size[j * _nx + i]; return s > 0 && s * 2 < k; }

        // ---------------------------------------------------------------- triangles

        private struct Node { public double H, GX, GZ; }

        /// <summary>A convex piece of a triangle. Corners are weights of the triangle's own corners; bits tell which borders they lie on.</summary>
        private sealed class Shape
        {
            /// <summary>A road that runs along the border of a painted strip leaves pieces with a corner for each of its own short parts.</summary>
            public const int Most = 72;
            public double[] X = new double[Most], Z = new double[Most], U = new double[Most], V = new double[Most], W = new double[Most]; public int[] Bits = new int[Most]; public int N;
            public void Add(double x, double z, double u, double v, double w, int bits) { X[N] = x; Z[N] = z; U[N] = u; V[N] = v; W[N] = w; Bits[N++] = bits; }
            public void Copy(Shape o, int i) { Add(o.X[i], o.Z[i], o.U[i], o.V[i], o.W[i], o.Bits[i]); }
        }

        /// <summary>What a thread needs while it builds a chunk; the next chunk takes it over.</summary>
        private sealed class Desk
        {
            public readonly Dictionary<long, int> Index = new Dictionary<long, int>(); public readonly Dictionary<long, Node> Nodes = new Dictionary<long, Node>();
            public readonly Stack<Shape> Pool = new Stack<Shape>(); public readonly Stack<List<Shape>> Lists = new Stack<List<Shape>>();
            public void Clear() { Index.Clear(); Nodes.Clear(); }
        }

        /// <summary>Mesh and collision of one chunk. Chunks do not share anything, so they can be built side by side.</summary>
        private sealed class Builder
        {
            public readonly MeshSet Set = new MeshSet(); public readonly CollisionMesh.Builder Col = new CollisionMesh.Builder();
            private readonly Ground _g; private readonly LandLook _look; private readonly int _ci, _cj;
            private readonly Dictionary<long, int> _index; private readonly Dictionary<long, Node> _nodes; private readonly Stack<Shape> _pool; private readonly Stack<List<Shape>> _lists; private readonly double[] _f = new double[Shape.Most];
            private readonly int[] _ti = new int[3], _tj = new int[3]; private readonly double[] _tx = new double[3], _tz = new double[3]; private readonly double[] _side = new double[8];

            public Builder(Ground g, LandLook look, int ci, int cj, Desk desk) { _g = g; _look = look; _ci = ci; _cj = cj; _index = desk.Index; _nodes = desk.Nodes; _pool = desk.Pool; _lists = desk.Lists; }

            private List<Shape> Fresh() { var l = _lists.Count > 0 ? _lists.Pop() : new List<Shape>(); l.Clear(); return l; }
            private List<Shape> Next(List<Shape> old, List<Shape> next) { _lists.Push(old); return next; }

            private Shape New() { var s = _pool.Count > 0 ? _pool.Pop() : new Shape(); s.N = 0; return s; }

            public void Run()
            {
                double chunk = _g.Cell * K * Ground.C; Set.At(new V3(_g.X0 + (_ci + 0.5) * chunk, 0, _g.Z0 + (_cj + 0.5) * chunk)); Col.Soft = true; int n = K * Ground.C;
                for (int j = _cj * n; j < (_cj + 1) * n; j++) for (int i = _ci * n; i < (_ci + 1) * n; i++)
                {
                    int k = _g._size[j * _g._nx + i]; if (k == 0 || i % k != 0 || j % k != 0) continue; var c = _g._cuts[j / K * _g._bx + i / K]; int h = k / 2;
                    bool w = Half(i - 1, j, k), n1 = Half(i, j + k, k), e = Half(i + k, j, k), s = Half(i, j - 1, k);
                    if (!(w || n1 || e || s))
                    {
                        // cut along the flatter diagonal
                        var f = _g._fields[0]; double a = f.At(i, j), b = f.At(i, j + k), d = f.At(i + k, j + k), q = f.At(i + k, j); if (Math.Abs(a - d) <= Math.Abs(b - q)) { Tri(c, i, j, i, j + k, i + k, j + k); Tri(c, i, j, i + k, j + k, i + k, j); } else { Tri(c, i, j, i, j + k, i + k, j); Tri(c, i, j + k, i + k, j + k, i + k, j); }
                        continue;
                    }
                    int x = i + h, y = j + h; Fan(c, x, y, i, j, i, j + k, w, i, y); Fan(c, x, y, i, j + k, i + k, j + k, n1, x, j + k); Fan(c, x, y, i + k, j + k, i + k, j, e, i + k, y); Fan(c, x, y, i + k, j, i, j, s, x, j);
                }
            }

            private bool Half(int i, int j, int k) { if (i < 0 || j < 0 || i >= _g._nx || j >= _g._nz) return false; int s = _g._size[j * _g._nx + i]; return s > 0 && s < k; }
            private void Fan(Cuts c, int x, int y, int i0, int j0, int i1, int j1, bool half, int im, int jm) { if (half) { Tri(c, x, y, i0, j0, im, jm); Tri(c, x, y, im, jm, i1, j1); } else Tri(c, x, y, i0, j0, i1, j1); }

            private Node At(Sheet s, int i, int j)
            {
                long key = ((long)s.Index << 48) | ((long)i << 24) | (long)j; if (_nodes.TryGetValue(key, out Node n)) return n;
                var f = _g._fields[s.Index]; double e = 0.5 / _g.Cell; n = new Node { H = f.At(i, j), GX = (f.At(i + 1, j) - f.At(i - 1, j)) * e, GZ = (f.At(i, j + 1) - f.At(i, j - 1)) * e }; _nodes[key] = n; return n;
            }

            private void Tri(Cuts c, int i0, int j0, int i1, int j1, int i2, int j2)
            {
                _ti[0] = i0; _tj[0] = j0; _ti[1] = i1; _tj[1] = j1; _ti[2] = i2; _tj[2] = j2; for (int k = 0; k < 3; k++) { _tx[k] = _g.NodeX(_ti[k]); _tz[k] = _g.NodeZ(_tj[k]); }
                var whole = New(); whole.Add(_tx[0], _tz[0], 1, 0, 0, 0); whole.Add(_tx[1], _tz[1], 0, 1, 0, 0); whole.Add(_tx[2], _tz[2], 0, 0, 1, 0);
                if (!c.Any) { Emit(_g.Land, null, null, whole); _pool.Push(whole); return; }
                foreach (var p in c.Ponds) { var q = Cut(whole, p.Value, null); if (q != null) { Water(p.Key, q); _pool.Push(q); } }
                foreach (var p in c.Sheets) if (p.Key.Thick > 0) { var q = Cut(whole, p.Value, null); if (q != null) { Lanes(c, p.Key, p.Value, q); Under(p.Key, p.Value, q); _pool.Push(q); } }
                var rest = Fresh(); rest.Add(whole);
                foreach (var p in c.Sheets)
                {
                    if (p.Key.Thick > 0) continue; var next = Fresh();
                    foreach (var r in rest) { var q = Cut(r, p.Value, next); if (q != null) { Walls(p.Key, p.Value, q); Lanes(c, p.Key, p.Value, q); _pool.Push(q); } _pool.Push(r); }
                    rest = Next(rest, next); if (rest.Count == 0) break;
                }
                foreach (var r in rest) { if (!_g.Afloat) Lanes(c, _g.Land, null, r); _pool.Push(r); } _lists.Push(rest);
            }

            /// <summary>The part of a piece inside an area; what is left goes to the list. Null when nothing is inside. The piece itself is not changed.</summary>
            private Shape Cut(Shape s, Area.Part part, List<Shape> outside)
            {
                const double Eps = 1e-6; var cur = New(); for (int i = 0; i < s.N; i++) { cur.Copy(s, i); cur.Bits[i] = 0; }
                for (int e = 0; e < part.Edges.Length; e++)
                {
                    int n = cur.N; double lo = 1e18, hi = -1e18; for (int i = 0; i < n; i++) { double d = part.Edges[e].At(cur.X[i], cur.Z[i]); if (Math.Abs(d) < Eps) { d = 0; cur.Bits[i] |= 1 << e; } _f[i] = d; if (d < lo) lo = d; if (d > hi) hi = d; }
                    if (hi <= 0) continue; if (lo >= 0) { if (outside != null) outside.Add(cur); else _pool.Push(cur); return null; }
                    var a = New(); var b = New();
                    for (int i = 0; i < n; i++)
                    {
                        int j = i + 1 == n ? 0 : i + 1; double f = _f[i], g = _f[j]; if (f <= 0) a.Copy(cur, i); if (f >= 0) b.Copy(cur, i); if (!(f < 0 && g > 0 || f > 0 && g < 0)) continue;
                        // Both neighbours of an edge have to find the very same point, so it is always worked out from the same end.
                        bool swap = cur.X[i] > cur.X[j] || cur.X[i] == cur.X[j] && cur.Z[i] > cur.Z[j]; int p = swap ? j : i, q = swap ? i : j; double t = _f[p] / (_f[p] - _f[q]); double x = Snap(cur.X[p] + (cur.X[q] - cur.X[p]) * t), z = Snap(cur.Z[p] + (cur.Z[q] - cur.Z[p]) * t);
                        double u = cur.U[p] + (cur.U[q] - cur.U[p]) * t, v = cur.V[p] + (cur.V[q] - cur.V[p]) * t, w = cur.W[p] + (cur.W[q] - cur.W[p]) * t; int bits = cur.Bits[p] & cur.Bits[q] | 1 << e; a.Add(x, z, u, v, w, bits); b.Add(x, z, u, v, w, bits);
                    }
                    _pool.Push(cur); if (outside != null && b.N > 2) outside.Add(b); else _pool.Push(b); cur = a; if (cur.N < 3) { _pool.Push(cur); return null; }
                }
                return cur;
            }
            private static double Snap(double v) { return Math.Round(v * 2048) / 2048; }

            /// <summary>Divides a piece of a sheet among the surfaces that lie on it.</summary>
            private void Lanes(Cuts c, Sheet sheet, Area.Part area, Shape s)
            {
                List<Shape> rest = null; var host = sheet.Host ?? sheet;
                foreach (var p in c.Paints)
                {
                    if (p.Key.On == null ? sheet.Thick > 0 : p.Key.On != host) continue; if (rest == null) { rest = Fresh(); rest.Add(s); } var next = Fresh();
                    foreach (var r in rest) { var q = Cut(r, p.Value, next); if (q != null) { if (!p.Key.Void) Emit(sheet, p.Key, p.Value, q); _pool.Push(q); } if (r != s) _pool.Push(r); }
                    rest = Next(rest, next); if (rest.Count == 0) { _lists.Push(rest); return; }
                }
                if (rest == null) { Emit(sheet, null, area, s); return; } foreach (var r in rest) { Emit(sheet, null, area, r); if (r != s) _pool.Push(r); } _lists.Push(rest);
            }

            private double Lift(Sheet s, Shape p, int i, out V3 n)
            {
                Node a = At(s, _ti[0], _tj[0]), b = At(s, _ti[1], _tj[1]), c = At(s, _ti[2], _tj[2]); double u = p.U[i], v = p.V[i], w = p.W[i], x = p.X[i], z = p.Z[i];
                // Half way between the flat triangle and the slopes at its corners: exact for everything that is evenly curved.
                double flat = a.H * u + b.H * v + c.H * w, bent = u * (a.H + a.GX * (x - _tx[0]) + a.GZ * (z - _tz[0])) + v * (b.H + b.GX * (x - _tx[1]) + b.GZ * (z - _tz[1])) + w * (c.H + c.GX * (x - _tx[2]) + c.GZ * (z - _tz[2]));
                n = new V3(-(a.GX * u + b.GX * v + c.GX * w), 1, -(a.GZ * u + b.GZ * v + c.GZ * w)).Normalized; return Math.Round((flat + bent) * 0.5 * 2048) / 2048;
            }

            private readonly V3[] _p = new V3[Shape.Most], _n = new V3[Shape.Most]; private readonly int[] _v = new int[Shape.Most];

            private void Emit(Sheet sheet, Paint paint, Area.Part area, Shape s)
            {
                if (s.N < 3) return; if (paint != null && !double.IsNaN(paint.Level)) { double low = 1e9; for (int i = 0; i < s.N; i++) low = Math.Min(low, Lift(sheet, s, i, out _)); if (low > paint.Level + Core.Paint.Wet) { paint = null; area = null; } }
                Surf surf = paint != null ? paint.Surface : sheet.Surface; bool tiles = paint != null ? paint.Tiles : sheet.Tiles; bool land = paint == null && (sheet.Host ?? sheet) == _g.Land; Mat mat = tiles ? Mat.Plate : land && _g.LandMat != Mat.Count ? _g.LandMat : RoadMesher.SurfaceMat(surf); bool wild = false;
                if (land && !tiles && _g.Wild != null) { double wx = 0, wz = 0; for (int i = 0; i < s.N; i++) { wx += s.X[i]; wz += s.Z[i]; } wild = _g.Wild(wx / s.N, wz / s.N) > 0; if (wild) mat = Mat.Terrain; }
                if (surf == Surf.Water || surf == Surf.Deep) mat = _g.PondMat; var m = Set.Part(mat);
                int e0 = -1, e1 = -1; double cx = 0, cz = 0; for (int i = 0; i < s.N; i++) { cx += s.X[i]; cz += s.Z[i]; } cx /= s.N; cz /= s.N;
                if (!land && (paint == null || paint.Road == null))
                {
                    // the two nearest edges of the area, for lines along them
                    var part = paint != null ? area : area; double d0 = 1e18, d1 = 1e18; for (int e = 0; part != null && e < part.Edges.Length; e++) { if (part.Edges[e].Inner) continue; double d = -part.Edges[e].At(cx, cz); if (d < d0) { d1 = d0; e1 = e0; d0 = d; e0 = e; } else if (d < d1) { d1 = d; e1 = e; } }
                }
                long tag = ((long)sheet.Index << 57) | ((long)(wild ? 511 : paint == null ? 0 : _g._paintNo[paint]) << 48) | ((long)(e0 + 1 & 7) << 45) | ((long)(e1 + 1 & 7) << 42);
                for (int i = 0; i < s.N; i++)
                {
                    double x = s.X[i], z = s.Z[i]; double y = Lift(sheet, s, i, out V3 n); _p[i] = new V3(x, y, z); _n[i] = n; long key = tag | ((long)Math.Round((x - _g.X0 - _ci * 80) * 2048) + 1024 & 0x1fffff) << 21 | ((long)Math.Round((z - _g.Z0 - _cj * 80) * 2048) + 1024 & 0x1fffff);
                    if (_index.TryGetValue(key, out int at)) { _v[i] = at; continue; } double u, v; F4 aux; C32 col = MeshSet.White; V3 t;
                    if (paint != null && paint.Road != null)
                    {
                        paint.Road.Plan.Nearest(x, z, paint.S0, paint.S1, 90, out var q); double w = q.WL + q.WR, xl = -q.WL + w * paint.From, xr = -q.WL + w * paint.To; var r = paint.Road.Sample(q.S); u = q.Lat / Math.Max(0.05, q.Flat); v = q.S; t = r.R;
                        double line = DM.Clamp(r.Kh * 95, -0.62, 0.62) * w * 0.5, wear = DM.Exp(-DM.Sq((q.Lat - line) / 2.6)); aux = new F4((float)(q.Lat - xl), (float)(xr - q.Lat), (float)(xr - xl), (float)wear); col = RoadMesher.Contour(paint.Road, r, u);
                    }
                    else
                    {
                        DM.SinCos((paint != null ? paint.Yaw : sheet.Yaw) * DM.DEG, out double sn, out double cs); u = x * cs - z * sn; v = x * sn + z * cs; t = new V3(cs, 0, -sn);
                        if (land && _look != null) { u = x; v = z; t = V3.Right; _look(x, z, y, n, out aux, out col); }
                        else if (wild) { u = x; v = z; t = V3.Right; aux = new F4(60, 0, 0, 0); col = new C32((byte)(DM.Clamp01(0.25 + y / 90) * 255), 0, 0, (byte)(255 * (1 - DM.Clamp01(_g.Wild(x, z))))); }
                        else { double d0 = e0 < 0 ? 50 : -area.Edges[e0].At(x, z), d1 = e1 < 0 ? d0 : -area.Edges[e1].At(x, z); aux = new F4((float)Math.Max(0, d0), (float)Math.Max(0, d1), 1000, 0); }
                    }
                    t = V3.Reject(t, n).Normalized; _v[i] = _index[key] = MeshSet.V(m, _p[i], n, t, -1f, u, v, aux, col);
                }
                if (land && !double.IsNaN(_g.Sea)) { double low = 1e9; for (int i = 0; i < s.N; i++) low = Math.Min(low, _p[i].y); if (low < _g.Sea - 0.5) surf = Surf.Deep; else if (low < _g.Sea - 0.06) surf = Surf.Water; else if (low < _g.Sea + _g.Beach) surf = Surf.Sand; }
                for (int i = 1; i + 1 < s.N; i++) { if (_v[0] == _v[i] || _v[i] == _v[i + 1] || _v[0] == _v[i + 1]) continue; MeshSet.T(m, _v[0], _v[i], _v[i + 1]); Col.Tri(_p[0], _p[i], _p[i + 1], _n[0], _n[i], _n[i + 1], surf); }
            }

            /// <summary>Upright faces along the borders of a terrace, up or down to the ground next to it.</summary>
            private void Walls(Sheet sheet, Area.Part part, Shape s)
            {
                double cx = 0, cz = 0; for (int i = 0; i < s.N; i++) { cx += s.X[i]; cz += s.Z[i]; } cx /= s.N; cz /= s.N;
                for (int i = 0; i < s.N; i++)
                {
                    int j = i + 1 == s.N ? 0 : i + 1; int bits = s.Bits[i] & s.Bits[j]; if (bits == 0) continue; int e = 0; while ((bits >> e & 1) == 0) e++; if (part.Edges[e].Inner) continue;
                    double dx = s.X[j] - s.X[i], dz = s.Z[j] - s.Z[i], l = Math.Sqrt(dx * dx + dz * dz); if (l < 0.002) continue; double ox = dz / l, oz = -dx / l; double mx = (s.X[i] + s.X[j]) * 0.5, mz = (s.Z[i] + s.Z[j]) * 0.5; if ((mx - cx) * ox + (mz - cz) * oz < 0) { ox = -ox; oz = -oz; }
                    if (sheet.Area.Parts.Count > 1 && sheet.Area.Has(mx + ox * 0.03, mz + oz * 0.03)) continue; // two parts of one terrace meet here
                    var other = _g.Land; for (int k = sheet.Index - 1; k > 0; k--) { var q = _g.Sheets[k]; if (q.Thick <= 0 && q.Area.Has(mx + ox * 0.03, mz + oz * 0.03)) { other = q; break; } }
                    double a1 = Lift(sheet, s, i, out _), b1 = Lift(sheet, s, j, out _), a0 = Lift(other, s, i, out _), b0 = Lift(other, s, j, out _); if (Math.Max(Math.Abs(a1 - a0), Math.Abs(b1 - b0)) < 0.012) continue;
                    bool up = a1 + b1 >= a0 + b0; V3 at = up ? new V3(s.X[i], a1, s.Z[i]) : new V3(s.X[i], a0, s.Z[i]), bt = up ? new V3(s.X[j], b1, s.Z[j]) : new V3(s.X[j], b0, s.Z[j]), al = new V3(s.X[i], Math.Min(a0, a1) - (up ? 0.25 : 0.05), s.Z[i]), bl = new V3(s.X[j], Math.Min(b0, b1) - (up ? 0.25 : 0.05), s.Z[j]), face = new V3(ox, 0, oz) * (up ? 1 : -1);
                    Face(sheet, at, bt, bl, al, face, true, part.Edges[e]);
                }
            }

            /// <summary>A strip of wall with its two upper and two lower corners.</summary>
            private void Face(Sheet sheet, V3 at, V3 bt, V3 bl, V3 al, V3 face, bool trim, Border line)
            {
                if (V3.Dot(V3.Cross(at - al, bt - al), face) < 0) { V3 t = at; at = bt; bt = t; t = al; al = bl; bl = t; } V3 along = (bl - al); along = new V3(along.x, 0, along.z).Normalized; const double Band = 0.42;
                // the pattern runs along the outline in the direction in which the strip is written
                double u = line.Along(al.x, al.z, out double round), w = line.Along(bl.x, bl.z, out _), l = Math.Sqrt(DM.Sq(bl.x - al.x) + DM.Sq(bl.z - al.z)); if (double.IsNaN(u) || double.IsNaN(w)) { u = V3.Dot(al, along); w = u + l; }
                else { if (round > 0) w += Math.Round((u - w) / round) * round; if (w < u) { u = -u; w = -w; } }
                if (sheet.Trim && trim && Math.Max(at.y - al.y, bt.y - bl.y) > 1.0)
                {
                    V3 am = at - V3.Up * Math.Min(Band, at.y - al.y), bm = bt - V3.Up * Math.Min(Band, bt.y - bl.y); Set.Quad(Mat.PanelAccent, am, at, bt, bm, MeshSet.White, u, am.y); Set.Strip(sheet.Wall, al, am, bm, bl, MeshSet.White, u, w);
                }
                else Set.Strip(sheet.Wall, al, at, bt, bl, MeshSet.White, u, w);
                Col.Soft = false; Col.Quad(al, at, bt, bl, Surf.Wall); Col.Soft = true;
            }

            /// <summary>Underside and rim of a deck.</summary>
            private void Under(Sheet sheet, Area.Part part, Shape s)
            {
                var m = Set.Part(Mat.PanelDark); int first = m.Pos.Count; var no = new F4(0, 0, 0, 0);
                for (int i = 0; i < s.N; i++) { double y = Lift(sheet, s, i, out V3 n) - sheet.Thick; _p[i] = new V3(s.X[i], y, s.Z[i]); MeshSet.V(m, _p[i], -n, V3.Right, 1f, s.X[i], s.Z[i], no, MeshSet.White); }
                Col.Soft = false; for (int i = 1; i + 1 < s.N; i++) { MeshSet.T(m, first, first + i + 1, first + i); Col.Tri(_p[0], _p[i + 1], _p[i], Surf.Wall); } Col.Soft = true;
                double cx = 0, cz = 0; for (int i = 0; i < s.N; i++) { cx += s.X[i]; cz += s.Z[i]; } cx /= s.N; cz /= s.N;
                for (int i = 0; i < s.N; i++)
                {
                    int j = i + 1 == s.N ? 0 : i + 1; int bits = s.Bits[i] & s.Bits[j]; if (bits == 0) continue; int e = 0; while ((bits >> e & 1) == 0) e++; if (part.Edges[e].Inner) continue;
                    double dx = s.X[j] - s.X[i], dz = s.Z[j] - s.Z[i], l = Math.Sqrt(dx * dx + dz * dz); if (l < 0.002) continue; double ox = dz / l, oz = -dx / l; if (((s.X[i] + s.X[j]) * 0.5 - cx) * ox + ((s.Z[i] + s.Z[j]) * 0.5 - cz) * oz < 0) { ox = -ox; oz = -oz; }
                    V3 at = _p[i] + V3.Up * sheet.Thick, bt = _p[j] + V3.Up * sheet.Thick; Face(sheet, at, bt, _p[j], _p[i], new V3(ox, 0, oz), false, part.Edges[e]);
                }
            }

            private void Water(Pond pond, Shape s)
            {
                var m = Set.Part(Mat.Pool); int first = m.Pos.Count; for (int i = 0; i < s.N; i++) { double d = Math.Max(0, pond.Level - Lift(pond.On ?? _g.Land, s, i, out _)); MeshSet.V(m, new V3(s.X[i], pond.Level, s.Z[i]), V3.Up, V3.Right, -1f, s.X[i], s.Z[i], new F4((float)Math.Min(14, d * 22), 0, 0, 0), MeshSet.White); }
                for (int i = 1; i + 1 < s.N; i++) MeshSet.T(m, first, first + i, first + i + 1);
            }
        }

        /// <summary>Material of the open land; Mat.Count = that of its surface.</summary>
        public Mat LandMat = Mat.Count;
        /// <summary>How wild the open land is at a place: 0 = mown lawn, 1 = a mountainside on which rock and snow show. null = lawn everywhere.</summary>
        public Func<double, double, double> Wild;
        /// <summary>Material of the floor of ponds.</summary>
        public Mat PondMat = Mat.Sand;
    }
}
