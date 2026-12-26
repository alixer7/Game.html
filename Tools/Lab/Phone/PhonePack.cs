using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Overcrest.Core;
using Overcrest.Phone;

namespace Overcrest.Lab
{
    /// <summary>Collects what the phone player ships with: translated shaders and the raw files of the game. Textures come from Tools/Assets/phone.py.</summary>
    public static class PhonePack
    {
        /// <summary>Every shader pass and variant that any track, car or screen can ask for.</summary>
        private static IEnumerable<(string shader, string pass, string[] keywords)> Uses()
        {
            var defs = new List<MaterialDef> { new MaterialDef("Sky", "Overcrest/Sky"), new MaterialDef("Interface", "Overcrest/Ui"), CarLook.FxMaterial(), CarLook.MarkMaterial() };
            for (int i = 0; i < Theme.Names.Length; i++)
            {
                Theme theme = Theme.Get(i);
                foreach (Mat m in Enum.GetValues<Mat>()) { MaterialDef d; try { d = theme.Material(m); } catch (Exception) { continue; } if (d != null) defs.Add(d); }
                foreach (CarLook look in CarLook.All) defs.AddRange(look.Materials(theme.Env).Values);
            }
            defs.AddRange(CarLook.All.Select(l => l.GhostMaterial()));
            foreach (MaterialDef d in defs)
            {
                yield return (d.Shader, d.Shader == "Overcrest/Ui" ? "Default" : "UniversalForward", d.Keywords);
                if (d.Transparent) continue;
                yield return (d.Shader, "UniversalForward", d.Keywords.Append("_MAIN_LIGHT_SHADOWS_CASCADE").ToArray());
                if (d.CastShadows) yield return (d.Shader, "ShadowCaster", d.Keywords);
            }
        }

        /// <summary>Gives every vertex stream the place that the player's meshes use for it.</summary>
        private static string Slots(string glsl)
        {
            return Regex.Replace(glsl, "layout\\(location = \\d+\\) in ((?:highp |mediump |lowp )?\\w+ (?:[a-zA-Z]+_)?(\\w+);)", m =>
            {
                int slot = Renderer.AttributeSlot(m.Groups[2].Value); if (slot < 0) throw new Exception("unknown vertex stream " + m.Value); return $"layout(location = {slot}) in {m.Groups[1].Value}";
            });
        }

        /// <summary>
        /// Matrices are stored column by column, the layout every driver is tested with, and turned over where they are read.
        /// Several phone drivers have mixed up the other layout in the past, which shows as an empty or a torn picture.
        /// </summary>
        private static string Columns(string glsl)
        {
            const string Helper = "spvWorkaroundRowMajor"; string s = glsl.Replace("layout(row_major) ", "");
            s = Regex.Replace(s, "(\\b" + Helper + "\\w*\\((?:highp |mediump |lowp )?mat\\d\\w* wrap\\)\\s*\\{\\s*return )wrap;", "$1transpose(wrap);");
            foreach (Match m in Regex.Matches(glsl, "layout\\(row_major\\) (?:highp |mediump |lowp )?mat\\d\\w* (\\w+);"))
                foreach (Match use in Regex.Matches(s, "(\\w+\\()\\w+\\." + m.Groups[1].Value + "\\b|\\w+\\." + m.Groups[1].Value + "\\b"))
                    if (!use.Groups[1].Value.StartsWith(Helper)) throw new Exception("matrix read directly: " + use.Value);
            return s;
        }

