using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Overcrest.Core;
using static Overcrest.Phone.Gles;

namespace Overcrest.Phone
{
    /// <summary>How much picture to draw.</summary>
    internal struct Detail
    {
        public int Samples, ShadowSize;
        public float FeatureRange, Anisotropy;
    }

    internal sealed class Mesh
    {
        public int Array, Vertices, Indices, Count, IndexType = UShort;
        public F3 Centre, Extent;
    }

    internal sealed class Material
    {
        public MaterialDef Def;
        public Program Lit, Shadowed, Caster;
        public Layout Layout;
        public byte[] Data;
        public int Buffer, Order, Queue;
        public bool Dirty;
        public readonly Dictionary<Program, int[]> Textures = new Dictionary<Program, int[]>();
    }

    /// <summary>A place in the world that several items share. Static parts of a track all use the one at the origin.</summary>
    internal sealed class Node
    {
        public readonly float[] ToWorld = new float[16], ToObject = new float[16];
        public int Buffer;
        public Pose Pose = Pose.Identity;
        public double Scale = 1;
        public bool Fixed, Visible = true, Dirty = true;
    }

    internal sealed class Item
    {
        public Mesh Mesh;
        public Material Material;
        public Node Node;
        public float Range = float.MaxValue;
        public bool Casts, Seen = true;
        /// <summary>Always so near that the farthest shadow map can do without it.</summary>
        public bool Close;
    }

    /// <summary>
    /// Draws what it is given with the project's shaders: cascaded sun shadows, HDR with multisampling, bloom, grading, and
    /// the interface on top at the full resolution of the display. Same formulas as the lab and as URP.
    /// </summary>
    internal sealed unsafe class Renderer
    {
        private const int Cascades = 3, MainPass = 3, OverlayPass = 4, Passes = 5;
        private const double Near = 0.25, Far = 6000, SunDepth = 1400;

        private static readonly double[] CascadeRadius = { 15, 46, 135 };
        private static readonly string[] Attributes = { "positionOS", "normalOS", "tangentOS", "color", "uv", "aux", "light", "tint" };

        private sealed class GlobalBlock { public Layout Layout; public readonly int[] Buffers = new int[Passes]; public byte[] Data; public float[][] Values; }

        public readonly ProgramBank Programs;
        public readonly TextureBank Textures;
        public readonly List<Item> Items = new List<Item>();
        public readonly Node Origin;
        public int Calls, Triangles;

        private readonly IFiles _files;
        private readonly Dictionary<string, float[]> _values = new Dictionary<string, float[]>();
        private readonly Dictionary<Layout, GlobalBlock> _globals = new Dictionary<Layout, GlobalBlock>();
        private readonly List<GlobalBlock> _blocks = new List<GlobalBlock>();
        private readonly double[] _view = new double[16], _projection = new double[16], _vp = new double[16], _bias = new double[16], _temp = new double[16];
        private readonly byte[] _drawData;
        private readonly bool _tileResolve;
        private readonly delegate* unmanaged<int, int, int, int, int, void> _renderbufferTiled;
        private readonly delegate* unmanaged<int, int, int, int, int, int, void> _attachTiled;

        private Frustum _frustum = new Frustum(0);
        private ulong[] _keys = new ulong[2048];
        private Item[] _order = new Item[2048];
        private int _materials;

        private EnvDef _env;
        private int _sky, _skyLevels, _shadowTexture, _shadowFrame, _shadowSize;
        private bool _shadows;
        private Item _dome;
        private Detail _detail;

        public Renderer(IFiles files, Detail detail)
        {
            _files = files;
            _detail = detail;
            string extensions = ExtensionList();
            bool filter = extensions.Contains("GL_EXT_texture_filter_anisotropic");
            Programs = new ProgramBank(files);
            Textures = new TextureBank(files, filter ? detail.Anisotropy : 1);
            if (extensions.Contains("GL_EXT_multisampled_render_to_texture"))
            {
                _renderbufferTiled = (delegate* unmanaged<int, int, int, int, int, void>)eglGetProcAddress("glRenderbufferStorageMultisampleEXT");
                _attachTiled = (delegate* unmanaged<int, int, int, int, int, int, void>)eglGetProcAddress("glFramebufferTexture2DMultisampleEXT");
                _tileResolve = _renderbufferTiled != null && _attachTiled != null;
            }
            _drawData = new byte[128];
            Origin = NewNode();
            Origin.Fixed = true;

            // What a mesh does not have reads as white, or as nothing.
            for (int i = 0; i < Attributes.Length; i++)
            {
                float v = Attributes[i] == "color" || Attributes[i] == "light" ? 1 : 0;
                glVertexAttrib4f(i, v, v, v, v);
            }
            glFrontFace(0x900);
            Set("_ShimSplits", 0, 0, 0, 0);
        }

        /// <summary>Where a vertex stream goes in every shader. The lab writes the same numbers into the shaders.</summary>
        public static int AttributeSlot(string name) { return System.Array.IndexOf(Attributes, name); }

        public string Description
        {
            get { return Gles.Text(0x1F01) + ", " + Gles.Text(0x1F02) + ", " + _detail.Samples + "x " + (_tileResolve ? "tiled" : "resolved") + ", " + (_hdr == R11G11B10F ? "11.11.10" : "16.16.16.16"); }
        }

        private static string ExtensionList()
        {
            var get = (delegate* unmanaged<int, int, IntPtr>)eglGetProcAddress("glGetStringi");
            var text = new System.Text.StringBuilder(" ");
            for (int i = 0, n = Integer(0x821D); i < n; i++) text.Append(Marshal.PtrToStringAnsi(get(0x1F03, i))).Append(' ');
            return text.ToString();
        }

        // ---------------------------------------------------------------- things to draw

