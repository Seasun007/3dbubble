using System;
using Cysharp.Threading.Tasks;
using HexBubble;
using SimpleFramework;
using UnityEngine;
using UnityEngine.SceneManagement;
using YooAsset;

namespace GameLogic
{
    /// <summary>
    /// 游戏业务层主入口（无热更反射壁垒，直接在 Assembly-CSharp 中开发新游戏玩法与 UI）。
    /// </summary>
    public static class GameApp
    {
        // 如果你的 YooAsset 包名不是 DefaultPackage，改成实际包名
        private const string PackageName = "DefaultPackage";
        private const string GameSceneLocation = "gameScene";
        private const string DefaultShareTitle = "这关太上头了，快来帮我过一关！";
        private const string PrefsUnlockedMyMiniProgramKey = "HexBubble_SceneUnlocked_MyMiniProgram";
        private const string PrefsUnlockedDesktopKey = "HexBubble_SceneUnlocked_Desktop";

        private static SceneHandle _gameSceneHandle;
        private static GameObject _homeRoot;
        private static bool _isSwitchingScene;

        public static async UniTask StartAsync(Action<float, string> onProgress = null)
        {
            Log.Info("======= [GameApp] 进入游戏业务层 =======");

            // 统一绑定激励视频广告与微信分享回调（未填 VideoAdId 时平滑兜底，填后即自动切真实微信广告）
            BindPlatformHandlers();

            // 监听微信桌面/我的小程序、抖音侧边栏或直玩场景值进入事件
            GameEvent.Subscribe<SDKSceneLaunchEvent>(OnPlatformSceneLaunch);

            // 记录 Main.unity 中的主页根节点（放主页相机、灯光等；没有也不报错）
            _homeRoot = GameObject.Find("HomeRoot");

            onProgress?.Invoke(0.5f, "正在准备主界面...");
            await GameModule.UI.ShowUIAsyncAwait<GameMainUI>();
            onProgress?.Invoke(1.0f, "欢迎进入游戏！");

#if UNITY_WEBGL && !UNITY_EDITOR
            WeChatWASM.WX.ReportGameStart();
#endif
        }

        /// <summary>
        /// 在 GameMainUI 的“开始游戏”按钮点击事件里调用：await GameApp.EnterGameAsync();
        /// </summary>
        public static async UniTask EnterGameAsync(Action<float, string> onProgress = null)
        {
            if (_isSwitchingScene || (_gameSceneHandle != null && _gameSceneHandle.IsValid))
            {
                return;
            }

            _isSwitchingScene = true;
            try
            {
                onProgress?.Invoke(0.1f, "正在加载游戏场景...");

                // 如果 GameModule.Resource 封装了 LoadSceneAsync，也可以替换成你框架的接口
                var package = YooAssets.GetPackage(PackageName);
                _gameSceneHandle = package.LoadSceneAsync(GameSceneLocation, LoadSceneMode.Additive);

                while (!_gameSceneHandle.IsDone)
                {
                    onProgress?.Invoke(_gameSceneHandle.Progress, "正在加载游戏场景...");
                    await UniTask.Yield();
                }

                if (_gameSceneHandle.Status != EOperationStatus.Succeed)
                {
                    Log.Error($"[GameApp] GameScene 加载失败: {_gameSceneHandle.LastError}");
                    _gameSceneHandle.Release();
                    _gameSceneHandle = null;
                    return;
                }

                // 隐藏主页相机/灯光，切换当前激活场景为 GameScene（避免双 AudioListener 警告）
                if (_homeRoot != null)
                {
                    _homeRoot.SetActive(false);
                }
                SceneManager.SetActiveScene(_gameSceneHandle.SceneObject);

                // 关闭主页 UI（按你框架实际 API 替换，比如 GameModule.UI.CloseUI<GameMainUI>()）
                GameModule.UI.CloseUI<GameMainUI>();

                onProgress?.Invoke(1.0f, "开始游戏");
            }
            finally
            {
                _isSwitchingScene = false;
            }
        }

