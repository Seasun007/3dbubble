using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace SimpleFramework
{
    /// <summary>
    /// 纯 C# 独立窗口基类（由 UIModule 统一管理加载、SortingOrder 深度栈、全屏遮挡显隐及延迟销毁）。
    /// </summary>
    public abstract class UIWindow : UIBase
    {
        private GameObject _panel;
        private Canvas _canvas;
        private Canvas[] _childCanvases = Array.Empty<Canvas>();
        private GraphicRaycaster _raycaster;
        private GraphicRaycaster[] _childRaycasters = Array.Empty<GraphicRaycaster>();
        private bool _isCreated;
        private CancellationTokenSource _loadCts;

        public override UIType Type => UIType.Window;
        public override GameObject gameObject => _panel;
        public override Transform transform => _panel != null ? _panel.transform : null;
        public override RectTransform rectTransform => _panel != null ? _panel.transform as RectTransform : null;

        public Canvas Canvas => _canvas;
        public GraphicRaycaster GraphicRaycaster => _raycaster;

        public string WindowName { get; private set; }
        public int WindowLayer { get; private set; }
        public string AssetLocation { get; private set; }
        public virtual bool FullScreen { get; private set; }
        public bool FromResources { get; private set; }
        public int HideTimeToClose { get; set; }
        internal int HideTimerId { get; set; }
        public bool IsLoadDone => _panel != null;
        internal bool IsHiddenByWindowClose { get; set; }

        public int Depth
        {
            get => _canvas != null ? _canvas.sortingOrder : 0;
            set
            {
                if (_canvas == null || _canvas.sortingOrder == value) return;
                int delta = value - _canvas.sortingOrder;
                _canvas.sortingOrder = value;

                for (int i = 0; i < _childCanvases.Length; i++)
                {
                    var child = _childCanvases[i];
                    if (child != null && child != _canvas)
                    {
                        child.sortingOrder += delta;
                    }
                }

                if (Visible)
                {
                    TriggerSortDepth();
                }
            }
        }

        public bool Visible
        {
            get => _canvas != null && _canvas.gameObject.layer == UIModule.WINDOW_SHOW_LAYER;
            set
            {
                if (_canvas == null) return;
                int targetLayer = value ? UIModule.WINDOW_SHOW_LAYER : UIModule.WINDOW_HIDE_LAYER;
                if (_canvas.gameObject.layer == targetLayer) return;

                _canvas.gameObject.layer = targetLayer;
                for (int i = 0; i < _childCanvases.Length; i++)
                {
                    if (_childCanvases[i] != null) _childCanvases[i].gameObject.layer = targetLayer;
                }

                Interactable = value;
                if (_isCreated)
                {
                    OnSetVisible(value);
                }
            }
        }

        private bool Interactable
        {
            set
            {
                if (_raycaster != null) _raycaster.enabled = value;
                for (int i = 0; i < _childRaycasters.Length; i++)
                {
                    if (_childRaycasters[i] != null) _childRaycasters[i].enabled = value;
                }
            }
        }

        internal void SetupMeta(string windowName, int layer, bool fullScreen, string assetLocation, bool fromResources, int hideTimeToClose)
        {
            WindowName = windowName;
            WindowLayer = layer;
            FullScreen = fullScreen;
            AssetLocation = string.IsNullOrEmpty(assetLocation) ? GetType().Name : assetLocation;
            FromResources = fromResources;
            HideTimeToClose = hideTimeToClose;
        }

        internal void RefreshUserData(object[] userDatas)
        {
            _userDatas = userDatas;
        }

        internal async UniTask LoadAndPrepareAsync(Transform uiRoot, Action<UIWindow> onPrepared, params object[] userDatas)
        {
            _userDatas = userDatas;
            CancelHideTimer();

            if (_panel != null)
            {
                onPrepared?.Invoke(this);
                return;
            }

            _loadCts?.Cancel();
            _loadCts?.Dispose();
            _loadCts = new CancellationTokenSource();
            var token = _loadCts.Token;

            GameObject go = null;
            if (FromResources)
            {
                var req = Resources.LoadAsync<GameObject>(AssetLocation);
                await req.ToUniTask(cancellationToken: token);
                if (token.IsCancellationRequested) return;
                if (req.asset is GameObject prefab)
                {
                    go = Object.Instantiate(prefab, uiRoot, false);
                }
            }
            else
            {
                go = await GameModule.Resource.LoadGameObjectAsync(AssetLocation, uiRoot, token);
                if (token.IsCancellationRequested)
                {
                    if (go != null) Object.Destroy(go);
                    return;
                }
            }

            if (go == null)
            {
                Log.Error($"[UIWindow] 加载窗口预制体失败: {AssetLocation}");
                return;
            }

            AttachPanel(go, uiRoot);
            onPrepared?.Invoke(this);
        }

        internal void LoadAndPrepareSync(Transform uiRoot, Action<UIWindow> onPrepared, params object[] userDatas)
        {
            _userDatas = userDatas;
            CancelHideTimer();

            if (_panel != null)
            {
                onPrepared?.Invoke(this);
                return;
            }

            GameObject prefab = FromResources
                ? Resources.Load<GameObject>(AssetLocation)
                : GameModule.Resource.LoadAssetSync<GameObject>(AssetLocation);

            if (prefab == null)
            {
                Log.Error($"[UIWindow] 同步加载窗口预制体失败: {AssetLocation}");
                return;
            }

            var go = Object.Instantiate(prefab, uiRoot, false);
            if (!FromResources)
            {
                // 销毁面板时卸载同步持有的 prefab 引用
                var capturedPrefab = prefab;
                go.AddComponent<SyncPrefabReleaseHook>().OnReleased = () => GameModule.Resource.UnloadAsset(capturedPrefab);
            }

            AttachPanel(go, uiRoot);
            onPrepared?.Invoke(this);
        }

        private void AttachPanel(GameObject go, Transform uiRoot)
        {
            _panel = go;
            _panel.name = GetType().Name;
            _panel.transform.SetParent(uiRoot, false);
            _panel.transform.localPosition = Vector3.zero;
            _panel.transform.localRotation = Quaternion.identity;
            _panel.transform.localScale = Vector3.one;

            var rt = _panel.GetComponent<RectTransform>();
            if (rt != null)
            {
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
            }

            _canvas = _panel.GetComponent<Canvas>();
            if (_canvas == null) _canvas = _panel.AddComponent<Canvas>();
            _canvas.overrideSorting = true;
            _canvas.sortingLayerName = "Default";

            _raycaster = _panel.GetComponent<GraphicRaycaster>();
            if (_raycaster == null) _raycaster = _panel.AddComponent<GraphicRaycaster>();

            _childCanvases = _panel.GetComponentsInChildren<Canvas>(true);
            _childRaycasters = _panel.GetComponentsInChildren<GraphicRaycaster>(true);
            IsPrepare = true;
        }

        internal void InvokeLifecycleAfterPrepare()
        {
            if (!_isCreated)
            {
                _isCreated = true;
                ScriptGenerator();
                BindMemberProperty();
                RegisterEvent();
                OnCreate();
            }
            OnRefresh();
        }

        /// <summary>
        /// 在窗口内快速应用异形屏 / 微信胶囊体顶部与底部避让。
        /// </summary>
        protected void ApplySafeArea(RectTransform contentRect, bool topFit = true, float extraTop = 0f, bool bottomFit = true, float extraBottom = 0f)
        {
            var helper = new SetUISafeFitHelper(contentRect ?? rectTransform, topFit, extraTop, bottomFit, extraBottom);
            helper.ApplySafeFit();
        }

        protected virtual void Close()
        {
            GameModule.UI.CloseUI(GetType());
        }

        internal void CancelHideTimer()
        {
            if (HideTimerId > 0)
            {
                int id = HideTimerId;
                HideTimerId = 0;
                GameModule.Timer.RemoveTimer(id);
            }
        }

        internal void InternalDestroyWindow()
        {
            CancelHideTimer();
            _loadCts?.Cancel();
            _loadCts?.Dispose();
            _loadCts = null;

            if (_isCreated)
            {
                _isCreated = false;
                OnDestroy();
            }

            RemoveAllUIEvent();

            for (int i = ListChild.Count - 1; i >= 0; i--)
            {
                var child = ListChild[i];
                if (child != null)
                {
                    child.CallDestroy();
                    child.InternalDestroyWidget();
                }
            }
            ListChild.Clear();

            IsPrepare = false;
            if (_panel != null)
            {
                Object.Destroy(_panel);
                _panel = null;
            }
            _canvas = null;
            _raycaster = null;
        }

        private sealed class SyncPrefabReleaseHook : MonoBehaviour
        {
            public Action OnReleased;
            private void OnDestroy() => OnReleased?.Invoke();
        }
    }
}
