using UnityEngine;
using YooAsset;

namespace SimpleFramework
{
    [CreateAssetMenu(fileName = "FrameworkSettings", menuName = "SimpleFramework/FrameworkSettings")]
    public class FrameworkSettings : ScriptableObject
    {
        public const string EditorPlayModePrefKey = "SimpleFramework.EditorPlayMode";

        [Header("基础运行设置")]
        [Tooltip("目标帧率（小游戏与移动端推荐 60）")]
        public int TargetFrameRate = 60;

        [Tooltip("是否在正式环境输出普通日志")]
        public bool EnableDebugLog = false;

        [Header("YooAsset 资源配置")]
        [Tooltip("默认资源包名称")]
        public string DefaultPackageName = "DefaultPackage";

        [Tooltip("WebGL / 微信 / 抖音小游戏真机运行模式（默认 WebPlayMode）")]
        public EPlayMode WebGLPlayMode = EPlayMode.WebPlayMode;

        [Tooltip("普通网页 H5 WebGL 模式下是否包含 StreamingAssets 内置资源（纯远端 CDN 模式保持 false，由打包工具自动维护）")]
        public bool WebGLHasStreamingAssets = false;

        [Tooltip("Android APK / iOS / PC 真机运行模式（整包单机选 OfflinePlayMode，CDN 热更选 HostPlayMode）")]
        public EPlayMode MobilePlayMode = EPlayMode.OfflinePlayMode;

        [Tooltip("主 CDN 资源远端地址（例如 https://cdn.xxx.com/minigame/v1.0/webgl）")]
        public string HostServerURL = "http://127.0.0.1:8080";

        [Tooltip("备用 CDN 资源远端地址")]
        public string FallbackHostServerURL = "http://127.0.0.1:8080";

        [Tooltip("启动阶段需要自动预加载的 YooAsset Tag（留空则零等待直进首屏，按需边玩边下最快）")]
        public string PreloadTag = "";

        [Tooltip("引用计数归零时是否自动卸载 AssetBundle（开启可显著降低小游戏与低端机内存峰值）")]
        public bool AutoUnloadBundleWhenUnused = true;

        [Tooltip("YooAsset 异步操作每帧最大时间切片（毫秒）")]
        public long OperationMaxTimeSliceMs = 30;

        [Tooltip("最大并发下载数")]
        public int DownloadingMaxNum = 10;

        [Tooltip("下载失败重试次数")]
        public int FailedTryAgain = 3;

        [Header("HTTP 与网络头像缓存设置")]
        [Tooltip("HTTP 请求默认超时时间（秒）")]
        public int HttpTimeoutSeconds = 10;

        [Tooltip("网络头像最大内存缓存数量（超出按 LRU 自动释放 Texture2D/Sprite 显存）")]
        public int MaxAvatarCacheCount = 64;

        /// <summary>
        /// 自动按当前编译目标平台返回生效的 PlayMode（无需在打小游戏包与打 APK/iOS 包之间手动来回改配置）。
        /// </summary>
        public EPlayMode GetEffectivePlayMode()
        {
#if UNITY_EDITOR
            int savedMode = UnityEditor.EditorPrefs.GetInt(EditorPlayModePrefKey, (int)EPlayMode.EditorSimulateMode);
            return (EPlayMode)savedMode;
#elif UNITY_WEBGL
            return WebGLPlayMode;
#else
            return MobilePlayMode;
#endif
        }
    }
}
