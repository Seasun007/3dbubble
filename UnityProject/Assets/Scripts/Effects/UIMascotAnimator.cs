using UnityEngine;
using UnityEngine.UI;
using HexBubble;

namespace GameLogic
{
    /// <summary>
    /// 局内吉祥物（熊猫）分层动画驱动器：
    /// 1) 常态：柔和呼吸缩放 + 轻柔左右摇摆 + 自然随机眨眼；
    /// 2) 欢呼：得分增长或关卡推进/胜利时切换举爪大笑贴图并触发 Q 弹小跳。
    /// </summary>
    [DisallowMultipleComponent]
    public class UIMascotAnimator : MonoBehaviour
    {
        [Header("贴图状态")]
        [SerializeField] private Image targetImage;
        [SerializeField] private Sprite idleSprite;
        [SerializeField] private Sprite blinkSprite;
        [SerializeField] private Sprite cheerSprite;
        [SerializeField] private Sprite cheerLaughSprite;

        [Header("常态呼吸与摇摆")]
        [SerializeField, Range(0f, 0.1f)] private float breathScaleY = 0.03f;
        [SerializeField, Range(0f, 0.08f)] private float breathScaleX = 0.014f;
        [SerializeField, Min(0.1f)] private float breathSpeed = 2.3f;
        [SerializeField, Min(0f)] private float idleTiltAngle = 1.6f;
        [SerializeField, Min(0.1f)] private float idleTiltSpeed = 1.45f;

        [Header("自然眨眼")]
        [SerializeField, Min(0.5f)] private float minBlinkInterval = 2.4f;
        [SerializeField, Min(0.5f)] private float maxBlinkInterval = 4.6f;
        [SerializeField, Min(0.04f)] private float blinkDuration = 0.12f;

        [Header("欢呼动作")]
        [SerializeField, Min(0.2f)] private float defaultCheerDuration = 1.25f;
        [SerializeField, Min(0f)] private float cheerHopHeight = 20f;
        [SerializeField, Min(0f)] private float cheerTiltAngle = 5.5f;
        [SerializeField, Min(0.05f)] private float cheerFrameInterval = 0.22f;
        [SerializeField, Min(1)] private int scoreDeltaToCheer = 10;
        [SerializeField] private UIFoliageSway[] gustFoliage;

        private RectTransform _rectTransform;
        private Vector2 _baseAnchoredPos;
        private Vector3 _baseScale;
        private Quaternion _baseRotation;

        private BubbleGameFlow _flow;
        private int _lastObservedScore = int.MinValue;
        private bool _subscribedFlow;

        private float _nextBlinkTime;
        private float _blinkEndTime;
        private bool _isBlinking;

        private float _cheerTimer;
        private float _cheerPhase;
        private float _cheerBlend;
        private float _cheerToggleTimer;
        private bool _cheerUseLaughFrame;
        private Sprite _appliedSprite;

        private void Awake()
        {
            _rectTransform = transform as RectTransform;
            if (targetImage == null)
                targetImage = GetComponent<Image>();

            if (_rectTransform != null)
                _baseAnchoredPos = _rectTransform.anchoredPosition;

            _baseScale = transform.localScale;
            _baseRotation = transform.localRotation;

            if ((gustFoliage == null || gustFoliage.Length == 0) && transform.parent != null && transform.parent.parent != null)
                gustFoliage = transform.parent.parent.GetComponentsInChildren<UIFoliageSway>(true);

            ScheduleNextBlink(Time.time + Random.Range(0.8f, 2.0f));
            ApplySprite(idleSprite);
        }

        private void OnEnable()
        {
            if (_flow != null && !_subscribedFlow)
            {
                _flow.StateChanged += OnFlowStateChanged;
                _subscribedFlow = true;
            }
        }

        private void OnDisable()
        {
            UnsubscribeFlow();
        }

        private void OnDestroy()
        {
            UnsubscribeFlow();
        }

        private void Update()
        {
            PollGameplayFlow();

            float dt = Time.deltaTime;
            float t = Time.time;

            if (_cheerTimer > 0f)
            {
                _cheerTimer = Mathf.Max(0f, _cheerTimer - dt);
                _cheerBlend = Mathf.MoveTowards(_cheerBlend, 1f, dt * 10f);
                _cheerPhase += dt * 7.5f;

                _cheerToggleTimer -= dt;
                if (_cheerToggleTimer <= 0f)
                {
                    _cheerToggleTimer = cheerFrameInterval;
                    _cheerUseLaughFrame = !_cheerUseLaughFrame;
                    ApplySprite(PickCheerSprite());
                }

                if (_cheerTimer <= 0f)
                    ApplySprite(idleSprite);
            }
            else
            {
                _cheerBlend = Mathf.MoveTowards(_cheerBlend, 0f, dt * 5f);
                if (_cheerBlend > 0.001f)
                    _cheerPhase += dt * 7.5f;
                else
                    _cheerPhase = 0f;

                UpdateBlink(t);
            }

            ApplyBlendedMotion(t);
        }

