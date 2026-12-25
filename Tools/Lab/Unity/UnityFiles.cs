using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Overcrest.Lab.UnityProject
{
    /// <summary>
    /// Writes everything around the code that Unity needs to open the project: a .meta file for each asset, the render
    /// pipeline of each quality level, the scene, the project settings and the package list. Unity normally makes these files
    /// itself, with random identifiers and default settings; made here they are complete and correct before the project is
    /// opened for the first time. Existing .meta files are kept, unless "force" is given.
    /// </summary>
    public static class UnityFiles
    {
        internal const string EditorVersion = "6000.0.23f1";

        private static string _root;
        private static int _written, _kept;

        public static int Run(string[] arguments)
        {
            bool force = arguments.Contains("force");
            _root = FindRoot();
            _written = _kept = 0;

            foreach (PipelineLevel level in PipelineLevel.All) Write(PipelineLevel.Folder + "/" + level.Name + ".asset", level.Pipeline());
            Write(PipelineLevel.Folder + "/Renderer.asset", PipelineLevel.Renderer());
            Write(SceneFile.Path, SceneFile.Text());

            foreach (KeyValuePair<string, string> file in ProjectSettingsFiles.All()) Write("ProjectSettings/" + file.Key, file.Value);
            Write("Packages/manifest.json", ProjectSettingsFiles.Manifest());

            WriteMetas(force);
            Console.WriteLine($"{_written} files written, {_kept} unchanged");
            return Check();
        }

        /// <summary>The identifier of an asset follows from its path, so every file can refer to any other.</summary>
        internal static string Guid(string path)
        {
            byte[] hash = MD5.HashData(Encoding.UTF8.GetBytes("overcrest/" + path));
            return Convert.ToHexString(hash).ToLowerInvariant();
        }

        /// <summary>A reference to an asset file of this project, such as a pipeline or a script.</summary>
        internal static string Reference(string path)
        {
            string extension = Path.GetExtension(path);
            if (extension == ".cs") return "{fileID: 11500000, guid: " + Guid(path) + ", type: 3}";
            if (extension == ".png") return "{fileID: 2800000, guid: " + Guid(path) + ", type: 3}";
            return "{fileID: 11400000, guid: " + Guid(path) + ", type: 2}";
        }

        private static string FindRoot()
        {
            string folder = Environment.GetEnvironmentVariable("OC_ROOT") ?? Directory.GetCurrentDirectory();
            while (folder != null && !Directory.Exists(Path.Combine(folder, "Assets", "Overcrest"))) folder = Path.GetDirectoryName(folder);
            return folder ?? throw new DirectoryNotFoundException("Assets/Overcrest");
        }

        private static void Write(string path, string text)
        {
            string full = Path.Combine(_root, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            text = text.Replace("\r\n", "\n");
            if (File.Exists(full) && File.ReadAllText(full) == text)
            {
                _kept++;
                return;
            }
            File.WriteAllText(full, text);
            _written++;
        }

        private static IEnumerable<string> Assets()
        {
            string assets = Path.Combine(_root, "Assets");
            foreach (string entry in Directory.EnumerateFileSystemEntries(assets, "*", SearchOption.AllDirectories).OrderBy(e => e, StringComparer.Ordinal))
            {
                if (entry.EndsWith(".meta", StringComparison.Ordinal) || Path.GetFileName(entry).StartsWith('.')) continue;
                yield return Path.GetRelativePath(_root, entry).Replace('\\', '/');
            }
        }

        private static void WriteMetas(bool force)
        {
            foreach (string asset in Assets())
            {
                string full = Path.Combine(_root, asset);
                bool folder = Directory.Exists(full);
                if (folder && !Directory.EnumerateFileSystemEntries(full, "*", SearchOption.AllDirectories).Any(File.Exists)) continue;
                if (!force && File.Exists(full + ".meta"))
                {
                    _kept++;
                    continue;
                }
                Write(asset + ".meta", MetaFile.Text(asset, folder, Guid(asset)));
            }
        }

        /// <summary>Finds what would show up as red text in Unity: missing or orphaned .meta files, identifiers used twice.</summary>
        private static int Check()
        {
            int problems = 0;
            void Problem(string text)
            {
                Console.WriteLine("  PROBLEM: " + text);
                problems++;
            }

            var owners = new Dictionary<string, string>();
            foreach (string meta in Directory.EnumerateFiles(Path.Combine(_root, "Assets"), "*.meta", SearchOption.AllDirectories))
            {
                string asset = meta.Substring(0, meta.Length - 5), name = Path.GetRelativePath(_root, asset);
                if (!File.Exists(asset) && !Directory.Exists(asset)) Problem(name + ".meta belongs to nothing");
                string line = File.ReadLines(meta).FirstOrDefault(l => l.StartsWith("guid: ", StringComparison.Ordinal));
                string guid = line?.Substring(6).Trim() ?? "";
                if (guid.Length != 32) Problem(name + ".meta has no identifier");
                else if (!owners.TryAdd(guid, name)) Problem(name + " and " + owners[guid] + " share an identifier");
            }
            foreach (string asset in Assets())
            {
                if (File.Exists(Path.Combine(_root, asset)) && !File.Exists(Path.Combine(_root, asset + ".meta"))) Problem(asset + " has no .meta file");
            }
            Console.WriteLine($"{owners.Count} assets, {problems} problems");
            return problems == 0 ? 0 : 1;
        }
    }
}
