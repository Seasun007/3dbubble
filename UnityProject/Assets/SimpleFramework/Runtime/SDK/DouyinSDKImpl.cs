#if UNITY_DOUYIN
using System;
using TTSDK;
using TTSDK.UNBridgeLib.LitJson;
using UnityEngine;

namespace SimpleFramework
{
    /// <summary>
    /// 抖音小游戏 SDK 实现（完全解耦业务代码，修复旧工程引用 UnityEditor 命名空间导致的真机打包报错，完整保留侧边栏与直玩能力）。
    /// </summary>
    public sealed class DouyinSDKImpl : ISocialSDK
    {
        private readonly PlatformItem _config;
        private TTRewardedVideoAd _videoAd;
        private Action<bool> _videoAdCallback;
        private TTInterstitialAd _interstitialAd;
        private Action<bool> _interstitialAdCallback;

        private bool _isFromSidebar;
        private bool _isFromDirectFeed;
        private bool _isFeedSubscribed;
        private string _code;
        private string _anonymousCode;

        public DouyinSDKImpl(PlatformItem config)
        {
            _config = config ?? new PlatformItem();
        }

        public void Init(Action<bool> callback = null)
        {
            Log.Info("[DouyinSDK] 开始初始化抖音 TTSDK...");
            TT.InitSDK((code, env) =>
            {
                ReportScene(3);

                TT.GetAppLifeCycle().OnHide += () =>
                {
                    Log.DebugLog("[DouyinSDK] 切入后台，自动落盘存档");
                    GameModule.Driver.NotifyAppBackground();
                };

                TT.GetAppLifeCycle().OnShow += dict =>
                {
                    Log.DebugLog("[DouyinSDK] 回到前台，恢复音频并检查场景值");
                    GameModule.Driver.NotifyAppForeground();
                    if (dict != null && dict.ContainsKey("location") && dict["location"] as string == "sidebar_card")
                    {
                        _isFromSidebar = true;
                        GameEvent.Publish(new SDKSceneLaunchEvent
                        {
                            LaunchType = ESceneLaunchType.Sidebar,
                            RawSceneCode = "sidebar_card"
                        });
                    }
                };

                TT.ShowShareMenu(() => { }, err => Log.Warning($"[DouyinSDK] ShowShareMenu 失败: {err}"));

                if (!string.IsNullOrEmpty(_config.VideoAdId))
                {
                    _videoAd = TT.CreateRewardedVideoAd(new CreateRewardedVideoAdParam { AdUnitId = _config.VideoAdId });
                    _videoAd.OnClose += OnRewardAdClose;
                    _videoAd.OnError += (errCode, errMsg) =>
                    {
                        Log.Error($"[DouyinSDK] 激励视频错误: {errCode} {errMsg}");
                        GameModule.Driver.ResumeGame();
                        var cb = _videoAdCallback;
                        _videoAdCallback = null;
                        cb?.Invoke(false);
                    };
                }

                CheckLaunchOptions();
                CheckFeedSubscribeStatus();
                ReportScene(7001);

                callback?.Invoke(true);
            });
        }

        public void Login(Action<LoginResult> callback)
        {
            TT.Login((code, anonymousCode, isLogin) =>
            {
                _code = code;
                _anonymousCode = anonymousCode;
                callback?.Invoke(new LoginResult
                {
                    IsSuccess = true,
                    Code = code,
                    AnonymousCode = anonymousCode
                });
            }, errMsg =>
            {
                Log.Warning($"[DouyinSDK] TT.Login 失败: {errMsg}");
                callback?.Invoke(new LoginResult { IsSuccess = false, ErrorMsg = errMsg });
            });
        }

        public void ShowVideoAd(Action<bool> callback)
        {
            if (_videoAd == null)
            {
                Log.Error("[DouyinSDK] 激励视频实例未初始化或 VideoAdId 为空！");
                callback?.Invoke(false);
                return;
            }

            _videoAdCallback = callback;
            GameModule.Driver.PauseGame();
            GameModule.Analytics.LogAdImpression(AdTrackType.VideoAd);
            _videoAd.Show();
        }

        private void OnRewardAdClose(bool isEnded, int count)
        {
            GameModule.Driver.ResumeGame();
            var cb = _videoAdCallback;
            _videoAdCallback = null;
            cb?.Invoke(isEnded && count > 0);
        }

