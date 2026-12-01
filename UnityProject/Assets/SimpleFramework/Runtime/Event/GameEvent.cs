using System;
using System.Collections.Generic;

namespace SimpleFramework
{
    /// <summary>
    /// 零 GC 事件总线：同时支持整型/字符串事件 ID 与强类型 struct 事件，配合 EventGroup 实现 UI 生命周期自动解绑。
    /// </summary>
    public static class GameEvent
    {
        private interface IEventSlot
        {
            void Clear();
        }

        private sealed class DelegateSlot<TDelegate> : IEventSlot where TDelegate : Delegate
        {
            private readonly List<TDelegate> _listeners = new List<TDelegate>(4);

            public void Add(TDelegate handler)
            {
                if (handler != null && !_listeners.Contains(handler))
                {
                    _listeners.Add(handler);
                }
            }

            public void Remove(TDelegate handler)
            {
                if (handler != null)
                {
                    _listeners.Remove(handler);
                }
            }

            public IReadOnlyList<TDelegate> Listeners => _listeners;
            public int Count => _listeners.Count;

            public void Clear() => _listeners.Clear();
        }

        private static readonly Dictionary<int, IEventSlot> _idSlots = new Dictionary<int, IEventSlot>(128);
        private static readonly Dictionary<Type, IEventSlot> _structSlots = new Dictionary<Type, IEventSlot>(64);
        private static readonly Dictionary<string, int> _stringHashCache = new Dictionary<string, int>(128, StringComparer.Ordinal);
        private static int _nextStringId = -1_000_000;

        /// <summary>
        /// 将字符串事件名映射为稳定无碰撞的内部整型 ID（会话内缓存，零后续开销）。
        /// </summary>
        public static int StringToHash(string eventName)
        {
            if (string.IsNullOrEmpty(eventName)) return 0;
            if (!_stringHashCache.TryGetValue(eventName, out int id))
            {
                id = _nextStringId--;
                _stringHashCache.Add(eventName, id);
            }
            return id;
        }

        #region Int / String ID 事件注册与派发

        public static void AddEventListener(int eventId, Action handler) => GetOrCreateIdSlot<Action>(eventId)?.Add(handler);
        public static void AddEventListener<T1>(int eventId, Action<T1> handler) => GetOrCreateIdSlot<Action<T1>>(eventId)?.Add(handler);
        public static void AddEventListener<T1, T2>(int eventId, Action<T1, T2> handler) => GetOrCreateIdSlot<Action<T1, T2>>(eventId)?.Add(handler);
        public static void AddEventListener<T1, T2, T3>(int eventId, Action<T1, T2, T3> handler) => GetOrCreateIdSlot<Action<T1, T2, T3>>(eventId)?.Add(handler);

        public static void AddEventListener(string eventName, Action handler) => AddEventListener(StringToHash(eventName), handler);
        public static void AddEventListener<T1>(string eventName, Action<T1> handler) => AddEventListener(StringToHash(eventName), handler);
        public static void AddEventListener<T1, T2>(string eventName, Action<T1, T2> handler) => AddEventListener(StringToHash(eventName), handler);
        public static void AddEventListener<T1, T2, T3>(string eventName, Action<T1, T2, T3> handler) => AddEventListener(StringToHash(eventName), handler);

        public static void RemoveEventListener(int eventId, Action handler) => GetIdSlot<Action>(eventId)?.Remove(handler);
        public static void RemoveEventListener<T1>(int eventId, Action<T1> handler) => GetIdSlot<Action<T1>>(eventId)?.Remove(handler);
        public static void RemoveEventListener<T1, T2>(int eventId, Action<T1, T2> handler) => GetIdSlot<Action<T1, T2>>(eventId)?.Remove(handler);
        public static void RemoveEventListener<T1, T2, T3>(int eventId, Action<T1, T2, T3> handler) => GetIdSlot<Action<T1, T2, T3>>(eventId)?.Remove(handler);

