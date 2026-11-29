using System;
using UnityEngine;

namespace Attrition.Presentation
{
    [Serializable]
    public sealed class ButtonLayout
    {
        public string Id;
        public float X, Y;        // normalized screen position of the centre (0..1, origin bottom-left)
        public float Size = 1f;   // multiplier of the base button size
        public float Opacity = 0.55f;
        public bool Toggle;       // toggle vs hold (sprint, crouch, ADS)
    }

    /// <summary>
    /// Player-facing options (controls, sensitivity, graphics, audio, performance). Persisted as JSON in PlayerPrefs.
    /// No option enables any kind of aim assistance: there is none in the game.
    /// </summary>
    [Serializable]
    public sealed class GameSettings
    {
        const string Key = "attrition.settings.v1";

        public float LookSensitivity = 1f;
        public float AdsSensitivity = 0.55f;
        public float ScopeSensitivity = 0.35f;
        public float CameraSensitivity = 1f;
        public bool InvertY;
        public bool Gyroscope;
        public float GyroSensitivity = 1f;
        public bool GyroOnlyWhileAiming = true;
        public bool GyroInvertX, GyroInvertY;     // device-dependent sensor conventions (verify on hardware)
        public bool AdsToggle = true;
        public bool CrouchToggle = true;
        public bool SprintToggle = false;
        public int QualityLevel = 2;          // 0 low .. 3 ultra (adaptive manager may scale below this)
        public bool AdaptivePerformance = true;
        public bool ShowPerformanceOverlay;
        public float MasterVolume = 1f, EffectsVolume = 1f, AmbienceVolume = 0.8f, VoiceVolume = 1f;
        public float HudOpacity = 0.9f;
        // first-person comfort (all 0..1 multipliers unless noted) - reduce to avoid motion sickness
        public float ViewmodelFov = 52f;      // degrees, field of view of the arms / weapon camera
        public float WeaponSway = 1f;
        public float WeaponBob = 1f;
        public float HeadBob = 0.7f;
        public float CameraShake = 0.8f;
        public float FieldOfView = 72f;       // world camera (hip)
        public ButtonLayout[] Buttons = DefaultLayout();

        static GameSettings _current;
        public static GameSettings Current => _current ?? (_current = Load());

        public static GameSettings Load()
        {
            try
            {
                string json = PlayerPrefs.GetString(Key, string.Empty);
                if (!string.IsNullOrEmpty(json))
                {
                    var s = JsonUtility.FromJson<GameSettings>(json);
                    if (s != null && s.Buttons != null && s.Buttons.Length > 0) return s;
                }
            }
            catch (Exception e) { Debug.LogWarning("Settings could not be loaded, using defaults: " + e.Message); }
            return new GameSettings();
        }

        public void Save()
        {
            PlayerPrefs.SetString(Key, JsonUtility.ToJson(this));
            PlayerPrefs.Save();
        }

        public ButtonLayout Button(string id)
        {
            for (int i = 0; i < Buttons.Length; i++) if (Buttons[i].Id == id) return Buttons[i];
            return null;
        }

        public static ButtonLayout[] DefaultLayout() => new[]
        {
            new ButtonLayout { Id = "fire", X = 0.86f, Y = 0.30f, Size = 1.35f },
            new ButtonLayout { Id = "fire_left", X = 0.10f, Y = 0.62f, Size = 0.9f },
            new ButtonLayout { Id = "ads", X = 0.94f, Y = 0.46f, Size = 1.0f, Toggle = true },
            new ButtonLayout { Id = "reload", X = 0.76f, Y = 0.16f, Size = 0.85f },
            new ButtonLayout { Id = "jump", X = 0.94f, Y = 0.14f, Size = 0.9f },
            new ButtonLayout { Id = "crouch", X = 0.86f, Y = 0.07f, Size = 0.85f, Toggle = true },
            new ButtonLayout { Id = "prone", X = 0.76f, Y = 0.05f, Size = 0.8f },
            new ButtonLayout { Id = "sprint", X = 0.20f, Y = 0.42f, Size = 0.8f },
            new ButtonLayout { Id = "interact", X = 0.64f, Y = 0.20f, Size = 0.8f },
            new ButtonLayout { Id = "heal", X = 0.64f, Y = 0.08f, Size = 0.8f },
            new ButtonLayout { Id = "weapon", X = 0.52f, Y = 0.06f, Size = 0.8f },
        };
    }
}
