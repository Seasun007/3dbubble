using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace SimpleFramework
{
    /// <summary>
    /// 轻量 HTTP 响应结果。
    /// </summary>
    public struct HttpResult
    {
        public bool IsSuccess;
        public long StatusCode;
        public string Text;
        public string Error;
    }

    /// <summary>
    /// 极简 HTTP 请求与网络头像缓存模块：
    /// 1. 基于 UnityWebRequest + UniTask，支持超时、失败重试、全局请求头与服务器时间自动校准；
    /// 2. 内置网络头像/图片 LRU 缓存、并发同 URL 请求合并、微信 http 头像自动升 https、以及 ScrollRect 列表复用防串图绑定。
    /// </summary>
    public sealed class HttpModule : Singleton<HttpModule>
    {
        private sealed class AvatarCacheEntry
        {
            public string Url;
            public Texture2D Texture;
            public Sprite Sprite;
        }

        private readonly Dictionary<string, string> _defaultHeaders = new Dictionary<string, string>(4);
        private readonly Dictionary<string, LinkedListNode<AvatarCacheEntry>> _avatarMap = new Dictionary<string, LinkedListNode<AvatarCacheEntry>>(64);
        private readonly LinkedList<AvatarCacheEntry> _avatarLru = new LinkedList<AvatarCacheEntry>();
        private readonly Dictionary<string, UniTaskCompletionSource<Sprite>> _inflightAvatarTasks = new Dictionary<string, UniTaskCompletionSource<Sprite>>(16);
        private readonly Dictionary<int, string> _imageTargetUrlMap = new Dictionary<int, string>(32);

        private long _serverUnixAtSync;
        private double _realtimeAtSync;

        /// <summary>可选后端 API 根地址（例如 https://api.xxx.com），对以 / 开头的相对路径自动拼接。</summary>
        public string BaseUrl { get; set; } = string.Empty;

        /// <summary>默认请求超时时间（秒）。</summary>
        public int DefaultTimeoutSeconds { get; set; } = 10;

        /// <summary>网络头像最大内存缓存数量（超出自动按 LRU 销毁旧 Texture2D/Sprite，防止小游戏内存膨胀）。</summary>
        public int MaxAvatarCacheCount { get; set; } = 64;

        /// <summary>是否自动将 http:// 微信/第三方头像升级为 https://（规避微信小游戏与 iOS ATS 拦截）。</summary>
        public bool AutoUpgradeAvatarHttps { get; set; } = true;

        /// <summary>是否已通过 HTTP 响应头校准过服务器时间。</summary>
        public bool HasSyncedServerTime => _serverUnixAtSync > 0;

        /// <summary>
        /// 当前估算的服务器 Unix 秒级时间戳（若尚未校准过则回退本地 UTC 时间，防玩家简单改系统时间刷离线/签到）。
        /// </summary>
        public long ServerUnixTimeSeconds
        {
            get
            {
                if (_serverUnixAtSync > 0)
                {
                    double elapsed = Time.realtimeSinceStartupAsDouble - _realtimeAtSync;
                    return _serverUnixAtSync + (long)Math.Max(0, elapsed);
                }
                return DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            }
        }

        protected override void OnRelease()
        {
            ClearDefaultHeaders();
            ClearAvatarCache();
            _inflightAvatarTasks.Clear();
            _imageTargetUrlMap.Clear();
        }

        #region 全局 Header 与服务器时间校准

        public void SetDefaultHeader(string key, string value)
        {
            if (string.IsNullOrEmpty(key)) return;
            _defaultHeaders[key] = value ?? string.Empty;
        }

        public void RemoveDefaultHeader(string key)
        {
            if (!string.IsNullOrEmpty(key))
            {
                _defaultHeaders.Remove(key);
            }
        }

        public void ClearDefaultHeaders() => _defaultHeaders.Clear();

        /// <summary>
        /// 主动向指定 URL（如 CDN 根路径或后端健康检查接口）发起轻量 HEAD 请求校准服务器时间。
        /// </summary>
        public async UniTask<bool> SyncServerTimeAsync(string url, int timeoutSec = 5, CancellationToken ct = default)
        {
            string fullUrl = ResolveUrl(url);
            if (string.IsNullOrEmpty(fullUrl)) return false;

            using var req = UnityWebRequest.Head(fullUrl);
            req.timeout = timeoutSec > 0 ? timeoutSec : DefaultTimeoutSeconds;
            ApplyHeaders(req, null);

            try
            {
                await req.SendWebRequest().WithCancellation(ct);
                TryUpdateServerTimeFromHeader(req);
                return HasSyncedServerTime;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception e)
            {
                Log.Warning($"[HttpModule] 服务器时间校准失败 ({fullUrl}): {e.Message}");
                return false;
            }
        }

        #endregion

        #region GET / POST JSON / POST Form 请求

        public UniTask<HttpResult> GetAsync(
            string url,
            int timeoutSec = 0,
            int retryCount = 1,
            Dictionary<string, string> headers = null,
            CancellationToken ct = default)
        {
            string fullUrl = ResolveUrl(url);
            return SendWithRetryAsync(() => UnityWebRequest.Get(fullUrl), fullUrl, timeoutSec, retryCount, headers, ct);
        }

        public async UniTask<TResp> GetJsonAsync<TResp>(
            string url,
            int timeoutSec = 0,
            int retryCount = 1,
            Dictionary<string, string> headers = null,
            CancellationToken ct = default) where TResp : class
        {
            HttpResult res = await GetAsync(url, timeoutSec, retryCount, headers, ct);
            if (!res.IsSuccess || string.IsNullOrEmpty(res.Text)) return null;

            try
            {
                return JsonUtility.FromJson<TResp>(res.Text);
            }
            catch (Exception e)
            {
                Log.Error($"[HttpModule] JSON 反序列化失败 ({url}): {e.Message}");
                return null;
            }
        }

        public UniTask<HttpResult> PostJsonAsync(
            string url,
            string jsonBody,
            int timeoutSec = 0,
            int retryCount = 0,
            Dictionary<string, string> headers = null,
            CancellationToken ct = default)
        {
            string fullUrl = ResolveUrl(url);
            byte[] payload = string.IsNullOrEmpty(jsonBody) ? Array.Empty<byte>() : Encoding.UTF8.GetBytes(jsonBody);

            return SendWithRetryAsync(() =>
            {
                var req = new UnityWebRequest(fullUrl, UnityWebRequest.kHttpVerbPOST)
                {
                    uploadHandler = payload.Length > 0 ? new UploadHandlerRaw(payload) : null,
                    downloadHandler = new DownloadHandlerBuffer()
                };
                req.SetRequestHeader("Content-Type", "application/json; charset=utf-8");
                return req;
            }, fullUrl, timeoutSec, retryCount, headers, ct);
        }

        public async UniTask<TResp> PostJsonAsync<TReq, TResp>(
            string url,
            TReq requestBody,
            int timeoutSec = 0,
            int retryCount = 0,
            Dictionary<string, string> headers = null,
            CancellationToken ct = default)
            where TReq : class
            where TResp : class
        {
            string json = requestBody != null ? JsonUtility.ToJson(requestBody) : "{}";
            HttpResult res = await PostJsonAsync(url, json, timeoutSec, retryCount, headers, ct);
            if (!res.IsSuccess || string.IsNullOrEmpty(res.Text)) return null;

            try
            {
                return JsonUtility.FromJson<TResp>(res.Text);
            }
            catch (Exception e)
            {
                Log.Error($"[HttpModule] POST JSON 反序列化失败 ({url}): {e.Message}");
                return null;
            }
        }

        public UniTask<HttpResult> PostFormAsync(
            string url,
            Dictionary<string, string> formFields,
            int timeoutSec = 0,
            int retryCount = 0,
            Dictionary<string, string> headers = null,
            CancellationToken ct = default)
        {
            string fullUrl = ResolveUrl(url);
            return SendWithRetryAsync(() => UnityWebRequest.Post(fullUrl, formFields ?? new Dictionary<string, string>()), fullUrl, timeoutSec, retryCount, headers, ct);
        }

        private async UniTask<HttpResult> SendWithRetryAsync(
            Func<UnityWebRequest> requestFactory,
            string fullUrl,
            int timeoutSec,
            int retryCount,
            Dictionary<string, string> headers,
            CancellationToken ct)
        {
            if (string.IsNullOrEmpty(fullUrl))
            {
                return new HttpResult { IsSuccess = false, Error = "URL is empty" };
            }

            int effectiveTimeout = timeoutSec > 0 ? timeoutSec : DefaultTimeoutSeconds;
            int maxAttempts = Mathf.Max(1, retryCount + 1);
            HttpResult lastResult = default;

            for (int attempt = 1; attempt <= maxAttempts; attempt++)
            {
                ct.ThrowIfCancellationRequested();

                using UnityWebRequest req = requestFactory();
                req.timeout = effectiveTimeout;
                ApplyHeaders(req, headers);

                try
                {
                    await req.SendWebRequest().WithCancellation(ct);
                    TryUpdateServerTimeFromHeader(req);

                    if (req.result == UnityWebRequest.Result.Success)
                    {
                        return new HttpResult
                        {
                            IsSuccess = true,
                            StatusCode = req.responseCode,
                            Text = req.downloadHandler != null ? req.downloadHandler.text : string.Empty
                        };
                    }

                    lastResult = new HttpResult
                    {
                        IsSuccess = false,
                        StatusCode = req.responseCode,
                        Text = req.downloadHandler != null ? req.downloadHandler.text : string.Empty,
                        Error = req.error
                    };
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception e)
                {
                    lastResult = new HttpResult
                    {
                        IsSuccess = false,
                        StatusCode = req.responseCode,
                        Error = e.Message
                    };
                }

                // 4xx 客户端业务错误不盲目重试，仅网络异常或 5xx 重试
                if (lastResult.StatusCode >= 400 && lastResult.StatusCode < 500)
                {
                    break;
                }

                if (attempt < maxAttempts)
                {
                    Log.Warning($"[HttpModule] 请求失败准备重试 ({attempt}/{maxAttempts - 1}): {fullUrl} | {lastResult.Error}");
                    await UniTask.Delay(300 * attempt, ignoreTimeScale: true, cancellationToken: ct);
                }
            }

            Log.Warning($"[HttpModule] 请求最终失败: {fullUrl} | Code={lastResult.StatusCode} | Error={lastResult.Error}");
            return lastResult;
        }

        #endregion

        #region 网络头像加载与 LRU 缓存（防并发重复下载 + ScrollRect 防串图）

        /// <summary>
        /// 一行代码安全绑定网络头像到 UGUI Image（内置占位图、LRU 内存缓存、并发合并与列表滑动复用防串图）。
        /// </summary>
        public void SetAvatar(Image targetImage, string avatarUrl, Sprite fallbackSprite = null)
        {
            if (targetImage == null) return;

            int instanceId = targetImage.GetInstanceID();
            string normalizedUrl = NormalizeAvatarUrl(avatarUrl);

            if (string.IsNullOrEmpty(normalizedUrl))
            {
                _imageTargetUrlMap.Remove(instanceId);
                if (fallbackSprite != null) targetImage.sprite = fallbackSprite;
                return;
            }

            // 命中缓存时同步零延迟赋值，避免列表滑动闪烁
            if (TryGetCachedSprite(normalizedUrl, out Sprite cachedSprite))
            {
                _imageTargetUrlMap[instanceId] = normalizedUrl;
                targetImage.sprite = cachedSprite;
                return;
            }

            _imageTargetUrlMap[instanceId] = normalizedUrl;
            if (fallbackSprite != null)
            {
                targetImage.sprite = fallbackSprite;
            }

            SetAvatarInternalAsync(targetImage, instanceId, normalizedUrl, fallbackSprite).Forget();
        }

        private async UniTaskVoid SetAvatarInternalAsync(Image targetImage, int instanceId, string normalizedUrl, Sprite fallbackSprite)
        {
            Sprite sprite = await LoadAvatarSpriteAsync(normalizedUrl);
            if (targetImage == null)
            {
                _imageTargetUrlMap.Remove(instanceId);
                return;
            }

            // 校验该 Image 当前期望的 URL 是否仍为本次请求（防止排行榜列表项快速复用导致旧慢请求覆盖新头像）
            if (!_imageTargetUrlMap.TryGetValue(instanceId, out string latestUrl) || latestUrl != normalizedUrl)
            {
                return;
            }

            _imageTargetUrlMap.Remove(instanceId);
            if (sprite != null)
            {
                targetImage.sprite = sprite;
            }
            else if (fallbackSprite != null)
            {
                targetImage.sprite = fallbackSprite;
            }
        }

        /// <summary>
        /// 异步下载网络头像/图片并转为 Sprite（自动命中 LRU 缓存与并发请求合并）。
        /// </summary>
        public async UniTask<Sprite> LoadAvatarSpriteAsync(string avatarUrl, int timeoutSec = 10, CancellationToken ct = default)
        {
            string normalizedUrl = NormalizeAvatarUrl(avatarUrl);
            if (string.IsNullOrEmpty(normalizedUrl)) return null;

            if (TryGetCachedSprite(normalizedUrl, out Sprite cached))
            {
                return cached;
            }

            // 同一时刻多个 UI 节点请求同一个头像 URL 时，复用同一个下载任务
            if (_inflightAvatarTasks.TryGetValue(normalizedUrl, out var inflightTcs))
            {
                return await inflightTcs.Task.AttachExternalCancellation(ct);
            }

            var tcs = new UniTaskCompletionSource<Sprite>();
            _inflightAvatarTasks[normalizedUrl] = tcs;

            try
            {
                Sprite downloaded = await DownloadSpriteCoreAsync(normalizedUrl, timeoutSec > 0 ? timeoutSec : DefaultTimeoutSeconds);
                if (downloaded != null)
                {
                    CacheAvatarSprite(normalizedUrl, downloaded.texture, downloaded);
                }
                tcs.TrySetResult(downloaded);
                return downloaded;
            }
            catch (Exception e)
            {
                Log.Warning($"[HttpModule] 头像下载异常 ({normalizedUrl}): {e.Message}");
                tcs.TrySetResult(null);
                return null;
            }
            finally
            {
                _inflightAvatarTasks.Remove(normalizedUrl);
            }
        }

        private async UniTask<Sprite> DownloadSpriteCoreAsync(string url, int timeoutSec)
        {
            // nonReadable = true 可节省一份 CPU 侧纹理内存镜像，极适合小游戏低内存环境
            using UnityWebRequest req = UnityWebRequestTexture.GetTexture(url, nonReadable: true);
            req.timeout = timeoutSec;

            await req.SendWebRequest();
            if (req.result != UnityWebRequest.Result.Success)
            {
                Log.Warning($"[HttpModule] 头像下载失败 ({url}): {req.error}");
                return null;
            }

            Texture2D tex = DownloadHandlerTexture.GetContent(req);
            if (tex == null) return null;

            tex.wrapMode = TextureWrapMode.Clamp;
            Sprite sprite = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
            return sprite;
        }

        private bool TryGetCachedSprite(string normalizedUrl, out Sprite sprite)
        {
            if (_avatarMap.TryGetValue(normalizedUrl, out var node))
            {
                if (node.Value.Sprite != null && node.Value.Texture != null)
                {
                    // 移至链表头部表示最近访问
                    _avatarLru.Remove(node);
                    _avatarLru.AddFirst(node);
                    sprite = node.Value.Sprite;
                    return true;
                }

                // 防御性清理已被外部异常销毁的条目
                _avatarLru.Remove(node);
                _avatarMap.Remove(normalizedUrl);
            }

            sprite = null;
            return false;
        }

        private void CacheAvatarSprite(string normalizedUrl, Texture2D tex, Sprite sprite)
        {
            if (_avatarMap.TryGetValue(normalizedUrl, out var existingNode))
            {
                DestroyCacheEntry(existingNode.Value);
                _avatarLru.Remove(existingNode);
                _avatarMap.Remove(normalizedUrl);
            }

            int limit = Mathf.Max(4, MaxAvatarCacheCount);
            while (_avatarMap.Count >= limit && _avatarLru.Last != null)
            {
                var oldest = _avatarLru.Last;
                _avatarLru.RemoveLast();
                _avatarMap.Remove(oldest.Value.Url);
                DestroyCacheEntry(oldest.Value);
            }

            var entry = new AvatarCacheEntry
            {
                Url = normalizedUrl,
                Texture = tex,
                Sprite = sprite
            };
            var newNode = new LinkedListNode<AvatarCacheEntry>(entry);
            _avatarLru.AddFirst(newNode);
            _avatarMap[normalizedUrl] = newNode;
        }

        /// <summary>
        /// 手动清空所有缓存的网络头像纹理并释放底层显存。
        /// </summary>
        public void ClearAvatarCache()
        {
            foreach (var entry in _avatarLru)
            {
                DestroyCacheEntry(entry);
            }
            _avatarLru.Clear();
            _avatarMap.Clear();
        }

        private static void DestroyCacheEntry(AvatarCacheEntry entry)
        {
            if (entry == null) return;
            if (entry.Sprite != null)
            {
                UnityEngine.Object.Destroy(entry.Sprite);
                entry.Sprite = null;
            }
            if (entry.Texture != null)
            {
                UnityEngine.Object.Destroy(entry.Texture);
                entry.Texture = null;
            }
        }

        #endregion

        #region 内部辅助

        private string ResolveUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return string.Empty;
            url = url.Trim();
            if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return url;
            }

            if (string.IsNullOrWhiteSpace(BaseUrl)) return url;
            return $"{BaseUrl.TrimEnd('/')}/{url.TrimStart('/')}";
        }

        private string NormalizeAvatarUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return string.Empty;
            url = url.Trim();
            if (AutoUpgradeAvatarHttps && url.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            {
                url = "https://" + url.Substring(7);
            }
            return url;
        }

        private void ApplyHeaders(UnityWebRequest req, Dictionary<string, string> customHeaders)
        {
            foreach (var kv in _defaultHeaders)
            {
                if (!string.IsNullOrEmpty(kv.Key))
                {
                    req.SetRequestHeader(kv.Key, kv.Value);
                }
            }

            if (customHeaders == null) return;
            foreach (var kv in customHeaders)
            {
                if (!string.IsNullOrEmpty(kv.Key))
                {
                    req.SetRequestHeader(kv.Key, kv.Value);
                }
            }
        }

        private void TryUpdateServerTimeFromHeader(UnityWebRequest req)
        {
            string dateHeader = req.GetResponseHeader("Date");
            if (string.IsNullOrEmpty(dateHeader)) return;

            if (DateTimeOffset.TryParse(dateHeader, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset serverTime))
            {
                _serverUnixAtSync = serverTime.ToUnixTimeSeconds();
                _realtimeAtSync = Time.realtimeSinceStartupAsDouble;
            }
        }

        #endregion
    }
}
