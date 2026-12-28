using System;
using System.Collections.Generic;

namespace Overcrest.Core
{
    /// <summary>Light, air and grading of a location.</summary>
    public sealed class EnvDef
    {
        public string Sky;
        /// <summary>Scale that undoes the square root encoding of the panorama.</summary>
        public float SkyScale = 2;
        public V3 SunDir = new V3(0.4, 0.7, 0.5).Normalized;
        public F4 Sun = new F4(3, 2.8f, 2.5f, 1);
        public F4 SunDisc = new F4(1, 0.95f, 0.85f, 0.00006f);
        /// <summary>Irradiance / pi from above and below for objects without baked light.</summary>
        public F4 AmbSky = new F4(0.35f, 0.42f, 0.62f, 1), AmbGround = new F4(0.14f, 0.14f, 0.13f, 1);
        public float Reflection = 1;
        /// <summary>Average colour of light bouncing off the ground, used by the bake.</summary>
        public F4 Bounce = new F4(0.2f, 0.2f, 0.16f, 1);
        /// <summary>Density per metre, height falloff, base height, maximum.</summary>
        public F4 Fog = new F4(0.00022f, 0.006f, 0, 0.92f);
        public F4 FogTint = new F4(0.6f, 0.7f, 0.8f, 0.3f), FogSun = new F4(0.2f, 0.18f, 0.14f, 8);
        public F4 GroundTint = new F4(0.3f, 0.36f, 0.42f, 1);
        public float Night, Wet, Snow;
        // grading
        public float Exposure = 0.783f, Contrast = 1.06f, Saturation = 1.08f, BloomThreshold = 1.1f, BloomIntensity = 0.35f, BloomScatter = 0.68f, Vignette = 0.22f;
        public F4 Filter = new F4(1, 1, 1, 1);
    }

    /// <summary>A location's look: environment plus a material for every kind of surface.</summary>
    public sealed partial class Theme
    {
        public readonly int Id;
        public readonly string Name;
        public readonly EnvDef Env = new EnvDef();
        public uint Accent, Accent2;
        public Surf Ground = Surf.Grass;
        private readonly Dictionary<Mat, MaterialDef> _mats = new Dictionary<Mat, MaterialDef>();

        private Theme(int id, string name, uint accent, uint accent2) { Id = id; Name = name; Accent = accent; Accent2 = accent2; Common(); }

        public MaterialDef Material(Mat m) { return _mats.TryGetValue(m, out MaterialDef d) ? d : _mats[Mat.Concrete]; }
        public IEnumerable<KeyValuePair<Mat, MaterialDef>> Materials { get { return _mats; } }
        private MaterialDef Add(Mat m, string shader, string keyword) { var d = keyword == null ? new MaterialDef(m.ToString(), shader) : new MaterialDef(m.ToString(), shader, keyword); _mats[m] = d; return d; }

