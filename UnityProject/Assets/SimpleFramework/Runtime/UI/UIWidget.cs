using UnityEngine;
using Object = UnityEngine.Object;

namespace SimpleFramework
{
    /// <summary>
    /// 纯 C# UI 局部子组件（如列表项、货币栏、内嵌页签），自动跟随所属 UIWindow 销毁与事件清理。
    /// </summary>
    public abstract class UIWidget : UIBase
    {
        public string name { get; protected set; } = string.Empty;
        public override UIType Type => UIType.Widget;

        private bool _ownsGameObject;

        public UIWindow OwnerWindow
        {
            get
            {
                var p = _parent;
                while (p != null)
                {
                    if (p is UIWindow win) return win;
                    p = p.Parent;
                }
                return null;
            }
        }

        public bool Visible
        {
            get => gameObject != null && gameObject.activeSelf;
            set
            {
                if (gameObject == null || gameObject.activeSelf == value) return;
                gameObject.SetActive(value);
                OnSetVisible(value);
            }
        }

        public bool Create(UIBase parentUI, GameObject widgetRoot, bool visible = true)
        {
            return InitializeInternal(parentUI, widgetRoot, false, visible);
        }

        public bool CreateByPrefab(UIBase parentUI, GameObject goPrefab, Transform parentTrans = null, bool visible = true)
        {
            if (goPrefab == null || parentUI == null) return false;
            if (parentTrans == null) parentTrans = parentUI.rectTransform;
            var instance = Object.Instantiate(goPrefab, parentTrans, false);
            return InitializeInternal(parentUI, instance, true, visible);
        }

        private bool InitializeInternal(UIBase parentUI, GameObject widgetRoot, bool ownsInstance, bool visible)
        {
            if (parentUI == null || widgetRoot == null) return false;

            name = GetType().Name;
            gameObject = widgetRoot;
            transform = widgetRoot.transform;
            rectTransform = transform as RectTransform;
            _ownsGameObject = ownsInstance;
            _parent = parentUI;
            parentUI.ListChild.Add(this);

            SyncChildCanvasOrder(parentUI);

            ScriptGenerator();
            BindMemberProperty();
            RegisterEvent();
            OnCreate();
            OnRefresh();
            IsPrepare = true;

            if (gameObject.activeSelf != visible)
            {
                gameObject.SetActive(visible);
            }
            return true;
        }

        private void SyncChildCanvasOrder(UIBase parentUI)
        {
            if (parentUI?.gameObject == null || gameObject == null) return;
            var parentCanvas = parentUI.gameObject.GetComponentInParent<Canvas>();
            if (parentCanvas == null) return;

            var childCanvases = gameObject.GetComponentsInChildren<Canvas>(true);
            for (int i = 0; i < childCanvases.Length; i++)
            {
                var c = childCanvases[i];
                c.sortingOrder = parentCanvas.sortingOrder + (c.sortingOrder % UIModule.WINDOW_DEEP);
            }
        }

        internal void InternalDestroyWidget()
        {
            IsPrepare = false;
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

            if (_ownsGameObject && gameObject != null)
            {
                Object.Destroy(gameObject);
            }
            gameObject = null;
            transform = null;
            rectTransform = null;
        }

        public void Destroy()
        {
            if (_parent != null)
            {
                _parent.ListChild.Remove(this);
            }
            _ownsGameObject = true;
            OnDestroy();
            InternalDestroyWidget();
        }
    }
}