        /// <summary>
        /// 在局内“返回主页”按钮点击事件里调用：await GameApp.ReturnHomeAsync();
        /// </summary>
        public static async UniTask ReturnHomeAsync()
        {
            if (_isSwitchingScene)
            {
                return;
            }

            _isSwitchingScene = true;
            try
            {
                // 先恢复主页节点并切回 Main 场景，避免卸载瞬间黑屏
                if (_homeRoot != null)
                {
                    _homeRoot.SetActive(true);
                }
                var mainScene = SceneManager.GetSceneByName("mainScene");
                if (mainScene.IsValid())
                {
                    SceneManager.SetActiveScene(mainScene);
                }

                // 卸载并释放 GameScene
                if (_gameSceneHandle != null && _gameSceneHandle.IsValid)
                {
                    await _gameSceneHandle.UnloadAsync().ToUniTask();
                    _gameSceneHandle.Release();
                    _gameSceneHandle = null;
                }

                // 释放局内不再被引用的贴图/模型等资源
                var package = YooAssets.GetPackage(PackageName);
                await package.UnloadUnusedAssetsAsync().ToUniTask();

                // 重新打开主页 UI
                await GameModule.UI.ShowUIAsyncAwait<GameMainUI>();
            }
            finally
            {
                _isSwitchingScene = false;
            }
        }

        private static void BindPlatformHandlers()
        {
            PropSystem.RewardAdHandler = (_, onCompleted) => RequestRewardedVideoOrFallback(onCompleted);
            ReviveAdUI.RewardAdHandler = onCompleted => RequestRewardedVideoOrFallback(onCompleted);
            StaminaAddUI.RewardAdHandler = onCompleted => RequestRewardedVideoOrFallback(onCompleted);
            SignInGameUI.DoubleRewardAdHandler = onCompleted => RequestRewardedVideoOrFallback(onCompleted);
            ShareGameUI.ShareHandler = onCompleted => RequestPlatformShareAsync(onCompleted).Forget();

            SyncLaunchSceneUnlockFromWeChat();
            XiaochenxuGameUI.AddToMiniProgramHandler = HandleAddToMiniProgramReward;
            XiaochenxuGameUI.AddToDesktopHandler = HandleAddToDesktopReward;
        }

        private static void SyncLaunchSceneUnlockFromWeChat()
        {
#if UNITY_WEIXIN && !UNITY_EDITOR
            try
            {
                var launchOpt = WeChatWASM.WX.GetLaunchOptionsSync();
                if (launchOpt != null)
                {
                    int sceneCode = Mathf.RoundToInt((float)launchOpt.scene);
                    RecordSceneUnlock(sceneCode);
                }
            }
            catch (Exception ex)
            {
                Log.Warning($"[GameApp] 读取启动场景值失败: {ex.Message}");
            }
#endif
        }

        private static void RecordSceneUnlock(int sceneCode)
        {
            // 1103 / 1104：从「我的小程序」入口进入
            if (sceneCode == 1103 || sceneCode == 1104)
            {
                if (PlayerPrefs.GetInt(PrefsUnlockedMyMiniProgramKey, 0) == 0)
                {
                    PlayerPrefs.SetInt(PrefsUnlockedMyMiniProgramKey, 1);
                    PlayerPrefs.Save();
                }
            }
            // 1023：从安卓手机「桌面快捷方式」图标进入
            else if (sceneCode == 1023)
            {
                if (PlayerPrefs.GetInt(PrefsUnlockedDesktopKey, 0) == 0)
                {
                    PlayerPrefs.SetInt(PrefsUnlockedDesktopKey, 1);
                    PlayerPrefs.Save();
                }
            }
        }

        private static void HandleAddToMiniProgramReward(Action<bool> onCompleted)
        {
#if UNITY_WEIXIN && !UNITY_EDITOR
            SyncLaunchSceneUnlockFromWeChat();
            if (PlayerPrefs.GetInt(PrefsUnlockedMyMiniProgramKey, 0) == 1)
            {
                onCompleted?.Invoke(true);
                return;
            }

            WeChatWASM.WX.ShowModal(new WeChatWASM.ShowModalOption
            {
                title = "领取提示",
                content = "请先点击右上角「···」将游戏添加到「我的小程序」，再从微信下拉「我的小程序」进入即可领取奖励！",
                showCancel = false,
                confirmText = "我知道了"
            });
            onCompleted?.Invoke(false);
#else
            // Unity 编辑器本地测试直接放行
            onCompleted?.Invoke(true);
#endif
        }

