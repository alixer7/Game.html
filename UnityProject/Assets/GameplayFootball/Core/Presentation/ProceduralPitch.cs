// Port of src/onthepitch/proceduralpitch.{hpp,cpp} and src/misc/perlin.{h,cpp}: the generated pitch textures
// (diffuse with grass noise, ambient darkening and the overlay; specular; normal map with mowing stripes).
// Original: written by bastiaan konings schuiling 2008 - 2015, public domain; Perlin class (c) flipcode / Ken Perlin.
//
// Presentation only, no UnityEngine: the Runtime layer turns the pixel arrays into textures and puts them on the
// stadium meshes that use pitch_01..04 (the original replaces those texture resources by name).
//
// The original seeds both Perlin generators with time(NULL) and its pixel jitter (fastrandom) with the clock, so the
// pitch differs every match; here the seeds are parameters. The only gameplay random number involved
// (grassNormalRepeatMultiplier, the mowing stripe width) is drawn by Match, in the original order.
// Lines are not painted: the original's DrawLines call is commented out (the stadium model has line geometry).

using System;
using System.Threading.Tasks;
using static GameplayFootball.Blunted.BluntMath;
using static GameplayFootball.GameDefines;
using Vector3 = GameplayFootball.Blunted.Vector3;

namespace GameplayFootball
{
    /// <summary>An RGB(A) image as floats 0..255 (alpha 0..1), row 0 first.</summary>
    public sealed class PitchSourceImage
    {
        public int width, height;
        public float[] r, g, b, a;
    }

    /// <summary>One of the 4 pitch chunks: RGB bytes, row 0 first (the first uploaded row, as with SDL surfaces).</summary>
    public sealed class PitchChunk
    {
        public int index; // 1..4 = pitch_0<index>
        public int diffuseW, diffuseH, specularW, specularH, normalW, normalH;
        public byte[] diffuse, specular, normal;
    }

    public sealed class Perlin
    {
        const int B = 1024; // SAMPLE_SIZE
        const int BM = B - 1;
        const int N = 0x1000;

        readonly int mOctaves;
        readonly float mFrequency;
        readonly float mAmplitude;
        readonly int mSeed;
        bool mStart;

        readonly int[] p = new int[B + B + 2];
        readonly float[,] g2 = new float[B + B + 2, 2];
        readonly float[] g1 = new float[B + B + 2];
        uint randState;

        public Perlin(int octaves, float freq, float amp, int seed)
        {
            mOctaves = octaves;
            mFrequency = freq;
            mAmplitude = amp;
            mSeed = seed;
            mStart = true;
        }

        // stand-in for srand/rand (the original seeds with the clock, so the exact generator does not matter)
        int Rand()
        {
            randState = unchecked(randState * 1103515245u + 12345u);
            return (int)((randState >> 16) & 0x7fff);
        }

        public float Get(float x, float y)
        {
            return PerlinNoise2D(x, y);
        }

        static float SCurve(float t) { return t * t * (3.0f - 2.0f * t); }
        static float Lerp(float t, float a, float b) { return a + t * (b - a); }

        float Noise2(float vx, float vy)
        {
            if (mStart)
            {
                randState = unchecked((uint)mSeed);
                mStart = false;
                Init();
            }

            float t = vx + N;
            int bx0 = ((int)t) & BM;
            int bx1 = (bx0 + 1) & BM;
            float rx0 = t - (int)t;
            float rx1 = rx0 - 1.0f;
            t = vy + N;
            int by0 = ((int)t) & BM;
            int by1 = (by0 + 1) & BM;
            float ry0 = t - (int)t;
            float ry1 = ry0 - 1.0f;

            int i = p[bx0];
            int j = p[bx1];
            int b00 = p[i + by0];
            int b10 = p[j + by0];
            int b01 = p[i + by1];
            int b11 = p[j + by1];

            float sx = SCurve(rx0);
            float sy = SCurve(ry0);

            float u = rx0 * g2[b00, 0] + ry0 * g2[b00, 1];
            float v = rx1 * g2[b10, 0] + ry0 * g2[b10, 1];
            float a = Lerp(sx, u, v);
            u = rx0 * g2[b01, 0] + ry1 * g2[b01, 1];
            v = rx1 * g2[b11, 0] + ry1 * g2[b11, 1];
            float b = Lerp(sx, u, v);
            return Lerp(sy, a, b);
        }

