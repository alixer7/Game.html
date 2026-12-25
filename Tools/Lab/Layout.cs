using System;
using System.Collections.Generic;
using System.Linq;
using Overcrest.Core;

namespace Overcrest.Lab
{
    /// <summary>layout [track...] : what the vertex data of a track needs, to choose formats that are small and still exact enough.</summary>
    public static class LayoutReport
    {
        public static int Run(string[] a)
        {
            var ids = a.Length > 0 ? a : Campaign.Tracks.Select(t => t.Id).ToArray(); var worst = new Dictionary<string, (float lo, float hi, double err)>(); long verts = 0, idx = 0; int parts = 0, big = 0;
            foreach (string id in ids)
            {
                var t = App.FindTrack(id); var d = new TrackBuilder(t).Build(new Scenery(Theme.Get(t.Theme))); long v = 0;
                foreach (var p in d.Mesh.Parts)
                {
                    v += p.VertexCount; idx += p.Idx.Count; parts++; if (p.VertexCount > 65535) big++;
                    void Add(string n, float x) { double e = Math.Abs((double)(float)(Half)x - x); worst[n] = worst.TryGetValue(n, out var w) ? (Math.Min(w.lo, x), Math.Max(w.hi, x), Math.Max(w.err, e)) : (x, x, e); }
                    foreach (var q in p.Aux) { Add(p.Material + ".aux.x", q.x); Add(p.Material + ".aux.y", q.y); Add(p.Material + ".aux.z", q.z); Add(p.Material + ".aux.w", q.w); } foreach (var q in p.Uv) { Add(p.Material + ".uv.x", q.x); Add(p.Material + ".uv.y", q.y); }
                }
                verts += v; var th = Theme.Get(t.Theme); var pk = MeshPacker.Pack(d.Mesh, m => th.Material(m).Transparent); Console.WriteLine($"{id}: {d.Mesh.Parts.Count} parts, packed into {pk.Count} ({pk.Sum(q => q.Vertices.Length * 48L + q.Indices.Length * 2) >> 20} MB), {v} vertices, props {d.Props.Count}, movers {d.Movers.Count}, lamps {d.Lamps.Count}");
            }
            foreach (var w in worst.Where(w => w.Value.hi != w.Value.lo).OrderBy(w => w.Key)) Console.WriteLine($"{w.Key,-24} {w.Value.lo,10:0.###} .. {w.Value.hi,-10:0.###} half error {w.Value.err:0.#####}{(w.Value.err > 0.004 ? "  <<" : "")}"); Console.WriteLine($"{parts} parts ({big} need 32 bit indices), {verts} vertices, {idx} indices"); return 0;
        }
    }
}
