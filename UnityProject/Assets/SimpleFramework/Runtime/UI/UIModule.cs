using System;
using System.Collections.Generic;
using System.Reflection;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace SimpleFramework
{
    /// <summary>
    /// 纯 C# UI 窗口栈管理模块（支持层级深度自动计算、全屏窗口遮挡剔除、延迟缓存销毁、自适应创建 UIRoot）。
    /// </summary>
    public sealed class UIModule : Singleton<UIModule>, IUpdate
    {
        public const int LAYER_DEEP = 2000;
        public const int WINDOW_DEEP = 100;
        public const int WINDOW_HIDE_LAYER = 2; // Ignore Raycast
        public const int WINDOW_SHOW_LAYER = 5; // UI

        private static Transform _uiCanvasTransform;
        private Camera _uiCamera;
        private readonly List<UIWindow> _uiStack = new List<UIWindow>(32);

        public static Transform UIRoot => _uiCanvasTransform;
        public Camera UICamera => _uiCamera;

        protected override void OnInit()
        {
            EnsureUIRootExists();
        }

        private void EnsureUIRootExists()
        {
            var uiRootGo = GameObject.Find("UIRoot");
            if (uiRootGo != null)
            {
                var canvas = uiRootGo.GetComponentInChildren<Canvas>();
                _uiCanvasTransform = canvas != null ? canvas.transform : uiRootGo.transform;
                _uiCamera = uiRootGo.GetComponentInChildren<Camera>();
                Object.DontDestroyOnLoad(uiRootGo);
            }
            else
            {
                // 若场景未预置 UIRoot，自动构建标准 1080x1920 竖屏适配 UIRoot（开箱即用防报错）
                uiRootGo = new GameObject("UIRoot");
                Object.DontDestroyOnLoad(uiRootGo);

                var camGo = new GameObject("UICamera");
                camGo.transform.SetParent(uiRootGo.transform, false);
                _uiCamera = camGo.AddComponent<Camera>();
                _uiCamera.clearFlags = CameraClearFlags.Depth;
                _uiCamera.cullingMask = 1 << WINDOW_SHOW_LAYER;
                _uiCamera.orthographic = true;
                _uiCamera.depth = 100f;

                var canvasGo = new GameObject("UICanvas", typeof(RectTransform));
                canvasGo.layer = WINDOW_SHOW_LAYER;
                canvasGo.transform.SetParent(uiRootGo.transform, false);
                var canvas = canvasGo.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = _uiCamera;
                canvas.planeDistance = 100f;

                var scaler = canvasGo.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1080f, 1920f);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                scaler.matchWidthOrHeight = 0f;

                canvasGo.AddComponent<GraphicRaycaster>();
                _uiCanvasTransform = canvasGo.transform;
            }

            if (Object.FindObjectOfType<EventSystem>() == null)
            {
                var esGo = new GameObject("EventSystem");
                esGo.transform.SetParent(uiRootGo.transform, false);
                esGo.AddComponent<EventSystem>();
                esGo.AddComponent<StandaloneInputModule>();
            }
        }

        #region 打开 / 获取 / 隐藏 / 关闭窗口 API

        public void ShowUIAsync<T>(params object[] userDatas) where T : UIWindow, new()
        {
            ShowUIAsyncAwait<T>(userDatas).Forget();
        }

        public async UniTask<T> ShowUIAsyncAwait<T>(params object[] userDatas) where T : UIWindow, new()
        {
            if (_uiCanvasTransform == null) EnsureUIRootExists();

            Type type = typeof(T);
            string windowName = type.FullName;

            var window = GetWindow(windowName) as T;
            if (window == null)
            {
                window = new T();
                BindWindowMetadata(window, type);
                PushToLayerStack(window);
                await window.LoadAndPrepareAsync(_uiCanvasTransform, OnWindowPrepared, userDatas);
            }
            else
            {
                window.CancelHideTimer();
                window.IsHiddenByWindowClose = false;
                PopFromStack(window);
                PushToLayerStack(window);
                window.RefreshUserData(userDatas);
                if (window.IsLoadDone)
                {
                    OnWindowPrepared(window);
                }
                else
                {
                    await window.LoadAndPrepareAsync(_uiCanvasTransform, OnWindowPrepared, userDatas);
                }
            }

            return window;
        }

        /// <summary>
        /// 同步打开窗口（推荐用于本地内置 Resources 窗口或已预热缓存的窗口；WebGL 远程分包窗口请优先用 ShowUIAsync）。
        /// </summary>
        public T ShowUI<T>(params object[] userDatas) where T : UIWindow, new()
        {
            if (_uiCanvasTransform == null) EnsureUIRootExists();

            Type type = typeof(T);
            string windowName = type.FullName;

            var window = GetWindow(windowName) as T;
            if (window == null)
            {
                window = new T();
                BindWindowMetadata(window, type);
                PushToLayerStack(window);
                window.LoadAndPrepareSync(_uiCanvasTransform, OnWindowPrepared, userDatas);
            }
            else
            {
                window.CancelHideTimer();
                window.IsHiddenByWindowClose = false;
                PopFromStack(window);
                PushToLayerStack(window);
                window.LoadAndPrepareSync(_uiCanvasTransform, OnWindowPrepared, userDatas);
            }

            return window;
        }

        public T GetWindow<T>() where T : UIWindow => GetWindow(typeof(T).FullName) as T;

        public UIWindow GetWindow(string fullWindowName)
        {
            for (int i = 0; i < _uiStack.Count; i++)
            {
                if (_uiStack[i].WindowName == fullWindowName) return _uiStack[i];
            }
            return null;
        }

        public bool HasWindow<T>() where T : UIWindow => GetWindow(typeof(T).FullName) != null;

        public void CloseUI<T>() where T : UIWindow => CloseUI(typeof(T));

        public void CloseUI(Type type)
        {
            if (type == null) return;
            var window = GetWindow(type.FullName);
            if (window == null) return;

            if (window.HideTimeToClose > 0 && window.IsLoadDone)
            {
                HideWindowWithDelayedClose(window);
            }
            else
            {
                DestroyWindowImmediately(window);
            }
        }

        public void DestroyUI<T>() where T : UIWindow
        {
            var window = GetWindow(typeof(T).FullName);
            if (window != null) DestroyWindowImmediately(window);
        }

        public void CloseAll(bool isShutDown = false)
        {
            for (int i = _uiStack.Count - 1; i >= 0; i--)
            {
                _uiStack[i]?.InternalDestroyWindow();
            }
            _uiStack.Clear();
        }

        public void OnUpdate()
        {
            for (int i = _uiStack.Count - 1; i >= 0; i--)
            {
                if (i < _uiStack.Count)
                {
                    var win = _uiStack[i];
                    if (win != null && win.IsPrepare && win.Visible)
                    {
                        win.TriggerUpdate();
                    }
                }
            }
        }

        #endregion

        #region 内部栈排序与全屏可见性裁剪

        private void BindWindowMetadata(UIWindow window, Type type)
        {
            var attr = type.GetCustomAttribute<WindowAttribute>();
            if (attr != null)
            {
                window.SetupMeta(type.FullName, attr.WindowLayer, attr.FullScreen, attr.Location, attr.FromResources, attr.HideTimeToClose);
            }
            else
            {
                window.SetupMeta(type.FullName, (int)UILayer.UI, false, type.Name, false, 0);
            }
        }

        private void OnWindowPrepared(UIWindow window)
        {
            RecalculateLayerDepth(window.WindowLayer);
            window.InvokeLifecycleAfterPrepare();
            RecalculateVisibility();
        }

        private void HideWindowWithDelayedClose(UIWindow window)
        {
            window.IsHiddenByWindowClose = true;
            window.Visible = false;
            RecalculateVisibility();

            window.CancelHideTimer();
            window.HideTimerId = GameModule.Timer.AddTimer(() =>
            {
                window.HideTimerId = 0;
                if (window.IsHiddenByWindowClose)
                {
                    DestroyWindowImmediately(window);
                }
            }, window.HideTimeToClose, isLoop: false, isUnscaled: true);
        }

        private void DestroyWindowImmediately(UIWindow window)
        {
            int layer = window.WindowLayer;
            PopFromStack(window);
            window.InternalDestroyWindow();
            RecalculateLayerDepth(layer);
            RecalculateVisibility();
        }

        private void PushToLayerStack(UIWindow window)
        {
            if (_uiStack.Contains(window)) return;

            int insertIndex = -1;
            for (int i = 0; i < _uiStack.Count; i++)
            {
                if (_uiStack[i].WindowLayer == window.WindowLayer)
                {
                    insertIndex = i + 1;
                }
            }

            if (insertIndex == -1)
            {
                for (int i = 0; i < _uiStack.Count; i++)
                {
                    if (_uiStack[i].WindowLayer > window.WindowLayer)
                    {
                        insertIndex = i;
                        break;
                    }
                }
            }

            if (insertIndex == -1) insertIndex = _uiStack.Count;
            _uiStack.Insert(insertIndex, window);
        }

        private void PopFromStack(UIWindow window)
        {
            _uiStack.Remove(window);
        }

        private void RecalculateLayerDepth(int layer)
        {
            int depth = layer * LAYER_DEEP;
            for (int i = 0; i < _uiStack.Count; i++)
            {
                if (_uiStack[i].WindowLayer == layer)
                {
                    _uiStack[i].Depth = depth;
                    depth += WINDOW_DEEP;
                }
            }
        }

        private void RecalculateVisibility()
        {
            bool occludedByFullScreen = false;
            for (int i = _uiStack.Count - 1; i >= 0; i--)
            {
                var win = _uiStack[i];
                if (!win.IsLoadDone) continue;

                if (win.IsHiddenByWindowClose)
                {
                    win.Visible = false;
                    continue;
                }

                if (!occludedByFullScreen)
                {
                    win.Visible = true;
                    if (win.FullScreen)
                    {
                        occludedByFullScreen = true;
                    }
                }
                else
                {
                    win.Visible = false;
                }
            }
        }

        protected override void OnRelease()
        {
            CloseAll(true);
            _uiCanvasTransform = null;
            _uiCamera = null;
        }

        #endregion
    }
}
