using UnityEngine;
using YooAsset;

namespace SimpleFramework
{
    [CreateAssetMenu(fileName = "FrameworkSettings", menuName = "SimpleFramework/FrameworkSettings")]
    public class FrameworkSettings : ScriptableObject
    {
        public const string EditorPlayModePrefKey = "SimpleFramework.EditorPlayMode";

        [Header("基础运行设置")]
        [Tooltip("目标帧率（小游戏常用 60）")]
        public int TargetFrameRate = 60;

        [Tooltip("是否在正式环境输出普通日志")]
        public bool EnableDebugLog = true;

        [Header("YooAsset 资源配置")]
        [Tooltip("默认资源包名称")]
        public string DefaultPackageName = "DefaultPackage";

        [Tooltip("真机打包运行模式（小游戏发布通常选 WebPlayMode，单机整包选 OfflinePlayMode）")]
        public EPlayMode RuntimePlayMode = EPlayMode.WebPlayMode;

        [Tooltip("主 CDN 资源远端地址（例如 https://cdn.xxx.com/minigame/v1.0/webgl）")]
        public string HostServerURL = "http://127.0.0.1:8080";

        [Tooltip("备用 CDN 资源远端地址")]
        public string FallbackHostServerURL = "http://127.0.0.1:8080";

        [Tooltip("啟動阶段需要自动预加载的 YooAsset Tag（留空则跳过预加载）")]
        public string PreloadTag = "PRELOAD";

        [Tooltip("引用计数归零时是否自动卸载 AssetBundle")]
        public bool AutoUnloadBundleWhenUnused = false;

        [Tooltip("YooAsset 异步操作每帧最大时间切片（毫秒）")]
        public long OperationMaxTimeSliceMs = 30;

        [Tooltip("最大并发下载数")]
        public int DownloadingMaxNum = 10;

        [Tooltip("下载失败重试次数")]
        public int FailedTryAgain = 3;

        /// <summary>
        /// 获取当前实际生效的 PlayMode（Editor 下优先读取顶部工具栏选择的模式）。
        /// </summary>
        public EPlayMode GetEffectivePlayMode()
        {
#if UNITY_EDITOR
            int savedMode = UnityEditor.EditorPrefs.GetInt(EditorPlayModePrefKey, (int)EPlayMode.EditorSimulateMode);
            return (EPlayMode)savedMode;
#else
            return RuntimePlayMode;
#endif
        }
    }
}
