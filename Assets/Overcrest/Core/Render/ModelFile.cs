using System;
using System.Collections.Generic;
using System.IO;

namespace Overcrest.Core
{
    /// <summary>Compact container for finished meshes: a list of named mesh sets, each a list of parts by material.</summary>
    public static class ModelFile
    {
        private const int Magic = 0x324D434F; // OCM2: materials by name, so the list of materials can grow

        public static byte[] Write(IList<KeyValuePair<string, MeshSet>> sets)
        {
            using (var ms = new MemoryStream()) using (var w = new BinaryWriter(ms))
            {
                w.Write(Magic); w.Write(sets.Count);
                foreach (var s in sets)
                {
                    w.Write(s.Key); w.Write(s.Value.Parts.Count);
                    foreach (var p in s.Value.Parts)
                    {
                        w.Write(p.Material.ToString()); int n = p.Pos.Count; w.Write(n); w.Write(p.Idx.Count);
                        foreach (var v in p.Pos) { w.Write(v.x); w.Write(v.y); w.Write(v.z); }
                        foreach (var v in p.Nrm) { w.Write(S16(v.x)); w.Write(S16(v.y)); w.Write(S16(v.z)); }
                        foreach (var v in p.Tan) { w.Write(S16(v.x)); w.Write(S16(v.y)); w.Write(S16(v.z)); w.Write((sbyte)(v.w < 0 ? -1 : 1)); }
                        foreach (var v in p.Uv) { w.Write(v.x); w.Write(v.y); }
                        // Material data repeats a lot, so it is stored as a small table with one index per vertex.
                        var table = new List<F4>(); var ids = new byte[n]; for (int i = 0; i < n; i++) { int k = table.FindIndex(q => q.x == p.Aux[i].x && q.y == p.Aux[i].y && q.z == p.Aux[i].z && q.w == p.Aux[i].w); if (k < 0) { k = table.Count; table.Add(p.Aux[i]); } if (k > 255) throw new Exception("too many aux values"); ids[i] = (byte)k; }
                        w.Write(table.Count); foreach (var q in table) { w.Write(q.x); w.Write(q.y); w.Write(q.z); w.Write(q.w); } w.Write(ids);
                        foreach (var c in p.Col) { w.Write(c.r); w.Write(c.g); w.Write(c.b); w.Write(c.a); }
                        foreach (int i in p.Idx) if (n <= 65535) w.Write((ushort)i); else w.Write(i);
                    }
                }
                return ms.ToArray();
            }
        }

        public static Dictionary<string, MeshSet> Read(byte[] data)
        {
            var d = new Dictionary<string, MeshSet>();
            using (var r = new BinaryReader(new MemoryStream(data)))
            {
                if (r.ReadInt32() != Magic) throw new Exception("not a model file"); int sets = r.ReadInt32();
                for (int s = 0; s < sets; s++)
                {
                    string name = r.ReadString(); var m = new MeshSet(); int parts = r.ReadInt32(); d[name] = m;
                    for (int k = 0; k < parts; k++)
                    {
                        var p = m.Fresh((Mat)Enum.Parse(typeof(Mat), r.ReadString())); int n = r.ReadInt32(), ni = r.ReadInt32(); F3 mn = p.Min, mx = p.Max;
                        for (int i = 0; i < n; i++) { var v = new F3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); p.Pos.Add(v); mn = new F3(Math.Min(mn.x, v.x), Math.Min(mn.y, v.y), Math.Min(mn.z, v.z)); mx = new F3(Math.Max(mx.x, v.x), Math.Max(mx.y, v.y), Math.Max(mx.z, v.z)); }
                        p.Min = mn; p.Max = mx;
                        for (int i = 0; i < n; i++) p.Nrm.Add(new F3(r.ReadInt16() / 32767f, r.ReadInt16() / 32767f, r.ReadInt16() / 32767f));
                        for (int i = 0; i < n; i++) { float x = r.ReadInt16() / 32767f, y = r.ReadInt16() / 32767f, z = r.ReadInt16() / 32767f; p.Tan.Add(new F4(x, y, z, r.ReadSByte())); }
                        for (int i = 0; i < n; i++) p.Uv.Add(new F2(r.ReadSingle(), r.ReadSingle()));
                        var table = new F4[r.ReadInt32()]; for (int i = 0; i < table.Length; i++) table[i] = new F4(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); var ids = r.ReadBytes(n); for (int i = 0; i < n; i++) p.Aux.Add(table[ids[i]]);
                        for (int i = 0; i < n; i++) p.Col.Add(new C32(r.ReadByte(), r.ReadByte(), r.ReadByte(), r.ReadByte()));
                        for (int i = 0; i < ni; i++) p.Idx.Add(n <= 65535 ? r.ReadUInt16() : r.ReadInt32());
                    }
                }
            }
            return d;
        }

        private static short S16(float v) { return (short)Math.Round(DM.Clamp(v, -1, 1) * 32767); }
    }

    /// <summary>The car's meshes in one level of detail.</summary>
    public sealed class CarMesh
    {
        public MeshSet Body, WheelF, WheelR, HubF, HubR;
        /// <summary>Wheel centres relative to the centre of mass on level ground: x and z come from the tuning, this is the visual radius.</summary>
        public const double WheelRadius = 0.34;

        public static CarMesh[] Load(byte[] data)
        {
            var d = ModelFile.Read(data); var r = new CarMesh[2];
            for (int i = 0; i < 2; i++) r[i] = new CarMesh { Body = d["body" + i], WheelF = d["wheelF" + i], WheelR = d["wheelR" + i], HubF = d["hubF" + i], HubR = d["hubR" + i] };
            return r;
        }
    }
}
