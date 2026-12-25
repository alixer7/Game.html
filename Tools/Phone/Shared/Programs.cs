using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Overcrest.Core;
using static Overcrest.Phone.Gles;

namespace Overcrest.Phone
{
    /// <summary>Where the player finds its files, and where it may keep things that can be made again.</summary>
    public interface IFiles
    {
        byte[] Read(string path);
        string CacheFolder { get; }
    }

    /// <summary>One uniform block as the driver laid it out.</summary>
    internal sealed class Layout
    {
        public struct Member { public string Name; public int Offset, Floats, Count, Stride; public bool Matrix, RowMajor; }

        public string Signature;
        public int Size;
        public Member[] Members;

        /// <summary>Writes a value (vectors tightly packed, matrices by columns) into the block.</summary>
        public static unsafe void Write(byte[] block, in Member m, float[] v)
        {
            fixed (byte* b = block)
            {
                if (m.Matrix)
                {
                    for (int c = 0; c < 4; c++)
                        for (int r = 0; r < 4; r++)
                            *(float*)(b + m.Offset + (m.RowMajor ? c * m.Stride + r * 4 : r * m.Stride + c * 4)) = v[c * 4 + r];
                    return;
                }
                for (int e = 0; e < m.Count && e * m.Floats < v.Length; e++)
                    for (int i = 0; i < m.Floats && e * 4 + i < v.Length; i++)
                        *(float*)(b + m.Offset + e * m.Stride + i * 4) = v[e * 4 + i];
            }
        }
    }

    /// <summary>A linked shader pass with its render state.</summary>
    internal sealed class Program
    {
        public const int GlobalSlot = 0, DrawSlot = 1, MaterialSlot = 2;

        public int Id, Order;
        public string Name;
        public int Cull, ZFunc, Src, Dst, SrcA, DstA, Queue;
        public bool ZWrite, Blend, Coverage;
        public float OffsetFactor, OffsetUnits;
        public Layout Global, Material;
        public bool PerDraw;
        public string[] Samplers;
        public bool[] Cubes;
    }

    /// <summary>
    /// The shader pack: every pass and variant of the project's shaders that the game uses, translated to GLSL ES by the lab.
    /// Linked programs are cached on the device, so only the first start has to compile them.
    /// </summary>
    internal sealed unsafe class ProgramBank
    {
        private sealed class Source { public Program State; public byte[] Vertex, Fragment; public string Hash; }

        private readonly Dictionary<string, Source> _sources = new Dictionary<string, Source>();
        private readonly Dictionary<string, Program> _programs = new Dictionary<string, Program>();
        private readonly Dictionary<string, Layout> _layouts = new Dictionary<string, Layout>();
        private readonly string _cache;

        public int Compiled { get; private set; }
        public int Cached { get; private set; }

        public ProgramBank(IFiles files)
        {
            using (var r = new BinaryReader(new MemoryStream(files.Read("shaders.bin"))))
            {
                string version = r.ReadString();
                for (int n = r.ReadInt32(); n > 0; n--)
                {
                    string key = r.ReadString();
                    var p = new Program
                    {
                        Name = key, Cull = r.ReadInt32(), ZWrite = r.ReadBoolean(), ZFunc = r.ReadInt32(), Blend = r.ReadBoolean(), Src = r.ReadInt32(), Dst = r.ReadInt32(),
                        SrcA = r.ReadInt32(), DstA = r.ReadInt32(), Queue = r.ReadInt32(), OffsetFactor = r.ReadSingle(), OffsetUnits = r.ReadSingle(), Coverage = r.ReadBoolean()
                    };
                    var s = new Source { State = p, Hash = r.ReadString() };
                    s.Vertex = r.ReadBytes(r.ReadInt32());
                    s.Fragment = r.ReadBytes(r.ReadInt32());
                    _sources[key] = s;
                }
                if (files.CacheFolder == null) return;

                // A driver only accepts its own programs, so every driver gets a folder of its own.
                string driver = (Text(0x1F01) + Text(0x1F02) + version).GetHashCodeStable();
                _cache = Path.Combine(files.CacheFolder, "programs-" + driver);
                try { Directory.CreateDirectory(_cache); } catch (Exception) { _cache = null; }
            }
        }

        public static string Key(string shader, string pass, string keywords) { return shader + "|" + pass + "|" + keywords; }

        /// <summary>Returns null if the shader has no such pass.</summary>
        public Program Find(string shader, string pass, string keywords)
        {
            string key = Key(shader, pass, keywords);
            if (_programs.TryGetValue(key, out Program p)) return p;
            if (!_sources.TryGetValue(key, out Source s)) return _programs[key] = null;
            p = s.State;
            p.Order = _programs.Count;
            p.Id = glCreateProgram();
            if (!FromCache(p.Id, s.Hash))
            {
                // the driver may have thrown the first attempt away
                glDeleteProgram(p.Id);
                p.Id = glCreateProgram();
                glProgramParameteri(p.Id, 0x8257, 1);
                int v = Gles.Compile(0x8B31, s.Vertex, key + " vertex"), f = Gles.Compile(0x8B30, s.Fragment, key + " fragment");
                Link(p.Id, v, f, key);
                glDeleteShader(v);
                glDeleteShader(f);
                Compiled++;
                ToCache(p.Id, s.Hash);
            }
            else Cached++;
            Reflect(p);
            Check(key);
            return _programs[key] = p;
        }

