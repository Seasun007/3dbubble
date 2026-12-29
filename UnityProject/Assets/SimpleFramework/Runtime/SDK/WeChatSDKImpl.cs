#if UNITY_WEIXIN
using System;
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using WeChatWASM;

namespace SimpleFramework
{
    /// <summary>
    /// 微信小游戏 SDK 实现（完全解耦业务存档，内置激励视频焦点回归保护、隐私授权与场景值事件派发）。
    /// </summary>
    public sealed class WeChatSDKImpl : ISocialSDK
    {
        private const string CacheNickKey = "SF_WX_CachedNickName";
        private const string CacheAvatarKey = "SF_WX_CachedAvatarUrl";

        [Serializable]
        private class OpenIdReqBody
        {
            public string gameId;
            public string code;
        }

        [Serializable]
        private class OpenIdRespData
        {
            public string openid;
            public string unionid;
        }

        [Serializable]
        private class OpenIdRespWrapper
        {
            public int code;
            public string message;
            public OpenIdRespData data;
        }

        private readonly PlatformItem _config;
        private WXRewardedVideoAd _videoAd;
        private Action<bool> _videoAdCallback;
        private WXInterstitialAd _interstitialAd;
        private Action<bool> _interstitialAdCallback;
        private WXUserInfoButton _wxUserInfoButton;
        private Action<bool, string, string> _fetchUserCallback;

        private bool _adPausedGame;
        private bool _gameVisible = true;
        private bool _sceneListenerInitialized;
        private bool _privacyAuthHandled;

        public WeChatSDKImpl(PlatformItem config)
        {
            _config = config ?? new PlatformItem();
        }

        public void Init(Action<bool> callback = null)
        {
            Log.Info("[WeChatSDK] 开始初始化微信 SDK...");
            WX.InitSDK(code =>
            {
                Log.Info($"[WeChatSDK] 初始化完成，code={code}");
                InitSceneListener();
                CheckMiniGameUpdate();

                if (!string.IsNullOrEmpty(_config.VideoAdId))
                {
                    _videoAd = WX.CreateRewardedVideoAd(new WXCreateRewardedVideoAdParam { adUnitId = _config.VideoAdId });
                    _videoAd.OnClose(OnVideoAdClose);
                    _videoAd.OnError(OnVideoAdError);
                }

                // 始终开启右上角「转发给朋友 / 分享到朋友圈」菜单（不依赖 ShareImageUrl 是否已填）
                WX.ShowShareMenu(new ShowShareMenuOption
                {
                    withShareTicket = false,
                    menus = new[] { "shareAppMessage", "shareTimeline" }
                });

                string shareTitle = string.IsNullOrEmpty(_config.ShareTitle)
                    ? "这关太上头了，快来帮我过一关！"
                    : _config.ShareTitle;

                WX.OnShareAppMessage(new WXShareAppMessageParam
                {
                    title = shareTitle,
                    imageUrl = _config.ShareImageUrl ?? string.Empty
                }, _ => GameModule.Analytics.LogShare("APP_MESSAGE"));

                WX.OnShareTimeline(_ => GameModule.Analytics.LogShare("TIME_LINE"));

                WX.OnAddToFavorites(_ => GameModule.Analytics.LogAddToWishlist("favorites"));

                callback?.Invoke(true);
            });
        }

        public void Login(Action<LoginResult> callback)
        {
            WX.Login(new LoginOption
            {
                success = res =>
                {
                    string loginCode = res.code;
                    if (!string.IsNullOrEmpty(_config.OpenIdServerUrl) && !string.IsNullOrEmpty(loginCode))
                    {
                        GameModule.Driver.RunCoroutine(ExchangeOpenIdCoroutine(loginCode, callback));
                    }
                    else
                    {
                        callback?.Invoke(new LoginResult
                        {
                            IsSuccess = true,
                            Code = loginCode
                        });
                    }
                },
                fail = err =>
                {
                    Log.Error($"[WeChatSDK] WX.Login 失败: {err.errMsg}");
                    callback?.Invoke(new LoginResult { IsSuccess = false, ErrorMsg = err.errMsg });
                }
            });
        }

