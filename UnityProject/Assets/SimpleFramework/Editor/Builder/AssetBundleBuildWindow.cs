using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using YooAsset;
using YooAsset.Editor;

namespace SimpleFramework.Editor
{
    /// <summary>
    /// SimpleFramework 一体化资源打包与多端（微信小游戏 / 抖音小游戏 / Android APK / iOS）出包工作台。
    /// </summary>
    public sealed class AssetBundleBuildWindow : EditorWindow
    {
        private static readonly string[] PlatformLabels =
        {
            "WebGL (微信 / 抖音小游戏)",
            "Android (APK)",
            "iOS (Xcode)",
            "Windows 64-bit"
        };

        private static readonly BuildTarget[] PlatformTargets =
        {
            BuildTarget.WebGL,
            BuildTarget.Android,
            BuildTarget.iOS,
            BuildTarget.StandaloneWindows64
        };

        private AssetBundleBuildConfig _cfg;
        private Vector2 _scrollPos;
        private bool _foldoutOptimize = true;
        private bool _foldoutCdn = true;
        private bool _foldoutPlayer = true;
        private string _lastBuildSummaryText = string.Empty;

        [MenuItem("SimpleFramework/资源打包/打开一键资源打包与出包面板", priority = 15)]
        public static void ShowWindow()
        {
            var win = GetWindow<AssetBundleBuildWindow>("资源打包工作台");
            win.minSize = new Vector2(520f, 640f);
            win.Show();
        }

        private void OnEnable()
        {
            _cfg = AssetBundleBuildTool.LoadSavedConfig();
            if (string.IsNullOrEmpty(_cfg.PlayerOutputPath))
            {
                _cfg.PlayerOutputPath = GetDefaultPlayerOutputPath(_cfg.BuildTarget, _cfg.PackageVersion);
            }
        }

        private void OnDisable()
        {
            AssetBundleBuildTool.SaveConfig(_cfg);
        }

        private void OnGUI()
        {
            if (_cfg == null) _cfg = AssetBundleBuildTool.LoadSavedConfig();

            _scrollPos = EditorGUILayout.BeginScrollView(_scrollPos);

            DrawHeaderAndPresets();
            EditorGUILayout.Space(6);
            DrawCoreBuildSection();
            EditorGUILayout.Space(6);
            DrawSizeOptimizeSection();
            EditorGUILayout.Space(6);
            DrawCdnAndMiniGameSection();
            EditorGUILayout.Space(6);
            DrawNativePlayerSection();
            EditorGUILayout.Space(10);
            DrawActionButtons();

            if (!string.IsNullOrEmpty(_lastBuildSummaryText))
            {
                EditorGUILayout.Space(8);
                EditorGUILayout.HelpBox(_lastBuildSummaryText, MessageType.Info);
            }

            EditorGUILayout.EndScrollView();
        }

