// IGameFileSystem over a zip archive held in memory (the build-time data pack, see GameDataLocator).
// Used on platforms where the raw data folder is not available as files (Android APKs, consoles, WebGL...).

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using GameplayFootball.Blunted;

namespace GameplayFootball.Runtime
{
    public sealed class ZipFileSystem : IGameFileSystem
    {
        readonly Dictionary<string, byte[]> files = new Dictionary<string, byte[]>(StringComparer.Ordinal);

        public ZipFileSystem(byte[] zipBytes)
        {
            using (var archive = new ZipArchive(new MemoryStream(zipBytes), ZipArchiveMode.Read))
            {
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    if (entry.FullName.EndsWith("/")) continue; // directory
                    using (Stream s = entry.Open())
                    using (var ms = new MemoryStream())
                    {
                        s.CopyTo(ms);
                        files[Normalize(entry.FullName)] = ms.ToArray();
                    }
                }
            }
        }

        static string Normalize(string path) { return path.Replace('\\', '/').TrimStart('/'); }

        public bool Exists(string path) { return files.ContainsKey(Normalize(path)); }

        public string ReadAllText(string path)
        {
            if (!files.TryGetValue(Normalize(path), out byte[] bytes)) Log.Fatal("ZipFileSystem", "ReadAllText", "file not found or empty: " + path);
            using (var reader = new StreamReader(new MemoryStream(bytes))) return reader.ReadToEnd();
        }

        public byte[] ReadAllBytes(string path)
        {
            return files.TryGetValue(Normalize(path), out byte[] bytes) ? bytes : null;
        }

        public IEnumerable<string> ListFiles(string directory, string extension, bool recurse)
        {
            string prefix = Normalize(directory).TrimEnd('/') + "/";
            foreach (string file in files.Keys)
            {
                if (!file.StartsWith(prefix, StringComparison.Ordinal)) continue;
                string rest = file.Substring(prefix.Length);
                if (!recurse && rest.Contains("/")) continue;
                if (Path.GetExtension(file) == "." + extension) yield return file;
            }
        }
    }
}
