// Declarations of the few editor functions that the project uses, written down from Unity's public API reference. They
// contain no behaviour: this project only answers the question whether the editor code compiles.
using System;

namespace UnityEditor
{
    public enum MessageType { None, Info, Warning, Error }

    [AttributeUsage(AttributeTargets.Class)]
    public class InitializeOnLoadAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
    public class CustomEditor : Attribute
    {
        public CustomEditor(Type inspectedType) { }
    }

    public sealed class EditorApplication
    {
        public delegate void CallbackFunction();
        public static CallbackFunction update, delayCall;
        public static bool isPlayingOrWillChangePlaymode { get; }
        public static bool isCompiling { get; }
        public static bool isUpdating { get; }
        public static void QueuePlayerLoopUpdate() { }
    }

    public class BuildPipeline
    {
        public static bool isBuildingPlayer { get; }
    }

    public static class SessionState
    {
        public static void SetBool(string key, bool value) { }
        public static bool GetBool(string key, bool defaultValue) { return defaultValue; }
    }

    public class SceneView
    {
        public static SceneView lastActiveSceneView { get; }
        public static void RepaintAll() { }
        public void LookAt(UnityEngine.Vector3 point, UnityEngine.Quaternion direction, float newSize, bool ortho, bool instant) { }
    }

    public class SceneAsset : UnityEngine.Object { }

    public sealed class AssetDatabase
    {
        public static T LoadAssetAtPath<T>(string assetPath) where T : UnityEngine.Object { return null; }
    }

    public sealed class PlayerSettings
    {
        public static UnityEngine.ColorSpace colorSpace { get; set; }
    }

    public class EditorBuildSettingsScene
    {
        public EditorBuildSettingsScene(string path, bool enabled) { }
        public string path { get; set; }
    }

    public class EditorBuildSettings
    {
        public static EditorBuildSettingsScene[] scenes { get; set; }
    }

    public class SerializedObject
    {
        public void Update() { }
        public bool ApplyModifiedProperties() { return false; }
        public SerializedProperty FindProperty(string propertyPath) { return null; }
    }

    public class SerializedProperty
    {
        public string stringValue { get; set; }
    }

    public class Editor : UnityEngine.ScriptableObject
    {
        public SerializedObject serializedObject { get; }
        public virtual void OnInspectorGUI() { }
    }

    public sealed class EditorGUILayout
    {
        public static bool PropertyField(SerializedProperty property, params UnityEngine.GUILayoutOption[] options) { return false; }
        public static int Popup(string label, int selectedIndex, string[] displayedOptions, params UnityEngine.GUILayoutOption[] options) { return 0; }
        public static void HelpBox(string message, MessageType type) { }
    }
}

namespace UnityEditor.SceneManagement
{
    public sealed class EditorSceneManager
    {
        public static UnityEngine.SceneManagement.Scene OpenScene(string scenePath) { return default; }
    }
}
