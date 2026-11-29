using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Attrition.Presentation;
using Attrition.Simulation;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace Attrition.EditorTools
{
    /// <summary>
    /// Assigns the game's audio (Assets/_Project/Art/Audio, built by Tools/ArtPipeline/audio_build.py) by naming
    /// convention to weapon definitions, the battle audio director and the player foley, and creates the audio
    /// mixer (Master > Weapons, Foley, Ambience, Voice, UI).
    /// </summary>
    public static class AudioAssets
    {
        const string Root = ArtAssetBuilder.Art + "/Audio";
        public const string MixerPath = ArtAssetBuilder.Gen + "/Audio/AttritionMixer.mixer";

        public static AudioClip[] Clips(string folder, string prefix = "")
        {
            string dir = $"{Root}/{folder}";
            if (!Directory.Exists(dir)) return new AudioClip[0];
            return Directory.GetFiles(dir, prefix + "*.ogg").OrderBy(f => f)
                .Select(f => AssetDatabase.LoadAssetAtPath<AudioClip>(f.Replace('\\', '/'))).Where(c => c != null).ToArray();
        }

        static AudioClip One(string folder, string name) => AssetDatabase.LoadAssetAtPath<AudioClip>($"{Root}/{folder}/{name}.ogg");

        public static void ApplyWeapon(WeaponDefinition d, string id)
        {
            d.ShotNear = Clips($"Weapons/{id}", $"{id}_shot_near_");
            d.ShotFar = Clips($"Weapons/{id}", $"{id}_shot_far_");
            d.ShotTailOutdoor = One($"Weapons/{id}", $"{id}_tail_out");
            d.ShotTailIndoor = One($"Weapons/{id}", $"{id}_tail_in");
            d.MagOut = One("Handling", "mag_out");
            d.MagIn = One("Handling", id == "LMG6" ? "mag_in_2" : "mag_in");
            d.Charge = One("Handling", "charge");
            d.ShellIn = id == "SG12" ? (One("Handling", "shell_in_0") ?? One("Handling", "round_in")) : One("Handling", "round_in");
            d.Pump = One("Handling", "pump");
            d.Equip = One("Handling", "click_1") ?? One("Handling", "click_0");
            d.EmptyClick = One("Handling", "click_0");
            d.ReloadClip = One("Handling", "reload_full");
            d.BoltCycle = d.Cycle == CycleStyle.Pump ? d.Pump : d.Charge;
        }

        static PlayerFoley.SurfaceSteps[] SurfaceSteps()
        {
            var map = new (SurfaceMaterial, string)[]
            {
                (SurfaceMaterial.Earth, "Earth"), (SurfaceMaterial.Foliage, "Earth"), (SurfaceMaterial.Concrete, "Concrete"), (SurfaceMaterial.Brick, "Concrete"),
                (SurfaceMaterial.Wood, "Wood"), (SurfaceMaterial.Metal, "Metal"), (SurfaceMaterial.Sandbag, "Sand"), (SurfaceMaterial.Rock, "Stone"),
                (SurfaceMaterial.Water, "Water"),
            };
            return map.Select(m => new PlayerFoley.SurfaceSteps { Material = m.Item1, Clips = Clips($"Footsteps/{m.Item2}") }).Where(s => s.Clips.Length > 0).ToArray();
        }

        public static void ApplyDirector(BattleAudioDirector a, AudioSource breathing)
        {
            a.NearMissCracks = Clips("Impacts", "crack_");
            a.BodyImpacts = Clips("Impacts", "impact_body_");
            a.SurfaceImpacts = Clips("Impacts", "impact_dirt_").Concat(Clips("Impacts", "impact_concrete_")).Concat(Clips("Impacts", "impact_wood_")).Concat(Clips("Impacts", "impact_metal_")).ToArray();
            a.DistantBattleLoop = One("Ambience", "distant_battle");
            a.AmbienceLoop = One("Ambience", "amb_wind") ?? One("Ambience", "amb_forest");
            a.Footsteps = SurfaceSteps();
            a.DefaultFootsteps = Clips("Footsteps/Earth");
            if (breathing != null)
            {
                breathing.clip = One("Foley", "breathing_tired");
                breathing.loop = true; breathing.playOnAwake = true; breathing.spatialBlend = 0f; breathing.volume = 0f;
                a.BreathingSource = breathing;
            }
            var groups = Mixer();
            if (groups.TryGetValue("Weapons", out var g)) a.OutputGroup = g;
            if (groups.TryGetValue("Ambience", out var amb)) a.AmbienceGroup = amb;
            if (breathing != null && groups.TryGetValue("Voice", out var v)) breathing.outputAudioMixerGroup = v;
        }

        public static void ApplyFoley(PlayerFoley f, AudioSource weaponSource)
        {
            f.Steps = SurfaceSteps();
            f.DefaultSteps = Clips("Footsteps/Earth");
            f.WaterSteps = Clips("Footsteps/Water");
            f.Gear = Clips("Foley", "gear_");
            f.Landing = Clips("Footsteps/Gravel");
            var groups = Mixer();
            if (f.Source != null && groups.TryGetValue("Foley", out var fg)) f.Source.outputAudioMixerGroup = fg;
            if (weaponSource != null && groups.TryGetValue("Weapons", out var wg)) weaponSource.outputAudioMixerGroup = wg;
        }

        /// <summary>Creates (once) and returns the mixer groups. Uses UnityEditor's internal AudioMixerController
        /// through reflection because Unity has no public API to create mixers; failure is non-fatal (sources then
        /// output directly to the listener and settings volumes still apply per source).</summary>
        public static Dictionary<string, AudioMixerGroup> Mixer()
        {
            var result = new Dictionary<string, AudioMixerGroup>();
            var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
            try
            {
                if (mixer == null)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(MixerPath));
                    var t = typeof(EditorWindow).Assembly.GetType("UnityEditor.Audio.AudioMixerController");
                    const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
                    var create = t.GetMethod("CreateMixerControllerAtPath", all);
                    mixer = (AudioMixer)create.Invoke(null, new object[] { MixerPath });
                    var master = t.GetProperty("masterGroup", all).GetValue(mixer);
                    var newGroup = t.GetMethods(all).First(m => m.Name == "CreateNewGroup" && m.GetParameters().Length == 2);
                    var addChild = t.GetMethods(all).First(m => m.Name == "AddChildToParent" && m.GetParameters().Length == 2);
                    foreach (var name in new[] { "Weapons", "Foley", "Ambience", "Voice", "UI" })
                    {
                        var g = newGroup.Invoke(mixer, new object[] { name, false });
                        addChild.Invoke(mixer, new[] { g, master });
                    }
                    EditorUtility.SetDirty(mixer);
                    AssetDatabase.SaveAssets();
                }
                foreach (var g in mixer.FindMatchingGroups(string.Empty)) result[g.name] = g;
            }
            catch (Exception e) { Debug.LogWarning("AudioMixer could not be created automatically (" + e.GetType().Name + ": " + e.Message + "). Create it manually at " + MixerPath); }
            return result;
        }
    }
}