        /// <summary>
        /// Phone chips compute everything that is marked "mediump" with 16 bits; computers use 32 and hide the mistakes that come
        /// from it. This rounds the result of every such operation to 16 bits, so that the lab shows what a phone would.
        /// </summary>
        private static string Half(string glsl)
        {
            const string Type = "(?:float|vec[234])"; string s = glsl;
            if (s.Contains("precision mediump float;")) s = Regex.Replace(s, "^(\\s*(?:layout\\([^)]*\\) )?(?:flat )?(?:in |out )?)(" + Type + " \\w+(?: =.*)?;)$", "$1mediump $2", RegexOptions.Multiline);
            var names = new HashSet<string>(Regex.Matches(s, "\\bmediump " + Type + " (\\w+)").Select(m => m.Groups[1].Value));

            // what arrives from the vertex stage
            var arrivals = new StringBuilder();
            s = Regex.Replace(s, "(layout\\(location = \\d+\\) (?:flat )?in )mediump (" + Type + ") (\\w+);", m =>
            {
                string name = m.Groups[3].Value; if (!glsl.Contains("precision mediump float")) return m.Value;
                arrivals.Append("    " + name + " = hq(" + name + "_in);\n"); return m.Groups[1].Value + m.Groups[2].Value + " " + name + "_in;\n" + m.Groups[2].Value + " " + name + ";";
            });
            s = Regex.Replace(s, "void main\\(\\)\\s*\\{\\n", m => m.Value + arrivals);

            // what comes out of a uniform block
            foreach (Match block in Regex.Matches(s, "layout\\(std140\\) uniform \\w+\\s*\\{(.*?)\\} (\\w+);", RegexOptions.Singleline))
                foreach (Match member in Regex.Matches(block.Groups[1].Value, "mediump " + Type + " (\\w+);"))
                    s = Regex.Replace(s, "\\b" + block.Groups[2].Value + "\\." + member.Groups[1].Value + "\\b", "hq($0)");

            // every result
            s = Regex.Replace(s, "^(\\s*)(mediump " + Type + " \\w+) = (.*);$", "$1$2 = hq($3);", RegexOptions.Multiline);
            s = Regex.Replace(s, "^(\\s*)(\\w+)((?:\\.\\w+)?) = (.*);$", m => names.Contains(m.Groups[2].Value) && !m.Groups[4].Value.StartsWith("hq(") ? m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value + " = hq(" + m.Groups[4].Value + ");" : m.Value, RegexOptions.Multiline);
            const string Tools = "highp float hq(highp float x) { return unpackHalf2x16(packHalf2x16(vec2(x, 0.0))).x; }\nhighp vec2 hq(highp vec2 x) { return unpackHalf2x16(packHalf2x16(x)); }\n"
                + "highp vec3 hq(highp vec3 x) { return vec3(hq(x.xy), hq(x.z)); }\nhighp vec4 hq(highp vec4 x) { return vec4(hq(x.xy), hq(x.zw)); }\n";
            int at = s.IndexOf("layout(", StringComparison.Ordinal);
            return s.Insert(at, Tools);
        }

