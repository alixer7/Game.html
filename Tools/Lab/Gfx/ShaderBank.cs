using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Overcrest.Lab
{
    /// <summary>One pass of a Unity shader compiled for this machine.</summary>
    public sealed unsafe class Prog
    {
        public int Id; public string Name;
        public sealed class Member { public string Name; public int Block, Offset, Type, Size, ArrayStride, MatStride, RowMajor; }
        public Member[] Members; public int Blocks; public int[] BlockSize; public int[] BlockBuf; public byte[][] BlockData;
        public readonly List<(string name, int unit, bool cube)> Samplers = new List<(string, int, bool)>();
        public readonly Dictionary<string, int> Attr = new Dictionary<string, int>();
        // render state
        public int Cull = 1; public bool ZWrite = true; public int ZFunc = 0x203; public bool Blend; public int Src = 1, Dst = 0, SrcA = 1, DstA = 0; public int Queue = 2000; public float OffsetF, OffsetU; public bool A2C;
    }

    /// <summary>Reads the project's .shader files, translates their HLSL with glslang and SPIRV-Cross and links it for GLES.</summary>
    public sealed unsafe class ShaderBank
    {
        readonly string _dir, _shim, _cache; readonly Dictionary<string, Prog> _progs = new Dictionary<string, Prog>(); readonly Dictionary<string, string> _files = new Dictionary<string, string>();
        readonly string _incHash;

        /// <summary>Extra definitions in front of every shader, e.g. for the phone player.</summary>
        public string Defines = "";

        public ShaderBank(string shaderDir, string shimDir)
        {
            _dir = shaderDir; _shim = shimDir; _cache = Path.Combine(Images.Cache, "glsl"); Directory.CreateDirectory(_cache);
            var sb = new StringBuilder();
            foreach (var f in Directory.GetFiles(_dir, "*.hlsl", SearchOption.AllDirectories).Concat(Directory.GetFiles(_shim, "*.hlsl", SearchOption.AllDirectories)).OrderBy(x => x)) sb.Append(File.ReadAllText(f));
            _incHash = Hash(sb.ToString());
            foreach (var f in Directory.GetFiles(_dir, "*.shader", SearchOption.AllDirectories))
            {
                var m = Regex.Match(File.ReadAllText(f), "Shader\\s+\"([^\"]+)\""); if (m.Success) _files[m.Groups[1].Value] = f;
            }
        }

        static string Hash(string s) => Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(s))).Substring(0, 20);
        public IEnumerable<string> Names => _files.Keys;

        /// <summary>Compiles the pass with the given LightMode tag (or name) and keywords. Returns null if the shader has no such pass.</summary>
        public Prog Get(string shader, string pass, params string[] keywords)
        {
            string kw = string.Join(" ", keywords.Where(k => !string.IsNullOrEmpty(k)).OrderBy(k => k)), key = shader + "|" + pass + "|" + kw;
            if (_progs.TryGetValue(key, out var p)) return p;
            if (!_files.TryGetValue(shader, out var file)) throw new Exception("no shader named " + shader);
            p = Build(file, shader, pass, keywords.Where(k => !string.IsNullOrEmpty(k)).ToArray());
            _progs[key] = p; return p;
        }

        static string Block(string s, int open, out int end)
        {
            int d = 0; for (int i = open; i < s.Length; i++) { if (s[i] == '{') d++; else if (s[i] == '}' && --d == 0) { end = i; return s.Substring(open + 1, i - open - 1); } }
            throw new Exception("unbalanced braces");
        }

        Prog Build(string file, string shader, string pass, string[] keywords)
        {
            var p = Source(shader, pass, keywords, out string vs, out string fs); if (p == null) return null;
            p.Id = Gl.Link(Gl.Compile(0x8B31, vs, file + " vertex"), Gl.Compile(0x8B30, fs, file + " fragment"), file); Reflect(p, vs); return p;
        }

        /// <summary>Gives every single operation its own variable, so that its precision can be studied.</summary>
        public bool Steps;

        /// <summary>Treat "half" as Unity does, for shaders that really run with 16 bits.</summary>
        public bool Halves;
        public int Raised, Marked;

        /// <summary>The pass as GLSL ES and its render state, without using a graphics driver.</summary>
        public Prog Source(string shader, string pass, string[] keywords, out string vs, out string fs)
        {
            string file = _files[shader]; vs = fs = null;
            string src = File.ReadAllText(file);
            string inc = ""; foreach (Match m in Regex.Matches(src, "HLSLINCLUDE(.*?)ENDHLSL", RegexOptions.Singleline)) inc += m.Groups[1].Value;
            string nohl = Regex.Replace(src, "HLSLINCLUDE.*?ENDHLSL", "", RegexOptions.Singleline);
            int at = 0; string found = null;
            string sub = nohl;
            while (true)
            {
                var m = Regex.Match(sub.Substring(at), "\\bPass\\s*\\{"); if (!m.Success) break;
                int open = at + m.Index + m.Length - 1; string body = Block(sub, open, out int end); at = end + 1;
                var tag = Regex.Match(body, "\"LightMode\"\\s*=\\s*\"([^\"]+)\""); var nm = Regex.Match(body, "Name\\s+\"([^\"]+)\"");
                if ((tag.Success && tag.Groups[1].Value == pass) || (nm.Success && nm.Groups[1].Value == pass)) { found = body; break; }
            }
            if (found == null) return null;
            var hl = Regex.Match(found, "HLSLPROGRAM(.*?)ENDHLSL", RegexOptions.Singleline).Groups[1].Value;
            string state = Regex.Replace(found, "HLSLPROGRAM.*?ENDHLSL", "", RegexOptions.Singleline);
            string outer = Regex.Replace(nohl, "\\bPass\\s*\\{.*", "", RegexOptions.Singleline);
            string ve = Regex.Match(hl, "#pragma\\s+vertex\\s+(\\w+)").Groups[1].Value, fe = Regex.Match(hl, "#pragma\\s+fragment\\s+(\\w+)").Groups[1].Value;
            string code = string.Join("", keywords.Select(k => "#define " + k + " 1\n")) + Defines + "#define SHADER_API_GLES3 1\n" + Regex.Replace(inc + "\n" + hl, "^\\s*#pragma\\s+(vertex|fragment|target|multi_compile|shader_feature|exclude|only|prefer|skip|require|instancing).*$", "", RegexOptions.Multiline);
            string id = Hash(code + _incHash + ve + fe + (Steps ? "steps" : "") + (Halves ? "halves3" : ""));
            vs = Translate(code, id, "vert", ve, file); fs = Translate(code, id, "frag", fe, file);
            // Each stage numbers its uniform blocks on its own, so drop the numbers and let the linker match them by name.
            vs = Regex.Replace(vs, "layout\\(binding = \\d+, std140", "layout(std140"); fs = Regex.Replace(fs, "layout\\(binding = \\d+, std140", "layout(std140");
            var p = new Prog { Name = shader + "/" + pass };
            State(p, outer); State(p, state);
            return p;
        }

        static void State(Prog p, string s)
        {
            s = Regex.Replace(s, "//.*", ""); s = Regex.Replace(s, "Properties\\s*\\{.*?\\n\\s*\\}", "", RegexOptions.Singleline);
            var q = Regex.Match(s, "\"Queue\"\\s*=\\s*\"(\\w+)([+-]\\d+)?\""); if (q.Success) p.Queue = (q.Groups[1].Value switch { "Background" => 1000, "Geometry" => 2000, "AlphaTest" => 2450, "Transparent" => 3000, "Overlay" => 4000, _ => 2000 }) + (q.Groups[2].Success ? int.Parse(q.Groups[2].Value) : 0);
            var m = Regex.Match(s, "\\bCull\\s+(\\w+)"); if (m.Success) p.Cull = m.Groups[1].Value switch { "Off" => 0, "Back" => 1, "Front" => 2, _ => 1 };
            m = Regex.Match(s, "\\bAlphaToMask\\s+(\\w+)"); if (m.Success) p.A2C = m.Groups[1].Value == "On";
            m = Regex.Match(s, "\\bZWrite\\s+(\\w+)"); if (m.Success) p.ZWrite = m.Groups[1].Value == "On";
            m = Regex.Match(s, "\\bZTest\\s+(\\w+)"); if (m.Success) p.ZFunc = m.Groups[1].Value switch { "Always" => 0x207, "Less" => 0x201, "Equal" => 0x202, _ => 0x203 };
            m = Regex.Match(s, "\\bOffset\\s+(-?[\\d.]+)\\s*,\\s*(-?[\\d.]+)"); if (m.Success) { p.OffsetF = float.Parse(m.Groups[1].Value); p.OffsetU = float.Parse(m.Groups[2].Value); }
            m = Regex.Match(s, "\\bBlend\\s+(\\w+)\\s+(\\w+)(\\s*,\\s*(\\w+)\\s+(\\w+))?");
            if (m.Success) { p.Blend = true; p.Src = Fac(m.Groups[1].Value); p.Dst = Fac(m.Groups[2].Value); p.SrcA = m.Groups[4].Success ? Fac(m.Groups[4].Value) : p.Src; p.DstA = m.Groups[5].Success ? Fac(m.Groups[5].Value) : p.Dst; }
        }
        static int Fac(string s) => s switch { "Zero" => 0, "One" => 1, "SrcColor" => 0x300, "OneMinusSrcColor" => 0x301, "SrcAlpha" => 0x302, "OneMinusSrcAlpha" => 0x303, "DstAlpha" => 0x304, "OneMinusDstAlpha" => 0x305, "DstColor" => 0x306, "OneMinusDstColor" => 0x307, _ => throw new Exception("blend factor " + s) };

        string Translate(string code, string id, string stage, string entry, string file)
        {
            string glsl = Path.Combine(_cache, id + "." + stage + ".glsl"); if (File.Exists(glsl)) return File.ReadAllText(glsl);
            string own = id + "." + stage + "." + Environment.ProcessId; string hl = Path.Combine(_cache, own + ".hlsl"), spv = Path.Combine(_cache, own + ".spv"); File.WriteAllText(hl, code); // several renders may run at once
            try { Images.Shell("glslangValidator", $"-D -V {(Halves ? "-Od " : "")}-S {stage} -e {entry} --source-entrypoint {entry} \"-I{_dir}\" \"-I{_shim}\" --auto-map-bindings --auto-map-locations -o \"{spv}\" \"{hl}\""); }
            catch (Exception e) { throw new Exception(Path.GetFileName(file) + " " + stage + ":\n" + string.Join("\n", e.Message.Split('\n').Where(l => l.Contains("ERROR") || l.Contains("error")).Take(12))); }
            if (Halves)
            {
                var names = new HashSet<string>(Directory.GetFiles(_dir, "*.hlsl").Select(File.ReadAllText).Append(code).SelectMany(t => Regex.Matches(t, "\\bhalf[234]?\\s+(_\\w+)\\s*;").Select(m => m.Groups[1].Value)));
                var fix = new Precision(); File.WriteAllBytes(spv, fix.Fix(File.ReadAllBytes(spv), names)); Raised += fix.Raised; Marked += fix.Marked;
                Images.Shell("spirv-opt", $"--legalize-hlsl \"{spv}\" -o \"{spv}\"");
            }
            string outp = Images.Shell("spirv-cross", $"\"{spv}\" --es --version 310{(Steps ? " --force-temporary" : "")}"); File.WriteAllText(glsl + "." + Environment.ProcessId, outp); File.Move(glsl + "." + Environment.ProcessId, glsl, true); File.Delete(hl); File.Delete(spv); return outp;
        }

        void Reflect(Prog p, string vs)
        {
            Gl.glGetProgramiv(p.Id, 0x8A36, out int nb); p.Blocks = nb; p.BlockSize = new int[nb]; p.BlockBuf = new int[nb]; p.BlockData = new byte[nb][];
            for (int i = 0; i < nb; i++) { Gl.glGetActiveUniformBlockiv(p.Id, i, 0x8A40, out p.BlockSize[i]); Gl.glUniformBlockBinding(p.Id, i, i); Gl.glGenBuffers(1, out p.BlockBuf[i]); p.BlockData[i] = new byte[p.BlockSize[i]]; }
            Gl.glGetProgramiv(p.Id, 0x8B86, out int nu); var list = new List<Prog.Member>(); var buf = new byte[256]; int unit = 0;
            Gl.glUseProgram(p.Id);
            for (int i = 0; i < nu; i++)
            {
                Gl.glGetActiveUniform(p.Id, i, 256, out int len, out int size, out int type, buf); string name = Encoding.ASCII.GetString(buf, 0, len);
                int Q(int pn) { var v = new int[1]; Gl.glGetActiveUniformsiv(p.Id, 1, new[] { i }, pn, v); return v[0]; }
                int block = Q(0x8A3A);
                if (block < 0)
                {
                    bool cube = type == 0x8B60 || type == 0x8DC5; string tex = name.Replace("SPIRV_Cross_Combined", ""); int cut = tex.IndexOf("sampler", 1, StringComparison.Ordinal); if (cut > 0) tex = tex.Substring(0, cut);
                    Gl.glUniform1i(Gl.glGetUniformLocation(p.Id, name), unit); p.Samplers.Add((tex, unit++, cube)); continue;
                }
                string mn = name.Substring(name.IndexOf('.') + 1); if (mn.EndsWith("[0]")) mn = mn.Substring(0, mn.Length - 3);
                list.Add(new Prog.Member { Name = mn, Block = block, Offset = Q(0x8A3B), Type = type, Size = size, ArrayStride = Q(0x8A3C), MatStride = Q(0x8A3D), RowMajor = Q(0x8A3E) });
            }
            p.Members = list.ToArray();
            foreach (Match m in Regex.Matches(vs, "layout\\(location = (\\d+)\\) in (?:highp |mediump )?\\w+ (\\w+);")) p.Attr[Regex.Replace(m.Groups[2].Value, "^[a-zA-Z]+_", "")] = int.Parse(m.Groups[1].Value);
        }
    }
}
