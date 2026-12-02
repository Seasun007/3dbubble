using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace SimpleFramework.Editor
{
    /// <summary>
    /// 本地静态文件服务器可视化控制与实时请求监控面板（快捷键 F9 一键启停）。
    /// </summary>
    public sealed class LocalCdnServerWindow : EditorWindow
    {
        private int _portInput = 8080;
        private string _rootDirInput = string.Empty;
        private string _wxWebglDirInput = string.Empty;
        private bool _useLanIp;
        private Vector2 _logScrollPos;
        private double _nextRepaintTime;

        [MenuItem("SimpleFramework/本地 CDN 服务/打开本地静态文件服务面板", priority = 25)]
        public static void ShowWindow()
        {
            var win = GetWindow<LocalCdnServerWindow>("本地静态 CDN");
            win.minSize = new Vector2(520f, 520f);
            win.Show();
        }

        [MenuItem("SimpleFramework/本地 CDN 服务/一键启动或停止本地 CDN _F9", priority = 26)]
        public static void ToggleServerShortcut()
        {
            if (LocalCdnServer.IsRunning)
            {
                LocalCdnServer.Stop(clearPersistFlag: true);
                Debug.Log("<color=#F39C12>[LocalCdnServer] 本地静态 CDN 服务已停止。</color>");
            }
            else
            {
                LocalCdnServer.Start();
            }
        }

        [MenuItem("SimpleFramework/本地 CDN 服务/在浏览器中浏览本地 CDN 目录", priority = 27)]
        public static void OpenInBrowser()
        {
            if (!LocalCdnServer.IsRunning)
            {
                if (!LocalCdnServer.Start()) return;
            }
            Application.OpenURL(LocalCdnServer.GetBaseUrl() + "/");
        }

        [MenuItem("SimpleFramework/本地 CDN 服务/生成脱离 Unity 独立启动脚本 (.bat)", priority = 28)]
        public static void ExportStandaloneBatMenu()
        {
            string batPath = LocalCdnServer.ExportStandaloneLauncher();
            EditorUtility.RevealInFinder(batPath);
        }

        private void OnEnable()
        {
            _portInput = LocalCdnServer.SavedPort;
            _rootDirInput = LocalCdnServer.SavedRootDir;
            _wxWebglDirInput = LocalCdnServer.SavedWxWebglDir;
            _useLanIp = LocalCdnServer.UseLanIp;
        }

        private void Update()
        {
            if (LocalCdnServer.IsRunning && EditorApplication.timeSinceStartup >= _nextRepaintTime)
            {
                _nextRepaintTime = EditorApplication.timeSinceStartup + 0.5;
                Repaint();
            }
        }

        private void OnGUI()
        {
            EditorGUILayout.Space(6);
            DrawStatusBanner();
            EditorGUILayout.Space(6);
            DrawConfigSection();
            EditorGUILayout.Space(6);
            DrawOneClickSyncSection();
            EditorGUILayout.Space(6);
            DrawAccessLogSection();
        }

        private void DrawStatusBanner()
        {
            EditorGUILayout.BeginVertical("HelpBox");
            EditorGUILayout.BeginHorizontal();

            bool running = LocalCdnServer.IsRunning;
            var statusStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                fontSize = 14,
                richText = true
            };

            string statusText = running
                ? $"<color=#2ECC71>● 运行中</color>  {LocalCdnServer.GetBaseUrl()}/"
                : "<color=#95A5A6>○ 未启动</color>  (支持快捷键 F9 启停)";
            EditorGUILayout.LabelField(statusText, statusStyle, GUILayout.Height(30));

            GUI.backgroundColor = running ? new Color(0.90f, 0.35f, 0.35f) : new Color(0.22f, 0.78f, 0.45f);
            if (GUILayout.Button(running ? "停止服务 (F9)" : "立即启动服务 (F9)", GUILayout.Width(135), GUILayout.Height(30)))
            {
                if (running)
                {
                    LocalCdnServer.Stop(clearPersistFlag: true);
                }
                else
                {
                    LocalCdnServer.Start(_portInput, _rootDirInput, _wxWebglDirInput);
                }
            }
            GUI.backgroundColor = Color.white;

            if (GUILayout.Button("浏览器打开", GUILayout.Width(86), GUILayout.Height(30)))
            {
                OpenInBrowser();
            }

            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();
        }

        private void DrawConfigSection()
        {
            EditorGUILayout.BeginVertical("HelpBox");
            EditorGUILayout.LabelField("监听端口与静态目录映射（修改后点重启生效）", EditorStyles.boldLabel);

            EditorGUILayout.BeginHorizontal();
            _portInput = EditorGUILayout.IntField("监听端口 (Port)", _portInput);
            if (LocalCdnServer.IsRunning && _portInput != LocalCdnServer.ActivePort)
            {
                if (GUILayout.Button("应用并重启", GUILayout.Width(86)))
                {
                    LocalCdnServer.Start(_portInput, _rootDirInput, _wxWebglDirInput);
                }
            }
            EditorGUILayout.EndHorizontal();

            // IP 模式选择：本机回环 vs 局域网真机 Wi-Fi
            string lanIp = LocalCdnServer.GetLocalLanIPv4();
            int hostMode = _useLanIp ? 1 : 0;
            int nextHostMode = EditorGUILayout.Popup("生成 URL 主机地址", hostMode, new[]
            {
                "127.0.0.1 (本机模拟器 / 微信·抖音开发者工具)",
                $"{lanIp} (同 Wi-Fi 手机真机扫码预览)"
            });
            if (nextHostMode != hostMode)
            {
                _useLanIp = nextHostMode == 1;
                LocalCdnServer.UseLanIp = _useLanIp;
            }

            // YooAsset Bundles 主目录
            EditorGUILayout.BeginHorizontal();
            _rootDirInput = EditorGUILayout.TextField("YooAsset 根目录 (/)", _rootDirInput);
            if (GUILayout.Button("浏览", GUILayout.Width(48)))
            {
                string picked = EditorUtility.OpenFolderPanel("选择 YooAsset Bundles 输出根目录", _rootDirInput, "");
                if (!string.IsNullOrEmpty(picked))
                {
                    _rootDirInput = picked;
                    LocalCdnServer.SavedRootDir = picked;
                    if (LocalCdnServer.IsRunning) LocalCdnServer.Start(_portInput, _rootDirInput, _wxWebglDirInput);
                }
            }
            EditorGUILayout.EndHorizontal();

            // 微信 webgl 首包虚拟挂载目录
            EditorGUILayout.BeginHorizontal();
            _wxWebglDirInput = EditorGUILayout.TextField("微信挂载 (/wxwebgl)", _wxWebglDirInput);
            if (GUILayout.Button("浏览", GUILayout.Width(48)))
            {
                string picked = EditorUtility.OpenFolderPanel("选择微信导出目录下的 webgl 文件夹", _wxWebglDirInput, "");
                if (!string.IsNullOrEmpty(picked))
                {
                    _wxWebglDirInput = picked;
                    LocalCdnServer.SavedWxWebglDir = picked;
                    if (LocalCdnServer.IsRunning) LocalCdnServer.Start(_portInput, _rootDirInput, _wxWebglDirInput);
                }
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.EndVertical();
        }

        private void DrawOneClickSyncSection()
        {
            EditorGUILayout.BeginVertical("HelpBox");
            EditorGUILayout.LabelField("一键写入工程配置（免去手动拼接复制 URL）", EditorStyles.boldLabel);

            var abCfg = AssetBundleBuildTool.LoadSavedConfig();
            string baseUrl = $"http://{(_useLanIp ? LocalCdnServer.GetLocalLanIPv4() : "127.0.0.1")}:{_portInput}";
            string yooUrl = $"{baseUrl}/{abCfg.BuildTarget}/{abCfg.PackageName}/{abCfg.PackageVersion}";
            string wxUrl = $"{baseUrl}/wxwebgl";

            EditorGUILayout.LabelField($"YooAsset 远端地址: {yooUrl}", EditorStyles.miniLabel);
            EditorGUILayout.LabelField($"微信首包 CDN 地址: {wxUrl}", EditorStyles.miniLabel);

            EditorGUILayout.Space(4);
            EditorGUILayout.BeginHorizontal();

            GUI.backgroundColor = new Color(0.24f, 0.68f, 0.96f);
            if (GUILayout.Button("一键启动服务 + 同步本地 CDN 到 FrameworkSettings 与微信配置", GUILayout.Height(32)))
            {
                SyncAndStartWithBuildConfig(abCfg);
                ShowNotification(new GUIContent("本地 CDN 已启动并同步至工程配置！"));
            }
            GUI.backgroundColor = Color.white;

            if (GUILayout.Button("导出独立 .bat", GUILayout.Width(96), GUILayout.Height(32)))
            {
                ExportStandaloneBatMenu();
            }

            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();
        }

        public static void SyncAndStartWithBuildConfig(AssetBundleBuildConfig abCfg)
        {
            if (abCfg == null) abCfg = AssetBundleBuildTool.LoadSavedConfig();

            string rootDir = AssetBundleBuildTool.ResolveOutputRoot(abCfg.OutputRoot);
            string wxWebglDir = !string.IsNullOrEmpty(abCfg.WeChatExportPath)
                ? Path.Combine(Path.GetFullPath(abCfg.WeChatExportPath), "webgl").Replace('\\', '/')
                : LocalCdnServer.SavedWxWebglDir;

            LocalCdnServer.Start(LocalCdnServer.SavedPort, rootDir, wxWebglDir);

            abCfg.CdnBaseUrl = LocalCdnServer.GetBaseUrl();
            AssetBundleBuildTool.SaveConfig(abCfg);
            AssetBundleBuildTool.SyncCdnAndExportConfigs(abCfg, wxDataCdnOverride: LocalCdnServer.GetWxWebglUrl());
        }

        private void DrawAccessLogSection()
        {
            List<LocalCdnServer.AccessLogEntry> logs = LocalCdnServer.GetLogsSnapshot();

            EditorGUILayout.BeginVertical("HelpBox", GUILayout.ExpandHeight(true));
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField($"实时下载请求监控 ({logs.Count})", EditorStyles.boldLabel);
            if (GUILayout.Button("清空日志", GUILayout.Width(72)))
            {
                LocalCdnServer.ClearLogs();
            }
            EditorGUILayout.EndHorizontal();

            var logStyle = new GUIStyle(EditorStyles.label) { richText = true, fontSize = 11 };
            _logScrollPos = EditorGUILayout.BeginScrollView(_logScrollPos, GUILayout.ExpandHeight(true));

            if (logs.Count == 0)
            {
                EditorGUILayout.LabelField("等待客户端（Editor WebPlayMode / 微信开发者工具 / 手机真机）发起请求...", EditorStyles.centeredGreyMiniLabel);
            }
            else
            {
                for (int i = logs.Count - 1; i >= 0; i--)
                {
                    var item = logs[i];
                    string color = item.StatusCode is >= 200 and < 300 ? "#2ECC71" : "#E67E22";
                    string kb = item.Bytes > 0 ? $"{item.Bytes / 1024.0:F1} KB" : "-";
                    EditorGUILayout.LabelField(
                        $"[{item.Time}] <color={color}><b>{item.StatusCode}</b></color> {item.Method} {item.Path}  ({kb}, {item.ElapsedMs:F1}ms)",
                        logStyle);
                }
            }

            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndVertical();
        }
    }
}
