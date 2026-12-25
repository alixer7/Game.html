using System.Collections.Generic;
using Overcrest.Core;
using UnityEngine;

namespace Overcrest
{
    /// <summary>Turns the material descriptions of the core into Unity materials. Shaders and textures are loaded once and shared.</summary>
    internal sealed class MaterialFactory
    {
        private static readonly string[] TextureFolders = { "Textures/", "Sky/", "UI/" };

        private readonly Dictionary<string, Shader> _shaders = new Dictionary<string, Shader>();
        private readonly Dictionary<string, Texture2D> _textures = new Dictionary<string, Texture2D>();

        public Material Create(MaterialDef source, Bag owner)
        {
            var material = owner.Keep(new Material(FindShader(source.Shader)));
            material.name = source.Name;
            foreach (string keyword in source.Keywords) material.EnableKeyword(keyword);
            if (source.Queue >= 0) material.renderQueue = source.Queue;
            Update(material, source);
            return material;
        }

        /// <summary>Copies numbers and textures into a material that exists already.</summary>
        public void Update(Material material, MaterialDef source)
        {
            foreach (KeyValuePair<string, F4> v in source.Vectors) material.SetVector(v.Key, v.Value.ToUnity());
            foreach (KeyValuePair<string, float> f in source.Floats) material.SetFloat(f.Key, f.Value);
            foreach (KeyValuePair<string, string> t in source.Textures) material.SetTexture(t.Key, FindTexture(t.Value));
        }

        public Texture2D FindTexture(string name)
        {
            if (_textures.TryGetValue(name, out Texture2D texture) && texture != null) return texture;
            foreach (string folder in TextureFolders)
            {
                texture = Resources.Load<Texture2D>(folder + name);
                if (texture != null) return _textures[name] = texture;
            }
            Debug.LogError("Overcrest: texture '" + name + "' is missing from the Resources folder.");
            return _textures[name] = Texture2D.whiteTexture;
        }

        private Shader FindShader(string name)
        {
            if (_shaders.TryGetValue(name, out Shader shader) && shader != null) return shader;
            shader = Resources.Load<Shader>("Shaders/" + name.Replace("/", ""));
            if (shader == null) shader = Shader.Find(name);
            if (shader == null)
            {
                Debug.LogError("Overcrest: shader '" + name + "' is missing from the Resources folder.");
                shader = Shader.Find("Universal Render Pipeline/Unlit");
            }
            return _shaders[name] = shader;
        }
    }
}
