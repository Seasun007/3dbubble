using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Launcher
{
    public enum ELoadingStage
    {
        InitCore = 0,
        InitResource = 1,
        InitSDK = 2,
        EnterGame = 3,
    }

    /// <summary>
    /// 首屏轻量加载 UI 管理器（纯 Resources / 代码构建兜底，不依赖 AssetBundle，提供分阶段进度权重平滑映射）。
    /// </summary>
    public static class LauncherMgr
    {
        private const string UIRootCanvasPath = "UIRoot/UICanvas";
        private const string PrefabPrefix = "UIWindow/";

        private static Transform _uiCanvas;
        private static readonly Dictionary<string, LauncherUIBase> _activeWindows = new Dictionary<string, LauncherUIBase>(4);

        public static event Action<float, string> OnProgressUpdate;
        public static event Action OnCloseLoading;

        public static void Initialize()
        {
            var found = GameObject.Find(UIRootCanvasPath);
            if (found != null)
            {
                _uiCanvas = found.transform;
            }
            else
            {
                var uiRoot = GameObject.Find("UIRoot");
                _uiCanvas = uiRoot != null ? uiRoot.GetComponentInChildren<Canvas>()?.transform : null;
            }
        }

        public static T ShowUI<T>(object param = null) where T : LauncherUIBase, new()
        {
            if (_uiCanvas == null) Initialize();
            if (_uiCanvas == null) return null;

            string uiName = typeof(T).Name;
            if (!_activeWindows.TryGetValue(uiName, out var uiBase))
            {
                GameObject windowGo = null;
                var prefab = Resources.Load<GameObject>(PrefabPrefix + uiName);
                if (prefab != null)
                {
                    windowGo = Object.Instantiate(prefab, _uiCanvas, false);
                }
                else
                {
                    uiBase = new T();
                    windowGo = uiBase.CreateFallbackHierarchy(_uiCanvas);
                }

                if (windowGo == null) return null;
                windowGo.name = uiName;
                StretchFullScreen(windowGo.GetComponent<RectTransform>());

                uiBase ??= new T();
                uiBase.BindGameObject(windowGo);
                _activeWindows[uiName] = uiBase;
            }

            uiBase.Show();
            uiBase.OnInit(param);
            return uiBase as T;
        }

        public static void CloseUI<T>() where T : LauncherUIBase => CloseUI(typeof(T).Name);

        public static void CloseUI(string uiName)
        {
            if (string.IsNullOrEmpty(uiName) || !_activeWindows.TryGetValue(uiName, out var ui)) return;
            ui.Hide();
            if (ui.gameObject != null) Object.Destroy(ui.gameObject);
            _activeWindows.Remove(uiName);
        }

        public static void HideAllUI()
        {
            foreach (var ui in _activeWindows.Values)
            {
                ui?.Hide();
                if (ui?.gameObject != null) Object.Destroy(ui.gameObject);
            }
            _activeWindows.Clear();
        }

        /// <summary>
        /// 按启动阶段与阶段内局部进度 (0~1) 自动映射为全局进度 (0~1)。
        /// </summary>
        public static void UpdateProgress(ELoadingStage stage, float localProgress, string tips)
        {
            localProgress = Mathf.Clamp01(localProgress);
            float globalProgress = stage switch
            {
                ELoadingStage.InitCore => Mathf.Lerp(0.00f, 0.15f, localProgress),
                ELoadingStage.InitResource => Mathf.Lerp(0.15f, 0.60f, localProgress),
                ELoadingStage.InitSDK => Mathf.Lerp(0.60f, 0.80f, localProgress),
                ELoadingStage.EnterGame => Mathf.Lerp(0.80f, 1.00f, localProgress),
                _ => localProgress
            };
            OnProgressUpdate?.Invoke(globalProgress, tips);
        }

        public static void UpdateProgress(float globalProgress, string tips)
        {
            OnProgressUpdate?.Invoke(Mathf.Clamp01(globalProgress), tips);
        }

        public static void CloseLoading()
        {
            OnCloseLoading?.Invoke();
            CloseUI<LoadUpdateUI>();
        }
        public static void CloseGameLoading()
        {
            OnCloseLoading?.Invoke();
            CloseUI<GameLoadUpdateUI>();
        }
        private static void StretchFullScreen(RectTransform rt)
        {
            if (rt == null) return;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            rt.localScale = Vector3.one;
        }
    }
}
