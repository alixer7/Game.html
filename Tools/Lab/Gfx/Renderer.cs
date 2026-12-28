using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Overcrest.Core;
using static Overcrest.Lab.Gl;

namespace Overcrest.Lab
{
    public sealed unsafe class GpuMesh : IDisposable
    {
        public readonly Dictionary<string, (int buf, int size, int type, byte norm)> Streams = new Dictionary<string, (int, int, int, byte)>();
        public int Index, Count; public V3 Min, Max; public readonly Dictionary<int, int> Vaos = new Dictionary<int, int>();

        static int Buf<T>(int target, T[] d) where T : unmanaged { glGenBuffers(1, out int b); glBindBuffer(target, b); fixed (T* p = d) glBufferData(target, (IntPtr)(d.Length * sizeof(T)), p, STATIC); return b; }
        public void Stream<T>(string n, T[] d, int size, int type = FLOAT, bool norm = false) where T : unmanaged { if (Streams.TryGetValue(n, out var o)) { int b = o.buf; glDeleteBuffers(1, ref b); } Streams[n] = (Buf(ARRAY_BUFFER, d), size, type, (byte)(norm ? 1 : 0)); }
        public void Indices(int[] d) { glBindVertexArray(0); Index = Buf(ELEMENT_BUFFER, d); Count = d.Length; }

        public static GpuMesh From(MeshPart p)
        {
            var g = new GpuMesh { Min = p.Min.ToV3(), Max = p.Max.ToV3() };
            g.Stream("positionOS", p.Pos.ToArray(), 3); g.Stream("normalOS", p.Nrm.ToArray(), 3); g.Stream("tangentOS", p.Tan.ToArray(), 4); g.Stream("uv", p.Uv.ToArray(), 2); g.Stream("aux", p.Aux.ToArray(), 4);
            g.Stream("color", p.Col.ToArray(), 4, UBYTE, true); if (p.Light != null) g.Stream("light", p.Light, 4, UBYTE, true);
            g.Indices(p.Idx.ToArray()); return g;
        }

        /// <summary>The compact vertex format of the game: one interleaved buffer.</summary>
        public static GpuMesh From(PackedMesh p)
        {
            var g = new GpuMesh { Min = p.Min.ToV3(), Max = p.Max.ToV3(), Stride = PackedVertex.Size }; int b = Buf(ARRAY_BUFFER, p.Vertices); void A(string n, int size, int type, bool norm, int at) { g.Streams[n] = (b, size, type, (byte)(norm ? 1 : 0)); g.Offsets[n] = at; }
            A("positionOS", 3, FLOAT, false, 0); A("normalOS", 4, 0x1402, true, 12); A("tangentOS", 4, 0x1400, true, 20); A("color", 4, UBYTE, true, 24); A("uv", 2, FLOAT, false, 28); A("aux", 4, HALF, false, 36); A("light", 4, UBYTE, true, 44); g.Indices(p.Indices.Select(i => (int)i).ToArray()); return g;
        }
        /// <summary>Reads the raw buffers of an engine mesh by its own description of them.</summary>
        public static GpuMesh From(UnityEngine.Mesh m)
        {
            var g = new GpuMesh { Stride = m.Stride }; int b = Buf(ARRAY_BUFFER, m.Vertices), at = 0; bool fx = m.Layout.Length == 3;
            foreach (var a in m.Layout)
            {
                int size = UnityEngine.Mesh.SizeOf(a.format), type; bool norm = false;
                switch (a.format) { case UnityEngine.Rendering.VertexAttributeFormat.Float32: type = FLOAT; break; case UnityEngine.Rendering.VertexAttributeFormat.Float16: type = HALF; break; case UnityEngine.Rendering.VertexAttributeFormat.SNorm16: type = 0x1402; norm = true; break; case UnityEngine.Rendering.VertexAttributeFormat.SNorm8: type = 0x1400; norm = true; break; case UnityEngine.Rendering.VertexAttributeFormat.UNorm8: type = UBYTE; norm = true; break; default: throw new NotSupportedException(a.format.ToString()); }
                string n; switch (a.attribute) { case UnityEngine.Rendering.VertexAttribute.Position: n = "positionOS"; break; case UnityEngine.Rendering.VertexAttribute.Normal: n = "normalOS"; break; case UnityEngine.Rendering.VertexAttribute.Tangent: n = "tangentOS"; break; case UnityEngine.Rendering.VertexAttribute.Color: n = "color"; break; case UnityEngine.Rendering.VertexAttribute.TexCoord0: n = "uv"; break; case UnityEngine.Rendering.VertexAttribute.TexCoord1: n = fx ? "tint" : "aux"; break; default: n = "light"; break; }
                g.Streams[n] = (b, a.dimension, type, (byte)(norm ? 1 : 0)); g.Offsets[n] = at; at += size * a.dimension;
            }
            var ix = new int[m.SubMesh.indexCount]; for (int i = 0; i < ix.Length; i++) ix[i] = m.IndexFormat == UnityEngine.Rendering.IndexFormat.UInt16 ? BitConverter.ToUInt16(m.Indices, (i + m.SubMesh.indexStart) * 2) : BitConverter.ToInt32(m.Indices, (i + m.SubMesh.indexStart) * 4); g.Indices(ix); return g;
        }
        public int Stride; public readonly Dictionary<string, int> Offsets = new Dictionary<string, int>();

