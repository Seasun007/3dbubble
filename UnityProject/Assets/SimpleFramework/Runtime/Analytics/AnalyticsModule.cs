using System;
using System.Collections.Generic;

namespace SimpleFramework
{
    /// <summary>
    /// 多渠道插件化买量统计与游戏行为埋点模块（内置防“有深无浅”漏斗倒挂保护、自然日回流天数计算、微信与 DN SDK 联动）。
    /// </summary>
    public sealed class AnalyticsModule : Singleton<AnalyticsModule>
    {
        private readonly List<ITrackingProvider> _providers = new List<ITrackingProvider>(4);
        private bool _isInitialized;
        private int _lastStartedLevelId = -1;
        private bool _isTutorialStarted;

        public bool IsAnalyticsEnabled { get; set; } = true;

        /// <summary>
        /// 可选：业务层注入全局公共属性回调（如自动给每条事件附带当前 UID、版本号等）。
        /// </summary>
        public Action<Dictionary<string, object>> GlobalParamEnricher { get; set; }

        public void Init()
        {
            if (_isInitialized) return;
            _isInitialized = true;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            RegisterProvider(new DebugTrackingProvider());
#endif
#if UNITY_WEIXIN && !UNITY_EDITOR
            RegisterProvider(new WeChatTrackingProvider());
#endif

            for (int i = 0; i < _providers.Count; i++)
            {
                _providers[i].Init();
            }

            LogAppStart();
        }

        public void RegisterProvider(ITrackingProvider provider)
        {
            if (provider != null && !_providers.Contains(provider))
            {
                _providers.Add(provider);
                if (_isInitialized) provider.Init();
            }
        }

        public void TrackCustomEvent(string eventName, Dictionary<string, object> parameters = null)
        {
            DispatchEvent(eventName, parameters);
        }

        private void DispatchEvent(string eventName, Dictionary<string, object> parameters = null)
        {
            if (!IsAnalyticsEnabled || string.IsNullOrEmpty(eventName)) return;

            parameters ??= new Dictionary<string, object>(4);
            GlobalParamEnricher?.Invoke(parameters);

            for (int i = 0; i < _providers.Count; i++)
            {
                try
                {
                    _providers[i].TrackEvent(eventName, parameters);
                }
                catch (Exception e)
                {
                    Log.Error($"[AnalyticsModule] Provider {_providers[i].GetType().Name} 上报异常: {e.Message}");
                }
            }
        }

        #region 账号、留存与社交打点

        public void LogAppStart()
        {
            DnSdkBridge.OnAppStart();
            DispatchEvent(TrackConst.EVENT_APP_START);
        }

        public void LogSetOpenId(string openId)
        {
            if (string.IsNullOrEmpty(openId)) return;
            DnSdkBridge.SetOpenId(openId);
            DispatchEvent(TrackConst.EVENT_SET_OPEN_ID, new Dictionary<string, object> { { TrackConst.PARAM_OPEN_ID, openId } });
        }

        public void LogRegister()
        {
            DnSdkBridge.OnRegister();
            DispatchEvent(TrackConst.EVENT_REGISTER);
        }

        public void LogCreateRole(string roleName)
        {
            DnSdkBridge.OnCreateRole(roleName);
            DispatchEvent(TrackConst.EVENT_CREATE_ROLE, new Dictionary<string, object> { { TrackConst.PARAM_ROLE_NAME, roleName ?? string.Empty } });
        }

        public void LogReActive(int backFlowDay)
        {
            backFlowDay = Math.Max(0, backFlowDay);
            DnSdkBridge.OnReActive(backFlowDay);
            DispatchEvent(TrackConst.EVENT_RE_ACTIVE, new Dictionary<string, object> { { TrackConst.PARAM_BACK_FLOW_DAY, backFlowDay } });
        }

        public void LogReActiveByTimestamp(long lastLoginUnixSeconds)
        {
            LogReActive(CalculateBackflowDays(lastLoginUnixSeconds));
        }

        public static int CalculateBackflowDays(long lastLoginUnixSeconds)
        {
            if (lastLoginUnixSeconds <= 0) return 0;
            try
            {
                DateTime lastDate = DateTimeOffset.FromUnixTimeSeconds(lastLoginUnixSeconds).LocalDateTime.Date;
                DateTime today = DateTime.Now.Date;
                return Math.Max(0, (today - lastDate).Days);
            }
            catch
            {
                return 0;
            }
        }

        public void LogShare(string target = "APP_MESSAGE")
        {
            DnSdkBridge.OnShare(target);
            DispatchEvent(TrackConst.EVENT_SHARE, new Dictionary<string, object> { { TrackConst.PARAM_TARGET, target } });
        }

        public void LogAddToWishlist(string type = "default")
        {
            DnSdkBridge.OnAddToWishlist(type);
            DispatchEvent(TrackConst.EVENT_ADD_TO_WISHLIST, new Dictionary<string, object> { { TrackConst.PARAM_TYPE, type } });
        }

        public void LogSubscribe()
        {
            DnSdkBridge.OnSubscribe();
            DispatchEvent(TrackConst.EVENT_SUBSCRIBE);
        }

        #endregion

        #region 加载与新手引导打点（带漏斗防呆）

        public void LogLoadStart(string sceneName)
        {
            DispatchEvent(TrackConst.EVENT_LOAD_START, new Dictionary<string, object> { { TrackConst.PARAM_SCENE_NAME, sceneName } });
        }

