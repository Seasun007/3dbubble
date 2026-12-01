using System.Collections.Generic;
using UnityEngine;

namespace SimpleFramework
{
    public interface ISingleton
    {
        void Active();
        void Release();
    }

    /// <summary>
    /// 全局单例生命周期注册器，支持自动绑定 IUpdate / ILateUpdate / IFixedUpdate 并在退出或重启时统一释放。
    /// </summary>
    public static class SingletonSystem
    {
        private static readonly List<ISingleton> _singletons = new List<ISingleton>(32);
        private static readonly List<GameObject> _retainedObjects = new List<GameObject>(16);

        public static void Retain(ISingleton singleton)
        {
            if (singleton == null || _singletons.Contains(singleton)) return;
            _singletons.Add(singleton);
            BindLifecycle(singleton);
        }

        public static void Retain(GameObject go, object singleton)
        {
            if (go != null && !_retainedObjects.Contains(go))
            {
                _retainedObjects.Add(go);
                if (Application.isPlaying)
                {
                    Object.DontDestroyOnLoad(go);
                }
            }
            BindLifecycle(singleton);
        }

        public static void Release(ISingleton singleton)
        {
            if (singleton == null) return;
            if (_singletons.Remove(singleton))
            {
                UnbindLifecycle(singleton);
            }
        }

        public static void Release(GameObject go, object singleton)
        {
            UnbindLifecycle(singleton);
            if (go != null && _retainedObjects.Remove(go))
            {
                Object.Destroy(go);
            }
        }

        public static void ReleaseAll()
        {
            for (int i = _singletons.Count - 1; i >= 0; i--)
            {
                var s = _singletons[i];
                UnbindLifecycle(s);
                s?.Release();
            }
            _singletons.Clear();

            for (int i = _retainedObjects.Count - 1; i >= 0; i--)
            {
                if (_retainedObjects[i] != null)
                {
                    Object.Destroy(_retainedObjects[i]);
                }
            }
            _retainedObjects.Clear();
        }

        private static void BindLifecycle(object instance)
        {
            if (instance == null) return;
            var driver = GameModule.Driver;
            if (driver == null) return;

            if (instance is IUpdate update) driver.AddUpdateListener(update);
            if (instance is ILateUpdate lateUpdate) driver.AddLateUpdateListener(lateUpdate);
            if (instance is IFixedUpdate fixedUpdate) driver.AddFixedUpdateListener(fixedUpdate);
        }

        private static void UnbindLifecycle(object instance)
        {
            if (instance == null || !GameModule.HasDriver) return;
            var driver = GameModule.Driver;

            if (instance is IUpdate update) driver.RemoveUpdateListener(update);
            if (instance is ILateUpdate lateUpdate) driver.RemoveLateUpdateListener(lateUpdate);
            if (instance is IFixedUpdate fixedUpdate) driver.RemoveFixedUpdateListener(fixedUpdate);
        }
    }

    /// <summary>
    /// 纯 C# 懒加载单例基类。
    /// </summary>
    public abstract class Singleton<T> : ISingleton where T : Singleton<T>, new()
    {
        private static T _instance;

        public static T Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = new T();
                    _instance.OnInit();
                    SingletonSystem.Retain(_instance);
                }
                return _instance;
            }
        }

        public static bool IsValid => _instance != null;

        public void Active()
        {
            _ = Instance;
        }

        protected virtual void OnInit() { }

        protected virtual void OnRelease() { }

        public virtual void Release()
        {
            if (_instance == null) return;
            var current = _instance;
            _instance = null;
            current.OnRelease();
            SingletonSystem.Release(current);
        }
    }

    /// <summary>
    /// MonoBehaviour 单例基类。
    /// </summary>
    public abstract class SingletonBehaviour<T> : MonoBehaviour where T : SingletonBehaviour<T>
    {
        private static T _instance;

        public static T Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindObjectOfType<T>();
                    if (_instance == null)
                    {
                        var go = new GameObject($"[{typeof(T).Name}]");
                        _instance = go.AddComponent<T>();
                    }
                    SingletonSystem.Retain(_instance.gameObject, _instance);
                }
                return _instance;
            }
        }

        protected virtual void Awake()
        {
            if (_instance == null)
            {
                _instance = (T)this;
                SingletonSystem.Retain(gameObject, this);
                OnInit();
            }
            else if (_instance != this)
            {
                Destroy(gameObject);
            }
        }

        protected virtual void OnInit() { }

        protected virtual void OnDestroy()
        {
            if (_instance == this)
            {
                SingletonSystem.Release(gameObject, this);
                _instance = null;
            }
        }
    }
}
