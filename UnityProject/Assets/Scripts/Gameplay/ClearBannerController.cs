using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace HexBubble
{
    public class ClearBannerController : MonoBehaviour
    {
        public static ClearBannerController Instance { get; private set; }

        [Header("UI 引用")]
        [SerializeField] private Image bannerImage;
        [SerializeField] private CanvasGroup canvasGroup;

        [Tooltip("可选：渲染球阵的 3D/2D 主摄像机。留空会自动使用 Camera.main")]
        [SerializeField] private Camera worldCamera;

        [Header("三档评价素材")]
        [SerializeField] private Sprite goodSprite;
        [SerializeField] private Sprite amazingSprite;
        [SerializeField] private Sprite unbelievableSprite;

        [Header("触发阈值（同色消除 + 悬空掉落总数）")]
        [SerializeField, Min(3)] private int goodThreshold = 6;
        [SerializeField, Min(4)] private int amazingThreshold = 11;
        [SerializeField, Min(5)] private int unbelievableThreshold = 20;

        [Header("位置与边界保护")]
        [Tooltip("没有传入世界坐标时使用的默认位置")]
        [SerializeField] private Vector2 baseAnchoredPos = new Vector2(0f, 160f);

        [Tooltip("在碰撞位置基础上的额外 UI 偏移")]
        [SerializeField] private Vector2 worldPosOffset = Vector2.zero;

        [Tooltip("是否限制在 Canvas 内部，防止靠边消除时文字被截断")]
        [SerializeField] private bool clampToCanvas = true;

        [Tooltip("钳制时距离屏幕边缘保留的安全边距")]
        [SerializeField] private Vector2 edgePadding = new Vector2(20f, 20f);

        [Header("动画参数")]
        [SerializeField, Min(0.05f)] private float popDuration = 0.22f;
        [SerializeField, Min(0.1f)] private float holdDuration = 0.55f;
        [SerializeField, Min(0.05f)] private float fadeOutDuration = 0.28f;
        [SerializeField] private float floatUpDistance = 45f;

        private RectTransform rectTransform;
        private RectTransform parentRect;
        private Canvas parentCanvas;
        private Coroutine playRoutine;

        private void Awake()
        {
            Instance = this;
            rectTransform = transform as RectTransform;
            parentRect = rectTransform != null ? rectTransform.parent as RectTransform : null;
            parentCanvas = GetComponentInParent<Canvas>();

            if (bannerImage == null) bannerImage = GetComponent<Image>();
            if (canvasGroup == null) canvasGroup = GetComponent<CanvasGroup>();
            if (worldCamera == null) worldCamera = Camera.main;

            HideImmediate();
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        /// <summary>
        /// 根据本次消除总球数（同色消除 + 悬空掉落）在碰撞世界坐标处播放对应评价。
        /// </summary>
        public void TryShow(int totalClearedCount, Vector3? worldPosition = null)
        {
            Sprite targetSprite = null;
            float peakScale = 1.12f;
            float maxTiltDeg = 0f;
            float extraHold = 0f;

            if (totalClearedCount >= unbelievableThreshold && unbelievableSprite != null)
            {
                targetSprite = unbelievableSprite;
                peakScale = 1.30f;
                maxTiltDeg = 6f;
                extraHold = 0.20f;
            }
            else if (totalClearedCount >= amazingThreshold && amazingSprite != null)
            {
                targetSprite = amazingSprite;
                peakScale = 1.22f;
                maxTiltDeg = 4f;
                extraHold = 0.08f;
            }
            else if (totalClearedCount >= goodThreshold && goodSprite != null)
            {
                targetSprite = goodSprite;
                peakScale = 1.12f;
                maxTiltDeg = 2f;
                extraHold = 0f;
            }

            if (targetSprite == null || rectTransform == null)
                return;

            Vector2 startAnchoredPos = worldPosition.HasValue
                ? WorldToAnchoredPosition(worldPosition.Value)
                : baseAnchoredPos;

            if (playRoutine != null)
                StopCoroutine(playRoutine);

            playRoutine = StartCoroutine(
                PlayRoutine(targetSprite, startAnchoredPos, peakScale, maxTiltDeg, holdDuration + extraHold)
            );
        }

        private Vector2 WorldToAnchoredPosition(Vector3 worldPos)
        {
            if (parentRect == null)
                return baseAnchoredPos;

            Camera cam = worldCamera != null ? worldCamera : Camera.main;
            if (cam == null)
                return baseAnchoredPos;

            Vector3 screenPos = cam.WorldToScreenPoint(worldPos);

            Camera uiCam = null;
            if (parentCanvas != null && parentCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            {
                uiCam = parentCanvas.worldCamera != null ? parentCanvas.worldCamera : cam;
            }

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    parentRect,
                    screenPos,
                    uiCam,
                    out Vector2 localPoint))
            {
                return baseAnchoredPos;
            }

            localPoint += worldPosOffset;

            if (clampToCanvas)
            {
                Vector2 size = rectTransform.rect.size;
                float halfW = (size.x * 0.5f) + edgePadding.x;
                float halfH = (size.y * 0.5f) + edgePadding.y;

                Rect r = parentRect.rect;
                float minX = r.xMin + halfW;
                float maxX = r.xMax - halfW;
                float minY = r.yMin + halfH;
                float maxY = r.yMax - halfH;

                localPoint.x = minX <= maxX ? Mathf.Clamp(localPoint.x, minX, maxX) : r.center.x;
                localPoint.y = minY <= maxY ? Mathf.Clamp(localPoint.y, minY, maxY) : r.center.y;
            }

            return localPoint;
        }

        private IEnumerator PlayRoutine(
            Sprite sprite,
            Vector2 startAnchoredPos,
            float peakScale,
            float maxTiltDeg,
            float hold)
        {
            bannerImage.sprite = sprite;
            // 如需按图片原始像素显示，可取消下面注释；默认使用 RectTransform 设置的 Width/Height
            // bannerImage.SetNativeSize();
            bannerImage.enabled = true;

            canvasGroup.alpha = 1f;
            rectTransform.anchoredPosition = startAnchoredPos;
            rectTransform.localRotation = Quaternion.identity;

            // 1. 弹性弹出
            float t = 0f;
            while (t < popDuration)
            {
                t += Time.unscaledDeltaTime;
                float p = Mathf.Clamp01(t / popDuration);

                float scale = p < 0.65f
                    ? Mathf.Lerp(0.2f, peakScale, Mathf.SmoothStep(0f, 1f, p / 0.65f))
                    : Mathf.Lerp(peakScale, 1.0f, (p - 0.65f) / 0.35f);

                float tilt = Mathf.Sin(p * Mathf.PI * 2f) * maxTiltDeg * (1f - p);

                rectTransform.localScale = Vector3.one * scale;
                rectTransform.localRotation = Quaternion.Euler(0f, 0f, tilt);
                yield return null;
            }

            rectTransform.localScale = Vector3.one;
            rectTransform.localRotation = Quaternion.identity;

            // 2. 停留
            yield return new WaitForSecondsRealtime(hold);

            // 3. 从碰撞点位置向上飘并淡出
            t = 0f;
            while (t < fadeOutDuration)
            {
                t += Time.unscaledDeltaTime;
                float p = Mathf.Clamp01(t / fadeOutDuration);
                canvasGroup.alpha = 1f - p;
                rectTransform.anchoredPosition = startAnchoredPos + Vector2.up * (floatUpDistance * p);
                yield return null;
            }

            HideImmediate();
            playRoutine = null;
        }

        public void HideImmediate()
        {
            if (canvasGroup != null) canvasGroup.alpha = 0f;
            if (bannerImage != null) bannerImage.enabled = false;
            if (rectTransform != null)
            {
                rectTransform.localScale = Vector3.one;
                rectTransform.localRotation = Quaternion.identity;
                rectTransform.anchoredPosition = baseAnchoredPos;
            }
        }
    }
}