        public void LogLoadEnd(string sceneName, float durationSeconds = 0f)
        {
            DnSdkBridge.OnLoadFinish();
            DispatchEvent(TrackConst.EVENT_LOAD_END, new Dictionary<string, object>
            {
                { TrackConst.PARAM_SCENE_NAME, sceneName },
                { TrackConst.PARAM_DURATION, durationSeconds }
            });
        }

        public void LogTutorialStart()
        {
            _isTutorialStarted = true;
            DnSdkBridge.OnTutorialStart();
            DispatchEvent(TrackConst.EVENT_TUTORIAL_START);
        }

        public void LogTutorialFinish()
        {
            if (!_isTutorialStarted)
            {
                LogTutorialStart();
            }
            DnSdkBridge.OnTutorialFinish();
            DispatchEvent(TrackConst.EVENT_TUTORIAL_FINISH);
            _isTutorialStarted = false;
        }

        #endregion

        #region 关卡漏斗打点（防“有深无浅”自动补发进入事件）

        public void LogLevelStart(int levelId)
        {
            _lastStartedLevelId = levelId;
            DnSdkBridge.OnLevelEnter(levelId);
            DispatchEvent(TrackConst.EVENT_LEVEL_START, new Dictionary<string, object> { { TrackConst.PARAM_LEVEL_ID, levelId } });
        }

        public void LogLevelSuccess(int levelId, float durationSeconds, int adCount = 0)
        {
            if (_lastStartedLevelId != levelId) LogLevelStart(levelId);

            DnSdkBridge.OnLevelPass(levelId, adCount, durationSeconds);
            DispatchEvent(TrackConst.EVENT_LEVEL_SUCCESS, new Dictionary<string, object>
            {
                { TrackConst.PARAM_LEVEL_ID, levelId },
                { TrackConst.PARAM_DURATION, durationSeconds },
                { TrackConst.PARAM_AD_COUNT, adCount }
            });
            _lastStartedLevelId = -1;
        }

        public void LogLevelFail(int levelId, string failReason, float durationSeconds, float progress01 = 0.5f, int adCount = 0)
        {
            if (_lastStartedLevelId != levelId) LogLevelStart(levelId);

            DnSdkBridge.OnLevelLose(levelId, adCount, durationSeconds, progress01);
            DispatchEvent(TrackConst.EVENT_LEVEL_FAIL, new Dictionary<string, object>
            {
                { TrackConst.PARAM_LEVEL_ID, levelId },
                { TrackConst.PARAM_REASON, failReason ?? string.Empty },
                { TrackConst.PARAM_DURATION, durationSeconds },
                { TrackConst.PARAM_PROGRESS, progress01 },
                { TrackConst.PARAM_AD_COUNT, adCount }
            });
            _lastStartedLevelId = -1;
        }

        public void LogLevelQuit(int levelId, float durationSeconds, float progress01 = 0.5f, int adCount = 0)
        {
            if (_lastStartedLevelId != levelId) LogLevelStart(levelId);

            DnSdkBridge.OnLevelExit(levelId, adCount, durationSeconds, progress01);
            DispatchEvent(TrackConst.EVENT_LEVEL_QUIT, new Dictionary<string, object>
            {
                { TrackConst.PARAM_LEVEL_ID, levelId },
                { TrackConst.PARAM_DURATION, durationSeconds },
                { TrackConst.PARAM_PROGRESS, progress01 },
                { TrackConst.PARAM_AD_COUNT, adCount }
            });
            _lastStartedLevelId = -1;
        }

        public void LogUseItem(int itemId, string itemType, int count = 1)
        {
            DispatchEvent(TrackConst.EVENT_USE_ITEM, new Dictionary<string, object>
            {
                { TrackConst.PARAM_ITEM_ID, itemId },
                { TrackConst.PARAM_ITEM_TYPE, itemType ?? string.Empty },
                { TrackConst.PARAM_ITEM_COUNT, count }
            });
        }

        #endregion

        #region 广告全链路打点

        public void LogAdPlacementShow(AdTrackType type)
        {
            DnSdkBridge.OnAdPlacementShow((int)type);
            DispatchEvent(TrackConst.EVENT_AD_PLACEMENT_SHOW, new Dictionary<string, object> { { TrackConst.PARAM_TYPE, (int)type } });
        }

        public void LogAdClick(AdTrackType type)
        {
            DnSdkBridge.OnAdClick((int)type);
            DispatchEvent(TrackConst.EVENT_AD_CLICK, new Dictionary<string, object> { { TrackConst.PARAM_TYPE, (int)type } });
        }

        public void LogAdImpression(AdTrackType type)
        {
            DnSdkBridge.OnAdImpression((int)type);
            DispatchEvent(TrackConst.EVENT_AD_IMPRESSION, new Dictionary<string, object> { { TrackConst.PARAM_TYPE, (int)type } });
        }

        public void LogAdFinish(AdTrackType type)
        {
            DnSdkBridge.OnAdFinish((int)type);
            DispatchEvent(TrackConst.EVENT_AD_FINISH, new Dictionary<string, object> { { TrackConst.PARAM_TYPE, (int)type } });
        }

        #endregion

        protected override void OnRelease()
        {
            _providers.Clear();
            _isInitialized = false;
        }
    }
}