        private IEnumerator ExchangeOpenIdCoroutine(string code, Action<LoginResult> callback)
        {
            string url = $"{_config.OpenIdServerUrl.TrimEnd('/')}/api/get-openid";
            string bodyJson = JsonUtility.ToJson(new OpenIdReqBody
            {
                gameId = _config.GameId,
                code = code
            });
            byte[] raw = Encoding.UTF8.GetBytes(bodyJson);

            using var req = new UnityWebRequest(url, "POST")
            {
                uploadHandler = new UploadHandlerRaw(raw),
                downloadHandler = new DownloadHandlerBuffer(),
                timeout = 10
            };
            req.SetRequestHeader("Content-Type", "application/json");

            yield return req.SendWebRequest();

            if (req.result != UnityWebRequest.Result.Success)
            {
                Log.Warning($"[WeChatSDK] 换取 OpenID 网络失败 ({req.error})，仅返回临时 Code");
                callback?.Invoke(new LoginResult { IsSuccess = true, Code = code, ErrorMsg = req.error });
                yield break;
            }

            try
            {
                var resp = JsonUtility.FromJson<OpenIdRespWrapper>(req.downloadHandler.text);
                if (resp != null && resp.code == 0 && resp.data != null)
                {
                    callback?.Invoke(new LoginResult
                    {
                        IsSuccess = true,
                        Code = code,
                        OpenId = resp.data.openid,
                        UnionId = resp.data.unionid
                    });
                    yield break;
                }
            }
            catch (Exception e)
            {
                Log.Warning($"[WeChatSDK] 解析 OpenID 响应失败: {e.Message}");
            }

            callback?.Invoke(new LoginResult { IsSuccess = true, Code = code });
        }

        #region 激励视频与插屏广告

        public void ShowVideoAd(Action<bool> callback)
        {
            if (_videoAdCallback != null)
            {
                Log.Warning("[WeChatSDK] 激励视频正在展示中，忽略重复调用");
                callback?.Invoke(false);
                return;
            }

            if (_videoAd == null && !string.IsNullOrEmpty(_config.VideoAdId))
            {
                _videoAd = WX.CreateRewardedVideoAd(new WXCreateRewardedVideoAdParam { adUnitId = _config.VideoAdId });
                _videoAd.OnClose(OnVideoAdClose);
                _videoAd.OnError(OnVideoAdError);
            }

            if (_videoAd == null)
            {
                Log.Error("[WeChatSDK] VideoAdId 未配置！");
                callback?.Invoke(false);
                return;
            }

            _videoAdCallback = callback;
            PauseForVideoAd();

            _videoAd.Show(
                _ => GameModule.Analytics.LogAdImpression(AdTrackType.VideoAd),
                err =>
                {
                    Log.Error($"[WeChatSDK] 激励视频拉起失败: {err.errCode} {err.errMsg}");
                    GameModule.Driver.RunCoroutine(ResumeAfterVideoAdCoroutine(false));
                });
        }

        private void OnVideoAdClose(WXRewardedVideoAdOnCloseResponse res)
        {
            bool isEnded = res == null || res.isEnded;
            GameModule.Driver.RunCoroutine(ResumeAfterVideoAdCoroutine(isEnded));
        }

        private void OnVideoAdError(WXADErrorResponse err)
        {
            Log.Error($"[WeChatSDK] 激励视频错误: {err.errCode} {err.errMsg}");
            GameModule.Driver.RunCoroutine(ResumeAfterVideoAdCoroutine(false));
        }

        private void PauseForVideoAd()
        {
            if (_adPausedGame) return;
            _adPausedGame = true;
            GameModule.Driver.PauseGame();
        }

        private IEnumerator ResumeAfterVideoAdCoroutine(bool isEnded)
        {
            float waited = 0f;
            while (!_gameVisible && waited < 1.0f)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            yield return null;

            if (_adPausedGame)
            {
                _adPausedGame = false;
                GameModule.Driver.ResumeGame();
            }

            var cb = _videoAdCallback;
            _videoAdCallback = null;
            cb?.Invoke(isEnded);
        }

        public void ShowInterstitialAd(Action<bool> callback)
        {
            if (_interstitialAdCallback != null)
            {
                callback?.Invoke(false);
                return;
            }

            if (string.IsNullOrEmpty(_config.InterstitialAdId))
            {
                Log.Warning("[WeChatSDK] InterstitialAdId 未配置");
                callback?.Invoke(false);
                return;
            }

            _interstitialAdCallback = callback;
            _interstitialAd = WX.CreateInterstitialAd(new WXCreateInterstitialAdParam { adUnitId = _config.InterstitialAdId });
            _interstitialAd.OnClose(() =>
            {
                var cb = _interstitialAdCallback;
                _interstitialAdCallback = null;
                cb?.Invoke(true);
            });
            _interstitialAd.OnError(err =>
            {
                Log.Warning($"[WeChatSDK] 插屏广告错误: {err.errCode} {err.errMsg}");
                var cb = _interstitialAdCallback;
                _interstitialAdCallback = null;
                cb?.Invoke(false);
            });

            _interstitialAd.Show(
                _ => GameModule.Analytics.LogAdImpression(AdTrackType.InsertAd),
                err =>
                {
                    Log.Warning($"[WeChatSDK] 插屏广告 Show 失败: {err.errCode} {err.errMsg}");
                    var cb = _interstitialAdCallback;
                    _interstitialAdCallback = null;
                    cb?.Invoke(false);
                });
        }

