using System;
using System.Collections.Generic;
using System.Diagnostics;
using Overcrest.Core;
using UnityEngine;
using UnityEngine.Rendering;
using Pose = Overcrest.Core.Pose;

namespace Overcrest
{
    /// <summary>
    /// The visible side of a track. Building it is split into small steps, so that a menu keeps running smoothly while the
    /// next track is prepared.
    /// </summary>
    internal sealed class TrackView : IDisposable
    {
        /// <summary>Small features have a layer of their own, because the camera drops them at a shorter distance.</summary>
        public const int DetailLayer = 8;

        /// <summary>An object that follows a path or turns.</summary>
        private struct Moving
        {
            public Transform Transform;
            public Func<double, Pose> At;
        }

        private readonly Bag _bag = new Bag();
        private readonly GameObject _root;
        private readonly MaterialFactory _factory;
        private readonly Dictionary<Mat, Material> _materials = new Dictionary<Mat, Material>();
        private readonly List<Moving> _moving = new List<Moving>();
        private readonly IEnumerator<bool> _steps;

        public TrackView(LoadedTrack track, Transform parent, MaterialFactory factory, Atmosphere atmosphere)
        {
            Track = track;
            _factory = factory;
            _root = _bag.Keep(_bag.Child(track.Info.Name, parent));
            _root.SetActive(false);
            _steps = Steps(atmosphere).GetEnumerator();
        }

        public LoadedTrack Track { get; }

        /// <summary>Works for about the given time and returns true once everything is in place.</summary>
        public bool Build(double milliseconds)
        {
            var clock = Stopwatch.StartNew();
            while (_steps.MoveNext())
            {
                if (clock.Elapsed.TotalMilliseconds >= milliseconds) return false;
            }
            return true;
        }

        public void Show()
        {
            _root.SetActive(true);
        }

        /// <summary>Puts everything that moves where it is at a point in time.</summary>
        public void Animate(double seconds)
        {
            foreach (Moving m in _moving) m.Transform.Place(m.At(seconds));
        }

        public void Dispose()
        {
            _bag.Dispose();
        }

        private IEnumerable<bool> Steps(Atmosphere atmosphere)
        {
            atmosphere.Prepare(Track.Theme);
            yield return true;

            foreach (PackedMesh mesh in Track.Meshes)
            {
                if (!_materials.ContainsKey(mesh.Material))
                {
                    FindMaterial(mesh.Material);
                    yield return true;
                }
                Add(mesh, _root.transform);
                yield return true;
            }

            foreach (MovingMesh moving in Track.Moving)
            {
                Transform body = _bag.Child("Moving", _root.transform).transform;
                foreach (PackedMesh mesh in moving.Meshes) Add(mesh, body);
                body.Place(moving.At(0));
                _moving.Add(new Moving { Transform = body, At = moving.At });
                yield return true;
            }

            // Unity has its own copies now.
            Track.Meshes = null;
            Track.Moving = null;
        }

        private void Add(PackedMesh source, Transform parent)
        {
            MaterialDef definition = Track.Theme.Material(source.Material);
            Mesh mesh = _bag.Keep(MeshFactory.Surface(source, source.Material.ToString()));
            MeshRenderer renderer = _bag.Renderer(mesh.name, parent, mesh, FindMaterial(source.Material), definition.CastShadows && !definition.Transparent && source.Shade != Shade.None);
            if (source.Shade == Shade.Only) renderer.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            if (source.Detail) renderer.gameObject.layer = DetailLayer;
        }

        private Material FindMaterial(Mat id)
        {
            if (!_materials.TryGetValue(id, out Material material))
            {
                _materials[id] = material = _factory.Create(Track.Theme.Material(id), _bag);
            }
            return material;
        }
    }
}
