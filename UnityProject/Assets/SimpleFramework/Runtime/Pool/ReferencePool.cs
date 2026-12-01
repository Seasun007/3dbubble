using System;
using System.Collections.Generic;

namespace SimpleFramework
{
    public interface IReference
    {
        void Clear();
    }

    /// <summary>
    /// 轻量纯 C# 对象引用池（兼容原 MemoryPool 用法，零 GC 复用短生命周期对象）。
    /// </summary>
    public static class ReferencePool
    {
        private static readonly Dictionary<Type, Stack<object>> _pools = new Dictionary<Type, Stack<object>>(32);
        public static int MaxCapacityPerType = 256;

        public static T Acquire<T>() where T : class, new()
        {
            var type = typeof(T);
            lock (_pools)
            {
                if (_pools.TryGetValue(type, out var stack) && stack.Count > 0)
                {
                    return (T)stack.Pop();
                }
            }
            return new T();
        }

        public static void Release<T>(T item) where T : class
        {
            if (item == null) return;
            if (item is IReference refItem)
            {
                refItem.Clear();
            }

            var type = typeof(T);
            lock (_pools)
            {
                if (!_pools.TryGetValue(type, out var stack))
                {
                    stack = new Stack<object>(16);
                    _pools[type] = stack;
                }
                if (stack.Count < MaxCapacityPerType)
                {
                    stack.Push(item);
                }
            }
        }

        public static void ClearAll()
        {
            lock (_pools)
            {
                foreach (var stack in _pools.Values) stack.Clear();
                _pools.Clear();
            }
        }
    }
}
