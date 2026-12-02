using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;
using YooAsset;
using Object = UnityEngine.Object;

namespace SimpleFramework
{
    /// <summary>
    /// 挂载在通过 LoadGameObjectAsync 实例化的对象上，销毁时自动归还 YooAsset AssetHandle 引用计数。
    /// </summary>
    internal sealed class AssetHandleDisposer : MonoBehaviour
    {
        public AssetHandle Handle;

        private void OnDestroy()
        {
            if (Handle != null && Handle.IsValid)
            {
                Handle.Release();
                Handle = null;
            }
        }
    }

    /// <summary>
    /// 极简 YooAsset 资源模块：内置 Editor模拟 / 单机 / CDN热更 / 微信小游戏(WechatFileSystem) / 抖音小游戏(TiktokFileSystem) 双端自动适配。
    /// </summary>
    public sealed class ResourceModule : Singleton<ResourceModule>
    {
        private sealed class RemoteServices : IRemoteServices
        {
            private readonly string _defaultHostServer;
            private readonly string _fallbackHostServer;

            public RemoteServices(string defaultHostServer, string fallbackHostServer)
            {
                _defaultHostServer = (defaultHostServer ?? string.Empty).TrimEnd('/');
                _fallbackHostServer = (string.IsNullOrEmpty(fallbackHostServer) ? _defaultHostServer : fallbackHostServer).TrimEnd('/');
            }

            string IRemoteServices.GetRemoteMainURL(string fileName) => $"{_defaultHostServer}/{fileName}";
            string IRemoteServices.GetRemoteFallbackURL(string fileName) => $"{_fallbackHostServer}/{fileName}";
        }

        private sealed class YooLogger : YooAsset.ILogger
        {
            public void Log(string message) => SimpleFramework.Log.Info($"[YooAsset] {message}");
            public void Warning(string message) => SimpleFramework.Log.Warning($"[YooAsset] {message}");
            public void Error(string message) => SimpleFramework.Log.Error($"[YooAsset] {message}");
            public void Exception(Exception exception) => SimpleFramework.Log.Error($"[YooAsset] {exception}");
        }

        public EPlayMode PlayMode { get; private set; } = EPlayMode.EditorSimulateMode;
        public EResourceLoadSource LoadSource { get; private set; } = EResourceLoadSource.RemoteCDN;
        public string DefaultPackageName { get; private set; } = "DefaultPackage";
        public string PackageVersion { get; private set; } = string.Empty;
        public ResourcePackage DefaultPackage { get; private set; }

        private readonly Dictionary<Object, Stack<AssetHandle>> _assetHandles = new Dictionary<Object, Stack<AssetHandle>>(128);
        private bool _isYooInitialized;

