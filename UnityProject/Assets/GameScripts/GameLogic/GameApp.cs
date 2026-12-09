using System;
using Cysharp.Threading.Tasks;
using SimpleFramework;

namespace GameLogic
{
    /// <summary>
    /// 游戏业务层主入口（无热更反射壁垒，直接在 Assembly-CSharp 中开发新游戏玩法与 UI）。
    /// </summary>
    public static class GameApp
    {
        public static async UniTask StartAsync(Action<float, string> onProgress = null)
        {
            Log.Info("======= [GameApp] 进入游戏业务层 =======");

            // 示例：监听微信桌面/我的小程序、抖音侧边栏或直玩场景值进入事件（与底层 SDK 完全解耦）
            GameEvent.Subscribe<SDKSceneLaunchEvent>(OnPlatformSceneLaunch);

            onProgress?.Invoke(0.5f, "正在准备主界面...");
            await GameModule.UI.ShowUIAsyncAwait<GameMainUI>();
            onProgress?.Invoke(1.0f, "欢迎进入游戏！");
        }

        private static void OnPlatformSceneLaunch(SDKSceneLaunchEvent evt)
        {
            Log.Info($"[GameApp] 收到平台特殊入口进入事件: {evt.LaunchType} (scene={evt.RawSceneCode})");
        }

        public static void Shutdown()
        {
            GameModule.Shutdown();
        }
    }
}
