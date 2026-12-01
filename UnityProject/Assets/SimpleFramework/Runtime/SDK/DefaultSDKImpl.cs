using System;
using UnityEngine;

namespace SimpleFramework
{
    /// <summary>
    /// Editor、Android APK、iOS 等非微信/抖音小游戏环境下的默认 SDK 实现。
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
            Log.Info($"[DefaultSDK] 初始化成功 (AppId={_config?.AppId ?? "Default"})");
            callback?.Invoke(true);
        }

        public void Login(Action<LoginResult> callback)
        {
            const string mockKey = "SF_Local_MockOpenId";
            string mockOpenId = GameModule.Save.GetString(mockKey, string.Empty);
            if (string.IsNullOrEmpty(mockOpenId))
            {
                mockOpenId = $"local_{Guid.NewGuid():N}"[..16];
                GameModule.Save.SetString(mockKey, mockOpenId);
                GameModule.Save.Save();
            }

            Log.Info($"[DefaultSDK] 登录成功, OpenId={mockOpenId}");
            callback?.Invoke(new LoginResult
            {
                IsSuccess = true,
                Code = "local_code",
                OpenId = mockOpenId
            });
        }

        public void ShowVideoAd(Action<bool> callback)
        {
            Log.Info("[DefaultSDK] 激励视频播放完成 -> 发放奖励");
            callback?.Invoke(true);
        }

        public void ShowInterstitialAd(Action<bool> callback)
        {
            Log.Info("[DefaultSDK] 插屏广告展示并关闭");
            callback?.Invoke(true);
        }

        public void Share(string customTitle = null, string customImageUrl = null)
        {
            Log.Info($"[DefaultSDK] 触发分享: title={customTitle ?? _config?.ShareTitle}");
        }

        public void Vibrate(bool isLong = false)
        {
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
            Handheld.Vibrate();
#endif
        }

        public void SetClipboardData(string text, Action<bool> callback = null)
        {
            GUIUtility.systemCopyBuffer = text ?? string.Empty;
            callback?.Invoke(true);
        }

        public void OpenPrivacyContract(Action<bool> callback = null)
        {
            callback?.Invoke(true);
        }

        public void FetchUserInfoSafe(Action<bool, string, string> callback)
        {
            callback?.Invoke(true, "玩家", string.Empty);
        }

        public void DestroyAuthButton() { }

        public void PostRankScore(OpenDataRankMessage msg) { }

        public bool IsFromSidebar() => false;

        public void CheckSidebarAvailable(Action<bool> callback) => callback?.Invoke(true);

        public void NavigateToSidebar(Action<bool> callback = null)
        {
            GameEvent.Publish(new SDKSceneLaunchEvent { LaunchType = ESceneLaunchType.Sidebar, RawSceneCode = "mock_sidebar" });
            callback?.Invoke(true);
        }

        public void AddToDesktop(Action<bool> callback = null) => callback?.Invoke(true);

        public bool IsPCDevice()
        {
#if UNITY_ANDROID || UNITY_IOS
            return false;
#else
            return true;
#endif
        }
    }
}
