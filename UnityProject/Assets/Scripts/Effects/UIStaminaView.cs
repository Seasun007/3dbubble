using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using HexBubble;
using UnityEngine;
using UnityEngine.UI;

namespace GameLogic
{
    /// <summary>
    /// 体力条显示与「使用体力 / 补充体力 / 体力不足」动画控制器。
    ///
    /// 挂载位置：Assets/AssetRaw/UI/GameMainUI.prefab 下的 Tl 节点。
    /// 职责：
    ///   1. 实时驱动心形图标上的体力数字徽章，以及右侧的满体力/倒计时文案（如 5/5 或 01:45）；
    ///   2. 复用现有贴图（tl_1 / tl_2 / js_tl_xh / tl_jian / tishiDi）播放三段式消耗体力动画：
    ///      槽位脉冲 + 碎心「-1」上浮 -> 高光红心沿抛物线带残影飞向目标按钮 -> 命中按钮碎裂吸收 + 按钮 Q 弹；
    ///   3. 播放体力补充反馈动画与体力不足抖动提示条。
    /// </summary>
    [DisallowMultipleComponent]
    public class UIStaminaView : MonoBehaviour
    {
        [Header("UI 节点引用（直接绑定预制体节点）")]
        [SerializeField] private RectTransform barRect;
        [SerializeField] private Image heartIconImage;
        [SerializeField] private Text heartCountText;
        [SerializeField] private Text statusText;

        [Header("现有贴图引用")]
        [Tooltip("常规红心图标（Atlas/Common/tl_1.png）")]
        [SerializeField] private Sprite normalHeartSprite;

        [Tooltip("飞行与补充用的高光大红心（Atlas/Common/tl_2.png）")]
        [SerializeField] private Sprite flyHeartSprite;

        [Tooltip("命中目标按钮瞬间的碎裂红心（Atlas/UIGameover/js_tl_xh.png）")]
        [SerializeField] private Sprite brokenHeartSprite;

        [Tooltip("扣除瞬间上浮的 -1 碎心图标（Atlas/UIGameover/tl_jian.png）")]
        [SerializeField] private Sprite consumeMinusOneSprite;

        [Tooltip("体力不足提示底板（Atlas/Common/tishiDi.png）")]
        [SerializeField] private Sprite toastBgSprite;

        [Header("动画节奏")]
        [SerializeField, Min(0.15f)] private float flyDuration = 0.40f;
        [SerializeField, Min(0.08f)] private float shatterDuration = 0.18f;
        [SerializeField, Min(40f)] private float arcLiftPixels = 135f;

        private Vector2 _barBaseAnchoredPos;
        private Vector3 _heartBaseScale = Vector3.one;
        private bool _cachedBaseTransforms;

        private float _tickAccum;
        private float _shakeTimer;
        private float _heartPunchTimer;
        private float _heartPunchAmp;
        private bool _isPlayingConsumeAnim;

        private readonly List<GameObject> _transientObjects = new List<GameObject>(16);
        private GameObject _activeToastObj;
        private float _toastRemaining;
        private CanvasGroup _toastCanvasGroup;

        /// <summary>当前是否正在播放消耗体力入场动画（供主界面防连点）。</summary>
        public bool IsAnimatingConsume => _isPlayingConsumeAnim;

        private void Awake()
        {
            ResolveReferences();
            CacheBaseTransforms();
        }

        private void OnEnable()
        {
            ResolveReferences();
            CacheBaseTransforms();

            StaminaSystem.StaminaChanged -= OnStaminaChanged;
            StaminaSystem.StaminaChanged += OnStaminaChanged;

            StaminaSystem.Tick();
            RefreshDisplay();
        }

        private void OnDisable()
        {
            StaminaSystem.StaminaChanged -= OnStaminaChanged;
            CleanupTransientObjects();
            RestoreBaseTransforms();
            _isPlayingConsumeAnim = false;
        }

