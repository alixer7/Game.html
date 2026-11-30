// The generated pitch textures (Core/Presentation/ProceduralPitch) as Unity textures, for the stadium meshes that use
// pitch_01..04 (the original replaces those texture resources by name).
//
// Source images: seamlessgrass08 and overlay (the lines) from the imported textures. Imported textures are not
// CPU-readable, so they are read back from the GPU once. Generation runs on a worker thread.

using System.Threading.Tasks;
using UnityEngine;

namespace GameplayFootball.Runtime
{
    public sealed class PitchTextures
    {
        public Texture2D[] diffuse = new Texture2D[4];
        public Texture2D[] normal = new Texture2D[4];

        Task<PitchChunk[]> job;

        /// <summary>Image rows top-down (as SDL surfaces); alpha as a / 256 (GeneratePitch).</summary>
        static PitchSourceImage Read(Texture2D texture)
        {
            if (texture == null) return null;
            RenderTexture rt = RenderTexture.GetTemporary(texture.width, texture.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(texture, rt);
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = rt;
            var readable = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, false);
            readable.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
            readable.Apply();
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(rt);

            Color32[] pixels = readable.GetPixels32();
            Object.Destroy(readable);
            int w = texture.width, h = texture.height;
            var img = new PitchSourceImage { width = w, height = h, r = new float[w * h], g = new float[w * h], b = new float[w * h], a = new float[w * h] };
            for (int y = 0; y < h; y++)
            {
                int unityRow = h - 1 - y; // Unity row 0 = bottom
                for (int x = 0; x < w; x++)
                {
                    Color32 c = pixels[unityRow * w + x];
                    int i = y * w + x;
                    img.r[i] = c.r; img.g[i] = c.g; img.b[i] = c.b; img.a[i] = c.a / 256.0f;
                }
            }
            return img;
        }

        /// <summary>Starts the generation. High quality = the original release resolution (2048x1024 per chunk).</summary>
        public void Start(TextureLibrary textures, float grassNormalRepeatMultiplier, bool highQuality, int seed, float redToBlueRatio)
        {
            PitchSourceImage seamless = Read(textures != null ? textures.Find("media/textures/pitch/seamlessgrass08.png") : null);
            PitchSourceImage overlay = Read(textures != null ? textures.Find("media/textures/pitch/overlay.png") : null);
            if (seamless == null) return; // no pitch textures imported: the stadium keeps its own pitch_0N textures
            int w = highQuality ? 2048 : 1024, h = highQuality ? 1024 : 512;
            job = Task.Run(() => ProceduralPitch.Generate(seamless, overlay, grassNormalRepeatMultiplier, w, h, w / 2, h / 2, w, h, seed, redToBlueRatio));
        }

        public bool IsDone => job == null || job.IsCompleted;

        /// <summary>Creates the textures once the job is done (main thread). Returns false when there is nothing.</summary>
        public bool Finish()
        {
            if (job == null || !job.IsCompleted || job.IsFaulted) return false;
            foreach (PitchChunk c in job.Result)
            {
                int i = c.index - 1;
                diffuse[i] = Create(c.diffuse, c.diffuseW, c.diffuseH, false, "pitch_0" + c.index);
                normal[i] = Create(c.normal, c.normalW, c.normalH, true, "pitch_normal_0" + c.index);
            }
            job = null;
            return true;
        }

        /// <summary>RGB rows top-down -> RGBA texture (Unity rows bottom-up; alpha 255 so URP's normal unpacking works
        /// with both its RGB and AG paths).</summary>
        static Texture2D Create(byte[] rgb, int w, int h, bool linear, string name)
        {
            var data = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
            {
                int src = y * w * 3;
                int dst = (h - 1 - y) * w * 4;
                for (int x = 0; x < w; x++)
                {
                    data[dst + x * 4] = rgb[src + x * 3];
                    data[dst + x * 4 + 1] = rgb[src + x * 3 + 1];
                    data[dst + x * 4 + 2] = rgb[src + x * 3 + 2];
                    data[dst + x * 4 + 3] = 255;
                }
            }
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true, linear) { name = name, wrapMode = TextureWrapMode.Clamp, anisoLevel = 8 };
            t.LoadRawTextureData(data);
            t.Apply(true, true);
            return t;
        }
    }
}