        public Mesh Upload(PackedMesh p)
        {
            var m = new Mesh { Array = VertexArray(), Vertices = Buffer(), Indices = Buffer(), Count = p.Indices.Length };
            glBindVertexArray(m.Array);
            fixed (PackedVertex* v = p.Vertices) Gles.Upload(ArrayBuffer, m.Vertices, v, p.Vertices.Length * PackedVertex.Size, Static);
            fixed (ushort* i = p.Indices) Gles.Upload(IndexBuffer, m.Indices, i, p.Indices.Length * 2, Static);
            Attribute("positionOS", 3, Float, false, PackedVertex.Size, 0);
            Attribute("normalOS", 4, Short, true, PackedVertex.Size, 12);
            Attribute("tangentOS", 4, SignedByte, true, PackedVertex.Size, 20);
            Attribute("color", 4, UByte, true, PackedVertex.Size, 24);
            Attribute("uv", 2, Float, false, PackedVertex.Size, 28);
            Attribute("aux", 4, HalfFloat, false, PackedVertex.Size, 36);
            Attribute("light", 4, UByte, true, PackedVertex.Size, 44);
            glBindVertexArray(0);
            m.Centre = new F3((p.Min.x + p.Max.x) * 0.5f, (p.Min.y + p.Max.y) * 0.5f, (p.Min.z + p.Max.z) * 0.5f);
            m.Extent = new F3((p.Max.x - p.Min.x) * 0.5f, (p.Max.y - p.Min.y) * 0.5f, (p.Max.z - p.Min.z) * 0.5f);
            return m;
        }

        public static void Attribute(string name, int size, int type, bool normalised, int stride, int offset)
        {
            int slot = AttributeSlot(name);
            glEnableVertexAttribArray(slot);
            glVertexAttribPointer(slot, size, type, (byte)(normalised ? 1 : 0), stride, (IntPtr)offset);
        }

        public static void Delete(Mesh m)
        {
            DeleteBuffer(m.Vertices);
            DeleteBuffer(m.Indices);
            DeleteVertexArray(m.Array);
        }

        public Node NewNode() { return new Node { Buffer = Buffer() }; }

        public Material Create(MaterialDef def)
        {
            string keywords = Join(def.Keywords, null);
            var m = new Material { Def = def, Order = _materials++ & 0xfff, Buffer = Buffer() };
            m.Lit = Programs.Find(def.Shader, "UniversalForward", keywords) ?? Programs.Find(def.Shader, "Default", keywords);
            if (m.Lit == null) throw new Exception("the shader pack lacks " + def.Shader + " " + keywords);
            m.Shadowed = def.Transparent ? m.Lit : Programs.Find(def.Shader, "UniversalForward", Join(def.Keywords, "_MAIN_LIGHT_SHADOWS_CASCADE")) ?? m.Lit;
            if (def.CastShadows && !def.Transparent) m.Caster = Programs.Find(def.Shader, "ShadowCaster", keywords);

            // Like URP: the flatter the light meets a surface, the further its shadow is pushed away, or it would shade itself.
            if (m.Caster != null) { m.Caster.OffsetFactor = 2.5f; m.Caster.OffsetUnits = 1; }
            m.Queue = def.Queue >= 0 ? def.Queue : m.Lit.Queue;
            m.Layout = m.Lit.Material;
            m.Data = new byte[m.Layout != null ? m.Layout.Size : 16];
            foreach (Program p in new[] { m.Lit, m.Shadowed, m.Caster })
            {
                if (p == null || m.Textures.ContainsKey(p)) continue;
                if (p.Material != null && p.Material != m.Layout) throw new Exception(def.Shader + ": the passes disagree about the material block");
                Global(p.Global);
                var ids = new int[p.Samplers.Length];
                for (int i = 0; i < ids.Length; i++) ids[i] = Resolve(def, p.Samplers[i]);
                m.Textures[p] = ids;
            }
            Fill(m, def);
            return m;
        }

        /// <summary>Repaints a material with the numbers of another definition of the same kind.</summary>
        public void Fill(Material m, MaterialDef def)
        {
            m.Def = def;
            if (m.Layout != null)
            {
                foreach (Layout.Member x in m.Layout.Members)
                {
                    if (def.Vectors.TryGetValue(x.Name, out F4 v)) Set(m, x, v);
                    else if (def.Floats.TryGetValue(x.Name, out float f)) Set(m, x, new F4(f, 0, 0, 0));
                    else if (x.Name.EndsWith("_ST")) Set(m, x, new F4(1, 1, 0, 0));
                }
            }
            m.Dirty = true;
        }

        public static void Set(Material m, string name, in F4 value)
        {
            if (m.Layout == null) return;
            foreach (Layout.Member x in m.Layout.Members)
            {
                if (x.Name != name) continue;
                Set(m, x, value);
                m.Dirty = true;
                return;
            }
        }

        private static void Set(Material m, in Layout.Member x, in F4 v)
        {
            fixed (byte* b = m.Data)
            {
                float* f = (float*)(b + x.Offset);
                f[0] = v.x;
                if (x.Floats > 1) f[1] = v.y;
                if (x.Floats > 2) f[2] = v.z;
                if (x.Floats > 3) f[3] = v.w;
            }
        }

        private const int SkySampler = -1, ShadowSampler = -2, GlowSampler = -3;

        private int Resolve(MaterialDef def, string sampler)
        {
            if (sampler == "_OcSky") return SkySampler;
            if (sampler == "_MainLightShadowmapTexture") return ShadowSampler;
            if (sampler == "_OcGlowMap") return GlowSampler;
            if (sampler == "_OcNoise") return Textures.Find("Noise");
            return def.Textures.TryGetValue(sampler, out string name) ? Textures.Find(name) : Textures.White;
        }

        private static string Join(string[] keywords, string extra)
        {
            var list = new List<string>();
            foreach (string k in keywords) if (!string.IsNullOrEmpty(k)) list.Add(k);
            if (extra != null) list.Add(extra);
            list.Sort(string.CompareOrdinal);
            return string.Join(" ", list);
        }