        /// <summary>
        /// 触发一次吉祥物欢呼小跳与举爪换脸；若已在欢呼中则平滑续期，绝不重置跳跃相位造成瞬移。
        /// </summary>
        public void PlayCheer(float duration = -1f)
        {
            float targetDuration = duration > 0f ? duration : defaultCheerDuration;
            bool wasCheering = _cheerTimer > 0f;
            _cheerTimer = Mathf.Max(_cheerTimer, targetDuration);
            _isBlinking = false;

            if (!wasCheering)
            {
                _cheerPhase = 0f;
                _cheerToggleTimer = cheerFrameInterval;
                _cheerUseLaughFrame = true;
            }

            if (gustFoliage != null)
            {
                for (int i = 0; i < gustFoliage.Length; i++)
                {
                    if (gustFoliage[i] != null)
                        gustFoliage[i].TriggerGust(1.65f);
                }
            }

            ApplySprite(PickCheerSprite());
        }

        private void ApplyBlendedMotion(float t)
        {
            // 常态呼吸与微摆
            float breath = Mathf.Sin(t * breathSpeed);
            float idleSx = _baseScale.x * (1f - breath * breathScaleX);
            float idleSy = _baseScale.y * (1f + breath * breathScaleY);
            float idleTilt = Mathf.Sin(t * idleTiltSpeed) * idleTiltAngle;

            if (_cheerBlend <= 0.001f)
            {
                transform.localScale = new Vector3(idleSx, idleSy, _baseScale.z);
                transform.localRotation = _baseRotation * Quaternion.Euler(0f, 0f, idleTilt);
                if (_rectTransform != null)
                    _rectTransform.anchoredPosition = _baseAnchoredPos;
                return;
            }

            // 连续相位的欢呼小跳与摆动，并通过 _cheerBlend 平滑过渡，避免起跳/续期/回位瞬间跳变
            float smoothBlend = _cheerBlend * _cheerBlend * (3f - 2f * _cheerBlend);
            float hopWave = Mathf.Abs(Mathf.Sin(_cheerPhase));
            float hopY = hopWave * cheerHopHeight * smoothBlend;

            float stretch = (hopWave - 0.35f) * 0.08f;
            float cheerSx = _baseScale.x * (1f - stretch * 0.55f);
            float cheerSy = _baseScale.y * (1f + stretch);
            float cheerTilt = Mathf.Sin(_cheerPhase * 1.4f) * cheerTiltAngle;

            float sx = Mathf.Lerp(idleSx, cheerSx, smoothBlend);
            float sy = Mathf.Lerp(idleSy, cheerSy, smoothBlend);
            float tilt = Mathf.Lerp(idleTilt, cheerTilt, smoothBlend);

            transform.localScale = new Vector3(sx, sy, _baseScale.z);
            transform.localRotation = _baseRotation * Quaternion.Euler(0f, 0f, tilt);

            if (_rectTransform != null)
                _rectTransform.anchoredPosition = _baseAnchoredPos + new Vector2(0f, hopY);
        }

        private void UpdateBlink(float t)
        {
            if (blinkSprite == null || idleSprite == null)
                return;

            if (!_isBlinking && t >= _nextBlinkTime)
            {
                _isBlinking = true;
                _blinkEndTime = t + blinkDuration;
                ApplySprite(blinkSprite);
            }
            else if (_isBlinking && t >= _blinkEndTime)
            {
                _isBlinking = false;
                ApplySprite(idleSprite);
                ScheduleNextBlink(t);
            }
        }

        private Sprite PickCheerSprite()
        {
            if (_cheerUseLaughFrame && cheerLaughSprite != null)
                return cheerLaughSprite;
            if (cheerSprite != null)
                return cheerSprite;
            return cheerLaughSprite != null ? cheerLaughSprite : idleSprite;
        }

        private void ScheduleNextBlink(float now)
        {
            float min = Mathf.Min(minBlinkInterval, maxBlinkInterval);
            float max = Mathf.Max(minBlinkInterval, maxBlinkInterval);
            _nextBlinkTime = now + Random.Range(min, max);
        }

        private void ApplySprite(Sprite sprite)
        {
            if (targetImage == null || sprite == null || _appliedSprite == sprite)
                return;

            _appliedSprite = sprite;
            targetImage.sprite = sprite;
        }

        private void PollGameplayFlow()
        {
            if (_flow == null)
            {
                _flow = FindObjectOfType<BubbleGameFlow>();
                if (_flow != null)
                {
                    _lastObservedScore = _flow.TotalScore;
                    if (!_subscribedFlow)
                    {
                        _flow.StateChanged += OnFlowStateChanged;
                        _subscribedFlow = true;
                    }
                }
                return;
            }

            int score = _flow.TotalScore;
            if (_lastObservedScore == int.MinValue)
            {
                _lastObservedScore = score;
                return;
            }

            if (score - _lastObservedScore >= scoreDeltaToCheer)
                PlayCheer(defaultCheerDuration);

            _lastObservedScore = score;
        }

        private void OnFlowStateChanged(BubbleGameState nextState)
        {
            if (nextState == BubbleGameState.BonusRound)
            {
                PlayCheer(2.0f);
            }
            else if (nextState == BubbleGameState.Settled && _flow != null && _flow.Result == BubbleGameResult.Victory)
            {
                PlayCheer(3.0f);
            }
        }

        private void UnsubscribeFlow()
        {
            if (_flow != null && _subscribedFlow)
                _flow.StateChanged -= OnFlowStateChanged;
            _subscribedFlow = false;
        }
    }
}
