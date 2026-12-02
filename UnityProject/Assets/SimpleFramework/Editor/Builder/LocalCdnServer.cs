using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace SimpleFramework.Editor
{
    /// <summary>
    /// 零外部依赖（无需安装 Python/Node、无需管理员权限）的本地静态 CDN 文件服务器：
    /// 1. 基于 TcpListener 支持本机 (127.0.0.1) 与同局域网手机真机 (192.168.x.x) 访问；
    /// 2. 内置完整 CORS 跨域头、HEAD 时间戳响应（联动 HttpModule 服务器时间校准）与无缓存头；
    /// 3. 主目录映射 YooAsset 的 Bundles/ 目录，同时自动虚拟挂载 /wxwebgl/ 到微信导出 webgl/ 目录；
    /// 4. 支持 Unity 编译重加载 (Domain Reload) 后自动无缝恢复监听，也可一键导出独立 .bat/.ps1 脚本脱离 Unity 运行。
    /// </summary>
    [InitializeOnLoad]
    public static class LocalCdnServer
    {
        private const string PrefRunning = "SimpleFramework.LocalCdn.IsRunning";
        private const string PrefPort = "SimpleFramework.LocalCdn.Port";
        private const string PrefRootDir = "SimpleFramework.LocalCdn.RootDir";
        private const string PrefWxWebglDir = "SimpleFramework.LocalCdn.WxWebglDir";
        private const string PrefUseLanIp = "SimpleFramework.LocalCdn.UseLanIp";

        public struct AccessLogEntry
        {
            public string Time;
            public int StatusCode;
            public string Method;
            public string Path;
            public long Bytes;
            public double ElapsedMs;
        }

        private static TcpListener _listener;
        private static volatile bool _isRunning;
        private static int _activePort = 8080;
        private static string _activeRootDir = string.Empty;
        private static string _activeWxWebglDir = string.Empty;

        private static readonly object _logLock = new object();
        private static readonly List<AccessLogEntry> _accessLogs = new List<AccessLogEntry>(64);
        private const int MaxLogCount = 60;

        public static bool IsRunning => _isRunning;
        public static int ActivePort => _activePort;

        public static int SavedPort
        {
            get => EditorPrefs.GetInt(PrefPort, 8080);
            set => EditorPrefs.SetInt(PrefPort, Mathf.Clamp(value, 1024, 65535));
        }

        public static string SavedRootDir
        {
            get
            {
                string saved = EditorPrefs.GetString(PrefRootDir, string.Empty);
                if (!string.IsNullOrEmpty(saved)) return saved;
                var abCfg = AssetBundleBuildTool.LoadSavedConfig();
                return AssetBundleBuildTool.ResolveOutputRoot(abCfg.OutputRoot);
            }
            set => EditorPrefs.SetString(PrefRootDir, value ?? string.Empty);
        }

        public static string SavedWxWebglDir
        {
            get
            {
                string saved = EditorPrefs.GetString(PrefWxWebglDir, string.Empty);
                if (!string.IsNullOrEmpty(saved)) return saved;
                return DetectDefaultWxWebglDir();
            }
            set => EditorPrefs.SetString(PrefWxWebglDir, value ?? string.Empty);
        }

        public static bool UseLanIp
        {
            get => EditorPrefs.GetBool(PrefUseLanIp, false);
            set => EditorPrefs.SetBool(PrefUseLanIp, value);
        }

        static LocalCdnServer()
        {
            AssemblyReloadEvents.beforeAssemblyReload += OnBeforeAssemblyReload;
            EditorApplication.quitting += OnEditorQuitting;

            // 脚本重新编译后若之前处于开启状态，自动恢复端口监听
            EditorApplication.delayCall += () =>
            {
                if (Application.isBatchMode) return;
                if (EditorPrefs.GetBool(PrefRunning, false) && !_isRunning)
                {
                    Start(SavedPort, SavedRootDir, SavedWxWebglDir, silentResume: true);
                }
            };
        }

        public static string GetSelectedHost()
        {
            return UseLanIp ? GetLocalLanIPv4() : "127.0.0.1";
        }

        public static string GetBaseUrl()
        {
            int p = _isRunning ? _activePort : SavedPort;
            return $"http://{GetSelectedHost()}:{p}";
        }

        public static string GetWxWebglUrl()
        {
            return $"{GetBaseUrl()}/wxwebgl";
        }

        public static bool Start(int port = 0, string rootDir = null, string wxWebglDir = null, bool silentResume = false)
        {
            Stop(clearPersistFlag: false);

            int targetPort = port > 0 ? port : SavedPort;
            string targetRoot = string.IsNullOrWhiteSpace(rootDir) ? SavedRootDir : Path.GetFullPath(rootDir);
            string targetWxDir = string.IsNullOrWhiteSpace(wxWebglDir) ? SavedWxWebglDir : Path.GetFullPath(wxWebglDir);

            if (!Directory.Exists(targetRoot))
            {
                Directory.CreateDirectory(targetRoot);
            }

            try
            {
                var listener = new TcpListener(IPAddress.Any, targetPort);
                listener.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                listener.Start(64);

                _listener = listener;
                _activePort = targetPort;
                _activeRootDir = targetRoot;
                _activeWxWebglDir = targetWxDir;
                _isRunning = true;

                SavedPort = targetPort;
                SavedRootDir = targetRoot;
                if (!string.IsNullOrEmpty(targetWxDir)) SavedWxWebglDir = targetWxDir;
                EditorPrefs.SetBool(PrefRunning, true);

                Thread acceptThread = new Thread(AcceptLoop)
                {
                    Name = "SF_LocalCdnAccept",
                    IsBackground = true
                };
                acceptThread.Start(listener);

                AutoSyncIfUsingPlaceholderOrLocalUrl();

                if (!silentResume)
                {
                    Debug.Log($"<b><color=#2ECC71>[LocalCdnServer] 本地静态 CDN 已启动！</color></b>\n" +
                              $"本机访问: http://127.0.0.1:{targetPort}/  |  局域网真机访问: http://{GetLocalLanIPv4()}:{targetPort}/\n" +
                              $"YooAsset 根目录: {targetRoot}\n" +
                              $"微信 /wxwebgl 挂载目录: {(string.IsNullOrEmpty(targetWxDir) ? "(未配置)" : targetWxDir)}");
                }
                return true;
            }
            catch (Exception e)
            {
                _isRunning = false;
                EditorPrefs.SetBool(PrefRunning, false);
                Debug.LogError($"[LocalCdnServer] 启动端口 {targetPort} 失败（可能端口已被占用，请更换端口号）: {e.Message}");
                return false;
            }
        }

        public static void Stop(bool clearPersistFlag = true)
        {
            if (clearPersistFlag)
            {
                EditorPrefs.SetBool(PrefRunning, false);
            }

            _isRunning = false;
            var listener = _listener;
            _listener = null;

            if (listener != null)
            {
                try
                {
                    listener.Stop();
                }
                catch
                {
                    // ignore socket shutdown race
                }
            }
        }

        private static void OnBeforeAssemblyReload()
        {
            // 仅释放底层 Socket 避免重编译后端口残留，保留 PrefRunning 供重载后自动恢复
            Stop(clearPersistFlag: false);
        }

        private static void OnEditorQuitting()
        {
            Stop(clearPersistFlag: false);
        }

        /// <summary>
        /// 当检测到工程配置仍为默认占位域名 (your-cdn-domain.com) 或旧本地 IP 地址时，启动服务顺带自动写入当前本地 CDN URL。
        /// </summary>
        internal static void AutoSyncIfUsingPlaceholderOrLocalUrl()
        {
            var fw = AssetDatabase.LoadAssetAtPath<FrameworkSettings>("Assets/Resources/FrameworkSettings.asset");
            if (fw == null) return;

            string cur = fw.HostServerURL ?? string.Empty;
            bool isPlaceholderOrLocal = string.IsNullOrWhiteSpace(cur) ||
                                        cur.Contains("your-cdn-domain.com", StringComparison.OrdinalIgnoreCase) ||
                                        cur.StartsWith("http://127.0.0.1", StringComparison.OrdinalIgnoreCase) ||
                                        cur.StartsWith("http://localhost", StringComparison.OrdinalIgnoreCase) ||
                                        cur.StartsWith("http://192.168.", StringComparison.OrdinalIgnoreCase) ||
                                        cur.StartsWith("http://10.", StringComparison.OrdinalIgnoreCase);

            if (isPlaceholderOrLocal)
            {
                var abCfg = AssetBundleBuildTool.LoadSavedConfig();
                abCfg.CdnBaseUrl = GetBaseUrl();
                AssetBundleBuildTool.SaveConfig(abCfg);
                AssetBundleBuildTool.SyncCdnAndExportConfigs(abCfg, wxDataCdnOverride: GetWxWebglUrl());
            }
        }

        public static List<AccessLogEntry> GetLogsSnapshot()
        {
            lock (_logLock)
            {
                return new List<AccessLogEntry>(_accessLogs);
            }
        }

        public static void ClearLogs()
        {
            lock (_logLock)
            {
                _accessLogs.Clear();
            }
        }

        #region HTTP 协议解析与静态文件传输

        private static void AcceptLoop(object state)
        {
            var listener = (TcpListener)state;
            while (_isRunning && listener == _listener)
            {
                try
                {
                    TcpClient client = listener.AcceptTcpClient();
                    ThreadPool.QueueUserWorkItem(HandleClient, client);
                }
                catch (SocketException)
                {
                    break;
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch
                {
                    if (!_isRunning) break;
                }
            }
        }

        private static void HandleClient(object state)
        {
            var sw = Stopwatch.StartNew();
            using var client = (TcpClient)state;
            client.ReceiveTimeout = 5000;
            client.SendTimeout = 30000;
            client.NoDelay = true;

            string method = "GET";
            string rawPath = "/";
            int statusCode = 500;
            long sentBytes = 0;

            try
            {
                using NetworkStream stream = client.GetStream();
                string requestLine = ReadRequestFirstLine(stream);
                if (string.IsNullOrEmpty(requestLine)) return;

                // 消费剩余请求头直到空行
                DrainHeaders(stream);

                string[] parts = requestLine.Split(' ');
                if (parts.Length < 2)
                {
                    statusCode = 400;
                    WriteSimpleResponse(stream, 400, "Bad Request", "text/plain; charset=utf-8", "Bad Request", sendBody: true);
                    return;
                }

                method = parts[0].ToUpperInvariant();
                rawPath = parts[1];
                int queryIdx = rawPath.IndexOf('?');
                string cleanUrlPath = queryIdx >= 0 ? rawPath.Substring(0, queryIdx) : rawPath;
                cleanUrlPath = Uri.UnescapeDataString(cleanUrlPath);

                // CORS 预检请求直接放行
                if (method == "OPTIONS")
                {
                    statusCode = 204;
                    WriteHeaders(stream, 204, "No Content", "text/plain", 0);
                    return;
                }

                if (method != "GET" && method != "HEAD")
                {
                    statusCode = 405;
                    WriteSimpleResponse(stream, 405, "Method Not Allowed", "text/plain; charset=utf-8", "Method Not Allowed", sendBody: method != "HEAD");
                    return;
                }

                bool sendBody = method == "GET";
                string mappedPath = MapUrlToFileSystem(cleanUrlPath, out bool isForbidden);
                if (isForbidden || string.IsNullOrEmpty(mappedPath))
                {
                    statusCode = 403;
                    WriteSimpleResponse(stream, 403, "Forbidden", "text/plain; charset=utf-8", "403 Forbidden", sendBody);
                    return;
                }

                // 目录索引页浏览
                if (Directory.Exists(mappedPath))
                {
                    string html = BuildDirectoryListingHtml(cleanUrlPath, mappedPath);
                    byte[] htmlBytes = Encoding.UTF8.GetBytes(html);
                    statusCode = 200;
                    sentBytes = htmlBytes.Length;
                    WriteHeaders(stream, 200, "OK", "text/html; charset=utf-8", htmlBytes.Length);
                    if (sendBody) stream.Write(htmlBytes, 0, htmlBytes.Length);
                    return;
                }

                if (!File.Exists(mappedPath))
                {
                    statusCode = 404;
                    WriteSimpleResponse(stream, 404, "Not Found", "text/plain; charset=utf-8", $"404 Not Found: {cleanUrlPath}", sendBody);
                    return;
                }

                var fi = new FileInfo(mappedPath);
                long length = fi.Length;
                string mime = GetMimeType(fi.Extension);

                statusCode = 200;
                sentBytes = sendBody ? length : 0;
                WriteHeaders(stream, 200, "OK", mime, length);

                if (sendBody && length > 0)
                {
                    using var fs = new FileStream(mappedPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 65536);
                    byte[] buffer = new byte[65536];
                    int read;
                    while ((read = fs.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        stream.Write(buffer, 0, read);
                    }
                }
            }
            catch
            {
                // 客户端主动断开连接等忽略
            }
            finally
            {
                sw.Stop();
                RecordLog(statusCode, method, rawPath, sentBytes, sw.Elapsed.TotalMilliseconds);
            }
        }

        private static string MapUrlToFileSystem(string urlPath, out bool isForbidden)
        {
            isForbidden = false;
            string normalized = (urlPath ?? "/").Replace('\\', '/');
            if (!normalized.StartsWith("/")) normalized = "/" + normalized;

            string baseRoot = _activeRootDir;
            string relativePart = normalized.TrimStart('/');

            // 虚拟路由：/wxwebgl/... 映射到微信小游戏导出的 webgl 目录
            if (normalized.Equals("/wxwebgl", StringComparison.OrdinalIgnoreCase) ||
                normalized.StartsWith("/wxwebgl/", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrEmpty(_activeWxWebglDir))
                {
                    return null;
                }
                baseRoot = _activeWxWebglDir;
                relativePart = normalized.Length > 8 ? normalized.Substring(8).TrimStart('/') : string.Empty;
            }

            if (string.IsNullOrEmpty(baseRoot)) return null;

            string fullBase = Path.GetFullPath(baseRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string combined = string.IsNullOrEmpty(relativePart)
                ? fullBase
                : Path.GetFullPath(Path.Combine(fullBase, relativePart.Replace('/', Path.DirectorySeparatorChar)));

            // 防止 ../ 目录穿越越权
            if (!combined.StartsWith(fullBase, StringComparison.OrdinalIgnoreCase))
            {
                isForbidden = true;
                return null;
            }

            return combined;
        }

        private static string ReadRequestFirstLine(Stream stream)
        {
            var sb = new StringBuilder(128);
            int prev = -1;
            while (sb.Length < 4096)
            {
                int b = stream.ReadByte();
                if (b < 0) break;
                if (prev == '\r' && b == '\n')
                {
                    sb.Length -= 1;
                    break;
                }
                if (b == '\n') break;
                sb.Append((char)b);
                prev = b;
            }
            return sb.ToString();
        }

        private static void DrainHeaders(Stream stream)
        {
            int state = 0;
            int safety = 0;
            while (safety++ < 16384)
            {
                int b = stream.ReadByte();
                if (b < 0) break;
                if (state == 0 && b == '\r') state = 1;
                else if (state == 1 && b == '\n') state = 2;
                else if (state == 2 && b == '\r') state = 3;
                else if (state == 3 && b == '\n') break;
                else if (b == '\n' && state == 2) break;
                else state = (b == '\r') ? 1 : 0;
            }
        }

        private static void WriteSimpleResponse(Stream stream, int code, string statusText, string contentType, string body, bool sendBody)
        {
            byte[] payload = Encoding.UTF8.GetBytes(body ?? string.Empty);
            WriteHeaders(stream, code, statusText, contentType, payload.Length);
            if (sendBody && payload.Length > 0)
            {
                stream.Write(payload, 0, payload.Length);
            }
        }

        private static void WriteHeaders(Stream stream, int code, string statusText, string contentType, long contentLength)
        {
            string dateRfc1123 = DateTimeOffset.UtcNow.ToString("R", CultureInfo.InvariantCulture);
            string header =
                $"HTTP/1.1 {code} {statusText}\r\n" +
                $"Date: {dateRfc1123}\r\n" +
                $"Server: SimpleFramework-LocalCDN/1.0\r\n" +
                $"Content-Type: {contentType}\r\n" +
                $"Content-Length: {contentLength}\r\n" +
                "Access-Control-Allow-Origin: *\r\n" +
                "Access-Control-Allow-Methods: GET, HEAD, OPTIONS\r\n" +
                "Access-Control-Allow-Headers: *\r\n" +
                "Access-Control-Expose-Headers: Content-Length, Date\r\n" +
                "Cache-Control: no-cache, no-store, must-revalidate\r\n" +
                "Connection: close\r\n\r\n";

            byte[] bytes = Encoding.ASCII.GetBytes(header);
            stream.Write(bytes, 0, bytes.Length);
        }

        private static string GetMimeType(string ext)
        {
            return (ext ?? string.Empty).ToLowerInvariant() switch
            {
                ".json" => "application/json; charset=utf-8",
                ".version" => "text/plain; charset=utf-8",
                ".hash" => "text/plain; charset=utf-8",
                ".txt" => "application/octet-stream",
                ".html" or ".htm" => "text/html; charset=utf-8",
                ".js" => "application/javascript; charset=utf-8",
                ".css" => "text/css; charset=utf-8",
                ".wasm" => "application/wasm",
                ".png" => "image/png",
                ".jpg" or ".jpeg" => "image/jpeg",
                ".wav" => "audio/wav",
                ".mp3" => "audio/mpeg",
                _ => "application/octet-stream" // .bundle / .bytes / .br / .unityweb 均以原始二进制流下发
            };
        }

        private static string BuildDirectoryListingHtml(string urlPath, string dirPath)
        {
            var sb = new StringBuilder(2048);
            sb.Append("<!DOCTYPE html><html><head><meta charset='utf-8'><title>SimpleFramework Local CDN</title>");
            sb.Append("<style>body{font-family:Consolas,system-ui,sans-serif;background:#0f172a;color:#e2e8f0;padding:24px;max-width:960px;margin:auto}");
            sb.Append("h2{color:#38bdf8;margin-bottom:6px}a{color:#60a5fa;text-decoration:none}a:hover{text-decoration:underline}");
            sb.Append("table{width:100%;border-collapse:collapse;margin-top:16px;background:#1e293b;border-radius:8px;overflow:hidden}");
            sb.Append("th,td{padding:10px 14px;text-align:left;border-bottom:1px solid #334155}th{color:#94a3b8;font-size:13px}");
            sb.Append(".tag{display:inline-block;padding:2px 8px;border-radius:4px;background:#0369a1;color:#fff;font-size:12px}</style></head><body>");
            sb.Append($"<h2>SimpleFramework Local Static CDN</h2><div>当前路径: <code>{WebUtility.HtmlEncode(urlPath)}</code></div>");
            sb.Append("<table><tr><th>名称</th><th>大小</th><th>修改时间</th></tr>");

            string cleanUrl = urlPath.EndsWith("/") ? urlPath : urlPath + "/";
            if (urlPath != "/")
            {
                sb.Append("<tr><td><a href='../'>.. (返回上级)</a></td><td>-</td><td>-</td></tr>");
            }
            else if (!string.IsNullOrEmpty(_activeWxWebglDir) && Directory.Exists(_activeWxWebglDir))
            {
                sb.Append("<tr><td><a href='/wxwebgl/'>/wxwebgl/</a> <span class='tag'>虚拟挂载: 微信 webgl 首包目录</span></td><td>DIR</td><td>-</td></tr>");
            }

            foreach (string subDir in Directory.GetDirectories(dirPath))
            {
                var di = new DirectoryInfo(subDir);
                sb.Append($"<tr><td><a href='{cleanUrl}{Uri.EscapeDataString(di.Name)}/'>{WebUtility.HtmlEncode(di.Name)}/</a></td><td>DIR</td><td>{di.LastWriteTime:yyyy-MM-dd HH:mm:ss}</td></tr>");
            }

            foreach (string file in Directory.GetFiles(dirPath))
            {
                var fi = new FileInfo(file);
                sb.Append($"<tr><td><a href='{cleanUrl}{Uri.EscapeDataString(fi.Name)}'>{WebUtility.HtmlEncode(fi.Name)}</a></td><td>{FormatSize(fi.Length)}</td><td>{fi.LastWriteTime:yyyy-MM-dd HH:mm:ss}</td></tr>");
            }

            sb.Append("</table></body></html>");
            return sb.ToString();
        }

        private static string FormatSize(long bytes)
        {
            if (bytes < 1024) return $"{bytes} B";
            if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
            return $"{bytes / (1024.0 * 1024.0):F2} MB";
        }

        private static void RecordLog(int status, string method, string path, long bytes, double ms)
        {
            if (path == "/favicon.ico") return;
            lock (_logLock)
            {
                if (_accessLogs.Count >= MaxLogCount)
                {
                    _accessLogs.RemoveAt(0);
                }
                _accessLogs.Add(new AccessLogEntry
                {
                    Time = DateTime.Now.ToString("HH:mm:ss"),
                    StatusCode = status,
                    Method = method,
                    Path = path,
                    Bytes = bytes,
                    ElapsedMs = ms
                });
            }
        }

        #endregion

        #region 辅助检测与导出独立运行脚本

        public static string GetLocalLanIPv4()
        {
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;

                    foreach (UnicastIPAddressInformation ip in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (ip.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ip.Address))
                        {
                            string s = ip.Address.ToString();
                            if (s.StartsWith("192.168.") || s.StartsWith("10.") || s.StartsWith("172."))
                            {
                                return s;
                            }
                        }
                    }
                }
            }
            catch
            {
                // fallback
            }
            return "127.0.0.1";
        }

        public static string DetectDefaultWxWebglDir()
        {
            var abCfg = AssetBundleBuildTool.LoadSavedConfig();
            if (!string.IsNullOrEmpty(abCfg.WeChatExportPath))
            {
                return Path.Combine(Path.GetFullPath(abCfg.WeChatExportPath), "webgl").Replace('\\', '/');
            }

            string[] wxGuids = AssetDatabase.FindAssets("MiniGameConfig t:ScriptableObject");
            if (wxGuids.Length > 0)
            {
                string path = AssetDatabase.GUIDToAssetPath(wxGuids[0]);
                var obj = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
                if (obj != null)
                {
                    using var so = new SerializedObject(obj);
                    var dstProp = so.FindProperty("ProjectConf.DST");
                    if (dstProp != null && !string.IsNullOrEmpty(dstProp.stringValue))
                    {
                        return Path.Combine(dstProp.stringValue, "webgl").Replace('\\', '/');
                    }
                }
            }

            string projectParent = Directory.GetParent(Path.GetFullPath(Path.Combine(Application.dataPath, "..")))?.FullName ?? "";
            return Path.Combine(projectParent, "Builds/WeChatMiniGame/webgl").Replace('\\', '/');
        }

        /// <summary>
        /// 在仓库根目录生成脱离 Unity 也可双击独立运行的 StartLocalCdnServer.bat / .ps1。
        /// </summary>
        public static string ExportStandaloneLauncher()
        {
            string unityRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string workspaceRoot = Directory.GetParent(unityRoot)?.FullName ?? unityRoot;

            string ps1Path = Path.Combine(workspaceRoot, "StartLocalCdnServer.ps1");
            string batPath = Path.Combine(workspaceRoot, "StartLocalCdnServer.bat");

            int port = SavedPort;
            string rootDir = SavedRootDir.Replace("\\", "/");
            string wxDir = SavedWxWebglDir.Replace("\\", "/");

            string ps1Content = $@"$ErrorActionPreference = 'Stop'
$Port = {port}
$RootDir = '{rootDir}'
$WxWebglDir = '{wxDir}'

if (!(Test-Path $RootDir)) {{ New-Item -ItemType Directory -Force -Path $RootDir | Out-Null }}

$listener = [System.Net.Sockets.TcpListener]::new([System.Net.IPAddress]::Any, $Port)
$listener.Server.SetSocketOption([System.Net.Sockets.SocketOptionLevel]::Socket, [System.Net.Sockets.SocketOptionName]::ReuseAddress, $true)
$listener.Start()

Write-Host '============================================================' -ForegroundColor Cyan
Write-Host "" SimpleFramework 独立本地静态 CDN 服务已启动 (Port: $Port)"" -ForegroundColor Green
Write-Host "" 本机访问地址 : http://127.0.0.1:$Port/""
Write-Host "" YooAsset 目录: $RootDir""
Write-Host "" 微信挂载目录 : /wxwebgl -> $WxWebglDir""
Write-Host ' 按 Ctrl+C 停止服务' -ForegroundColor Yellow
Write-Host '============================================================' -ForegroundColor Cyan

try {{
    while ($true) {{
        $client = $listener.AcceptTcpClient()
        try {{
            $stream = $client.GetStream()
            $reader = [System.IO.StreamReader]::new($stream, [System.Text.Encoding]::ASCII, $false, 1024, $true)
            $reqLine = $reader.ReadLine()
            while ($true) {{
                $h = $reader.ReadLine()
                if ([string]::IsNullOrEmpty($h)) {{ break }}
            }}
            if ([string]::IsNullOrEmpty($reqLine)) {{ $client.Close(); continue }}
            $parts = $reqLine.Split(' ')
            $method = $parts[0].ToUpper()
            $rawUrl = [System.Uri]::UnescapeDataString(($parts[1] -split '\?')[0])

            $base = $RootDir
            $rel = $rawUrl.TrimStart('/')
            if ($rawUrl -eq '/wxwebgl' -or $rawUrl.StartsWith('/wxwebgl/')) {{
                $base = $WxWebglDir
                $rel = if ($rawUrl.Length -gt 8) {{ $rawUrl.Substring(8).TrimStart('/') }} else {{ '' }}
            }}

            $fullPath = [System.IO.Path]::GetFullPath((Join-Path $base $rel))
            $dateStr = [DateTimeOffset]::UtcNow.ToString('R')

            if ($method -eq 'OPTIONS') {{
                $hdr = ""HTTP/1.1 204 No Content`r`nDate: $dateStr`r`nAccess-Control-Allow-Origin: *`r`nAccess-Control-Allow-Methods: GET, HEAD, OPTIONS`r`nAccess-Control-Allow-Headers: *`r`nContent-Length: 0`r`nConnection: close`r`n`r`n""
                $b = [System.Text.Encoding]::ASCII.GetBytes($hdr)
                $stream.Write($b, 0, $b.Length)
            }} elseif ([System.IO.File]::Exists($fullPath)) {{
                $fi = [System.IO.FileInfo]::new($fullPath)
                $hdr = ""HTTP/1.1 200 OK`r`nDate: $dateStr`r`nContent-Type: application/octet-stream`r`nContent-Length: $($fi.Length)`r`nAccess-Control-Allow-Origin: *`r`nCache-Control: no-cache`r`nConnection: close`r`n`r`n""
                $hb = [System.Text.Encoding]::ASCII.GetBytes($hdr)
                $stream.Write($hb, 0, $hb.Length)
                if ($method -eq 'GET') {{
                    $bytes = [System.IO.File]::ReadAllBytes($fullPath)
                    $stream.Write($bytes, 0, $bytes.Length)
                }}
                Write-Host ""[200] $method $rawUrl ($($fi.Length) B)"" -ForegroundColor Green
            }} else {{
                $msg = [System.Text.Encoding]::UTF8.GetBytes(""404 Not Found: $rawUrl"")
                $hdr = ""HTTP/1.1 404 Not Found`r`nDate: $dateStr`r`nContent-Type: text/plain; charset=utf-8`r`nContent-Length: $($msg.Length)`r`nAccess-Control-Allow-Origin: *`r`nConnection: close`r`n`r`n""
                $hb = [System.Text.Encoding]::ASCII.GetBytes($hdr)
                $stream.Write($hb, 0, $hb.Length)
                if ($method -eq 'GET') {{ $stream.Write($msg, 0, $msg.Length) }}
                Write-Host ""[404] $method $rawUrl"" -ForegroundColor DarkYellow
            }}
        }} finally {{
            $client.Close()
        }}
    }}
}} finally {{
    $listener.Stop()
}}
";

            string batContent = "@echo off\r\nchcp 65001 >nul\r\npowershell -NoProfile -ExecutionPolicy Bypass -File \"%~dp0StartLocalCdnServer.ps1\"\r\npause\r\n";

            File.WriteAllText(ps1Path, ps1Content, new UTF8Encoding(true));
            File.WriteAllText(batPath, batContent, Encoding.ASCII);
            Debug.Log($"<b><color=#2ECC71>[LocalCdnServer] 已生成独立启动脚本: {batPath}</color></b>（关闭 Unity 后也可双击直接启动本地 CDN）");
            return batPath;
        }

        #endregion
    }
}