        public void Collect(HashSet<int> used)
        {
            foreach (Item i in Items)
                foreach (int[] ids in i.Material.Textures.Values)
                    foreach (int id in ids) used.Add(id);
            used.Add(_sky);
        }

        // ---------------------------------------------------------------- numbers that all shaders share

        private float[] Value(string name, int size = 4)
        {
            if (!_values.TryGetValue(name, out float[] v)) _values[name] = v = new float[size];
            return v;
        }

        public void Set(string name, double x, double y, double z, double w)
        {
            float[] v = Value(name);
            v[0] = (float)x; v[1] = (float)y; v[2] = (float)z; v[3] = (float)w;
        }

        public void Set(string name, in F4 f) { Set(name, f.x, f.y, f.z, f.w); }

        private void Set(string name, double[] matrix) { Matrix.Columns(matrix, Value(name, 16)); }

        private void Global(Layout l)
        {
            if (l == null || _globals.ContainsKey(l)) return;
            var b = new GlobalBlock { Layout = l, Data = new byte[l.Size], Values = new float[l.Members.Length][] };
            for (int i = 0; i < l.Members.Length; i++) b.Values[i] = Value(l.Members[i].Name, l.Members[i].Matrix ? 16 : 4);
            for (int i = 0; i < Passes; i++) b.Buffers[i] = Buffer();
            _globals[l] = b;
            _blocks.Add(b);
        }

        private void Begin(int pass)
        {
            foreach (GlobalBlock b in _blocks)
            {
                for (int i = 0; i < b.Values.Length; i++) Layout.Write(b.Data, b.Layout.Members[i], b.Values[i]);
                fixed (byte* p = b.Data) Gles.Upload(UniformBuffer, b.Buffers[pass], p, b.Data.Length, Gles.Stream);
            }
            _pass = pass;
            _program = null; _material = null; _node = null; _mesh = null; _block = null;
        }

        public void Environment(Theme theme, bool baked)
        {
            EnvDef e = _env = theme.Env;
            _shadows = e.Night < 0.5f;
            _sky = Textures.Sky(e.Sky, out _skyLevels);
            Set("_MainLightPosition", e.SunDir.x, e.SunDir.y, e.SunDir.z, 0);
            Set("_MainLightColor", e.Sun);
            Set("_OcSkyParams", _skyLevels - 1, e.Reflection, 1, baked ? 1 : 0);
            Set("_OcFog", e.Fog);
            Set("_OcFogTint", e.FogTint);
            Set("_OcFogSun", e.FogSun);
            Set("_OcAmbSky", e.AmbSky);
            Set("_OcAmbGround", e.AmbGround);
            Set("_OcAccent", MaterialDef.Colour(theme.Accent));
            Set("_OcAccent2", MaterialDef.Colour(theme.Accent2));

            var sky = new MaterialDef("Sky", "Overcrest/Sky").Tex("_MainTex", e.Sky).Set("_Exposure", e.SkyScale, 0, 0.47f, 1)
                .Set("_SunDisc", new F4(e.Sun.x * e.SunDisc.x, e.Sun.y * e.SunDisc.y, e.Sun.z * e.SunDisc.z, e.SunDisc.w)).Set("_Ground", e.GroundTint);
            if (_dome == null) _dome = new Item { Mesh = Dome(), Node = Origin };
            else DeleteBuffer(_dome.Material.Buffer);
            _dome.Material = Create(sky);
            if (!Items.Contains(_dome)) Items.Add(_dome);
        }

        private int _glow;

        /// <summary>The light of a place's lanterns, null = none.</summary>
        public void Glow(GlowMap map)
        {
            if (_glow != 0) { int old = _glow; glDeleteTextures(1, &old); _glow = 0; }
            Set("_OcGlowRect", map != null ? map.Rect : new F4());
            Set("_OcGlowSpan", map != null ? map.Span : new F4());
            if (map == null) return;
            _glow = Texture();
            glActiveTexture(Unit0);
            glBindTexture(Texture2D, _glow);
            fixed (byte* p = map.Pixels) glTexImage2D(Texture2D, 0, Rgba8, GlowMap.N, GlowMap.N, 0, Rgba, UByte, p);
            glTexParameteri(Texture2D, 0x2801, 0x2601);
            glTexParameteri(Texture2D, 0x2800, 0x2601);
            glTexParameteri(Texture2D, 0x2802, 0x812F);
            glTexParameteri(Texture2D, 0x2803, 0x812F);
        }

        private static Mesh Dome()
        {
            const int A = 48, B = 24;
            var p = new F3[(A + 1) * (B + 1)];
            var ix = new ushort[A * B * 6];
            for (int j = 0, n = 0; j <= B; j++)
            {
                double e = (j / (double)B - 0.5) * Math.PI;
                for (int i = 0; i <= A; i++)
                {
                    double a = i * Math.PI * 2 / A;
                    p[n++] = new F3((float)(Math.Sin(a) * Math.Cos(e)), (float)Math.Sin(e), (float)(Math.Cos(a) * Math.Cos(e)));
                }
            }
            for (int j = 0, n = 0; j < B; j++)
            {
                for (int i = 0; i < A; i++)
                {
                    int q = j * (A + 1) + i;
                    ix[n++] = (ushort)q; ix[n++] = (ushort)(q + 1); ix[n++] = (ushort)(q + A + 2);
                    ix[n++] = (ushort)q; ix[n++] = (ushort)(q + A + 2); ix[n++] = (ushort)(q + A + 1);
                }
            }
            var m = new Mesh { Array = VertexArray(), Vertices = Buffer(), Indices = Buffer(), Count = ix.Length, Extent = new F3(1e9f, 1e9f, 1e9f) };
            glBindVertexArray(m.Array);
            fixed (F3* v = p) Gles.Upload(ArrayBuffer, m.Vertices, v, p.Length * 12, Static);
            fixed (ushort* i = ix) Gles.Upload(IndexBuffer, m.Indices, i, ix.Length * 2, Static);
            Attribute("positionOS", 3, Float, false, 12, 0);
            glBindVertexArray(0);
            return m;
        }