        void Init()
        {
            int i, j, k;
            for (i = 0; i < B; i++)
            {
                p[i] = i;
                g1[i] = (float)((Rand() % (B + B)) - B) / B;
                for (j = 0; j < 2; j++) g2[i, j] = (float)((Rand() % (B + B)) - B) / B;
                float s = (float)Math.Sqrt(g2[i, 0] * g2[i, 0] + g2[i, 1] * g2[i, 1]);
                s = 1.0f / s;
                g2[i, 0] *= s;
                g2[i, 1] *= s;
                for (j = 0; j < 3; j++) Rand(); // g3 (3D noise is not used)
            }
            while (--i > 0)
            {
                k = p[i];
                p[i] = p[j = Rand() % B];
                p[j] = k;
            }
            for (i = 0; i < B + 2; i++)
            {
                p[B + i] = p[i];
                g1[B + i] = g1[i];
                g2[B + i, 0] = g2[i, 0];
                g2[B + i, 1] = g2[i, 1];
            }
        }

        float PerlinNoise2D(float x, float y)
        {
            int terms = mOctaves;
            float result = 0.0f;
            float amp = mAmplitude;
            x *= mFrequency;
            y *= mFrequency;
            for (int i = 0; i < terms; i++)
            {
                result += Noise2(x, y) * amp;
                x *= 2.0f;
                y *= 2.0f;
                amp *= 0.5f;
            }
            return result;
        }
    }

    public static class ProceduralPitch
    {
        const int perlinTexW = 1600;
        const int perlinTexH = 1000;

        sealed class Sources
        {
            public PitchSourceImage seamless;
            public PitchSourceImage overlay;
            public float[] perlinTex;
            public float redToBlueRatio;
        }

        /// <summary>LCG of BluntMath.fastrandom, one per chunk (the original shares one unsynchronised global).</summary>
        sealed class FastRandom
        {
            uint seed;
            public FastRandom(uint seed) { this.seed = seed; }
            public float Next(float min, float max)
            {
                float range = max - min;
                float tmp = (seed / (uint.MaxValue * 1.0f)) * range + min;
                seed = unchecked(214013U * seed + 2531011U);
                return tmp;
            }
        }

        static float BilinearSample(float[] tex, float x, float y, int w, int h)
        {
            int intX1 = (int)MathF.Floor(x);
            int intY1 = (int)MathF.Floor(y);
            int intX2 = ((int)MathF.Floor(x) + 1) % w;
            int intY2 = ((int)MathF.Floor(y) + 1) % h;
            float x1y1 = tex[intY1 * w + intX1];
            float x2y1 = tex[intY1 * w + intX2];
            float x1y2 = tex[intY2 * w + intX1];
            float x2y2 = tex[intY2 * w + intX2];
            float xBias = x - intX1;
            float yBias = y - intY1;
            return (x1y1 * (1.0f - xBias) + x2y1 * xBias) * (1.0f - yBias) +
                   (x1y2 * (1.0f - xBias) + x2y2 * xBias) * yBias;
        }

