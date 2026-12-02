using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using YooAsset;

namespace SimpleFramework.Editor
{
    /// <summary>
    /// 快捷启动与编辑器资源运行模式菜单（选择加载源时，自动同步「运行时从哪加载」与「打包时是否拷入 StreamingAssets」）。
    /// </summary>
    public static class EditorQuickMenu
    {
        private const string MainScenePath = "Assets/Scenes/main.unity";

        private const string MenuSim = "SimpleFramework/资源运行模式 (Editor)/1. 编辑器模拟模式 (免打 AB，日常开发推荐)";
        private const string MenuStreaming = "SimpleFramework/资源运行模式 (Editor)/2. 从 StreamingAssets 加载 (打包自动拷入 StreamingAssets)";
        private const string MenuRemoteCdn = "SimpleFramework/资源运行模式 (Editor)/3. 从远端 CDN 加载 (打包不拷入 StreamingAssets)";
        private const string MenuHybrid = "SimpleFramework/资源运行模式 (Editor)/4. 混合热更模式 (仅拷 PRELOAD 首包至 StreamingAssets + 其余走 CDN)";

        [MenuItem("SimpleFramework/快捷运行/从启动场景运行 (Play Main Scene) %#p", priority = 1)]
        public static void PlayFromMainScene()
        {
            if (EditorApplication.isPlaying)
            {
                EditorApplication.isPlaying = false;
                return;
            }

            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                EditorSceneManager.OpenScene(MainScenePath);
                EditorApplication.isPlaying = true;
            }
        }

        [MenuItem(MenuSim, priority = 20)]
        public static void SetSimulateMode()
        {
            EditorPrefs.SetBool(FrameworkSettings.EditorSimulatePrefKey, true);
            Debug.Log("<b><color=#2ECC71>[SimpleFramework] 已切换为：编辑器模拟模式（免打 AB 直接运行）</color></b>");
        }

        [MenuItem(MenuSim, true)]
        public static bool ValidateSimulateMode()
        {
            Menu.SetChecked(MenuSim, IsSimulateMode());
            return true;
        }

        [MenuItem(MenuStreaming, priority = 21)]
        public static void SetStreamingAssetsMode()
        {
            EditorPrefs.SetBool(FrameworkSettings.EditorSimulatePrefKey, false);
            AssetBundleBuildTool.SetLoadSourceAndSyncBuildConfig(EResourceLoadSource.StreamingAssets);
            Debug.Log("<b><color=#2ECC71>[SimpleFramework] 已切换为：从 StreamingAssets 加载 -> 后续打包将自动拷入 StreamingAssets，运行时直接从包内读取！</color></b>");
        }

        [MenuItem(MenuStreaming, true)]
        public static bool ValidateStreamingAssetsMode()
        {
            Menu.SetChecked(MenuStreaming, !IsSimulateMode() && GetCurrentLoadSource() == EResourceLoadSource.StreamingAssets);
            return true;
        }

        [MenuItem(MenuRemoteCdn, priority = 22)]
        public static void SetRemoteCdnMode()
        {
            EditorPrefs.SetBool(FrameworkSettings.EditorSimulatePrefKey, false);
            AssetBundleBuildTool.SetLoadSourceAndSyncBuildConfig(EResourceLoadSource.RemoteCDN);
            Debug.Log("<b><color=#2ECC71>[SimpleFramework] 已切换为：从远端 CDN 加载 -> 后续打包将不拷入 StreamingAssets 并自动清理残留，运行时从 CDN 拉取！</color></b>");
        }

        [MenuItem(MenuRemoteCdn, true)]
        public static bool ValidateRemoteCdnMode()
        {
            Menu.SetChecked(MenuRemoteCdn, !IsSimulateMode() && GetCurrentLoadSource() == EResourceLoadSource.RemoteCDN);
            return true;
        }

        [MenuItem(MenuHybrid, priority = 23)]
        public static void SetHybridMode()
        {
            EditorPrefs.SetBool(FrameworkSettings.EditorSimulatePrefKey, false);
            AssetBundleBuildTool.SetLoadSourceAndSyncBuildConfig(EResourceLoadSource.HybridTagAndCDN);
            Debug.Log("<b><color=#2ECC71>[SimpleFramework] 已切换为：混合热更模式 -> 打包仅拷贝 PRELOAD 标签至 StreamingAssets，其余从 CDN 拉取！</color></b>");
        }

        [MenuItem(MenuHybrid, true)]
        public static bool ValidateHybridMode()
        {
            Menu.SetChecked(MenuHybrid, !IsSimulateMode() && GetCurrentLoadSource() == EResourceLoadSource.HybridTagAndCDN);
            return true;
        }

        [MenuItem("SimpleFramework/开发辅助/一键清空本地 PlayerPrefs 存档", priority = 50)]
        public static void ClearAllPlayerPrefs()
        {
            PlayerPrefs.DeleteAll();
            PlayerPrefs.Save();
            Debug.Log("<b><color=#F39C12>[SimpleFramework] 本地 PlayerPrefs 存档已全部清空。</color></b>");
        }

        private static bool IsSimulateMode()
        {
            return EditorPrefs.GetBool(FrameworkSettings.EditorSimulatePrefKey, true);
        }

        private static EResourceLoadSource GetCurrentLoadSource()
        {
            var fw = AssetDatabase.LoadAssetAtPath<FrameworkSettings>("Assets/Resources/FrameworkSettings.asset");
            return fw != null ? fw.LoadSource : EResourceLoadSource.RemoteCDN;
        }
    }
}
