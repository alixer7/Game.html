using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace Overcrest.Lab
{
    public sealed class Image { public int W, H; public byte[] Rgba; }

    public static class Images
    {
        public static string Cache => Path.Combine(Path.GetTempPath(), "overcrest-cache");

        /// <summary>Decodes any common image through ffmpeg and caches the raw pixels.</summary>
        public static Image Load(string path)
        {
            Directory.CreateDirectory(Cache);
            var fi = new FileInfo(path);
            string key = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(fi.FullName + fi.Length + fi.LastWriteTimeUtc.Ticks)));
            string raw = Path.Combine(Cache, key + ".rgba"), dim = Path.Combine(Cache, key + ".txt");
            if (!File.Exists(dim))
            {
                string wh = Shell("ffprobe", $"-v error -select_streams v:0 -show_entries stream=width,height -of csv=p=0 \"{path}\"").Trim().Split('\n')[0];
                Shell("ffmpeg", $"-v error -y -i \"{path}\" -f rawvideo -pix_fmt rgba \"{raw}\"");
                File.WriteAllText(dim, wh);
            }
            var d = File.ReadAllText(dim).Split(',');
            return new Image { W = int.Parse(d[0]), H = int.Parse(d[1]), Rgba = File.ReadAllBytes(raw) };
        }

        public static string Shell(string exe, string args, string stdin = null)
        {
            var p = new Process { StartInfo = new ProcessStartInfo(exe, args) { RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = stdin != null } };
            p.Start();
            if (stdin != null) { p.StandardInput.Write(stdin); p.StandardInput.Close(); }
            var err = p.StandardError.ReadToEndAsync(); string o = p.StandardOutput.ReadToEnd(); p.WaitForExit();
            if (p.ExitCode != 0) throw new Exception($"{exe} {args}\n{o}\n{err.Result}");
            return o;
        }

        /// <summary>Writes 8 bit RGB(A) with top row first.</summary>
        public static void SavePng(string path, int w, int h, byte[] rgba, bool flip = false, bool alpha = false)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            int bpp = alpha ? 4 : 3; var raw = new byte[h * (w * bpp + 1)];
            for (int y = 0; y < h; y++)
            {
                int sy = flip ? h - 1 - y : y, o = y * (w * bpp + 1); raw[o++] = 1; // Sub filter
                for (int x = 0; x < w; x++)
                    for (int c = 0; c < bpp; c++) { byte v = rgba[(sy * w + x) * 4 + c], l = x > 0 ? rgba[(sy * w + x - 1) * 4 + c] : (byte)0; raw[o++] = (byte)(v - l); }
            }
            using var fs = File.Create(path);
            fs.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
            var ih = new byte[13]; Be(ih, 0, w); Be(ih, 4, h); ih[8] = 8; ih[9] = (byte)(alpha ? 6 : 2); Chunk(fs, "IHDR", ih);
            var ms = new MemoryStream(); using (var z = new ZLibStream(ms, CompressionLevel.Optimal, true)) z.Write(raw); Chunk(fs, "IDAT", ms.ToArray());
            Chunk(fs, "IEND", new byte[0]);
        }

        static void Be(byte[] b, int o, int v) { b[o] = (byte)(v >> 24); b[o + 1] = (byte)(v >> 16); b[o + 2] = (byte)(v >> 8); b[o + 3] = (byte)v; }
        static uint[] _crc;
        static void Chunk(Stream s, string type, byte[] data)
        {
            if (_crc == null) { _crc = new uint[256]; for (uint n = 0; n < 256; n++) { uint c = n; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1; _crc[n] = c; } }
            var len = new byte[4]; Be(len, 0, data.Length); s.Write(len); var t = Encoding.ASCII.GetBytes(type); s.Write(t); s.Write(data);
            uint crc = 0xFFFFFFFF; foreach (var b in t) crc = _crc[(crc ^ b) & 255] ^ (crc >> 8); foreach (var b in data) crc = _crc[(crc ^ b) & 255] ^ (crc >> 8);
            var c4 = new byte[4]; Be(c4, 0, (int)(crc ^ 0xFFFFFFFF)); s.Write(c4);
        }
    }
}