        private void Common()
        {
            const string R = "Overcrest/Road", S = "Overcrest/Structure", G = "Overcrest/Glow";
            // _Scale: tiling per metre, normal strength, roughness range. _Mix: texture colour share, macro, wear, sparkle.
            Add(Mat.Asphalt, R, "_SURF_ASPHALT").Set("_Color", 0.050f, 0.053f, 0.060f).Set("_Color2", 0.085f, 0.088f, 0.094f).Set("_Paint", 0.72f, 0.74f, 0.76f).Tex("_ColorMap", "Asphalt_c").Tex("_DetailMap", "Asphalt_n").Set("_Scale", 0.36f, 0.85f, 0.58f, 0.95f).Set("_Mix", 1, 0.45f, 0.9f, 0);
            Add(Mat.Wet, R, "_SURF_WET").Set("_Color", 0.050f, 0.053f, 0.060f).Set("_Color2", 0.07f, 0.074f, 0.082f).Set("_Paint", 0.66f, 0.68f, 0.70f).Tex("_ColorMap", "Asphalt_c").Tex("_DetailMap", "Asphalt_n").Set("_Scale", 0.36f, 0.85f, 0.58f, 0.95f).Set("_Mix", 1, 0.45f, 0.6f, 0);
            Add(Mat.Dirt, R, "_SURF_LOOSE").Set("_Color", 0.50f, 0.42f, 0.34f).Set("_Color2", 0.30f, 0.22f, 0.15f, 0).Set("_Paint", 0.8f, 0.79f, 0.76f, 0).Tex("_ColorMap", "Dirt_c").Tex("_DetailMap", "Dirt_n").Set("_Scale", 0.22f, 1.2f, 0.75f, 1).Set("_Mix", 0.9f, 0.5f, 0.9f, 0);
            Add(Mat.Grass, R, "_SURF_LOOSE").Set("_Color", 0.60f, 0.62f, 0.45f).Set("_Color2", 0.16f, 0.19f, 0.06f, 0).Set("_Paint", 0.8f, 0.81f, 0.78f, 0).Tex("_ColorMap", "Meadow_c").Tex("_DetailMap", "Meadow_n").Set("_Scale", 0.16f, 1.2f, 0.8f, 1).Set("_Mix", 0.9f, 0.5f, 0.55f, 0);
            Add(Mat.Sand, R, "_SURF_LOOSE").Set("_Color", 0.62f, 0.56f, 0.46f).Set("_Color2", 0.50f, 0.42f, 0.30f, 0).Set("_Paint", 0.8f, 0.8f, 0.8f, 0).Tex("_ColorMap", "Beach_c").Tex("_DetailMap", "Beach_n").Set("_Scale", 0.2f, 1.3f, 0.8f, 1).Set("_Mix", 0.9f, 0.35f, 0.6f, 0.3f);
            Add(Mat.Snow, R, "_SURF_LOOSE").Set("_Color", 0.50f, 0.51f, 0.53f).Set("_Color2", 0.62f, 0.70f, 0.80f, 0).Set("_Paint", 0.05f, 0.22f, 0.62f, 0).Tex("_ColorMap", "Snow_c").Tex("_DetailMap", "Snow_n").Set("_Scale", 0.14f, 1.1f, 0.55f, 0.95f).Set("_Mix", 0.55f, 0.3f, 0.75f, 1);
            Add(Mat.Ice, R, "_SURF_ICE").Set("_Color", 0.045f, 0.16f, 0.23f).Set("_Color2", 0.20f, 0.40f, 0.48f).Tex("_ColorMap", "Ice3_c").Tex("_DetailMap", "Ice3_n").Set("_Scale", 0.12f, 0.6f, 0.05f, 0.4f).Set("_Mix", 1, 0.3f, 0.8f, 0);
            Add(Mat.Polymer, R, "_SURF_POLYMER").Hex("_Color", Accent, 0.62f).Hex("_Color2", Accent, 0.34f).Set("_Paint", 0.85f, 0.86f, 0.88f).Tex("_ColorMap", "Concrete_c").Tex("_DetailMap", "Concrete_n").Set("_Scale", 0.4f, 0.4f, 0.3f, 0.5f).Set("_Mix", 1, 0.25f, 0.6f, 0);
            Add(Mat.Mag, R, "_SURF_MAG").Set("_Color", 0.16f, 0.165f, 0.18f).Hex("_Color2", Accent2, 5).Set("_Paint", 0.7f, 0.72f, 0.75f).Tex("_ColorMap", "Concrete_c").Tex("_DetailMap", "Concrete_n").Set("_Scale", 0.5f, 0.3f, 0.3f, 0.5f).Set("_Mix", 1, 0.3f, 0.5f, 0);

            Add(Mat.Bank, R, "_SURF_BANK").Hex("_Color", Accent, 0.72f).Hex("_Color2", Accent, 0.30f).Set("_Paint", 0.80f, 0.81f, 0.82f).Tex("_ColorMap", "Asphalt_c").Tex("_DetailMap", "Asphalt_n").Set("_Scale", 0.36f, 0.55f, 0.42f, 0.72f).Set("_Mix", 1, 0.35f, 0.9f, 0);
            Add(Mat.Plate, R, "_SURF_PLATE").Set("_Color", 0.092f, 0.097f, 0.110f).Hex("_Color2", Accent, 0.9f).Set("_Paint", 0.80f, 0.81f, 0.82f).Tex("_ColorMap", "Concrete_c").Tex("_DetailMap", "Concrete_n").Set("_Scale", 0.5f, 0.35f, 0.40f, 0.62f).Set("_Mix", 1, 0.3f, 0.8f, 0);
            Add(Mat.Curb, S, "_PAT_CURB").Hex("_Color", Accent, 0.85f).Set("_Color2", 0.78f, 0.79f, 0.80f).Tex("_DetailMap", "Concrete_n").Set("_Scale", 0.6f, 0.5f, 0.5f, 0.8f).Set("_Look", 0, 3, 0.35f, 0);
            Add(Mat.Concrete, S, "_PAT_PANEL").Set("_Color", 0.36f, 0.355f, 0.345f).Tex("_DetailMap", "Concrete_n").Set("_Scale", 0.35f, 0.9f, 0.7f, 0.95f).Set("_Look", 0, 6, 0.6f, 0);
            Add(Mat.PanelLight, S, "_PAT_PANEL").Set("_Color", 0.66f, 0.67f, 0.685f).Tex("_DetailMap", "Concrete_n").Set("_Scale", 0.5f, 0.25f, 0.38f, 0.6f).Set("_Look", 0, 3, 0.42f, 0);
            Add(Mat.PanelDark, S, "_PAT_PANEL").Set("_Color", 0.042f, 0.045f, 0.052f).Tex("_DetailMap", "Concrete_n").Set("_Scale", 0.5f, 0.25f, 0.40f, 0.65f).Set("_Look", 0.1f, 3, 0.3f, 0);
            Add(Mat.PanelAccent, S, "_PAT_PANEL").Hex("_Color", Accent, 0.9f).Tex("_DetailMap", "Concrete_n").Set("_Scale", 0.5f, 0.2f, 0.32f, 0.5f).Set("_Look", 0, 3, 0.25f, 0);
            Add(Mat.Steel, S, "_PAT_PLAIN").Set("_Color", 0.46f, 0.47f, 0.49f).Tex("_DetailMap", "Concrete_n").Set("_Scale", 0.8f, 0.25f, 0.28f, 0.5f).Set("_Look", 0.85f, 3, 0.3f, 0);
            Add(Mat.Rubber, S, "_PAT_PLAIN").Set("_Color", 0.022f, 0.022f, 0.024f).Tex("_DetailMap", "Asphalt_n").Set("_Scale", 1.2f, 0.8f, 0.75f, 1).Set("_Look", 0, 3, 0.2f, 0);
            Add(Mat.Hazard, S, "_PAT_HAZARD").Set("_Color", 0.85f, 0.50f, 0.03f).Set("_Color2", 0.03f, 0.03f, 0.035f).Tex("_DetailMap", "Concrete_n").Set("_Scale", 0.6f, 0.3f, 0.4f, 0.7f).Set("_Look", 0, 3, 0.4f, 0);
            Add(Mat.Facade, S, "_PAT_FACADE").Set("_Color", 0.30f, 0.31f, 0.33f).Set("_Color2", 0.02f, 0.03f, 0.04f).Tex("_DetailMap", "Concrete_n").Set("_Scale", 0.3f, 0.3f, 0.5f, 0.8f).Set("_Look", 0, 3, 0.4f, 0);
            Add(Mat.Corrugated, S, "_PAT_CORR").Set("_Color", 0.75f, 0.75f, 0.75f).Tex("_DetailMap", "Concrete_n").Set("_Scale", 0.5f, 0.35f, 0.42f, 0.7f).Set("_Look", 0, 0.29f, 0.6f, 0);
            Add(Mat.Street, S, "_PAT_STREET").Set("_Color", 0.055f, 0.055f, 0.06f).Set("_Color2", 0.13f, 0.12f, 0.12f).Tex("_DetailMap", "Asphalt_n").Set("_Scale", 0.2f, 0.4f, 0.6f, 0.9f).Set("_Look", 0, 84, 0.4f, 20);
            Add(Mat.Fabric, S, "_PAT_PLAIN").Set("_Color", 0.8f, 0.8f, 0.8f).Tex("_DetailMap", "Asphalt_n").Set("_Scale", 1.0f, 0.2f, 0.75f, 0.95f).Set("_Look", 0, 3, 0.15f, 0);
            Add(Mat.Bark, S, "_PAT_PLAIN").Set("_Color", 0.13f, 0.095f, 0.065f).Tex("_DetailMap", "Basalt_n").Set("_Scale", 0.7f, 1.2f, 0.85f, 1).Set("_Look", 0, 3, 0.4f, 0);

            Add(Mat.Sign, S, "_PAT_PRINT").Set("_Color", 0.9f, 0.9f, 0.9f).Tex("_MainTex", "Signs").Tex("_DetailMap", "Concrete_n").Set("_Scale", 0.5f, 0, 0.6f, 0.7f).Set("_Look", 0, 3, 0, 0);
            Add(Mat.Crowd, S, "_PAT_CROWD").Set("_Color", 1, 1, 1).Tex("_MainTex", "Crowd").Tex("_DetailMap", "Concrete_n").Set("_Scale", 0.5f, 0, 0.85f, 0.95f).Set("_Look", 0, 3, 0, 0.4f);
            Basin(0.016f, 0.25f, 0.31f, 0.003f, 0.13f, 0.21f);
            Add(Mat.Lawn, S, "_PAT_LAWN").Set("_Color", 0.075f, 0.155f, 0.030f).Set("_Color2", 0.17f, 0.21f, 0.055f).Tex("_MainTex", "Grass_c").Tex("_DetailMap", "Grass_n").Set("_Scale", 0.21f, 0.9f, 0.85f, 1).Set("_Look", 0, 3, 0, 0);
            Add(Mat.Basalt, S, "_PAT_BASALT").Set("_Color", 0.105f, 0.108f, 0.118f).Set("_Color2", 0.115f, 0.135f, 0.050f).Tex("_DetailMap", "Basalt_n").Set("_Scale", 0.22f, 1.3f, 0.55f, 0.95f).Set("_Look", 0, 3.0f, 0.25f, 0);
            Add(Mat.Rock, "Overcrest/Structure", "_PAT_PLAIN").Set("_Color", 0.30f, 0.28f, 0.26f).Tex("_DetailMap", "Basalt_n").Set("_Scale", 0.3f, 1.2f, 0.8f, 1).Set("_Look", 0, 3, 0.4f, 0);

            Add(Mat.Foliage, "Overcrest/Foliage", null).Tex("_MainTex", "Foliage").Set("_Color", 1, 1, 1).Set("_Look", 0.42f, 0.8f, 0.10f, Env.Snow);

            Add(Mat.LightAccent, G, "_GLOW_STRIP").Hex("_Color", Accent).Set("_Power", 2.2f, 0.35f, 5, 1.2f).NoShadow();
            Add(Mat.LightWhite, G, "_GLOW_STRIP").Set("_Color", 1, 0.96f, 0.9f).Set("_Power", 2.4f, 0, 0, 1.2f).NoShadow();
            Add(Mat.Pad, G, "_GLOW_PAD").Set("_Power", 2.6f, 0, 1.7f, 0.5f).NoShadow();
            Add(Mat.Screen, G, "_GLOW_SCREEN").Tex("_MainTex", "Signs").Set("_Power", 1.7f, 0, 0, 0.3f);
            Add(Mat.Holo, G, "_GLOW_STRIP").Hex("_Color", Accent2).Set("_Power", 2.5f, 0.6f, 6, 0.8f).NoShadow();
            Add(Mat.Glass, "Overcrest/Glass", null).Set("_Color", 0.35f, 0.55f, 0.60f, 0.16f).Set("_Look", 1.2f, 0.25f, 0, 0).Alpha();
        }

