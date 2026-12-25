using System;
using System.Collections.Generic;
using Overcrest.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Overcrest
{
    /// <summary>
    /// Decides how much picture the device can afford: one of four quality levels, each with a render pipeline asset of its
    /// own, and the number of lines in which the race is drawn. When the player leaves the choice to the game, it also gives
    /// way if the device cannot keep up, but only at moments when nobody is driving.
    /// </summary>
    internal sealed class Picture : IDisposable
    {
        private const int Lowest = 0, Balanced = 1, High = 2, Highest = 3;
        private const float Window = 3, Tolerance = 1.15f, SmallestShare = 0.7f, Step = 0.85f;

        private static readonly int[] Lines = { 720, 900, 1080, 1440 };
        private static readonly float[] DetailRanges = { 130, 190, 260, 340 };

        private readonly Dictionary<UniversalRenderPipelineAsset, float> _originalScales = new Dictionary<UniversalRenderPipelineAsset, float>();
        private readonly int _originalLevel = QualitySettings.GetQualityLevel();

        private int _automatic = Guess(), _level = -1, _screenHeight, _frames, _slowWindows;
        private float _share = 1, _time;
        private Settings _settings;

        public float DetailRange
        {
            get { return DetailRanges[Mathf.Max(_level, 0)]; }
        }

        public void Apply(Settings settings)
        {
            _settings = settings;
            Application.targetFrameRate = settings.Fps;
            QualitySettings.vSyncCount = 0;

            int level = Mathf.Clamp(settings.Quality >= 0 ? settings.Quality : _automatic, Lowest, Mathf.Min(Highest, QualitySettings.names.Length - 1));
            if (level != _level)
            {
                _level = level;
                QualitySettings.SetQualityLevel(level, true);
                QualitySettings.vSyncCount = 0;
            }
            ApplyScale();
        }

        /// <summary>Call once per frame. Returns true if something changed.</summary>
        public bool Watch(float seconds, bool driving)
        {
            bool changed = false;
            if (Screen.height != _screenHeight)
            {
                ApplyScale();
                changed = true;
            }
            if (_settings == null || _settings.Quality >= 0) return changed;

            if (driving)
            {
                _time += seconds;
                _frames++;
                if (_time < Window) return changed;
                bool slow = _time / _frames > Tolerance / _settings.Fps;
                _slowWindows = slow ? _slowWindows + 1 : 0;
                _time = _frames = 0;
                return changed;
            }

            _time = _frames = 0;
            if (_slowWindows < 2) return changed;
            _slowWindows = 0;
            GiveWay();
            return true;
        }

        public void Dispose()
        {
            // In the editor these are the project's own assets.
            foreach (KeyValuePair<UniversalRenderPipelineAsset, float> original in _originalScales)
            {
                if (original.Key != null) original.Key.renderScale = original.Value;
            }
            if (Application.isEditor && QualitySettings.GetQualityLevel() != _originalLevel) QualitySettings.SetQualityLevel(_originalLevel, true);
        }

        private void GiveWay()
        {
            if (_share * Step >= SmallestShare) _share *= Step;
            else if (_automatic > Lowest)
            {
                _automatic--;
                _share = 1;
            }
            Apply(_settings);
        }

        private void ApplyScale()
        {
            _screenHeight = Screen.height;
            var pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (pipeline == null || _settings == null) return;
            if (!_originalScales.ContainsKey(pipeline)) _originalScales[pipeline] = pipeline.renderScale;

            float share = _settings.Quality >= 0 ? 1 : _share;
            float scale = Mathf.Min(1, Lines[_level] / (float)Mathf.Max(1, _screenHeight)) * (float)_settings.Scale * share;
            scale = Mathf.Clamp(scale, 0.3f, 1);
            if (Mathf.Abs(pipeline.renderScale - scale) > 0.001f) pipeline.renderScale = scale;
        }

        /// <summary>A first guess from the name of the graphics chip and the amount of memory.</summary>
        private static int Guess()
        {
            if (!Application.isMobilePlatform) return Highest;
            int level = GuessByChip(SystemInfo.graphicsDeviceName);
            int memory = SystemInfo.systemMemorySize;
            if (memory < 3500) level = Lowest;
            else if (memory < 5500) level = Mathf.Min(level, Balanced);
            return level;
        }

        internal static int GuessByChip(string name)
        {
            int number = FirstNumber(name);
            if (name.Contains("Adreno")) return number >= 730 ? High : number >= 640 ? Balanced : Lowest;
            if (name.Contains("Immortalis")) return High;
            if (name.Contains("Mali")) return number >= 710 ? High : number >= 610 || number >= 76 && number <= 78 ? Balanced : Lowest;
            if (name.Contains("Xclipse")) return number >= 900 ? High : Balanced;
            if (name.Contains("Apple M")) return Highest;
            if (name.Contains("Apple")) return number >= 14 ? High : Balanced;
            return name.Contains("PowerVR") ? Lowest : Balanced;
        }

        private static int FirstNumber(string text)
        {
            int number = 0;
            bool inside = false;
            foreach (char c in text)
            {
                if (c >= '0' && c <= '9')
                {
                    number = number * 10 + (c - '0');
                    inside = true;
                }
                else if (inside) break;
            }
            return number;
        }
    }
}
