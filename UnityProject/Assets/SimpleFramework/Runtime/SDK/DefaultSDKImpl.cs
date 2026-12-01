using System;
using UnityEngine;

namespace SimpleFramework
{
    /// <summary>
    /// Editor 与纯净开发模式下的默认 Mock SDK 实现（秒回激励成功、模拟登录，保证开发期零阻塞）。
    /// </summary>
    public sealed class DefaultSDKImpl : ISocialSDK
    {
        private readonly PlatformItem _config;

        public DefaultSDKImpl(PlatformItem config)
        {
            _config = config;
        }

        public void Init(Action<bool> callback = null)
        {
            Log.Info($"[DefaultSDK] Mock 初始化成功 (AppId={_config?.AppId ?? "EditorMock"})");
            callback?.Invoke(true);
        }

        public void Login(Action<LoginResult> callback)
        {
            const string mockKey = "SF_Editor_MockOpenId";
            string mockOpenId = GameModule.Save.GetString(mockKey, string.Empty);
            if (string.IsNullOrEmpty(mockOpenId))
            {
                mockOpenId = $"editor_{Guid.NewGuid():N}"[..16];
                GameModule.Save.SetString(mockKey, mockOpenId);
                GameModule.Save.Save();
            }

            Log.Info($"[DefaultSDK] Mock 登录成功, OpenId={mockOpenId}");
            callback?.Invoke(new LoginResult
            {
                IsSuccess = true,
                Code = "mock_code",
                OpenId = mockOpenId
            });
        }

        public void ShowVideoAd(Action<bool> callback)
        {
            Log.Info("[DefaultSDK] Mock 激励视频播放完成 -> 直接发放奖励");
            callback?.Invoke(true);
        }

        public void ShowInterstitialAd(Action<bool> callback)
        {
            Log.Info("[DefaultSDK] Mock 插屏广告展示并关闭");
            callback?.Invoke(true);
        }

        public void Share(string customTitle = null, string customImageUrl = null)
        {
            Log.Info($"[DefaultSDK] Mock 触发分享: title={customTitle ?? _config?.ShareTitle}");
        }

        public void Vibrate(bool isLong = false)
        {
            Log.DebugLog($"[DefaultSDK] Mock 震动 (isLong={isLong})");
        }

        public void SetClipboardData(string text, Action<bool> callback = null)
        {
            GUIUtility.systemCopyBuffer = text ?? string.Empty;
            callback?.Invoke(true);
        }

        public void OpenPrivacyContract(Action<bool> callback = null)
        {
            Log.Info("[DefaultSDK] Mock 打开隐私协议面板");
            callback?.Invoke(true);
        }

        public void FetchUserInfoSafe(Action<bool, string, string> callback)
        {
            callback?.Invoke(true, "测试玩家", string.Empty);
        }

        public void DestroyAuthButton() { }

        public void PostRankScore(OpenDataRankMessage msg)
        {
            Log.Info($"[DefaultSDK] Mock 上报排行榜分数: {msg?.score}");
        }

        public bool IsFromSidebar() => false;

        public void CheckSidebarAvailable(Action<bool> callback) => callback?.Invoke(true);

        public void NavigateToSidebar(Action<bool> callback = null)
        {
            Log.Info("[DefaultSDK] Mock 模拟跳转侧边栏成功");
            GameEvent.Publish(new SDKSceneLaunchEvent { LaunchType = ESceneLaunchType.Sidebar, RawSceneCode = "mock_sidebar" });
            callback?.Invoke(true);
        }

        public void AddToDesktop(Action<bool> callback = null)
        {
            Log.Info("[DefaultSDK] Mock 添加桌面快捷方式");
            callback?.Invoke(true);
        }

        public bool IsPCDevice() => true;
    }
}
