using System;
using UnityEngine;

namespace SimpleFramework
{
    /// <summary>
    /// 单平台具体 SDK 与买量参数项（零业务耦合）。
    /// </summary>
    [Serializable]
    public class PlatformItem
    {
        [Header("基础平台标识")]
        [Tooltip("平台 AppId（微信 / 抖音小游戏 AppId）")]
        public string AppId;

        [Tooltip("内部游戏代号（用于后端换取 OpenID 等标识）")]
        public string GameId;

        [Header("登录与账号")]
        [Tooltip("勾选则在初始化 SDK 后自动调用平台 Login")]
        public bool EnableAutoLogin = false;

        [Tooltip("可选：通过 code 换取 OpenID 的服务端接口基础地址（留空则仅返回平台临时 code）")]
        public string OpenIdServerUrl;

        [Header("广告与分享配置")]
        [Tooltip("激励视频广告位 ID")]
        public string VideoAdId;

        [Tooltip("插屏广告位 ID")]
        public string InterstitialAdId;

        [Tooltip("默认分享标题")]
        public string ShareTitle;

        [Tooltip("默认分享图片 CDN URL")]
        public string ShareImageUrl;

        [Header("DN SDK 买量归因配置")]
        [Tooltip("勾选则启用 DN SDK 上报（需已获取 OpenID 且在真机环境）")]
        public bool EnableDnSdkReport = false;

        [Tooltip("DN SDK 行为数据源 ID (user_action_set_id)")]
        public string UserActionSetId;

        [Tooltip("DN SDK 密钥 (secret_key)")]
        public string SecretKey;

        [Header("抖音直玩 / Feed 流扩展参数")]
        public string StoreFeedContentId1;
        public string StoreFeedContentId2;
        public string StoreFeedContentId3;
    }

    [Serializable]
    public class GamePlatformConfig
    {
        [HideInInspector]
        public string InspectorTitle;

        public GameType GameType;

        [Header("微信小游戏参数")]
        public PlatformItem WechatConfig = new PlatformItem();

        [Header("抖音小游戏参数")]
        public PlatformItem DouyinConfig = new PlatformItem();

        [Header("Editor 模拟环境参数")]
        public PlatformItem EditorConfig = new PlatformItem();
    }
}
