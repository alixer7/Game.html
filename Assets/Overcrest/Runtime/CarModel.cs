using System.Collections.Generic;
using Overcrest.Core;
using UnityEngine;

namespace Overcrest
{
    /// <summary>One car on screen, either as solid metal or as a ghost. It has a body, four wheels and four hubs.</summary>
    internal sealed class CarModel
    {
        private static readonly int LightsId = Shader.PropertyToID("_Lights");
        private static readonly int LookId = Shader.PropertyToID("_Look");
        private static readonly int AmbientSkyId = Shader.PropertyToID("_AmbSky");
        private static readonly int AmbientGroundId = Shader.PropertyToID("_AmbGround");
        private static readonly int GhostId = Shader.PropertyToID("_Ghost");

        private const int Wheels = 4;

        private readonly bool _ghost;
        private readonly Bag _bag;
        private readonly MaterialFactory _factory;
        private readonly GameObject _root;
        private readonly Transform _body;
        private readonly Transform[] _wheels = new Transform[Wheels], _hubs = new Transform[Wheels];
        private readonly Dictionary<Mat, Material> _materials = new Dictionary<Mat, Material>();

        private int _look = -1;
        private Theme _theme;

        public CarModel(string name, CarMesh mesh, bool ghost, Transform parent, Bag bag, MaterialFactory factory)
        {
            _ghost = ghost;
            _bag = bag;
            _factory = factory;
            _root = bag.Child(name, parent);
            _root.SetActive(false);

            Restyle(0, Theme.Get(0));
            _body = Assemble("Body", mesh.Body);
            for (int i = 0; i < Wheels; i++)
            {
                bool front = i < 2;
                _wheels[i] = Assemble("Wheel " + (i + 1), front ? mesh.WheelF : mesh.WheelR);
                if (!ghost) _hubs[i] = Assemble("Hub " + (i + 1), front ? mesh.HubF : mesh.HubR);
            }
        }

        public void Show(CarView view, Theme theme)
        {
            if (_root.activeSelf != view.Visible) _root.SetActive(view.Visible);
            if (!view.Visible) return;
            if (view.Look != _look || theme != _theme) Restyle(view.Look, theme);

            _body.Place(view.Body);
            for (int i = 0; i < Wheels; i++)
            {
                _wheels[i].Place(view.Wheels[i]);
                if (_hubs[i] != null) _hubs[i].Place(view.Hubs[i]);
            }

            CarLook look = CarLook.All[_look];
            foreach (Material material in _materials.Values)
            {
                if (_ghost)
                {
                    material.SetVector(GhostId, new Vector4(view.Fade, 0, 0, 0));
                    continue;
                }
                material.SetVector(LightsId, new Vector4(1, 1, view.Brake, view.Jet * view.JetColour));
                material.SetVector(LookId, new Vector4(look.Flake, 0.45f, look.Number, view.Heat));
                material.SetVector(AmbientSkyId, view.AmbSky.ToUnity());
                material.SetVector(AmbientGroundId, view.AmbGround.ToUnity());
            }
        }

        public void Hide()
        {
            _root.SetActive(false);
        }

        /// <summary>Paints the car. The renderers keep their materials, only the contents change.</summary>
        private void Restyle(int look, Theme theme)
        {
            _look = look;
            _theme = theme;
            CarLook paint = CarLook.All[look];
            if (_ghost)
            {
                Apply(Mat.CarPaint, paint.GhostMaterial());
                return;
            }
            foreach (KeyValuePair<Mat, MaterialDef> part in paint.Materials(theme.Env)) Apply(part.Key, part.Value);
        }

        private void Apply(Mat id, MaterialDef source)
        {
            if (_materials.TryGetValue(id, out Material material)) _factory.Update(material, source);
            else _materials[id] = _factory.Create(source, _bag);
        }

        private Transform Assemble(string name, MeshSet set)
        {
            Transform part = _bag.Child(name, _root.transform).transform;
            foreach (PackedMesh source in MeshPacker.Pack(set, whole: true))
            {
                if (_ghost && source.Material == Mat.CarDecal) continue;
                Material material = _materials[_ghost ? Mat.CarPaint : source.Material];
                Mesh mesh = _bag.Keep(MeshFactory.Surface(source, name + " " + source.Material));
                bool shadow = !_ghost && source.Material != Mat.CarDecal && source.Material != Mat.CarLight;
                _bag.Renderer(source.Material.ToString(), part, mesh, material, shadow);
            }
            return part;
        }
    }
}
