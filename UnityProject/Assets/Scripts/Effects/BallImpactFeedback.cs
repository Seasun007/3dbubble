using System.Collections.Generic;
using UnityEngine;

namespace HexBubble
{
    /// <summary>
    /// 打击感统一反馈控制器（自动创建单例，无需手动改场景）。
    /// </summary>
    public class BallImpactFeedback : MonoBehaviour
    {
        private static BallImpactFeedback instance;

        [Header("相机震动")]
        [SerializeField, Min(0f)] private float shakeFrequency = 38f;
        [SerializeField, Min(0f)] private float maxShakeOffset = 0.28f;

        [Header("微顿帧")]
        [SerializeField] private bool enableHitstop = true;
        [SerializeField, Range(0.01f, 0.2f)] private float hitstopTimeScale = 0.06f;

        [Header("球阵震波")]
        [SerializeField, Min(0f)] private float rippleDuration = 0.28f;
        [SerializeField, Min(0f)] private float attachPopDuration = 0.24f;

        private Camera targetCamera;
        private BubbleGameFlow gameFlow;
        private BallDetachManager detachManager;

        private Vector3 lastAppliedCamOffset;
        private float shakeAmplitude;
        private float shakeDuration;
        private float shakeElapsed;
        private float shakeSeed;

        private Vector3 kickOffset;
        private float kickDuration;
        private float kickElapsed;

        private bool hitstopActive;
        private float hitstopRemaining;

        private struct BallPunchEntry
        {
            public BallView ball;
            public BallGrid grid;
            public Vector3 baseScale;
            public Vector3 recoilDir;
            public Vector3 snapStartOffset;
            public float recoilAmplitude;
            public float scaleAmplitude;
            public float delay;
            public float elapsed;
            public float duration;
            public bool isMagneticSnap;
        }

        private readonly List<BallPunchEntry> activePunches =
            new List<BallPunchEntry>(32);

        public static BallImpactFeedback Get()
        {
            if (instance == null)
                instance = FindObjectOfType<BallImpactFeedback>();

            if (instance == null)
            {
                GameObject go = new GameObject("BallImpactFeedback(Auto)");
                instance = go.AddComponent<BallImpactFeedback>();
            }

            return instance;
        }

        public static BallImpactFeedback TryGet()
        {
            return instance;
        }

        private void Awake()
        {
            if (instance == null)
                instance = this;

            targetCamera = Camera.main;
            gameFlow = FindObjectOfType<BubbleGameFlow>();
            detachManager = FindObjectOfType<BallDetachManager>();
            shakeSeed = Random.Range(0f, 100f);
        }

        private void OnDestroy()
        {
            CancelHitstop();
            RestoreCameraOffset();
            ClearAll();

            if (instance == this)
                instance = null;
        }

        public void PlayLaunchFeedback()
        {
            PlayLaunchFeedback(Vector3.up);
        }

        public void PlayLaunchFeedback(Vector3 launchWorldDir)
        {
            AddShake(0.055f, 0.12f);

            Vector3 recoilDir = launchWorldDir.sqrMagnitude > 0.0001f
                ? -launchWorldDir.normalized
                : Vector3.down;
            AddDirectionalKick(recoilDir, 0.09f, 0.13f);
        }

        private void AddDirectionalKick(Vector3 worldDir, float amplitude, float duration)
        {
            if (amplitude <= 0f || duration <= 0f)
                return;

            kickOffset = worldDir.normalized * Mathf.Min(maxShakeOffset, amplitude);
            kickDuration = duration;
            kickElapsed = 0f;
        }

        public void PlayWallBounceFeedback()
        {
            AddShake(0.04f, 0.12f);
        }

        public void PlayBonusBounceFeedback()
        {
            AddShake(0.085f, 0.16f);
            TriggerHitstop(0.016f);
        }