        // ---------------------------------------------------------------- one draw call

        private int _pass;
        private Program _program;
        private Material _material;
        private Node _node;
        private Mesh _mesh;
        private GlobalBlock _block;
        private int _cull = -1, _depthMask = -1, _depthFunc = -1, _blend = -1, _coverage = -1;
        private float _factor = float.NaN, _units;

        private void Forget() { _cull = _depthMask = _depthFunc = _blend = _coverage = -1; _factor = float.NaN; }

        private void State(Program p)
        {
            if (_cull != p.Cull)
            {
                if (p.Cull == 0) glDisable(CullFace);
                else { glEnable(CullFace); glCullFace(p.Cull == 1 ? 0x405 : 0x404); }
                _cull = p.Cull;
            }
            int mask = p.ZWrite ? 1 : 0;
            if (_depthMask != mask) { glDepthMask((byte)mask); _depthMask = mask; }
            if (_depthFunc != p.ZFunc) { glDepthFunc(p.ZFunc); _depthFunc = p.ZFunc; }
            int blend = p.Blend ? 1 + p.Src * 31 + p.Dst * 961 + p.SrcA * 29791 + p.DstA * 923521 : 0;
            if (_blend != blend)
            {
                if (p.Blend) { glEnable(Blend); glBlendFuncSeparate(p.Src, p.Dst, p.SrcA, p.DstA); }
                else glDisable(Blend);
                _blend = blend;
            }
            int coverage = p.Coverage && _detail.Samples > 1 ? 1 : 0;
            if (_coverage != coverage)
            {
                if (coverage != 0) glEnable(AlphaToCoverage); else glDisable(AlphaToCoverage);
                _coverage = coverage;
            }
            if (_factor != p.OffsetFactor || _units != p.OffsetUnits)
            {
                if (p.OffsetFactor != 0 || p.OffsetUnits != 0) { glEnable(PolygonOffset); glPolygonOffset(p.OffsetFactor, p.OffsetUnits); }
                else glDisable(PolygonOffset);
                _factor = p.OffsetFactor;
                _units = p.OffsetUnits;
            }
        }

        private void Draw(Item item, Program p)
        {
            Material m = item.Material;
            bool changed = p != _program;
            if (changed)
            {
                glUseProgram(p.Id);
                State(p);
                _program = p;
                if (p.Global != null)
                {
                    GlobalBlock b = _globals[p.Global];
                    if (b != _block) { glBindBufferBase(UniformBuffer, Program.GlobalSlot, b.Buffers[_pass]); _block = b; }
                }
            }
            if (changed || m != _material)
            {
                if (m.Dirty)
                {
                    fixed (byte* d = m.Data) Gles.Upload(UniformBuffer, m.Buffer, d, m.Data.Length, Dynamic);
                    m.Dirty = false;
                }
                glBindBufferBase(UniformBuffer, Program.MaterialSlot, m.Buffer);
                int[] ids = m.Textures[p];
                for (int i = 0; i < ids.Length; i++)
                {
                    glActiveTexture(Unit0 + i);
                    if (p.Cubes[i]) glBindTexture(CubeMap, ids[i] == SkySampler ? _sky : ids[i]);
                    else glBindTexture(Texture2D, ids[i] == ShadowSampler ? _shadowTexture : ids[i] == GlowSampler ? _glow != 0 ? _glow : Textures.White : ids[i]);
                }
                _material = m;
            }
            if (item.Node != _node)
            {
                Node n = item.Node;
                if (n.Dirty)
                {
                    Place(n);
                    n.Dirty = false;
                }
                glBindBufferBase(UniformBuffer, Program.DrawSlot, n.Buffer);
                _node = n;
            }
            if (item.Mesh != _mesh) { glBindVertexArray(item.Mesh.Array); _mesh = item.Mesh; }
            glDrawElements(Gles.Triangles, item.Mesh.Count, item.Mesh.IndexType, IntPtr.Zero);
            Calls++;
            Triangles += item.Mesh.Count / 3;
            if (Tally != null) { string who = (_pass < Cascades ? "shadow map " + (_pass + 1) : _pass == MainPass ? "view" : "overlay") + ": " + item.Material.Def.Name; Tally.TryGetValue(who, out var sum); Tally[who] = (sum.Calls + 1, sum.Triangles + item.Mesh.Count / 3); }
        }

        /// <summary>The block UnityPerDraw: object to world, then world to object, stored column by column.</summary>
        private void Place(Node n)
        {
            fixed (byte* d = _drawData)
            {
                float* f = (float*)d;
                Matrix.Place(n.Pose, n.Scale, _temp);
                for (int i = 0; i < 16; i++) f[i] = (float)_temp[(i & 3) * 4 + (i >> 2)];
                Matrix.Unplace(n.Pose, n.Scale, _temp);
                for (int i = 0; i < 16; i++) f[16 + i] = (float)_temp[(i & 3) * 4 + (i >> 2)];
                Gles.Upload(UniformBuffer, n.Buffer, d, 128, n.Fixed ? Static : Gles.Stream);
            }
        }

        // ---------------------------------------------------------------- lists

        private int _count;

