// The game data seen by the match: the imported original data (GameDataLocator) plus, where it has none, the
// built-in default database with fictional teams (Resources/DefaultData: tools/data/make_default_db.py) and their
// kits (tools/data/make_default_kits.py). The League Soccer database replaces it as soon as it is imported
// (databases/default/database.sqlite in the game data).

using System.Collections.Generic;
using GameplayFootball.Blunted;
using UnityEngine;

namespace GameplayFootball.Runtime
{
    public sealed class OverlayFileSystem : IGameFileSystem
    {
        readonly IGameFileSystem primary;
        readonly Dictionary<string, byte[]> extraFiles = new Dictionary<string, byte[]>();
        readonly HashSet<string> extraNames = new HashSet<string>();

        public OverlayFileSystem(IGameFileSystem primary) { this.primary = primary; }

        public void Add(string path, byte[] data) { extraFiles[path] = data; extraNames.Add(path); }
        /// <summary>A file that only has to exist (its content is a Unity asset, e.g. a kit texture).</summary>
        public void AddName(string path) { extraNames.Add(path); }

        public bool Exists(string path) { return primary.Exists(path) || extraNames.Contains(path); }

        public byte[] ReadAllBytes(string path)
        {
            if (primary.Exists(path)) return primary.ReadAllBytes(path);
            return extraFiles[path];
        }

        public string ReadAllText(string path)
        {
            if (primary.Exists(path)) return primary.ReadAllText(path);
            return System.Text.Encoding.UTF8.GetString(extraFiles[path]);
        }

        public IEnumerable<string> ListFiles(string directory, string extension, bool recurse)
        {
            return primary.ListFiles(directory, extension, recurse);
        }
    }

    public static class DefaultGameData
    {
        public const string DatabasePath = "databases/default/database.sqlite";
        const string ResourceFolder = "DefaultData/";

        /// <summary>The game data plus the default database and kits when the game data has no database.</summary>
        public static IGameFileSystem Open()
        {
            IGameFileSystem data = GameDataLocator.Open();
            if (data.Exists(DatabasePath)) return data;

            var overlay = new OverlayFileSystem(data);
            TextAsset db = Resources.Load<TextAsset>(ResourceFolder + "database");
            if (db == null) throw new System.IO.FileNotFoundException("No database: neither " + DatabasePath + " in the game data nor Resources/DefaultData/database.bytes");
            overlay.Add(DatabasePath, db.bytes);
            foreach (Texture2D kit in Resources.LoadAll<Texture2D>(ResourceFolder + "images_teams"))
            {
                overlay.AddName("databases/default/images_teams/" + kit.name + ".png");
            }
            return overlay;
        }

        /// <summary>Texture for a data path: the imported textures first, then the built-in kits.</summary>
        public static Texture2D FindTexture(TextureLibrary library, string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            Texture2D t = library != null ? library.Find(path) : null;
            if (t != null) return t;
            string name = System.IO.Path.GetFileNameWithoutExtension(path);
            string p = path.Replace('\\', '/');
            if (p.Contains("images_teams/")) return Resources.Load<Texture2D>(ResourceFolder + "images_teams/" + name);
            if (p.Contains("adboards/generic_")) return Resources.Load<Texture2D>(ResourceFolder + "adboards/" + name);
            return null;
        }

        /// <summary>
        /// The pitch-side boards the match picks from: the built-in generic boards (football slogans, no brands;
        /// tools/data/make_default_adboards.py). The original data's boards show real companies and web addresses,
        /// which a published game must not use without their permission.
        /// </summary>
        public static List<string> AdboardPaths()
        {
            var paths = new List<string>();
            foreach (Texture2D t in Resources.LoadAll<Texture2D>(ResourceFolder + "adboards")) paths.Add("databases/default/adboards/" + t.name + ".png");
            paths.Sort(System.StringComparer.Ordinal);
            return paths;
        }
    }
}
