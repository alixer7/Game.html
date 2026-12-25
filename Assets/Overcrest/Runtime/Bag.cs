using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Overcrest
{
    /// <summary>
    /// Remembers every object that scripts create, so that all of them can be removed again. In the editor preview they are
    /// also marked as "do not save": the scene file never contains generated content.
    /// </summary>
    internal sealed class Bag : IDisposable
    {
        private readonly List<Object> _objects = new List<Object>();
        private readonly HideFlags _flags;

        public Bag()
        {
            _flags = Application.isPlaying ? HideFlags.None : HideFlags.DontSave;
        }

        public T Keep<T>(T item) where T : Object
        {
            item.hideFlags = _flags;
            _objects.Add(item);
            return item;
        }

        /// <summary>A game object below the given parent. It is removed together with its topmost parent.</summary>
        public GameObject Child(string name, Transform parent)
        {
            var child = new GameObject(name) { hideFlags = _flags };
            if (parent != null) child.transform.SetParent(parent, false);
            return child;
        }

        public MeshRenderer Renderer(string name, Transform parent, Mesh mesh, Material material, bool castsShadows)
        {
            GameObject child = Child(name, parent);
            child.AddComponent<MeshFilter>().sharedMesh = mesh;

            var renderer = child.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = castsShadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            renderer.allowOcclusionWhenDynamic = false;
            return renderer;
        }

        public void Dispose()
        {
            for (int i = _objects.Count - 1; i >= 0; i--) Remove(_objects[i]);
            _objects.Clear();
        }

        public static void Remove(Object item)
        {
            if (item == null) return;
            if (Application.isPlaying) Object.Destroy(item);
            else Object.DestroyImmediate(item);
        }
    }
}
