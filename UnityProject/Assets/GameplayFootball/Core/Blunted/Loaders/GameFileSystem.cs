// File access for Core loaders. The original reads paths relative to the data directory
// ("media/objects/players/player.object"). Core never touches the platform file system directly:
// tests/editor use DirectoryFileSystem, the Unity runtime supplies its own provider (Android
// StreamingAssets/Addressables cannot be read with System.IO).

using System;
using System.Collections.Generic;
using System.IO;

namespace GameplayFootball.Blunted
{
    public interface IGameFileSystem
    {
        bool Exists(string path);
        string ReadAllText(string path);
        byte[] ReadAllBytes(string path);

        /// <summary>
        /// All files below <paramref name="directory"/> whose extension (last dot) equals <paramref name="extension"/>
        /// (without dot), as data-relative paths "directory/sub/file.ext". Order is not significant: callers sort.
        /// </summary>
        IEnumerable<string> ListFiles(string directory, string extension, bool recurse);
    }

    public sealed class DirectoryFileSystem : IGameFileSystem
    {
        readonly string root;

        public DirectoryFileSystem(string root)
        {
            this.root = Path.GetFullPath(root);
        }

        public string Root => root;

        string Full(string path) { return Path.Combine(root, path.Replace('\\', '/')); }

        public bool Exists(string path) { return File.Exists(Full(path)); }

        public string ReadAllText(string path)
        {
            string full = Full(path);
            if (!File.Exists(full)) Log.Fatal("DirectoryFileSystem", "ReadAllText", "file not found or empty: " + path);
            return File.ReadAllText(full);
        }

        public byte[] ReadAllBytes(string path)
        {
            string full = Full(path);
            if (!File.Exists(full)) Log.Fatal("DirectoryFileSystem", "ReadAllBytes", "file not found: " + path);
            return File.ReadAllBytes(full);
        }

        public IEnumerable<string> ListFiles(string directory, string extension, bool recurse)
        {
            string full = Full(directory);
            if (!Directory.Exists(full))
            {
                Log.Error("DirectoryParser", "Parse", "Could not open directory " + directory + " for reading");
                yield break;
            }
            foreach (string file in Directory.EnumerateFiles(full, "*", recurse ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly))
            {
                if (Path.GetExtension(file) == "." + extension)
                {
                    string rel = file.Substring(full.Length).Replace('\\', '/').TrimStart('/');
                    yield return directory.TrimEnd('/') + "/" + rel;
                }
            }
        }
    }

    /// <summary>
    /// The ResourceManager&lt;GeometryData&gt; part of the original: every .ase file is loaded once and the
    /// GeometryData is shared by all Geometry objects that reference it.
    /// </summary>
    public sealed class ResourceCache
    {
        readonly IGameFileSystem fileSystem;
        readonly Dictionary<string, GeometryData> geometry = new Dictionary<string, GeometryData>(StringComparer.Ordinal);

        public ResourceCache(IGameFileSystem fileSystem)
        {
            this.fileSystem = fileSystem;
        }

        public IGameFileSystem FileSystem => fileSystem;

        public GeometryData FetchGeometry(string path)
        {
            if (!geometry.TryGetValue(path, out GeometryData data))
            {
                data = new GeometryData { IdentString = path };
                new ASELoader().Load(fileSystem.ReadAllText(path), data);
                geometry.Add(path, data);
            }
            return data;
        }
    }
}
