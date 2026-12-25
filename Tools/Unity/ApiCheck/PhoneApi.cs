#if UNITY_ANDROID || UNITY_IOS
namespace UnityEngine
{
    /// <summary>Only part of the engine assemblies for phones, which are not published.</summary>
    public static class Handheld
    {
        public static void Vibrate() { }
    }
}
#endif
