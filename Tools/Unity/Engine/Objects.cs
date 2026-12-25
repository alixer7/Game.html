using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace UnityEngine
{
    [Flags] public enum HideFlags { None = 0, HideInHierarchy = 1, HideInInspector = 2, DontSaveInEditor = 4, NotEditable = 8, DontSaveInBuild = 16, DontUnloadUnusedAsset = 32, DontSave = 52, HideAndDontSave = 61 }

    [AttributeUsage(AttributeTargets.Class)] public sealed class ExecuteAlways : Attribute { }
    [AttributeUsage(AttributeTargets.Class)] public sealed class DisallowMultipleComponent : Attribute { }
    [AttributeUsage(AttributeTargets.Class)] public sealed class AddComponentMenu : Attribute { public AddComponentMenu(string menuName) { } }
    [AttributeUsage(AttributeTargets.Field)] public sealed class SerializeField : Attribute { }
    public enum RuntimeInitializeLoadType { AfterSceneLoad, BeforeSceneLoad }
    [AttributeUsage(AttributeTargets.Method)] public sealed class RuntimeInitializeOnLoadMethodAttribute : Attribute { public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType type) { } }

    /// <summary>Destroyed objects compare equal to null, as in the engine, and any use of them is reported.</summary>
    public class Object
    {
        internal static readonly List<Object> All = new List<Object>();
        private static readonly List<Object> Doomed = new List<Object>();
        internal bool Dead;

        public string name { get; set; } = "";
        public HideFlags hideFlags { get; set; }

        public Object() { All.Add(this); }

        protected void Alive() { if (Dead) throw new InvalidOperationException("MissingReferenceException: '" + name + "' (" + GetType().Name + ") has been destroyed"); }

        public static bool operator ==(Object a, Object b)
        {
            bool x = a is null || a.Dead, y = b is null || b.Dead;
            return x || y ? x && y : ReferenceEquals(a, b);
        }

        public static bool operator !=(Object a, Object b) => !(a == b);

        public static void Destroy(Object o)
        {
            if (!Application.isPlaying) throw new InvalidOperationException("Destroy may not be called from edit mode! Use DestroyImmediate instead.");
            if (o != null) Doomed.Add(o);
        }

        public static void DestroyImmediate(Object o) { if (o != null) o.Kill(); }

        /// <summary>The engine does this after all updates and before anything is drawn.</summary>
        public static void DestroyDoomed() { foreach (Object o in Doomed) if (!o.Dead) o.Kill(); Doomed.Clear(); }

        internal virtual void Kill() { Dead = true; All.Remove(this); }

        public static T FindAnyObjectByType<T>() where T : Object => All.OfType<T>().FirstOrDefault(o => !(o is Component c) || c.gameObject.activeInHierarchy);
        public static IEnumerable<Object> Living => All;
    }

    public class ScriptableObject : Object
    {
        public static T CreateInstance<T>() where T : ScriptableObject => (T)Activator.CreateInstance(typeof(T));
        public static ScriptableObject CreateInstance(Type t) => (ScriptableObject)Activator.CreateInstance(t);
    }

    public class Component : Object
    {
        public GameObject gameObject { get; internal set; }
        public Transform transform => gameObject.transform;
        internal virtual void Attached() { }
    }

    public class Behaviour : Component { public bool enabled { get; set; } = true; }

    public class MonoBehaviour : Behaviour
    {
        internal bool Running;
        internal void Send(string message, params object[] arguments)
        {
            for (Type t = GetType(); t != typeof(MonoBehaviour); t = t.BaseType)
            {
                MethodInfo m = t.GetMethod(message, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly);
                if (m == null) continue;
                try { m.Invoke(this, arguments); }
                catch (TargetInvocationException e) { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException).Throw(); }
                return;
            }
        }

        private bool MayRun => Application.isPlaying || GetType().GetCustomAttribute<ExecuteAlways>() != null;
        internal override void Attached() { if (gameObject.activeInHierarchy) Start(); }
        internal void Start() { if (Running || !MayRun) return; Running = true; Send("Awake"); Send("OnEnable"); }
        internal void Stop() { if (!Running) return; Running = false; Send("OnDisable"); }
        internal override void Kill() { Stop(); base.Kill(); }
    }

    public sealed class GameObject : Object
    {
        internal readonly List<Component> Components = new List<Component>();
        private bool _active = true;
        private int _layer;

        public GameObject() : this("New Game Object") { }
        public GameObject(string name) { this.name = name; transform = new Transform { gameObject = this }; Components.Add(transform); }

        public Transform transform { get; private set; }
        public int layer { get { return _layer; } set { Alive(); _layer = value; } }
        public bool activeSelf => _active;
        public bool activeInHierarchy { get { for (Transform t = transform; !(t is null); t = t.parent) if (!t.gameObject._active) return false; return true; } }

        public void SetActive(bool value) { Alive(); if (value == _active) return; _active = value; Refresh(); }

        private void Refresh()
        {
            foreach (MonoBehaviour m in Components.OfType<MonoBehaviour>().ToArray()) if (activeInHierarchy) m.Start(); else m.Stop();
            foreach (Transform child in transform.Children.ToArray()) child.gameObject.Refresh();
        }

        public T AddComponent<T>() where T : Component
        {
            Alive();
            var c = (T)Activator.CreateInstance(typeof(T), true);
            c.gameObject = this;
            c.name = name;
            if (c is RectTransform r)
            {
                // replaces the plain transform and keeps its place in the hierarchy
                Transform old = transform;
                r.Adopt(old);
                Components[0] = r;
                transform = r;
                old.Dead = true;
                All.Remove(old);
                return c;
            }
            Components.Add(c);
            c.Attached();
            return c;
        }

        public T GetComponent<T>() where T : class => Components.OfType<T>().FirstOrDefault();

        internal override void Kill()
        {
            foreach (Transform child in transform.Children.ToArray()) child.gameObject.Kill();
            foreach (Component c in Components.ToArray()) if (!c.Dead) c.Kill();
            transform.Detach();
            base.Kill();
        }
    }

    public class Transform : Component
    {
        internal List<Transform> Children = new List<Transform>();
        private Vector3 _position, _scale = Vector3.one;
        private Quaternion _rotation = Quaternion.identity;

        public Transform parent { get; private set; }
        public Vector3 localPosition { get { return _position; } set { Alive(); _position = value; } }
        public Quaternion localRotation { get { return _rotation; } set { Alive(); _rotation = value; } }
        public Vector3 localScale { get { return _scale; } set { Alive(); _scale = value; } }

        public Vector3 lossyScale => parent is null ? _scale : Vector3.Scale(parent.lossyScale, _scale);
        public Quaternion rotation { get { return parent is null ? _rotation : parent.rotation * _rotation; } set { Alive(); _rotation = parent is null ? value : Quaternion.Inverse(parent.rotation) * value; } }
        public Vector3 position { get { return parent is null ? _position : parent.TransformPoint(_position); } set { Alive(); _position = parent is null ? value : parent.InverseTransformPoint(value); } }

        public Vector3 TransformPoint(Vector3 p) => position + rotation * Vector3.Scale(p, lossyScale);
        private Vector3 InverseTransformPoint(Vector3 p) { Vector3 q = Quaternion.Inverse(rotation) * (p - position), s = lossyScale; return new Vector3(q.x / s.x, q.y / s.y, q.z / s.z); }

        public void SetPositionAndRotation(Vector3 p, Quaternion r) { position = p; rotation = r; }

        public void SetParent(Transform p, bool worldPositionStays = true)
        {
            Alive();
            Vector3 at = position;
            Quaternion turn = rotation;
            Detach();
            parent = p;
            if (!(p is null)) p.Children.Add(this);
            if (worldPositionStays) SetPositionAndRotation(at, turn);
        }

        internal void Detach() { if (!(parent is null)) parent.Children.Remove(this); parent = null; }

        internal void Adopt(Transform old)
        {
            parent = old.parent;
            Children = old.Children;
            foreach (Transform c in Children) c.parent = this;
            if (!(parent is null)) parent.Children[parent.Children.IndexOf(old)] = this;
        }
    }

    public sealed class RectTransform : Transform
    {
        public Vector2 anchorMin { get; set; } = new Vector2(0.5f, 0.5f);
        public Vector2 anchorMax { get; set; } = new Vector2(0.5f, 0.5f);
        public Vector2 pivot { get; set; } = new Vector2(0.5f, 0.5f);
        public Vector2 sizeDelta { get; set; } = new Vector2(100, 100);
        public Vector2 anchoredPosition { get; set; }
    }
}
