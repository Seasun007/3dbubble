using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using YooAsset;
using YooAsset.Editor;
using BuildResult = YooAsset.Editor.BuildResult;

namespace SimpleFramework.Editor
{
    [Serializable]
    public sealed class AssetBundleBuildConfig
    {
        public string PackageName = "DefaultPackage";
        public BuildTarget BuildTarget = BuildTarget.WebGL;
        public EBuildPipeline BuildPipeline = EBuildPipeline.ScriptableBuildPipeline;
        public ECompressOption CompressOption = ECompressOption.LZ4;
        public EFileNameStyle FileNameStyle = EFileNameStyle.HashName;
        public EBuildinFileCopyOption BuildinFileCopyOption = EBuildinFileCopyOption.None;
        public string BuildinFileCopyTags = "PRELOAD";

        public string PackageVersion = "v1_0";
        public string OutputRoot = "Bundles";

        // 体积与构建速度核心开关（默认保留 TypeTree 以同时兼容 Editor 内直接加载 AB 测试与真机运行；极限发包可按需勾选剥离）
        public bool StripTypeTreeReleaseOnly = false;
        public bool ReplaceAssetPathWithAddress = true;
        public bool StripUnityVersion = false;
        public bool EnableSharePackRule = true;
        public bool UseAssetDependencyDB = true;
        public bool ClearBuildCache = false;
        public bool VerifyBuildingResult = true;
        public bool CleanStreamingAssetsWhenCopyNone = true;
        public bool PreventOverwriteExistingVersion = false;

        // CDN 与出包联动
        public string CdnBaseUrl = "https://your-cdn-domain.com/minigame/demo";
        public string WeChatExportPath = "";
        public string PlayerOutputPath = "";

        public string GetFinalCdnUrl()
        {
            string baseClean = (CdnBaseUrl ?? string.Empty).Trim().TrimEnd('/');
            if (string.IsNullOrEmpty(baseClean)) return string.Empty;
            return $"{baseClean}/{BuildTarget}/{PackageName}/{PackageVersion}";
        }

        public static string GenerateTimestampVersion()
        {
            return DateTime.Now.ToString("yyyyMMdd_HHmm");
        }
    }

    /// <summary>
    /// SimpleFramework 一键资源打包核心工具（支持菜单快捷键 F8、可视化窗口驱动、微信/APK/iOS 联动导出与命令行 CLI 打包）。
    /// </summary>
    [InitializeOnLoad]
    public static class AssetBundleBuildTool
    {
        private const string PrefKeyJson = "SimpleFramework.ABBuildConfig.Json";

        static AssetBundleBuildTool()
        {
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        /// <summary>
        /// 点击 Play 进入运行前自动自检：
        /// - 若选了 StreamingAssets 模式但尚未拷贝到 StreamingAssets，自动打包并拷入；
        /// - 若选了 RemoteCDN 模式但尚未打包，自动打包并清理 StreamingAssets 残留及拉起本地 CDN。
        /// </summary>
        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.ExitingEditMode) return;
            if (EditorPrefs.GetBool(FrameworkSettings.EditorSimulatePrefKey, true)) return;

            var fw = AssetDatabase.LoadAssetAtPath<FrameworkSettings>("Assets/Resources/FrameworkSettings.asset");
            EResourceLoadSource loadSource = fw != null ? fw.LoadSource : EResourceLoadSource.RemoteCDN;

            var cfg = LoadSavedConfig();
            cfg.BuildTarget = EditorUserBuildSettings.activeBuildTarget;
            ApplyLoadSourceToBuildConfig(loadSource, cfg);

            string outputRoot = ResolveOutputRoot(cfg.OutputRoot);
            string versionDir = Path.Combine(outputRoot, cfg.BuildTarget.ToString(), cfg.PackageName, cfg.PackageVersion);
            string reportFile = Path.Combine(versionDir, $"{cfg.PackageName}_{cfg.PackageVersion}.report");
            string streamingCatalog = Path.Combine(AssetBundleBuilderHelper.GetStreamingAssetsRoot(), cfg.PackageName, "BuildinCatalog.bytes");

