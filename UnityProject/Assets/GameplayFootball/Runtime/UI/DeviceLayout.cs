// Physical screen layout for phones: sizes in millimetres (so a button is the same size under the thumb on any
// screen density), the safe area (camera hole / rounded corners), landscape lock, frame rate and render scale.
// Tuned for 19.5:9 high density phones such as a 6.8" 3120x1440 display (about 157 x 72 mm, ~500 dpi), and works on
// any other screen (tablets, desktop, the editor's device simulator).

using UnityEngine;
using UnityEngine.Rendering;

namespace GameplayFootball.Runtime
{
    public static class DeviceLayout
    {
        /// <summary>Pixels per millimetre. Screen.dpi when it is plausible, else an estimate from the screen size.</summary>
        public static float PxPerMm
        {
            get
            {
                float dpi = Screen.dpi;
                float shortSide = Mathf.Min(Screen.width, Screen.height);
                if (dpi > 50 && dpi < 1000)
                {
                    float shortMm = shortSide / dpi * 25.4f;
                    // reported dpi and the actual (possibly down-scaled) resolution disagree: trust the physical size
                    if (Application.isMobilePlatform && (shortMm < 40 || shortMm > 260)) return shortSide / 70.0f;
                    return dpi / 25.4f;
                }
                // unknown density: a phone's short side is about 70 mm, a desktop window ~ 200 mm tall
                return shortSide / (Application.isMobilePlatform ? 70.0f : 200.0f);
            }
        }

        public static float Mm(float mm) { return mm * PxPerMm; }

        /// <summary>Short side below ~110 mm: a phone (not a tablet or a desktop).</summary>
        public static bool IsPhoneSized => Mathf.Min(Screen.width, Screen.height) / PxPerMm < 110.0f;

        /// <summary>Screen.safeArea in GUI pixels (top-left origin).</summary>
        public static Rect SafeAreaGui
        {
            get
            {
                Rect s = Screen.safeArea;
                if (s.width <= 0 || s.height <= 0) return new Rect(0, 0, Screen.width, Screen.height);
                return new Rect(s.x, Screen.height - (s.y + s.height), s.width, s.height);
            }
        }

        /// <summary>The scale of the (virtual unit) menus and HUD: phones get ~400 units of height so that text stays
        /// readable on a 72 mm tall screen; larger screens 720 units.</summary>
        public static float GuiScale
        {
            get
            {
                if (IsPhoneSized) return Mathf.Max(1.0f, Screen.height / 400.0f);
                return Mathf.Max(1.0f, Screen.height / 720.0f);
            }
        }

        /// <summary>Landscape only, no screen dimming during play, the display's high refresh rate (120 Hz panels),
        /// and on phones a render scale that keeps 1440p panels smooth.</summary>
        public static void ConfigureScreen(int targetFrameRate)
        {
            if (Application.isMobilePlatform)
            {
                Screen.autorotateToPortrait = false;
                Screen.autorotateToPortraitUpsideDown = false;
                Screen.autorotateToLandscapeLeft = true;
                Screen.autorotateToLandscapeRight = true;
                Screen.orientation = ScreenOrientation.AutoRotation;
                Screen.sleepTimeout = SleepTimeout.NeverSleep;
#if ENABLE_LEGACY_INPUT_MANAGER && !ENABLE_INPUT_SYSTEM
                Input.multiTouchEnabled = true; // (the Input System reads every touch by itself)
#endif
            }
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = targetFrameRate; // Android clamps to what the panel supports
            SetRenderScale();
        }

        /// <summary>URP render scale for very high resolution phone panels (the UI stays at full resolution). Only in
        /// players: in the editor this would modify the pipeline asset on disk.</summary>
        static void SetRenderScale()
        {
            if (Application.isEditor || !Application.isMobilePlatform) return;
            RenderPipelineAsset rp = GraphicsSettings.currentRenderPipeline;
            if (rp == null) return;
            float shortSide = Mathf.Min(Screen.width, Screen.height);
            float scale = Mathf.Clamp(1080.0f / shortSide, 0.5f, 1.0f); // render ~1080p: 3120x1440 -> 0.75
            System.Reflection.PropertyInfo prop = rp.GetType().GetProperty("renderScale");
            if (prop != null && prop.CanWrite && prop.PropertyType == typeof(float)) prop.SetValue(rp, scale);
        }
    }

    /// <summary>Procedural anti-aliased textures for the overlays (no imported art needed).</summary>
    public static class UiTextures
    {
        static Texture2D disc, ring, triangle, arrow, roundRect;

        static Texture2D Make(int w, int h, System.Func<float, float, float> alpha)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    // u, v in 0..1, v = 0 at the TOP of the image as drawn by GUI.DrawTexture
                    float a = Mathf.Clamp01(alpha((x + 0.5f) / w, 1.0f - (y + 0.5f) / h));
                    pixels[y * w + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            }
            t.SetPixels32(pixels);
            t.Apply();
            return t;
        }

        /// <summary>Filled circle.</summary>
        public static Texture2D Disc => disc != null ? disc : (disc = Make(128, 128, (u, v) =>
        {
            float d = new Vector2(u - 0.5f, v - 0.5f).magnitude * 2;
            return (1 - d) * 48;
        }));

        /// <summary>Circle outline (about 12% of the radius thick).</summary>
        public static Texture2D Ring => ring != null ? ring : (ring = Make(128, 128, (u, v) =>
        {
            float d = new Vector2(u - 0.5f, v - 0.5f).magnitude * 2;
            return Mathf.Min((1 - d) * 48, (d - 0.86f) * 48);
        }));

        /// <summary>Triangle pointing down.</summary>
        public static Texture2D TriangleDown => triangle != null ? triangle : (triangle = Make(96, 96, (u, v) =>
        {
            // edges: top (v = 0.08), left and right lines meeting at the bottom centre (0.5, 0.92)
            float top = (v - 0.08f) * 60;
            float side = ((0.92f - v) * 0.5f / 0.84f - Mathf.Abs(u - 0.5f)) * 60;
            return Mathf.Min(top, side);
        }));

        /// <summary>Arrow pointing right (shaft + head), for rotation around its left end.</summary>
        public static Texture2D Arrow => arrow != null ? arrow : (arrow = Make(256, 64, (u, v) =>
        {
            float dv = Mathf.Abs(v - 0.5f);
            float headStart = 0.62f;
            if (u < headStart)
            {
                float shaft = (0.13f - dv) * 200;
                float tail = (u - 0.02f) * 200;
                return Mathf.Min(shaft, tail);
            }
            float head = ((1.0f - u) / (1.0f - headStart) * 0.48f - dv) * 200;
            return Mathf.Min(head, (0.985f - u) * 400);
        }));

        /// <summary>Rounded rectangle (for bars), stretched by GUI.DrawTexture.</summary>
        public static Texture2D RoundRect => roundRect != null ? roundRect : (roundRect = Make(64, 16, (u, v) =>
        {
            float x = Mathf.Abs(u - 0.5f) * 64, y = Mathf.Abs(v - 0.5f) * 16; // pixel distances from the centre
            float r = 7.0f;
            float dx = Mathf.Max(0, x - (32 - r)), dy = Mathf.Max(0, y - (8 - r));
            return (r - Mathf.Sqrt(dx * dx + dy * dy)) * 1.5f;
        }));
    }
}
