using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace UnityEngine
{
    public enum RuntimePlatform { WindowsEditor = 7, Android = 11, LinuxPlayer = 13 }
    public enum TouchPhase { Began, Moved, Stationary, Ended, Canceled }

    public enum KeyCode
    {
        Backspace = 8, Return = 13, Escape = 27, Space = 32, A = 97, C = 99, D = 100, R = 114, S = 115, W = 119, Delete = 127, KeypadEnter = 271,
        UpArrow = 273, DownArrow = 274, RightArrow = 275, LeftArrow = 276, JoystickButton0 = 330, JoystickButton1, JoystickButton2, JoystickButton3, JoystickButton7 = 337, JoystickButton10 = 340
    }

    public struct Touch { public int fingerId { get; set; } public Vector2 position { get; set; } public TouchPhase phase { get; set; } }

    public static class Application
    {
        public static bool isPlaying { get; set; }
        public static bool isEditor { get; set; }
        public static bool isMobilePlatform { get; set; } = true;
        public static RuntimePlatform platform { get; set; } = RuntimePlatform.Android;
        public static string persistentDataPath { get; set; }
        public static int targetFrameRate { get; set; } = -1;
        /// <summary>Folder of the Unity project.</summary>
        public static string ProjectPath;
    }

    public static class Debug
    {
        public static readonly List<string> Problems = new List<string>();
        public static void Log(object m) => Console.WriteLine(m);
        public static void LogWarning(object m) => LogWarning(m, null);
        public static void LogWarning(object m, Object context) { lock (Problems) Problems.Add("warning: " + m); }
        public static void LogError(object m) { lock (Problems) Problems.Add("error: " + m); }
    }

    public static class Time
    {
        public static float deltaTime { get; set; }
        public static float unscaledDeltaTime => deltaTime;
        public static float unscaledTime { get; set; }
    }

    public static class SleepTimeout { public const int NeverSleep = -1, SystemSetting = -2; }

    public static class Screen
    {
        public static int width { get; set; } = 2400;
        public static int height { get; set; } = 1080;
        public static Rect safeArea { get; set; }
        public static int sleepTimeout { get; set; }
    }

    public static class SystemInfo
    {
        public static string graphicsDeviceName { get; set; } = "Adreno (TM) 750";
        public static int systemMemorySize { get; set; } = 11000;
    }

    /// <summary>Whatever the test puts in here is what the game reads.</summary>
    public static class Input
    {
        public static readonly List<Touch> Touches = new List<Touch>();
        public static readonly HashSet<KeyCode> Held = new HashSet<KeyCode>(), Down = new HashSet<KeyCode>();
        public static readonly Dictionary<string, float> Axes = new Dictionary<string, float> { ["Pad Stick"] = 0, ["Pad Cross"] = 0, ["Pad Gas"] = 0, ["Pad Brake"] = 0 };

        public static bool multiTouchEnabled { get; set; }
        public static bool simulateMouseWithTouches { get; set; } = true;
        public static bool mousePresent { get; set; }
        public static Vector3 mousePosition { get; set; }
        public static Vector3 acceleration { get; set; }
        public static int touchCount => Touches.Count;
        public static Touch GetTouch(int i) => Touches[i];
        public static bool GetKey(KeyCode k) => Held.Contains(k);
        public static bool GetKeyDown(KeyCode k) => Down.Contains(k);
        public static bool GetMouseButton(int b) => false;
        public static bool GetMouseButtonDown(int b) => false;
        public static bool GetMouseButtonUp(int b) => false;
        public static float GetAxisRaw(string axis) => Axes.TryGetValue(axis, out float v) ? v : throw new ArgumentException("Input Axis " + axis + " is not setup.");
    }

    public sealed class TextAsset : Object
    {
        internal byte[] Data;
        public byte[] bytes { get { Alive(); return (byte[])Data.Clone(); } }
        public string text { get { Alive(); return System.Text.Encoding.UTF8.GetString(Data); } }
    }

    public sealed class AudioClip : Object { public string Path; }
    public sealed class AudioListener : Behaviour { }

    public sealed class AudioSource : Behaviour
    {
        public AudioClip clip { get; set; }
        public bool isPlaying { get; private set; }
        public bool loop { get; set; }
        public float volume { get; set; } = 1;
        public float pitch { get; set; } = 1;
        public bool playOnAwake { get; set; } = true;
        public float spatialBlend { get; set; }
        public float dopplerLevel { get; set; } = 1;
        public int priority { get; set; } = 128;
        public bool bypassEffects { get; set; }
        public bool bypassListenerEffects { get; set; }
        public bool bypassReverbZones { get; set; }
        public int Plays;
        public void Play() { Alive(); if (clip == null) throw new InvalidOperationException("no clip"); isPlaying = true; Plays++; }
        public void Pause() { Alive(); isPlaying = false; }
    }

    /// <summary>Reads files of the project's Resources folders by path, without extension and filtered by type.</summary>
    public static class Resources
    {
        private static readonly Dictionary<string, Object> Loaded = new Dictionary<string, Object>();
        private static ILookup<string, string> _index;

        public static T Load<T>(string path) where T : Object
        {
            _index = _index ?? Index();
            string key = typeof(T).Name + ":" + path;
            if (Loaded.TryGetValue(key, out Object o) && o != null) return (T)o;
            foreach (string file in _index[path])
            {
                Object made = Make(typeof(T), file);
                if (made == null) continue;
                if (!(made is Shader)) made.name = Path.GetFileNameWithoutExtension(file);
                Loaded[key] = made;
                return (T)made;
            }
            return null;
        }

        public static void UnloadAsset(Object o) { if (o is GameObject || o is Component) throw new ArgumentException("only assets can be unloaded"); o.Kill(); }
        public static T[] FindObjectsOfTypeAll<T>() where T : Object => Object.All.OfType<T>().ToArray();

        private static ILookup<string, string> Index()
        {
            string root = Path.Combine(Application.ProjectPath, "Assets");
            return Directory.GetFiles(root, "*", SearchOption.AllDirectories).Where(f => !f.EndsWith(".meta") && f.Replace('\\', '/').Contains("/Resources/")).Select(f => f.Replace('\\', '/'))
                .ToLookup(f => { string r = f.Substring(f.LastIndexOf("/Resources/", StringComparison.Ordinal) + 11); return r.Substring(0, r.Length - Path.GetExtension(r).Length); });
        }

        private static Object Make(Type type, string file)
        {
            string ext = Path.GetExtension(file).ToLowerInvariant();
            if (type == typeof(TextAsset)) return ext == ".bytes" || ext == ".txt" ? new TextAsset { Data = File.ReadAllBytes(file) } : null;
            if (type == typeof(Texture2D)) return ext == ".png" || ext == ".jpg" ? new Texture2D { Path = file } : null;
            if (type == typeof(AudioClip)) return ext == ".wav" || ext == ".ogg" ? new AudioClip { Path = file } : null;
            if (type == typeof(Shader))
            {
                if (ext != ".shader") return null;
                string name = Regex.Match(File.ReadAllText(file), "Shader\\s+\"([^\"]+)\"").Groups[1].Value;
                return Shader.Known[name] = new Shader { name = name };
            }
            return null;
        }
    }

    /// <summary>Runs the scene: one call of Frame is one frame of the game.</summary>
    public static class SceneLoop
    {
        public static void Frame(float seconds)
        {
            Time.deltaTime = seconds;
            Time.unscaledTime += seconds;
            foreach (MonoBehaviour m in Object.All.OfType<MonoBehaviour>().ToArray()) if (!m.Dead && m.Running) m.Send("Update");
            Object.DestroyDoomed();
        }

        public static void Send(string message, params object[] arguments) { foreach (MonoBehaviour m in Object.All.OfType<MonoBehaviour>().ToArray()) if (!m.Dead && m.Running) m.Send(message, arguments); }
    }
}