        public void Bind(Prog p)
        {
            if (!Vaos.TryGetValue(p.Id, out int vao))
            {
                glGenVertexArrays(1, out vao); glBindVertexArray(vao); Vaos[p.Id] = vao;
                foreach (var a in p.Attr) if (Streams.TryGetValue(a.Key, out var s)) { glBindBuffer(ARRAY_BUFFER, s.buf); glEnableVertexAttribArray(a.Value); glVertexAttribPointer(a.Value, s.size, s.type, s.norm, Stride, (IntPtr)(Offsets.TryGetValue(a.Key, out int at) ? at : 0)); }
                glBindBuffer(ELEMENT_BUFFER, Index);
            }
            glBindVertexArray(vao);
            foreach (var a in p.Attr) if (!Streams.ContainsKey(a.Key)) { if (a.Key == "color" || a.Key == "light") glVertexAttrib4f(a.Value, 1, 1, 1, 1); else glVertexAttrib4f(a.Value, 0, 0, 0, 0); }
        }
        public void Dispose()
        {
            foreach (int buf in Streams.Values.Select(s => s.buf).Distinct()) { int b = buf; glDeleteBuffers(1, ref b); } int i = Index; glDeleteBuffers(1, ref i);
            foreach (var v in Vaos.Values) { int a = v; glDeleteVertexArrays(1, ref a); }
        }
    }

    public sealed class Draw
    {
        public GpuMesh Mesh; public MaterialDef Mat; public Pose Pose = Pose.Identity; public double Scale = 1; public Dictionary<string, F4> Over; public bool World = true; public float Range = 1e9f; public Shade Shade;
    }

    public sealed class Cam { public Pose Pose; public double Fov = 62; public double Near = 0.25, Far = 6000; }

    /// <summary>Draws the game's materials off screen: cascaded sun shadows, HDR, 4x MSAA, bloom, tone mapping and grading.</summary>
    public sealed unsafe class Rend
    {
        public readonly ShaderBank Bank; public readonly string Res; public readonly Dictionary<string, float[]> Glob = new Dictionary<string, float[]>();
        readonly Dictionary<string, (int id, bool cube)> _tex = new Dictionary<string, (int, bool)>();
        public EnvDef Env; /// <summary>False when the list of objects already contains a sky.</summary>
        public bool OwnSky = true; public int Triangles, Calls; public bool Shadows = true; public double Time = 3;
        int _shadowTex, _shadowFb; const int SM = 2048; int _white, _bump, _black;
        public static readonly double[] CascadeRadius = { 16, 48, 140 };
        GpuMesh _dome;

        public Rend(string root)
        {
            Init(); Res = Path.Combine(root, "Assets/Overcrest/Resources"); Bank = new ShaderBank(Path.Combine(Res, "Shaders"), Path.Combine(root, "Tools/Lab/Shim"));
            glGenTextures(1, out _shadowTex); glBindTexture(TEX2D, _shadowTex); glTexImage2D(TEX2D, 0, 0x81A6, SM * 2, SM * 2, 0, 0x1902, UINT, null);
            glTexParameteri(TEX2D, 0x2801, 0x2601); glTexParameteri(TEX2D, 0x2800, 0x2601); glTexParameteri(TEX2D, 0x2802, 0x812F); glTexParameteri(TEX2D, 0x2803, 0x812F); glTexParameteri(TEX2D, 0x884C, 0x884E); glTexParameteri(TEX2D, 0x884D, 0x203);
            glGenFramebuffers(1, out _shadowFb); glBindFramebuffer(FB, _shadowFb); glFramebufferTexture2D(FB, DEPTH_ATT, TEX2D, _shadowTex, 0); glDrawBuffers(1, new[] { 0 });
            _white = Solid(255, 255, 255); _bump = Solid(128, 128, 255); _black = Solid(0, 0, 0);
            _dome = Dome(); Check("setup");
        }

        static int Solid(byte r, byte g, byte b) { glGenTextures(1, out int t); glBindTexture(TEX2D, t); var px = new byte[] { r, g, b, 255 }; fixed (byte* p = px) glTexImage2D(TEX2D, 0, 0x8058, 1, 1, 0, 0x1908, UBYTE, p); glTexParameteri(TEX2D, 0x2801, 0x2600); return t; }

