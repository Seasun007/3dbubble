using UnityEngine;

namespace SimpleFramework
{
    /// <summary>
    /// SimpleFramework 极简内核统一静态访问入口（延续 GameModule.XXX 使用手感，零反射、零冗余）。
    /// </summary>
    public static class GameModule
    {
        private static UpdateDriver _driver;
        private static FrameworkSettings _settings;

        internal static bool HasDriver => _driver != null;

        public static UpdateDriver Driver
        {
            get
            {
                if (_driver == null)
                {
                    _driver = Object.FindObjectOfType<UpdateDriver>();
                    if (_driver == null)
                    {
                        var go = new GameObject("[SimpleFramework]");
                        _driver = go.AddComponent<UpdateDriver>();
                    }
                }
                return _driver;
            }
        }

        public static FrameworkSettings Settings
        {
            get
            {
                if (_settings == null)
                {
                    _settings = Resources.Load<FrameworkSettings>("FrameworkSettings");
                    if (_settings == null)
                    {
                        _settings = ScriptableObject.CreateInstance<FrameworkSettings>();
                    }
                }
                return _settings;
            }
        }

        public static ResourceModule Resource => ResourceModule.Instance;
        public static UIModule UI => UIModule.Instance;
        public static AudioModule Audio => AudioModule.Instance;
        public static TimerModule Timer => TimerModule.Instance;
        public static ObjectPoolModule Pool => ObjectPoolModule.Instance;
        public static SaveModule Save => SaveModule.Instance;
        public static HttpModule Http => HttpModule.Instance;
        public static SDKModule SDK => SDKModule.Instance;
        public static AnalyticsModule Analytics => AnalyticsModule.Instance;

        public static GameType CurrentGameType { get; private set; } = GameType.None;

        public static void InitializeCore()
        {
            _ = Driver;
            var cfg = Settings;
            Log.EnableLog = cfg.EnableDebugLog;
            if (cfg.TargetFrameRate > 0)
            {
                Application.targetFrameRate = cfg.TargetFrameRate;
            }

            Save.Active();
            Timer.Active();
            Audio.Active();
            Http.Active();
            if (cfg.HttpTimeoutSeconds > 0) Http.DefaultTimeoutSeconds = cfg.HttpTimeoutSeconds;
            if (cfg.MaxAvatarCacheCount > 0) Http.MaxAvatarCacheCount = cfg.MaxAvatarCacheCount;
        }

        public static void SetCurrentGameType(GameType gameType)
        {
            CurrentGameType = gameType;
            Log.Info($"[GameModule] 当前运行项目矩阵标识: {gameType}");
        }

        public static void Shutdown()
        {
            Log.Info("[GameModule] Shutdown");
            SingletonSystem.ReleaseAll();
            GameEvent.ClearAll();
            ReferencePool.ClearAll();
            if (_driver != null)
            {
                _driver.ClearAllListeners();
            }
            _settings = null;
        }
    }
}