        private static void HandleAddToDesktopReward(Action<bool> onCompleted)
        {
#if UNITY_WEIXIN && !UNITY_EDITOR
            SyncLaunchSceneUnlockFromWeChat();
            if (PlayerPrefs.GetInt(PrefsUnlockedDesktopKey, 0) == 1)
            {
                onCompleted?.Invoke(true);
                return;
            }

            bool isIos = false;
            try
            {
                var dev = WeChatWASM.WX.GetDeviceInfo();
                if (dev != null && !string.IsNullOrEmpty(dev.platform))
                    isIos = dev.platform.ToLowerInvariant().Contains("ios");
            }
            catch { }

            string tip = isIos
                ? "iOS 微信暂不支持「添加到桌面」快捷方式，可通过「添加到我的小程序」领取福利哦！"
                : "请先点击右上角「···」将游戏「添加到桌面」，再从手机桌面图标进入即可领取奖励！";

            WeChatWASM.WX.ShowModal(new WeChatWASM.ShowModalOption
            {
                title = "领取提示",
                content = tip,
                showCancel = false,
                confirmText = "我知道了"
            });
            onCompleted?.Invoke(false);
#else
            // Unity 编辑器本地测试直接放行
            onCompleted?.Invoke(true);
#endif
        }

        private static void RequestRewardedVideoOrFallback(Action<bool> onCompleted)
        {
#if UNITY_WEIXIN && !UNITY_EDITOR
            string videoAdId = GameModule.SDK.CurrentConfig != null ? GameModule.SDK.CurrentConfig.VideoAdId : null;
            if (!string.IsNullOrEmpty(videoAdId))
            {
                GameModule.SDK.ShowVideoAdSafe(rewarded => onCompleted?.Invoke(rewarded));
                return;
            }
#endif
            // 编辑器或尚未开通流量主填入 VideoAdId 时平滑兜底，避免按钮无响应
            onCompleted?.Invoke(true);
        }

        private static async UniTaskVoid RequestPlatformShareAsync(Action<bool> onCompleted)
        {
            PlatformItem cfg = GameModule.SDK.CurrentConfig;
            string title = (cfg != null && !string.IsNullOrEmpty(cfg.ShareTitle))
                ? cfg.ShareTitle
                : DefaultShareTitle;
            string imageUrl = cfg != null ? cfg.ShareImageUrl : null;

            GameModule.SDK.Share(title, imageUrl);

#if UNITY_WEIXIN && !UNITY_EDITOR
            // 微信转发面板弹出后不返回真实发送结果：等玩家切回前台（或最多等 2 秒）后发放奖励
            bool returned = false;
            Action<WeChatWASM.OnShowListenerResult> onShow = null;
            onShow = _ =>
            {
                returned = true;
                WeChatWASM.WX.OffShow(onShow);
            };
            WeChatWASM.WX.OnShow(onShow);

            float elapsed = 0f;
            while (!returned && elapsed < 2.2f)
            {
                elapsed += Time.unscaledDeltaTime;
                await UniTask.Yield();
            }

            if (!returned)
                WeChatWASM.WX.OffShow(onShow);
#endif
            onCompleted?.Invoke(true);
        }

        private static void OnPlatformSceneLaunch(SDKSceneLaunchEvent evt)
        {
            Log.Info($"[GameApp] 收到平台特殊入口进入事件: {evt.LaunchType} (scene={evt.RawSceneCode})");
            if (evt.LaunchType == ESceneLaunchType.MyMiniProgram)
                RecordSceneUnlock(1104);
            else if (evt.LaunchType == ESceneLaunchType.DesktopShortcut)
                RecordSceneUnlock(1023);
        }

        public static void Shutdown()
        {
            GameEvent.Unsubscribe<SDKSceneLaunchEvent>(OnPlatformSceneLaunch);

            if (_gameSceneHandle != null && _gameSceneHandle.IsValid)
            {
                _gameSceneHandle.Release();
                _gameSceneHandle = null;
            }

            GameModule.Shutdown();
        }
    }
}