using Overcrest.Core;
using UnityEngine;

namespace Overcrest
{
    /// <summary>
    /// Shows the interface: one mesh on an overlay canvas, drawn after post-processing and always at the full resolution of
    /// the display, however much the race itself is scaled down.
    /// </summary>
    internal sealed class InterfaceView
    {
        private readonly RectTransform _sheet;
        private readonly CanvasRenderer _renderer;
        private readonly Mesh _mesh;

        private Vector3[] _positions = new Vector3[0];
        private Vector4[] _shapes, _styles, _colours;
        private Color32[] _white;

        public InterfaceView(Transform parent, Bag bag, MaterialFactory factory)
        {
            GameObject root = bag.Child("Interface", parent);
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1 | AdditionalCanvasShaderChannels.TexCoord2;

            GameObject sheet = bag.Child("Sheet", root.transform);
            _sheet = sheet.AddComponent<RectTransform>();
            _sheet.anchorMin = _sheet.anchorMax = _sheet.pivot = _sheet.sizeDelta = Vector2.zero;
            _sheet.anchoredPosition = Vector2.zero;

            _mesh = bag.Keep(new Mesh { name = "Interface" });
            _mesh.MarkDynamic();
            _renderer = sheet.AddComponent<CanvasRenderer>();
            _renderer.cullTransparentMesh = false;

            var definition = new MaterialDef("Interface", "Overcrest/Ui").Tex("_MainTex", "Font").Set("_Params", 1024, 0, 1, 0);
            Material material = factory.Create(definition, bag);
            _renderer.materialCount = 1;
            _renderer.SetMaterial(material, factory.FindTexture("Font"));
        }

        /// <summary>Draws a frame that was laid out for the given height in interface units.</summary>
        public void Show(UiMesh source, double height)
        {
            float scale = (float)(Screen.height / height);
            _sheet.localScale = new Vector3(scale, scale, 1);

            Copy(source);
            int count = source.Verts;
            _mesh.Clear();
            _mesh.SetVertices(_positions, 0, count);
            _mesh.SetUVs(0, _shapes, 0, count);
            _mesh.SetUVs(1, _styles, 0, count);
            _mesh.SetUVs(2, _colours, 0, count);
            _mesh.SetColors(_white, 0, count);
            _mesh.SetTriangles(source.Idx, 0, source.Count, 0, false);
            _mesh.bounds = MeshFactory.Everywhere;
            _renderer.SetMesh(_mesh);
        }

        private void Copy(UiMesh source)
        {
            if (_positions.Length < source.Pos.Length) Resize(source.Pos.Length);
            for (int i = 0; i < source.Verts; i++)
            {
                _positions[i] = source.Pos[i].ToUnity();
                _shapes[i] = source.A[i].ToUnity();
                _styles[i] = source.B[i].ToUnity();
                _colours[i] = source.C[i].ToUnity();
            }
        }

        private void Resize(int size)
        {
            _positions = new Vector3[size];
            _shapes = new Vector4[size];
            _styles = new Vector4[size];
            _colours = new Vector4[size];
            _white = new Color32[size];
            for (int i = 0; i < size; i++) _white[i] = new Color32(255, 255, 255, 255);
        }
    }
}