        public static void RemoveEventListener(string eventName, Action handler) => RemoveEventListener(StringToHash(eventName), handler);
        public static void RemoveEventListener<T1>(string eventName, Action<T1> handler) => RemoveEventListener(StringToHash(eventName), handler);
        public static void RemoveEventListener<T1, T2>(string eventName, Action<T1, T2> handler) => RemoveEventListener(StringToHash(eventName), handler);
        public static void RemoveEventListener<T1, T2, T3>(string eventName, Action<T1, T2, T3> handler) => RemoveEventListener(StringToHash(eventName), handler);

        public static void Send(int eventId)
        {
            var slot = GetIdSlot<Action>(eventId);
            if (slot == null || slot.Count == 0) return;
            for (int i = slot.Count - 1; i >= 0; i--)
            {
                if (i < slot.Count)
                {
                    try { slot.Listeners[i]?.Invoke(); }
                    catch (Exception e) { Log.Error($"[GameEvent] Send({eventId}) error: {e}"); }
                }
            }
        }

        public static void Send<T1>(int eventId, T1 arg1)
        {
            var slot = GetIdSlot<Action<T1>>(eventId);
            if (slot == null || slot.Count == 0) return;
            for (int i = slot.Count - 1; i >= 0; i--)
            {
                if (i < slot.Count)
                {
                    try { slot.Listeners[i]?.Invoke(arg1); }
                    catch (Exception e) { Log.Error($"[GameEvent] Send({eventId}) error: {e}"); }
                }
            }
        }

        public static void Send<T1, T2>(int eventId, T1 arg1, T2 arg2)
        {
            var slot = GetIdSlot<Action<T1, T2>>(eventId);
            if (slot == null || slot.Count == 0) return;
            for (int i = slot.Count - 1; i >= 0; i--)
            {
                if (i < slot.Count)
                {
                    try { slot.Listeners[i]?.Invoke(arg1, arg2); }
                    catch (Exception e) { Log.Error($"[GameEvent] Send({eventId}) error: {e}"); }
                }
            }
        }

        public static void Send<T1, T2, T3>(int eventId, T1 arg1, T2 arg2, T3 arg3)
        {
            var slot = GetIdSlot<Action<T1, T2, T3>>(eventId);
            if (slot == null || slot.Count == 0) return;
            for (int i = slot.Count - 1; i >= 0; i--)
            {
                if (i < slot.Count)
                {
                    try { slot.Listeners[i]?.Invoke(arg1, arg2, arg3); }
                    catch (Exception e) { Log.Error($"[GameEvent] Send({eventId}) error: {e}"); }
                }
            }
        }

        public static void Send(string eventName) => Send(StringToHash(eventName));
        public static void Send<T1>(string eventName, T1 arg1) => Send(StringToHash(eventName), arg1);
        public static void Send<T1, T2>(string eventName, T1 arg1, T2 arg2) => Send(StringToHash(eventName), arg1, arg2);
        public static void Send<T1, T2, T3>(string eventName, T1 arg1, T2 arg2, T3 arg3) => Send(StringToHash(eventName), arg1, arg2, arg3);

        #endregion

        #region 强类型零装箱结构体事件 (Subscribe / Publish)

        public static void Subscribe<TEvent>(Action<TEvent> handler) where TEvent : struct
        {
            var type = typeof(TEvent);
            if (!_structSlots.TryGetValue(type, out var raw))
            {
                var created = new DelegateSlot<Action<TEvent>>();
                _structSlots[type] = created;
                raw = created;
            }
            ((DelegateSlot<Action<TEvent>>)raw).Add(handler);
        }

        public static void Unsubscribe<TEvent>(Action<TEvent> handler) where TEvent : struct
        {
            if (_structSlots.TryGetValue(typeof(TEvent), out var raw) && raw is DelegateSlot<Action<TEvent>> slot)
            {
                slot.Remove(handler);
            }
        }

