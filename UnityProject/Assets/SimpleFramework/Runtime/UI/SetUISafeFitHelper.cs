using UnityEngine;
using UnityEngine.UI;
#if UNITY_WEIXIN && !UNITY_EDITOR
using WeChatWASM;
#endif

namespace SimpleFramework
{
    /// <summary>
    /// 移动设备与微信/抖音小游戏右上角胶囊体 & 异形屏安全区适配助手。
    /// </summary>
    public sealed class SetUISafeFitHelper
    {
        public bool TopSafeFit { get; set; }
        public float ExtraTopSpacing { get; set; }
        public bool BottomSafeFit { get; set; }
        public float ExtraBottomSpacing { get; set; }

        private readonly RectTransform _targetRect;

        public SetUISafeFitHelper(RectTransform fitRect, bool topSafeFit = true, float extraTopSpacing = 0f, bool bottomSafeFit = true, float extraBottomSpacing = 0f)
        {
            _targetRect = fitRect;
            TopSafeFit = topSafeFit;
            ExtraTopSpacing = extraTopSpacing;
            BottomSafeFit = bottomSafeFit;
            ExtraBottomSpacing = extraBottomSpacing;
        }

        public void ApplySafeFit()
        {
            if (_targetRect == null || Screen.height <= 0 || Screen.width <= 0) return;

            var scaler = _targetRect.GetComponentInParent<CanvasScaler>();
            float scaleY = scaler != null ? scaler.referenceResolution.y / Screen.height : 1f;

            float topInsetPx = 0f;
            float bottomInsetPx = 0f;

#if UNITY_WEIXIN && !UNITY_EDITOR
            // 微信小游戏优先结合胶囊按钮底部高度计算顶部避让区，防止顶栏 UI 与右上角胶囊重叠
            try
            {
                var sysInfo = WX.GetWindowInfo();
                if (sysInfo != null && sysInfo.safeArea != null && sysInfo.screenHeight > 0)
                {
                    double ratio = Screen.height / sysInfo.screenHeight;
                    topInsetPx = (float)(sysInfo.safeArea.top * ratio);
                    bottomInsetPx = (float)((sysInfo.screenHeight - sysInfo.safeArea.bottom) * ratio);
                }
                var menuRect = WX.GetMenuButtonBoundingClientRect();
                if (menuRect != null && sysInfo != null && sysInfo.screenHeight > 0)
                {
                    double ratio = Screen.height / sysInfo.screenHeight;
                    float capsuleBottomPx = (float)(menuRect.bottom * ratio);
                    if (capsuleBottomPx > topInsetPx) topInsetPx = capsuleBottomPx;
                }
            }
            catch
            {
                Rect safe = Screen.safeArea;
                topInsetPx = Mathf.Max(0f, Screen.height - safe.yMax);
                bottomInsetPx = Mathf.Max(0f, safe.yMin);
            }
#else
            Rect safeArea = Screen.safeArea;
            topInsetPx = Mathf.Max(0f, Screen.height - safeArea.yMax);
            bottomInsetPx = Mathf.Max(0f, safeArea.yMin);
#endif

            Vector2 offsetMax = _targetRect.offsetMax;
            Vector2 offsetMin = _targetRect.offsetMin;

            if (TopSafeFit)
            {
                float topCanvasOffset = topInsetPx * scaleY + ExtraTopSpacing;
                offsetMax.y = -Mathf.Max(0f, topCanvasOffset);
            }

            if (BottomSafeFit)
            {
                float bottomCanvasOffset = bottomInsetPx * scaleY + ExtraBottomSpacing;
                offsetMin.y = Mathf.Max(0f, bottomCanvasOffset);
            }

            _targetRect.offsetMax = offsetMax;
            _targetRect.offsetMin = offsetMin;
        }
    }
}
