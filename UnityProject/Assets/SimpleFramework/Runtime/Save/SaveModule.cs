using System;
using UnityEngine;
#if UNITY_DOUYIN && !UNITY_EDITOR
using TTSDK;
#endif

namespace SimpleFramework
{
    /// <summary>
    /// 极简本地存档模块：自动适配抖音小游戏 TT.PlayerPrefs 与标准/微信 UnityEngine.PlayerPrefs，支持强类型 JSON 序列化。
    /// </summary>
    public sealed class SaveModule : Singleton<SaveModule>
    {
        public bool HasKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
#if UNITY_DOUYIN && !UNITY_EDITOR
            return TT.PlayerPrefs.HasKey(key);
#else
            return PlayerPrefs.HasKey(key);
#endif
        }

        public void SetInt(string key, int value)
        {
#if UNITY_DOUYIN && !UNITY_EDITOR
            TT.PlayerPrefs.SetInt(key, value);
#else
            PlayerPrefs.SetInt(key, value);
#endif
        }

        public int GetInt(string key, int defaultValue = 0)
        {
#if UNITY_DOUYIN && !UNITY_EDITOR
            return TT.PlayerPrefs.GetInt(key, defaultValue);
#else
            return PlayerPrefs.GetInt(key, defaultValue);
#endif
        }

        public void SetFloat(string key, float value)
        {
#if UNITY_DOUYIN && !UNITY_EDITOR
            TT.PlayerPrefs.SetFloat(key, value);
#else
            PlayerPrefs.SetFloat(key, value);
#endif
        }

        public float GetFloat(string key, float defaultValue = 0f)
        {
#if UNITY_DOUYIN && !UNITY_EDITOR
            return TT.PlayerPrefs.GetFloat(key, defaultValue);
#else
            return PlayerPrefs.GetFloat(key, defaultValue);
#endif
        }

        public void SetBool(string key, bool value) => SetInt(key, value ? 1 : 0);

        public bool GetBool(string key, bool defaultValue = false) => GetInt(key, defaultValue ? 1 : 0) != 0;

        public void SetString(string key, string value)
        {
#if UNITY_DOUYIN && !UNITY_EDITOR
            TT.PlayerPrefs.SetString(key, value ?? string.Empty);
#else
            PlayerPrefs.SetString(key, value ?? string.Empty);
#endif
        }

        public string GetString(string key, string defaultValue = "")
        {
#if UNITY_DOUYIN && !UNITY_EDITOR
            return TT.PlayerPrefs.GetString(key, defaultValue);
#else
            return PlayerPrefs.GetString(key, defaultValue);
#endif
        }

        public void SetObject<T>(string key, T data, bool saveImmediately = true) where T : class
        {
            if (string.IsNullOrEmpty(key) || data == null) return;
            try
            {
                string json = JsonUtility.ToJson(data);
                SetString(key, json);
                if (saveImmediately) Save();
            }
            catch (Exception e)
            {
                Log.Error($"[SaveModule] 序列化保存 {key} 失败: {e.Message}");
            }
        }

        public T GetObject<T>(string key) where T : class, new()
        {
            if (!HasKey(key)) return new T();
            string json = GetString(key, string.Empty);
            if (string.IsNullOrEmpty(json)) return new T();

            try
            {
                return JsonUtility.FromJson<T>(json) ?? new T();
            }
            catch (Exception e)
            {
                Log.Error($"[SaveModule] 反序列化 {key} 失败，返回默认新实例: {e.Message}");
                return new T();
            }
        }

        public void DeleteKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return;
#if UNITY_DOUYIN && !UNITY_EDITOR
            TT.PlayerPrefs.DeleteKey(key);
#else
            PlayerPrefs.DeleteKey(key);
#endif
        }

        public void DeleteAll()
        {
#if UNITY_DOUYIN && !UNITY_EDITOR
            TT.PlayerPrefs.DeleteAll();
#else
            PlayerPrefs.DeleteAll();
#endif
        }

        public void Save()
        {
#if UNITY_DOUYIN && !UNITY_EDITOR
            TT.PlayerPrefs.Save();
#else
            PlayerPrefs.Save();
#endif
        }
    }
}