        /// <summary>Land material: textures for three grounds and the rock underneath.</summary>
        private MaterialDef Land(string a, string b, string c, string rock, bool snow = false)
        {
            return Add(Mat.Terrain, "Overcrest/Terrain", snow ? "_LAND_SNOW" : "_LAND_PLAIN").Set("_Snow", 1000, 12, 0, 600).Tex("_LayerA", a + "_c").Tex("_LayerB", b + "_c").Tex("_LayerC", c + "_c").Tex("_Rock", rock + "_c").Tex("_NormalA", a + "_n").Tex("_NormalR", rock + "_n")
                .Set("_TintA", 1, 1, 1).Set("_TintB", 1, 1, 1).Set("_TintC", 1, 1, 1).Set("_TintR", 1, 1, 1).Set("_Tile", 0.11f, 0.13f, 0.12f, 0.07f).Set("_Slope", 0.26f, 0.42f, 1.1f, 0).Set("_Strata", 0.6f, 0.4f, 0.3f, 0.05f);
        }

        private MaterialDef Sea(float sr, float sg, float sb, float dr, float dg, float db)
        {
            return Add(Mat.Water, "Overcrest/Water", null).Set("_Shallow", sr, sg, sb).Set("_Deep", dr, dg, db).Set("_Waves", 0.021f, 0.030f, 0.34f, 0.55f).Set("_Foam", 0.82f, 0.87f, 0.9f, 1).Set("_Shore", 0.001f, 0, 0, 0).Tex("_WaveMap", "Water_n").Alpha();
        }

        /// <summary>Water in the basins of a road: small ripples and a light floor that shows through.</summary>
        private MaterialDef Basin(float sr, float sg, float sb, float dr, float dg, float db)
        {
            return Add(Mat.Pool, "Overcrest/Water", null).Set("_Shallow", sr, sg, sb, 0).Set("_Deep", dr, dg, db).Set("_Waves", 0.17f, 0.050f, 0.16f, 0.95f).Set("_Foam", 0.82f, 0.87f, 0.9f, 0.8f).Set("_Shore", 0.16f, 0.55f, 0, 0).Tex("_WaveMap", "Water_n").Alpha();
        }

        /// <summary>Falling water in the colour of the basins.</summary>
        private void Falls() { var s = Material(Mat.Water).Vectors["_Shallow"]; Add(Mat.Fall, "Overcrest/Fall", null).Set("_Body", 0.10f + s.x * 0.9f, 0.12f + s.y * 0.9f, 0.13f + s.z * 0.9f, 0.62f).Set("_Foam", 0.86f, 0.92f, 0.96f, 1).Set("_Look", 0.075f, 0.0125f, 13, 0.12f).Tex("_WaveMap", "Water_n").Alpha().NoShadow(); }

        private static F4 Rgb(float r, float g, float b, float a = 1) { return new F4(r, g, b, a); }

        public static readonly string[] Names = { "Azure Coast", "Red Mesa", "Glacier Pass", "Night Harbor", "Cloudline", "Dusk City", "Crest Arena, Midday", "Crest Arena, Golden Hour", "Crest Arena, Floodlight", "Crest Arena, Winter", "Sundown", "Daybreak", "Last Light", "After the Rain", "Mountain Air", "Royal Night" };
        /// <summary>First of the themes that are set in the arena.</summary>
        public const int ArenaFirst = 6;
        /// <summary>The one whose land lies under snow.</summary>
        public const int Snowbound = 9;
        public bool Arena { get { return Id >= ArenaFirst; } }

        public static Theme For(TrackInfo info)
        {
            // Around open grounds the third layer of the land is the woods.
            var t = Get(info.Theme, info.Accent, info.Accent2); if (info.Grounds && t.Env.Snow <= 0) t.Material(Mat.Terrain).Tex("_LayerC", "Meadow_c").Set("_TintC", 0.30f, 0.42f, 0.20f).Set("_Slope", 0.50f, 0.74f, 1.1f, 0); if (info.Grounds && info.Theme == 14) t.Material(Mat.Terrain).Set("_Slope", 0.24f, 0.44f, 1.1f, 0.25f); if (info.Grounds && info.Theme == 7) { t.Material(Mat.Terrain).Set("_TintR", 1.55f, 1.28f, 0.98f); t.Material(Mat.Rock).Set("_Color", 0.50f, 0.40f, 0.30f); } return t;
        }

        public static Theme Get(int id, uint accent = 0, uint accent2 = 0)
        {
            var t = Make(id, accent, accent2); if (t._mats.ContainsKey(Mat.Water)) t.Falls();

            // Land beside a road borrows the look of the verge, whose texture is one of its own first two.
            var verge = t.Material(RoadMesher.SurfaceMat(t.Ground));
            var land = t.Material(Mat.Terrain);
            bool second = land.Textures["_LayerB"] == verge.Textures["_ColorMap"];
            F4 colour = verge.Vectors["_Color"];
            land.Set("_Verge", colour.x, colour.y, colour.z, second ? 1 : 0).Set("_Verge2", verge.Vectors["_Color2"]).Set("_VergeMix", verge.Vectors["_Mix"]);
            return t;
        }