        public void PlayAttachFeedback(
            BallGrid grid,
            BallView attachedBall,
            Vector3 collisionPos,
            Vector3 projectileDirection,
            float gridSpacing)
        {
            AddShake(0.055f, 0.14f);
            GameAudioManager.PlayAttach();

            if (attachedBall != null && attachedBall.HasGridPosition && grid != null)
            {
                Vector3 dir = projectileDirection.sqrMagnitude > 0.0001f
                    ? projectileDirection.normalized
                    : Vector3.up;

                Vector3 slotWorld = grid.GetWorldPosition(attachedBall.GridPosition);
                Vector3 snapOffset = collisionPos - slotWorld;

                if (snapOffset.sqrMagnitude > gridSpacing * gridSpacing * 9f)
                    snapOffset = Vector3.ClampMagnitude(snapOffset, gridSpacing * 1.5f);

                attachedBall.transform.position = slotWorld + snapOffset;

                EnqueuePunch(
                    attachedBall,
                    grid,
                    dir,
                    Mathf.Max(0.04f, gridSpacing * 0.11f),
                    0.26f,
                    0f,
                    Mathf.Max(attachPopDuration, 0.26f),
                    isMagneticSnap: true,
                    snapStartOffset: snapOffset
                );
            }

            if (detachManager == null)
                detachManager = FindObjectOfType<BallDetachManager>();

            if (detachManager == null || !detachManager.HasActiveFalls)
            {
                TriggerGridRipple(
                    grid,
                    collisionPos,
                    projectileDirection,
                    gridSpacing * 2.3f,
                    gridSpacing * 0.085f,
                    0.06f,
                    attachedBall
                );
            }
        }

        public void PlayMatchFeedback(
            BallGrid grid,
            Vector3 popCenter,
            int matchedCount,
            int floatingCount,
            float gridSpacing)
        {
            int total = Mathf.Max(1, matchedCount + floatingCount);
            float comboFactor = Mathf.Clamp01((total - 3) / 9f);

            float shake = Mathf.Lerp(0.11f, 0.24f, comboFactor);
            AddShake(shake, Mathf.Lerp(0.18f, 0.28f, comboFactor));

            float hitstop = Mathf.Lerp(0.024f, 0.046f, comboFactor);
            TriggerHitstop(hitstop);
            GameAudioManager.PlayMatchPop(matchedCount);
        }

        public void PlayFloatingFeedback(int floatingCount)
        {
            if (floatingCount <= 0)
                return;

            float factor = Mathf.Clamp01(floatingCount / 10f);
            AddShake(Mathf.Lerp(0.06f, 0.14f, factor), 0.18f);
        }

        public void ClearBall(BallView ball)
        {
            if (ball == null)
                return;

            for (int i = activePunches.Count - 1; i >= 0; i--)
            {
                if (activePunches[i].ball != ball)
                    continue;

                RestorePunchEntry(activePunches[i]);
                RemovePunchAt(i);
            }
        }

        public void ClearAll()
        {
            for (int i = activePunches.Count - 1; i >= 0; i--)
            {
                RestorePunchEntry(activePunches[i]);
            }

            activePunches.Clear();
            CancelHitstop();
        }

        private void AddShake(float amplitude, float duration)
        {
            if (amplitude <= 0f || duration <= 0f)
                return;

            float remainingAmp = shakeElapsed < shakeDuration
                ? shakeAmplitude * (1f - shakeElapsed / Mathf.Max(0.01f, shakeDuration))
                : 0f;

            shakeAmplitude = Mathf.Min(maxShakeOffset, Mathf.Max(remainingAmp, amplitude));
            shakeDuration = Mathf.Max(shakeDuration - shakeElapsed, duration);
            shakeElapsed = 0f;
            shakeSeed += 17.31f;
        }

        private void TriggerHitstop(float duration)
        {
            if (!enableHitstop || duration <= 0f)
                return;

            if (Time.timeScale <= 0f)
                return;

            if (!hitstopActive && Time.timeScale < 0.99f)
                return;

            if (gameFlow == null)
                gameFlow = FindObjectOfType<BubbleGameFlow>();

            if (gameFlow != null && gameFlow.State != BubbleGameState.Playing)
                return;

            hitstopActive = true;
            hitstopRemaining = Mathf.Max(hitstopRemaining, duration);
            Time.timeScale = hitstopTimeScale;
        }

        private void CancelHitstop()
        {
            if (!hitstopActive)
                return;

            hitstopActive = false;
            hitstopRemaining = 0f;

            if (Time.timeScale > 0f && Time.timeScale < 0.99f)
                Time.timeScale = 1f;
        }