        static GpuMesh Dome()
        {
            const int A = 48, B = 24; var p = new List<F3>(); var ix = new List<int>();
            for (int j = 0; j <= B; j++) for (int i = 0; i <= A; i++) { double e = (j / (double)B - 0.5) * Math.PI, a = i * Math.PI * 2 / A; p.Add(new F3((float)(Math.Sin(a) * Math.Cos(e)), (float)Math.Sin(e), (float)(Math.Cos(a) * Math.Cos(e)))); }
            for (int j = 0; j < B; j++) for (int i = 0; i < A; i++) { int q = j * (A + 1) + i; ix.AddRange(new[] { q, q + 1, q + A + 2, q, q + A + 2, q + A + 1 }); }
            var g = new GpuMesh { Min = new V3(-1e9, -1e9, -1e9), Max = new V3(1e9, 1e9, 1e9) }; g.Stream("positionOS", p.ToArray(), 3); g.Indices(ix.ToArray()); return g;
        }

        static readonly HashSet<string> LinearNames = new HashSet<string> { "Noise", "Font" };
        public (int id, bool cube) Texture(string name)
        {
            if (_tex.TryGetValue(name, out var t)) return t;
            if (name.StartsWith("Cube:"))
            {
                var b = File.ReadAllBytes(Path.Combine(Res, "Sky", name.Substring(5) + ".bytes")); int n = BitConverter.ToInt32(b, 4), m = BitConverter.ToInt32(b, 8), o = 12;
                glGenTextures(1, out int id); glBindTexture(CUBE, id);
                fixed (byte* p = b) for (int k = 0; k < m; k++) for (int f = 0; f < 6; f++) { int s = n >> k; glTexImage2D(CUBE_PX + f, k, 0x881A, s, s, 0, 0x1908, HALF, p + o); o += s * s * 8; }
                glTexParameteri(CUBE, 0x813D, m - 1); glTexParameteri(CUBE, 0x2801, 0x2703); glTexParameteri(CUBE, 0x2800, 0x2601); Check("cube"); return _tex[name] = (id, true);
            }
            string path = null; foreach (var d in new[] { "Textures", "Sky", "UI", "Models" }) foreach (var e in new[] { ".jpg", ".png" }) { var q = Path.Combine(Res, d, name + e); if (File.Exists(q)) path = q; }
            if (path == null) { Console.WriteLine("missing texture " + name); return _tex[name] = (_white, false); }
            bool sky = path.Contains("/Sky/"), linear = name.EndsWith("_n") || LinearNames.Contains(name) || sky;
            var im = Images.Load(path); var flip = new byte[im.Rgba.Length]; int st = im.W * 4; for (int y = 0; y < im.H; y++) Buffer.BlockCopy(im.Rgba, y * st, flip, (im.H - 1 - y) * st, st);
            glGenTextures(1, out int tid); glBindTexture(TEX2D, tid);
            fixed (byte* p = flip) glTexImage2D(TEX2D, 0, linear ? 0x8058 : 0x8C43, im.W, im.H, 0, 0x1908, UBYTE, p);
            if (!sky) glGenerateMipmap(TEX2D); glTexParameteri(TEX2D, 0x2801, sky ? 0x2601 : 0x2703); glTexParameteri(TEX2D, 0x2800, 0x2601); glTexParameterf(TEX2D, 0x84FE, 4); if (sky) glTexParameteri(TEX2D, 0x2803, 0x812F);
            Check("texture " + name); return _tex[name] = (tid, false);
        }
        public void SetTexture(string name, int w, int h, byte[] rgba, bool srgb) { if (_tex.TryGetValue(name, out var o) && o.id != _white) { int d = o.id; glDeleteTextures(1, ref d); } glGenTextures(1, out int t); glBindTexture(TEX2D, t); fixed (byte* p = rgba) glTexImage2D(TEX2D, 0, srgb ? 0x8C43 : 0x8058, w, h, 0, 0x1908, UBYTE, p); glGenerateMipmap(TEX2D); glTexParameteri(TEX2D, 0x2801, 0x2703); _tex[name] = (t, false); }

        void G(string n, params double[] v) => Glob[n] = v.Select(x => (float)x).ToArray();
        public void G(string n, F4 v) => Glob[n] = new[] { v.x, v.y, v.z, v.w };

        public void Environment(Theme t, bool baked)
        {
            Environment(t.Env, baked); G("_OcAccent", MaterialDef.Colour(t.Accent)); G("_OcAccent2", MaterialDef.Colour(t.Accent2));
        }

        public void Environment(EnvDef e, bool baked)
        {
            Env = e;
            G("_MainLightPosition", e.SunDir.x, e.SunDir.y, e.SunDir.z, 0); G("_MainLightColor", e.Sun); G("_OcSkyParams", 6, e.Reflection, 1, baked ? 1 : 0); G("_OcFog", e.Fog); G("_OcFogTint", e.FogTint); G("_OcFogSun", e.FogSun); G("_OcAmbSky", e.AmbSky); G("_OcAmbGround", e.AmbGround);
            G("_OcWorld", Time, e.Night, e.Wet, e.Snow);
            Texture("Cube:" + e.Sky);
        }