        private static Theme Make(int id, uint accent, uint accent2)
        {
            switch (id)
            {
                case 1: return Mesa();
                case 2: return Glacier();
                case 3: return Harbor();
                case 4: return Cloudline();
                case 5: return Dusk();
                case 6: return Midday(accent, accent2);
                case 7: return Golden(accent, accent2);
                case 8: return Floodlit(accent, accent2);
                case 9: return Winter(accent, accent2);
                case 10: return Sundown(accent, accent2);
                case 11: return Daybreak(accent, accent2);
                case 12: return LastLight(accent, accent2);
                case 13: return Clearing(accent, accent2);
                case 14: return Alpine(accent, accent2);
                case 15: return Royal(accent, accent2);
                default: return Coast();
            }
        }

        private static V3 Dir(double azimuth, double elevation)
        {
            DM.SinCos(azimuth * DM.DEG, out double s, out double c); DM.SinCos(elevation * DM.DEG, out double se, out double ce);
            return new V3(s * ce, se, c * ce);
        }

        private static Theme Coast()
        {
            var t = new Theme(0, Names[0], 0x0FB5C8, 0xFF6A3D) { Ground = Surf.Grass };
            var e = t.Env;
            e.Sky = "Coast"; e.SkyScale = 2.018f; e.SunDir = Dir(35, 44); e.Sun = Rgb(3.05f, 2.80f, 2.40f); e.AmbSky = Rgb(0.354f, 0.419f, 0.627f); e.AmbGround = Rgb(0.17f, 0.17f, 0.15f); e.Bounce = Rgb(0.20f, 0.19f, 0.14f);
            e.Fog = new F4(0.00016f, 0.0045f, 0, 0.9f); e.FogTint = Rgb(0.55f, 0.70f, 0.90f, 0.35f); e.FogSun = new F4(0.22f, 0.20f, 0.15f, 6); e.GroundTint = Rgb(0.20f, 0.33f, 0.44f); e.Exposure = 0.893f; e.Saturation = 1.16f; e.Contrast = 1.08f;
            t.Land("Grass", "Meadow", "Beach", "Limestone").Set("_TintA", 0.80f, 0.92f, 0.62f).Set("_TintB", 0.95f, 0.95f, 0.78f).Set("_TintC", 1.15f, 1.08f, 0.95f).Set("_TintR", 1.25f, 1.2f, 1.1f);
            t.Sea(0.055f, 0.46f, 0.44f, 0.008f, 0.075f, 0.15f);
            // Packed, damp sand is what the tide leaves; what stands in its hollows is the sea itself, foam and all.
            t.Material(Mat.Dirt).Set("_Color", 0.47f, 0.385f, 0.285f).Set("_Color2", 0.33f, 0.265f, 0.19f, 0).Tex("_ColorMap", "Beach_c").Tex("_DetailMap", "Beach_n").Set("_Scale", 0.16f, 1.1f, 0.8f, 1);
            t.Material(Mat.Pool).Set("_Shallow", 0.10f, 0.40f, 0.39f, 1).Set("_Deep", 0.03f, 0.17f, 0.22f).Set("_Waves", 0.075f, 0.040f, 0.20f, 0.62f).Set("_Foam", 0.85f, 0.90f, 0.92f, 0.62f);
            return t;
        }

        private static Theme Mesa()
        {
            var t = new Theme(1, Names[1], 0xFF7A1A, 0x18C7B4) { Ground = Surf.Sand };
            var e = t.Env;
            e.Sky = "Mesa"; e.SkyScale = 1.9f; e.SunDir = Dir(60, 15); e.Sun = Rgb(4.6f, 2.75f, 1.45f); e.SunDisc = new F4(1, 0.72f, 0.42f, 0.00008f); e.AmbSky = Rgb(0.45f, 0.49f, 0.60f); e.AmbGround = Rgb(0.38f, 0.25f, 0.17f); e.Bounce = Rgb(0.54f, 0.29f, 0.16f);
            e.Fog = new F4(0.00030f, 0.0045f, 0, 0.92f); e.FogTint = Rgb(0.62f, 0.42f, 0.33f, 0.35f); e.FogSun = new F4(0.75f, 0.42f, 0.18f, 7); e.GroundTint = Rgb(0.40f, 0.25f, 0.17f);
            e.Exposure = 0.955f; e.Filter = Rgb(1.03f, 1.0f, 0.96f);
            t.Material(Mat.Dirt).Set("_Color", 0.78f, 0.58f, 0.46f).Tex("_ColorMap", "Laterite_c").Tex("_DetailMap", "Laterite_n").Set("_Color2", 0.46f, 0.24f, 0.13f, 0).Set("_Strata", 0.60f, 0.46f, 0.42f, 1);
            t.Material(Mat.Sand).Set("_Color", 1.02f, 0.88f, 0.66f).Tex("_ColorMap", "Sand_c").Tex("_DetailMap", "Sand_n").Set("_Color2", 0.80f, 0.60f, 0.40f, 0);
            t.Land("Sand", "RedGround", "Laterite", "Sandstone").Set("_TintA", 1.05f, 0.80f, 0.62f).Set("_TintB", 1.0f, 0.82f, 0.70f).Set("_TintC", 0.95f, 0.78f, 0.66f).Set("_TintR", 1.15f, 0.72f, 0.50f).Set("_Slope", 0.22f, 0.36f, 1.2f, 1).Set("_Strata", 0.62f, 0.44f, 0.36f, 0.045f).Set("_Tile", 0.10f, 0.12f, 0.12f, 0.05f);
            return t;
        }

        private static Theme Glacier()
        {
            var t = new Theme(2, Names[2], 0x2C8DFF, 0xFF5A1F) { Ground = Surf.Snow };
            var e = t.Env;
            e.Sky = "Glacier"; e.SkyScale = 1.774f; e.SunDir = Dir(-40, 24); e.Sun = Rgb(3.3f, 2.85f, 2.35f); e.AmbSky = Rgb(0.367f, 0.420f, 0.573f); e.AmbGround = Rgb(0.30f, 0.34f, 0.40f); e.Bounce = Rgb(0.55f, 0.58f, 0.64f);
            e.Fog = new F4(0.00026f, 0.004f, 0, 0.92f); e.FogTint = Rgb(0.66f, 0.76f, 0.90f, 0.4f); e.FogSun = new F4(0.35f, 0.30f, 0.22f, 6); e.GroundTint = Rgb(0.62f, 0.70f, 0.80f); e.Snow = 1; e.Exposure = 0.689f;
            t.Land("Snow", "Scree", "Ice3", "DarkRock", true).Set("_TintA", 1.0f, 1.03f, 1.08f).Set("_TintB", 0.8f, 0.82f, 0.88f).Set("_TintC", 0.8f, 0.95f, 1.0f).Set("_TintR", 0.95f, 0.98f, 1.05f).Set("_Slope", 0.22f, 0.40f, 1.0f, 0.25f).Set("_Tile", 0.09f, 0.12f, 0.07f, 0.05f);
            return t;
        }