        static void GetPitchDiffuseColor(Sources s, FastRandom rnd, float xCoord, float yCoord, out byte rOut, out byte gOut, out byte bOut)
        {
            float texMultiplier = 0.3f;
            float texScale = 0.32f;
            float randomNoiseMultiplier = 0.0f;
            float perlinNoiseMultiplier = 0.4f;
            float brightness = 2.0f;

            float contrast = 0.4f; // g <=> rb contrast. lower = less saturation, higher = greener
            float rToB = s.redToBlueRatio * 2.0f; // 0 .. 2, higher is more red, lower is more blue
            float r = ((35 - contrast * 10) * rToB) * brightness;
            float g = 46 * brightness;
            float b = ((25 - contrast * 10) * (2.0f - rToB)) * brightness;

            PitchSourceImage seamless = s.seamless;
            float seamlessX = (float)(((xCoord / pitchFullHalfW) * 0.5 + 0.5) * seamless.width * 18.0 * texScale);
            float seamlessY = (float)(((yCoord / pitchFullHalfH) * 0.5 + 0.5) * seamless.height * 12.0 * texScale);
            seamlessX = seamlessX % seamless.width;
            seamlessY = seamlessY % seamless.height;
            r = r * (1.0f - texMultiplier) + BilinearSample(seamless.r, seamlessX, seamlessY, seamless.width, seamless.height) * texMultiplier;
            g = g * (1.0f - texMultiplier) + BilinearSample(seamless.g, seamlessX, seamlessY, seamless.width, seamless.height) * texMultiplier;
            b = b * (1.0f - texMultiplier) + BilinearSample(seamless.b, seamlessX, seamlessY, seamless.width, seamless.height) * texMultiplier;

            float perlX = (float)(((xCoord / pitchFullHalfW) * 0.5 + 0.5) * perlinTexW);
            float perlY = (float)(((yCoord / pitchFullHalfH) * 0.5 + 0.5) * perlinTexH);
            float randomSpread = 2.5f;
            float randomX = rnd.Next(-1, 1);
            perlX = clamp(perlX + randomX * randomSpread, 0, perlinTexW - 1);
            float randomY = rnd.Next(-1, 1);
            perlY = clamp(perlY + randomY * randomSpread, 0, perlinTexH - 1);
            float perlinNoise = BilinearSample(s.perlinTex, perlX, perlY, perlinTexW, perlinTexH) - 0.5f;

            float randomNoise = 0.0f;
            if (randomNoiseMultiplier > 0.0f) randomNoise = rnd.Next(-1, 1);
            r += ((perlinNoise * perlinNoiseMultiplier) + (randomNoise * randomNoiseMultiplier)) * 40.0f;
            g += ((perlinNoise * perlinNoiseMultiplier) + (randomNoise * randomNoiseMultiplier)) * 40.0f;
            b += ((perlinNoise * perlinNoiseMultiplier) + (randomNoise * randomNoiseMultiplier)) * 40.0f;

            // fake ambient occlusion
            float distance = new Vector3(xCoord / pitchHalfW, yCoord / pitchHalfH, 0).GetLength();
            float darkness = 1.0f - MathF.Pow(clamp(distance * 0.7f, 0.0f, 1.0f), 1.5f) * 0.18f;
            r *= darkness;
            g *= darkness;
            b *= darkness;

            PitchSourceImage overlay = s.overlay;
            if (overlay != null)
            {
                float overlayX = (float)(((xCoord / pitchFullHalfW) * 0.5 + 0.5) * overlay.width);
                float overlayY = (float)(((yCoord / pitchFullHalfH) * 0.5 + 0.5) * overlay.height);
                float overlayAlpha = BilinearSample(overlay.a, overlayX, overlayY, overlay.width, overlay.height);
                r = (float)(r * (1.0 - overlayAlpha) + BilinearSample(overlay.r, overlayX, overlayY, overlay.width, overlay.height) * overlayAlpha);
                g = (float)(g * (1.0 - overlayAlpha) + BilinearSample(overlay.g, overlayX, overlayY, overlay.width, overlay.height) * overlayAlpha);
                b = (float)(b * (1.0 - overlayAlpha) + BilinearSample(overlay.b, overlayX, overlayY, overlay.width, overlay.height) * overlayAlpha);
            }
            rOut = (byte)clamp(r, 0, 255);
            gOut = (byte)clamp(g, 0, 255);
            bOut = (byte)clamp(b, 0, 255);
        }

        static byte GetPitchSpecularColor(Sources s, FastRandom rnd, float xCoord, float yCoord)
        {
            float baseValue = 2.0f;
            float noisefac = 18.0f;

            float perlX = (float)(((xCoord / pitchFullHalfW) * 0.5 + 0.5) * perlinTexW);
            float perlY = (float)(((yCoord / pitchFullHalfH) * 0.5 + 0.5) * perlinTexH);
            float randomSpread = 2.5f;
            float randomX = rnd.Next(-1, 1);
            perlX = clamp(perlX + randomX * randomSpread, 0, perlinTexW - 1);
            float randomY = rnd.Next(-1, 1);
            perlY = clamp(perlY + randomY * randomSpread, 0, perlinTexH - 1);
            float noise = baseValue + BilinearSample(s.perlinTex, perlX, perlY, perlinTexW, perlinTexH) * noisefac;
            return (byte)clamp(noise, 0, 255);
        }