        public async UniTask<bool> InitializeAsync(FrameworkSettings settings, Action<float, string> onProgress = null)
        {
            if (settings == null)
            {
                Log.Error("[ResourceModule] FrameworkSettings 为空！");
                return false;
            }

            DefaultPackageName = string.IsNullOrEmpty(settings.DefaultPackageName) ? "DefaultPackage" : settings.DefaultPackageName;
            LoadSource = settings.LoadSource;
            PlayMode = settings.GetEffectivePlayMode();

            if (!_isYooInitialized)
            {
                YooAssets.Initialize(new YooLogger());
                YooAssets.SetOperationSystemMaxTimeSlice(Math.Max(10L, settings.OperationMaxTimeSliceMs));
                _isYooInitialized = true;
            }

            var package = YooAssets.TryGetPackage(DefaultPackageName) ?? YooAssets.CreatePackage(DefaultPackageName);
            YooAssets.SetDefaultPackage(package);
            DefaultPackage = package;

            onProgress?.Invoke(0.1f, "正在初始化资源文件系统...");

            InitializationOperation initOp = CreatePackageInitOperation(package, settings);
            if (initOp == null)
            {
                Log.Error($"[ResourceModule] 不支持的资源运行模式: {PlayMode}");
                return false;
            }

            await initOp.ToUniTask();
            if (initOp.Status != EOperationStatus.Succeed)
            {
                Log.Error($"[ResourceModule] Package 初始化失败 ({PlayMode}): {initOp.Error}");
                return false;
            }

            onProgress?.Invoke(0.4f, "正在同步资源版本清单...");

            var versionOp = package.RequestPackageVersionAsync();
            await versionOp.ToUniTask();
            if (versionOp.Status != EOperationStatus.Succeed)
            {
                Log.Error($"[ResourceModule] 请求资源版本失败: {versionOp.Error}");
                return false;
            }

            PackageVersion = versionOp.PackageVersion;
            string sourceDesc = PlayMode == EPlayMode.EditorSimulateMode ? "EditorSimulate" : LoadSource.ToString();
            Log.Info($"[ResourceModule] 当前资源模式: {PlayMode} (加载源: {sourceDesc}), 版本: {PackageVersion}");

            var manifestOp = package.UpdatePackageManifestAsync(PackageVersion);
            await manifestOp.ToUniTask();
            if (manifestOp.Status != EOperationStatus.Succeed)
            {
                Log.Error($"[ResourceModule] 更新资源清单失败: {manifestOp.Error}");
                return false;
            }

            // HostPlayMode 支持启动期补齐增量包；WebPlayMode（小游戏）默认按需边玩边下
            if (PlayMode == EPlayMode.HostPlayMode)
            {
                var downloader = package.CreateResourceDownloader(settings.DownloadingMaxNum, settings.FailedTryAgain);
                if (downloader.TotalDownloadCount > 0)
                {
                    downloader.DownloadUpdateCallback = data =>
                    {
                        float p = data.TotalDownloadBytes > 0 ? (float)data.CurrentDownloadBytes / data.TotalDownloadBytes : 0f;
                        onProgress?.Invoke(Mathf.Lerp(0.5f, 0.85f, p), $"正在下载更新资源 ({data.CurrentDownloadCount}/{data.TotalDownloadCount})...");
                    };
                    downloader.BeginDownload();
                    await downloader.ToUniTask();
                    if (downloader.Status != EOperationStatus.Succeed)
                    {
                        Log.Error($"[ResourceModule] 资源下载失败: {downloader.Error}");
                        return false;
                    }
                }
            }

            // 按标签预加载核心首屏资源（EditorSimulateMode 无需预热）
            if (PlayMode != EPlayMode.EditorSimulateMode && !string.IsNullOrEmpty(settings.PreloadTag))
            {
                await PreloadByTagAsync(settings.PreloadTag, p =>
                {
                    onProgress?.Invoke(Mathf.Lerp(0.85f, 1.0f, p), $"正在预热核心资源... {Mathf.FloorToInt(p * 100)}%");
                });
            }

            onProgress?.Invoke(1.0f, "资源准备完毕");
            return true;
        }