        #endregion

        #region 分享 / 震动 / 隐私协议 / 用户授权

        public void Share(string customTitle = null, string customImageUrl = null)
        {
            WX.ShareAppMessage(new ShareAppMessageOption
            {
                title = string.IsNullOrEmpty(customTitle) ? _config.ShareTitle : customTitle,
                imageUrl = string.IsNullOrEmpty(customImageUrl) ? _config.ShareImageUrl : customImageUrl
            });
            GameModule.Analytics.LogShare("APP_MESSAGE");
        }

        public void Vibrate(bool isLong = false)
        {
            if (isLong) WX.VibrateLong(new VibrateLongOption());
            else WX.VibrateShort(new VibrateShortOption());
        }

        public void SetClipboardData(string text, Action<bool> callback = null)
        {
            WX.SetClipboardData(new SetClipboardDataOption
            {
                data = text ?? string.Empty,
                success = _ => callback?.Invoke(true),
                fail = _ => callback?.Invoke(false)
            });
        }

        public void OpenPrivacyContract(Action<bool> callback = null)
        {
            WX.OpenPrivacyContract(new OpenPrivacyContractOption
            {
                success = _ => callback?.Invoke(true),
                fail = _ => callback?.Invoke(false)
            });
        }

        public void FetchUserInfoSafe(Action<bool, string, string> callback)
        {
            string cachedNick = GameModule.Save.GetString(CacheNickKey, string.Empty);
            string cachedAvatar = GameModule.Save.GetString(CacheAvatarKey, string.Empty);
            if (!string.IsNullOrEmpty(cachedNick))
            {
                callback?.Invoke(true, cachedNick, cachedAvatar);
                return;
            }

            _fetchUserCallback = (ok, nick, avatar) =>
            {
                if (ok && !string.IsNullOrEmpty(nick))
                {
                    GameModule.Save.SetString(CacheNickKey, nick);
                    GameModule.Save.SetString(CacheAvatarKey, avatar ?? string.Empty);
                    GameModule.Save.Save();
                }
                callback?.Invoke(ok, nick, avatar);
            };

            _privacyAuthHandled = false;
            WX.GetPrivacySetting(new GetPrivacySettingOption
            {
                success = res =>
                {
                    if (res.needAuthorization)
                    {
                        WX.RequirePrivacyAuthorize(new RequirePrivacyAuthorizeOption
                        {
                            success = _ =>
                            {
                                _privacyAuthHandled = true;
                                CheckUserInfoScope();
                            },
                            fail = _ =>
                            {
                                _privacyAuthHandled = true;
                                _fetchUserCallback?.Invoke(false, string.Empty, string.Empty);
                                DestroyAuthButton();
                            }
                        });
                    }
                },
                complete = _ =>
                {
                    if (!_privacyAuthHandled) CheckUserInfoScope();
                }
            });
        }

        private void CheckUserInfoScope()
        {
            WX.GetSetting(new GetSettingOption
            {
                success = res =>
                {
                    if (res.authSetting == null || !res.authSetting.ContainsKey("scope.userInfo") || !res.authSetting["scope.userInfo"])
                    {
                        CreateFullScreenAuthButton();
                    }
                    else
                    {
                        WX.GetUserInfo(new GetUserInfoOption
                        {
                            lang = "zh_CN",
                            success = u => _fetchUserCallback?.Invoke(true, u.userInfo.nickName, u.userInfo.avatarUrl),
                            fail = _ =>
                            {
                                _fetchUserCallback?.Invoke(false, string.Empty, string.Empty);
                                DestroyAuthButton();
                            }
                        });
                    }
                },
                fail = _ =>
                {
                    _fetchUserCallback?.Invoke(false, string.Empty, string.Empty);
                    DestroyAuthButton();
                }
            });
        }

        private void CreateFullScreenAuthButton()
        {
            if (_wxUserInfoButton != null)
            {
                _wxUserInfoButton.Show();
                return;
            }

            _wxUserInfoButton = WX.CreateUserInfoButton(0, 0, Screen.width, Screen.height, "zh_CN", false);
            _wxUserInfoButton.OnTap(res =>
            {
                if (res != null && res.errCode == 0)
                {
                    _fetchUserCallback?.Invoke(true, res.userInfo.nickName, res.userInfo.avatarUrl);
                }
                else
                {
                    _fetchUserCallback?.Invoke(false, string.Empty, string.Empty);
                }
                DestroyAuthButton();
            });
        }

