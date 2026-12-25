using System.Collections.Generic;

namespace Overcrest.Core
{
    /// <summary>Colours of a car, the materials made from them, and those of the effects.</summary>
    public sealed class CarLook
    {
        public string Name; public uint Main, Second, Accent; public float Flake = 0.35f; public int Number;
        public static readonly CarLook[] All =
        {
            new CarLook { Name = "Signal", Main = 0xF2F3F5, Second = 0x15181D, Accent = 0xFF5A1F, Flake = 0.10f, Number = 7 },
            new CarLook { Name = "Deep Tide", Main = 0x0E4FA8, Second = 0x0B1220, Accent = 0x26E0E8, Flake = 0.65f, Number = 21 },
            new CarLook { Name = "Ember", Main = 0xB3161B, Second = 0x16090A, Accent = 0xFFC02E, Flake = 0.6f, Number = 88 },
            new CarLook { Name = "Canary", Main = 0xFFC400, Second = 0x17181A, Accent = 0x17181A, Flake = 0.15f, Number = 14 },
            new CarLook { Name = "Night Shift", Main = 0x16181C, Second = 0x08090A, Accent = 0xB6FF2E, Flake = 0.8f, Number = 3 },
            new CarLook { Name = "Aurora", Main = 0x5B2CC9, Second = 0x120A24, Accent = 0x2EF2B0, Flake = 0.75f, Number = 46 },
            new CarLook { Name = "Mint", Main = 0x7FE3C4, Second = 0x20262B, Accent = 0xFFFFFF, Flake = 0.2f, Number = 52 },
            new CarLook { Name = "Copper", Main = 0xB4622D, Second = 0x1B1410, Accent = 0xF4E3C8, Flake = 0.9f, Number = 60 },
        };

        /// <summary>The materials of one car. Paint, trim, glass and lights share a shader and differ by keyword.</summary>
        public Dictionary<Mat, MaterialDef> Materials(EnvDef e)
        {
            var d = new Dictionary<Mat, MaterialDef>(); foreach (var k in new[] { (Mat.CarPaint, "_CAR_PAINT"), (Mat.CarTrim, "_CAR_TRIM"), (Mat.CarGlass, "_CAR_GLASS"), (Mat.CarLight, "_CAR_LIGHT"), (Mat.CarDecal, "_CAR_DECAL") })
            {
                var m = k.Item1 == Mat.CarDecal ? new MaterialDef(k.Item1.ToString(), "Overcrest/CarDecal") : new MaterialDef(k.Item1.ToString(), "Overcrest/Car", k.Item2); m.Hex("_Paint", Main).Hex("_Paint2", Second).Hex("_Paint3", Accent).Set("_Look", Flake, 0.45f, Number, 0).Set("_Lights", 1, 1, 0, 0).Set("_AmbSky", e.AmbSky).Set("_AmbGround", e.AmbGround).Set("_Ghost", 0.3f, 0.8f, 1, 0.5f);
                if (k.Item1 == Mat.CarDecal) m.Tex("_MainTex", "Decals").Alpha(); if (k.Item1 == Mat.CarLight) m.NoShadow(); d[k.Item1] = m;
            }
            return d;
        }

        /// <summary>One material for all parts of a rival: a glowing outline in the colour of its paint.</summary>
        public MaterialDef GhostMaterial() { return new MaterialDef("Ghost", "Overcrest/CarGhost").Hex("_Paint", Main).Hex("_Paint3", Accent).Set("_Ghost", 1, 1, 1, 1).Alpha().Order(3010); }

        /// <summary>Tyre marks lie under everything transparent, particles float above.</summary>
        public static MaterialDef FxMaterial() { return new MaterialDef("Fx", "Overcrest/Fx").Tex("_MainTex", "Fx").Set("_Params", 1, 0, 0, 0).Alpha().Order(3020); }
        public static MaterialDef MarkMaterial() { return new MaterialDef("Marks", "Overcrest/Fx").Tex("_MainTex", "Skid").Set("_Params", 0, 0, 0, 0).Alpha().Order(2460); }
    }
}
