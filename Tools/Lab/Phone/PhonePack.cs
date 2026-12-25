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
            for (int i = 0; i < 6; i++)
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

        /// <summary>phonepack : fills Tools/Phone/Assets</summary>
        public static int Run(string[] a)
        {
            string root = Shots.Root(), res = Path.Combine(root, "Assets/Overcrest/Resources"), dst = Path.Combine(root, "Tools/Phone/Assets"); Directory.CreateDirectory(dst);
            var bank = new ShaderBank(Path.Combine(res, "Shaders"), Path.Combine(root, "Tools/Lab/Shim")) { Defines = "#define OC_PHONE 1\n" }; var seen = new HashSet<string>(); var body = new MemoryStream(); var w = new BinaryWriter(body); int n = 0; long text = 0;
            foreach (var (shader, pass, keywords) in Uses())
            {
                string kw = string.Join(" ", keywords.Where(k => !string.IsNullOrEmpty(k)).OrderBy(k => k, StringComparer.Ordinal)), key = ProgramBank.Key(shader, pass, kw); if (!seen.Add(key)) continue;
                Prog p = bank.Source(shader, pass, keywords.Where(k => !string.IsNullOrEmpty(k)).ToArray(), out string vs, out string fs); if (p == null) { Console.WriteLine("no pass " + key); continue; }
                byte[] v = Encoding.ASCII.GetBytes(Slots(vs)), f = Encoding.ASCII.GetBytes(fs);
                w.Write(key); w.Write(p.Cull); w.Write(p.ZWrite); w.Write(p.ZFunc); w.Write(p.Blend); w.Write(p.Src); w.Write(p.Dst); w.Write(p.SrcA); w.Write(p.DstA); w.Write(p.Queue); w.Write(p.OffsetF); w.Write(p.OffsetU); w.Write(p.A2C);
                w.Write((Encoding.ASCII.GetString(v) + Encoding.ASCII.GetString(f)).GetHashCodeStable()); w.Write(v.Length); w.Write(v); w.Write(f.Length); w.Write(f); n++; text += v.Length + f.Length;
            }
            w.Flush(); byte[] all = body.ToArray(); using (var o = new BinaryWriter(File.Create(Path.Combine(dst, "shaders.bin")))) { o.Write(Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(all)).Substring(0, 12)); o.Write(n); o.Write(all); }
            int files = 0; long bytes = 0; foreach (string dir in new[] { "Ghosts", "Models", "Sky", "UI", "Light", "Audio" }) { string from = Path.Combine(res, dir); if (!Directory.Exists(from)) continue; foreach (string f in Directory.GetFiles(from)) { string ext = Path.GetExtension(f); if (ext != ".bytes" && ext != ".txt") continue; string to = Path.Combine(dst, dir, Path.GetFileName(f)); Directory.CreateDirectory(Path.GetDirectoryName(to)); File.Copy(f, to, true); files++; bytes += new FileInfo(f).Length; } }
            Console.WriteLine($"{n} shader programs, {text / 1024} KB; {files} files, {bytes / 1048576.0:0.0} MB"); return 0;
        }
    }
}