        private void OnDestroy()
        {
            StaminaSystem.StaminaChanged -= OnStaminaChanged;
            CleanupTransientObjects();
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;

            // 每 0.25 秒驱动一次体力倒计时刷新，兼顾精准与低开销
            _tickAccum += dt;
            if (_tickAccum >= 0.25f)
            {
                _tickAccum = 0f;
                StaminaSystem.Tick();
                RefreshDisplay();
            }

            UpdateBarShake(dt);
            UpdateHeartPunch(dt);
            UpdateToast(dt);
        }

        /// <summary>立刻刷新当前体力数字和倒计时显示。</summary>
        public void RefreshDisplay()
        {
            int cur = StaminaSystem.CurrentStamina;

            if (heartCountText != null)
                heartCountText.text = cur.ToString();

            if (statusText != null)
                statusText.text = StaminaSystem.FormatStatusText();

            if (heartIconImage != null)
            {
                heartIconImage.color = cur > 0
                    ? Color.white
                    : new Color(0.68f, 0.68f, 0.68f, 1f);
            }
        }

        /// <summary>
        /// 播放「使用体力」完整动画：
        /// 1. 槽位红心 Q 弹压缩 + 飘出 tl_jian(-1 碎心)；
        /// 2. tl_2 高光大红心带 3 颗残影沿弧线飞向 targetRect（如「开始游戏」按钮）；
        /// 3. 抵达按钮瞬间切换为 js_tl_xh 碎裂扩散 + 目标按钮 Q 弹回弹。
        /// </summary>
        public async UniTask PlayConsumeAnimationAsync(RectTransform targetRect)
        {
            if (_isPlayingConsumeAnim)
                return;

            _isPlayingConsumeAnim = true;
            RefreshDisplay();

            // 1. 触发红心回弹 + 原地飘出「-1 碎心」
            TriggerHeartPunch(-0.22f, 0.28f);
            SpawnFloatingMinusOneAsync().Forget();

            Canvas rootCanvas = GetComponentInParent<Canvas>();
            RectTransform overlayRoot = rootCanvas != null
                ? (rootCanvas.transform as RectTransform)
                : (transform.root as RectTransform);

            if (overlayRoot == null || heartIconImage == null || targetRect == null)
            {
                await UniTask.Delay(TimeSpan.FromSeconds(0.18f), ignoreTimeScale: true);
                _isPlayingConsumeAnim = false;
                return;
            }

            Sprite mainHeart = flyHeartSprite != null ? flyHeartSprite : (normalHeartSprite != null ? normalHeartSprite : heartIconImage.sprite);
            Sprite shatterSprite = brokenHeartSprite != null ? brokenHeartSprite : mainHeart;

            GameObject flyGo = null;
            GameObject[] trailGoes = new GameObject[3];

            try
            {
                Vector3 startWorld = heartIconImage.rectTransform.position;
                Vector3 endWorld = targetRect.position;
                Vector3 midWorld = (startWorld + endWorld) * 0.5f;

                // 计算弧线最高控制点（屏幕空间向上轻扬，略偏一侧更灵动）
                float worldScale = overlayRoot.lossyScale.y > 0.0001f ? overlayRoot.lossyScale.y : 1f;
                Vector3 controlWorld = midWorld + new Vector3(
                    (endWorld.x >= startWorld.x ? -35f : 35f) * worldScale,
                    arcLiftPixels * worldScale,
                    0f);

                // 创建 3 颗跟随小爱心残影（先创建使其位于主红心下方）
                Image[] trailImages = new Image[3];
                for (int i = 0; i < trailGoes.Length; i++)
                {
                    trailGoes[i] = CreateTransientImage(
                        $"StaminaTrail_{i}",
                        overlayRoot,
                        mainHeart,
                        new Vector2(78f - i * 14f, 78f - i * 14f),
                        new Color(1f, 0.72f, 0.78f, 0.50f - i * 0.12f),
                        out trailImages[i]);
                    trailGoes[i].transform.position = startWorld;
                }

                // 创建主飞行高光红心
                flyGo = CreateTransientImage(
                    "StaminaFlyHeart",
                    overlayRoot,
                    mainHeart,
                    new Vector2(106f, 106f),
                    Color.white,
                    out Image flyImg);
                flyGo.transform.position = startWorld;

                // 阶段 2：贝塞尔抛物线飞行
                float elapsed = 0f;
                float dur = Mathf.Max(0.15f, flyDuration);

                while (elapsed < dur)
                {
                    if (this == null || !isActiveAndEnabled || flyGo == null)
                        return;

                    elapsed += Time.unscaledDeltaTime;
                    float u = Mathf.Clamp01(elapsed / dur);
                    // 先快后稳的缓动曲线，落点干脆有力
                    float eased = u < 0.5f
                        ? 2f * u * u
                        : 1f - Mathf.Pow(-2f * u + 2f, 2f) * 0.5f;

                    flyGo.transform.position = EvalQuadraticBezier(startWorld, controlWorld, endWorld, eased);

                    float arcScale = 1f + 0.28f * Mathf.Sin(u * Mathf.PI);
                    flyGo.transform.localScale = Vector3.one * arcScale;
                    flyGo.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(u * Mathf.PI * 2f) * 14f);

                    for (int i = 0; i < trailGoes.Length; i++)
                    {
                        if (trailGoes[i] == null)
                            continue;

                        float lagU = Mathf.Clamp01(eased - (i + 1) * 0.09f);
                        trailGoes[i].transform.position = EvalQuadraticBezier(startWorld, controlWorld, endWorld, lagU);
                        trailGoes[i].transform.localScale = Vector3.one * (0.9f - i * 0.15f) * (1f - u * 0.35f);
                        Color tc = trailImages[i].color;
                        tc.a = (0.48f - i * 0.12f) * (1f - u * 0.7f);
                        trailImages[i].color = tc;
                    }

                    await UniTask.Yield(PlayerLoopTiming.Update);
                }

                // 清理拖尾，主红心切换为「裂开红心」并在目标按钮上爆开吸收
                for (int i = 0; i < trailGoes.Length; i++)
                    DestroyTransient(trailGoes[i]);

                if (flyGo != null && flyImg != null)
                {
                    flyGo.transform.position = endWorld;
                    flyImg.sprite = shatterSprite;
                }

                Vector3 targetBaseScale = targetRect != null ? targetRect.localScale : Vector3.one;

                float shatterElapsed = 0f;
                float sDur = Mathf.Max(0.08f, shatterDuration);

                while (shatterElapsed < sDur)
                {
                    if (this == null || !isActiveAndEnabled)
                        return;

                    shatterElapsed += Time.unscaledDeltaTime;
                    float u = Mathf.Clamp01(shatterElapsed / sDur);
                    float easeOut = 1f - (1f - u) * (1f - u);

                    if (flyGo != null && flyImg != null)
                    {
                        flyGo.transform.localScale = Vector3.one * Mathf.Lerp(1.05f, 1.62f, easeOut);
                        flyGo.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(0f, -12f, easeOut));
                        Color c = flyImg.color;
                        c.a = 1f - u * u;
                        flyImg.color = c;
                    }

                    if (targetRect != null)
                    {
                        // 按钮被红心击中：先轻微压扁再 Q 弹回位
                        float punch = -Mathf.Sin(u * Mathf.PI * 1.5f) * 0.10f * (1f - u);
                        targetRect.localScale = targetBaseScale * (1f + punch);
                    }

                    await UniTask.Yield(PlayerLoopTiming.Update);
                }