        private void DrawHeaderAndPresets()
        {
            EditorGUILayout.Space(6);
            var titleStyle = new GUIStyle(EditorStyles.boldLabel) { fontSize = 15 };
            EditorGUILayout.LabelField("SimpleFramework 资源打包与多端发布工作台", titleStyle);

            EditorGUILayout.BeginVertical("HelpBox");
            EditorGUILayout.LabelField("场景预设一键切换（自动匹配最优拷贝与压缩策略）：", EditorStyles.miniBoldLabel);
            EditorGUILayout.BeginHorizontal();

            if (GUILayout.Button("1. 小游戏远端 CDN 预设\n(首包最小 <1MB)", GUILayout.Height(36)))
            {
                _cfg.BuildTarget = BuildTarget.WebGL;
                _cfg.CompressOption = ECompressOption.LZ4;
                _cfg.FileNameStyle = EFileNameStyle.HashName;
                _cfg.BuildinFileCopyOption = EBuildinFileCopyOption.None;
                _cfg.CleanStreamingAssetsWhenCopyNone = true;
                _cfg.StripTypeTreeReleaseOnly = false;
                SetFrameworkPlayMode(isWebGL: true, EPlayMode.WebPlayMode);
                AssetBundleBuildTool.SaveConfig(_cfg);
            }

            if (GUILayout.Button("2. APK / iOS 单机整包预设\n(资源全进包，免 CDN)", GUILayout.Height(36)))
            {
                if (_cfg.BuildTarget == BuildTarget.WebGL) _cfg.BuildTarget = BuildTarget.Android;
                _cfg.CompressOption = ECompressOption.LZ4;
                _cfg.FileNameStyle = EFileNameStyle.HashName;
                _cfg.BuildinFileCopyOption = EBuildinFileCopyOption.ClearAndCopyAll;
                _cfg.StripTypeTreeReleaseOnly = false;
                _cfg.PlayerOutputPath = GetDefaultPlayerOutputPath(_cfg.BuildTarget, _cfg.PackageVersion);
                SetFrameworkPlayMode(isWebGL: false, EPlayMode.OfflinePlayMode);
                AssetBundleBuildTool.SaveConfig(_cfg);
            }

            if (GUILayout.Button("3. APK / iOS 热更首包预设\n(仅拷 PRELOAD 标签)", GUILayout.Height(36)))
            {
                if (_cfg.BuildTarget == BuildTarget.WebGL) _cfg.BuildTarget = BuildTarget.Android;
                _cfg.CompressOption = ECompressOption.LZ4;
                _cfg.FileNameStyle = EFileNameStyle.HashName;
                _cfg.BuildinFileCopyOption = EBuildinFileCopyOption.ClearAndCopyByTags;
                _cfg.BuildinFileCopyTags = "PRELOAD";
                _cfg.StripTypeTreeReleaseOnly = false;
                _cfg.PlayerOutputPath = GetDefaultPlayerOutputPath(_cfg.BuildTarget, _cfg.PackageVersion);
                SetFrameworkPlayMode(isWebGL: false, EPlayMode.HostPlayMode);
                AssetBundleBuildTool.SaveConfig(_cfg);
            }

            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();
        }

        private void DrawCoreBuildSection()
        {
            EditorGUILayout.BeginVertical("HelpBox");
            EditorGUILayout.LabelField("基础 AssetBundle 参数", EditorStyles.boldLabel);

            int curIdx = System.Array.IndexOf(PlatformTargets, _cfg.BuildTarget);
            if (curIdx < 0) curIdx = 0;
            int nextIdx = EditorGUILayout.Popup("目标平台", curIdx, PlatformLabels);
            if (nextIdx != curIdx)
            {
                _cfg.BuildTarget = PlatformTargets[nextIdx];
                _cfg.PlayerOutputPath = GetDefaultPlayerOutputPath(_cfg.BuildTarget, _cfg.PackageVersion);
            }

            _cfg.PackageName = EditorGUILayout.TextField("资源包名 (Package)", _cfg.PackageName);
            _cfg.BuildPipeline = (EBuildPipeline)EditorGUILayout.EnumPopup("构建管线", _cfg.BuildPipeline);
            _cfg.CompressOption = (ECompressOption)EditorGUILayout.EnumPopup("AB 压缩格式", _cfg.CompressOption);
            _cfg.FileNameStyle = (EFileNameStyle)EditorGUILayout.EnumPopup("文件名样式", _cfg.FileNameStyle);

            // 版本号 +1 与时间戳按钮
            EditorGUILayout.BeginHorizontal();
            _cfg.PackageVersion = EditorGUILayout.TextField("资源版本号", _cfg.PackageVersion);
            if (GUILayout.Button("+1 自增", GUILayout.Width(68)))
            {
                _cfg.PackageVersion = IncrementVersionTail(_cfg.PackageVersion);
                GUI.FocusControl(null);
            }
            if (GUILayout.Button("时间戳", GUILayout.Width(60)))
            {
                _cfg.PackageVersion = AssetBundleBuildConfig.GenerateTimestampVersion();
                GUI.FocusControl(null);
            }
            EditorGUILayout.EndHorizontal();

            // 输出根目录
            EditorGUILayout.BeginHorizontal();
            _cfg.OutputRoot = EditorGUILayout.TextField("AB 输出根目录", _cfg.OutputRoot);
            if (GUILayout.Button("浏览", GUILayout.Width(52)))
            {
                string picked = EditorUtility.OpenFolderPanel("选择 AB 输出根目录", AssetBundleBuildTool.ResolveOutputRoot(_cfg.OutputRoot), "");
                if (!string.IsNullOrEmpty(picked))
                {
                    _cfg.OutputRoot = picked;
                    GUI.FocusControl(null);
                }
            }
            if (GUILayout.Button("打开", GUILayout.Width(52)))
            {
                AssetBundleBuildTool.OpenBundlesFolder();
            }
            EditorGUILayout.EndHorizontal();

            // StreamingAssets 拷贝策略
            _cfg.BuildinFileCopyOption = (EBuildinFileCopyOption)EditorGUILayout.EnumPopup("StreamingAssets 拷贝", _cfg.BuildinFileCopyOption);
            if (_cfg.BuildinFileCopyOption is EBuildinFileCopyOption.ClearAndCopyByTags or EBuildinFileCopyOption.OnlyCopyByTags)
            {
                _cfg.BuildinFileCopyTags = EditorGUILayout.TextField("保留拷贝 Tag (分号分隔)", _cfg.BuildinFileCopyTags);
            }
            else if (_cfg.BuildinFileCopyOption == EBuildinFileCopyOption.None)
            {
                _cfg.CleanStreamingAssetsWhenCopyNone = EditorGUILayout.ToggleLeft(
                    "构建前自动清空 Assets/StreamingAssets/yoo 旧残留（确保小游戏首包最小）",
                    _cfg.CleanStreamingAssetsWhenCopyNone);
            }

            EditorGUILayout.EndVertical();
        }

