using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace SimpleFramework
{
    /// <summary>
    /// 轻量 GameObject 预制体对象池模块（与 ResourceModule 协同管理引用与回收）。
    /// </summary>
    public sealed class ObjectPoolModule : Singleton<ObjectPoolModule>
    {
        private sealed class PrefabPool
        {
            public string Location;
            public GameObject PrefabAsset;
            public Transform PoolRoot;
            public readonly Stack<GameObject> InactiveStack = new Stack<GameObject>(16);
            public int MaxCapacity = 64;
        }

        private Transform _rootTransform;
        private readonly Dictionary<string, PrefabPool> _pools = new Dictionary<string, PrefabPool>(32);
        private readonly Dictionary<int, string> _instanceToLocation = new Dictionary<int, string>(128);

        protected override void OnInit()
        {
            var go = new GameObject("[ObjectPool]");
            Object.DontDestroyOnLoad(go);
            go.SetActive(false);
            _rootTransform = go.transform;
        }

        public async UniTask PrewarmAsync(string location, int count, int maxCapacity = 64, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrEmpty(location) || count <= 0) return;
            var pool = await GetOrCreatePoolAsync(location, maxCapacity, cancellationToken);
            if (pool == null || pool.PrefabAsset == null) return;

            while (pool.InactiveStack.Count < count && pool.InactiveStack.Count < pool.MaxCapacity)
            {
                var inst = Object.Instantiate(pool.PrefabAsset, pool.PoolRoot);
                inst.name = pool.PrefabAsset.name;
                pool.InactiveStack.Push(inst);
            }
        }

        public async UniTask<GameObject> SpawnAsync(string location, Transform parent = null, int maxCapacity = 64, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrEmpty(location)) return null;
            var pool = await GetOrCreatePoolAsync(location, maxCapacity, cancellationToken);
            if (pool == null || pool.PrefabAsset == null) return null;

            GameObject inst = null;
            while (pool.InactiveStack.Count > 0 && inst == null)
            {
                inst = pool.InactiveStack.Pop();
            }

            if (inst == null)
            {
                inst = Object.Instantiate(pool.PrefabAsset, parent);
                inst.name = pool.PrefabAsset.name;
            }
            else
            {
                inst.transform.SetParent(parent, false);
            }

            inst.SetActive(true);
            _instanceToLocation[inst.GetInstanceID()] = location;
            return inst;
        }

        public void Recycle(GameObject instance)
        {
            if (instance == null) return;
            int id = instance.GetInstanceID();

            if (!_instanceToLocation.TryGetValue(id, out string location) || !_pools.TryGetValue(location, out var pool))
            {
                Object.Destroy(instance);
                return;
            }

            _instanceToLocation.Remove(id);
            if (pool.InactiveStack.Count >= pool.MaxCapacity)
            {
                Object.Destroy(instance);
                return;
            }

            instance.SetActive(false);
            instance.transform.SetParent(pool.PoolRoot, false);
            pool.InactiveStack.Push(instance);
        }

        public void ClearPool(string location)
        {
            if (!_pools.TryGetValue(location, out var pool)) return;
            while (pool.InactiveStack.Count > 0)
            {
                var inst = pool.InactiveStack.Pop();
                if (inst != null) Object.Destroy(inst);
            }
            if (pool.PoolRoot != null) Object.Destroy(pool.PoolRoot.gameObject);
            if (pool.PrefabAsset != null) GameModule.Resource.UnloadAsset(pool.PrefabAsset);
            _pools.Remove(location);
        }

        public void ClearAll()
        {
            var keys = new List<string>(_pools.Keys);
            for (int i = 0; i < keys.Count; i++)
            {
                ClearPool(keys[i]);
            }
            _pools.Clear();
            _instanceToLocation.Clear();
        }

        protected override void OnRelease()
        {
            ClearAll();
            if (_rootTransform != null)
            {
                Object.Destroy(_rootTransform.gameObject);
                _rootTransform = null;
            }
        }

        private async UniTask<PrefabPool> GetOrCreatePoolAsync(string location, int maxCapacity, CancellationToken cancellationToken)
        {
            if (_pools.TryGetValue(location, out var existing))
            {
                return existing;
            }

            var prefab = await GameModule.Resource.LoadAssetAsync<GameObject>(location, cancellationToken);
            if (prefab == null)
            {
                Log.Error($"[ObjectPool] 加载预制体失败: {location}");
                return null;
            }

            // 防止并发加载时重复创建池
            if (_pools.TryGetValue(location, out existing))
            {
                GameModule.Resource.UnloadAsset(prefab);
                return existing;
            }

            var groupObj = new GameObject($"Pool_{location}");
            groupObj.transform.SetParent(_rootTransform, false);

            var pool = new PrefabPool
            {
                Location = location,
                PrefabAsset = prefab,
                PoolRoot = groupObj.transform,
                MaxCapacity = Mathf.Max(1, maxCapacity)
            };
            _pools[location] = pool;
            return pool;
        }
    }
}