        static float GetSmoothGrassDirection(float coord, float repeat, int transitionSharpness = 5)
        {
            float iteration = MathF.Floor(coord / repeat);
            float bias = coord - repeat * iteration; // goes from 0 to 1 over two bands
            bias = MathF.Sin(bias * 2 * pi) * 0.5f + 0.5f;
            for (int i = 0; i < transitionSharpness; i++) bias = curve(bias, 1.0f);
            // back to -1 .. 1 range
            bias *= 2.0f;
            bias -= 1.0f;
            return bias;
        }

        static void GetPitchNormalColor(FastRandom rnd, float xCoord, float yCoord, float repeatMultiplier, out byte rOut, out byte gOut, out byte bOut)
        {
            float noisefac = 0.06f;

            Vector3 normal = new Vector3(0, 0, 1);

            if (MathF.Abs(xCoord) < pitchHalfW && MathF.Abs(yCoord) < pitchHalfH)
            {
                float xRepeat = 11.0f * repeatMultiplier;
                float yRepeat = 11.0f * repeatMultiplier;
                float xStrength = 0.12f;
                float yStrength = 0.1f; // the mowing of the 'lateral' lines may undo the strength of these medial lines (original comment)

                int transitionSharpness = 5;
                if (repeatMultiplier > 0.75f) transitionSharpness = 7; // wider mow lines == more sharpening to correct for upscale
                normal += new Vector3(GetSmoothGrassDirection(yCoord / yRepeat, 1.0f, transitionSharpness) * yStrength, GetSmoothGrassDirection(xCoord / xRepeat, 1.0f, transitionSharpness) * xStrength, 0);
            }

            normal.x += rnd.Next(-1, 1) * noisefac;
            normal.y += rnd.Next(-1, 1) * noisefac;

            normal.Normalize();

            rOut = (byte)clamp((normal.x * 0.5f + 0.5f) * 255, 0, 255);
            gOut = (byte)clamp((normal.y * 0.5f + 0.5f) * 255, 0, 255);
            bOut = (byte)clamp((normal.z * 0.5f + 0.5f) * 255, 0, 255);
        }

        static PitchChunk CreateChunk(Sources s, int i, int resX, int resY, int resSpecularX, int resSpecularY, int resNormalX, int resNormalY, float grassNormalRepeatMultiplier, uint jitterSeed)
        {
            int offsetW = (i == 1 || i == 3) ? -1 : 0;
            int offsetH = (i == 1 || i == 2) ? -1 : 0;
            var rnd = new FastRandom(unchecked(jitterSeed + (uint)i * 7919u));

            var chunk = new PitchChunk
            {
                index = i,
                diffuseW = resX, diffuseH = resY, specularW = resSpecularX, specularH = resSpecularY, normalW = resNormalX, normalH = resNormalY,
                diffuse = new byte[resX * resY * 3],
                specular = new byte[resSpecularX * resSpecularY * 3],
                normal = new byte[resNormalX * resNormalY * 3],
            };

            for (int x = 0; x < resX; x++)
            {
                for (int y = 0; y < resY; y++)
                {
                    float xCoord = (float)(x / (resX * 1.0) * pitchFullHalfW + pitchFullHalfW * offsetW);
                    float yCoord = (float)(y / (resY * 1.0) * pitchFullHalfH + pitchFullHalfH * offsetH);
                    int o = (y * resX + x) * 3;
                    GetPitchDiffuseColor(s, rnd, xCoord, yCoord, out chunk.diffuse[o], out chunk.diffuse[o + 1], out chunk.diffuse[o + 2]);
                }
            }
            for (int x = 0; x < resSpecularX; x++)
            {
                for (int y = 0; y < resSpecularY; y++)
                {
                    float xCoord = (float)(x / (resSpecularX * 1.0) * pitchFullHalfW + pitchFullHalfW * offsetW);
                    float yCoord = (float)(y / (resSpecularY * 1.0) * pitchFullHalfH + pitchFullHalfH * offsetH);
                    int o = (y * resSpecularX + x) * 3;
                    byte v = GetPitchSpecularColor(s, rnd, xCoord, yCoord);
                    chunk.specular[o] = v; chunk.specular[o + 1] = v; chunk.specular[o + 2] = v;
                }
            }
            for (int x = 0; x < resNormalX; x++)
            {
                for (int y = 0; y < resNormalY; y++)
                {
                    float xCoord = (float)(x / (resNormalX * 1.0) * pitchFullHalfW + pitchFullHalfW * offsetW);
                    float yCoord = (float)(y / (resNormalY * 1.0) * pitchFullHalfH + pitchFullHalfH * offsetH);
                    int o = (y * resNormalX + x) * 3;
                    GetPitchNormalColor(rnd, xCoord, yCoord, grassNormalRepeatMultiplier, out chunk.normal[o], out chunk.normal[o + 1], out chunk.normal[o + 2]);
                }
            }
            return chunk;
        }