        private void DrawSizeOptimizeSection()
        {
            _foldoutOptimize = EditorGUILayout.BeginFoldoutHeaderGroup(_foldoutOptimize, "包体瘦身与增量加速选项");
            if (_foldoutOptimize)
            {
                EditorGUILayout.BeginVertical("HelpBox");
                if (_cfg.BuildPipeline == EBuildPipeline.ScriptableBuildPipeline)
                {
                    _cfg.ReplaceAssetPathWithAddress = EditorGUILayout.ToggleLeft("使用短 Address 替代完整资产路径（推荐开启，降低运行时清单内存）", _cfg.ReplaceAssetPathWithAddress);
                    _cfg.StripTypeTreeReleaseOnly = EditorGUILayout.ToggleLeft("剥离 AB 内置 TypeTree（注意：开启后仅真机/微信工具可加载，Unity 编辑器内无法直接加载该 AB！）", _cfg.StripTypeTreeReleaseOnly);
                    if (_cfg.StripTypeTreeReleaseOnly && _cfg.StripUnityVersion)
                    {
                        _cfg.StripUnityVersion = false;
                    }

                    using (new EditorGUI.DisabledScope(_cfg.StripTypeTreeReleaseOnly))
                    {
                        _cfg.StripUnityVersion = EditorGUILayout.ToggleLeft("剥离 Bundle 头引擎版本号（与剥离 TypeTree 互斥）", _cfg.StripUnityVersion);
                    }
                }
                _cfg.EnableSharePackRule = EditorGUILayout.ToggleLeft("开启公共引用资源自动抽包（防止同一张贴图重复打进多个界面 AB）", _cfg.EnableSharePackRule);
                _cfg.UseAssetDependencyDB = EditorGUILayout.ToggleLeft("启用资源依赖缓存数据库（大幅提升二次构建收集速度）", _cfg.UseAssetDependencyDB);
                bool allowOverwrite = EditorGUILayout.ToggleLeft("允许覆盖已有同名版本目录（开发期免改版本号反复打包，仍保留 OutputCache 增量加速）", !_cfg.PreventOverwriteExistingVersion);
                _cfg.PreventOverwriteExistingVersion = !allowOverwrite;
                _cfg.ClearBuildCache = EditorGUILayout.ToggleLeft("清空历史缓存全量重建（日常勾选关闭走极速增量构建）", _cfg.ClearBuildCache);
                EditorGUILayout.EndVertical();
            }
            EditorGUILayout.EndFoldoutHeaderGroup();
        }

