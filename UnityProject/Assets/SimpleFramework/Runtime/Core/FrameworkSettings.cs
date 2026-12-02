using UnityEngine;
using YooAsset;

namespace SimpleFramework
{
    /// <summary>
    /// 统一资源加载与打包拷贝策略（单一配置同时决定运行时从哪加载、以及打包时是否自动拷入 StreamingAssets）。
    /// </summary>
    public enum EResourceLoadSource
    {
        /// <summary>
        /// 从 StreamingAssets 包内加载：打包自动清空并全量拷入 StreamingAssets，运行时无需 CDN。
        /// </summary>
        StreamingAssets = 0,

        /// <summary>
        /// 从远端 CDN 加载（默认推荐小游戏）：打包不拷入 StreamingAssets 并自动清理残留，运行时全走 CDN + 本地沙盒缓存。
        /// </summary>
        RemoteCDN = 1,

        /// <summary>
        /// 首包 Tag 进包 + 其余走 CDN（适用于大型 APK/iOS 热更包）：打包仅拷贝指定 Tag 至 StreamingAssets，其余走 CDN。
        /// </summary>
        HybridTagAndCDN = 2,
    }

    [CreateAssetMenu(fileName = "FrameworkSettings", menuName = "SimpleFramework/FrameworkSettings")]
    public class FrameworkSettings : ScriptableObject
    {
        public const string EditorSimulatePrefKey = "SimpleFramework.EditorUseSimulateMode";
        // 兼容旧版 EditorPrefs 键名清理
        public const string LegacyEditorPlayModePrefKey = "SimpleFramework.EditorPlayMode";

        [Header("基础运行设置")]
        [Tooltip("目标帧率（小游戏与移动端推荐 60）")]
        public int TargetFrameRate = 60;

        [Tooltip("是否在正式环境输出普通日志")]
        public bool EnableDebugLog = false;

        [Header("YooAsset 资源加载与打包联动配置")]
        [Tooltip("默认资源包名称")]
        public string DefaultPackageName = "DefaultPackage";

        [Tooltip("统一资源加载源：选 StreamingAssets 则打包自动拷入包内并从包内读；选 RemoteCDN 则打包不拷入 StreamingAssets 并全走 CDN")]
        public EResourceLoadSource LoadSource = EResourceLoadSource.RemoteCDN;

        [Tooltip("主 CDN 资源远端地址（例如 https://cdn.xxx.com/WebGL/DefaultPackage/v1_0）")]
        public string HostServerURL = "http://127.0.0.1:8080/WebGL/DefaultPackage/v1_0";

        [Tooltip("备用 CDN 资源远端地址")]
        public string FallbackHostServerURL = "http://127.0.0.1:8080/WebGL/DefaultPackage/v1_0";

        [Tooltip("启动阶段需要自动预加载（以及 Hybrid 模式下拷入首包）的 YooAsset Tag")]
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
        /// 自动根据当前编译目标平台（WebGL vs 非 WebGL）与 LoadSource 推导出 YooAsset 所需的底层 EPlayMode。
        /// </summary>
        public EPlayMode GetEffectivePlayMode()
        {
#if UNITY_EDITOR
            // 默认首次在编辑器内启用免打包模拟模式；一旦用户在菜单切换到 StreamingAssets 或 CDN 真实 AB 模式，则置为 false
            bool useSimulate = UnityEditor.EditorPrefs.GetBool(EditorSimulatePrefKey, true);
            if (useSimulate)
            {
                return EPlayMode.EditorSimulateMode;
            }
#endif

#if UNITY_WEBGL
            // YooAsset 在 WebGL 平台下统一要求使用 WebPlayMode（内部再按 LoadSource 区分挂载 StreamingAssets 或 RemoteCDN）
            return EPlayMode.WebPlayMode;
#else
            return LoadSource == EResourceLoadSource.StreamingAssets
                ? EPlayMode.OfflinePlayMode
                : EPlayMode.HostPlayMode;
#endif
        }
    }
}