        /// <summary>
        /// GeneratePitch: 4 chunks (pitch_01 .. pitch_04). The original uses 2048x1024 (diffuse), 1024x512 (specular),
        /// 2048x1024 (normal) per chunk in release builds and half the diffuse size otherwise.
        /// redToBlueRatio = configuration "graphics_pitchredtoblueratio" (default 0.5).
        /// </summary>
        public static PitchChunk[] Generate(PitchSourceImage seamless, PitchSourceImage overlay, float grassNormalRepeatMultiplier,
                                            int resX, int resY, int resSpecularX, int resSpecularY, int resNormalX, int resNormalY,
                                            int seed, float redToBlueRatio = 0.5f, bool parallel = true)
        {
            var s = new Sources { seamless = seamless, overlay = overlay, redToBlueRatio = redToBlueRatio };

            float scale = 0.06f;
            var perlin1 = new Perlin(4, 0.06f * scale, 0.5f, seed); // low freq
            var perlin2 = new Perlin(4, 0.14f * scale, 0.5f, seed + 139882); // mid freq
            s.perlinTex = new float[perlinTexW * perlinTexH];

            // make sure sines are in range -1 to 1
            float noiseFactor = 0.15f; // 'random grid of canals'
            float sinScale = 4.0f; // smaller is larger (heh)
            float[] ynoise = new float[perlinTexH];
            for (int y = 0; y < perlinTexH; y++)
            {
                ynoise[y] = (MathF.Sin(y / (float)perlinTexH * 13 * sinScale) + MathF.Sin(y / (float)perlinTexH * 43 * sinScale) + MathF.Sin(y / (float)perlinTexH * 107 * sinScale) + MathF.Sin(y / (float)perlinTexH * 245 * sinScale)) * 0.25f;
            }

            for (int x = 0; x < perlinTexW; x++)
            {
                float xnoise = (MathF.Sin(x / (float)perlinTexW * 15 * sinScale) + MathF.Sin(x / (float)perlinTexW * 41 * sinScale) + MathF.Sin(x / (float)perlinTexW * 109 * sinScale) + MathF.Sin(x / (float)perlinTexW * 241 * sinScale)) * 0.25f;
                for (int y = 0; y < perlinTexH; y++)
                {
                    float noise = xnoise * 0.65f + ynoise[y] * 0.35f;
                    noise = curve(noise * 0.5f + 0.5f, 0.4f) * 2.0f - 1.0f; // compress
                    float v = perlin1.Get(x, y) * 0.4f + perlin2.Get(x, y) * 0.6f;
                    v = v * 1.7f + 0.5f; // most of perlin noise is well between -0.5 and 0.5, so expand a bit
                    v += (NormalizedClamp(noise, -0.9f, 0.9f) * 2.0f - 1.0f) * noiseFactor; // cut off on both sides, for graphics effect
                    v = clamp(v, 0.2f, 0.8f); // clamp in range; there'll be some clipping otherwise
                    v = curve(v, 0.4f);
                    s.perlinTex[y * perlinTexW + x] = v;
                }
            }

            var chunks = new PitchChunk[4];
            uint jitterSeed = unchecked((uint)seed * 2654435761u);
            if (parallel)
            {
                Parallel.For(0, 4, i => chunks[i] = CreateChunk(s, i + 1, resX, resY, resSpecularX, resSpecularY, resNormalX, resNormalY, grassNormalRepeatMultiplier, jitterSeed));
            }
            else
            {
                for (int i = 0; i < 4; i++) chunks[i] = CreateChunk(s, i + 1, resX, resY, resSpecularX, resSpecularY, resNormalX, resNormalY, grassNormalRepeatMultiplier, jitterSeed);
            }
            return chunks;
        }
    }
}