        private void DrawCdnAndMiniGameSection()
        {
            _foldoutCdn = EditorGUILayout.BeginFoldoutHeaderGroup(_foldoutCdn, "远端 / 本地测试 CDN 联动与微信小游戏导出配置");
            if (_foldoutCdn)
            {
                EditorGUILayout.BeginVertical("HelpBox");

                // 内嵌本地静态 CDN 快捷栏
                EditorGUILayout.BeginHorizontal();
                var richLabel = new GUIStyle(EditorStyles.miniBoldLabel) { richText = true };
                string localState = LocalCdnServer.IsRunning
                    ? $"<color=#2ECC71>● 本地 CDN 运行中 ({LocalCdnServer.GetBaseUrl()})</color>"
                    : "<color=#95A5A6>○ 本地静态测试 CDN 未启动</color>";
                EditorGUILayout.LabelField(localState, richLabel);

                if (GUILayout.Button("一键启用本地测试 CDN", GUILayout.Width(142), GUILayout.Height(22)))
                {
                    LocalCdnServerWindow.SyncAndStartWithBuildConfig(_cfg);
                    GUI.FocusControl(null);
                    ShowNotification(new GUIContent("已启动本地 CDN 并自动填入配置！"));
                }
                if (GUILayout.Button("监控面板", GUILayout.Width(68), GUILayout.Height(22)))
                {
                    LocalCdnServerWindow.ShowWindow();
                }
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.Space(4);

                EditorGUILayout.LabelField("CDN 基础根地址（不含平台、包名与版本号后缀）：");
                _cfg.CdnBaseUrl = EditorGUILayout.TextField(_cfg.CdnBaseUrl);

                string finalCdn = _cfg.GetFinalCdnUrl();
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.SelectableLabel(finalCdn, EditorStyles.helpBox, GUILayout.Height(26));
                if (GUILayout.Button("复制 URL", GUILayout.Width(72), GUILayout.Height(26)))
                {
                    GUIUtility.systemCopyBuffer = finalCdn;
                    ShowNotification(new GUIContent("已复制最终 CDN 地址！"));
                }
                if (GUILayout.Button("同步至配置", GUILayout.Width(84), GUILayout.Height(26)))
                {
                    AssetBundleBuildTool.SaveConfig(_cfg);
                    SyncConfigsWithSmartWxCdn();
                    ShowNotification(new GUIContent("已写入 FrameworkSettings / 微信配置"));
                }
                EditorGUILayout.EndHorizontal();

                if (_cfg.BuildTarget == BuildTarget.WebGL)
                {
                    EditorGUILayout.Space(4);
                    EditorGUILayout.BeginHorizontal();
                    _cfg.WeChatExportPath = EditorGUILayout.TextField("微信导出目录", _cfg.WeChatExportPath);
                    if (GUILayout.Button("浏览", GUILayout.Width(52)))
                    {
                        string picked = EditorUtility.OpenFolderPanel("选择微信小游戏导出目录", _cfg.WeChatExportPath, "");
                        if (!string.IsNullOrEmpty(picked))
                        {
                            _cfg.WeChatExportPath = picked;
                            GUI.FocusControl(null);
                        }
                    }
                    if (GUILayout.Button("打开", GUILayout.Width(52)))
                    {
                        if (!Directory.Exists(_cfg.WeChatExportPath)) Directory.CreateDirectory(_cfg.WeChatExportPath);
                        EditorUtility.RevealInFinder(_cfg.WeChatExportPath);
                    }
                    EditorGUILayout.EndHorizontal();
                }

                EditorGUILayout.EndVertical();
            }
            EditorGUILayout.EndFoldoutHeaderGroup();
        }

