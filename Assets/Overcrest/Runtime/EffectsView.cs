using Overcrest.Core;
using UnityEngine;

namespace Overcrest
{
    /// <summary>Smoke, sparks, trails and tyre marks: two meshes of quads that the core fills.</summary>
    internal sealed class EffectsView
    {
        private readonly Transform _parent;
        private readonly Bag _bag;
        private readonly Material _airMaterial, _markMaterial;

        private Mesh _air, _marks;
        private int _airQuads;
        private Skids _shownMarks;

        public EffectsView(Transform parent, Bag bag, MaterialFactory factory)
        {
            _parent = parent;
            _bag = bag;
            _airMaterial = factory.Create(CarLook.FxMaterial(), bag);
            _markMaterial = factory.Create(CarLook.MarkMaterial(), bag);
        }

        public void Show(FxMesh air, Skids marks)
        {
            ShowAir(air);
            ShowMarks(marks);
        }

        private void ShowAir(FxMesh source)
        {
            if (_air == null || _airQuads != source.Max)
            {
                _airQuads = source.Max;
                _air = Create("Effects", source.Max, _airMaterial);
            }
            if (source.Quads > 0) _air.SetVertexBufferData(source.V, 0, 0, source.Quads * 4, 0, MeshFactory.Quiet);
            MeshFactory.ShowQuads(_air, source.Quads);
        }

        /// <summary>Marks stay where they are, so only the new ones are sent.</summary>
        private void ShowMarks(Skids source)
        {
            if (_marks == null)
            {
                _marks = Create("Tyre marks", Skids.Max, _markMaterial);
                MeshFactory.ShowQuads(_marks, Skids.Max);
            }
            int from = source.DirtyFrom, to = source.DirtyTo;
            if (source != _shownMarks)
            {
                _shownMarks = source;
                from = 0;
                to = Skids.Max;
            }
            if (from >= 0 && to > from) _marks.SetVertexBufferData(source.Mesh.V, from * 4, from * 4, (to - from) * 4, 0, MeshFactory.Quiet);
            source.DirtyFrom = -1;
            source.DirtyTo = 0;
        }

        private Mesh Create(string name, int quads, Material material)
        {
            Mesh mesh = _bag.Keep(MeshFactory.Quads(quads, name));
            _bag.Renderer(name, _parent, mesh, material, false);
            return mesh;
        }
    }
}
