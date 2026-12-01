using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SimpleFramework
{
    public enum ButtonSoundType
    {
        Down,
        Up,
        Click,
        Enter,
        Exit,
        Drag
    }

    [Serializable]
    public class ButtonSoundCell
    {
        public ButtonSoundType SoundType = ButtonSoundType.Click;
        public string SoundLocation = "ui_click";
    }

    /// <summary>
    /// 增强型 UGUI 按钮（支持 UI 音效绑定、长按、双击、拖拽回调与多指过滤）。
    /// </summary>
    public class UIButtonSuper : Button, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public List<ButtonSoundCell> ButtonSounds = new List<ButtonSoundCell>();
        [Tooltip("是否允许普通点击")] public bool CanClick = true;
        [Tooltip("是否开启双击判定")] public bool CanDoubleClick = false;
        [Tooltip("双击判定最大间隔（秒）")] public float DoubleClickInterval = 0.15f;
        public ButtonClickedEvent OnDoubleClick = new ButtonClickedEvent();

        [Tooltip("是否开启长按判定")] public bool CanLongPress = false;
        [Tooltip("长按是否仅触发一次")] public bool ResponseOnceByPress = true;
        [Tooltip("长按触发阈值（秒）")] public float LongPressDuration = 0.6f;
        public ButtonClickedEvent OnLongPress = new ButtonClickedEvent();

        public event Action<PointerEventData> OnBeginDragEvent;
        public event Action<PointerEventData> OnDragEvent;
        public event Action<PointerEventData> OnEndDragEvent;

        private bool _isDown;
        private bool _isPressTriggered;
        private float _downElapsed;
        private int _fingerId = int.MinValue;
        private int _clickCount;
        private float _clickElapsed;

        public bool IsDown => _isDown;
        public bool IsDragging => _fingerId != int.MinValue;

        private void Update()
        {
            if (_isDown && CanLongPress)
            {
                if (!(ResponseOnceByPress && _isPressTriggered))
                {
                    _downElapsed += GameTime.unscaledDeltaTime;
                    if (_downElapsed >= LongPressDuration)
                    {
                        _isPressTriggered = true;
                        OnLongPress?.Invoke();
                    }
                }
            }

            if (_clickCount >= 1)
            {
                if (!CanLongPress && !CanDoubleClick)
                {
                    if (CanClick) onClick?.Invoke();
                    _clickCount = 0;
                }
                else
                {
                    _clickElapsed += GameTime.unscaledDeltaTime;
                    if (_clickElapsed >= DoubleClickInterval)
                    {
                        if (_clickCount >= 2 && CanDoubleClick)
                        {
                            OnDoubleClick?.Invoke();
                        }
                        else if (CanClick)
                        {
                            onClick?.Invoke();
                        }
                        _clickCount = 0;
                        _clickElapsed = 0f;
                    }
                }
            }
        }

        private void PlaySound(ButtonSoundType soundType)
        {
            for (int i = 0; i < ButtonSounds.Count; i++)
            {
                var cell = ButtonSounds[i];
                if (cell != null && cell.SoundType == soundType && !string.IsNullOrEmpty(cell.SoundLocation))
                {
                    GameModule.Audio.PlayUISound(cell.SoundLocation);
                    break;
                }
            }
        }

        public override void OnPointerEnter(PointerEventData eventData)
        {
            base.OnPointerEnter(eventData);
            PlaySound(ButtonSoundType.Enter);
        }

        public override void OnPointerDown(PointerEventData eventData)
        {
            base.OnPointerDown(eventData);
            if (!interactable || eventData.pointerId < -1 || IsDragging) return;
            _fingerId = eventData.pointerId;
            _isDown = true;
            _isPressTriggered = false;
            _downElapsed = 0f;
            PlaySound(ButtonSoundType.Down);
        }

        public override void OnPointerUp(PointerEventData eventData)
        {
            base.OnPointerUp(eventData);
            if (_fingerId != eventData.pointerId) return;
            _fingerId = int.MinValue;
            _isDown = false;
            PlaySound(ButtonSoundType.Up);
        }

        public override void OnPointerExit(PointerEventData eventData)
        {
            base.OnPointerExit(eventData);
            if (_fingerId != eventData.pointerId) return;
            _isPressTriggered = false;
            PlaySound(ButtonSoundType.Exit);
        }

        public override void OnPointerClick(PointerEventData eventData)
        {
            if (!interactable) return;
            if (!_isPressTriggered)
            {
                _clickCount++;
            }
            else
            {
                _isPressTriggered = false;
            }
            PlaySound(ButtonSoundType.Click);
        }

        public void OnBeginDrag(PointerEventData eventData) => OnBeginDragEvent?.Invoke(eventData);

        public void OnDrag(PointerEventData eventData)
        {
            PlaySound(ButtonSoundType.Drag);
            OnDragEvent?.Invoke(eventData);
        }

        public void OnEndDrag(PointerEventData eventData) => OnEndDragEvent?.Invoke(eventData);
    }
}