            bool missingOrNoTypeTree = !Directory.Exists(versionDir) ||
                                       (File.Exists(reportFile) && File.ReadAllText(reportFile).Contains("\"DisableWriteTypeTree\": true"));
            bool missingStreamingCopy = loadSource != EResourceLoadSource.RemoteCDN && !File.Exists(streamingCatalog);

            if (missingOrNoTypeTree || missingStreamingCopy)
            {
                Debug.LogWarning($"[AssetBundleBuildTool] 检测到当前加载源 [{loadSource}] 所需资源包尚未就绪，正在自动执行一键构建同步...");
                cfg.StripTypeTreeReleaseOnly = false;
                SaveConfig(cfg);
                BuildAssetBundles(cfg);
            }
            else if (loadSource == EResourceLoadSource.RemoteCDN)
            {
                CleanStreamingAssetsYooFolder(AssetBundleBuilderHelper.GetStreamingAssetsRoot(), cfg.PackageName);
            }

            if (loadSource != EResourceLoadSource.StreamingAssets && !LocalCdnServer.IsRunning)
            {
                string url = fw != null ? (fw.HostServerURL ?? string.Empty) : string.Empty;
                if (string.IsNullOrEmpty(url) || url.Contains("127.0.0.1") || url.Contains("localhost") || url.Contains("your-cdn-domain.com"))
                {
                    LocalCdnServer.Start();
                }
            }
        }

        /// <summary>
        /// 统一修改资源加载源，并同步更新打包拷贝策略（StreamingAssets -> ClearAndCopyAll，RemoteCDN -> None）。
        /// </summary>
        public static void SetLoadSourceAndSyncBuildConfig(EResourceLoadSource loadSource, AssetBundleBuildConfig cfg = null)
        {
            var fw = AssetDatabase.LoadAssetAtPath<FrameworkSettings>("Assets/Resources/FrameworkSettings.asset");
            if (fw != null && fw.LoadSource != loadSource)
            {
                fw.LoadSource = loadSource;
                EditorUtility.SetDirty(fw);
                AssetDatabase.SaveAssets();
            }

            cfg ??= LoadSavedConfig();
            ApplyLoadSourceToBuildConfig(loadSource, cfg);
            SaveConfig(cfg);
        }

        public static void ApplyLoadSourceToBuildConfig(EResourceLoadSource loadSource, AssetBundleBuildConfig cfg)
        {
            if (cfg == null) return;
            switch (loadSource)
            {
                case EResourceLoadSource.StreamingAssets:
                    cfg.BuildinFileCopyOption = EBuildinFileCopyOption.ClearAndCopyAll;
                    break;
                case EResourceLoadSource.RemoteCDN:
                    cfg.BuildinFileCopyOption = EBuildinFileCopyOption.None;
                    cfg.CleanStreamingAssetsWhenCopyNone = true;
                    break;
                case EResourceLoadSource.HybridTagAndCDN:
                    cfg.BuildinFileCopyOption = EBuildinFileCopyOption.ClearAndCopyByTags;
                    if (string.IsNullOrEmpty(cfg.BuildinFileCopyTags)) cfg.BuildinFileCopyTags = "PRELOAD";
                    break;
            }
        }

        public sealed class SummaryInfo
        {
            public bool Success;
            public string OutputDirectory;
            public int BundleCount;
            public long TotalBytes;
            public string ErrorMessage;
        }

        [MenuItem("SimpleFramework/资源打包/一键打包当前平台 AB 资源 _F8", priority = 16)]
        public static void QuickBuildCurrentPlatformAB()
        {
            var cfg = LoadSavedConfig();
            cfg.BuildTarget = EditorUserBuildSettings.activeBuildTarget;
            var summary = BuildAssetBundles(cfg);
            if (summary.Success)
            {
                double sizeMb = summary.TotalBytes / (1024.0 * 1024.0);
                Debug.Log($"<b><color=#2ECC71>[AssetBundleBuildTool] 一键打包成功！平台: {cfg.BuildTarget} | 包数: {summary.BundleCount} | 总体积: {sizeMb:F2} MB\n输出目录: {summary.OutputDirectory}</color></b>");
            }
        }

