using System.Runtime.InteropServices;
using UnityEngine;

namespace SimpleFramework
{
    /// <summary>
    /// DN SDK WebGL / 小游戏底层桥接封装（仅在 WebGL 真机且已获取 OpenID 时放行上报，杜绝空引用与非 WebGL 平台符号缺失报错）。
    /// </summary>
    internal static class DnSdkBridge
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern void SF_DnSetOpenId(string openId);
        [DllImport("__Internal")] private static extern void SF_DnOnAppStart();
        [DllImport("__Internal")] private static extern void SF_DnOnRegister();
        [DllImport("__Internal")] private static extern void SF_DnOnCreateRole(string roleName);
        [DllImport("__Internal")] private static extern void SF_DnOnReActive(int backFlowDay);
        [DllImport("__Internal")] private static extern void SF_DnOnLoadFinish();
        [DllImport("__Internal")] private static extern void SF_DnOnTutorialStart();
        [DllImport("__Internal")] private static extern void SF_DnOnTutorialFinish();
        [DllImport("__Internal")] private static extern void SF_DnOnAddToWishlist(string wishType);
        [DllImport("__Internal")] private static extern void SF_DnOnShare(string target);
        [DllImport("__Internal")] private static extern void SF_DnOnSubscribe();
        [DllImport("__Internal")] private static extern void SF_DnOnPurchase(int purchaseValue);
        [DllImport("__Internal")] private static extern void SF_DnOnLevelEnter(int levelId);
        [DllImport("__Internal")] private static extern void SF_DnOnLevelPass(int levelId, int adCount, float duration);
        [DllImport("__Internal")] private static extern void SF_DnOnLevelLose(int levelId, int adCount, float duration, float progress);
        [DllImport("__Internal")] private static extern void SF_DnOnLevelExit(int levelId, int adCount, float duration, float progress);
        [DllImport("__Internal")] private static extern void SF_DnOnAdPlacementShow(int adType);
        [DllImport("__Internal")] private static extern void SF_DnOnAdClick(int adType);
        [DllImport("__Internal")] private static extern void SF_DnOnAdImpression(int adType);
        [DllImport("__Internal")] private static extern void SF_DnOnAdFinish(int adType);
        [DllImport("__Internal")] private static extern void SF_DnTrackCustom(string eventName, string paramsJson);
#else
        private static void SF_DnSetOpenId(string openId) { }
        private static void SF_DnOnAppStart() { }
        private static void SF_DnOnRegister() { }
        private static void SF_DnOnCreateRole(string roleName) { }
        private static void SF_DnOnReActive(int backFlowDay) { }
        private static void SF_DnOnLoadFinish() { }
        private static void SF_DnOnTutorialStart() { }
        private static void SF_DnOnTutorialFinish() { }
        private static void SF_DnOnAddToWishlist(string wishType) { }
        private static void SF_DnOnShare(string target) { }
        private static void SF_DnOnSubscribe() { }
        private static void SF_DnOnPurchase(int purchaseValue) { }
        private static void SF_DnOnLevelEnter(int levelId) { }
        private static void SF_DnOnLevelPass(int levelId, int adCount, float duration) { }
        private static void SF_DnOnLevelLose(int levelId, int adCount, float duration, float progress) { }
        private static void SF_DnOnLevelExit(int levelId, int adCount, float duration, float progress) { }
        private static void SF_DnOnAdPlacementShow(int adType) { }
        private static void SF_DnOnAdClick(int adType) { }
        private static void SF_DnOnAdImpression(int adType) { }
        private static void SF_DnOnAdFinish(int adType) { }
        private static void SF_DnTrackCustom(string eventName, string paramsJson) { }
#endif

        private static string _openId;

        public static bool CanReport
        {
            get
            {
                if (Application.isEditor) return false;
#if UNITY_WEBGL
                var cfg = GameModule.SDK.CurrentConfig;
                return cfg != null && cfg.EnableDnSdkReport && !string.IsNullOrEmpty(_openId);
#else
                return false;
#endif
            }
        }

        public static void SetOpenId(string openId)
        {
            if (string.IsNullOrEmpty(openId)) return;
            _openId = openId;
            if (CanReport) SF_DnSetOpenId(openId);
        }

        public static void OnAppStart() { if (CanReport) SF_DnOnAppStart(); }
        public static void OnRegister() { if (CanReport) SF_DnOnRegister(); }
        public static void OnCreateRole(string roleName) { if (CanReport) SF_DnOnCreateRole(roleName ?? string.Empty); }
        public static void OnReActive(int backFlowDay) { if (CanReport) SF_DnOnReActive(backFlowDay); }
        public static void OnLoadFinish() { if (CanReport) SF_DnOnLoadFinish(); }
        public static void OnTutorialStart() { if (CanReport) SF_DnOnTutorialStart(); }
        public static void OnTutorialFinish() { if (CanReport) SF_DnOnTutorialFinish(); }
        public static void OnAddToWishlist(string wishType) { if (CanReport) SF_DnOnAddToWishlist(wishType ?? "default"); }
        public static void OnShare(string target) { if (CanReport) SF_DnOnShare(target ?? "APP_MESSAGE"); }
        public static void OnSubscribe() { if (CanReport) SF_DnOnSubscribe(); }
        public static void OnPurchase(int purchaseValue) { if (CanReport) SF_DnOnPurchase(purchaseValue); }
        public static void OnLevelEnter(int levelId) { if (CanReport) SF_DnOnLevelEnter(levelId); }
        public static void OnLevelPass(int levelId, int adCount, float duration) { if (CanReport) SF_DnOnLevelPass(levelId, adCount, duration); }
        public static void OnLevelLose(int levelId, int adCount, float duration, float progress) { if (CanReport) SF_DnOnLevelLose(levelId, adCount, duration, progress); }
        public static void OnLevelExit(int levelId, int adCount, float duration, float progress) { if (CanReport) SF_DnOnLevelExit(levelId, adCount, duration, progress); }
        public static void OnAdPlacementShow(int adType) { if (CanReport) SF_DnOnAdPlacementShow(adType); }
        public static void OnAdClick(int adType) { if (CanReport) SF_DnOnAdClick(adType); }
        public static void OnAdImpression(int adType) { if (CanReport) SF_DnOnAdImpression(adType); }
        public static void OnAdFinish(int adType) { if (CanReport) SF_DnOnAdFinish(adType); }
        public static void TrackCustom(string eventName, string paramsJson) { if (CanReport) SF_DnTrackCustom(eventName, paramsJson ?? "{}"); }
    }
}
