using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SimpleFramework
{
    /// <summary>
    /// 纯 C# UI 基类（Window 与 Widget 共享节点查找、子组件管理与生命周期事件自动解绑能力）。
    /// </summary>
    public abstract class UIBase
    {
        public enum UIType
        {
            None = 0,
            Window = 1,
            Widget = 2,
        }

        protected UIBase _parent;
        public UIBase Parent => _parent;

        protected object[] _userDatas;
        public object[] UserDatas => _userDatas;
        public object UserData => (_userDatas != null && _userDatas.Length > 0) ? _userDatas[0] : null;

        public virtual GameObject gameObject { get; protected set; }
        public virtual Transform transform { get; protected set; }
        public virtual RectTransform rectTransform { get; protected set; }
        public virtual UIType Type => UIType.None;
        public bool IsPrepare { get; protected set; }

        internal readonly List<UIWidget> ListChild = new List<UIWidget>(4);
        private EventGroup _eventGroup;

        protected EventGroup EventGroup => _eventGroup ??= new EventGroup();

        #region 生命周期虚方法（与 UIScriptGenerator 100% 兼容）

        protected virtual void ScriptGenerator() { }
        protected virtual void BindMemberProperty() { }
        protected virtual void RegisterEvent() { }
        protected virtual void OnCreate() { }
        protected virtual void OnRefresh() { }
        protected virtual void OnUpdate() { }
        protected virtual void OnDestroy() { }
        protected virtual void OnSortDepth() { }
        protected virtual void OnSetVisible(bool visible) { }

        internal void CallDestroy() => OnDestroy();

        internal void TriggerSortDepth()
        {
            for (int i = 0; i < ListChild.Count; i++)
            {
                ListChild[i]?.TriggerSortDepth();
            }
            OnSortDepth();
        }

        internal void TriggerUpdate()
        {
            if (!IsPrepare) return;
            for (int i = 0; i < ListChild.Count; i++)
            {
                var child = ListChild[i];
                if (child != null && child.Visible)
                {
                    child.TriggerUpdate();
                }
            }
            OnUpdate();
        }

        #endregion

        #region 节点查找辅助

        public Transform FindChild(string path) => FindChild(rectTransform, path);

        public Transform FindChild(Transform root, string path)
        {
            if (root == null) return null;
            return string.IsNullOrEmpty(path) ? root : root.Find(path);
        }

        public T FindChildComponent<T>(string path) where T : Component => FindChildComponent<T>(rectTransform, path);

        public T FindChildComponent<T>(Transform root, string path) where T : Component
        {
            var target = FindChild(root, path);
            return target != null ? target.GetComponent<T>() : null;
        }

        #endregion

        #region UI 作用域事件自动托管（窗口/组件销毁时自动解绑）

        public void AddUIEvent(int eventId, Action handler) => EventGroup.AddListener(eventId, handler);
        public void AddUIEvent<T1>(int eventId, Action<T1> handler) => EventGroup.AddListener(eventId, handler);
        public void AddUIEvent<T1, T2>(int eventId, Action<T1, T2> handler) => EventGroup.AddListener(eventId, handler);
        public void AddUIEvent<T1, T2, T3>(int eventId, Action<T1, T2, T3> handler) => EventGroup.AddListener(eventId, handler);

        public void AddUIEvent(string eventName, Action handler) => EventGroup.AddListener(eventName, handler);
        public void AddUIEvent<T1>(string eventName, Action<T1> handler) => EventGroup.AddListener(eventName, handler);
        public void AddUIEvent<T1, T2>(string eventName, Action<T1, T2> handler) => EventGroup.AddListener(eventName, handler);
        public void AddUIEvent<T1, T2, T3>(string eventName, Action<T1, T2, T3> handler) => EventGroup.AddListener(eventName, handler);

        public void SubscribeUIEvent<TEvent>(Action<TEvent> handler) where TEvent : struct => EventGroup.Subscribe(handler);

        protected void RemoveAllUIEvent()
        {
            _eventGroup?.Clear();
        }

        #endregion

        #region UIWidget 子组件创建

        public T CreateWidget<T>(string goPath, bool visible = true) where T : UIWidget, new()
        {
            var child = FindChild(goPath);
            return child != null ? CreateWidget<T>(child.gameObject, visible) : null;
        }

        public T CreateWidget<T>(Transform parentTrans, string goPath, bool visible = true) where T : UIWidget, new()
        {
            var child = FindChild(parentTrans, goPath);
            return child != null ? CreateWidget<T>(child.gameObject, visible) : null;
        }

        public T CreateWidget<T>(GameObject goRoot, bool visible = true) where T : UIWidget, new()
        {
            if (goRoot == null) return null;
            var widget = new T();
            return widget.Create(this, goRoot, visible) ? widget : null;
        }

        public T CreateWidgetByPrefab<T>(GameObject goPrefab, Transform parentTrans = null, bool visible = true) where T : UIWidget, new()
        {
            if (goPrefab == null) return null;
            var widget = new T();
            return widget.CreateByPrefab(this, goPrefab, parentTrans, visible) ? widget : null;
        }

        public async UniTask<T> CreateWidgetByPathAsync<T>(Transform parentTrans, string assetLocation, bool visible = true) where T : UIWidget, new()
        {
            if (gameObject == null) return null;
            var goInst = await GameModule.Resource.LoadGameObjectAsync(assetLocation, parentTrans, gameObject.GetCancellationTokenOnDestroy());
            return CreateWidget<T>(goInst, visible);
        }

        public async UniTask<T> CreateWidgetByTypeAsync<T>(Transform parentTrans, bool visible = true) where T : UIWidget, new()
        {
            return await CreateWidgetByPathAsync<T>(parentTrans, typeof(T).Name, visible);
        }

        public void AdjustIconNum<T>(List<T> listIcon, int targetCount, Transform parentTrans, GameObject templatePrefab)
            where T : UIWidget, new()
        {
            if (listIcon == null || templatePrefab == null) return;

            while (listIcon.Count < targetCount)
            {
                var item = CreateWidgetByPrefab<T>(templatePrefab, parentTrans);
                listIcon.Add(item);
            }

            for (int i = listIcon.Count - 1; i >= targetCount; i--)
            {
                var item = listIcon[i];
                listIcon.RemoveAt(i);
                item?.Destroy();
            }
        }

        #endregion
    }
}