        private void Select(in V3 eye, bool casters, double near)
        {
            _count = 0;
            if (_keys.Length < Items.Count) { _keys = new ulong[Items.Count * 2]; _order = new Item[Items.Count * 2]; }
            float ex = (float)eye.x, ey = (float)eye.y, ez = (float)eye.z;
            for (int i = 0; i < Items.Count; i++)
            {
                Item item = Items[i];
                Node n = item.Node;
                if (!n.Visible || item.Mesh.Count == 0 || !(casters ? item.Casts : item.Seen)) continue;
                F3 c = item.Mesh.Centre, e = item.Mesh.Extent;
                if (!n.Fixed)
                {
                    float r = (float)(n.Scale * Math.Sqrt(e.x * e.x + e.y * e.y + e.z * e.z));
                    V3 w = n.Pose.p + n.Pose.q * (new V3(c.x, c.y, c.z) * n.Scale);
                    c = new F3((float)w.x, (float)w.y, (float)w.z);
                    e = new F3(r, r, r);
                }
                if (!_frustum.Sees(c, e)) continue;
                float dx = Math.Max(0, Math.Abs(c.x - ex) - e.x), dy = Math.Max(0, Math.Abs(c.y - ey) - e.y), dz = Math.Max(0, Math.Abs(c.z - ez) - e.z);
                float d2 = dx * dx + dy * dy + dz * dz;
                if (item.Range < float.MaxValue && d2 > item.Range * item.Range) continue;

                Material m = item.Material;
                Program p = casters ? m.Caster : _shadows ? m.Shadowed : m.Lit;
                float d = (float)Math.Sqrt(d2);
                ulong key;
                if (casters) key = (ulong)(p.Order & 0xff) << 32 | (ulong)(uint)m.Order << 16;
                else if (m.Def.Transparent)
                {
                    float x = c.x - ex, y = c.y - ey, z = c.z - ez;
                    float centre = (float)Math.Sqrt(x * x + y * y + z * z);
                    key = (ulong)(uint)m.Queue << 44 | (ulong)(uint)(0xffffff - Math.Min(0xffffff, (int)(centre * 64)));
                }
                else
                {
                    // near things first, and within a distance band whatever shares its state
                    ulong band = d < 30 ? 0u : d < 90 ? 1u : d < 260 ? 2u : 3u;
                    key = (ulong)(uint)m.Queue << 44 | band << 40 | (ulong)(p.Order & 0xff) << 32 | (ulong)(uint)m.Order << 16 | (ulong)(uint)Math.Min(0xffff, (int)(d * 8));
                }
                _keys[_count] = key;
                _order[_count++] = item;
            }
            System.Array.Sort(_keys, _order, 0, _count);
        }

        // ---------------------------------------------------------------- shadows

        private void CreateShadowMap()
        {
            if (_shadowSize == _detail.ShadowSize) return;
            DeleteTexture(_shadowTexture);
            DeleteFrame(_shadowFrame);
            _shadowSize = _detail.ShadowSize;
            _shadowTexture = Texture();
            glBindTexture(Texture2D, _shadowTexture);
            glTexImage2D(Texture2D, 0, Depth24, _shadowSize * 2, _shadowSize * 2, 0, DepthComponent, UInt, null);
            glTexParameteri(Texture2D, 0x2801, 0x2601);
            glTexParameteri(Texture2D, 0x2800, 0x2601);
            glTexParameteri(Texture2D, 0x2802, 0x812F);
            glTexParameteri(Texture2D, 0x2803, 0x812F);
            glTexParameteri(Texture2D, 0x884C, 0x884E);
            glTexParameteri(Texture2D, 0x884D, 0x203);
            _shadowFrame = Frame();
            glBindFramebuffer(Framebuffer, _shadowFrame);
            glFramebufferTexture2D(Framebuffer, DepthAttachment, Texture2D, _shadowTexture, 0);
            int none = 0;
            glDrawBuffers(1, &none);
            Check("shadow map");
        }

        private void DrawShadows(in Pose camera)
        {
            CreateShadowMap();
            glBindFramebuffer(Framebuffer, _shadowFrame);
            glViewport(0, 0, _shadowSize * 2, _shadowSize * 2);
            if (_depthMask != 1) { glDepthMask(1); _depthMask = 1; }
            glEnable(DepthTest);
            glClear(DepthBit);

            var sun = new V3(_env.SunDir.x, _env.SunDir.y, _env.SunDir.z);
            Qd q = Qd.Look(-sun, Math.Abs(sun.y) > 0.98 ? V3.Forward : V3.Up);
            Set("_LightDirection", sun.x, sun.y, sun.z, 0);
            for (int c = 0; c < Cascades; c++)
            {
                double r = CascadeRadius[c], texel = 2 * r / _shadowSize;
                V3 centre = camera.p + camera.q.Forward * (r * 0.85);

                // Whole texels only, or the edges of shadows crawl while driving.
                double x = Math.Floor(V3.Dot(centre, q.Right) / texel) * texel, y = Math.Floor(V3.Dot(centre, q.Up) / texel) * texel;
                centre = q.Right * x + q.Up * y + q.Forward * V3.Dot(centre, q.Forward);
                var eye = new Pose(centre + sun * (SunDepth * 0.5), q);
                Matrix.View(eye, _view);
                Matrix.Orthographic(r, r, 1, SunDepth, _projection);
                Matrix.Multiply(_projection, _view, _vp);
                Set("unity_MatrixVP", _vp);
                Set("_ShadowBias", -texel, -0.7 * texel, 0, 0);
                Set("_ShimSphere" + c, centre.x, centre.y, centre.z, r * r * 0.94);

                int ox = c & 1, oy = c >> 1;
                glViewport(ox * _shadowSize, oy * _shadowSize, _shadowSize, _shadowSize);
                _frustum.From(_vp);
                _frustum.Open(); // whatever stands towards the sun shades, however far away
                Select(centre, true, 0);
                if (c == Cascades - 1) { int kept = 0; for (int i = 0; i < _count; i++) if (!_order[i].Close) _order[kept++] = _order[i]; _count = kept; }
                Begin(c);
                for (int i = 0; i < _count; i++) Draw(_order[i], _order[i].Material.Caster);

                System.Array.Clear(_bias, 0, 16);
                _bias[0] = _bias[5] = 0.25; _bias[10] = 0.5; _bias[15] = 1;
                _bias[3] = 0.25 + ox * 0.5; _bias[7] = 0.25 + oy * 0.5; _bias[11] = 0.5;
                Matrix.Multiply(_bias, _vp, _temp);
                Set("_ShimShadow" + c, _temp);
            }
            double far = CascadeRadius[Cascades - 1] * 1.75, begin = 0.8 * far, span = far * far - begin * begin;
            Set("_MainLightShadowParams", 1, 0, 1 / span, -begin * begin / span);
            Set("_ShimShadowSize", 0.5 / _shadowSize, 0.5 / _shadowSize, 0, 0);
        }

