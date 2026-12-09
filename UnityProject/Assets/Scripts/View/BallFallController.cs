
using System;
using UnityEngine;

namespace HexBubble
{
    [RequireComponent(typeof(Rigidbody))]
    [RequireComponent(typeof(Collider))]
    public class BallFallController : MonoBehaviour
    {
        [Header("方向引用")]
        [SerializeField]
        private HexGridLayout gridLayout;

        [Header("脱离冲击设置")]
        [Tooltip("球沿斜面法线脱离球阵的距离")]
        [SerializeField, Min(0f)]
        private float detachDistance = 0.22f;

        [Tooltip("脱离动作持续时间")]
        [SerializeField, Min(0.01f)]
        private float detachDuration = 0.18f;

        [Tooltip("脱离动画曲线，允许轻微超过目标位置后回落")]
        [SerializeField]
        private AnimationCurve detachCurve =
            new AnimationCurve(
                new Keyframe(0f, 0f),
                new Keyframe(0.7f, 1.08f),
                new Keyframe(1f, 1f)
            );

        [Tooltip("脱离结束时沿法线向外的冲击速度")]
        [SerializeField, Min(0f)]
        private float detachImpulse = 0.8f;

        [Tooltip("脱离时球体最大缩放倍率")]
        [SerializeField, Range(1f, 1.2f)]
        private float scalePulseMultiplier = 1.08f;

        [Header("斜面掉落设置")]
        [Tooltip("同色消除球脱离后的斜面向下速度")]
        [SerializeField, Min(0f)]
        private float downSlopeSpeed = 0.8f;

        [Tooltip("悬空球直接掉落的初始速度")]
        [SerializeField, Min(0f)]
        private float directFallSpeed = 0.4f;

        [Tooltip("初始滚动速度倍率")]
        [SerializeField, Min(0f)]
        private float rollingSpeedMultiplier = 0.65f;

        [Header("消除反馈")]
        [Tooltip("可选：消除时播放的粒子预制体")]
        [SerializeField]
        private ParticleSystem popEffectPrefab;

        [Tooltip("可选：消除音效")]
        [SerializeField]
        private AudioClip popClip;

        [Tooltip("播放音效的 AudioSource")]
        [SerializeField]
        private AudioSource audioSource;

        [SerializeField, Range(0f, 1f)]
        private float popVolume = 0.8f;

        [Header("掉落设置")]
        [SerializeField, Min(0.1f)]
        private float maxFallLifeTime = 45f;

        [SerializeField, Min(0f)]
        private float stuckDuration = 8f;

        [SerializeField, Min(0f)]
        private float stuckVelocityThreshold = 0.08f;

        [SerializeField, Min(0f)]
        private float stuckAngularThreshold = 0.08f;

        [Header("物理设置")]
        [SerializeField]
        private CollisionDetectionMode collisionMode =
            CollisionDetectionMode.ContinuousDynamic;

        [SerializeField]
        private RigidbodyInterpolation interpolation =
            RigidbodyInterpolation.Interpolate;

        [SerializeField]
        private float angularDragValue = 0.05f;

        private Rigidbody body;
        private Collider ballCollider;
        private BallView ballView;

        private float lifeTimer;
        private float stuckTimer;
        private float detachTimer;

        private bool isFalling;
        private bool isDetaching;

        private Vector3 detachStartPosition;
        private Vector3 detachTargetPosition;
        private Vector3 detachNormal;
        private Vector3 detachDownDirection;

        private Vector3 originalLocalScale;

        public event Action<BallView> OnFallFinished;

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            ballCollider = GetComponent<Collider>();
            ballView = GetComponent<BallView>();

            if (audioSource == null)
                audioSource = GetComponent<AudioSource>();

            originalLocalScale = transform.localScale;

            enabled = false;
        }

        private void EnsureReferences()
        {
            if (body == null)
                body = GetComponent<Rigidbody>();

            if (ballCollider == null)
                ballCollider = GetComponent<Collider>();

            if (ballView == null)
                ballView = GetComponent<BallView>();

            if (audioSource == null)
                audioSource = GetComponent<AudioSource>();

            if (gridLayout == null)
                gridLayout = FindObjectOfType<HexGridLayout>();

            if (gridLayout == null)
            {
                Debug.LogError(
                    $"[BallFallController] {name} 找不到 HexGridLayout！"
                );
            }
        }

        private Vector3 GetSurfaceNormal()
        {
            if (gridLayout == null)
                return Vector3.up;

            Vector3 normal = gridLayout.SurfaceNormal;

            if (normal.sqrMagnitude < 0.001f)
                return Vector3.up;

            return normal.normalized;
        }

        private Vector3 GetDownSlopeDirection()
        {
            Vector3 normal = GetSurfaceNormal();

            Vector3 downSlope = Vector3.ProjectOnPlane(
                Physics.gravity,
                normal
            );

            if (downSlope.sqrMagnitude < 0.001f)
                return Vector3.zero;

            return downSlope.normalized;
        }

        /// <summary>
        /// 同色球：先脱离球阵，再进入自然物理掉落。
        /// </summary>
        public void PopAndFall(Vector3 hitCenter)
        {
            EnsureReferences();

            if (isFalling)
                return;

            if (body == null || ballCollider == null)
                return;

            PrepareCollider();

            originalLocalScale = transform.localScale;

            detachNormal = GetSurfaceNormal();
            detachDownDirection = GetDownSlopeDirection();

            SetKinematicAndClearVelocity();

            detachStartPosition = body.position;

            detachTargetPosition =
                detachStartPosition +
                detachNormal * detachDistance;

            detachTimer = 0f;

            BeginFallState();

            isDetaching = true;

            PlayPopFeedback();
        }