        private void TriggerGridRipple(
            BallGrid grid,
            Vector3 center,
            Vector3 directionalBias,
            float maxRadius,
            float maxRecoil,
            float maxScalePulse,
            BallView skipBall)
        {
            if (grid == null || maxRadius <= 0.01f)
                return;

            float maxRadiusSqr = maxRadius * maxRadius;
            Vector3 biasNorm = directionalBias.sqrMagnitude > 0.0001f
                ? directionalBias.normalized
                : Vector3.zero;

            for (int r = 0; r < grid.RowCount; r++)
            {
                for (int c = 0; c < grid.ColumnCount; c++)
                {
                    BallView ball = grid.GetBall(new GridPosition(r, c));

                    if (ball == null || ball == skipBall || !ball.HasGridPosition)
                        continue;

                    Vector3 worldPos = grid.GetWorldPosition(ball.GridPosition);
                    Vector3 delta = worldPos - center;
                    float distSqr = delta.sqrMagnitude;

                    if (distSqr > maxRadiusSqr)
                        continue;

                    float dist = Mathf.Sqrt(distSqr);
                    float falloff = 1f - dist / maxRadius;
                    falloff = falloff * falloff;

                    if (falloff <= 0.02f)
                        continue;

                    Vector3 radialDir = dist > 0.001f ? delta / dist : Vector3.up;
                    Vector3 dir = biasNorm != Vector3.zero
                        ? Vector3.Lerp(radialDir, biasNorm, 0.35f).normalized
                        : radialDir;

                    EnqueuePunch(
                        ball,
                        grid,
                        dir,
                        maxRecoil * falloff,
                        maxScalePulse * falloff,
                        dist * 0.022f,
                        rippleDuration
                    );
                }
            }
        }

        private void EnqueuePunch(
            BallView ball,
            BallGrid grid,
            Vector3 dir,
            float recoilAmplitude,
            float scaleAmplitude,
            float delay,
            float duration,
            bool isMagneticSnap = false,
            Vector3 snapStartOffset = default)
        {
            if (ball == null || grid == null)
                return;

            Vector3 baseScale = ball.transform.localScale;
            for (int i = 0; i < activePunches.Count; i++)
            {
                if (activePunches[i].ball == ball)
                {
                    baseScale = activePunches[i].baseScale;
                    RemovePunchAt(i);
                    break;
                }
            }

            BallPunchEntry entry = new BallPunchEntry
            {
                ball = ball,
                grid = grid,
                baseScale = baseScale,
                recoilDir = dir,
                snapStartOffset = snapStartOffset,
                recoilAmplitude = recoilAmplitude,
                scaleAmplitude = scaleAmplitude,
                delay = delay,
                elapsed = 0f,
                duration = Mathf.Max(0.05f, duration),
                isMagneticSnap = isMagneticSnap
            };

            activePunches.Add(entry);
        }

        private void Update()
        {
            if (!hitstopActive)
                return;

            if (Time.timeScale <= 0f)
            {
                hitstopActive = false;
                hitstopRemaining = 0f;
                return;
            }

            hitstopRemaining -= Time.unscaledDeltaTime;

            if (hitstopRemaining <= 0f)
                CancelHitstop();
        }

        private void LateUpdate()
        {
            UpdateCameraShake();
            UpdatePunches();
        }

        private void UpdateCameraShake()
        {
            if (targetCamera == null)
                targetCamera = Camera.main;

            if (targetCamera == null)
                return;

            if (lastAppliedCamOffset.sqrMagnitude > 0f)
            {
                targetCamera.transform.position -= lastAppliedCamOffset;
                lastAppliedCamOffset = Vector3.zero;
            }

            Vector3 totalOffset = Vector3.zero;

            if (shakeDuration > 0f && shakeElapsed < shakeDuration && shakeAmplitude > 0.0001f)
            {
                shakeElapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(shakeElapsed / shakeDuration);
                float decay = (1f - t) * (1f - t);

                float phase = shakeElapsed * shakeFrequency + shakeSeed;
                float ox = (Mathf.Sin(phase) + 0.5f * Mathf.Sin(phase * 2.13f)) * 0.66f;
                float oy = (Mathf.Cos(phase * 1.17f) + 0.5f * Mathf.Cos(phase * 2.41f)) * 0.66f;

                Vector3 localOffset = new Vector3(ox, oy, 0f) * (shakeAmplitude * decay);
                totalOffset += targetCamera.transform.TransformVector(localOffset);
            }

            if (kickDuration > 0f && kickElapsed < kickDuration && kickOffset.sqrMagnitude > 0.00001f)
            {
                kickElapsed += Time.unscaledDeltaTime;
                float kt = Mathf.Clamp01(kickElapsed / kickDuration);
                float kickCurve = Mathf.Sin(kt * Mathf.PI) * Mathf.Exp(-3.2f * kt);
                totalOffset += kickOffset * (kickCurve * 1.8f);
            }

            if (totalOffset.sqrMagnitude <= 0.000001f)
                return;

            targetCamera.transform.position += totalOffset;
            lastAppliedCamOffset = totalOffset;
        }

