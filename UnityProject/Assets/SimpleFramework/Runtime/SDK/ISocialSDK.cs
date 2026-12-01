using System;

namespace SimpleFramework
{
    public enum ESceneLaunchType
    {
        Normal = 0,
        DesktopShortcut = 1,   // 桌面快捷方式启动（如微信 1023）
        MyMiniProgram = 2,     // 我的小程序启动（如微信 1103 / 1104）
        Sidebar = 3,           // 侧边栏复访进入（如抖音 sidebar_card）
        DirectPlay = 4,        // 直玩 / Feed 流进入（如微信 1387 / 抖音 3041）
    }

    /// <summary>
    /// 平台场景启动强类型事件（通过 GameEvent.Subscribe&lt;SDKSceneLaunchEvent&gt; 监听，彻底解耦业务领奖逻辑）。
    /// </summary>
    public struct SDKSceneLaunchEvent
    {
        public ESceneLaunchType LaunchType;
        public string RawSceneCode;
    }

    [Serializable]
    public class LoginResult
    {
        public bool IsSuccess;
        public string Code;
        public string AnonymousCode;
        public string OpenId;
        public string UnionId;
        public string ErrorMsg;
    }

    [Serializable]
    public class OpenDataRankMessage : IReference
    {
        public string type = "setUserRecord";
        public int score;

        public void Clear()
        {
            type = "setUserRecord";
            score = 0;
        }
    }

    /// <summary>
    /// 小游戏平台能力统一抽象接口（微信 / 抖音 / Editor Mock 共用，零业务耦合）。
    /// </summary>
    public interface ISocialSDK
    {
        void Init(Action<bool> callback = null);
        void Login(Action<LoginResult> callback);

        void ShowVideoAd(Action<bool> callback);
        void ShowInterstitialAd(Action<bool> callback);

        void Share(string customTitle = null, string customImageUrl = null);
        void Vibrate(bool isLong = false);
        void SetClipboardData(string text, Action<bool> callback = null);
        void OpenPrivacyContract(Action<bool> callback = null);

        /// <summary>
        /// 获取平台昵称与头像（内部处理隐私协议弹窗与透明授权按钮）。
        /// callback: (isSuccess, nickName, avatarUrl)
        /// </summary>
        void FetchUserInfoSafe(Action<bool, string, string> callback);
        void DestroyAuthButton();

        /// <summary>开放数据域排行榜分数推送。</summary>
        void PostRankScore(OpenDataRankMessage msg);

        /// <summary>侧边栏 / 桌面快捷方式能力检测与跳转。</summary>
        bool IsFromSidebar();
        void CheckSidebarAvailable(Action<bool> callback);
        void NavigateToSidebar(Action<bool> callback = null);
        void AddToDesktop(Action<bool> callback = null);

        bool IsPCDevice();
    }
}