        int _glow;
        /// <summary>The light of the lanterns, null = none.</summary>
        public void Glow(GlowMap g) { G("_OcGlowRect", g != null ? g.Rect : new F4()); G("_OcGlowSpan", g != null ? g.Span : new F4()); GlowPixels(g?.Pixels); }
        public void GlowPixels(byte[] pixels)
        {
            if (_glow != 0) { int d = _glow; glDeleteTextures(1, ref d); _glow = 0; } if (pixels == null) return;
            glGenTextures(1, out _glow); glBindTexture(TEX2D, _glow); fixed (byte* p = pixels) glTexImage2D(TEX2D, 0, 0x8058, GlowMap.N, GlowMap.N, 0, 0x1908, UBYTE, p); glTexParameteri(TEX2D, 0x2801, 0x2601); glTexParameteri(TEX2D, 0x2800, 0x2601); glTexParameteri(TEX2D, 0x2802, 0x812F); glTexParameteri(TEX2D, 0x2803, 0x812F);
        }

        static bool Visible(M4 vp, in V3 mn, in V3 mx)
        {
            // clip space test of the box against each plane
            for (int pl = 0; pl < 5; pl++)
            {
                bool any = false;
                for (int i = 0; i < 8 && !any; i++)
                {
                    double x = (i & 1) != 0 ? mx.x : mn.x, y = (i & 2) != 0 ? mx.y : mn.y, z = (i & 4) != 0 ? mx.z : mn.z;
                    double cx = vp[0, 0] * x + vp[0, 1] * y + vp[0, 2] * z + vp[0, 3], cy = vp[1, 0] * x + vp[1, 1] * y + vp[1, 2] * z + vp[1, 3], cz = vp[2, 0] * x + vp[2, 1] * y + vp[2, 2] * z + vp[2, 3], cw = vp[3, 0] * x + vp[3, 1] * y + vp[3, 2] * z + vp[3, 3];
                    any = pl == 0 ? cx >= -cw : pl == 1 ? cx <= cw : pl == 2 ? cy >= -cw : pl == 3 ? cy <= cw : cz >= -cw;
                }
                if (!any) return false;
            }
            return true;
        }

        void Box(Draw d, out V3 mn, out V3 mx)
        {
            if (d.World) { mn = d.Mesh.Min; mx = d.Mesh.Max; return; }
            double r = Math.Max(d.Mesh.Min.Length, d.Mesh.Max.Length) * d.Scale; mn = d.Pose.p - new V3(r, r, r); mx = d.Pose.p + new V3(r, r, r);
        }

        void DrawOne(Prog p, Draw d)
        {
            glUseProgram(p.Id);
            if (p.Cull == 0) glDisable(CULL_FACE); else { glEnable(CULL_FACE); glCullFace(p.Cull == 1 ? 0x405 : 0x404); }
            glDepthMask((byte)(p.ZWrite ? 1 : 0)); glDepthFunc(p.ZFunc);
            if (p.Blend) { glEnable(BLEND); glBlendFuncSeparate(p.Src, p.Dst, p.SrcA, p.DstA); } else glDisable(BLEND);
            if (p.A2C) glEnable(0x809E); else glDisable(0x809E);
            if (p.OffsetF != 0 || p.OffsetU != 0) { glEnable(POLYGON_OFFSET_FILL); glPolygonOffset(p.OffsetF, p.OffsetU); } else glDisable(POLYGON_OFFSET_FILL);
            float[] world = null, inv = null; var pose = d.World ? Pose.Identity : d.Pose;
            foreach (var m in p.Members)
            {
                float[] v = null; string n = m.Name;
                if (n == "unity_ObjectToWorld") v = world ??= M4.From(pose, d.World ? 1 : d.Scale).Columns();
                else if (n == "unity_WorldToObject") { if (inv == null) { var im = M4.InverseRigid(pose); if (!d.World && d.Scale != 1) for (int r = 0; r < 3; r++) for (int c = 0; c < 4; c++) im[r, c] /= d.Scale; inv = im.Columns(); } v = inv; }
                else if (d.Over != null && d.Over.TryGetValue(n, out var o)) v = new[] { o.x, o.y, o.z, o.w };
                else if (d.Mat.Vectors.TryGetValue(n, out var f)) v = new[] { f.x, f.y, f.z, f.w };
                else if (d.Mat.Floats.TryGetValue(n, out var fl)) v = new[] { fl };
                else Glob.TryGetValue(n, out v);
                if (v == null) continue;
                fixed (byte* b = p.BlockData[m.Block])
                {
                    if (m.Type == 0x8B5C) { for (int c = 0; c < 4; c++) for (int r = 0; r < 4; r++) *(float*)(b + m.Offset + (m.RowMajor != 0 ? c * m.MatStride + r * 4 : r * m.MatStride + c * 4)) = v[c * 4 + r]; continue; }
                    int comps = m.Type == FLOAT ? 1 : m.Type == 0x8B50 ? 2 : m.Type == 0x8B51 ? 3 : 4;
                    if (m.Size > 1) { for (int e = 0; e < m.Size && e * 4 + comps <= v.Length + 0; e++) for (int c = 0; c < comps; c++) *(float*)(b + m.Offset + e * m.ArrayStride + c * 4) = v[e * 4 + c]; continue; }
                    for (int c = 0; c < comps && c < v.Length; c++) *(float*)(b + m.Offset + c * 4) = v[c];
                }
            }
            for (int i = 0; i < p.Blocks; i++) { glBindBuffer(UNIFORM_BUFFER, p.BlockBuf[i]); fixed (byte* b = p.BlockData[i]) glBufferData(UNIFORM_BUFFER, (IntPtr)p.BlockSize[i], b, DYNAMIC); glBindBufferBase(UNIFORM_BUFFER, i, p.BlockBuf[i]); }
            foreach (var s in p.Samplers)
            {
                glActiveTexture(TEX0 + s.unit); int id;
                if (s.name == "_OcSky") id = Texture("Cube:" + Env.Sky).id; else if (s.name == "_OcNoise") id = Texture("Noise").id; else if (s.name == "_MainLightShadowmapTexture") id = _shadowTex; else if (s.name == "_OcGlowMap") id = _glow != 0 ? _glow : _white;
                else id = d.Mat.Textures.TryGetValue(s.name, out var tn) ? Texture(tn).id : _white;
                glBindTexture(s.cube ? CUBE : TEX2D, id);
            }
            d.Mesh.Bind(p); glDrawElements(TRIANGLES, d.Mesh.Count, UINT, IntPtr.Zero); Triangles += d.Mesh.Count / 3; Calls++;
        }

