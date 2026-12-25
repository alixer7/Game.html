using System;
using System.Collections.Generic;
using static Overcrest.Phone.Gles;

namespace Overcrest.Phone
{
    /// <summary>Loads the prepared textures (all levels ready, rows from the bottom up) and the prefiltered skies.</summary>
    internal sealed unsafe class TextureBank
    {
        private const int Mark = 0x5854434F; // OCTX

        private readonly IFiles _files;
        private readonly Dictionary<string, int> _textures = new Dictionary<string, int>();
        private readonly Dictionary<string, (int id, int levels)> _skies = new Dictionary<string, (int, int)>();
        private readonly float _anisotropy;

        public readonly int White;
        public long Bytes { get; private set; }

        public TextureBank(IFiles files, float anisotropy)
        {
            _files = files;
            _anisotropy = anisotropy;
            White = Texture();
            uint white = 0xffffffff;
            glBindTexture(Texture2D, White);
            glPixelStorei(0xCF5, 1);
            glTexImage2D(Texture2D, 0, Rgba8, 1, 1, 0, Rgba, UByte, &white);
            Filter(Texture2D, false, true, true);
        }

        private static void Filter(int target, bool mips, bool clampU, bool clampV)
        {
            glTexParameteri(target, 0x2801, mips ? 0x2703 : 0x2601);
            glTexParameteri(target, 0x2800, 0x2601);
            glTexParameteri(target, 0x2802, clampU ? 0x812F : 0x2901);
            glTexParameteri(target, 0x2803, clampV ? 0x812F : 0x2901);
        }

        public int Find(string name)
        {
            if (_textures.TryGetValue(name, out int id)) return id;
            byte[] data = _files.Read("tex/" + name + ".tex");
            if (data == null) return _textures[name] = White;

            fixed (byte* p = data)
            {
                int* head = (int*)p;
                if (head[0] != Mark) throw new Exception("not a texture: " + name);
                int internalFormat = head[1], format = head[2], type = head[3], w = head[4], h = head[5], levels = head[6], flags = head[7], at = 32;
                id = Texture();
                glBindTexture(Texture2D, id);
                glPixelStorei(0xCF5, 1);
                for (int level = 0; level < levels; level++)
                {
                    int size = *(int*)(p + at);
                    at += 4;
                    int lw = Math.Max(1, w >> level), lh = Math.Max(1, h >> level);
                    if (format == 0) glCompressedTexImage2D(Texture2D, level, internalFormat, lw, lh, 0, size, p + at);
                    else glTexImage2D(Texture2D, level, internalFormat, lw, lh, 0, format, type, p + at);
                    at += (size + 3) & ~3;
                    Bytes += size;
                }
                glTexParameteri(Texture2D, 0x813D, levels - 1);
                Filter(Texture2D, levels > 1, (flags & 1) != 0, (flags & 2) != 0);
                if (levels > 1 && _anisotropy > 1) glTexParameterf(Texture2D, 0x84FE, _anisotropy);
            }
            Check("texture " + name);
            return _textures[name] = id;
        }

        /// <summary>Reflections of a sky. A header of three numbers (mark, width, levels), then the faces of every level in half precision.</summary>
        public int Sky(string name, out int levels)
        {
            if (_skies.TryGetValue(name, out var sky)) { levels = sky.levels; return sky.id; }
            byte[] data = _files.Read("Sky/" + name + ".bytes");
            int width = BitConverter.ToInt32(data, 4), at = 12, id = Texture();
            levels = BitConverter.ToInt32(data, 8);
            glBindTexture(CubeMap, id);
            fixed (byte* p = data)
            {
                for (int level = 0; level < levels; level++)
                {
                    int s = width >> level;
                    for (int face = 0; face < 6; face++)
                    {
                        glTexImage2D(CubeFace + face, level, Rgba16F, s, s, 0, Rgba, HalfFloat, p + at);
                        at += s * s * 8;
                    }
                }
            }
            glTexParameteri(CubeMap, 0x813D, levels - 1);
            Filter(CubeMap, true, true, true);
            Check("sky " + name);
            _skies[name] = (id, levels);
            return id;
        }

        /// <summary>Drops everything that is not in the list. Called when another track has replaced the old one.</summary>
        public void Trim(HashSet<int> used)
        {
            foreach (string name in new List<string>(_textures.Keys))
            {
                int id = _textures[name];
                if (id == White || used.Contains(id)) continue;
                DeleteTexture(id);
                _textures.Remove(name);
            }
            foreach (string name in new List<string>(_skies.Keys))
            {
                if (used.Contains(_skies[name].id)) continue;
                DeleteTexture(_skies[name].id);
                _skies.Remove(name);
            }
        }
    }
}
