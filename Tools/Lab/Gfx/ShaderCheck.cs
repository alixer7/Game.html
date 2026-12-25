using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Overcrest.Lab
{
    /// <summary>
    /// shaders PACKAGES : compiles every pass and variant of the project's shaders against the real include files of URP, for
    /// the graphics APIs of Android and of desktop editors. PACKAGES is a folder with com.unity.render-pipelines.core and
    /// .universal in it. Also checks what glslang tolerates but Unity does not: interpolators that are never written, and
    /// material constants that differ between passes, which would take a shader off the SRP Batcher.
    /// </summary>
    public static class ShaderCheck
    {
        /// <summary>
        /// glslang cannot tell half from float in overloads. In the preprocessed source, functions that differ from an
        /// earlier one in nothing but precision are dropped; everything else stays as shipped.
        /// </summary>
        static string Overloads(string s)
        {
            var o = new StringBuilder(s.Length); var seen = new HashSet<string>(); int at = 0, depth = 0, last = 0, stmt = 0; string head = "";
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i]; if (c == '#' && depth == 0) { while (i < s.Length && s[i] != '\n') i++; stmt = i + 1; continue; }
                if (c == '{') { if (depth++ == 0) { head = s.Substring(stmt, i - stmt); last = stmt; } }
                else if (c == '}' && --depth == 0)
                {
                    var m = Regex.Match(head, "([\\w<>, ]+?)\\s+(\\w+)\\s*\\(([^{]*)\\)[^)]*$", RegexOptions.Singleline);
                    if (m.Success && !Regex.IsMatch(head, "^\\s*(struct|cbuffer)\\b")) { string sig = m.Groups[2].Value + "(" + string.Join(",", m.Groups[3].Value.Split(',').Select(q => Regex.Replace(Regex.Replace(q.Trim(), "\\b(const|inout|out|in|uniform)\\b", "").Trim().Split(new[] { ' ', '\t', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "", "min16float|half|real", "float"))) + ")"; if (!seen.Add(sig)) { o.Append(s, at, last - at); at = i + 1; } } stmt = i + 1;
                }
                else if (c == ';' && depth == 0) stmt = i + 1;
            }
            o.Append(s, at, s.Length - at); return o.ToString();
        }

        /// <summary>Every field of the vertex output has to be set, or the Direct3D compiler refuses the shader.</summary>
        static void Interpolators(string flat, string entry)
        {
            var f = Regex.Match(flat, "(\\w+)\\s+" + entry + "\\s*\\(([^)]*)\\)\\s*\\{"); if (!f.Success) return; string type = f.Groups[1].Value; var st = Regex.Match(flat, "struct\\s+" + type + "\\s*\\{(.*?)\\}", RegexOptions.Singleline); if (!st.Success) return; int open = f.Index + f.Length - 1, d = 0, end = open; for (; end < flat.Length; end++) { if (flat[end] == '{') d++; else if (flat[end] == '}' && --d == 0) break; } string body = flat.Substring(open, end - open); var v = Regex.Match(body, "\\b" + type + "\\s+(\\w+)"); if (!v.Success) return; if (Regex.IsMatch(body, v.Groups[1].Value + "\\s*=\\s*\\(\\s*" + type + "\\s*\\)\\s*0")) return;
            foreach (Match m in Regex.Matches(st.Groups[1].Value, "(\\w+)\\s*:\\s*\\w+")) if (!Regex.IsMatch(body, "\\b" + v.Groups[1].Value + "\\." + m.Groups[1].Value + "\\b(\\.\\w+)?(\\s*=[^=]|\\s*[,)])")) throw new Exception($"ERROR: {type}.{m.Groups[1].Value} is never written in {entry}");
        }

        public static int Run(string[] a)
        {
            string dir = Path.Combine(Shots.Root(), "Assets/Overcrest/Resources/Shaders"), tmp = Path.Combine(Path.GetTempPath(), "overcrest-shaders-" + Environment.ProcessId); string root = Path.GetFullPath(Path.Combine(a[0], "..")); Directory.CreateDirectory(tmp); var jobs = new List<(string name, string code, string stage, string entry)>();
            foreach (string f in Directory.GetFiles(dir, "*.shader").OrderBy(x => x))
            {
                string src = File.ReadAllText(f), shared = string.Concat(Regex.Matches(src, "HLSLINCLUDE(.*?)ENDHLSL", RegexOptions.Singleline).Select(m => m.Groups[1].Value)); if (Regex.IsMatch(src, "\\bfallback\\b", RegexOptions.IgnoreCase)) Console.WriteLine(Path.GetFileName(f) + " has a fallback");
                foreach (Match m in Regex.Matches(src, "HLSLPROGRAM(.*?)ENDHLSL", RegexOptions.Singleline))
                {
                    string hl = m.Groups[1].Value, ve = Regex.Match(hl, "#pragma\\s+vertex\\s+(\\w+)").Groups[1].Value, fe = Regex.Match(hl, "#pragma\\s+fragment\\s+(\\w+)").Groups[1].Value, target = Regex.Match(hl, "#pragma\\s+target\\s+([\\d.]+)").Groups[1].Value.Replace(".", ""); if (target == "") target = "25";
                    var sets = new List<List<string>> { new List<string>() };
                    foreach (Match k in Regex.Matches(hl, "#pragma\\s+multi_compile\\w*\\s+(.*)")) { var opt = k.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries); sets = sets.SelectMany(s => opt.Select(o => o.All(c => c == '_') ? s : s.Append(o).ToList())).ToList(); }
                    // soft shadow qualities multiply everything, one of them is enough
                    sets = sets.Where(s => !s.Contains("_SHADOWS_SOFT_LOW") && !s.Contains("_SHADOWS_SOFT_MEDIUM") && !s.Contains("_SHADOWS_SOFT_HIGH")).ToList(); string body = Regex.Replace(shared + "\n" + hl, "^\\s*#pragma\\s+(vertex|fragment|target|multi_compile|shader_feature|exclude|only|prefer|skip|require|instancing|editor_sync).*$", "", RegexOptions.Multiline);
                    int most = sets.Max(q => q.Count); foreach (string api in new[] { "VULKAN", "GLES3", "D3D11", "METAL" }) foreach (var s in sets) foreach (bool vert in new[] { true, false })
                    {
                        if (api != "VULKAN" && (s.Count < most || s.Contains("_MAIN_LIGHT_SHADOWS") || s.Contains("_MAIN_LIGHT_SHADOWS_SCREEN"))) continue;
                        var sb = new StringBuilder($"#define SHADER_API_{api} 1\n#define UNITY_VERSION 60000023\n#define SHADER_TARGET {target}\n#define UNITY_COMPILER_HLSLCC 1\n#define SHADER_STAGE_{(vert ? "VERTEX" : "FRAGMENT")} 1\n#define UNITY_NO_DXT5nm 1\n#define UNITY_ENABLE_REFLECTION_BUFFERS 1\n#define UNITY_FRAMEBUFFER_FETCH_AVAILABLE 1\n#define UNITY_HARDWARE_TIER1 1\n#define INTRINSIC_WAVEREADFIRSTLANE 1\n"); foreach (string k in s) sb.Append($"#define {k} 1\n"); sb.Append(body);
                        jobs.Add(($"{Path.GetFileName(f)} {ve}/{fe} {api} {(vert ? "vertex" : "fragment")} {string.Join(" ", s)}", sb.ToString(), vert ? "vert" : "frag", vert ? ve : fe));
                    }
                }
            }
            int bad = 0, n = 0; var buffers = new Dictionary<string, string>(); var seen = new HashSet<string>(); object gate = new object();
            Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = 3 }, j =>
            {
                int id; lock (gate) id = n++; string hl = Path.Combine(tmp, id + ".hlsl"), spv = Path.Combine(tmp, id + ".spv"); File.WriteAllText(hl, j.code); string err = null;
                try { string flat = Overloads(Images.Shell("glslangValidator", $"-D -E -S {j.stage} \"-I{dir}\" \"-I{root}\" \"{hl}\"")); File.WriteAllText(hl, flat); string shader = j.name.Split(' ')[0]; if (j.stage == "vert") Interpolators(flat, j.entry); var cb = Regex.Match(flat, "cbuffer\\s+UnityPerMaterial\\s*\\{(.*?)\\}", RegexOptions.Singleline); string props = cb.Success ? Regex.Replace(cb.Groups[1].Value, "\\s+", " ").Trim() : "none"; lock (gate) { if (!buffers.TryGetValue(shader, out string first)) buffers[shader] = props; else if (first != props) throw new Exception("ERROR: UnityPerMaterial differs between passes: [" + first + "] and [" + props + "]"); } Images.Shell("glslangValidator", $"-D -V -S {j.stage} -e {j.entry} --source-entrypoint {j.entry} \"-I{dir}\" \"-I{root}\" --auto-map-bindings --auto-map-locations -o \"{spv}\" \"{hl}\""); } catch (Exception e) { err = string.Join("\n   ", e.Message.Split('\n').Where(l => l.Contains("ERROR") || l.Contains("error")).Take(4)); }
                if (err != null) lock (gate) { bad++; if (seen.Count < 14 && seen.Add(Regex.Replace(err, "/\\d+\\.hlsl", ""))) Console.WriteLine(j.name + "\n   " + err); } File.Delete(hl); if (File.Exists(spv)) File.Delete(spv);
            });
            Directory.Delete(tmp, true); Console.WriteLine($"{n} shader stages compiled against URP, {bad} failed"); return bad == 0 ? 0 : 1;
        }
    }
}