        private void RestoreCameraOffset()
        {
            if (targetCamera != null && lastAppliedCamOffset.sqrMagnitude > 0f)
            {
                targetCamera.transform.position -= lastAppliedCamOffset;
                lastAppliedCamOffset = Vector3.zero;
            }
        }

        private void UpdatePunches()
        {
            if (activePunches.Count == 0)
                return;

            float dt = Time.deltaTime;
            bool restoredAny = false;

            for (int i = activePunches.Count - 1; i >= 0; i--)
            {
                BallPunchEntry entry = activePunches[i];

                if (entry.ball == null ||
                    entry.grid == null ||
                    entry.ball.IsReleased ||
                    !entry.ball.gameObject.activeInHierarchy ||
                    !entry.ball.HasGridPosition)
                {
                    if (entry.ball != null && !entry.ball.IsReleased)
                        entry.ball.transform.localScale = entry.baseScale;

                    RemovePunchAt(i);
                    continue;
                }

                entry.elapsed += dt;

                if (entry.elapsed < entry.delay)
                {
                    activePunches[i] = entry;
                    continue;
                }

                float activeTime = entry.elapsed - entry.delay;
                float u = Mathf.Clamp01(activeTime / entry.duration);

                if (u >= 1f)
                {
                    RestorePunchEntry(entry);
                    RemovePunchAt(i);
                    restoredAny = true;
                    continue;
                }

                Vector3 anchorPos = entry.grid.GetWorldPosition(entry.ball.GridPosition);

                if (entry.isMagneticSnap)
                {
                    const float pullSplit = 0.42f;
                    if (u < pullSplit)
                    {
                        float p = u / pullSplit;
                        float pullEase = p * p * p;
                        Vector3 posOffset = Vector3.Lerp(entry.snapStartOffset, Vector3.zero, pullEase);
                        float stretch = 1f + 0.14f * Mathf.Sin(p * Mathf.PI);

                        entry.ball.transform.position = anchorPos + posOffset;
                        entry.ball.transform.localScale = entry.baseScale * stretch;
                    }
                    else
                    {
                        float s = (u - pullSplit) / (1f - pullSplit);
                        float posWave = Mathf.Sin(s * Mathf.PI * 2f) * Mathf.Exp(-4.5f * s);
                        float scaleWave = -Mathf.Sin(s * Mathf.PI * 2.2f) * Mathf.Exp(-5f * s) * (1f - s);

                        entry.ball.transform.position = anchorPos + entry.recoilDir * (entry.recoilAmplitude * posWave);
                        entry.ball.transform.localScale = entry.baseScale * (1f + entry.scaleAmplitude * scaleWave);
                    }
                }
                else
                {
                    float posWave = Mathf.Sin(u * Mathf.PI * 2f) * Mathf.Exp(-4.5f * u);
                    float scaleWave = Mathf.Sin(u * Mathf.PI * 2.5f) * Mathf.Exp(-5.5f * u) * (1f - u);

                    entry.ball.transform.position = anchorPos + entry.recoilDir * (entry.recoilAmplitude * posWave);
                    entry.ball.transform.localScale = entry.baseScale * (1f + entry.scaleAmplitude * scaleWave);
                }

                activePunches[i] = entry;
            }

            if (restoredAny)
                Physics.SyncTransforms();
        }

        private static void RestorePunchEntry(BallPunchEntry entry)
        {
            if (entry.ball == null || entry.ball.IsReleased)
                return;

            entry.ball.transform.localScale = entry.baseScale;

            if (entry.grid != null && entry.ball.HasGridPosition)
                entry.ball.transform.position = entry.grid.GetWorldPosition(entry.ball.GridPosition);
        }

        private void RemovePunchAt(int index)
        {
            int last = activePunches.Count - 1;
            if (index != last)
                activePunches[index] = activePunches[last];
            activePunches.RemoveAt(last);
        }
    }
}