        void ShadowPass(Cam cam, List<Draw> draws)
        {
            glBindFramebuffer(FB, _shadowFb); glViewport(0, 0, SM * 2, SM * 2); glDepthMask(1); glClear(DEPTH_BIT); glEnable(DEPTH_TEST); glFrontFace(0x900);
            V3 l = Env.SunDir; var lq = Qd.Look(-l, Math.Abs(l.y) > 0.98 ? V3.Forward : V3.Up);
            for (int c = 0; c < 3; c++)
            {
                double r = CascadeRadius[c]; V3 ctr = cam.Pose.p + cam.Pose.q.Forward * (r * 0.85);
                // snap to texels so the edges do not crawl
                double texel = 2 * r / SM; double x = V3.Dot(ctr, lq.Right), y = V3.Dot(ctr, lq.Up), z = V3.Dot(ctr, lq.Forward); x = Math.Floor(x / texel) * texel; y = Math.Floor(y / texel) * texel; ctr = lq.Right * x + lq.Up * y + lq.Forward * z;
                var eye = new Pose(ctr + l * 600, lq); var vp = M4.Ortho(r, r, 1, 1200) * M4.View(eye);
                Glob["unity_MatrixVP"] = vp.Columns(); G("_LightDirection", l.x, l.y, l.z); G("_ShadowBias", -texel, -0.7 * texel, 0, 0); G("_ShimSphere" + c, ctr.x, ctr.y, ctr.z, r * r * 0.94);
                int ox = c & 1, oy = c >> 1; glViewport(ox * SM, oy * SM, SM, SM);
                foreach (var d in draws)
                {
                    if (!d.Mat.CastShadows || d.Mat.Transparent || d.Shade == Shade.None) continue; Box(d, out V3 mn, out V3 mx); if (!Visible(vp, mn, mx)) continue;
                    var p = Bank.Get(d.Mat.Shader, "ShadowCaster", d.Mat.Keywords); if (p != null) { p.OffsetF = 2.5f; p.OffsetU = 1; DrawOne(p, d); }
                }
                var bias = new M4 { E = new double[] { 0.25, 0, 0, 0.25 + ox * 0.5, 0, 0.25, 0, 0.25 + oy * 0.5, 0, 0, 0.5, 0.5, 0, 0, 0, 1 } }; Glob["_ShimShadow" + c] = (bias * vp).Columns();
            }
            double far = CascadeRadius[2] * 1.75, b0 = 0.8 * far; G("_MainLightShadowParams", 1, 1 / (far * far - b0 * b0), -b0 * b0 / (far * far - b0 * b0), 0) ; Glob["_MainLightShadowParams"] = new[] { 1f, 0f, (float)(1 / (far * far - b0 * b0)), (float)(-b0 * b0 / (far * far - b0 * b0)) }; G("_ShimShadowSize", 1.0 / (SM * 2), 1.0 / (SM * 2), 0, 0);
        }

        // ---------------------------------------------------------------- frame

        int _w, _h, _msFb, _msCol, _msDep, _fb, _col; readonly List<(int fb, int tex, int w, int h)> _bloom = new List<(int, int, int, int)>(); int _outFb, _outTex; int _pBright, _pDownH, _pDownV, _pUp, _pFinal, _quadVao;

        static int Target(int w, int h, int ifmt, int fmt, int type, out int tex)
        {
            glGenTextures(1, out tex); glBindTexture(TEX2D, tex); glTexImage2D(TEX2D, 0, ifmt, w, h, 0, fmt, type, null); glTexParameteri(TEX2D, 0x2801, 0x2601); glTexParameteri(TEX2D, 0x2800, 0x2601); glTexParameteri(TEX2D, 0x2802, 0x812F); glTexParameteri(TEX2D, 0x2803, 0x812F);
            glGenFramebuffers(1, out int f); glBindFramebuffer(FB, f); glFramebufferTexture2D(FB, COLOR0, TEX2D, tex, 0); return f;
        }