        private InitializationOperation CreatePackageInitOperation(ResourcePackage package, FrameworkSettings settings)
        {
            switch (PlayMode)
            {
                case EPlayMode.EditorSimulateMode:
                {
                    var buildResult = EditorSimulateModeHelper.SimulateBuild(DefaultPackageName);
                    var p = new EditorSimulateModeParameters
                    {
                        EditorFileSystemParameters = FileSystemParameters.CreateDefaultEditorFileSystemParameters(buildResult.PackageRootDirectory),
                        AutoUnloadBundleWhenUnused = settings.AutoUnloadBundleWhenUnused
                    };
                    return package.InitializeAsync(p);
                }

                case EPlayMode.OfflinePlayMode:
                {
                    var p = new OfflinePlayModeParameters
                    {
                        BuildinFileSystemParameters = FileSystemParameters.CreateDefaultBuildinFileSystemParameters(),
                        AutoUnloadBundleWhenUnused = settings.AutoUnloadBundleWhenUnused
                    };
                    return package.InitializeAsync(p);
                }

                case EPlayMode.HostPlayMode:
                {
                    IRemoteServices remote = new RemoteServices(settings.HostServerURL, settings.FallbackHostServerURL);
                    bool includeBuiltin = settings.LoadSource == EResourceLoadSource.HybridTagAndCDN;
                    var p = new HostPlayModeParameters
                    {
                        BuildinFileSystemParameters = includeBuiltin ? FileSystemParameters.CreateDefaultBuildinFileSystemParameters() : null,
                        CacheFileSystemParameters = FileSystemParameters.CreateDefaultCacheFileSystemParameters(remote),
                        AutoUnloadBundleWhenUnused = settings.AutoUnloadBundleWhenUnused
                    };
                    return package.InitializeAsync(p);
                }

                case EPlayMode.WebPlayMode:
                {
                    bool useStreaming = settings.LoadSource != EResourceLoadSource.RemoteCDN;
                    bool useRemoteCdn = settings.LoadSource != EResourceLoadSource.StreamingAssets;
                    IRemoteServices remote = useRemoteCdn ? new RemoteServices(settings.HostServerURL, settings.FallbackHostServerURL) : null;

                    var p = new WebPlayModeParameters
                    {
                        AutoUnloadBundleWhenUnused = settings.AutoUnloadBundleWhenUnused
                    };

#if UNITY_WEBGL && WEIXINMINIGAME && !UNITY_EDITOR
                    Log.Info($"[ResourceModule] 启用微信小游戏文件系统 (WechatFileSystem, 加载源={settings.LoadSource})");
                    string wxPackageRoot = $"{WeChatWASM.WX.env.USER_DATA_PATH}/__GAME_FILE_CACHE";
                    p.WebServerFileSystemParameters = WechatFileSystemCreater.CreateFileSystemParameters(wxPackageRoot, remote);
#elif UNITY_WEBGL && DOUYINMINIGAME && !UNITY_EDITOR
                    Log.Info($"[ResourceModule] 启用抖音小游戏文件系统 (TiktokFileSystem, 加载源={settings.LoadSource})");
                    p.WebServerFileSystemParameters = TiktokFileSystemCreater.CreateFileSystemParameters("yoo", remote);
#else
                    if (useStreaming)
                    {
                        Log.Info("[ResourceModule] WebPlayMode 挂载 StreamingAssets 包内文件系统");
                        p.WebServerFileSystemParameters = FileSystemParameters.CreateDefaultWebServerFileSystemParameters();
                    }

                    if (useRemoteCdn)
                    {
                        if (string.IsNullOrEmpty(settings.HostServerURL))
                        {
                            Log.Error("[ResourceModule] 当前选择了从远端 CDN 加载，但 FrameworkSettings.HostServerURL 为空！");
                        }
                        else
                        {
                            Log.Info($"[ResourceModule] WebPlayMode 挂载远端 CDN 文件系统 -> {settings.HostServerURL}");
#if UNITY_EDITOR
                            const bool disableWebCacheInEditor = true;
#else
                            const bool disableWebCacheInEditor = false;
#endif
                            p.WebRemoteFileSystemParameters = FileSystemParameters.CreateDefaultWebRemoteFileSystemParameters(remote, disableUnityWebCache: disableWebCacheInEditor);
                        }
                    }
#endif
                    return package.InitializeAsync(p);
                }

                default:
                    return null;
            }
        }

        public async UniTask PreloadByTagAsync(string tag, Action<float> onProgress = null)
        {
            if (DefaultPackage == null || string.IsNullOrEmpty(tag)) return;
            AssetInfo[] infos = DefaultPackage.GetAssetInfos(tag);
            if (infos == null || infos.Length == 0) return;

            int total = infos.Length;
            for (int i = 0; i < total; i++)
            {
                var handle = DefaultPackage.LoadAssetAsync(infos[i]);
                await handle.ToUniTask();
                if (handle.AssetObject != null)
                {
                    TrackHandle(handle.AssetObject, handle);
                }
                else
                {
                    handle.Release();
                }
                onProgress?.Invoke((float)(i + 1) / total);
            }
        }

        public bool CheckLocationValid(string location)
        {
            return DefaultPackage != null && !string.IsNullOrEmpty(location) && DefaultPackage.CheckLocationValid(location);
        }

        public async UniTask<T> LoadAssetAsync<T>(string location, CancellationToken cancellationToken = default) where T : Object
        {
            if (DefaultPackage == null || string.IsNullOrEmpty(location)) return null;
            if (!DefaultPackage.CheckLocationValid(location))
            {
                // 兜底尝试 Resources，兼容尚未打入 YooAsset 的过渡期资源
                var resReq = Resources.LoadAsync<T>(location);
                await resReq.ToUniTask(cancellationToken: cancellationToken);
                return resReq.asset as T;
            }

            var handle = DefaultPackage.LoadAssetAsync<T>(location);
            await handle.ToUniTask(cancellationToken: cancellationToken);
            if (cancellationToken.IsCancellationRequested)
            {
                handle.Release();
                return null;
            }

            if (handle.Status != EOperationStatus.Succeed || handle.AssetObject == null)
            {
                Log.Error($"[ResourceModule] 异步加载资源失败: {location}, Error: {handle.LastError}");
                handle.Release();
                return null;
            }

            T asset = handle.AssetObject as T;
            TrackHandle(asset, handle);
            return asset;
        }