        // ---------------------------------------------------------------- targets and post-processing

        private struct Target { public int Frame, Texture, W, H; }

        private const int BloomLevels = 6;
        private readonly Target[] _down = new Target[BloomLevels], _across = new Target[BloomLevels], _up = new Target[BloomLevels];
        private Target _scene;
        private int _multi, _multiColour, _depth, _levels, _w, _h, _hdr = R11G11B10F;
        private int _bright, _downAcross, _downUp, _mix, _final, _copy, _triangle;

        /// <summary>The finished scene before the last filters, for tests.</summary>
        public int SceneFrame { get { return _scene.Frame; } }
        public int Limit = int.MaxValue;
        /// <summary>For tests: calls and triangles of every material, added up while it is not null.</summary>
        public System.Collections.Generic.Dictionary<string, (int Calls, long Triangles)> Tally;
        public string Drawn { get { Item i = _order[System.Math.Min(Limit, _count) - 1]; return i.Material.Def.Name + ", " + i.Material.Def.Shader + " " + string.Join(" ", i.Material.Def.Keywords) + ", " + i.Mesh.Count / 3 + " triangles"; } }
        public int SceneWidth { get { return _w; } }
        public int SceneHeight { get { return _h; } }

        public Detail Detail
        {
            get { return _detail; }
            set
            {
                if (value.Samples != _detail.Samples) _w = 0;
                _detail = value;
            }
        }

        private static Target Create(int w, int h, int format)
        {
            var t = new Target { W = w, H = h, Texture = Texture(), Frame = Frame() };
            glBindTexture(Texture2D, t.Texture);
            glTexImage2D(Texture2D, 0, format, w, h, 0, format == R11G11B10F ? Rgb : Rgba, format == R11G11B10F ? Packed111110 : HalfFloat, null);
            glTexParameteri(Texture2D, 0x2801, 0x2601);
            glTexParameteri(Texture2D, 0x2800, 0x2601);
            glTexParameteri(Texture2D, 0x2802, 0x812F);
            glTexParameteri(Texture2D, 0x2803, 0x812F);
            glBindFramebuffer(Framebuffer, t.Frame);
            glFramebufferTexture2D(Framebuffer, Colour0, Texture2D, t.Texture, 0);
            return t;
        }

        private static void Delete(ref Target t) { DeleteFrame(t.Frame); DeleteTexture(t.Texture); t = default(Target); }

        private void Resize(int w, int h)
        {
            if (w == _w && h == _h) return;
            _w = w;
            _h = h;
            for (int i = 0; i < BloomLevels; i++) { Delete(ref _down[i]); Delete(ref _across[i]); Delete(ref _up[i]); }
            glGetError();
            if (!CreateScene(w, h))
            {
                // Not every driver can multisample the small format, and a few cannot multisample float formats at all.
                _hdr = Rgba16F;
                if (!CreateScene(w, h)) { _detail.Samples = 1; if (!CreateScene(w, h)) throw new Exception("no HDR target"); }
            }
            _levels = 0;
            for (int i = 0, bw = w / 2, bh = h / 2; i < BloomLevels && bh > 8; i++, bw /= 2, bh /= 2)
            {
                _down[i] = Create(bw, bh, _hdr);
                if (i > 0) _across[i] = Create(bw, bh, _hdr);
                _up[i] = Create(bw, bh, _hdr);
                _levels++;
            }
            if (_final == 0) CreateFilters();
            Check("targets");
        }

        private bool CreateScene(int w, int h)
        {
            Delete(ref _scene);
            DeleteFrame(_multi); DeleteRender(_multiColour); DeleteRender(_depth);
            _multi = _multiColour = 0;
            _scene = Create(w, h, _hdr);
            int n = _detail.Samples;
            _depth = Render();
            glBindRenderbuffer(Renderbuffer, _depth);
            if (n <= 1 || _tileResolve)
            {
                glBindFramebuffer(Framebuffer, _scene.Frame);
                if (n > 1)
                {
                    _renderbufferTiled(Renderbuffer, n, Depth24, w, h);
                    _attachTiled(Framebuffer, Colour0, Texture2D, _scene.Texture, 0, n);
                }
                else glRenderbufferStorageMultisample(Renderbuffer, 0, Depth24, w, h);
                glFramebufferRenderbuffer(Framebuffer, DepthAttachment, Renderbuffer, _depth);
            }
            else
            {
                glRenderbufferStorageMultisample(Renderbuffer, n, Depth24, w, h);
                _multiColour = Render();
                glBindRenderbuffer(Renderbuffer, _multiColour);
                glRenderbufferStorageMultisample(Renderbuffer, n, _hdr, w, h);
                _multi = Frame();
                glBindFramebuffer(Framebuffer, _multi);
                glFramebufferRenderbuffer(Framebuffer, Colour0, Renderbuffer, _multiColour);
                glFramebufferRenderbuffer(Framebuffer, DepthAttachment, Renderbuffer, _depth);
            }
            bool complete = glCheckFramebufferStatus(Framebuffer) == 0x8CD5;
            return glGetError() == 0 && complete;
        }

