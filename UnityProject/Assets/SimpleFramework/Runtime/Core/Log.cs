using System.Diagnostics;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace SimpleFramework
{
    /// <summary>
    /// 极简日志门面，正式包可通过移除 ENABLE_LOG 宏零开销剔除普通日志。
    /// </summary>
    public static class Log
    {
        public static bool EnableLog = true;

        [Conditional("ENABLE_LOG"), Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
        public static void DebugLog(string message)
        {
            if (EnableLog) Debug.Log(message);
        }

        [Conditional("ENABLE_LOG"), Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
        public static void DebugLog(string format, params object[] args)
        {
            if (EnableLog) Debug.LogFormat(format, args);
        }

        [Conditional("ENABLE_LOG"), Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
        public static void Info(string message)
        {
            if (EnableLog) Debug.Log(message);
        }

        [Conditional("ENABLE_LOG"), Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
        public static void Info(string format, params object[] args)
        {
            if (EnableLog) Debug.LogFormat(format, args);
        }

        public static void Warning(string message)
        {
            if (EnableLog) Debug.LogWarning(message);
        }

        public static void Warning(string format, params object[] args)
        {
            if (EnableLog) Debug.LogWarningFormat(format, args);
        }

        public static void Error(string message)
        {
            Debug.LogError(message);
        }

        public static void Error(string format, params object[] args)
        {
            Debug.LogErrorFormat(format, args);
        }

        public static void Fatal(string message)
        {
            Debug.LogError($"[FATAL] {message}");
        }

        [Conditional("ENABLE_LOG"), Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
        public static void Assert(bool condition, string message = "")
        {
            if (!condition)
            {
                Debug.LogAssertion(message);
            }
        }
    }
}