        [MenuItem("SimpleFramework/资源打包/打开 AB 输出根目录 (Bundles)", priority = 17)]
        public static void OpenBundlesFolder()
        {
            var cfg = LoadSavedConfig();
            string absRoot = ResolveOutputRoot(cfg.OutputRoot);
            if (!Directory.Exists(absRoot))
            {
                Directory.CreateDirectory(absRoot);
            }
            EditorUtility.RevealInFinder(absRoot);
        }

        #region 配置读写

        public static AssetBundleBuildConfig LoadSavedConfig()
        {
            string json = EditorPrefs.GetString(PrefKeyJson, string.Empty);
            AssetBundleBuildConfig cfg = null;
            if (!string.IsNullOrEmpty(json))
            {
                try
                {
                    cfg = JsonUtility.FromJson<AssetBundleBuildConfig>(json);
                }
                catch
                {
                    cfg = null;
                }
            }

            if (cfg == null)
            {
                cfg = new AssetBundleBuildConfig
                {
                    BuildTarget = EditorUserBuildSettings.activeBuildTarget
                };
            }

            if (string.IsNullOrEmpty(cfg.WeChatExportPath))
            {
                cfg.WeChatExportPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../../Builds/WeChatMiniGame")).Replace('\\', '/');
            }

            if (cfg.StripTypeTreeReleaseOnly && cfg.StripUnityVersion)
            {
                cfg.StripUnityVersion = false;
            }

            return cfg;
        }

        public static void SaveConfig(AssetBundleBuildConfig cfg)
        {
            if (cfg == null) return;
            EditorPrefs.SetString(PrefKeyJson, JsonUtility.ToJson(cfg));
        }

        #endregion

        #region 核心构建逻辑

