// Maps the texture paths referenced by the original data (e.g. "media/objects/players/textures/skin.jpg") to the
// Unity textures imported from the game data (Editor/GameDataImporter.cs fills it, Resources/TextureLibrary.asset).
// Lookup ignores the file extension (the data references .png/.jpg while some packages ship .bmp) and falls back
// to the file name alone.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace GameplayFootball.Runtime
{
    public sealed class TextureLibrary : ScriptableObject
    {
        public const string ResourceName = "TextureLibrary";

        [Serializable]
        public struct Entry
        {
            public string path;      // data-relative path, e.g. media/objects/players/textures/skin.bmp
            public Texture2D texture;
        }

        public List<Entry> entries = new List<Entry>();

        Dictionary<string, Texture2D> byKey;
        Dictionary<string, Texture2D> byName;

        public static TextureLibrary Load() { return Resources.Load<TextureLibrary>(ResourceName); }

        public static string Key(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            string p = path.Replace('\\', '/').ToLowerInvariant();
            int slash = p.LastIndexOf('/');
            int dot = p.LastIndexOf('.');
            if (dot > slash) p = p.Substring(0, dot);
            return p;
        }

        static string NameKey(string path)
        {
            string k = Key(path);
            int slash = k.LastIndexOf('/');
            return slash >= 0 ? k.Substring(slash + 1) : k;
        }

        void BuildLookup()
        {
            byKey = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
            byName = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
            foreach (Entry e in entries)
            {
                if (e.texture == null) continue;
                string k = Key(e.path);
                if (!byKey.ContainsKey(k)) byKey.Add(k, e.texture);
                string n = NameKey(e.path);
                if (!byName.ContainsKey(n)) byName.Add(n, e.texture);
            }
        }

        public Texture2D Find(string originalPath)
        {
            if (string.IsNullOrEmpty(originalPath)) return null;
            if (byKey == null) BuildLookup();
            if (byKey.TryGetValue(Key(originalPath), out Texture2D t)) return t;
            if (byName.TryGetValue(NameKey(originalPath), out t)) return t;
            return null;
        }
    }
}