        private static Theme Harbor()
        {
            var t = new Theme(3, Names[3], 0xFF2F86, 0x18D6FF) { Ground = Surf.Asphalt };
            var e = t.Env;
            e.Sky = "Harbor"; e.SkyScale = 0.314f; e.SunDir = Dir(-60, 38); e.Sun = Rgb(0.26f, 0.33f, 0.50f); e.SunDisc = new F4(0.5f, 0.6f, 0.8f, 0.00003f); e.AmbSky = Rgb(0.050f, 0.082f, 0.128f); e.AmbGround = Rgb(0.05f, 0.046f, 0.062f); e.Bounce = Rgb(0.05f, 0.05f, 0.065f);
            e.Fog = new F4(0.00045f, 0.006f, 0, 0.9f); e.FogTint = Rgb(0.10f, 0.075f, 0.15f, 0.65f); e.FogSun = new F4(0.02f, 0.03f, 0.05f, 6); e.GroundTint = Rgb(0.02f, 0.03f, 0.05f); e.Night = 1; e.Wet = 1; e.Exposure = 1.331f; e.BloomIntensity = 0.55f; e.BloomThreshold = 0.95f; e.Contrast = 1.1f;
            t.Land("Asphalt", "Concrete", "Scree", "Concrete").Set("_TintA", 0.115f, 0.12f, 0.135f).Set("_TintB", 0.62f, 0.64f, 0.70f).Set("_TintC", 0.24f, 0.25f, 0.28f).Set("_TintR", 0.50f, 0.51f, 0.56f);
            t.Sea(0.02f, 0.06f, 0.08f, 0.004f, 0.012f, 0.022f).Set("_Waves", 0.045f, 0.022f, 0.16f, 1.6f).Set("_Foam", 0.5f, 0.55f, 0.6f, 0.15f);
            return t;
        }

        /// <summary>High above a sea of clouds, low sun, white towers.</summary>
        private static Theme Cloudline()
        {
            var t = new Theme(4, Names[4], 0xFFA51F, 0x16C6E8) { Ground = Surf.Grass };
            var e = t.Env;
            e.Sky = "Cloud"; e.SkyScale = 3.416f; e.SunDir = Dir(-35, 13); e.Sun = Rgb(4.3f, 3.0f, 1.85f); e.SunDisc = new F4(1, 0.82f, 0.55f, 0.00008f); e.AmbSky = Rgb(0.414f, 0.514f, 0.612f); e.AmbGround = Rgb(0.42f, 0.40f, 0.40f); e.Bounce = Rgb(0.62f, 0.56f, 0.50f);
            e.Fog = new F4(0.00075f, 0.022f, -8, 0.94f); e.FogTint = Rgb(0.86f, 0.80f, 0.76f, 0.55f); e.FogSun = new F4(0.75f, 0.50f, 0.26f, 6); e.GroundTint = Rgb(0.75f, 0.70f, 0.68f); e.Exposure = 0.744f; e.BloomIntensity = 0.42f;
            Add(t, Mat.Cloud, "Overcrest/Cloud").Set("_Color", 0.70f, 0.69f, 0.70f).Set("_Shade", 0.62f, 0.74f, 0.95f).Set("_Look", 0.55f, 0.85f, 3, 0.7f).NoShadow();
            t.Land("Grass", "Meadow", "Beach", "Limestone").Key("_LAND_ALPINE").Set("_Snow", 345, 26, 0, 600).Set("_TintA", 0.72f, 0.96f, 0.56f).Set("_TintB", 0.92f, 0.97f, 0.72f).Set("_TintR", 1.05f, 1.06f, 1.04f);
            t.Sea(0.10f, 0.30f, 0.36f, 0.020f, 0.085f, 0.12f).Set("_Waves", 0.045f, 0.030f, 0.16f, 0.5f);
            return t;
        }

        /// <summary>Roof tops after sunset, the city lights just coming on.</summary>
        private static Theme Dusk()
        {
            var t = new Theme(5, Names[5], 0xFF5A2A, 0x3FD0FF) { Ground = Surf.Asphalt };
            var e = t.Env;
            e.Sky = "Dusk"; e.SkyScale = 1.422f; e.SunDir = Dir(60, 9); e.Sun = Rgb(1.35f, 0.70f, 0.55f); e.SunDisc = new F4(1, 0.62f, 0.5f, 0.00004f); e.AmbSky = Rgb(0.314f, 0.284f, 0.422f); e.AmbGround = Rgb(0.11f, 0.085f, 0.095f); e.Bounce = Rgb(0.12f, 0.09f, 0.09f);
            e.Fog = new F4(0.00042f, 0.0075f, -40, 0.92f); e.FogTint = Rgb(0.50f, 0.30f, 0.36f, 0.5f); e.FogSun = new F4(0.62f, 0.27f, 0.20f, 5); e.GroundTint = Rgb(0.20f, 0.15f, 0.19f); e.Night = 0.7f; e.Exposure = 0.979f; e.BloomIntensity = 0.5f;
            t.Sea(0.03f, 0.11f, 0.16f, 0.008f, 0.026f, 0.045f).Set("_Waves", 0.045f, 0.022f, 0.16f, 0.9f).Set("_Foam", 0.5f, 0.55f, 0.6f, 0.2f); t.Land("Asphalt", "Concrete", "Concrete", "Concrete").Key("_LAND_TOWN").Set("_Snow", 84, 20, 0, 0).Set("_TintA", 0.16f, 0.155f, 0.165f).Set("_TintB", 1.30f, 1.24f, 1.24f).Set("_TintC", 0.72f, 0.74f, 0.80f).Set("_TintR", 1.12f, 1.16f, 1.26f);
            return t;
        }

        // ---------------------------------------------------------------- the arena at different hours

        private static uint Or(uint a, uint b) { return a != 0 ? a : b; }
        /// <summary>Turf on the track is as well kept as the lawn around it: mown in bands, chalk at the edges. Clay and snow get edge lines too.</summary>
        private void Turf(float r, float g, float b)
        {
            var shallow = Material(Mat.Water).Vectors["_Shallow"]; Material(Mat.Water).Set("_Shallow", shallow.x, shallow.y, shallow.z, 0);
            Material(Mat.Grass).Set("_Color", r, g, b).Set("_Color2", r * 0.27f, g * 0.29f, b * 0.14f, 1).Set("_Paint", 0.80f, 0.82f, 0.78f, 1).Tex("_ColorMap", "Grass_c").Tex("_DetailMap", "Grass_n").Set("_Scale", 0.26f, 1.0f, 0.8f, 1);
            Material(Mat.Dirt).Set("_Paint", 0.80f, 0.78f, 0.74f, 1);
        }

