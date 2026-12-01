using UnityEditor;
using UnityEngine;

namespace SimpleFramework.Editor
{
    public sealed class DnSdkGenerator : EditorWindow
    {
        private const string DefaultAssetPath = "Assets/Resources/SDKConfigAsset.asset";
        private SDKConfig _sdkConfig;
        private bool _previewDouyin;

        [MenuItem("SimpleFramework/买量工具/DN SDK game.js 代码生成器", priority = 30)]
        public static void ShowWindow()
        {
            GetWindow<DnSdkGenerator>("DN SDK Generator");
        }

        private void OnEnable()
        {
            LoadOrFindConfig();
        }

        private void LoadOrFindConfig()
        {
            _sdkConfig = AssetDatabase.LoadAssetAtPath<SDKConfig>(DefaultAssetPath);
            if (_sdkConfig == null)
            {
                string[] guids = AssetDatabase.FindAssets("t:SDKConfig");
                if (guids.Length > 0)
                {
                    _sdkConfig = AssetDatabase.LoadAssetAtPath<SDKConfig>(AssetDatabase.GUIDToAssetPath(guids[0]));
                }
            }
        }

        private void OnGUI()
        {
            EditorGUILayout.Space(6);
            GUILayout.Label("DN SDK 小游戏入口注入代码生成器", EditorStyles.boldLabel);

            if (_sdkConfig == null)
            {
                EditorGUILayout.HelpBox("未找到 SDKConfigAsset.asset 配置文件。", MessageType.Warning);
                if (GUILayout.Button("自动创建 SDKConfigAsset.asset"))
                {
                    CreateDefaultSDKConfig();
                }
                return;
            }

            EditorGUILayout.ObjectField("SDK 配置文件", _sdkConfig, typeof(SDKConfig), false);
            _sdkConfig.CurrentGameType = (GameType)EditorGUILayout.EnumPopup("当前目标游戏", _sdkConfig.CurrentGameType);
            _previewDouyin = EditorGUILayout.Toggle("生成抖音端参数（不勾选为微信）", _previewDouyin);

            var group = _sdkConfig.GetGameGroup(_sdkConfig.CurrentGameType);
            PlatformItem item = group != null ? (_previewDouyin ? group.DouyinConfig : group.WechatConfig) : null;

            if (item == null)
            {
                EditorGUILayout.HelpBox("当前游戏未配置对应平台参数。", MessageType.Error);
                return;
            }

            string jsCode = BuildJsSnippet(item, _sdkConfig.CurrentGameType);

            GUI.backgroundColor = new Color(0.24f, 0.78f, 0.45f);
            if (GUILayout.Button("一键生成并复制到剪贴板", GUILayout.Height(36)))
            {
                GUIUtility.systemCopyBuffer = jsCode;
                EditorUtility.SetDirty(_sdkConfig);
                AssetDatabase.SaveAssets();
                EditorUtility.DisplayDialog("复制成功", $"已复制 [{_sdkConfig.CurrentGameType}] 的 game.js 初始化代码至剪贴板。", "确定");
            }
            GUI.backgroundColor = Color.white;

            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("game.js 注入代码预览：");
            EditorGUILayout.TextArea(jsCode, GUILayout.Height(190));
        }

        private static void CreateDefaultSDKConfig()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Resources"))
            {
                AssetDatabase.CreateFolder("Assets", "Resources");
            }
            var cfg = CreateInstance<SDKConfig>();
            cfg.SyncWithEnum();
            AssetDatabase.CreateAsset(cfg, DefaultAssetPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        private static string BuildJsSnippet(PlatformItem item, GameType gameType)
        {
            string actionSetId = string.IsNullOrEmpty(item.UserActionSetId) ? "0" : item.UserActionSetId;
            return $@"import {{ SDK }} from ""./dn-sdk-minigame.js"";

try {{
  // 自动匹配游戏矩阵: {gameType}
  GameGlobal.dnSDK = new SDK({{
    user_action_set_id: {actionSetId},
    secret_key: '{item.SecretKey}',
    appid: '{item.AppId}',
  }});
  GameGlobal.dnSDK.onAppStart();
}} catch (e) {{
  console.warn('[dnSDK] init error:', e);
}}";
        }
    }
}
