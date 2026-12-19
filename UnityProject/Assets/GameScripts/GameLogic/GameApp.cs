using System;
using Cysharp.Threading.Tasks;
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

        private static SceneHandle _gameSceneHandle;
        private static GameObject _homeRoot;
        private static bool _isSwitchingScene;

        public static async UniTask StartAsync(Action<float, string> onProgress = null)
        {
            Log.Info("======= [GameApp] 进入游戏业务层 =======");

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

        private static void OnPlatformSceneLaunch(SDKSceneLaunchEvent evt)
        {
            Log.Info($"[GameApp] 收到平台特殊入口进入事件: {evt.LaunchType} (scene={evt.RawSceneCode})");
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