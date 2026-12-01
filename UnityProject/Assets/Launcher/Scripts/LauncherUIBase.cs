using UnityEngine;

namespace Launcher
{
    /// <summary>
    /// 启动器轻量窗口基类（支持预制体查找与纯代码构建兜底）。
    /// </summary>
    public abstract class LauncherUIBase
    {
        public GameObject gameObject { get; private set; }
        public Transform transform => gameObject != null ? gameObject.transform : null;

        internal void BindGameObject(GameObject go)
        {
            gameObject = go;
            ScriptGenerator();
        }

        public virtual GameObject CreateFallbackHierarchy(Transform parent) => null;

        protected virtual void ScriptGenerator() { }

        public virtual void OnInit(object param) { }

        public virtual void Show()
        {
            if (gameObject != null) gameObject.SetActive(true);
        }

        public virtual void Hide()
        {
            if (gameObject != null) gameObject.SetActive(false);
        }

        public void Close()
        {
            LauncherMgr.CloseUI(GetType().Name);
        }

        protected T FindChildComponent<T>(string path) where T : Component
        {
            if (transform == null) return null;
            var target = string.IsNullOrEmpty(path) ? transform : transform.Find(path);
            return target != null ? target.GetComponent<T>() : null;
        }
    }
}