        private void CreateFilters()
        {
            const string Vertex = "#version 300 es\nout highp vec2 uv; void main(){ vec2 p = vec2((gl_VertexID << 1) & 2, gl_VertexID & 2); uv = p; gl_Position = vec4(p * 2.0 - 1.0, 0.0, 1.0); }";
            const string Head = "#version 300 es\nprecision mediump float; precision mediump sampler2D; in highp vec2 uv; out vec4 o; uniform sampler2D a; uniform sampler2D b; uniform highp vec4 k; uniform highp vec4 g; uniform highp vec4 f;\n";
            _bright = Filter(Vertex, Head + "void main(){ vec3 c = min(texture(a, uv).rgb, vec3(60.0)); float br = max(c.r, max(c.g, c.b)); float s = clamp(br - k.x + k.y, 0.0, 2.0 * k.y); s = s * s / (4.0 * k.y + 1e-3); c *= max(br - k.x, s) / max(br, 1e-3); o = vec4(c, 1.0); }");

            // the same filters as URP: nine taps across while halving, then five bilinear taps down
            _downAcross = Filter(Vertex, Head + "void main(){ highp float t = k.x * 2.0; vec3 c = texture(a, uv).rgb * 0.22702703;"
                + " c += (texture(a, uv + vec2(t, 0)).rgb + texture(a, uv - vec2(t, 0)).rgb) * 0.19459459; c += (texture(a, uv + vec2(t * 2.0, 0)).rgb + texture(a, uv - vec2(t * 2.0, 0)).rgb) * 0.12162162;"
                + " c += (texture(a, uv + vec2(t * 3.0, 0)).rgb + texture(a, uv - vec2(t * 3.0, 0)).rgb) * 0.05405405; c += (texture(a, uv + vec2(t * 4.0, 0)).rgb + texture(a, uv - vec2(t * 4.0, 0)).rgb) * 0.01621622; o = vec4(c, 1.0); }");
            _downUp = Filter(Vertex, Head + "void main(){ highp float t = k.y; vec3 c = texture(a, uv).rgb * 0.22702703; c += (texture(a, uv + vec2(0, t * 1.38461538)).rgb + texture(a, uv - vec2(0, t * 1.38461538)).rgb) * 0.31621622;"
                + " c += (texture(a, uv + vec2(0, t * 3.23076923)).rgb + texture(a, uv - vec2(0, t * 3.23076923)).rgb) * 0.07027027; o = vec4(c, 1.0); }");
            _mix = Filter(Vertex, Head + "void main(){ o = vec4(mix(texture(a, uv).rgb, texture(b, uv).rgb, k.z), 1.0); }");
            _copy = Filter(Vertex, Head + "void main(){ vec3 c = texture(a, uv).rgb; o = vec4(mix(c * 12.92, 1.055 * pow(max(c, 0.0001), vec3(1.0 / 2.4)) - 0.055, step(0.0031308, c)), 1.0); }");

            // order and formulas of URP's final pass with HDR grading: bloom, vignette, exposure, contrast in LogC, filter, saturation, neutral curve
            _final = Filter(Vertex, Head.Replace("mediump float", "highp float") + @"
vec3 nc(vec3 x){ const float a = 0.2, b = 0.29, c = 0.24, d = 0.272, e = 0.02, f_ = 0.3; return ((x * (a * x + c * b) + d * e) / (x * (a * x + b) + d * f_)) - e / f_; }
vec3 neutral(vec3 x){ vec3 ws = 1.0 / nc(vec3(5.3)); return nc(max(x, 0.0) * ws) * ws; }
vec3 toLog(vec3 x){ return 0.244161 * log(max(5.555556 * x + 0.047996, 1e-5)) / log(10.0) + 0.386036; }
vec3 fromLog(vec3 x){ return (pow(vec3(10.0), (x - 0.386036) / 0.244161) - 0.047996) / 5.555556; }
void main(){
 vec3 c = texture(a, uv).rgb + texture(b, uv).rgb * k.x; vec2 d = abs(uv - 0.5) * k.y * 2.0; float vf = pow(clamp(1.0 - dot(d, d), 0.0, 1.0), 1.6); c *= vf; c *= k.z;
 vec3 lg = clamp(toLog(c), 0.0, 1.0); lg = (lg - 0.4135884) * g.x + 0.4135884; c = max(fromLog(lg) * f.rgb, 0.0); float l = dot(c, vec3(0.2126729, 0.7151522, 0.0721750)); c = max(vec3(0), l + (c - l) * g.y); c = clamp(neutral(c), 0.0, 1.0);
 c = mix(c * 12.92, 1.055 * pow(max(c, 0.0001), vec3(1.0 / 2.4)) - 0.055, step(0.0031308, c)); float n = fract(sin(dot(mod(gl_FragCoord.xy, 512.0), vec2(12.9898, 78.233))) * 43758.5453); c = clamp(c + (n - 0.5) / 255.0, 0.0, 1.0);
 o = vec4(mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(0.04045, c)), 1.0); }");
            _triangle = VertexArray();
        }

        private static int Filter(string vertex, string fragment)
        {
            int id = glCreateProgram();
            byte[] Bytes(string s) { return System.Text.Encoding.ASCII.GetBytes(s); }
            int v = Compile(0x8B31, Bytes(vertex), "filter"), f = Compile(0x8B30, Bytes(fragment), "filter");
            Link(id, v, f, "filter");
            glDeleteShader(v);
            glDeleteShader(f);
            glUseProgram(id);
            glUniform1i(glGetUniformLocation(id, "a"), 0);
            glUniform1i(glGetUniformLocation(id, "b"), 1);
            return id;
        }

        private readonly Dictionary<int, int> _k = new Dictionary<int, int>();