        public void ShowInterstitialAd(Action<bool> callback)
        {
            if (string.IsNullOrEmpty(_config.InterstitialAdId))
            {
                callback?.Invoke(false);
                return;
            }

            _interstitialAdCallback = callback;
            if (_interstitialAd != null)
            {
                _interstitialAd.Destroy();
                _interstitialAd = null;
            }

            _interstitialAd = TT.CreateInterstitialAd(new CreateInterstitialAdParam { InterstitialAdId = _config.InterstitialAdId });
            _interstitialAd.OnError += (code, msg) =>
            {
                Log.Warning($"[DouyinSDK] 插屏广告错误: {code} {msg}");
                var cb = _interstitialAdCallback;
                _interstitialAdCallback = null;
                cb?.Invoke(false);
                _interstitialAd?.Destroy();
                _interstitialAd = null;
            };
            _interstitialAd.OnLoad += () =>
            {
                GameModule.Analytics.LogAdImpression(AdTrackType.InsertAd);
                _interstitialAd?.Show();
            };
            _interstitialAd.OnClose += () =>
            {
                var cb = _interstitialAdCallback;
                _interstitialAdCallback = null;
                cb?.Invoke(true);
                _interstitialAd?.Destroy();
                _interstitialAd = null;
            };
            _interstitialAd.Load();
        }

        public void Share(string customTitle = null, string customImageUrl = null)
        {
            GameModule.Analytics.LogShare("DOUYIN_SHARE");
        }

        public void Vibrate(bool isLong = false)
        {
            if (isLong) TT.VibrateLong(new VibrateLongParam());
            else TT.VibrateShort(new VibrateShortParam());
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
            callback?.Invoke(false, string.Empty, string.Empty);
        }

        public void DestroyAuthButton() { }

        public void PostRankScore(OpenDataRankMessage msg) { }

        public bool IsFromSidebar() => _isFromSidebar;

        public void CheckSidebarAvailable(Action<bool> callback)
        {
            bool invoked = false;
            TT.CheckScene(TTSideBar.SceneEnum.SideBar, available =>
            {
                if (invoked) return;
                invoked = true;
                callback?.Invoke(available);
            }, () => { }, (errCode, errMsg) =>
            {
                if (invoked) return;
                invoked = true;
                Log.Warning($"[DouyinSDK] CheckScene 失败: {errCode} {errMsg}");
                callback?.Invoke(false);
            });
        }

        public void NavigateToSidebar(Action<bool> callback = null)
        {
            var data = new JsonData
            {
                ["scene"] = "sidebar"
            };
            TT.NavigateToScene(data, () =>
            {
                _isFromSidebar = true;
                callback?.Invoke(true);
            }, () => { }, (errCode, errMsg) =>
            {
                Log.Warning($"[DouyinSDK] NavigateToScene 失败: {errCode} {errMsg}");
                callback?.Invoke(false);
            });
        }

        public void AddToDesktop(Action<bool> callback = null) => callback?.Invoke(false);

        public bool IsPCDevice() => false;

        #region 抖音专属直玩与启动场景上报辅助

        public void ReportScene(int sceneId, long costTimeMs = 100)
        {
            var param = new JsonData
            {
                ["sceneId"] = sceneId,
                ["costTime"] = costTimeMs
            };
            TT.ReportScene(param, null);
        }

        public void RequestFeedSubscribe(int scene = 3)
        {
            if (_isFeedSubscribed || string.IsNullOrEmpty(_config.StoreFeedContentId3)) return;
            var contentIds = JsonData.NewJsonArray();
            contentIds.Add(_config.StoreFeedContentId3);

            var param = new JsonData
            {
                ["type"] = "play",
                ["contentIDs"] = contentIds,
                ["scene"] = scene
            };
            TT.RequestFeedSubscribe(param, res =>
            {
                if (res != null && res["success"] != null)
                {
                    bool.TryParse(res["success"].ToString(), out _isFeedSubscribed);
                }
            }, (errNo, errMsg) => Log.Warning($"[DouyinSDK] RequestFeedSubscribe 失败: {errNo} {errMsg}"), () => { });
        }

        private void CheckLaunchOptions()
        {
            LaunchOption opt = TT.GetLaunchOptionsSync();
            if (opt == null || string.IsNullOrEmpty(opt.Scene)) return;

            if (opt.Scene.Contains("sidebar") || opt.Scene.Contains("021036"))
            {
                _isFromSidebar = true;
                GameEvent.Publish(new SDKSceneLaunchEvent { LaunchType = ESceneLaunchType.Sidebar, RawSceneCode = opt.Scene });
            }

            if (opt.Scene.Contains("3041") || opt.Scene.Contains("1019874"))
            {
                _isFromDirectFeed = true;
                GameEvent.Publish(new SDKSceneLaunchEvent { LaunchType = ESceneLaunchType.DirectPlay, RawSceneCode = opt.Scene });
            }
        }

        private void CheckFeedSubscribeStatus()
        {
            var param = new JsonData
            {
                ["type"] = "play",
                ["allScene"] = true
            };
            TT.CheckFeedSubscribeStatus(param, res =>
            {
                if (res != null && res["status"] != null)
                {
                    bool.TryParse(res["status"].ToString(), out _isFeedSubscribed);
                }
            }, (_, _) => { }, () => { });
        }

        #endregion
    }
}
#endif