        void Size(int w, int h)
        {
            if (_w == w && _h == h) return; _w = w; _h = h;
            glGenRenderbuffers(1, out _msCol); glBindRenderbuffer(RB, _msCol); glRenderbufferStorageMultisample(RB, 4, 0x881A, w, h);
            glGenRenderbuffers(1, out _msDep); glBindRenderbuffer(RB, _msDep); glRenderbufferStorageMultisample(RB, 4, 0x8CAC, w, h);
            glGenFramebuffers(1, out _msFb); glBindFramebuffer(FB, _msFb); glFramebufferRenderbuffer(FB, COLOR0, RB, _msCol); glFramebufferRenderbuffer(FB, DEPTH_ATT, RB, _msDep);
            int st = glCheckFramebufferStatus(FB); if (st != 0x8CD5) throw new Exception("fb " + st.ToString("x"));
            _fb = Target(w, h, 0x881A, 0x1908, HALF, out _col); _outFb = Target(w, h, 0x8C43, 0x1908, UBYTE, out _outTex); _bloom.Clear();
            int bw = w / 2, bh = h / 2; for (int i = 0; i < 6 && bh > 8; i++) { int f = Target(bw, bh, 0x881A, 0x1908, HALF, out int t); _bloom.Add((f, t, bw, bh)); bw /= 2; bh /= 2; }
            if (_pFinal == 0)
            {
                const string V = "#version 300 es\nout vec2 uv; void main(){ vec2 p = vec2((gl_VertexID<<1)&2, gl_VertexID&2); uv = p; gl_Position = vec4(p*2.0-1.0, 0, 1); }";
                int v = Compile(0x8B31, V, "quad"); const string H = "#version 300 es\nprecision highp float; in vec2 uv; out vec4 o; uniform sampler2D a; uniform sampler2D b; uniform vec4 k; uniform vec4 g; uniform vec4 f;\n";
                _pBright = Link(v, Compile(0x8B30, H + "void main(){ vec3 c = min(texture(a, uv).rgb, vec3(60.0)); float br = max(c.r, max(c.g, c.b)); float s = clamp(br - k.x + k.y, 0.0, 2.0*k.y); s = s*s/(4.0*k.y+1e-4); c *= max(br - k.x, s)/max(br, 1e-4); o = vec4(c,1); }", "bright"), "bright");
                // the same filters as URP: nine taps across while halving, five bilinear taps down
                _pDownH = Link(v, Compile(0x8B30, H + "void main(){ float t = k.x*2.0; vec3 c = texture(a, uv).rgb*0.22702703; c += (texture(a, uv+vec2(t,0)).rgb+texture(a, uv-vec2(t,0)).rgb)*0.19459459; c += (texture(a, uv+vec2(t*2.0,0)).rgb+texture(a, uv-vec2(t*2.0,0)).rgb)*0.12162162; c += (texture(a, uv+vec2(t*3.0,0)).rgb+texture(a, uv-vec2(t*3.0,0)).rgb)*0.05405405; c += (texture(a, uv+vec2(t*4.0,0)).rgb+texture(a, uv-vec2(t*4.0,0)).rgb)*0.01621622; o = vec4(c,1); }", "downh"), "downh");
                _pDownV = Link(v, Compile(0x8B30, H + "void main(){ float t = k.y; vec3 c = texture(a, uv).rgb*0.22702703; c += (texture(a, uv+vec2(0,t*1.38461538)).rgb+texture(a, uv-vec2(0,t*1.38461538)).rgb)*0.31621622; c += (texture(a, uv+vec2(0,t*3.23076923)).rgb+texture(a, uv-vec2(0,t*3.23076923)).rgb)*0.07027027; o = vec4(c,1); }", "downv"), "downv");
                _pUp = Link(v, Compile(0x8B30, H + "void main(){ o = vec4(mix(texture(a, uv).rgb, texture(b, uv).rgb, k.z),1); }", "up"), "up");
                // order and formulas of URP's final pass with HDR grading: bloom, vignette, exposure, contrast in LogC, filter, saturation, neutral curve
                _pFinal = Link(v, Compile(0x8B30, H + @"
vec3 nc(vec3 x){ const float a=0.2,b=0.29,c=0.24,d=0.272,e=0.02,f_=0.3; return ((x*(a*x+c*b)+d*e)/(x*(a*x+b)+d*f_))-e/f_; }
vec3 neutral(vec3 x){ vec3 ws = 1.0/nc(vec3(5.3)); return nc(max(x,0.0)*ws)*ws; }
vec3 toLog(vec3 x){ return 0.244161*log(max(5.555556*x+0.047996,1e-5))/log(10.0)+0.386036; }
vec3 fromLog(vec3 x){ return (pow(vec3(10.0),(x-0.386036)/0.244161)-0.047996)/5.555556; }
void main(){ vec3 c = texture(a, uv).rgb + texture(b, uv).rgb*k.x; vec2 d = abs(uv-0.5)*k.y*2.0; float vf = pow(clamp(1.0-dot(d,d),0.0,1.0), 1.6); c *= vf; c *= k.z;
 vec3 lg = clamp(toLog(c),0.0,1.0); lg = (lg-0.4135884)*g.x+0.4135884; c = max(fromLog(lg)*f.rgb,0.0); float l = dot(c, vec3(0.2126729,0.7151522,0.0721750)); c = max(vec3(0), l + (c-l)*g.y); c = clamp(neutral(c),0.0,1.0);
 c = mix(c*12.92, 1.055*pow(c, vec3(1.0/2.4))-0.055, step(0.0031308, c)); float n = fract(sin(dot(gl_FragCoord.xy, vec2(12.9898,78.233)))*43758.5453); c = clamp(c + (n-0.5)/255.0, 0.0, 1.0); o = vec4(mix(c/12.92, pow((c+0.055)/1.055, vec3(2.4)), step(0.04045, c)), 1); }", "final"), "final");
                glGenVertexArrays(1, out _quadVao);
            }
            Check("size");
        }

        void Quad(int prog, int fb, int w, int h, int a, int b, params float[] k)
        {
            glBindFramebuffer(FB, fb); glViewport(0, 0, w, h); glUseProgram(prog); glDisable(DEPTH_TEST); glDisable(BLEND); glDisable(CULL_FACE);
            glActiveTexture(TEX0); glBindTexture(TEX2D, a); glUniform1i(glGetUniformLocation(prog, "a"), 0); if (b != 0) { glActiveTexture(TEX0 + 1); glBindTexture(TEX2D, b); glUniform1i(glGetUniformLocation(prog, "b"), 1); }
            string[] n = { "k", "g", "f" }; for (int i = 0; i * 4 < k.Length; i++) glUniform4f(glGetUniformLocation(prog, n[i]), k[i * 4], k[i * 4 + 1], k[i * 4 + 2], k[i * 4 + 3]);
            glBindVertexArray(_quadVao); glDrawArrays(TRIANGLES, 0, 3);
        }

        /// <summary>Draws a frame and returns RGBA rows bottom first. overlay is drawn after grading, in display space.</summary>
        public byte[] Frame(Cam cam, List<Draw> draws, int w, int h, List<Draw> overlay = null)
        {
            Triangles = Calls = 0; Size(w, h); bool sh = Shadows && Env.Night < 0.5f;
            if (sh) ShadowPass(cam, draws);
            string[] kw = sh ? new[] { "_MAIN_LIGHT_SHADOWS_CASCADE" } : new string[0];
            glBindFramebuffer(FB, _msFb); glViewport(0, 0, w, h); glDepthMask(1); glClearColor(0, 0, 0, 1); glClear(COLOR_BIT | DEPTH_BIT); glEnable(DEPTH_TEST); glFrontFace(0x900);
            var vp = M4.Perspective(cam.Fov * DM.DEG, w / (double)h, cam.Near, cam.Far) * M4.View(cam.Pose);
            Glob["unity_MatrixVP"] = vp.Columns(); Glob["unity_MatrixV"] = M4.View(cam.Pose).Columns(); G("_WorldSpaceCameraPos", cam.Pose.p.x, cam.Pose.p.y, cam.Pose.p.z); G("_ScreenParams", w, h, 1 + 1.0 / w, 1 + 1.0 / h); G("_ProjectionParams", 1, cam.Near, cam.Far, 1 / cam.Far); G("_Time", Time / 20, Time, Time * 2, Time * 3);
            var e = Env; G("_OcWorld", Time, e.Night, e.Wet, e.Snow);
            var list = new List<(Prog p, Draw d, double dist)>();
            foreach (var d in draws)
            {
                if (d.Shade == Shade.Only) continue; Box(d, out V3 mn, out V3 mx); if (!Visible(vp, mn, mx)) continue; V3 c = V3.Min(V3.Max(cam.Pose.p, mn), mx); double dist = (c - cam.Pose.p).Length; if (dist > d.Range) continue;
                var p = Bank.Get(d.Mat.Shader, "UniversalForward", d.Mat.Keywords.Concat(d.Mat.Transparent ? new string[0] : kw).ToArray()); list.Add((p, d, d.Mat.Transparent ? (((mn + mx) * 0.5) - cam.Pose.p).Length : dist));
            }
            if (OwnSky)
            {
            var skyMat = new MaterialDef("Sky", "Overcrest/Sky").Tex("_MainTex", e.Sky).Set("_Exposure", e.SkyScale, 0, 0.47f, 1).Set("_SunDisc", new F4(e.Sun.x * e.SunDisc.x, e.Sun.y * e.SunDisc.y, e.Sun.z * e.SunDisc.z, e.SunDisc.w)).Set("_Ground", e.GroundTint);
            list.Add((Bank.Get("Overcrest/Sky", "UniversalForward"), new Draw { Mesh = _dome, Mat = skyMat }, 0));
            }
            Most = string.Join(" ", list.GroupBy(x => x.d.Mat.Name).OrderByDescending(x => x.Count()).Take(12).Select(x => $"{x.Key} {x.Count()}"));
            foreach (var x in list.OrderBy(x => x.d.Mat.Queue >= 0 ? x.d.Mat.Queue : x.p.Queue).ThenBy(x => x.d.Mat.Transparent ? -x.dist : x.dist)) DrawOne(x.p, x.d);
            Check("draw");
            glBindFramebuffer(READ_FB, _msFb); glBindFramebuffer(DRAW_FB, _fb); glBlitFramebuffer(0, 0, w, h, 0, 0, w, h, COLOR_BIT, 0x2600);
            glDepthMask(1);
            Quad(_pBright, _bloom[0].fb, _bloom[0].w, _bloom[0].h, _col, 0, e.BloomThreshold, e.BloomThreshold * 0.5f, 0, 0);
            var kill = new List<(int, int)>();
            for (int i = 1; i < _bloom.Count; i++) { int f = Target(_bloom[i].w, _bloom[i].h, 0x881A, 0x1908, HALF, out int t); Quad(_pDownH, f, _bloom[i].w, _bloom[i].h, _bloom[i - 1].tex, 0, 1f / _bloom[i - 1].w, 1f / _bloom[i - 1].h, 0, 0); Quad(_pDownV, _bloom[i].fb, _bloom[i].w, _bloom[i].h, t, 0, 1f / _bloom[i].w, 1f / _bloom[i].h, 0, 0); kill.Add((f, t)); }
            // upsample into fresh targets reusing the down chain from the smallest level
            var tmp = _bloom[_bloom.Count - 1].tex;
            for (int i = _bloom.Count - 2; i >= 0; i--) { int f = Target(_bloom[i].w, _bloom[i].h, 0x881A, 0x1908, HALF, out int t); Quad(_pUp, f, _bloom[i].w, _bloom[i].h, _bloom[i].tex, tmp, 1f / _bloom[i + 1].w, 1f / _bloom[i + 1].h, e.BloomScatter, 0); kill.Add((f, t)); tmp = t; }
            Quad(_pFinal, _outFb, w, h, _col, tmp, e.BloomIntensity, e.Vignette, e.Exposure, 0, e.Contrast, e.Saturation, 0, 0, e.Filter.x, e.Filter.y, e.Filter.z, 1);
            foreach (var (f, t) in kill) { int ff = f, tt = t; glDeleteFramebuffers(1, ref ff); glDeleteTextures(1, ref tt); }
            if (overlay != null) { Glob["unity_MatrixVP"] = OverlayMatrix.Columns(); glBindFramebuffer(FB, _outFb); glViewport(0, 0, w, h); glDisable(DEPTH_TEST); foreach (var d in overlay) DrawOne(Bank.Get(d.Mat.Shader, "Default", d.Mat.Keywords) ?? Bank.Get(d.Mat.Shader, "UniversalForward", d.Mat.Keywords), d); Check("overlay"); }
            glBindFramebuffer(FB, _outFb); var px = new byte[w * h * 4]; fixed (byte* p = px) glReadPixels(0, 0, w, h, 0x1908, UBYTE, p); Check("read"); return px;
        }

        public void Save(string path, Cam cam, List<Draw> draws, int w, int h, List<Draw> overlay = null) => Images.SavePng(path, w, h, Frame(cam, draws, w, h, overlay), true);

        /// <summary>Which materials the last picture spent its calls on.</summary>
        public string Most = "";

        /// <summary>Clip space matrix used for the overlay.</summary>
        public M4 OverlayMatrix = new M4 { E = new double[] { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 } };

        readonly Dictionary<MeshPart, GpuMesh> _parts = new Dictionary<MeshPart, GpuMesh>();
        public Mat PartOf(GpuMesh g) => _parts.First(x => x.Value == g).Key.Material;
        public IEnumerable<Draw> Object(MeshSet m, Pose pose, Theme th) { foreach (var p in m.Parts) { if (!_parts.TryGetValue(p, out var g)) _parts[p] = g = GpuMesh.From(p); yield return new Draw { Mesh = g, Mat = th.Material(p.Material), Pose = pose, World = false }; } }
        /// <summary>Everything that moves, at a moment in time.</summary>
        public List<Draw> Moving(TrackData t, Theme th, double time)
        {
            var l = new List<Draw>(); foreach (var p in t.Props) l.AddRange(Object(p.Mesh, p.At(time), th)); return l;
        }

        public List<Draw> Track(LoadedTrack t) => t.Meshes.Select(p => new Draw { Mesh = GpuMesh.From(p), Mat = t.Theme.Material(p.Material), Range = p.Detail ? 260 : 1e9f, Shade = p.Shade }).ToList();
        public List<Draw> Track(TrackData t, Theme th) => t.Mesh.Parts.Where(p => p.Idx.Count > 0).Select(p => new Draw { Mesh = GpuMesh.From(p), Mat = th.Material(p.Material), Range = p.Detail ? 260 : 1e9f }).ToList();
    }
}