        /// <summary>phonepack [half file] : fills Tools/Phone/Assets, or writes only the shaders, with 16 bit rounding, to a file for OC_SHADERS</summary>
        public static int Run(string[] a)
        {
            bool half = a.Length > 1 && a[0] == "half";
            string root = Shots.Root(), res = Path.Combine(root, "Assets/Overcrest/Resources"), dst = Path.Combine(root, "Tools/Phone/Assets"); Directory.CreateDirectory(dst);
            var bank = new ShaderBank(Path.Combine(res, "Shaders"), Path.Combine(root, "Tools/Lab/Shim")) { Defines = "#define OC_PHONE 1\n", Steps = half, Halves = true }; var seen = new HashSet<string>(); var body = new MemoryStream(); var w = new BinaryWriter(body); int n = 0; long text = 0;
            foreach (var (shader, pass, keywords) in Uses())
            {
                string kw = string.Join(" ", keywords.Where(k => !string.IsNullOrEmpty(k)).OrderBy(k => k, StringComparer.Ordinal)), key = ProgramBank.Key(shader, pass, kw); if (!seen.Add(key)) continue;
                Prog p = bank.Source(shader, pass, keywords.Where(k => !string.IsNullOrEmpty(k)).ToArray(), out string vs, out string fs); if (p == null) { Console.WriteLine("no pass " + key); continue; }
                vs = Columns(Slots(vs)); fs = Columns(fs); if (half) { vs = Half(vs); fs = Half(fs); }
                byte[] v = Encoding.ASCII.GetBytes(vs), f = Encoding.ASCII.GetBytes(fs);
                w.Write(key); w.Write(p.Cull); w.Write(p.ZWrite); w.Write(p.ZFunc); w.Write(p.Blend); w.Write(p.Src); w.Write(p.Dst); w.Write(p.SrcA); w.Write(p.DstA); w.Write(p.Queue); w.Write(p.OffsetF); w.Write(p.OffsetU); w.Write(p.A2C);
                w.Write((Encoding.ASCII.GetString(v) + Encoding.ASCII.GetString(f)).GetHashCodeStable()); w.Write(v.Length); w.Write(v); w.Write(f.Length); w.Write(f); n++; text += v.Length + f.Length;
            }
            w.Flush(); byte[] all = body.ToArray(); using (var o = new BinaryWriter(File.Create(half ? a[1] : Path.Combine(dst, "shaders.bin")))) { o.Write(Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(all)).Substring(0, 12)); o.Write(n); o.Write(all); }
            if (half) { Console.WriteLine(n + " shader programs with 16 bit rounding, " + text / 1024 + " KB"); return 0; }
            int files = 0; long bytes = 0; foreach (string dir in new[] { "Ghosts", "Models", "Sky", "UI", "Light" }) { string from = Path.Combine(res, dir); if (!Directory.Exists(from)) continue; foreach (string f in Directory.GetFiles(from)) { string ext = Path.GetExtension(f); if (ext != ".bytes" && ext != ".txt") continue; string to = Path.Combine(dst, dir, Path.GetFileName(f)); Directory.CreateDirectory(Path.GetDirectoryName(to)); File.Copy(f, to, true); files++; bytes += new FileInfo(f).Length; } }
            // Textures are converted by a script of their own; a forgotten one would only be noticed as a white wall on the phone.
            string late = ""; foreach (string dir in new[] { "Textures", "UI", "Sky" }) foreach (string f in Directory.GetFiles(Path.Combine(res, dir))) { string ext = Path.GetExtension(f); if (ext != ".png" && ext != ".jpg") continue; string to = Path.Combine(dst, "tex", Path.GetFileNameWithoutExtension(f) + ".tex"); if (!File.Exists(to) || File.GetLastWriteTimeUtc(to) < File.GetLastWriteTimeUtc(f)) late += " " + Path.GetFileNameWithoutExtension(f); }
            if (late != "") { Console.WriteLine("TEXTURES MISSING OR OUT OF DATE:" + late + "\n  run python3 Tools/Assets/phone.py Assets/Overcrest/Resources Tools/Phone/Assets/tex"); return 1; }
            Console.WriteLine($"{n} shader programs, {text / 1024} KB; {files} files, {bytes / 1048576.0:0.0} MB; {Sounds(Path.Combine(res, "Audio"), Path.Combine(dst, "Audio")) / 1048576.0:0.0} MB of sound"); return 0;
        }

        /// <summary>Short sounds stay as they are; places and music are packed to a quarter and unpacked while they play.</summary>
        private static long Sounds(string from, string to)
        {
            const int Block = 1024; Directory.CreateDirectory(to); long total = 0;
            foreach (string f in Directory.GetFiles(from))
            {
                string ext = Path.GetExtension(f), wav = f; if (ext != ".wav" && ext != ".ogg") continue; bool song = ext == ".ogg";
                if (song) { wav = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".wav"); Images.Shell("ffmpeg", $"-y -v error -i \"{f}\" -c:a pcm_s16le \"{wav}\""); }
                short[] x = Audio.SoundFiles.ReadWav(File.ReadAllBytes(wav), out int channels, out int rate); if (song) File.Delete(wav);
                var clip = new Clip { Rate = rate, Channels = channels, Frames = x.Length / channels, Samples = x };
                if (song)
                {
                    // Whole blocks only: the few samples too many or too few are taken from the pitch, a change nobody can hear.
                    int blocks = (int)Math.Round(clip.Frames / (double)Block), frames = blocks * Block; var y = new short[frames * channels];
                    for (int i = 0; i < frames; i++) { double at = i * (double)clip.Frames / frames; int a = (int)at; double u = at - a; for (int c = 0; c < channels; c++) { double p = x[a * channels + c], q = x[(a + 1) % clip.Frames * channels + c]; y[i * channels + c] = (short)Math.Round(p + (q - p) * u); } }
                    clip.Samples = y; clip.Frames = frames; clip = clip.Pack(Block);
                }
                byte[] file = clip.Write(); File.WriteAllBytes(Path.Combine(to, Path.GetFileNameWithoutExtension(f) + ".snd"), file); total += file.Length;
            }
            return total;
        }
    }
}
