using System;

namespace SimpleFramework
{
    /// <summary>
    /// 双端小游戏平台 SDK 统一门面（自动装配矩阵 SDKConfig，自动联动广告买量打点，零业务代码污染）。
    /// </summary>
    public sealed class SDKModule : Singleton<SDKModule>
    {
        private const string KeyIsRegisteredUser = "SF_SDK_HasRegistered";
        private const string KeyLastLoginTimestamp = "SF_SDK_LastLoginUnixSec";

        public ISocialSDK API { get; private set; }
        public GameType CurrentGameType { get; private set; }
        public PlatformItem CurrentConfig { get; private set; }

        public string OpenId { get; private set; } = string.Empty;
        public string CachedNickName { get; private set; } = string.Empty;
        public string CachedAvatarUrl { get; private set; } = string.Empty;

        /// <summary>
        /// 业务层可注入免广告判定钩子（例如 GM 模式或特权玩家返回 true 时免看视频直接发奖）。
        /// </summary>
        public Func<bool> SkipAdFilter { get; set; }

        public void SetupConfig(SDKConfig sdkConfig, GameType? overrideGameType = null)
        {
            if (sdkConfig == null)
            {
                Log.Warning("[SDKModule] SDKConfig 为空，使用默认空配置初始化 Mock SDK。");
                CurrentGameType = GameType.None;
                CurrentConfig = new PlatformItem();
            }
            else
            {
                CurrentGameType = overrideGameType ?? sdkConfig.CurrentGameType;
                CurrentConfig = sdkConfig.GetCurrentPlatformConfig(CurrentGameType);
            }

            GameModule.SetCurrentGameType(CurrentGameType);

#if UNITY_WEIXIN && !UNITY_EDITOR
            API = new WeChatSDKImpl(CurrentConfig);
#elif UNITY_DOUYIN && !UNITY_EDITOR
            API = new DouyinSDKImpl(CurrentConfig);
#else
            API = new DefaultSDKImpl(CurrentConfig);
#endif
            Log.Info($"[SDKModule] 已装配 [{CurrentGameType}] 配置，底层实现: {API.GetType().Name}");
        }

        public void InitSDK(Action<bool> onComplete = null)
        {
            if (API == null)
            {
                SetupConfig(null);
            }

            API.Init(success =>
            {
                GameModule.Analytics.Init();

                if (success)
                {
                    TrackNewOrReturningUser();

                    if (CurrentConfig != null && CurrentConfig.EnableAutoLogin)
                    {
                        LoginSafe();
                    }
                }

                onComplete?.Invoke(success);
            });
        }

        public void LoginSafe(Action<LoginResult> callback = null)
        {
            API?.Login(result =>
            {
                if (result != null && result.IsSuccess && !string.IsNullOrEmpty(result.OpenId))
                {
                    OpenId = result.OpenId;
                    GameModule.Analytics.LogSetOpenId(result.OpenId);
                }
                callback?.Invoke(result);
            });
        }

        /// <summary>
        /// 安全拉起激励视频广告（自动注入点击/广告位展示/完播买量打点，支持 SkipAdFilter 免看特权）。
        /// </summary>
        public void ShowVideoAdSafe(Action<bool> callback)
        {
            if (SkipAdFilter != null && SkipAdFilter.Invoke())
            {
                Log.Info("[SDKModule] 命中免广告钩子，直接发放激励奖励！");
                callback?.Invoke(true);
                return;
            }

            GameModule.Analytics.LogAdPlacementShow(AdTrackType.VideoAd);
            GameModule.Analytics.LogAdClick(AdTrackType.VideoAd);

            if (API == null)
            {
                callback?.Invoke(false);
                return;
            }

            API.ShowVideoAd(isCompleted =>
            {
                if (isCompleted)
                {
                    GameModule.Analytics.LogAdFinish(AdTrackType.VideoAd);
                }
                callback?.Invoke(isCompleted);
            });
        }

        /// <summary>
        /// 安全拉起插屏广告（自动注入买量打点与免广过滤）。
        /// </summary>
        public void ShowInterstitialAdSafe(Action<bool> callback = null)
        {
            if (SkipAdFilter != null && SkipAdFilter.Invoke())
            {
                callback?.Invoke(true);
                return;
            }

            GameModule.Analytics.LogAdPlacementShow(AdTrackType.InsertAd);
            GameModule.Analytics.LogAdClick(AdTrackType.InsertAd);

            if (API == null)
            {
                callback?.Invoke(false);
                return;
            }

            API.ShowInterstitialAd(isClosed =>
            {
                if (isClosed)
                {
                    GameModule.Analytics.LogAdFinish(AdTrackType.InsertAd);
                }
                callback?.Invoke(isClosed);
            });
        }

        public void FetchUserInfoSafe(Action<bool, string, string> onComplete)
        {
            if (API == null)
            {
                onComplete?.Invoke(false, string.Empty, string.Empty);
                return;
            }

            API.FetchUserInfoSafe((ok, nick, avatar) =>
            {
                if (ok)
                {
                    CachedNickName = nick ?? string.Empty;
                    CachedAvatarUrl = avatar ?? string.Empty;
                }
                onComplete?.Invoke(ok, CachedNickName, CachedAvatarUrl);
            });
        }

        public void Share(string customTitle = null, string customImageUrl = null) => API?.Share(customTitle, customImageUrl);

        public void Vibrate(bool isLong = false) => API?.Vibrate(isLong);

        public void PostRankScore(int score)
        {
            if (API == null || score <= 0) return;
            var msg = ReferencePool.Acquire<OpenDataRankMessage>();
            msg.score = score;
            API.PostRankScore(msg);
            ReferencePool.Release(msg);
        }

        private void TrackNewOrReturningUser()
        {
            long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var save = GameModule.Save;

            if (!save.GetBool(KeyIsRegisteredUser, false))
            {
                save.SetBool(KeyIsRegisteredUser, true);
                save.SetString(KeyLastLoginTimestamp, nowUnix.ToString());
                save.Save();

                GameModule.Analytics.LogRegister();
                GameModule.Analytics.LogCreateRole("Player");
            }
            else
            {
                string prevStr = save.GetString(KeyLastLoginTimestamp, "0");
                long.TryParse(prevStr, out long lastUnix);
                GameModule.Analytics.LogReActiveByTimestamp(lastUnix);

                save.SetString(KeyLastLoginTimestamp, nowUnix.ToString());
                save.Save();
            }
        }
    }
}