        private static Theme Midday(uint a, uint b)
        {
            var t = new Theme(6, Names[6], Or(a, 0x10B7FF), Or(b, 0xFF7A1F)) { Ground = Surf.Grass };
            var e = t.Env;
            e.Sky = "Coast"; e.SkyScale = 2.018f; e.SunDir = Dir(38, 52); e.Sun = Rgb(3.05f, 2.84f, 2.50f); e.AmbSky = Rgb(0.354f, 0.419f, 0.590f); e.AmbGround = Rgb(0.19f, 0.19f, 0.18f); e.Bounce = Rgb(0.20f, 0.20f, 0.16f);
            e.Fog = new F4(0.00022f, 0.0040f, 0, 0.9f); e.FogTint = Rgb(0.60f, 0.72f, 0.88f, 0.45f); e.FogSun = new F4(0.20f, 0.18f, 0.14f, 6); e.GroundTint = Rgb(0.22f, 0.28f, 0.30f); e.Exposure = 0.88f; e.Saturation = 1.14f; e.Contrast = 1.08f;
            t.Land("Grass", "Meadow", "Beach", "Limestone").Set("_TintA", 0.80f, 0.92f, 0.62f).Set("_TintB", 0.95f, 0.95f, 0.78f); t.Sea(0.045f, 0.36f, 0.36f, 0.010f, 0.085f, 0.13f).Set("_Waves", 0.045f, 0.040f, 0.16f, 0.6f);
            t.Turf(0.56f, 0.86f, 0.42f);
            return t;
        }

        private static Theme Golden(uint a, uint b)
        {
            var t = new Theme(7, Names[7], Or(a, 0xFF6A1A), Or(b, 0x22B8D8)) { Ground = Surf.Grass };
            var e = t.Env;
            e.Sky = "Mesa"; e.SkyScale = 1.9f; e.SunDir = Dir(60, 27); e.Sun = Rgb(4.4f, 2.85f, 1.60f); e.SunDisc = new F4(1, 0.72f, 0.42f, 0.00008f); e.AmbSky = Rgb(0.36f, 0.38f, 0.50f); e.AmbGround = Rgb(0.24f, 0.18f, 0.15f); e.Bounce = Rgb(0.28f, 0.20f, 0.13f);
            e.Fog = new F4(0.00034f, 0.0040f, 0, 0.92f); e.FogTint = Rgb(0.66f, 0.47f, 0.36f, 0.5f); e.FogSun = new F4(0.70f, 0.42f, 0.18f, 6); e.GroundTint = Rgb(0.34f, 0.25f, 0.20f); e.Exposure = 0.93f; e.Filter = Rgb(1.03f, 1.0f, 0.96f); e.BloomIntensity = 0.42f; e.Night = 0.15f;
            t.Material(Mat.Dirt).Set("_Color", 0.78f, 0.58f, 0.46f).Tex("_ColorMap", "Laterite_c").Tex("_DetailMap", "Laterite_n").Set("_Color2", 0.46f, 0.24f, 0.13f, 0);
            t.Material(Mat.Lawn).Set("_Color", 0.105f, 0.150f, 0.032f).Set("_Color2", 0.23f, 0.20f, 0.060f);
            t.Land("Grass", "Meadow", "Beach", "Limestone").Set("_TintA", 0.95f, 0.90f, 0.58f).Set("_TintB", 1.05f, 0.95f, 0.72f); t.Sea(0.06f, 0.20f, 0.20f, 0.020f, 0.055f, 0.075f).Set("_Waves", 0.045f, 0.040f, 0.16f, 0.6f);
            t.Turf(1.02f, 1.20f, 0.56f);
            return t;
        }

        /// <summary>Night under floodlights: the lamps on the ring act as one strong light from high up.</summary>
        private static Theme Floodlit(uint a, uint b)
        {
            var t = new Theme(8, Names[8], Or(a, 0x8A3BFF), Or(b, 0x19E0C8)) { Ground = Surf.Grass };
            var e = t.Env;
            e.Sky = "Evening"; e.SkyScale = 0.85f; e.SunDir = Dir(-35, 58); e.Sun = Rgb(1.42f, 1.50f, 1.62f); e.SunDisc = new F4(0, 0, 0, 0.00003f); e.AmbSky = Rgb(0.150f, 0.165f, 0.205f); e.AmbGround = Rgb(0.085f, 0.085f, 0.095f); e.Bounce = Rgb(0.09f, 0.095f, 0.10f);
            e.Fog = new F4(0.00042f, 0.0045f, 0, 0.9f); e.FogTint = Rgb(0.13f, 0.135f, 0.20f, 0.8f); e.FogSun = new F4(0.03f, 0.035f, 0.045f, 4); e.GroundTint = Rgb(0.04f, 0.045f, 0.06f); e.Night = 1; e.Exposure = 1.18f; e.BloomIntensity = 0.55f; e.BloomThreshold = 1.0f; e.Contrast = 1.10f; e.Saturation = 1.12f;
            t.Material(Mat.Crowd).Set("_Look", 0, 3, 0, 1.5f);
            t.Land("Grass", "Meadow", "Beach", "Limestone").Set("_TintA", 0.80f, 0.92f, 0.62f).Set("_TintB", 0.95f, 0.95f, 0.78f); t.Sea(0.02f, 0.07f, 0.09f, 0.005f, 0.018f, 0.030f).Set("_Waves", 0.045f, 0.022f, 0.16f, 0.9f).Set("_Foam", 0.5f, 0.55f, 0.6f, 0.15f);
            t.Turf(0.50f, 0.78f, 0.42f);
            return t;
        }

        /// <summary>Night in a garden: the last light far away, a moon that is just enough to see by, and lanterns for everything else.</summary>
        private static Theme Royal(uint a, uint b)
        {
            var t = new Theme(15, Names[15], Or(a, 0xFFB52E), Or(b, 0x8A3BFF)) { Ground = Surf.Grass };
            var e = t.Env;
            e.Sky = "Evening"; e.SkyScale = 0.20f; e.SunDir = Dir(148, 46); e.Sun = Rgb(0.34f, 0.43f, 0.68f); e.SunDisc = new F4(0, 0, 0, 0.00003f); e.AmbSky = Rgb(0.075f, 0.092f, 0.155f); e.AmbGround = Rgb(0.040f, 0.040f, 0.058f); e.Bounce = Rgb(0.05f, 0.05f, 0.06f);
            e.Fog = new F4(0.00050f, 0.0045f, 0, 0.9f); e.FogTint = Rgb(0.030f, 0.038f, 0.085f, 0.8f); e.FogSun = new F4(0.012f, 0.014f, 0.022f, 4); e.GroundTint = Rgb(0.010f, 0.012f, 0.020f); e.Night = 1; e.Exposure = 1.25f; e.BloomIntensity = 0.70f; e.BloomThreshold = 0.95f; e.Contrast = 1.08f; e.Saturation = 1.12f;
            t.Material(Mat.Crowd).Set("_Look", 0, 3, 0, 1.5f);
            t.Land("Grass", "Meadow", "Beach", "Limestone").Set("_TintA", 0.80f, 0.92f, 0.62f).Set("_TintB", 0.95f, 0.95f, 0.78f); t.Sea(0.010f, 0.030f, 0.050f, 0.003f, 0.009f, 0.020f).Set("_Waves", 0.045f, 0.022f, 0.16f, 0.9f).Set("_Foam", 0.3f, 0.32f, 0.4f, 0.15f);
            t.Turf(0.62f, 0.90f, 0.50f); t.Material(Mat.Pool).Set("_Shallow", 0.012f, 0.040f, 0.060f, 1).Set("_Deep", 0.004f, 0.014f, 0.026f).Set("_Foam", 0.3f, 0.34f, 0.42f, 0.5f);
            t.Material(Mat.Facade).Set("_Color", 0.50f, 0.46f, 0.41f).Set("_Look", 0, 3, 0.25f, 1);
            return t;
        }