        public static SummaryInfo BuildAssetBundles(AssetBundleBuildConfig cfg, bool syncCopyWithLoadSource = true)
        {
            var summary = new SummaryInfo();
            if (cfg == null)
            {
                summary.ErrorMessage = "构建配置为空";
                return summary;
            }

            // 自动按 FrameworkSettings.LoadSource 对齐打包是否拷入 StreamingAssets（除非 CLI 显式指定了 -copyOption）
            if (syncCopyWithLoadSource)
            {
                var fw = AssetDatabase.LoadAssetAtPath<FrameworkSettings>("Assets/Resources/FrameworkSettings.asset");
                if (fw != null)
                {
                    ApplyLoadSourceToBuildConfig(fw.LoadSource, cfg);
                }
            }

            // 1. 确保 DefaultPackage 收集器已初始化并修复可能失效的路径
            ProjectBootstrapInitializer.EnsureDefaultYooCollectorPackage();
            AssetBundleCollectorSettingData.FixFile();
            AssetBundleCollectorSettingData.SaveFile();

            if (string.IsNullOrWhiteSpace(cfg.PackageName)) cfg.PackageName = "DefaultPackage";
            if (string.IsNullOrWhiteSpace(cfg.PackageVersion)) cfg.PackageVersion = AssetBundleBuildConfig.GenerateTimestampVersion();

            // 2. 自动保存当前未保存的场景（避免 YooAsset TaskPrepare 报 FoundUnsavedScene 中断构建）
            if (!Application.isBatchMode)
            {
                EditorSceneManager.SaveOpenScenes();
            }

            // 3. 当选择 None 不拷贝到 StreamingAssets 时（例如微信/抖音小游戏 CDN 模式），自动清空历史残留以保证首包 data.br 最小
            string streamingRoot = AssetBundleBuilderHelper.GetStreamingAssetsRoot();
            if (cfg.BuildinFileCopyOption == EBuildinFileCopyOption.None && cfg.CleanStreamingAssetsWhenCopyNone)
            {
                CleanStreamingAssetsYooFolder(streamingRoot, cfg.PackageName);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // 4. 组装 YooAsset 构建管线参数
            string outputRoot = ResolveOutputRoot(cfg.OutputRoot);
            IBuildPipeline pipeline;
            BuildParameters buildParameters;

            if (cfg.BuildPipeline == EBuildPipeline.BuiltinBuildPipeline)
            {
                var bp = new BuiltinBuildParameters
                {
                    CompressOption = cfg.CompressOption
                };
                pipeline = new BuiltinBuildPipeline();
                buildParameters = bp;
            }
            else
            {
                // Unity 底层硬性限制：DisableWriteTypeTree 与 StripUnityVersion 不能同时启用
                if (cfg.StripTypeTreeReleaseOnly && cfg.StripUnityVersion)
                {
                    cfg.StripUnityVersion = false;
                    SaveConfig(cfg);
                }

                var sbp = new ScriptableBuildParameters
                {
                    CompressOption = cfg.CompressOption,
                    DisableWriteTypeTree = cfg.StripTypeTreeReleaseOnly,
                    ReplaceAssetPathWithAddress = cfg.ReplaceAssetPathWithAddress,
                    StripUnityVersion = cfg.StripUnityVersion && !cfg.StripTypeTreeReleaseOnly,
                    WriteLinkXML = true,
                    BuiltinShadersBundleName = GetBuiltinShaderBundleName(cfg.PackageName)
                };
                pipeline = new ScriptableBuildPipeline();
                buildParameters = sbp;
            }

            buildParameters.BuildOutputRoot = outputRoot;
            buildParameters.BuildinFileRoot = streamingRoot;
            buildParameters.BuildPipeline = cfg.BuildPipeline.ToString();
            buildParameters.BuildBundleType = (int)EBuildBundleType.AssetBundle;
            buildParameters.BuildTarget = cfg.BuildTarget;
            buildParameters.PackageName = cfg.PackageName;
            buildParameters.PackageVersion = cfg.PackageVersion;
            buildParameters.EnableSharePackRule = cfg.EnableSharePackRule;
            buildParameters.SingleReferencedPackAlone = false; // 单独被引用的共享资源直接合入引用包，减少小文件请求数！
            buildParameters.VerifyBuildingResult = cfg.VerifyBuildingResult;
            buildParameters.FileNameStyle = cfg.FileNameStyle;
            buildParameters.BuildinFileCopyOption = cfg.BuildinFileCopyOption;
            buildParameters.BuildinFileCopyParams = cfg.BuildinFileCopyTags ?? string.Empty;
            buildParameters.ClearBuildCacheFiles = cfg.ClearBuildCache;
            buildParameters.UseAssetDependencyDB = cfg.UseAssetDependencyDB;

            // 5. 自动检测曾因互斥参数污染导致的 64B 空包缓存：若发现则自动开启一次性 ClearBuildCacheFiles 让 YooAsset 彻底清理 BuildCache
            string pipelineCacheDir = buildParameters.GetPipelineOutputDirectory();
            if (Directory.Exists(pipelineCacheDir) &&
                Directory.GetFiles(pipelineCacheDir, "*.bundle", SearchOption.TopDirectoryOnly).Any(f => new FileInfo(f).Length <= 128))
            {
                buildParameters.ClearBuildCacheFiles = true;
                Debug.LogWarning("[AssetBundleBuildTool] 检测到历史异常 64B 空包缓存，本次已自动启用全量缓存清理重建。");
            }

            // 6. 若允许覆盖同名版本目录（默认开启），清理该版本号目标文件夹（保留 OutputCache 增量缓存加速！），防止报 [ErrorCode115]
            string versionOutputDir = buildParameters.GetPackageOutputDirectory();
            if (!cfg.PreventOverwriteExistingVersion && Directory.Exists(versionOutputDir))
            {
                Directory.Delete(versionOutputDir, true);
                Debug.Log($"[AssetBundleBuildTool] 已自动清理旧同名版本输出目录（保留 OutputCache 增量缓存）: {versionOutputDir}");
            }

            Debug.Log($"[AssetBundleBuildTool] 开始构建 AB -> Target: {cfg.BuildTarget}, Version: {cfg.PackageVersion}, Pipeline: {cfg.BuildPipeline}, CopyOption: {cfg.BuildinFileCopyOption}");

            BuildResult result = pipeline.Run(buildParameters, true);
            if (!result.Success)
            {
                summary.Success = false;
                summary.ErrorMessage = result.ErrorInfo;
                Debug.LogError($"[AssetBundleBuildTool] 构建失败: {result.ErrorInfo}");
                return summary;
            }

            AssetDatabase.Refresh();

            // 若当前切入了微信小游戏环境，自动将 MiniGameConfig.CompileOptions.DeleteStreamingAssets 与拷贝策略保持一致
            SyncWeChatDeleteStreamingAssetsOption(cfg.BuildinFileCopyOption == EBuildinFileCopyOption.None);

            summary.Success = true;
            summary.OutputDirectory = result.OutputPackageDirectory;
            if (Directory.Exists(result.OutputPackageDirectory))
            {
                var files = Directory.GetFiles(result.OutputPackageDirectory, "*", SearchOption.TopDirectoryOnly)
                    .Where(f => !f.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && !f.EndsWith(".report", StringComparison.OrdinalIgnoreCase))
                    .ToArray();
                summary.BundleCount = files.Count(f => f.EndsWith(".bundle", StringComparison.OrdinalIgnoreCase));
                summary.TotalBytes = files.Sum(f => new FileInfo(f).Length);
            }

            return summary;
        }

        #endregion

        #region CDN 配置自动同步与微信/Player 一键导出

        /// <summary>
        /// 将拼接好的最终 CDN 地址同步写入 FrameworkSettings.asset 以及（若存在）微信 MiniGameConfig.asset。
        /// </summary>
        public static void SyncCdnAndExportConfigs(AssetBundleBuildConfig cfg, string wxDataCdnOverride = null)
        {
            if (cfg == null) return;
            string finalCdn = cfg.GetFinalCdnUrl();
            string wxCdn = !string.IsNullOrEmpty(wxDataCdnOverride) ? wxDataCdnOverride : finalCdn;

            // 1. 写入 FrameworkSettings.asset
            var fwSettings = AssetDatabase.LoadAssetAtPath<FrameworkSettings>("Assets/Resources/FrameworkSettings.asset");
            if (fwSettings != null && !string.IsNullOrEmpty(finalCdn))
            {
                fwSettings.HostServerURL = finalCdn;
                fwSettings.FallbackHostServerURL = finalCdn;
                EditorUtility.SetDirty(fwSettings);
                Debug.Log($"[AssetBundleBuildTool] 已更新 FrameworkSettings.HostServerURL => {finalCdn}");
            }

            // 2. 若当前已切入微信环境，同步更新 MiniGameConfig.asset 中的 CDN 与导出目录
            string[] wxGuids = AssetDatabase.FindAssets("MiniGameConfig t:ScriptableObject");
            if (wxGuids.Length > 0)
            {
                string wxAssetPath = AssetDatabase.GUIDToAssetPath(wxGuids[0]);
                var wxConfigObj = AssetDatabase.LoadAssetAtPath<ScriptableObject>(wxAssetPath);
                if (wxConfigObj != null)
                {
                    using var so = new SerializedObject(wxConfigObj);
                    if (!string.IsNullOrEmpty(wxCdn))
                    {
                        SetStringProperty(so, "ProjectConf.CDN", wxCdn);
                    }

                    if (!string.IsNullOrEmpty(cfg.WeChatExportPath))
                    {
                        string absExport = Path.GetFullPath(cfg.WeChatExportPath).Replace('\\', '/');
                        SetStringProperty(so, "ProjectConf.DST", absExport);
                        SetStringProperty(so, "ProjectConf.relativeDST", absExport);
                    }

                    so.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(wxConfigObj);
                    Debug.Log($"[AssetBundleBuildTool] 已同步更新微信 MiniGameConfig ({wxAssetPath})");
                }
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        public static bool IsWeChatConverterAvailable()
        {
            return FindEditorType("WeChatWASM.WXConvertCore") != null;
        }

        /// <summary>
        /// 通过反射调用微信转换插件 WeChatWASM.WXConvertCore.DoExport(true)，保持编辑器程序集零硬耦合。
        /// </summary>
        public static bool TriggerWeChatExport(string exportDir)
        {
            if (!string.IsNullOrEmpty(exportDir) && !Directory.Exists(exportDir))
            {
                Directory.CreateDirectory(exportDir);
            }

            Type wxCoreType = FindEditorType("WeChatWASM.WXConvertCore");
            if (wxCoreType == null)
            {
                Debug.LogError("[AssetBundleBuildTool] 未检测到微信转换插件 (WX-WASM-SDK-V2)，请先通过 [SimpleFramework -> SDK 切换 -> 切换到微信小游戏环境] 切入微信 SDK！");
                return false;
            }

            MethodInfo doExport = wxCoreType.GetMethod("DoExport", BindingFlags.Public | BindingFlags.Static);
            if (doExport == null)
            {
                Debug.LogError("[AssetBundleBuildTool] 未找到 WXConvertCore.DoExport 方法！");
                return false;
            }

            object ret = doExport.Invoke(null, new object[] { true });
            bool ok = ret != null && ret.ToString() == "SUCCEED";
            if (ok)
            {
                Debug.Log($"<b><color=#2ECC71>[AssetBundleBuildTool] 微信小游戏导出成功！目录: {exportDir}</color></b>");
            }
            else
            {
                Debug.LogError($"[AssetBundleBuildTool] 微信小游戏导出未成功，状态码: {ret}");
            }
            return ok;
        }

        /// <summary>
        /// 构建原生可执行包（Android APK / iOS Xcode 工程 / Windows Exe）。
        /// </summary>
        public static bool BuildNativePlayer(BuildTarget target, string outputLocationPath)
        {
            if (string.IsNullOrEmpty(outputLocationPath))
            {
                Debug.LogError("[AssetBundleBuildTool] Player 输出路径为空！");
                return false;
            }

            string parentDir = Path.GetDirectoryName(outputLocationPath);
            if (!string.IsNullOrEmpty(parentDir) && !Directory.Exists(parentDir))
            {
                Directory.CreateDirectory(parentDir);
            }

            BuildTargetGroup group = UnityEditor.BuildPipeline.GetBuildTargetGroup(target);
            if (EditorUserBuildSettings.activeBuildTarget != target)
            {
                EditorUserBuildSettings.SwitchActiveBuildTarget(group, target);
            }

            string[] scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (scenes.Length == 0)
            {
                scenes = new[] { "Assets/Scenes/main.unity" };
            }

            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = outputLocationPath,
                targetGroup = group,
                target = target,
                options = BuildOptions.None
            };

            UnityEditor.Build.Reporting.BuildReport report = UnityEditor.BuildPipeline.BuildPlayer(options);
            if (report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded)
            {
                double mb = report.summary.totalSize / (1024.0 * 1024.0);
                Debug.Log($"<b><color=#2ECC71>[AssetBundleBuildTool] Player 构建成功 ({mb:F2} MB): {report.summary.outputPath}</color></b>");
                return true;
            }

            Debug.LogError($"[AssetBundleBuildTool] Player 构建失败: {report.summary.result}");
            return false;
        }

        #endregion

        #region 命令行静默构建入口 (CI / Jenkins / 批处理调用)

        /// <summary>
        /// CLI 调用示例：
        /// Unity.exe -batchmode -nographics -projectPath ... -executeMethod SimpleFramework.Editor.AssetBundleBuildTool.BuildFromCLI -platform WebGL -packageVersion v1_2 -copyOption None -quit
        /// </summary>
        public static void BuildFromCLI()
        {
            var cfg = LoadSavedConfig();

            string platformArg = GetCmdArg("-platform");
            if (!string.IsNullOrEmpty(platformArg) && Enum.TryParse(platformArg, true, out BuildTarget parsedTarget))
            {
                cfg.BuildTarget = parsedTarget;
            }

            string verArg = GetCmdArg("-packageVersion");
            if (!string.IsNullOrEmpty(verArg)) cfg.PackageVersion = verArg;

            string outArg = GetCmdArg("-outputRoot");
            if (!string.IsNullOrEmpty(outArg)) cfg.OutputRoot = outArg;

            bool hasCustomCopyArg = false;
            string copyArg = GetCmdArg("-copyOption");
            if (!string.IsNullOrEmpty(copyArg) && Enum.TryParse(copyArg, true, out EBuildinFileCopyOption parsedCopy))
            {
                cfg.BuildinFileCopyOption = parsedCopy;
                hasCustomCopyArg = true;
            }

            var summary = BuildAssetBundles(cfg, syncCopyWithLoadSource: !hasCustomCopyArg);
            if (!summary.Success)
            {
                EditorApplication.Exit(1);
            }
        }

        #endregion

        #region 内部辅助方法

        public static string ResolveOutputRoot(string rawRoot)
        {
            if (string.IsNullOrWhiteSpace(rawRoot)) rawRoot = "Bundles";
            if (Path.IsPathRooted(rawRoot)) return rawRoot.Replace('\\', '/');
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            return Path.GetFullPath(Path.Combine(projectRoot, rawRoot)).Replace('\\', '/');
        }

        private static void SyncWeChatDeleteStreamingAssetsOption(bool deleteStreamingAssets)
        {
            string[] wxGuids = AssetDatabase.FindAssets("MiniGameConfig t:ScriptableObject");
            if (wxGuids.Length == 0) return;
            var wxObj = AssetDatabase.LoadAssetAtPath<ScriptableObject>(AssetDatabase.GUIDToAssetPath(wxGuids[0]));
            if (wxObj == null) return;

            using var so = new SerializedObject(wxObj);
            var prop = so.FindProperty("CompileOptions.DeleteStreamingAssets");
            if (prop != null && prop.boolValue != deleteStreamingAssets)
            {
                prop.boolValue = deleteStreamingAssets;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(wxObj);
                AssetDatabase.SaveAssets();
            }
        }

        private static void CleanStreamingAssetsYooFolder(string streamingRoot, string packageName)
        {
            string pkgStreamingDir = Path.Combine(streamingRoot, packageName);
            if (Directory.Exists(pkgStreamingDir))
            {
                Directory.Delete(pkgStreamingDir, true);
                string meta = pkgStreamingDir + ".meta";
                if (File.Exists(meta)) File.Delete(meta);
                Debug.Log($"[AssetBundleBuildTool] 已清空内置缓存目录以确保最小首包: {pkgStreamingDir}");
            }
        }

        private static string GetBuiltinShaderBundleName(string packageName)
        {
            bool uniqueBundleName = AssetBundleCollectorSettingData.Setting.UniqueBundleName;
            var packRuleResult = DefaultPackRule.CreateShadersPackRuleResult();
            return packRuleResult.GetBundleName(packageName, uniqueBundleName);
        }

        private static void SetStringProperty(SerializedObject so, string path, string value)
        {
            var prop = so.FindProperty(path);
            if (prop != null && prop.propertyType == SerializedPropertyType.String)
            {
                prop.stringValue = value;
            }
        }

        private static Type FindEditorType(string fullTypeName)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = asm.GetType(fullTypeName);
                if (t != null) return t;
            }
            return null;
        }

        private static string GetCmdArg(string key)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], key, StringComparison.OrdinalIgnoreCase))
                {
                    return args[i + 1];
                }
            }
            return null;
        }

        #endregion
    }
}