        private void DrawNativePlayerSection()
        {
            if (_cfg.BuildTarget == BuildTarget.WebGL) return;

            _foldoutPlayer = EditorGUILayout.BeginFoldoutHeaderGroup(_foldoutPlayer, "原生安装包 (APK / iOS / PC) 输出配置");
            if (_foldoutPlayer)
            {
                EditorGUILayout.BeginVertical("HelpBox");
                EditorGUILayout.BeginHorizontal();
                _cfg.PlayerOutputPath = EditorGUILayout.TextField("安装包输出路径", _cfg.PlayerOutputPath);
                if (GUILayout.Button("选择", GUILayout.Width(56)))
                {
                    string ext = _cfg.BuildTarget == BuildTarget.Android ? "apk" : (_cfg.BuildTarget == BuildTarget.StandaloneWindows64 ? "exe" : "");
                    string picked = string.IsNullOrEmpty(ext)
                        ? EditorUtility.OpenFolderPanel("选择 Xcode 工程导出目录", _cfg.PlayerOutputPath, "")
                        : EditorUtility.SaveFilePanel("选择安装包保存路径", Path.GetDirectoryName(_cfg.PlayerOutputPath), Path.GetFileName(_cfg.PlayerOutputPath), ext);
                    if (!string.IsNullOrEmpty(picked))
                    {
                        _cfg.PlayerOutputPath = picked;
                        GUI.FocusControl(null);
                    }
                }
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.EndVertical();
            }
            EditorGUILayout.EndFoldoutHeaderGroup();
        }

        private void DrawActionButtons()
        {
            var boldBtn = new GUIStyle(GUI.skin.button) { fontSize = 13, fontStyle = FontStyle.Bold };

            // 1. 通用按钮：仅打包 AB 资源
            GUI.backgroundColor = new Color(0.24f, 0.72f, 0.96f);
            if (GUILayout.Button($"仅打包 {_cfg.BuildTarget} AssetBundle 资源 (快捷键 F8)", boldBtn, GUILayout.Height(40)))
            {
                AssetBundleBuildTool.SaveConfig(_cfg);
                AssetBundleBuildTool.SyncCdnAndExportConfigs(_cfg);
                RunBuildABAndRecordSummary(revealFolder: true);
            }
            GUI.backgroundColor = Color.white;

            EditorGUILayout.Space(6);

            // 2. 平台专属全流程一键按钮
            if (_cfg.BuildTarget == BuildTarget.WebGL)
            {
                bool hasWx = AssetBundleBuildTool.IsWeChatConverterAvailable();
                using (new EditorGUI.DisabledScope(!hasWx))
                {
                    GUI.backgroundColor = new Color(0.22f, 0.80f, 0.46f);
                    string label = hasWx
                        ? "一键全流程：打包 AB + 同步 CDN + 导出微信小游戏"
                        : "导出微信小游戏（需先在 SDK 切换菜单切入微信环境）";
                    if (GUILayout.Button(label, boldBtn, GUILayout.Height(44)))
                    {
                        if (EditorUtility.DisplayDialog("确认一键导出微信小游戏",
                                $"即将执行：\n1. 打包 WebGL AssetBundle (版本: {_cfg.PackageVersion})\n2. 同步 CDN: {_cfg.GetFinalCdnUrl()}\n3. 导出微信工程至: {_cfg.WeChatExportPath}",
                                "开始构建", "取消"))
                        {
                            AssetBundleBuildTool.SaveConfig(_cfg);
                            SyncConfigsWithSmartWxCdn();
                            var res = RunBuildABAndRecordSummary(revealFolder: false);
                            if (res.Success)
                            {
                                if (AssetBundleBuildTool.TriggerWeChatExport(_cfg.WeChatExportPath))
                                {
                                    // 若本地 CDN 正在运行，确保微信导出目录的 /wxwebgl 虚拟挂载实时对齐
                                    if (LocalCdnServer.IsRunning && !string.IsNullOrEmpty(_cfg.WeChatExportPath))
                                    {
                                        string wxWebgl = Path.Combine(Path.GetFullPath(_cfg.WeChatExportPath), "webgl").Replace('\\', '/');
                                        LocalCdnServer.Start(LocalCdnServer.ActivePort, LocalCdnServer.SavedRootDir, wxWebgl, silentResume: true);
                                    }
                                    EditorUtility.RevealInFinder(_cfg.WeChatExportPath);
                                }
                            }
                        }
                    }
                    GUI.backgroundColor = Color.white;
                }
            }
            else
            {
                GUI.backgroundColor = new Color(0.22f, 0.80f, 0.46f);
                if (GUILayout.Button($"一键全流程：打包 AB + 构建 {_cfg.BuildTarget} 安装包", boldBtn, GUILayout.Height(44)))
                {
                    if (EditorUtility.DisplayDialog("确认一键构建安装包",
                            $"即将构建 {_cfg.BuildTarget} AB 资源并打包客户端至：\n{_cfg.PlayerOutputPath}",
                            "开始构建", "取消"))
                    {
                        AssetBundleBuildTool.SaveConfig(_cfg);
                        AssetBundleBuildTool.SyncCdnAndExportConfigs(_cfg);
                        var res = RunBuildABAndRecordSummary(revealFolder: false);
                        if (res.Success && AssetBundleBuildTool.BuildNativePlayer(_cfg.BuildTarget, _cfg.PlayerOutputPath))
                        {
                            EditorUtility.RevealInFinder(_cfg.PlayerOutputPath);
                        }
                    }
                }
                GUI.backgroundColor = Color.white;
            }

            EditorGUILayout.Space(4);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("打开 YooAsset 收集器配置面板", GUILayout.Height(26)))
            {
                EditorApplication.ExecuteMenuItem("YooAsset/AssetBundle Collector");
            }
            if (GUILayout.Button("打开 YooAsset 官方构建器面板", GUILayout.Height(26)))
            {
                EditorApplication.ExecuteMenuItem("YooAsset/AssetBundle Builder");
            }
            EditorGUILayout.EndHorizontal();
        }