        private static Theme Winter(uint a, uint b)
        {
            var t = new Theme(9, Names[9], Or(a, 0xFF3355), Or(b, 0x2C8DFF)) { Ground = Surf.Snow };
            var e = t.Env;
            e.Sky = "Glacier"; e.SkyScale = 1.774f; e.SunDir = Dir(-40, 30); e.Sun = Rgb(3.2f, 2.85f, 2.42f); e.AmbSky = Rgb(0.367f, 0.420f, 0.573f); e.AmbGround = Rgb(0.30f, 0.34f, 0.40f); e.Bounce = Rgb(0.50f, 0.53f, 0.60f);
            e.Fog = new F4(0.00036f, 0.0040f, 0, 0.92f); e.FogTint = Rgb(0.68f, 0.77f, 0.90f, 0.5f); e.FogSun = new F4(0.30f, 0.26f, 0.20f, 6); e.GroundTint = Rgb(0.55f, 0.62f, 0.72f); e.Snow = 1; e.Exposure = 0.72f;
            t.Land("Snow", "Scree", "Ice3", "DarkRock", true).Set("_TintA", 1.0f, 1.03f, 1.08f).Set("_TintB", 0.8f, 0.82f, 0.88f).Set("_TintC", 0.8f, 0.95f, 1.0f).Set("_TintR", 0.95f, 0.98f, 1.05f).Set("_Slope", 0.22f, 0.40f, 1.0f, 0.25f).Set("_Tile", 0.09f, 0.12f, 0.07f, 0.05f);
            t.Sea(0.10f, 0.30f, 0.38f, 0.020f, 0.085f, 0.13f).Set("_Waves", 0.045f, 0.030f, 0.16f, 0.5f);
            t.Material(Mat.Snow).Set("_Paint", 0.05f, 0.22f, 0.62f, 1); t.Material(Mat.Dirt).Set("_Paint", 0.80f, 0.78f, 0.74f, 1);
            return t;
        }

        /// <summary>The sun just above the horizon, lamps already lit.</summary>
        private static Theme Sundown(uint a, uint b)
        {
            var t = new Theme(10, Names[10], Or(a, 0xFF4F6A), Or(b, 0x2BC4FF)) { Ground = Surf.Grass };
            var e = t.Env;
            e.Sky = "Dusk"; e.SkyScale = 1.55f; e.SunDir = Dir(60, 15); e.Sun = Rgb(2.9f, 1.55f, 1.05f); e.SunDisc = new F4(1, 0.62f, 0.45f, 0.00005f); e.AmbSky = Rgb(0.36f, 0.33f, 0.50f); e.AmbGround = Rgb(0.17f, 0.13f, 0.14f); e.Bounce = Rgb(0.17f, 0.12f, 0.11f);
            e.Fog = new F4(0.00036f, 0.0050f, 0, 0.92f); e.FogTint = Rgb(0.56f, 0.36f, 0.40f, 0.5f); e.FogSun = new F4(0.72f, 0.33f, 0.20f, 6); e.GroundTint = Rgb(0.24f, 0.19f, 0.22f); e.Night = 0.55f; e.Exposure = 0.98f; e.BloomIntensity = 0.48f; e.Saturation = 1.08f; e.Contrast = 1.06f;
            t.Material(Mat.Lawn).Set("_Color", 0.090f, 0.135f, 0.036f).Set("_Color2", 0.19f, 0.19f, 0.070f);
            t.Land("Grass", "Meadow", "Beach", "Limestone").Set("_TintA", 0.86f, 0.88f, 0.62f).Set("_TintB", 0.98f, 0.92f, 0.76f); t.Sea(0.10f, 0.16f, 0.22f, 0.030f, 0.045f, 0.085f).Set("_Waves", 0.045f, 0.036f, 0.16f, 0.6f);
            t.Turf(0.82f, 1.02f, 0.52f);
            return t;
        }

        /// <summary>Early light, mist in the valleys, everything still a little wet.</summary>
        private static Theme Daybreak(uint a, uint b)
        {
            var t = new Theme(11, Names[11], Or(a, 0x00B8A9), Or(b, 0xFFB02E)) { Ground = Surf.Grass };
            var e = t.Env;
            e.Sky = "Cloud"; e.SkyScale = 2.7f; e.SunDir = Dir(112, 24); e.Sun = Rgb(3.9f, 2.95f, 2.0f); e.SunDisc = new F4(1, 0.84f, 0.6f, 0.00006f); e.AmbSky = Rgb(0.40f, 0.49f, 0.60f); e.AmbGround = Rgb(0.22f, 0.22f, 0.20f); e.Bounce = Rgb(0.24f, 0.23f, 0.18f);
            e.Fog = new F4(0.00062f, 0.0105f, 0, 0.92f); e.FogTint = Rgb(0.80f, 0.80f, 0.80f, 0.5f); e.FogSun = new F4(0.62f, 0.44f, 0.25f, 6); e.GroundTint = Rgb(0.34f, 0.38f, 0.36f); e.Exposure = 0.80f; e.BloomIntensity = 0.40f; e.Saturation = 1.12f; e.Contrast = 1.06f;
            t.Material(Mat.Lawn).Set("_Color", 0.085f, 0.170f, 0.040f).Set("_Color2", 0.17f, 0.22f, 0.065f);
            t.Land("Grass", "Meadow", "Beach", "Limestone").Set("_TintA", 0.78f, 0.95f, 0.60f).Set("_TintB", 0.92f, 0.98f, 0.76f).Set("_TintR", 1.02f, 0.98f, 0.92f); t.Sea(0.04f, 0.30f, 0.32f, 0.010f, 0.070f, 0.10f).Set("_Waves", 0.045f, 0.040f, 0.16f, 0.6f);
            t.Turf(0.54f, 0.88f, 0.42f);
            return t;
        }

