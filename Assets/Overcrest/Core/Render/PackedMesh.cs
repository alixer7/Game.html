using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Overcrest.Core
{
    /// <summary>
    /// A vertex as it lies in graphics memory, the same 48 bytes for every material: position, normal (4 x snorm16),
    /// tangent (4 x snorm8), colour (4 x unorm8), texture place (2 x float), material data (4 x half) and baked light
    /// (4 x unorm8). The attributes stand in the order that Unity requires.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct PackedVertex
    {
        public const int Size = 48;

        public F3 Position;
        public short NormalX, NormalY, NormalZ, NormalW;
        public sbyte TangentX, TangentY, TangentZ, TangentW;
        public C32 Colour;
        public F2 Uv;
        public ushort AuxX, AuxY, AuxZ, AuxW;
        public C32 Light;
    }

    /// <summary>Whether a mesh is seen, throws a shadow, or both.</summary>
    public enum Shade { Both, None, Only }

    /// <summary>Buffers of one draw call, ready to be copied to the graphics card.</summary>
    public sealed class PackedMesh
    {
        public Mat Material;
        /// <summary>Small features that can be skipped at a distance.</summary>
        public bool Detail;
        /// <summary>None: throws no shadow. Only: is drawn into the shadow maps and nowhere else.</summary>
        public Shade Shade;
        public PackedVertex[] Vertices;
        public ushort[] Indices;
        public F3 Min, Max;
    }

    /// <summary>Something that travels or turns: its shape in local coordinates and where it stands at any time.</summary>
    public sealed class MovingMesh
    {
        public List<PackedMesh> Meshes;
        public Func<double, Pose> At;
    }

    /// <summary>Turns the lists that the track builder fills into compact buffers. Runs on the loading thread.</summary>
    public static class MeshPacker
    {
        /// <summary>Parts with fewer vertices than this are joined with their neighbours, as a draw call costs more than what culling saves.</summary>
        private const int Small = 2600;
        private const int MaxVertices = 65535;
        /// <summary>Cells so large that there is only one.</summary>
        private const int WholeLevel = 16;

        /// <summary>
        /// keepSmall names materials whose parts must stay in their cells, because they are sorted by distance. whole joins
        /// everything of one material, for objects that are always seen as a unit. consume empties the lists on the way, so that the
        /// memory never has to hold both.
        /// </summary>
        public static List<PackedMesh> Pack(MeshSet set, Func<Mat, bool> keepSmall = null, bool whole = false, bool consume = false)
        {
            var ready = new List<List<MeshPart>>();
            var open = new List<MeshPart>();
            foreach (var p in set.Parts) if (p.Idx.Count > 0) open.Add(p);

            // Cells grow from 90 to 360 metres until a part is worth its draw call. Details stay in small cells because
            // they are culled by distance.
            for (int level = whole ? WholeLevel : 0; level <= (whole ? WholeLevel : 2) && open.Count > 0; level++)
            {
                var groups = new Dictionary<long, List<MeshPart>>();
                var order = new List<long>();
                foreach (var p in open)
                {
                    long key = Key(p, level);
                    if (!groups.TryGetValue(key, out List<MeshPart> g)) { groups[key] = g = new List<MeshPart>(); order.Add(key); }
                    g.Add(p);
                }
                var rest = new List<MeshPart>();
                foreach (long key in order)
                {
                    var g = groups[key];
                    int vertices = 0;
                    foreach (var p in g) vertices += p.VertexCount;
                    bool final = level >= 2 || g[0].Detail && level == 1 || keepSmall != null && keepSmall(g[0].Material);
                    if (vertices < Small && !final) rest.AddRange(g); else ready.Add(g);
                }
                open = rest;
            }
            var packed = new List<PackedMesh>[ready.Count];
            Rows.Run(packed.Length, k => { Join(ready[k], packed[k] = new List<PackedMesh>()); if (consume) foreach (var p in ready[k]) p.Release(); });
            var result = new List<PackedMesh>(); foreach (var l in packed) result.AddRange(l); return result;
        }

        private static long Key(MeshPart p, int level)
        {
            if (level == WholeLevel) return ((long)p.Material << 1) | (p.Detail ? 1L : 0L);
            return ((long)((p.CellX >> level) + 4096) << 32) | ((long)((p.CellZ >> level) + 4096) << 12) | ((long)p.Material << 1) | (p.Detail ? 1L : 0L);
        }

        private static void Join(List<MeshPart> parts, List<PackedMesh> result)
        {
            int from = 0;
            while (from < parts.Count)
            {
                int to = from, vertices = 0, indices = 0;
                while (to < parts.Count && (to == from || vertices + parts[to].VertexCount <= MaxVertices)) { vertices += parts[to].VertexCount; indices += parts[to].Idx.Count; to++; }
                if (vertices > MaxVertices) throw new InvalidOperationException("mesh part of " + parts[from].Material + " has " + vertices + " vertices");
                result.Add(Pack(parts, from, to, vertices, indices));
                from = to;
            }
        }

        private static PackedMesh Pack(List<MeshPart> parts, int from, int to, int vertices, int indices)
        {
            var m = new PackedMesh { Material = parts[from].Material, Detail = parts[from].Detail, Vertices = new PackedVertex[vertices], Indices = new ushort[indices], Min = parts[from].Min, Max = parts[from].Max };
            int v = 0, i = 0;
            for (int k = from; k < to; k++)
            {
                var p = parts[k];
                int first = v;
                for (int j = 0; j < p.VertexCount; j++) m.Vertices[v++] = Vertex(p, j);
                foreach (int index in p.Idx) m.Indices[i++] = (ushort)(first + index);
                m.Min = new F3(Math.Min(m.Min.x, p.Min.x), Math.Min(m.Min.y, p.Min.y), Math.Min(m.Min.z, p.Min.z));
                m.Max = new F3(Math.Max(m.Max.x, p.Max.x), Math.Max(m.Max.y, p.Max.y), Math.Max(m.Max.z, p.Max.z));
            }
            return m;
        }

        private static PackedVertex Vertex(MeshPart p, int j)
        {
            F3 n = p.Nrm[j];
            F4 t = p.Tan[j], a = p.Aux[j];
            return new PackedVertex
            {
                Position = p.Pos[j],
                NormalX = Snorm16(n.x), NormalY = Snorm16(n.y), NormalZ = Snorm16(n.z),
                TangentX = Snorm8(t.x), TangentY = Snorm8(t.y), TangentZ = Snorm8(t.z), TangentW = (sbyte)(t.w < 0 ? -127 : 127),
                Colour = p.Col[j],
                Uv = p.Uv[j],
                AuxX = Half(a.x), AuxY = Half(a.y), AuxZ = Half(a.z), AuxW = Half(a.w),
                Light = p.Light != null ? p.Light[j] : MeshSet.White,
            };
        }

        private static short Snorm16(float v) { return (short)Math.Round(Math.Max(-1f, Math.Min(1f, v)) * 32767f); }
        private static sbyte Snorm8(float v) { return (sbyte)Math.Round(Math.Max(-1f, Math.Min(1f, v)) * 127f); }

        [StructLayout(LayoutKind.Explicit)]
        private struct Bits { [FieldOffset(0)] public float F; [FieldOffset(0)] public uint U; }

        /// <summary>Half precision float, rounded to nearest. Values out of range become the largest finite number.</summary>
        public static ushort Half(float value)
        {
            var b = new Bits { F = value };
            uint sign = (b.U >> 16) & 0x8000u, rest = b.U & 0x7FFFFFFFu;
            if (rest > 0x7F800000u) return 0; // not a number
            if (rest >= 0x477FF000u) return (ushort)(sign | 0x7BFFu);
            if (rest < 0x33000001u) return (ushort)sign;
            if (rest < 0x38800000u)
            {
                // subnormal: shift the mantissa, including the hidden bit, into place
                int shift = 126 - (int)(rest >> 23);
                uint m = (rest & 0x7FFFFFu) | 0x800000u, q = m >> shift, low = m & ((1u << shift) - 1), half = 1u << (shift - 1);
                if (low > half || low == half && (q & 1) != 0) q++;
                return (ushort)(sign | q);
            }
            uint h = (rest - 0x38000000u) >> 13, tail = rest & 0x1FFFu;
            if (tail > 0x1000u || tail == 0x1000u && (h & 1) != 0) h++;
            return (ushort)(sign | h);
        }
    }
}