        /// <summary>
        /// 同步加载资源（仅适用于 EditorSimulateMode / OfflinePlayMode 或已预热缓存的资源，WebGL 远端请务必使用 LoadAssetAsync）。
        /// </summary>
        public T LoadAssetSync<T>(string location) where T : Object
        {
            if (string.IsNullOrEmpty(location)) return null;
            if (DefaultPackage == null || !DefaultPackage.CheckLocationValid(location))
            {
                return Resources.Load<T>(location);
            }

            var handle = DefaultPackage.LoadAssetSync<T>(location);
            if (handle.Status != EOperationStatus.Succeed || handle.AssetObject == null)
            {
                Log.Error($"[ResourceModule] 同步加载资源失败: {location}, Error: {handle.LastError}");
                handle.Release();
                return null;
            }

            T asset = handle.AssetObject as T;
            TrackHandle(asset, handle);
            return asset;
        }

        /// <summary>
        /// 异步加载并实例化 GameObject，销毁该 GameObject 时会自动释放对应的 AssetHandle。
        /// </summary>
        public async UniTask<GameObject> LoadGameObjectAsync(string location, Transform parent = null, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrEmpty(location)) return null;
            if (DefaultPackage == null || !DefaultPackage.CheckLocationValid(location))
            {
                var resReq = Resources.LoadAsync<GameObject>(location);
                await resReq.ToUniTask(cancellationToken: cancellationToken);
                var resPrefab = resReq.asset as GameObject;
                return resPrefab != null ? Object.Instantiate(resPrefab, parent) : null;
            }

            var handle = DefaultPackage.LoadAssetAsync<GameObject>(location);
            await handle.ToUniTask(cancellationToken: cancellationToken);
            if (cancellationToken.IsCancellationRequested)
            {
                handle.Release();
                return null;
            }

            if (handle.Status != EOperationStatus.Succeed || handle.AssetObject == null)
            {
                Log.Error($"[ResourceModule] LoadGameObjectAsync 失败: {location}, Error: {handle.LastError}");
                handle.Release();
                return null;
            }

            var instOp = handle.InstantiateAsync(parent);
            await instOp.ToUniTask(cancellationToken: cancellationToken);
            if (instOp.Result == null)
            {
                handle.Release();
                return null;
            }

            var disposer = instOp.Result.AddComponent<AssetHandleDisposer>();
            disposer.Handle = handle;
            return instOp.Result;
        }

        public void UnloadAsset(Object asset)
        {
            if (asset == null) return;
            if (_assetHandles.TryGetValue(asset, out var stack) && stack.Count > 0)
            {
                var handle = stack.Pop();
                if (stack.Count == 0) _assetHandles.Remove(asset);
                if (handle != null && handle.IsValid) handle.Release();
            }
        }

        public async UniTask<SceneHandle> LoadSceneAsync(string location, LoadSceneMode sceneMode = LoadSceneMode.Single, bool suspendLoad = false)
        {
            if (DefaultPackage == null) return null;
            var handle = DefaultPackage.LoadSceneAsync(location, sceneMode, LocalPhysicsMode.None, suspendLoad);
            await handle.ToUniTask();
            return handle;
        }

        public void UnloadUnusedAssets()
        {
            if (DefaultPackage != null)
            {
                DefaultPackage.UnloadUnusedAssetsAsync();
            }
            Resources.UnloadUnusedAssets();
        }

        private void TrackHandle(Object asset, AssetHandle handle)
        {
            if (asset == null || handle == null) return;
            if (!_assetHandles.TryGetValue(asset, out var stack))
            {
                stack = new Stack<AssetHandle>(2);
                _assetHandles[asset] = stack;
            }
            stack.Push(handle);
        }

        protected override void OnRelease()
        {
            foreach (var stack in _assetHandles.Values)
            {
                while (stack.Count > 0)
                {
                    var h = stack.Pop();
                    if (h != null && h.IsValid) h.Release();
                }
            }
            _assetHandles.Clear();
            DefaultPackage = null;
        }
    }
}
