using System;
using Cysharp.Threading.Tasks;
using GameLogic;
using Launcher;
using SimpleFramework;
using UnityEngine;

/// <summary>
/// 游戏唯一启动入口（挂载在 main.unity 场景根节点上，以极简异步线性流取代传统繁琐的 11 个 FSM Procedure）。
/// </summary>
public sealed class BubbleGameEntry : MonoBehaviour
{
    private void Awake()
    {
#if UNITY_WEBGL && !UNITY_EDITOR && !DEVELOPMENT_BUILD
        // 微信小游戏非开发包仅保留 Error 级日志，避免高频 Debug.Log 跨 JS 桥堆积内存导致玩久卡顿
        Debug.unityLogger.filterLogType = LogType.Error;
#endif
        DontDestroyOnLoad(gameObject);
        BootAsync().Forget();
    }

    private async UniTaskVoid BootAsync()
    {
        float startTime = Time.realtimeSinceStartup;

        // 1. 初始化核心底座与首屏 Loading UI
        GameModule.InitializeCore();
        GameModule.UI.Active();

        LauncherMgr.Initialize();
        LauncherMgr.ShowUI<GameLoadUpdateUI>();
        LauncherMgr.UpdateProgress(ELoadingStage.InitCore, 1.0f, "正在初始化游戏内核...");

        // 2. 初始化 YooAsset 资源包（自动适配 Editor模拟 / 单机 / 微信 / 抖音缓存文件系统）
        bool resOk = await GameModule.Resource.InitializeAsync(GameModule.Settings, (localProgress, tips) =>
        {
            LauncherMgr.UpdateProgress(ELoadingStage.InitResource, localProgress, tips);
        });

        if (!resOk)
        {
            var tipsUi = LauncherMgr.ShowUI<LoadTipsUI>("资源初始化失败，请检查网络连接或资源包配置后重试。");
            tipsUi?.SetCallbacks(() => BootAsync().Forget());
            return;
        }

        // 3. 加载多项目矩阵 SDK 配置并初始化平台 SDK & 买量打点
        LauncherMgr.UpdateProgress(ELoadingStage.InitSDK, 0.3f, "正在连接平台服务...");
        var sdkConfig = Resources.Load<SDKConfig>("SDKConfigAsset");
        GameModule.SDK.SetupConfig(sdkConfig);

        var sdkTcs = new UniTaskCompletionSource<bool>();
        GameModule.SDK.InitSDK(ok => sdkTcs.TrySetResult(ok));
        await sdkTcs.Task;
        LauncherMgr.UpdateProgress(ELoadingStage.InitSDK, 1.0f, "平台服务就绪");

        // 4. 进入业务主入口 GameApp
        try
        {
            await GameApp.StartAsync((localProgress, tips) =>
            {
                LauncherMgr.UpdateProgress(ELoadingStage.EnterGame, localProgress, tips);
            });
        }
        catch (Exception e)
        {
            Log.Error($"[GameEntry] GameApp.StartAsync 异常: {e}");
        }

        float cost = Time.realtimeSinceStartup - startTime;
        GameModule.Analytics.LogLoadEnd("MainBoot", cost);

        LauncherMgr.UpdateProgress(ELoadingStage.EnterGame, 1.0f, "加载完成");
        await UniTask.Yield();
        LauncherMgr.CloseGameLoading();
    }

    private void OnDestroy()
    {
        GameApp.Shutdown();
    }
}
