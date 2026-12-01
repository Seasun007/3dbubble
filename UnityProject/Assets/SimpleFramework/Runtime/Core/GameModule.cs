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

        /// <summary>
        /// 全局生命周期与协程驱动宿主。
        /// </summary>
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

        /// <summary>
        /// 框架全局配置资产。
        /// </summary>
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

        /// <summary>资源模块（YooAsset 封装，自动适配微信/抖音小游戏缓存文件系统）。</summary>
        public static ResourceModule Resource => ResourceModule.Instance;

        /// <summary>纯 C# UI 窗口栈管理模块。</summary>
        public static UIModule UI => UIModule.Instance;

        /// <summary>音频播放模块（BGM / Sound / UISound）。</summary>
        public static AudioModule Audio => AudioModule.Instance;

        /// <summary>轻量计时器模块。</summary>
        public static TimerModule Timer => TimerModule.Instance;

        /// <summary>GameObject 预制体对象池模块。</summary>
        public static ObjectPoolModule Pool => ObjectPoolModule.Instance;

        /// <summary>本地持久化模块（自动适配抖音 TT.PlayerPrefs 与标准 PlayerPrefs）。</summary>
        public static SaveModule Save => SaveModule.Instance;

        /// <summary>双端小游戏平台 SDK 统一门面。</summary>
        public static SDKModule SDK => SDKModule.Instance;

        /// <summary>多渠道买量统计与埋点模块。</summary>
        public static AnalyticsModule Analytics => AnalyticsModule.Instance;

        /// <summary>当前运行的游戏项目矩阵类型。</summary>
        public static GameType CurrentGameType { get; private set; } = GameType.None;

        /// <summary>
        /// 启动初始化内核底座。
        /// </summary>
        public static void InitializeCore()
        {
            _ = Driver;
            var cfg = Settings;
            Log.EnableLog = cfg.EnableDebugLog;
            if (cfg.TargetFrameRate > 0)
            {
                Application.targetFrameRate = cfg.TargetFrameRate;
            }

            // 激活基础服务模块
            Save.Active();
            Timer.Active();
            Audio.Active();
        }

        public static void SetCurrentGameType(GameType gameType)
        {
            CurrentGameType = gameType;
            Log.Info($"[GameModule] 当前运行项目矩阵标识: {gameType}");
        }

        /// <summary>
        /// 关闭并释放所有框架模块与缓存（用于重启或退出）。
        /// </summary>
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