        private void Pass(int program, int frame, int w, int h, int a, int b, double x, double y, double z)
        {
            glBindFramebuffer(Framebuffer, frame);
            glViewport(0, 0, w, h);

            // Every pixel is replaced: a phone chip need not fetch the old picture from memory.
            int colour = frame == 0 ? 0x1800 : Colour0;
            glInvalidateFramebuffer(Framebuffer, 1, &colour);
            glUseProgram(program);
            glActiveTexture(Unit0);
            glBindTexture(Texture2D, a);
            if (b != 0) { glActiveTexture(Unit0 + 1); glBindTexture(Texture2D, b); }
            if (!_k.TryGetValue(program, out int k)) _k[program] = k = glGetUniformLocation(program, "k");
            if (k >= 0) glUniform4f(k, (float)x, (float)y, (float)z, 0);
            glDrawArrays(Gles.Triangles, 0, 3);
        }

        // ---------------------------------------------------------------- a frame

        /// <summary>Draws the world into the given frame buffer, which must store sRGB.</summary>
        public void Draw(in Pose camera, double fov, double time, int w, int h, int target, int targetW, int targetH)
        {
            if (_env == null) return;
            Calls = Triangles = 0;
            Resize(w, h);
            Forget();
            Set("_OcWorld", time, _env.Night, _env.Wet, _env.Snow);
            Set("_WorldSpaceCameraPos", camera.p.x, camera.p.y, camera.p.z, 0);
            Set("_ScreenParams", w, h, 1 + 1.0 / w, 1 + 1.0 / h);
            Set("_ProjectionParams", 1, Near, Far, 1 / Far);
            Set("_Time", time / 20, time, time * 2, time * 3);
            if (_shadows) DrawShadows(camera);

            Matrix.View(camera, _view);
            Matrix.Perspective(fov * DM.DEG, w / (double)h, Near, Far, _projection);
            Matrix.Multiply(_projection, _view, _vp);
            Set("unity_MatrixVP", _vp);
            Set("unity_MatrixV", _view);
            _frustum.From(_vp);
            Select(camera.p, false, 0);
            Begin(MainPass);

            int frame = _multi != 0 ? _multi : _scene.Frame;
            glBindFramebuffer(Framebuffer, frame);
            glViewport(0, 0, w, h);
            if (_depthMask != 1) { glDepthMask(1); _depthMask = 1; }
            glEnable(DepthTest);
            glClearColor(0, 0, 0, 1);
            glClear(ColourBit | DepthBit);
            for (int i = 0; i < _count && i < Limit; i++)
            {
                Item item = _order[i];
                Draw(item, _shadows ? item.Material.Shadowed : item.Material.Lit);
            }

            int depth = DepthAttachment, colour = Colour0;
            if (_multi != 0)
            {
                glBindFramebuffer(ReadFramebuffer, _multi);
                glBindFramebuffer(DrawFramebuffer, _scene.Frame);
                glBlitFramebuffer(0, 0, w, h, 0, 0, w, h, ColourBit, 0x2600);
                glInvalidateFramebuffer(ReadFramebuffer, 1, &colour);
                glInvalidateFramebuffer(ReadFramebuffer, 1, &depth);
            }
            else glInvalidateFramebuffer(Framebuffer, 1, &depth);

            glDisable(DepthTest);
            glDisable(Blend);
            glDisable(CullFace);
            glDisable(PolygonOffset);
            glDisable(AlphaToCoverage);
            glBindVertexArray(_triangle);
            Pass(_bright, _down[0].Frame, _down[0].W, _down[0].H, _scene.Texture, 0, _env.BloomThreshold, _env.BloomThreshold * 0.5, 0);
            for (int i = 1; i < _levels; i++)
            {
                Pass(_downAcross, _across[i].Frame, _across[i].W, _across[i].H, _down[i - 1].Texture, 0, 1.0 / _down[i - 1].W, 0, 0);
                Pass(_downUp, _down[i].Frame, _down[i].W, _down[i].H, _across[i].Texture, 0, 0, 1.0 / _down[i].H, 0);
            }
            int bloom = _down[_levels - 1].Texture;
            for (int i = _levels - 2; i >= 0; i--)
            {
                Pass(_mix, _up[i].Frame, _up[i].W, _up[i].H, _down[i].Texture, bloom, 0, 0, _env.BloomScatter);
                bloom = _up[i].Texture;
            }

            glUseProgram(_final);
            glUniform4f(Location("g"), _env.Contrast, _env.Saturation, 0, 0);
            glUniform4f(Location("f"), _env.Filter.x, _env.Filter.y, _env.Filter.z, 1);
            Pass(_final, target, targetW, targetH, _scene.Texture, bloom, _env.BloomIntensity, _env.Vignette, _env.Exposure);
        }

        private readonly Dictionary<string, int> _finalLocations = new Dictionary<string, int>();

        private int Location(string name)
        {
            if (!_finalLocations.TryGetValue(name, out int l)) _finalLocations[name] = l = glGetUniformLocation(_final, name);
            return l;
        }

        /// <summary>Draws items flat on the target, in units of the interface.</summary>
        public void Overlay(Item item, double unitsW, double unitsH, int target, int w, int h)
        {
            glBindFramebuffer(Framebuffer, target);
            glViewport(0, 0, w, h);
            glDisable(DepthTest);
            Forget();
            System.Array.Clear(_vp, 0, 16);
            _vp[0] = 2 / unitsW; _vp[3] = -1; _vp[5] = 2 / unitsH; _vp[7] = -1; _vp[10] = 1; _vp[15] = 1;
            Set("unity_MatrixVP", _vp);
            Begin(OverlayPass);
            Draw(item, item.Material.Lit);
        }

        /// <summary>For displays without an sRGB surface: copies a finished picture and encodes it by hand.</summary>
        public void Encode(int texture, int target, int w, int h)
        {
            glDisable(DepthTest);
            glDisable(Blend);
            glDisable(CullFace);
            if (_final == 0) CreateFilters(); // the opening screen comes before the first scene
            glBindVertexArray(_triangle);
            Pass(_copy, target, w, h, texture, 0, 0, 0, 0);
            Forget();
        }
    }
}