        /// <summary>
        /// 悬空球直接进入物理掉落。
        /// </summary>
        public void FallDirectly()
        {
            EnsureReferences();

            if (isFalling)
                return;

            if (body == null || ballCollider == null)
                return;

            PrepareCollider();

            originalLocalScale = transform.localScale;

            BeginFallState();

            isDetaching = false;

            StartPhysicalFall(
                directFallSpeed,
                Vector3.zero
            );
        }

        private void BeginFallState()
        {
            isFalling = true;

            lifeTimer = maxFallLifeTime;
            stuckTimer = 0f;

            enabled = true;
        }

        private void PrepareCollider()
        {
            ballCollider.enabled = true;
            ballCollider.isTrigger = false;
        }

        private void SetKinematicAndClearVelocity()
        {
            body.isKinematic = false;

            body.velocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;

            body.useGravity = false;
            body.isKinematic = true;
            body.detectCollisions = true;
        }

        private void PlayPopFeedback()
        {
            if (popEffectPrefab != null)
            {
                ParticleSystem effect = Instantiate(
                    popEffectPrefab,
                    body.position,
                    Quaternion.LookRotation(detachNormal)
                );

                effect.Play();

                Destroy(effect.gameObject, 4f);
            }

            if (popClip != null && audioSource != null)
            {
                audioSource.PlayOneShot(popClip, popVolume);
            }
        }

        /// <summary>
        /// Kinematic 阶段：快速脱离球阵，产生轻微回弹。
        /// </summary>
        private void UpdateDetach()
        {
            detachTimer += Time.fixedDeltaTime;

            float duration = Mathf.Max(
                0.01f,
                detachDuration
            );

            float t = Mathf.Clamp01(
                detachTimer / duration
            );

            float curveValue = detachCurve != null
                ? detachCurve.Evaluate(t)
                : Mathf.SmoothStep(0f, 1f, t);

            Vector3 targetPosition = Vector3.LerpUnclamped(
                detachStartPosition,
                detachTargetPosition,
                curveValue
            );

            body.MovePosition(targetPosition);

            // 短暂的视觉冲击：从稍微放大逐渐恢复。
            float scaleFactor = Mathf.Lerp(
                scalePulseMultiplier,
                1f,
                t
            );

            transform.localScale =
                originalLocalScale * scaleFactor;

            if (t >= 1f)
            {
                body.position = detachTargetPosition;

                transform.localScale = originalLocalScale;

                isDetaching = false;

                // 脱离结束后，施加向外冲击和斜面向下速度。
                Vector3 outwardVelocity =
                    detachNormal * detachImpulse;

                StartPhysicalFall(
                    downSlopeSpeed,
                    outwardVelocity
                );
            }
        }

        /// <summary>
        /// 切换为 Dynamic，开启重力和自然滚动。
        /// </summary>
        private void StartPhysicalFall(
            float downSpeed,
            Vector3 outwardVelocity)
        {
            EnableDynamicGravity();

            Vector3 downDirection = GetDownSlopeDirection();
            Vector3 normal = GetSurfaceNormal();

            Vector3 initialVelocity =
                downDirection * downSpeed +
                outwardVelocity;

            body.velocity = initialVelocity;

            // 根据球体实际半径计算滚动角速度。
            float radius = 0.5f;

            SphereCollider sphere =
                GetComponent<SphereCollider>();

            if (sphere != null)
            {
                Vector3 scale = transform.lossyScale;

                float maxScale = Mathf.Max(
                    Mathf.Abs(scale.x),
                    Mathf.Abs(scale.y),
                    Mathf.Abs(scale.z)
                );

                radius = sphere.radius * maxScale;
            }

            radius = Mathf.Max(radius, 0.01f);

            Vector3 rotationAxis = Vector3.Cross(
                normal,
                initialVelocity
            );

            if (rotationAxis.sqrMagnitude > 0.001f)
            {
                body.angularVelocity =
                    rotationAxis / radius *
                    rollingSpeedMultiplier;
            }
        }

        private void EnableDynamicGravity()
        {
            body.isKinematic = false;

            body.useGravity = true;
            body.detectCollisions = true;

            body.collisionDetectionMode = collisionMode;
            body.interpolation = interpolation;
            body.angularDrag = angularDragValue;

            body.velocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;

            body.WakeUp();
        }

        private void FixedUpdate()
        {
            if (!isFalling)
                return;

            if (isDetaching)
            {
                UpdateDetach();
                return;
            }

            UpdateFreeFall();
        }

        private void UpdateFreeFall()
        {
            lifeTimer -= Time.fixedDeltaTime;

            if (lifeTimer <= 0f)
            {
                FinishFall();
                return;
            }

            CheckStuck();
        }

        private void CheckStuck()
        {
            bool isMoving =
                body.velocity.sqrMagnitude >
                stuckVelocityThreshold * stuckVelocityThreshold;

            bool isRotating =
                body.angularVelocity.sqrMagnitude >
                stuckAngularThreshold * stuckAngularThreshold;

            if (isMoving || isRotating)
            {
                stuckTimer = 0f;
                return;
            }

            stuckTimer += Time.fixedDeltaTime;

            if (stuckTimer >= stuckDuration)
                FinishFall();
        }

        /// <summary>
        /// 掉落结束，通知对象池回收。
        /// </summary>
        public void FinishFall()
        {
            if (!isFalling)
                return;

            isFalling = false;
            isDetaching = false;

            transform.localScale = originalLocalScale;

            enabled = false;

            if (ballView != null)
                OnFallFinished?.Invoke(ballView);
        }

        private void OnDisable()
        {
            isFalling = false;
            isDetaching = false;

            if (originalLocalScale != Vector3.zero)
                transform.localScale = originalLocalScale;
        }
    }
}
