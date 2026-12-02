using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace SimpleFramework
{
    /// <summary>
    /// 全局前后台切换强类型事件（通过 GameEvent.Subscribe&lt;AppLifecycleEvent&gt; 监听，适用于离线收益结算与状态暂停）。
    /// </summary>
    public struct AppLifecycleEvent
    {
        public bool IsForeground;
    }

    public interface IUpdate
    {
        void OnUpdate();
    }

    public interface ILateUpdate
    {
        void OnLateUpdate();
    }

    public interface IFixedUpdate
    {
        void OnFixedUpdate();
    }

    /// <summary>
    /// 全局唯一 MonoBehaviour 生命周期与协程宿主驱动器。
    /// </summary>
    public sealed class UpdateDriver : MonoBehaviour
    {
        private readonly List<IUpdate> _updates = new List<IUpdate>(32);
        private readonly List<IUpdate> _pendingAddUpdates = new List<IUpdate>(8);
        private readonly HashSet<IUpdate> _pendingRemoveUpdates = new HashSet<IUpdate>();

        private readonly List<ILateUpdate> _lateUpdates = new List<ILateUpdate>(16);
        private readonly List<IFixedUpdate> _fixedUpdates = new List<IFixedUpdate>(16);

        private bool _isIteratingUpdate;
        private float _savedTimeScale = 1f;
        private bool _isInBackground;
        public bool IsGamePaused { get; private set; }
        public bool IsInBackground => _isInBackground;

        public event Action<bool> OnFocusChanged;
        public event Action<bool> OnPauseChanged;
        public event Action OnApplicationQuitting;

        private void Awake()
        {
            DontDestroyOnLoad(gameObject);
            GameTime.SampleFrame();
            GameTime.SampleFixedFrame();
        }

        private void Update()
        {
            GameTime.SampleFrame();

            if (_pendingRemoveUpdates.Count > 0)
            {
                _updates.RemoveAll(item => _pendingRemoveUpdates.Contains(item));
                _pendingRemoveUpdates.Clear();
            }

            if (_pendingAddUpdates.Count > 0)
            {
                for (int i = 0; i < _pendingAddUpdates.Count; i++)
                {
                    var item = _pendingAddUpdates[i];
                    if (!_updates.Contains(item))
                    {
                        _updates.Add(item);
                    }
                }
                _pendingAddUpdates.Clear();
            }

            _isIteratingUpdate = true;
            for (int i = 0; i < _updates.Count; i++)
            {
                var item = _updates[i];
                if (_pendingRemoveUpdates.Contains(item)) continue;
                try
                {
                    item.OnUpdate();
                }
                catch (Exception e)
                {
                    Log.Error($"[UpdateDriver] OnUpdate exception in {item.GetType().Name}: {e}");
                }
            }
            _isIteratingUpdate = false;
        }

        private void LateUpdate()
        {
            for (int i = _lateUpdates.Count - 1; i >= 0; i--)
            {
                if (i < _lateUpdates.Count)
                {
                    try
                    {
                        _lateUpdates[i].OnLateUpdate();
                    }
                    catch (Exception e)
                    {
                        Log.Error($"[UpdateDriver] OnLateUpdate exception: {e}");
                    }
                }
            }
        }

        private void FixedUpdate()
        {
            GameTime.SampleFixedFrame();
            for (int i = _fixedUpdates.Count - 1; i >= 0; i--)
            {
                if (i < _fixedUpdates.Count)
                {
                    try
                    {
                        _fixedUpdates[i].OnFixedUpdate();
                    }
                    catch (Exception e)
                    {
                        Log.Error($"[UpdateDriver] OnFixedUpdate exception: {e}");
                    }
                }
            }
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            OnFocusChanged?.Invoke(hasFocus);
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            OnPauseChanged?.Invoke(pauseStatus);
            if (pauseStatus)
            {
                NotifyAppBackground();
            }
            else
            {
                NotifyAppForeground();
            }
        }

        private void OnApplicationQuit()
        {
            GameModule.Save.Save();
            OnApplicationQuitting?.Invoke();
        }

        /// <summary>
        /// 统一进入后台处理（去重防抖：自动落盘本地存档并广播 AppLifecycleEvent）。
        /// </summary>
        public void NotifyAppBackground()
        {
            if (_isInBackground) return;
            _isInBackground = true;

            GameModule.Save.Save();
            GameEvent.Publish(new AppLifecycleEvent { IsForeground = false });
        }

        /// <summary>
        /// 统一回到前台处理（广播 AppLifecycleEvent 并自动尝试唤醒被系统中断的音频流）。
        /// </summary>
        public void NotifyAppForeground()
        {
            if (!_isInBackground) return;
            _isInBackground = false;

            GameEvent.Publish(new AppLifecycleEvent { IsForeground = true });
            if (!IsGamePaused)
            {
                GameModule.Audio.RecoverAudioAfterInterruption();
            }
        }

        public void AddUpdateListener(IUpdate listener)
        {
            if (listener == null) return;
            _pendingRemoveUpdates.Remove(listener);
            if (_isIteratingUpdate)
            {
                if (!_pendingAddUpdates.Contains(listener) && !_updates.Contains(listener))
                {
                    _pendingAddUpdates.Add(listener);
                }
            }
            else if (!_updates.Contains(listener))
            {
                _updates.Add(listener);
            }
        }

        public void RemoveUpdateListener(IUpdate listener)
        {
            if (listener == null) return;
            _pendingAddUpdates.Remove(listener);
            if (_isIteratingUpdate)
            {
                _pendingRemoveUpdates.Add(listener);
            }
            else
            {
                _updates.Remove(listener);
            }
        }

        public void AddLateUpdateListener(ILateUpdate listener)
        {
            if (listener != null && !_lateUpdates.Contains(listener))
            {
                _lateUpdates.Add(listener);
            }
        }

        public void RemoveLateUpdateListener(ILateUpdate listener)
        {
            if (listener != null)
            {
                _lateUpdates.Remove(listener);
            }
        }

        public void AddFixedUpdateListener(IFixedUpdate listener)
        {
            if (listener != null && !_fixedUpdates.Contains(listener))
            {
                _fixedUpdates.Add(listener);
            }
        }

        public void RemoveFixedUpdateListener(IFixedUpdate listener)
        {
            if (listener != null)
            {
                _fixedUpdates.Remove(listener);
            }
        }

        public void PauseGame()
        {
            if (IsGamePaused) return;
            IsGamePaused = true;
            _savedTimeScale = Time.timeScale > 0f ? Time.timeScale : 1f;
            Time.timeScale = 0f;
            AudioListener.pause = true;
        }

        public void ResumeGame()
        {
            if (!IsGamePaused) return;
            IsGamePaused = false;
            Time.timeScale = _savedTimeScale > 0f ? _savedTimeScale : 1f;
            AudioListener.pause = false;
            GameModule.Audio.RecoverAudioAfterInterruption();
        }

        public Coroutine RunCoroutine(IEnumerator routine)
        {
            return routine != null ? StartCoroutine(routine) : null;
        }

        public void CancelCoroutine(Coroutine coroutine)
        {
            if (coroutine != null) StopCoroutine(coroutine);
        }

        internal void ClearAllListeners()
        {
            _updates.Clear();
            _pendingAddUpdates.Clear();
            _pendingRemoveUpdates.Clear();
            _lateUpdates.Clear();
            _fixedUpdates.Clear();
        }
    }
}