        public static void Publish<TEvent>(TEvent evt = default) where TEvent : struct
        {
            if (!_structSlots.TryGetValue(typeof(TEvent), out var raw) || raw is not DelegateSlot<Action<TEvent>> slot || slot.Count == 0)
            {
                return;
            }
            for (int i = slot.Count - 1; i >= 0; i--)
            {
                if (i < slot.Count)
                {
                    try { slot.Listeners[i]?.Invoke(evt); }
                    catch (Exception e) { Log.Error($"[GameEvent] Publish<{typeof(TEvent).Name}> error: {e}"); }
                }
            }
        }

        #endregion

        public static void ClearAll()
        {
            foreach (var slot in _idSlots.Values) slot.Clear();
            _idSlots.Clear();
            foreach (var slot in _structSlots.Values) slot.Clear();
            _structSlots.Clear();
        }

        private static DelegateSlot<TDelegate> GetOrCreateIdSlot<TDelegate>(int eventId) where TDelegate : Delegate
        {
            if (!_idSlots.TryGetValue(eventId, out var raw))
            {
                var created = new DelegateSlot<TDelegate>();
                _idSlots[eventId] = created;
                return created;
            }
            if (raw is DelegateSlot<TDelegate> typed)
            {
                return typed;
            }
            Log.Error($"[GameEvent] EventId {eventId} 签名冲突：已注册 {raw.GetType().Name}，但尝试注册 {typeof(TDelegate).Name}");
            return null;
        }

        private static DelegateSlot<TDelegate> GetIdSlot<TDelegate>(int eventId) where TDelegate : Delegate
        {
            if (_idSlots.TryGetValue(eventId, out var raw))
            {
                if (raw is DelegateSlot<TDelegate> typed) return typed;
                Log.Error($"[GameEvent] EventId {eventId} 签名不匹配：实际为 {raw.GetType().Name}，调用为 {typeof(TDelegate).Name}");
            }
            return null;
        }
    }

    /// <summary>
    /// 事件托管组：绑定在 UIWindow / UIWidget 上，界面关闭时一键注销该组内所有监听，杜绝事件泄漏。
    /// </summary>
    public sealed class EventGroup
    {
        private readonly List<Action> _unbindActions = new List<Action>(8);

        public void AddListener(int eventId, Action handler)
        {
            GameEvent.AddEventListener(eventId, handler);
            _unbindActions.Add(() => GameEvent.RemoveEventListener(eventId, handler));
        }

        public void AddListener<T1>(int eventId, Action<T1> handler)
        {
            GameEvent.AddEventListener(eventId, handler);
            _unbindActions.Add(() => GameEvent.RemoveEventListener(eventId, handler));
        }

        public void AddListener<T1, T2>(int eventId, Action<T1, T2> handler)
        {
            GameEvent.AddEventListener(eventId, handler);
            _unbindActions.Add(() => GameEvent.RemoveEventListener(eventId, handler));
        }

        public void AddListener<T1, T2, T3>(int eventId, Action<T1, T2, T3> handler)
        {
            GameEvent.AddEventListener(eventId, handler);
            _unbindActions.Add(() => GameEvent.RemoveEventListener(eventId, handler));
        }

        public void AddListener(string eventName, Action handler) => AddListener(GameEvent.StringToHash(eventName), handler);
        public void AddListener<T1>(string eventName, Action<T1> handler) => AddListener(GameEvent.StringToHash(eventName), handler);
        public void AddListener<T1, T2>(string eventName, Action<T1, T2> handler) => AddListener(GameEvent.StringToHash(eventName), handler);
        public void AddListener<T1, T2, T3>(string eventName, Action<T1, T2, T3> handler) => AddListener(GameEvent.StringToHash(eventName), handler);

        public void Subscribe<TEvent>(Action<TEvent> handler) where TEvent : struct
        {
            GameEvent.Subscribe(handler);
            _unbindActions.Add(() => GameEvent.Unsubscribe(handler));
        }

        public void Clear()
        {
            for (int i = _unbindActions.Count - 1; i >= 0; i--)
            {
                _unbindActions[i]?.Invoke();
            }
            _unbindActions.Clear();
        }
    }
}
