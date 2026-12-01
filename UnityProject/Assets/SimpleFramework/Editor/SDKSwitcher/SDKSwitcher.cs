using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace SimpleFramework.Editor
{
    /// <summary>
    /// 微信 / 抖音 / 纯净开发模式一键热插拔切换器：
    /// 物理隔离非当前平台 SDK 至 ../SDK_Storage，并排他性同步业务宏与 YooAsset 小游戏文件系统宏，彻底消除编译与宏分裂隐患。
    /// </summary>
    public static class SDKSwitcher
    {
        private const string WeChatAssetRelPath = "WX-WASM-SDK-V2";
        private const string DouyinAssetRelPath = "Plugins/ByteGame";

        // 微信环境同时激活业务层 UNITY_WEIXIN 与 YooAsset.MiniGame 所需的 WEIXINMINIGAME
        private static readonly string[] WeChatMacros = { "UNITY_WEIXIN", "WEIXINMINIGAME" };
        // 抖音环境同时激活业务层 UNITY_DOUYIN 与 YooAsset.MiniGame 所需的 DOUYINMINIGAME
        private static readonly string[] DouyinMacros = { "UNITY_DOUYIN", "DOUYINMINIGAME" };

        private static readonly string[] AllManagedMacros =
        {
            "UNITY_WEIXIN", "WEIXINMINIGAME", "WECHAT_MINIGAME",
            "UNITY_DOUYIN", "DOUYINMINIGAME", "UNITY_BYTEDANCE"
        };

        private static string StorageRoot => Path.GetFullPath(Path.Combine(Application.dataPath, "../SDK_Storage"));

        [MenuItem("SimpleFramework/SDK 切换/切换到【微信小游戏】环境", priority = 10)]
        public static void SwitchToWeChat()
        {
            EnsureStorageDirectory();
            MoveOutToStorage(DouyinAssetRelPath);
            if (!MoveInFromStorage(WeChatAssetRelPath))
            {
                Debug.LogWarning($"[SDKSwitcher] 未在 {StorageRoot}/{WeChatAssetRelPath} 或 Assets 中找到微信 SDK 目录，仅更新宏定义。");
            }

            ApplyPlatformMacros(WeChatMacros);
            AssetDatabase.Refresh();
            Debug.Log("<b><color=#2ECC71>[SDKSwitcher] 已切换至【微信小游戏】环境 (UNITY_WEIXIN;WEIXINMINIGAME)</color></b>");
        }

        [MenuItem("SimpleFramework/SDK 切换/切换到【抖音小游戏】环境", priority = 11)]
        public static void SwitchToDouyin()
        {
            EnsureStorageDirectory();
            MoveOutToStorage(WeChatAssetRelPath);
            if (!MoveInFromStorage(DouyinAssetRelPath))
            {
                Debug.LogWarning($"[SDKSwitcher] 未在 {StorageRoot}/{DouyinAssetRelPath} 或 Assets 中找到抖音 SDK 目录，仅更新宏定义。");
            }

            // 切离微信环境时重置 WebGL 模板为默认，避免残留 WXTemplate2022 报错
            PlayerSettings.WebGL.template = "APPLICATION:Default";
            ApplyPlatformMacros(DouyinMacros);
            AssetDatabase.Refresh();
            Debug.Log("<b><color=#2ECC71>[SDKSwitcher] 已切换至【抖音小游戏】环境 (UNITY_DOUYIN;DOUYINMINIGAME)</color></b>");
        }

        [MenuItem("SimpleFramework/SDK 切换/切换到【纯净 / 原生移动端(APK & iOS)】模式", priority = 12)]
        public static void SwitchToCleanEditorMode()
        {
            EnsureStorageDirectory();
            MoveOutToStorage(WeChatAssetRelPath);
            MoveOutToStorage(DouyinAssetRelPath);

            PlayerSettings.WebGL.template = "APPLICATION:Default";
            ApplyPlatformMacros(System.Array.Empty<string>());
            AssetDatabase.Refresh();
            Debug.Log("<b><color=#3498DB>[SDKSwitcher] 已切换至【纯净 / 原生移动端(APK & iOS)】模式：小游戏 SDK 已移出至 SDK_Storage。</color></b>");
        }

        private static void ApplyPlatformMacros(string[] activeMacros)
        {
            // 同时同步 WebGL 与 Standalone（方便在 Editor 未切 WebGL Target 时也可按需联调，WebGL 真机打包必生效）
            UpdateDefinesForGroup(BuildTargetGroup.WebGL, activeMacros);
            UpdateDefinesForGroup(BuildTargetGroup.Standalone, activeMacros);
        }

        private static void UpdateDefinesForGroup(BuildTargetGroup group, string[] activeMacros)
        {
            string raw = PlayerSettings.GetScriptingDefineSymbolsForGroup(group);
            var list = new List<string>(raw.Split(';'));
            list.RemoveAll(string.IsNullOrWhiteSpace);

            bool changed = false;
            for (int i = 0; i < AllManagedMacros.Length; i++)
            {
                if (list.Remove(AllManagedMacros[i])) changed = true;
            }

            for (int i = 0; i < activeMacros.Length; i++)
            {
                if (!list.Contains(activeMacros[i]))
                {
                    list.Add(activeMacros[i]);
                    changed = true;
                }
            }

            if (changed)
            {
                PlayerSettings.SetScriptingDefineSymbolsForGroup(group, string.Join(";", list));
            }
        }

        private static void EnsureStorageDirectory()
        {
            if (!Directory.Exists(StorageRoot))
            {
                Directory.CreateDirectory(StorageRoot);
            }
        }

        private static void MoveOutToStorage(string relPath)
        {
            string assetPath = Path.Combine(Application.dataPath, relPath);
            if (!Directory.Exists(assetPath)) return;

            string destPath = Path.Combine(StorageRoot, relPath);
            string destParent = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(destParent) && !Directory.Exists(destParent))
            {
                Directory.CreateDirectory(destParent);
            }

            if (Directory.Exists(destPath))
            {
                Directory.Delete(destPath, true);
            }

            Directory.Move(assetPath, destPath);
            string metaFile = assetPath + ".meta";
            if (File.Exists(metaFile)) File.Delete(metaFile);
        }

        private static bool MoveInFromStorage(string relPath)
        {
            string destPath = Path.Combine(Application.dataPath, relPath);
            if (Directory.Exists(destPath)) return true;

            string srcPath = Path.Combine(StorageRoot, relPath);
            if (!Directory.Exists(srcPath)) return false;

            string destParent = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(destParent) && !Directory.Exists(destParent))
            {
                Directory.CreateDirectory(destParent);
            }

            Directory.Move(srcPath, destPath);
            return true;
        }
    }
}
