// Creates Unity materials for the original materials (diffuse texture + shininess/specular).
// Uses URP/Lit when a render pipeline asset is active, the built-in Standard shader otherwise.
// (The original GLSL shaders are ported to URP in phase 6 - until then this is a faithful-enough preview.)

using GameplayFootball.Blunted;
using UnityEngine;
using UnityEngine.Rendering;
using UMaterial = UnityEngine.Material;
using BMaterial = GameplayFootball.Blunted.Material;

namespace GameplayFootball.Runtime
{
    public static class MaterialFactory
    {
        static Shader shader;

        static Shader GetShader()
        {
            if (shader == null)
            {
                if (GraphicsSettings.currentRenderPipeline != null) shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) shader = Shader.Find("Standard");
            }
            return shader;
        }

        public static UMaterial Create(BMaterial material, TextureLibrary textures, string name)
        {
            var result = new UMaterial(GetShader()) { name = name };
            Texture2D diffuse = textures != null && material != null ? textures.Find(material.diffuseTexture) : null;
            if (diffuse != null)
            {
                result.mainTexture = diffuse;
            }
            else if (material == null || string.IsNullOrEmpty(material.diffuseTexture))
            {
                result.color = new Color(0.8f, 0.8f, 0.8f);
            }
            else
            {
                result.color = new Color(1.0f, 0.0f, 1.0f); // texture referenced but not imported: make it obvious
            }

            float smoothness = material != null ? Mathf.Clamp01(material.shininess * 0.5f + material.specular_amount) : 0.2f;
            if (result.HasProperty("_Smoothness")) result.SetFloat("_Smoothness", smoothness);
            if (result.HasProperty("_Glossiness")) result.SetFloat("_Glossiness", smoothness);
            return result;
        }
    }
}