        private bool FromCache(int id, string hash)
        {
            if (_cache == null) return false;
            string path = Path.Combine(_cache, hash);
            if (!File.Exists(path)) return false;
            try
            {
                byte[] data = File.ReadAllBytes(path);
                if (data.Length < 8) return false;
                fixed (byte* p = data) glProgramBinary(id, BitConverter.ToInt32(data, 0), p + 4, data.Length - 4);
                int ok; glGetProgramiv(id, 0x8B82, &ok);
                glGetError();
                return ok != 0;
            }
            catch (IOException) { return false; }
        }

        private void ToCache(int id, string hash)
        {
            if (_cache == null) return;
            int size; glGetProgramiv(id, 0x8741, &size);
            if (size <= 0 || size > 8 << 20) return;
            var data = new byte[size + 4];
            int format, length;
            fixed (byte* p = data) { glGetProgramBinary(id, size, &length, &format, p + 4); *(int*)p = format; }
            if (glGetError() != 0 || length <= 0) return;
            try
            {
                string path = Path.Combine(_cache, hash), fresh = path + ".new";
                using (var f = File.Create(fresh)) f.Write(data, 0, length + 4);
                File.Move(fresh, path);
            }
            catch (IOException) { }
        }

        private void Reflect(Program p)
        {
            int blocks; glGetProgramiv(p.Id, 0x8A36, &blocks);
            var members = new List<Layout.Member>[blocks];
            var sizes = new int[blocks];
            var names = new string[blocks];
            var text = new byte[256];
            for (int i = 0; i < blocks; i++)
            {
                members[i] = new List<Layout.Member>();
                int length, size;
                fixed (byte* t = text) glGetActiveUniformBlockName(p.Id, i, text.Length, &length, t);
                names[i] = Encoding.ASCII.GetString(text, 0, length);
                glGetActiveUniformBlockiv(p.Id, i, 0x8A40, &size);
                sizes[i] = size;
                glUniformBlockBinding(p.Id, i, names[i] == "UnityPerDraw" ? Program.DrawSlot : names[i] == "UnityPerMaterial" ? Program.MaterialSlot : Program.GlobalSlot);
            }

            int uniforms; glGetProgramiv(p.Id, 0x8B86, &uniforms);
            var samplers = new List<string>();
            var cubes = new List<bool>();
            glUseProgram(p.Id);
            for (int i = 0; i < uniforms; i++)
            {
                int length, size, type;
                fixed (byte* t = text) glGetActiveUniform(p.Id, i, text.Length, &length, &size, &type, t);
                string name = Encoding.ASCII.GetString(text, 0, length);
                int block = Query(p.Id, i, 0x8A3A);
                if (block < 0)
                {
                    // SPIRV_Cross_Combined<texture>sampler<texture>
                    string texture = name.Replace("SPIRV_Cross_Combined", "");
                    int cut = texture.IndexOf("sampler", 1, StringComparison.Ordinal);
                    if (cut > 0) texture = texture.Substring(0, cut);
                    glUniform1i(glGetUniformLocation(p.Id, name), samplers.Count);
                    samplers.Add(texture);
                    cubes.Add(type == 0x8B60 || type == 0x8DC5);
                    continue;
                }
                string member = name.Substring(name.IndexOf('.') + 1);
                if (member.EndsWith("[0]")) member = member.Substring(0, member.Length - 3);
                bool matrix = type == 0x8B5C;
                members[block].Add(new Layout.Member
                {
                    Name = member, Offset = Query(p.Id, i, 0x8A3B), Matrix = matrix, RowMajor = Query(p.Id, i, 0x8A3E) != 0, Count = size,
                    Floats = type == Float ? 1 : type == 0x8B50 ? 2 : type == 0x8B51 ? 3 : 4, Stride = matrix ? Query(p.Id, i, 0x8A3D) : Query(p.Id, i, 0x8A3C)
                });
            }
            p.Samplers = samplers.ToArray();
            p.Cubes = cubes.ToArray();
            for (int i = 0; i < blocks; i++)
            {
                if (names[i] == "UnityPerDraw") p.PerDraw = true;
                else if (names[i] == "UnityPerMaterial") p.Material = Share(members[i], sizes[i]);
                else p.Global = Share(members[i], sizes[i]);
            }
        }

        private static int Query(int program, int uniform, int name) { int v; glGetActiveUniformsiv(program, 1, &uniform, name, &v); return v; }

        /// <summary>Blocks with the same members at the same places can share one buffer.</summary>
        private Layout Share(List<Layout.Member> members, int size)
        {
            members.Sort((a, b) => a.Offset.CompareTo(b.Offset));
            var s = new StringBuilder().Append(size);
            foreach (Layout.Member m in members) s.Append('|').Append(m.Name).Append('@').Append(m.Offset).Append('x').Append(m.Count).Append(m.RowMajor ? "r" : "");
            string signature = s.ToString();
            if (_layouts.TryGetValue(signature, out Layout l)) return l;
            return _layouts[signature] = new Layout { Signature = signature, Size = size, Members = members.ToArray() };
        }
    }

    internal static class StableHash
    {
        /// <summary>The same on every run, unlike string.GetHashCode.</summary>
        public static string GetHashCodeStable(this string s)
        {
            ulong h = 14695981039346656037;
            foreach (char c in s) { h ^= c; h *= 1099511628211; }
            return h.ToString("x16");
        }
    }
}