        /// <summary>The sun a hand's breadth above the hills: everything upright throws a shadow as long as a street.</summary>
        private static Theme LastLight(uint a, uint b)
        {
            var t = new Theme(12, Names[12], Or(a, 0xFF8A1F), Or(b, 0x2FB6FF)) { Ground = Surf.Grass };
            var e = t.Env;
            e.Sky = "Mesa"; e.SkyScale = 1.75f; e.SunDir = Dir(60, 12.5); e.Sun = Rgb(5.4f, 2.85f, 1.30f); e.SunDisc = new F4(1, 0.66f, 0.34f, 0.00012f); e.AmbSky = Rgb(0.34f, 0.35f, 0.50f); e.AmbGround = Rgb(0.20f, 0.15f, 0.14f); e.Bounce = Rgb(0.24f, 0.16f, 0.11f);
            e.Fog = new F4(0.00036f, 0.0040f, 0, 0.92f); e.FogTint = Rgb(0.66f, 0.43f, 0.33f, 0.5f); e.FogSun = new F4(0.86f, 0.42f, 0.15f, 6); e.GroundTint = Rgb(0.34f, 0.24f, 0.20f); e.Exposure = 0.90f; e.Filter = Rgb(1.03f, 1.0f, 0.97f); e.BloomIntensity = 0.44f; e.Night = 0.3f; e.Saturation = 1.10f; e.Contrast = 1.07f;
            t.Material(Mat.Dirt).Set("_Color", 0.80f, 0.62f, 0.48f).Tex("_ColorMap", "Laterite_c").Tex("_DetailMap", "Laterite_n").Set("_Color2", 0.46f, 0.25f, 0.14f, 0);
            t.Material(Mat.Lawn).Set("_Color", 0.095f, 0.150f, 0.036f).Set("_Color2", 0.20f, 0.20f, 0.062f);
            t.Land("Grass", "Meadow", "Beach", "Limestone").Set("_TintA", 0.78f, 0.90f, 0.58f).Set("_TintB", 0.96f, 0.93f, 0.74f); t.Sea(0.07f, 0.20f, 0.22f, 0.024f, 0.055f, 0.080f).Set("_Waves", 0.045f, 0.038f, 0.16f, 0.6f);
            t.Turf(0.72f, 1.02f, 0.50f);
            return t;
        }

        /// <summary>The shower has passed: towers of cloud, hard white light between them, black rock that is still damp.</summary>
        private static Theme Clearing(uint a, uint b)
        {
            var t = new Theme(13, Names[13], Or(a, 0xFFC61A), Or(b, 0xFF4A2E)) { Ground = Surf.Grass };
            var e = t.Env;
            e.Sky = "Clearing"; e.SkyScale = 2.383f; e.SunDir = Dir(222, 43); e.Sun = Rgb(3.5f, 3.2f, 2.75f); e.AmbSky = Rgb(0.385f, 0.430f, 0.500f); e.AmbGround = Rgb(0.17f, 0.18f, 0.18f); e.Bounce = Rgb(0.17f, 0.18f, 0.15f);
            e.Fog = new F4(0.00026f, 0.0050f, 0, 0.9f); e.FogTint = Rgb(0.60f, 0.68f, 0.74f, 0.45f); e.FogSun = new F4(0.26f, 0.23f, 0.17f, 6); e.GroundTint = Rgb(0.20f, 0.25f, 0.26f); e.Exposure = 0.80f; e.Saturation = 1.16f; e.Contrast = 1.10f; e.BloomIntensity = 0.38f;
            t.Material(Mat.Dirt).Set("_Color", 0.66f, 0.36f, 0.27f).Tex("_ColorMap", "Laterite_c").Tex("_DetailMap", "Laterite_n").Set("_Color2", 0.30f, 0.10f, 0.060f, 0);
            t.Material(Mat.Plate).Set("_Color", 0.092f, 0.096f, 0.106f).Set("_Scale", 0.5f, 0.55f, 0.34f, 0.66f).Set("_Mix", 1, 0.3f, 0.8f, 1); t.Material(Mat.Rock).Set("_Color", 0.13f, 0.13f, 0.14f);
            t.Material(Mat.Lawn).Set("_Color", 0.085f, 0.175f, 0.034f).Set("_Color2", 0.20f, 0.25f, 0.055f);
            t.Land("Grass", "Meadow", "Beach", "Basalt").Set("_TintA", 0.82f, 0.98f, 0.52f).Set("_TintB", 0.95f, 1.0f, 0.62f).Set("_TintC", 0.21f, 0.215f, 0.225f).Set("_TintR", 0.42f, 0.42f, 0.45f); t.Material(Mat.Sand).Set("_Color", 0.135f, 0.138f, 0.145f).Set("_Color2", 0.085f, 0.088f, 0.095f, 0); t.Sea(0.030f, 0.28f, 0.31f, 0.007f, 0.066f, 0.105f).Set("_Waves", 0.045f, 0.040f, 0.16f, 0.6f);
            t.Turf(0.62f, 0.95f, 0.36f);
            return t;
        }

        /// <summary>Thin air and a deep sky over a mountain that is green at its foot and white on top.</summary>
        private static Theme Alpine(uint a, uint b)
        {
            var t = new Theme(14, Names[14], Or(a, 0xE8308C), Or(b, 0x21B7FF)) { Ground = Surf.Grass };
            var e = t.Env;
            e.Sky = "Summit"; e.SkyScale = 2.282f; e.SunDir = Dir(142, 33); e.Sun = Rgb(3.75f, 3.4f, 2.9f); e.AmbSky = Rgb(0.31f, 0.43f, 0.70f); e.AmbGround = Rgb(0.20f, 0.20f, 0.19f); e.Bounce = Rgb(0.19f, 0.19f, 0.16f);
            e.Fog = new F4(0.00024f, 0.0042f, 0, 0.9f); e.FogTint = Rgb(0.58f, 0.70f, 0.86f, 0.45f); e.FogSun = new F4(0.24f, 0.22f, 0.18f, 6); e.GroundTint = Rgb(0.22f, 0.26f, 0.24f); e.Exposure = 0.78f; e.Saturation = 1.12f; e.Contrast = 1.08f; e.BloomIntensity = 0.36f;
            t.Material(Mat.Dirt).Set("_Color", 0.62f, 0.33f, 0.22f).Tex("_ColorMap", "Laterite_c").Tex("_DetailMap", "Laterite_n").Set("_Color2", 0.30f, 0.11f, 0.065f, 0);
            t.Land("Grass", "Meadow", "Scree", "Limestone").Key("_LAND_ALPINE").Set("_Snow", 62, 9, 130, 560).Set("_TintA", 0.54f, 1.00f, 1.55f).Set("_TintB", 0.50f, 0.80f, 1.45f).Set("_TintR", 0.76f, 0.78f, 0.84f); t.Sea(0.04f, 0.34f, 0.38f, 0.008f, 0.075f, 0.13f).Set("_Waves", 0.045f, 0.040f, 0.16f, 0.6f);
            t.Turf(0.62f, 0.95f, 0.36f);
            return t;
        }

        private static MaterialDef Add(Theme t, Mat m, string shader) { return t.Add(m, shader, null); }
    }
}
