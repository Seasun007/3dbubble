using System;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace Launcher
{
    /// <summary>
    /// 全局过场转场动画控制器（图标放大 + 背景沿图标轮廓慢慢消除）。
    ///
    /// 适用场景：
    ///   1. 首次启动加载完成（LauncherMgr.CloseGameLoading）；
    ///   2. 主页进入关卡（GameMainUI -> GamePlayUI）；
    ///   3. 局内/结算返回主页（ResourceGameUI -> GameMainUI）；
    ///   4. 任意数据加载或切关过程（调用 LoadingTransitionAnimator.RunTransitionAsync）。
    ///
    /// 预制体位置：Assets/Launcher/Resources/UIWindow/LoadingTransitionUI.prefab
    /// 可在预制体 Inspector 中直接替换 transitionIcon、背景色、描边光色与动画时长。
    /// </summary>
    public class LoadingTransitionAnimator : MonoBehaviour
    {
        private const string PrefabResourcePath = "UIWindow/LoadingTransitionUI";
        private const string ShaderName = "HexBubble/UI/IconIrisTransition";

        private static readonly int PropColor = Shader.PropertyToID("_Color");
        private static readonly int PropIconTex = Shader.PropertyToID("_IconTex");
        private static readonly int PropScale = Shader.PropertyToID("_Scale");
        private static readonly int PropAspect = Shader.PropertyToID("_Aspect");
        private static readonly int PropSoftness = Shader.PropertyToID("_Softness");
        private static readonly int PropRimColor = Shader.PropertyToID("_RimColor");
        private static readonly int PropBackdropAlpha = Shader.PropertyToID("_BackdropAlpha");
        private static readonly int PropUseIconTex = Shader.PropertyToID("_UseIconTex");

        private static LoadingTransitionAnimator _instance;
        private static bool _isQuitting;

        [Header("静态预制体引用")]
        [SerializeField] private Canvas rootCanvas;
        [SerializeField] private Image backdropImage;
        [SerializeField] private Image centerIconImage;
        [SerializeField] private Text tipText;
        [SerializeField] private Shader transitionShader;

        [Header("过场图标与配色（可直接在预制体替换任意透明底图标）")]
        [SerializeField] private Sprite transitionIcon;
        [SerializeField] private Color backdropColor = Color.white;
        [SerializeField] private Color rimGlowColor = new Color(0.45f, 0.78f, 1.0f, 0.55f);

        [Header("动画节奏参数")]
        [Tooltip("进场收拢盖住画面的时长（秒）")]
        [SerializeField, Range(0.2f, 3.0f)] private float coverDuration = 0.85f;

        [Tooltip("加载完成后图标慢慢变大并把背景完全消除的时长（秒）")]
        [SerializeField, Range(0.2f, 3.0f)] private float revealDuration = 1.15f;

        [Tooltip("完全盖住时的最短停留时长，避免加载极快时画面一闪而过")]
        [SerializeField, Range(0f, 2.0f)] private float minHoldDuration = 0.40f;

        [Tooltip("图标放大到彻底消除全屏背景时的最大缩放倍率（约 2.65 刚好扫净 9:16 四角）")]
        [SerializeField, Range(1.8f, 10f)] private float maxIconScale = 2.65f;

        [Tooltip("图标镂空边缘柔和度（越小轮廓越清晰利落）")]
        [SerializeField, Range(0.005f, 0.2f)] private float edgeSoftness = 0.025f;

        private Material _runtimeMaterial;
        private bool _isTransitioning;

        public static bool IsTransitioning => _instance != null && _instance._isTransitioning;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            _instance = null;
            _isQuitting = false;
        }

        private void OnApplicationQuit()
        {
            _isQuitting = true;
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
            DontDestroyOnLoad(gameObject);

            EnsureMaterial();
            SetVisible(false);
        }

        private void OnDestroy()
        {
            if (_instance == this)
                _instance = null;

            if (_runtimeMaterial != null)
            {
                if (Application.isPlaying)
                    Destroy(_runtimeMaterial);
                else
                    DestroyImmediate(_runtimeMaterial);
                _runtimeMaterial = null;
            }
        }

        private static LoadingTransitionAnimator GetOrCreate()
        {
            if (_instance != null)
                return _instance;

            if (_isQuitting || !Application.isPlaying)
                return null;

            GameObject prefab = Resources.Load<GameObject>(PrefabResourcePath);
            if (prefab != null)
            {
                GameObject go = Instantiate(prefab);
                go.name = "LoadingTransitionUI";
                _instance = go.GetComponent<LoadingTransitionAnimator>();
                if (_instance != null)
                    return _instance;
            }

            // 兜底：若预制体未找到则创建最简全屏幕布，避免阻塞正常流程
            GameObject fallback = new GameObject("LoadingTransitionUI(Fallback)", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            Canvas canvas = fallback.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 9999;

            GameObject bgGo = new GameObject("Backdrop", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            bgGo.transform.SetParent(fallback.transform, false);
            RectTransform bgRt = bgGo.GetComponent<RectTransform>();
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;

            _instance = fallback.AddComponent<LoadingTransitionAnimator>();
            _instance.rootCanvas = canvas;
            _instance.backdropImage = bgGo.GetComponent<Image>();
            _instance.EnsureMaterial();
            return _instance;
        }

        /// <summary>
        /// 完整过场动画：先收拢盖住屏幕 → 执行异步加载/切换回调 → 图标放大并慢慢消除背景。
        /// </summary>
        public static async UniTask RunTransitionAsync(Func<UniTask> duringLoadAction, string loadingTip = "加载中...")
        {
            LoadingTransitionAnimator anim = GetOrCreate();
            if (anim == null || anim._isTransitioning)
            {
                if (duringLoadAction != null)
                    await duringLoadAction.Invoke();
                return;
            }

            await anim.PlayFullTransitionInternalAsync(duringLoadAction, loadingTip);
        }

        /// <summary>
        /// 仅播放后半段“图标放大、背景慢慢消除”揭幕动画（适合启动加载条走到 100% 后平滑进入主页）。
        /// </summary>
        public static async UniTask PlayRevealAsync(Action onCoveredBeforeReveal = null, float holdSeconds = 0.28f)
        {
            LoadingTransitionAnimator anim = GetOrCreate();
            if (anim == null || anim._isTransitioning)
            {
                onCoveredBeforeReveal?.Invoke();
                return;
            }

            await anim.PlayRevealInternalAsync(onCoveredBeforeReveal, holdSeconds);
        }

        private async UniTask PlayFullTransitionInternalAsync(Func<UniTask> duringLoadAction, string loadingTip)
        {
            _isTransitioning = true;
            try
            {
                EnsureMaterial();
                ApplyIconAndStyle(loadingTip);
                SetCenterIconState(false, 1f, 0f);
                if (tipText != null)
                    tipText.gameObject.SetActive(false);

                // 先把镂空设为完全敞开再显示 Canvas，杜绝首帧闪现整屏背景
                SetShaderParams(scale: maxIconScale, backdropAlpha: 1f);
                SetVisible(true);

                // 阶段 1：大图标慢慢缩小到 0，背景图从四周合拢盖住画面
                await AnimateIrisAsync(fromScale: maxIconScale, toScale: 0f, duration: coverDuration, isReveal: false);

                // 加载中：只显示底部加载提示，不遮挡干净的图标轮廓
                float holdStart = Time.unscaledTime;
                if (tipText != null)
                    tipText.gameObject.SetActive(!string.IsNullOrEmpty(loadingTip));

                if (duringLoadAction != null)
                    await duringLoadAction.Invoke();

                while (Time.unscaledTime - holdStart < minHoldDuration)
                {
                    await UniTask.Yield();
                }

                // 阶段 2：图标从中心慢慢变大，沿图标轮廓把背景图完全消除
                await AnimateIrisAsync(fromScale: 0f, toScale: maxIconScale, duration: revealDuration, isReveal: true);
            }
            finally
            {
                SetVisible(false);
                _isTransitioning = false;
            }
        }

        private async UniTask PlayRevealInternalAsync(Action onCoveredBeforeReveal, float holdSeconds)
        {
            _isTransitioning = true;
            try
            {
                EnsureMaterial();
                ApplyIconAndStyle(string.Empty);
                SetCenterIconState(false, 1f, 0f);
                if (tipText != null)
                    tipText.gameObject.SetActive(false);

                // 先透明显示再平滑淡入覆盖旧加载界面，避免加载页切到过场底图时硬切闪现一下
                SetShaderParams(scale: 0f, backdropAlpha: 0f);
                SetVisible(true);

                const float fadeInDur = 0.22f;
                float fadeElapsed = 0f;
                while (fadeElapsed < fadeInDur)
                {
                    fadeElapsed += Time.unscaledDeltaTime;
                    float a = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(fadeElapsed / fadeInDur));
                    SetShaderParams(scale: 0f, backdropAlpha: a);
                    await UniTask.Yield();
                }
                SetShaderParams(scale: 0f, backdropAlpha: 1f);

                // 幕布完全盖稳后再关闭背后的旧加载窗
                onCoveredBeforeReveal?.Invoke();

                if (holdSeconds > 0f)
                {
                    float end = Time.unscaledTime + holdSeconds;
                    while (Time.unscaledTime < end)
                        await UniTask.Yield();
                }

                // 图标放大、背景慢慢消除，露出主页
                await AnimateIrisAsync(fromScale: 0f, toScale: maxIconScale, duration: revealDuration, isReveal: true);
            }
            finally
            {
                SetVisible(false);
                _isTransitioning = false;
            }
        }

        private async UniTask AnimateIrisAsync(float fromScale, float toScale, float duration, bool isReveal)
        {
            float safeDur = Mathf.Max(0.05f, duration);
            float elapsed = 0f;

            if (tipText != null && isReveal)
                tipText.gameObject.SetActive(false);

            if (isReveal)
                HexBubble.GameAudioManager.PlayTransitionReveal();
            else
                HexBubble.GameAudioManager.PlayTransitionCover();

            while (elapsed < safeDur)
            {
                elapsed += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(elapsed / safeDur);

                // 匀速偏柔缓动：全程都能清晰看清熊猫头轮廓从中心慢慢变大把背景消除，不会一闪而过
                float eased = isReveal
                    ? Mathf.Pow(u, 1.45f)
                    : (1f - Mathf.Pow(1f - u, 1.45f));

                float curScale = Mathf.Lerp(fromScale, toScale, eased);

                // 全程保持背景实体不提前淡出，真正靠图标放大把背景消除；仅最后 6% 收尾防超宽屏残留
                float bgAlpha = isReveal
                    ? (1f - Mathf.SmoothStep(0.94f, 1f, u))
                    : 1f;

                SetShaderParams(curScale, bgAlpha);

                await UniTask.Yield();
            }

            SetShaderParams(toScale, isReveal ? 0f : 1f);
        }

        private void EnsureMaterial()
        {
            if (backdropImage == null)
                return;

            if (_runtimeMaterial == null)
            {
                Shader shader = transitionShader != null ? transitionShader : Shader.Find(ShaderName);
                if (shader != null)
                {
                    _runtimeMaterial = new Material(shader);
                    _runtimeMaterial.name = "UIIconIrisTransition(Runtime)";
                }
            }

            if (_runtimeMaterial != null)
            {
                backdropImage.material = _runtimeMaterial;
                backdropImage.color = Color.white;
            }
            else
            {
                backdropImage.color = backdropColor;
            }
        }

        private void ApplyIconAndStyle(string loadingTip)
        {
            if (tipText != null)
                tipText.text = loadingTip ?? string.Empty;

            if (centerIconImage != null && transitionIcon != null)
                centerIconImage.sprite = transitionIcon;

            if (_runtimeMaterial == null)
                return;

            _runtimeMaterial.SetColor(PropColor, backdropColor);
            _runtimeMaterial.SetColor(PropRimColor, rimGlowColor);
            _runtimeMaterial.SetFloat(PropSoftness, edgeSoftness);

            if (transitionIcon != null && transitionIcon.texture != null)
            {
                _runtimeMaterial.SetTexture(PropIconTex, transitionIcon.texture);
                _runtimeMaterial.SetFloat(PropUseIconTex, 1f);
            }
            else
            {
                _runtimeMaterial.SetFloat(PropUseIconTex, 0f);
            }
        }

        private void SetShaderParams(float scale, float backdropAlpha)
        {
            if (_runtimeMaterial != null)
            {
                float aspect = Screen.height > 0 ? (float)Screen.width / Screen.height : 0.5625f;
                _runtimeMaterial.SetFloat(PropAspect, aspect);
                _runtimeMaterial.SetFloat(PropScale, Mathf.Max(0f, scale));
                _runtimeMaterial.SetFloat(PropBackdropAlpha, Mathf.Clamp01(backdropAlpha));
            }
            else if (backdropImage != null)
            {
                Color c = backdropColor;
                c.a = backdropColor.a * Mathf.Clamp01(backdropAlpha);
                backdropImage.color = c;
            }
        }

        private void SetCenterIconState(bool active, float scale, float alpha)
        {
            if (centerIconImage == null)
                return;

            centerIconImage.gameObject.SetActive(active);
            if (!active)
                return;

            centerIconImage.rectTransform.localScale = new Vector3(scale, scale, 1f);
            Color c = centerIconImage.color;
            c.a = Mathf.Clamp01(alpha);
            centerIconImage.color = c;
        }

        private void SetVisible(bool visible)
        {
            if (rootCanvas != null)
                rootCanvas.enabled = visible;

            if (backdropImage != null)
                backdropImage.raycastTarget = visible;
        }
    }
}
