// Minimal replacement for blunted2/src/base/log.{hpp,cpp}.
// Core has no UnityEngine reference, so log lines are forwarded to a sink that the
// Unity runtime layer installs (Debug.Log...). Default sink: nothing (fast, test friendly).

using System;

namespace GameplayFootball.Blunted
{
    public enum e_LogType
    {
        e_Notice,
        e_Warning,
        e_Error,
        e_FatalError
    }

    public static class Log
    {
        /// <summary>(type, className, methodName, message)</summary>
        public static Action<e_LogType, string, string, string> Sink;

        public static void Write(e_LogType type, string className, string methodName, string message)
        {
            Sink?.Invoke(type, className, methodName, message);
            if (type == e_LogType.e_FatalError)
            {
                throw new InvalidOperationException(className + "::" + methodName + ": " + message);
            }
        }

        public static void Notice(string className, string methodName, string message) { Write(e_LogType.e_Notice, className, methodName, message); }
        public static void Warning(string className, string methodName, string message) { Write(e_LogType.e_Warning, className, methodName, message); }
        public static void Error(string className, string methodName, string message) { Write(e_LogType.e_Error, className, methodName, message); }
        public static void Fatal(string className, string methodName, string message) { Write(e_LogType.e_FatalError, className, methodName, message); }
    }
}
