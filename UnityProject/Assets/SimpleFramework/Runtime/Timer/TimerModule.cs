using System;
using System.Collections.Generic;

namespace SimpleFramework
{
    public delegate void TimerHandler(object[] args);

    /// <summary>
    /// 轻量无 GC 计时器模块（支持单次/循环、受/不受 TimeScale 影响）。
    /// </summary>
    public sealed class TimerModule : Singleton<TimerModule>, IUpdate
    {
        private sealed class TimerNode : IReference
        {
            public int Id;
            public float Interval;
            public float Remaining;
            public bool IsLoop;
            public bool IsUnscaled;
            public bool IsRemoved;
            public Action SimpleCallback;
            public TimerHandler ArgsCallback;
            public object[] Args;

            public void Clear()
            {
                Id = 0;
                Interval = 0f;
                Remaining = 0f;
                IsLoop = false;
                IsUnscaled = false;
                IsRemoved = false;
                SimpleCallback = null;
                ArgsCallback = null;
                Args = null;
            }
        }

        private readonly List<TimerNode> _activeTimers = new List<TimerNode>(32);
        private readonly Dictionary<int, TimerNode> _timerMap = new Dictionary<int, TimerNode>(32);
        private int _nextTimerId = 1;

        public int AddTimer(Action callback, float time, bool isLoop = false, bool isUnscaled = false)
        {
            if (callback == null) return 0;
            var node = ReferencePool.Acquire<TimerNode>();
            node.Id = _nextTimerId++;
            node.Interval = Math.Max(0.0001f, time);
            node.Remaining = node.Interval;
            node.IsLoop = isLoop;
            node.IsUnscaled = isUnscaled;
            node.SimpleCallback = callback;

            _activeTimers.Add(node);
            _timerMap[node.Id] = node;
            return node.Id;
        }

        public int AddTimer(TimerHandler callback, float time, bool isLoop = false, bool isUnscaled = false, params object[] args)
        {
            if (callback == null) return 0;
            var node = ReferencePool.Acquire<TimerNode>();
            node.Id = _nextTimerId++;
            node.Interval = Math.Max(0.0001f, time);
            node.Remaining = node.Interval;
            node.IsLoop = isLoop;
            node.IsUnscaled = isUnscaled;
            node.ArgsCallback = callback;
            node.Args = args;

            _activeTimers.Add(node);
            _timerMap[node.Id] = node;
            return node.Id;
        }

        public int AddLoopTimer(Action callback, float interval, bool isUnscaled = false)
        {
            return AddTimer(callback, interval, true, isUnscaled);
        }

        public void RemoveTimer(int timerId)
        {
            if (timerId <= 0) return;
            if (_timerMap.TryGetValue(timerId, out var node))
            {
                node.IsRemoved = true;
                _timerMap.Remove(timerId);
            }
        }

        public void RemoveTimer(ref int timerId)
        {
            if (timerId <= 0) return;
            RemoveTimer(timerId);
            timerId = 0;
        }

        public bool Exists(int timerId)
        {
            return timerId > 0 && _timerMap.TryGetValue(timerId, out var node) && !node.IsRemoved;
        }

        public void ResetTimer(int timerId)
        {
            if (_timerMap.TryGetValue(timerId, out var node) && !node.IsRemoved)
            {
                node.Remaining = node.Interval;
            }
        }

        public void OnUpdate()
        {
            if (_activeTimers.Count == 0) return;

            float dt = GameTime.deltaTime;
            float unscaledDt = GameTime.unscaledDeltaTime;

            for (int i = _activeTimers.Count - 1; i >= 0; i--)
            {
                var node = _activeTimers[i];
                if (node.IsRemoved)
                {
                    RemoveAtSwapBack(i, node);
                    continue;
                }

                node.Remaining -= node.IsUnscaled ? unscaledDt : dt;
                if (node.Remaining > 0f) continue;

                try
                {
                    if (node.SimpleCallback != null) node.SimpleCallback.Invoke();
                    else node.ArgsCallback?.Invoke(node.Args);
                }
                catch (Exception e)
                {
                    Log.Error($"[TimerModule] Timer({node.Id}) callback exception: {e}");
                }

                if (node.IsRemoved || !node.IsLoop)
                {
                    _timerMap.Remove(node.Id);
                    RemoveAtSwapBack(i, node);
                }
                else
                {
                    node.Remaining += node.Interval;
                    if (node.Remaining <= 0f) node.Remaining = node.Interval;
                }
            }
        }

        public void ClearAll()
        {
            for (int i = 0; i < _activeTimers.Count; i++)
            {
                ReferencePool.Release(_activeTimers[i]);
            }
            _activeTimers.Clear();
            _timerMap.Clear();
        }

        protected override void OnRelease()
        {
            ClearAll();
        }

        private void RemoveAtSwapBack(int index, TimerNode node)
        {
            int last = _activeTimers.Count - 1;
            if (index != last)
            {
                _activeTimers[index] = _activeTimers[last];
            }
            _activeTimers.RemoveAt(last);
            ReferencePool.Release(node);
        }
    }
}