        private void SyncConfigsWithSmartWxCdn()
        {
            string baseClean = (_cfg.CdnBaseUrl ?? string.Empty).Trim().TrimEnd('/');
            bool isUsingLocalServer = LocalCdnServer.IsRunning &&
                                      baseClean.Equals(LocalCdnServer.GetBaseUrl(), System.StringComparison.OrdinalIgnoreCase);
            string wxOverride = isUsingLocalServer ? LocalCdnServer.GetWxWebglUrl() : null;
            AssetBundleBuildTool.SyncCdnAndExportConfigs(_cfg, wxDataCdnOverride: wxOverride);
        }

        private AssetBundleBuildTool.SummaryInfo RunBuildABAndRecordSummary(bool revealFolder)
        {
            var summary = AssetBundleBuildTool.BuildAssetBundles(_cfg);
            if (summary.Success)
            {
                double mb = summary.TotalBytes / (1024.0 * 1024.0);
                _lastBuildSummaryText = $"最近构建成功 [{System.DateTime.Now:HH:mm:ss}]\n输出目录: {summary.OutputDirectory}\nBundle 数量: {summary.BundleCount} 个 | 产物总大小: {mb:F2} MB ({summary.TotalBytes / 1024.0:F1} KB)";
                if (revealFolder && Directory.Exists(summary.OutputDirectory))
                {
                    EditorUtility.RevealInFinder(summary.OutputDirectory);
                }
            }
            else
            {
                _lastBuildSummaryText = $"构建失败: {summary.ErrorMessage}";
            }
            return summary;
        }

        private static void SetFrameworkPlayMode(bool isWebGL, EPlayMode mode)
        {
            var fw = AssetDatabase.LoadAssetAtPath<FrameworkSettings>("Assets/Resources/FrameworkSettings.asset");
            if (fw == null) return;
            if (isWebGL) fw.WebGLPlayMode = mode;
            else fw.MobilePlayMode = mode;
            EditorUtility.SetDirty(fw);
            AssetDatabase.SaveAssets();
        }

        private static string IncrementVersionTail(string ver)
        {
            if (string.IsNullOrEmpty(ver)) return "v1_1";
            Match m = Regex.Match(ver, @"\d+$");
            if (m.Success && int.TryParse(m.Value, out int n))
            {
                return ver[..m.Index] + (n + 1);
            }
            return ver + "_1";
        }

        private static string GetDefaultPlayerOutputPath(BuildTarget target, string version)
        {
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, "../../Builds")).Replace('\\', '/');
            return target switch
            {
                BuildTarget.Android => $"{root}/Android/{Application.productName}_{version}.apk",
                BuildTarget.iOS => $"{root}/iOS/XcodeProject",
                BuildTarget.StandaloneWindows64 => $"{root}/Windows/{Application.productName}.exe",
                _ => $"{root}/{target}"
            };
        }
    }
}
