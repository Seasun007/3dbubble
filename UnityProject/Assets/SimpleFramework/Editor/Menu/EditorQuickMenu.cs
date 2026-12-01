using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using YooAsset;

namespace SimpleFramework.Editor
{
    /// <summary>
    /// 快捷启动与编辑器资源运行模式菜单（一键从 main 场景启动、切换 YooAsset EditorPlayMode、清理本地存档）。
    /// </summary>
    public static class EditorQuickMenu
    {
        private const string MainScenePath = "Assets/Scenes/main.unity";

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

        [MenuItem("SimpleFramework/资源运行模式 (Editor)/1. 编辑器模拟模式 (EditorSimulateMode - 推荐日常开发)", priority = 20)]
        public static void SetSimulateMode() => SetPlayMode(EPlayMode.EditorSimulateMode);

        [MenuItem("SimpleFramework/资源运行模式 (Editor)/1. 编辑器模拟模式 (EditorSimulateMode - 推荐日常开发)", true)]
        public static bool ValidateSimulateMode()
        {
            Menu.SetChecked("SimpleFramework/资源运行模式 (Editor)/1. 编辑器模拟模式 (EditorSimulateMode - 推荐日常开发)", GetPlayMode() == EPlayMode.EditorSimulateMode);
            return true;
        }

        [MenuItem("SimpleFramework/资源运行模式 (Editor)/2. 单机包内模式 (OfflinePlayMode)", priority = 21)]
        public static void SetOfflineMode() => SetPlayMode(EPlayMode.OfflinePlayMode);

        [MenuItem("SimpleFramework/资源运行模式 (Editor)/2. 单机包内模式 (OfflinePlayMode)", true)]
        public static bool ValidateOfflineMode()
        {
            Menu.SetChecked("SimpleFramework/资源运行模式 (Editor)/2. 单机包内模式 (OfflinePlayMode)", GetPlayMode() == EPlayMode.OfflinePlayMode);
            return true;
        }

        [MenuItem("SimpleFramework/资源运行模式 (Editor)/3. 远端热更模式 (HostPlayMode)", priority = 22)]
        public static void SetHostMode() => SetPlayMode(EPlayMode.HostPlayMode);

        [MenuItem("SimpleFramework/资源运行模式 (Editor)/3. 远端热更模式 (HostPlayMode)", true)]
        public static bool ValidateHostMode()
        {
            Menu.SetChecked("SimpleFramework/资源运行模式 (Editor)/3. 远端热更模式 (HostPlayMode)", GetPlayMode() == EPlayMode.HostPlayMode);
            return true;
        }

        [MenuItem("SimpleFramework/资源运行模式 (Editor)/4. 小游戏 / WebGL 模式 (WebPlayMode)", priority = 23)]
        public static void SetWebMode() => SetPlayMode(EPlayMode.WebPlayMode);

        [MenuItem("SimpleFramework/资源运行模式 (Editor)/4. 小游戏 / WebGL 模式 (WebPlayMode)", true)]
        public static bool ValidateWebMode()
        {
            Menu.SetChecked("SimpleFramework/资源运行模式 (Editor)/4. 小游戏 / WebGL 模式 (WebPlayMode)", GetPlayMode() == EPlayMode.WebPlayMode);
            return true;
        }

        [MenuItem("SimpleFramework/开发辅助/一键清空本地 PlayerPrefs 存档", priority = 50)]
        public static void ClearAllPlayerPrefs()
        {
            PlayerPrefs.DeleteAll();
            PlayerPrefs.Save();
            Debug.Log("<b><color=#F39C12>[SimpleFramework] 本地 PlayerPrefs 存档已全部清空。</color></b>");
        }

        private static EPlayMode GetPlayMode()
        {
            return (EPlayMode)EditorPrefs.GetInt(FrameworkSettings.EditorPlayModePrefKey, (int)EPlayMode.EditorSimulateMode);
        }

        private static void SetPlayMode(EPlayMode mode)
        {
            EditorPrefs.SetInt(FrameworkSettings.EditorPlayModePrefKey, (int)mode);
            Debug.Log($"[SimpleFramework] Editor 资源运行模式已切换为: <b>{mode}</b>");
        }
    }
}