        public void DestroyAuthButton()
        {
            if (_wxUserInfoButton != null)
            {
                _wxUserInfoButton.Destroy();
                _wxUserInfoButton = null;
            }
        }

        #endregion

        #region 排行榜 / 场景值监听 / 平台工具

        public void PostRankScore(OpenDataRankMessage msg)
        {
            if (msg == null || msg.score <= 0) return;
            string json = JsonUtility.ToJson(msg);
            WX.GetOpenDataContext().PostMessage(json);
        }

        private void InitSceneListener()
        {
            if (_sceneListenerInitialized) return;
            _sceneListenerInitialized = true;

            var launchOpt = WX.GetLaunchOptionsSync();
            if (launchOpt != null) DispatchScene(launchOpt.scene);

            WX.OnShow(res =>
            {
                _gameVisible = true;
                GameModule.Driver.NotifyAppForeground();
                if (res != null) DispatchScene(res.scene);
            });

            WX.OnHide(_ =>
            {
                _gameVisible = false;
                GameModule.Driver.NotifyAppBackground();
            });

            WX.OnAudioInterruptionBegin(_ =>
            {
                GameModule.Audio.PauseAllForInterruption();
            });

            WX.OnAudioInterruptionEnd(_ =>
            {
                GameModule.Audio.RecoverAudioAfterInterruption();
            });
        }

        /// <summary>
        /// 微信小游戏冷启动新版本检测与强更引导（确保老玩家后台常驻旧包能及时重启升级）。
        /// </summary>
        private void CheckMiniGameUpdate()
        {
#if !UNITY_EDITOR
            try
            {
                var updateMgr = WX.GetUpdateManager();
                if (updateMgr == null) return;

                updateMgr.OnCheckForUpdate(res =>
                {
                    if (res != null && res.hasUpdate)
                    {
                        Log.Info("[WeChatSDK] 检测到小游戏新版本，正在后台下载...");
                    }
                });

                updateMgr.OnUpdateReady(_ =>
                {
                    Log.Info("[WeChatSDK] 小游戏新版本已下载完成，弹窗提示重启应用");
                    WX.ShowModal(new ShowModalOption
                    {
                        title = "更新提示",
                        content = "发现新版本，请重启游戏以体验最新内容！",
                        showCancel = false,
                        confirmText = "立即重启",
                        success = modalRes =>
                        {
                            if (modalRes != null && modalRes.confirm)
                            {
                                GameModule.Save.Save();
                                updateMgr.ApplyUpdate();
                            }
                        }
                    });
                });

                updateMgr.OnUpdateFailed(_ =>
                {
                    Log.Warning("[WeChatSDK] 小游戏新版本下载失败，将在下次冷启动重试");
                });
            }
            catch (Exception e)
            {
                Log.Warning($"[WeChatSDK] 注册版本更新检测异常: {e.Message}");
            }
#endif
        }

        private void DispatchScene(double scene)
        {
            int sceneCode = (int)Math.Round(scene);
            ESceneLaunchType launchType = sceneCode switch
            {
                1023 => ESceneLaunchType.DesktopShortcut,
                1103 or 1104 => ESceneLaunchType.MyMiniProgram,
                1387 => ESceneLaunchType.DirectPlay,
                _ => ESceneLaunchType.Normal
            };

            if (launchType != ESceneLaunchType.Normal)
            {
                GameEvent.Publish(new SDKSceneLaunchEvent
                {
                    LaunchType = launchType,
                    RawSceneCode = sceneCode.ToString()
                });
            }
        }

        public bool IsFromSidebar() => false;

        public void CheckSidebarAvailable(Action<bool> callback) => callback?.Invoke(false);

        public void NavigateToSidebar(Action<bool> callback = null) => callback?.Invoke(false);

        public void AddToDesktop(Action<bool> callback = null)
        {
            var dev = WX.GetDeviceInfo();
            if (dev != null && !string.IsNullOrEmpty(dev.platform) && dev.platform.ToLowerInvariant().Contains("ios"))
            {
                Log.Warning("[WeChatSDK] iOS 不支持添加桌面快捷方式");
                callback?.Invoke(false);
                return;
            }
            callback?.Invoke(true);
        }

        public bool IsPCDevice()
        {
            var dev = WX.GetDeviceInfo();
            if (dev == null || string.IsNullOrEmpty(dev.platform)) return false;
            string p = dev.platform.ToLowerInvariant();
            return p == "windows" || p == "mac";
        }

        #endregion
    }
}
#endif