                if (targetRect != null)
                    targetRect.localScale = targetBaseScale;
            }
            finally
            {
                DestroyTransient(flyGo);
                for (int i = 0; i < trailGoes.Length; i++)
                    DestroyTransient(trailGoes[i]);
                _isPlayingConsumeAnim = false;
            }
        }

        /// <summary>播放体力补充成功的正反馈动画（红心放大跳动 + 柔和上浮光心）。</summary>
        public void PlayRecoverAnimation(int gainedAmount)
        {
            RefreshDisplay();
            TriggerHeartPunch(0.28f, 0.32f);
            SpawnFloatingPlusAsync(gainedAmount).Forget();
        }

        /// <summary>播放体力不足反馈（体力条抖动 + tishiDi.png 提示条）。</summary>
        public void PlayInsufficientFeedback(string message = null)
        {
            _shakeTimer = 0.36f;
            TriggerHeartPunch(-0.18f, 0.24f);
            ShowToast(string.IsNullOrEmpty(message) ? "体力不足，请等待体力恢复" : message);
        }

        /// <summary>使用现有 tishiDi.png 底板弹出轻提示条，自动淡出。</summary>
        public void ShowToast(string message, float duration = 1.6f)
        {
            Canvas rootCanvas = GetComponentInParent<Canvas>();
            RectTransform overlayRoot = rootCanvas != null
                ? (rootCanvas.transform as RectTransform)
                : (transform.root as RectTransform);

            if (overlayRoot == null)
                return;

            if (_activeToastObj != null)
                DestroyTransient(_activeToastObj);

            GameObject go = new GameObject("StaminaToast(Runtime)", typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
            go.transform.SetParent(overlayRoot, false);
            _transientObjects.Add(go);

            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, 180f);
            rt.sizeDelta = new Vector2(680f, 108f);

            Image bg = go.GetComponent<Image>();
            bg.raycastTarget = false;
            if (toastBgSprite != null)
            {
                bg.sprite = toastBgSprite;
                bg.type = Image.Type.Sliced;
                bg.color = Color.white;
            }
            else
            {
                bg.color = new Color(0.12f, 0.08f, 0.05f, 0.86f);
            }

            GameObject textGo = new GameObject("Text", typeof(RectTransform), typeof(Text), typeof(Outline));
            textGo.transform.SetParent(go.transform, false);
            RectTransform textRt = textGo.GetComponent<RectTransform>();
            textRt.anchorMin = Vector2.zero;
            textRt.anchorMax = Vector2.one;
            textRt.offsetMin = new Vector2(24f, 8f);
            textRt.offsetMax = new Vector2(-24f, -8f);

            Text txt = textGo.GetComponent<Text>();
            txt.font = ResolveFont();
            txt.fontSize = 36;
            txt.fontStyle = FontStyle.Bold;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = Color.white;
            txt.raycastTarget = false;
            txt.text = message;

            Outline outline = textGo.GetComponent<Outline>();
            outline.effectColor = new Color(0.22f, 0.10f, 0.02f, 0.85f);
            outline.effectDistance = new Vector2(2f, -2f);

            _activeToastObj = go;
            _toastCanvasGroup = go.GetComponent<CanvasGroup>();
            _toastCanvasGroup.alpha = 1f;
            _toastRemaining = Mathf.Max(0.6f, duration);
        }

        private async UniTaskVoid SpawnFloatingMinusOneAsync()
        {
            Canvas rootCanvas = GetComponentInParent<Canvas>();
            RectTransform overlayRoot = rootCanvas != null
                ? (rootCanvas.transform as RectTransform)
                : (transform.root as RectTransform);

            if (overlayRoot == null || heartIconImage == null)
                return;

            Sprite sp = consumeMinusOneSprite != null ? consumeMinusOneSprite : brokenHeartSprite;
            if (sp == null)
                return;

            GameObject go = CreateTransientImage(
                "StaminaMinusOneFloat",
                overlayRoot,
                sp,
                new Vector2(96f, 82f),
                Color.white,
                out Image img);

            Vector3 startPos = heartIconImage.rectTransform.position;
            float worldScale = overlayRoot.lossyScale.y > 0.0001f ? overlayRoot.lossyScale.y : 1f;
            go.transform.position = startPos;

            try
            {
                float elapsed = 0f;
                const float duration = 0.58f;
                while (elapsed < duration)
                {
                    if (this == null || !isActiveAndEnabled || go == null)
                        return;

                    elapsed += Time.unscaledDeltaTime;
                    float u = Mathf.Clamp01(elapsed / duration);
                    float easeOut = 1f - (1f - u) * (1f - u);

                    go.transform.position = startPos + new Vector3(12f * easeOut * worldScale, 82f * easeOut * worldScale, 0f);
                    float scale = u < 0.25f
                        ? Mathf.Lerp(0.6f, 1.18f, u / 0.25f)
                        : Mathf.Lerp(1.18f, 0.92f, (u - 0.25f) / 0.75f);
                    go.transform.localScale = Vector3.one * scale;

                    Color c = img.color;
                    c.a = u < 0.45f ? 1f : Mathf.Clamp01(1f - (u - 0.45f) / 0.55f);
                    img.color = c;

                    await UniTask.Yield(PlayerLoopTiming.Update);
                }
            }
            finally
            {
                DestroyTransient(go);
            }
        }

        private async UniTaskVoid SpawnFloatingPlusAsync(int gained)
        {
            Canvas rootCanvas = GetComponentInParent<Canvas>();
            RectTransform overlayRoot = rootCanvas != null
                ? (rootCanvas.transform as RectTransform)
                : (transform.root as RectTransform);

            if (overlayRoot == null || heartIconImage == null)
                return;

            Sprite sp = flyHeartSprite != null ? flyHeartSprite : heartIconImage.sprite;
            GameObject go = CreateTransientImage(
                "StaminaPlusFloat",
                overlayRoot,
                sp,
                new Vector2(82f, 82f),
                Color.white,
                out Image img);

            GameObject txtGo = new GameObject("PlusText", typeof(RectTransform), typeof(Text), typeof(Outline));
            txtGo.transform.SetParent(go.transform, false);
            RectTransform trt = txtGo.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = Vector2.zero;
            trt.offsetMax = Vector2.zero;

            Text txt = txtGo.GetComponent<Text>();
            txt.font = ResolveFont();
            txt.fontSize = 36;
            txt.fontStyle = FontStyle.Bold;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = new Color(1f, 0.96f, 0.65f, 1f);
            txt.raycastTarget = false;
            txt.text = $"+{Mathf.Max(1, gained)}";

            Outline outline = txtGo.GetComponent<Outline>();
            outline.effectColor = new Color(0.45f, 0.08f, 0.05f, 0.9f);
            outline.effectDistance = new Vector2(2f, -2f);

            Vector3 startPos = heartIconImage.rectTransform.position;
            float worldScale = overlayRoot.lossyScale.y > 0.0001f ? overlayRoot.lossyScale.y : 1f;
            go.transform.position = startPos;

            try
            {
                float elapsed = 0f;
                const float duration = 0.55f;
                while (elapsed < duration)
                {
                    if (this == null || !isActiveAndEnabled || go == null)
                        return;

                    elapsed += Time.unscaledDeltaTime;
                    float u = Mathf.Clamp01(elapsed / duration);
                    float easeOut = 1f - (1f - u) * (1f - u);

                    go.transform.position = startPos + new Vector3(0f, 88f * easeOut * worldScale, 0f);
                    go.transform.localScale = Vector3.one * Mathf.Lerp(0.75f, 1.15f, Mathf.Sin(u * Mathf.PI * 0.5f));

                    float alpha = u < 0.45f ? 1f : Mathf.Clamp01(1f - (u - 0.45f) / 0.55f);
                    Color ic = img.color;
                    ic.a = alpha;
                    img.color = ic;

                    Color tc = txt.color;
                    tc.a = alpha;
                    txt.color = tc;

                    await UniTask.Yield(PlayerLoopTiming.Update);
                }
            }
            finally
            {
                DestroyTransient(go);
            }
        }

        private void OnStaminaChanged(int current, int max)
        {
            RefreshDisplay();
        }

        private void TriggerHeartPunch(float amplitude, float duration)
        {
            _heartPunchAmp = amplitude;
            _heartPunchTimer = duration;
        }

        private void UpdateBarShake(float dt)
        {
            if (_shakeTimer <= 0f || barRect == null)
                return;

            _shakeTimer = Mathf.Max(0f, _shakeTimer - dt);
            float progress = 1f - (_shakeTimer / 0.36f);
            float offsetX = Mathf.Sin(progress * Mathf.PI * 6f) * 14f * (1f - progress);
            barRect.anchoredPosition = _barBaseAnchoredPos + new Vector2(offsetX, 0f);

            if (_shakeTimer <= 0f)
                barRect.anchoredPosition = _barBaseAnchoredPos;
        }

        private void UpdateHeartPunch(float dt)
        {
            if (_heartPunchTimer <= 0f || heartIconImage == null)
                return;

            _heartPunchTimer = Mathf.Max(0f, _heartPunchTimer - dt);
            float u = 1f - (_heartPunchTimer / 0.32f);
            float wave = Mathf.Sin(u * Mathf.PI * 2f) * Mathf.Exp(-3.5f * u);
            float scaleFactor = 1f + _heartPunchAmp * wave;
            heartIconImage.rectTransform.localScale = _heartBaseScale * scaleFactor;

            if (_heartPunchTimer <= 0f)
                heartIconImage.rectTransform.localScale = _heartBaseScale;
        }

        private void UpdateToast(float dt)
        {
            if (_activeToastObj == null)
                return;

            _toastRemaining -= dt;
            if (_toastRemaining <= 0f)
            {
                DestroyTransient(_activeToastObj);
                _activeToastObj = null;
                _toastCanvasGroup = null;
                return;
            }

            if (_toastCanvasGroup != null && _toastRemaining < 0.35f)
                _toastCanvasGroup.alpha = Mathf.Clamp01(_toastRemaining / 0.35f);
        }

        private void ResolveReferences()
        {
            if (barRect == null)
                barRect = transform as RectTransform;

            if (heartIconImage == null)
            {
                Transform iconTr = transform.Find("Image (1)");
                if (iconTr != null)
                    heartIconImage = iconTr.GetComponent<Image>();
            }

            if (statusText == null)
            {
                Transform titleTr = transform.Find("m_textTitle");
                if (titleTr != null)
                    statusText = titleTr.GetComponent<Text>();
            }

            if (heartCountText == null && heartIconImage != null)
            {
                Transform countTr = heartIconImage.transform.Find("m_textStaminaCount");
                if (countTr != null)
                    heartCountText = countTr.GetComponent<Text>();
            }
        }

        private void CacheBaseTransforms()
        {
            if (_cachedBaseTransforms)
                return;

            if (barRect != null)
                _barBaseAnchoredPos = barRect.anchoredPosition;

            if (heartIconImage != null)
                _heartBaseScale = heartIconImage.rectTransform.localScale;

            _cachedBaseTransforms = true;
        }

        private void RestoreBaseTransforms()
        {
            if (!_cachedBaseTransforms)
                return;

            if (barRect != null)
                barRect.anchoredPosition = _barBaseAnchoredPos;

            if (heartIconImage != null)
                heartIconImage.rectTransform.localScale = _heartBaseScale;
        }

        private GameObject CreateTransientImage(
            string objName,
            Transform parent,
            Sprite sprite,
            Vector2 size,
            Color color,
            out Image image)
        {
            GameObject go = new GameObject(objName, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            _transientObjects.Add(go);

            RectTransform rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = size;
            rt.pivot = new Vector2(0.5f, 0.5f);

            image = go.GetComponent<Image>();
            image.sprite = sprite;
            image.preserveAspect = true;
            image.color = color;
            image.raycastTarget = false;

            return go;
        }

        private void DestroyTransient(GameObject go)
        {
            if (go == null)
                return;

            _transientObjects.Remove(go);
            Destroy(go);
        }

        private void CleanupTransientObjects()
        {
            for (int i = _transientObjects.Count - 1; i >= 0; i--)
            {
                if (_transientObjects[i] != null)
                    Destroy(_transientObjects[i]);
            }

            _transientObjects.Clear();
            _activeToastObj = null;
            _toastCanvasGroup = null;
        }

        private Font ResolveFont()
        {
            if (statusText != null && statusText.font != null)
                return statusText.font;

            return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        private static Vector3 EvalQuadraticBezier(Vector3 p0, Vector3 p1, Vector3 p2, float t)
        {
            float omt = 1f - t;
            return omt * omt * p0 + 2f * omt * t * p1 + t * t * p2;
        }
    }
}
