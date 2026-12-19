using System;
using System.Collections.Generic;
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

        [Tooltip("基于命中中心的径向轻微炸开速度")]
        [SerializeField, Min(0f)]
        private float radialBurstSpeed = 1.1f;

        [Tooltip("脱离时球体最大缩放倍率")]
        [SerializeField, Range(1f, 1.35f)]
        private float scalePulseMultiplier = 1.24f;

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

        [Tooltip("悬空球直接掉落时的轻微小法线抬升速度，避免贴着木桌静摩擦卡住")]
        [SerializeField, Min(0f)]
        private float directFallOutwardImpulse = 0.45f;

        [Header("贴坡滚动手感")]
        [Tooltip("开启后限制脱离抬升高度和初速度，并施加贴坡力与低弹跳材质，让球贴着斜坡滚落而不是飞下来")]
        [SerializeField]
        private bool hugSlopeOnFall = true;

        [Tooltip("同色消除球沿法线弹出的最大距离倍率（相对球直径，落到球阵表面 0.866~1.0 滚落层）")]
        [SerializeField, Min(0f)]
        private float maxHugDetachDistance = 0.86f;

        [Tooltip("贴坡模式下法线弹出最大冲量（留出柔和弹性弧度）")]
        [SerializeField, Min(0f)]
        private float maxHugDetachImpulse = 0.35f;

        [Tooltip("贴坡模式下基于命中中心的最大径向散开速度（保持整齐队形）")]
        [SerializeField, Min(0f)]
        private float maxOrderlyRadialSpeed = 0.35f;

        [Tooltip("贴坡模式下斜面向下初始最大速度，留给重力自然加速滚动")]
        [SerializeField, Min(0f)]
        private float maxInitialDownSpeed = 2.0f;

        [Header("无支撑悬空球速度（略快于消除掉落，不影响律动）")]
        [Tooltip("无支撑悬空球掉落时的最小斜面向下初速度")]
        [SerializeField, Min(0f)]
        private float floatingMinDownSpeed = 2.4f;

        [Tooltip("无支撑悬空球正常落向底板的法向初始速度")]
        [SerializeField, Min(0f)]
        private float floatingDropToBoardSpeed = 2.4f;

        [Tooltip("无支撑悬空球穿过球阵下方进入底板通道的法向下沉速度")]
        [SerializeField, Min(0f)]
        private float passUnderSinkSpeed = 3.0f;

        [Tooltip("无支撑悬空球掉落时的额外斜面向下加速度（仅比自然重力略快，保持律动节奏）")]
        [SerializeField, Min(0f)]
        private float floatingExtraSlopeAcceleration = 2.2f;

        [Tooltip("球弹离球阵顶面较高时施加的拉回加速度，允许适度Q弹起伏但不飘飞")]
        [SerializeField, Min(0f)]
        private float slopeStickAcceleration = 8f;

        [Tooltip("弹起过高时的法向反弹上限，保留温和弹性起伏")]
        [SerializeField, Min(0.1f)]
        private float maxOutwardBounceSpeed = 2.8f;

        [Tooltip("在球阵缝隙正前方顶住下方网格球时的平滑爬坡速度")]
        [SerializeField, Min(0.1f)]
        private float climbOverGridSpeed = 2.6f;

        [Tooltip("轻量横向阻尼，允许顺着六边形球隙左右绕滚")]
        [SerializeField, Min(0f)]
        private float lateralDamping = 0.45f;

        [Tooltip("悬空球掉落时的横向阻尼（保持整组顺原本列向整齐滚下，避免多组混杂）")]
        [SerializeField, Min(0f)]
        private float floatingLateralDamping = 4.5f;

        [Tooltip("横向最大分速度")]
        [SerializeField, Min(0.1f)]
        private float maxLateralSpeed = 3.2f;

        [Tooltip("遇到下方球阵凹槽阻挡时，向两侧缝隙滑绕的速度")]
        [SerializeField, Min(0f)]
        private float pocketSlipImpulse = 1.65f;

        [Tooltip("在球阵上滚动时若被凹槽挡住，自动轻绕越过阻挡")]
        [SerializeField]
        private bool autoHopOverGridPockets = true;

        [Tooltip("持续按接触面切向速度同步滚动角速度")]
        [SerializeField]
        private bool syncAngularVelocityWithSlope = true;

        [Tooltip("开启后同色消除球忽略球阵内部空位与网格球碰撞，沿球阵顶面波浪包络律动跨到下方有球区，再落回底板")]
        [SerializeField]
        private bool bridgeMatchedOverGridGaps = true;

        [Tooltip("球阵顶面跨空位包络检测的横向通道半宽（相对球距）")]
        [SerializeField, Min(0.5f)]
        private float envelopeLaneHalfWidth = 1.15f;

        [Header("律动Q弹效果")]
        [Tooltip("碰撞弹跳时的压缩回弹时长")]
        [SerializeField, Min(0.05f)]
        private float squashDuration = 0.17f;

        [Tooltip("碰撞时的最大Q弹形变幅度")]
        [SerializeField, Range(0f, 0.35f)]
        private float maxSquashAmplitude = 0.22f;

        [Tooltip("滚动过程中的轻微弹性起伏强度，增强滚落律动感")]
        [SerializeField, Min(0f)]
        private float rollingBouncePhysicsBounciness = 0.68f;

        [Tooltip("开启后球在斜面/球阵表面滚动时会高频轻弹起伏，保持持续律动")]
        [SerializeField]
        private bool continuousRollingRhythm = true;

        [Tooltip("连续滚动律动节拍最小间隔（秒）")]
        [SerializeField, Min(0.04f)]
        private float rhythmBeatInterval = 0.09f;

        [Tooltip("每个律动节拍给球沿接触法线的轻弹速度")]
        [SerializeField, Min(0f)]
        private float rhythmHopSpeed = 2.05f;

        [Tooltip("轻弹滞空时施加的回落加速度，保证小弹跳快速落地并提高弹跳频率")]
        [SerializeField, Min(0f)]
        private float rhythmReturnGravity = 22f;

        [Tooltip("每个律动节拍触发的 Q 弹压缩幅度")]
        [SerializeField, Range(0f, 0.35f)]
        private float rhythmSquashAmplitude = 0.18f;

        [Header("掉落球间柔性防穿模（无刚体碰撞）")]
        [Tooltip("开启后保持 FallingBall 层之间无物理硬碰撞，同时通过平滑位置分离防止掉落球互相穿模重叠")]
        [SerializeField]
        private bool preventOverlapWithFallingBalls = true;

        [Tooltip("最小中心距倍率（相对两球半径之和，略大于 1 留出细微间隙）")]
        [SerializeField, Range(0.95f, 1.15f)]
        private float softSeparationPadding = 1.02f;

        [Tooltip("每步柔性分离系数（越大越快分开，但不产生碰撞反弹）")]
        [SerializeField, Range(0.1f, 1f)]
        private float softSeparationStiffness = 0.58f;

        [Tooltip("单物理帧允许的最大柔性分离位移")]
        [SerializeField, Min(0.02f)]
        private float maxSeparationStep = 0.24f;

        [Tooltip("沿接近方向柔和消去相对靠近速度的比例（只防重叠，不产生弹开）")]
        [SerializeField, Range(0f, 1f)]
        private float softSeparationVelocityDamp = 0.35f;

        [Tooltip("防穿模横向边界限制，避免把边缘球挤出左右竹框")]
        [SerializeField, Min(1f)]
        private float softSeparationMaxAbsX = 9.75f;

        [Header("掉落设置")]
        [SerializeField, Min(0.1f)]
        private float maxFallLifeTime = 15f;

        [SerializeField]
        private float minWorldY = -20f;

        [SerializeField, Min(0f)]
        private float stuckDuration = 2.0f;

        [SerializeField, Min(0f)]
        private float stuckVelocityThreshold = 0.08f;

        [SerializeField, Min(0f)]
        private float stuckAngularThreshold = 0.08f;

        [Header("物理设置")]
        [SerializeField]
        private CollisionDetectionMode collisionMode =
            CollisionDetectionMode.Discrete;

        [SerializeField]
        private RigidbodyInterpolation interpolation =
            RigidbodyInterpolation.None;

        [SerializeField]
        private float angularDragValue = 0.05f;

        private Rigidbody body;
        private Collider ballCollider;
        private BallView ballView;

        private float lifeTimer;
        private float stuckTimer;
        private float detachTimer;
        private float progressCheckTimer;
        private int stallEscapeCount;
        private Vector3 progressAnchor;

        private bool isFalling;
        private bool isDetaching;

        private Vector3 detachStartPosition;
        private Vector3 detachTargetPosition;
        private Vector3 detachNormal;
        private Vector3 detachDownDirection;
        private Vector3 detachRadialVelocity;

        private Vector3 originalLocalScale;
        private float? overrideMinWorldY;

        private float activeDetachDuration;
        private float activeScalePulse = 1f;
        private float activeDetachImpulse;
        private float activeDetachDownSpeed;
        private bool activeUseDetachCurve;

        private float cachedRollRadius = 0.5f;
        private Vector3 cachedSurfaceNormal = Vector3.up;
        private Vector3 cachedDownSlope = Vector3.down;
        private Vector3 cachedGridPlanePoint;
        private Vector3 contactNormalAccum;
        private int contactNormalCount;
        private bool hasBlockingGridContact;
        private bool isPassingUnderGrid;
        private bool isFloatingDrop;
        private bool keepOrderlyColumn;
        private bool useMatchedGridEnvelope;
        private BallGrid cachedGrid;

        private float squashTimer;
        private float squashStrength;
        private Vector3 squashWorldNormal = Vector3.up;
        private float rhythmCooldown;
        private float pegDeflectTimer;
        private float activeFallElapsed;

        private readonly List<Collider> ignoredGridColliders =
            new List<Collider>(32);

        private PhysicMaterial originalPhysicMaterial;
        private bool hasSavedPhysicMaterial;

        private static PhysicMaterial sharedRollingMaterial;
        private static readonly List<BallFallController> activeFallers =
            new List<BallFallController>(64);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearStaticStateOnLoad()
        {
            activeFallers.Clear();
        }

        public bool IsFalling => isFalling;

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
        /// 同色球：先脱离球阵，再沿球阵顶面律动跨空位滚落。
        /// </summary>
        public void PopAndFall(Vector3 hitCenter, BallGrid activeGrid = null)
        {
            EnsureReferences();

            if (isFalling)
                return;

            if (body == null || ballCollider == null)
                return;

            PrepareCollider();
            MeasureRollRadius();

            originalLocalScale = transform.localScale;
            detachNormal = GetSurfaceNormal();
            detachDownDirection = GetDownSlopeDirection();
            isPassingUnderGrid = false;
            isFloatingDrop = false;
            keepOrderlyColumn = false;
            RestoreIgnoredGridColliders();

            if (activeGrid != null)
                cachedGrid = activeGrid;
            else if (cachedGrid == null)
                cachedGrid = FindObjectOfType<BallGrid>();

            useMatchedGridEnvelope = hugSlopeOnFall && bridgeMatchedOverGridGaps && cachedGrid != null;
            if (useMatchedGridEnvelope)
                IgnoreActiveGridBalls(cachedGrid);

            SetKinematicAndClearVelocity();

            float ballDiameter = cachedRollRadius * 2f;
            float effectiveRadial = hugSlopeOnFall
                ? Mathf.Min(radialBurstSpeed, maxOrderlyRadialSpeed)
                : radialBurstSpeed;

            Vector3 radialOffset = Vector3.ProjectOnPlane(
                body.position - hitCenter,
                detachNormal
            );
            detachRadialVelocity = radialOffset.sqrMagnitude > 0.0001f
                ? radialOffset.normalized * effectiveRadial
                : Vector3.zero;

            overrideMinWorldY = null;

            float effectiveDist = hugSlopeOnFall
                ? Mathf.Min(detachDistance, maxHugDetachDistance * ballDiameter)
                : detachDistance;

            activeDetachDuration = hugSlopeOnFall
                ? Mathf.Min(detachDuration, 0.08f)
                : detachDuration;

            activeScalePulse = scalePulseMultiplier;
            activeDetachImpulse = hugSlopeOnFall
                ? Mathf.Min(detachImpulse, maxHugDetachImpulse)
                : detachImpulse;
            activeDetachDownSpeed = hugSlopeOnFall
                ? Mathf.Min(downSlopeSpeed, maxInitialDownSpeed)
                : downSlopeSpeed;
            activeUseDetachCurve = true;

            detachStartPosition = body.position;
            detachTargetPosition = detachStartPosition + detachNormal * effectiveDist;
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
            FallDirectly(directFallSpeed, null, false, null);
        }

        /// <summary>
        /// 悬空球掉落：正常情况下直接自然掉落；若下方有球阵阻挡，则忽略网格球碰撞并从球阵下方穿出滚落。
        /// </summary>
        public void FallDirectly(bool passUnderGrid, BallGrid activeGrid)
        {
            FallDirectly(directFallSpeed, null, passUnderGrid, activeGrid);
        }

        /// <summary>
        /// 按指定初始沿斜面速度（及可选回收高度阈值）直接进入物理掉落。
        /// </summary>
        public void FallDirectly(
            float customDownSpeed,
            float? customMinWorldY = null,
            bool passUnderGrid = false,
            BallGrid activeGrid = null,
            Vector3 extraVelocity = default,
            bool skipInitialBoardSink = false)
        {
            EnsureReferences();

            if (isFalling)
                return;

            if (body == null || ballCollider == null)
                return;

            PrepareCollider();
            MeasureRollRadius();

            originalLocalScale = transform.localScale;
            detachNormal = GetSurfaceNormal();
            detachDownDirection = GetDownSlopeDirection();
            isPassingUnderGrid = passUnderGrid;
            isFloatingDrop = true;
            keepOrderlyColumn = !skipInitialBoardSink;
            if (activeGrid != null)
                cachedGrid = activeGrid;
            else if (cachedGrid == null)
                cachedGrid = FindObjectOfType<BallGrid>();
            // 非下穿悬空球若滚落过程中横向偏到侧方静止球阵上，同样启用顶面包络平滑越过，杜绝与侧方静止球穿模
            useMatchedGridEnvelope = hugSlopeOnFall && bridgeMatchedOverGridGaps && cachedGrid != null && !isPassingUnderGrid;
            RestoreIgnoredGridColliders();

            if (isPassingUnderGrid)
                IgnoreActiveGridBalls(activeGrid);

            SetKinematicAndClearVelocity();

            detachRadialVelocity = Vector3.zero;
            overrideMinWorldY = customMinWorldY;

            activeDetachDownSpeed = Mathf.Max(Mathf.Max(0f, customDownSpeed), floatingMinDownSpeed);

            BeginFallState();
            if (customMinWorldY.HasValue)
                lifeTimer = Mathf.Max(lifeTimer, 12f);

            isDetaching = false;

            Vector3 initialNormalVel = Vector3.zero;
            if (!skipInitialBoardSink)
            {
                float sinkSpeed = isPassingUnderGrid ? passUnderSinkSpeed : floatingDropToBoardSpeed;
                initialNormalVel = -detachNormal * sinkSpeed;
            }

            StartPhysicalFall(
                activeDetachDownSpeed,
                initialNormalVel + extraVelocity
            );
        }

        private void BeginFallState()
        {
            isFalling = true;
            RegisterActiveFaller();

            lifeTimer = maxFallLifeTime;
            stuckTimer = 0f;
            progressCheckTimer = 0f;
            stallEscapeCount = 0;
            squashTimer = 0f;
            squashStrength = 0f;
            pegDeflectTimer = 0f;
            activeFallElapsed = 0f;

            enabled = true;
        }

        private void PrepareCollider()
        {
            ballCollider.enabled = true;
            ballCollider.isTrigger = false;

            if (!hasSavedPhysicMaterial)
            {
                originalPhysicMaterial = ballCollider.sharedMaterial;
                hasSavedPhysicMaterial = true;
            }

            if (hugSlopeOnFall)
                ballCollider.sharedMaterial = GetRollingPhysicMaterial();
        }

        private void SetKinematicAndClearVelocity()
        {
            if (ballView != null)
            {
                ballView.ResetBodyToKinematic(true);
            }
            else
            {
                if (body.isKinematic)
                    body.isKinematic = false;

                body.velocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.useGravity = false;
                body.collisionDetectionMode = CollisionDetectionMode.Discrete;
                body.interpolation = RigidbodyInterpolation.None;
                body.detectCollisions = true;
                body.isKinematic = true;
            }
        }

        private void PlayPopFeedback()
        {
            Color burstColor = ResolveBallColor();
            float burstRadius = 0.4f * Mathf.Max(0.1f, Mathf.Abs(originalLocalScale.x));
            BallFlightEffects.Get().PlayPopBurst(body.position, burstColor, burstRadius);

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

        private Color ResolveBallColor()
        {
            Renderer r = GetComponentInChildren<Renderer>();
            if (r == null || r.sharedMaterial == null)
                return Color.white;

            Material mat = r.sharedMaterial;
            if (mat.HasProperty("_Color"))
                return mat.GetColor("_Color");
            if (mat.HasProperty("_BaseColor"))
                return mat.GetColor("_BaseColor");
            return mat.color;
        }

        /// <summary>
        /// Kinematic 阶段：快速脱离球阵，产生轻微回弹。
        /// </summary>
        private void UpdateDetach()
        {
            detachTimer += Time.fixedDeltaTime;

            float duration = Mathf.Max(
                0.01f,
                activeDetachDuration
            );

            float t = Mathf.Clamp01(
                detachTimer / duration
            );

            float curveValue = (activeUseDetachCurve && detachCurve != null)
                ? detachCurve.Evaluate(t)
                : Mathf.SmoothStep(0f, 1f, t);

            Vector3 targetPosition = Vector3.LerpUnclamped(
                detachStartPosition,
                detachTargetPosition,
                curveValue
            );

            body.MovePosition(targetPosition);

            if (activeScalePulse > 1.001f)
            {
                float scaleFactor = Mathf.Lerp(
                    activeScalePulse,
                    1f,
                    t
                );

                transform.localScale =
                    originalLocalScale * scaleFactor;
            }

            if (t >= 1f)
            {
                transform.localScale = originalLocalScale;

                isDetaching = false;

                Vector3 outwardVelocity =
                    detachNormal * activeDetachImpulse +
                    detachRadialVelocity;

                StartPhysicalFall(
                    activeDetachDownSpeed,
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
            cachedSurfaceNormal = normal;
            cachedDownSlope = downDirection;
            cachedGridPlanePoint = gridLayout != null
                ? gridLayout.GetWorldPosition(new GridPosition(0, 0))
                : body.position;
            contactNormalAccum = Vector3.zero;
            contactNormalCount = 0;
            hasBlockingGridContact = false;

            Vector3 initialVelocity =
                downDirection * downSpeed +
                outwardVelocity;

            body.velocity = initialVelocity;

            MeasureRollRadius();
            progressAnchor = body.position;
            progressCheckTimer = 0f;
            stallEscapeCount = 0;
            // 统一节拍起跳相位，使同一组掉落球保持同步整齐的律动，不再按 InstanceID 随机乱跳
            rhythmCooldown = 0.03f;

            ApplyRollingSpin(normal, initialVelocity);
        }

        private void MeasureRollRadius()
        {
            float radius = 0.5f;

            SphereCollider sphere = ballCollider as SphereCollider;
            if (sphere == null)
                sphere = GetComponent<SphereCollider>();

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

            cachedRollRadius = Mathf.Max(radius, 0.01f);
        }

        private void IgnoreActiveGridBalls(BallGrid activeGrid)
        {
            // FallingBall 与 GridBall 已在 BallDetachManager.Awake 中通过 Physics.IgnoreLayerCollision 全局忽略，
            // 不再逐个遍历上千颗网格球调用 Physics.IgnoreCollision，彻底消除大量球同时掉落时的主线程卡顿。
            int fallingLayer = LayerMask.NameToLayer("FallingBall");
            int gridLayer = LayerMask.NameToLayer("GridBall");
            if (fallingLayer != -1 && gridLayer != -1 && Physics.GetIgnoreLayerCollision(gridLayer, fallingLayer))
                return;

            if (ballCollider == null)
                return;

            if (activeGrid == null)
                activeGrid = FindObjectOfType<BallGrid>();

            if (activeGrid == null)
                return;

            for (int r = 0; r < activeGrid.RowCount; r++)
            {
                for (int c = 0; c < activeGrid.ColumnCount; c++)
                {
                    BallView gridBall = activeGrid.GetBall(new GridPosition(r, c));
                    if (gridBall == null || gridBall == ballView)
                        continue;

                    Collider col = gridBall.GetComponent<Collider>();
                    if (col == null)
                        continue;

                    Physics.IgnoreCollision(ballCollider, col, true);
                    ignoredGridColliders.Add(col);
                }
            }
        }

        private void RestoreIgnoredGridColliders()
        {
            if (ignoredGridColliders.Count == 0)
                return;

            if (ballCollider != null)
            {
                for (int i = 0; i < ignoredGridColliders.Count; i++)
                {
                    Collider col = ignoredGridColliders[i];
                    if (col != null)
                        Physics.IgnoreCollision(ballCollider, col, false);
                }
            }

            ignoredGridColliders.Clear();
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (!isFalling || isDetaching || collision == null)
                return;

            if ((isPassingUnderGrid || useMatchedGridEnvelope) && collision.collider != null)
            {
                BallView hitBall = collision.collider.GetComponentInParent<BallView>();
                if (hitBall != null && hitBall.HasGridPosition)
                {
                    Physics.IgnoreCollision(ballCollider, collision.collider, true);
                    ignoredGridColliders.Add(collision.collider);
                    return;
                }
            }

            AccumulateSurfaceContact(collision);

            float impactSpeed = collision.relativeVelocity.magnitude;
            if (impactSpeed > 0.35f && collision.contactCount > 0)
            {
                float amp = Mathf.Lerp(0.07f, maxSquashAmplitude, Mathf.Clamp01(impactSpeed / 7.5f));
                TriggerSquashPulse(collision.GetContact(0).normal, amp);
            }
        }

        private void OnCollisionStay(Collision collision)
        {
            if (!isFalling || isDetaching || collision == null)
                return;

            if ((isPassingUnderGrid || useMatchedGridEnvelope) && collision.collider != null)
            {
                BallView hitBall = collision.collider.GetComponentInParent<BallView>();
                if (hitBall != null && hitBall.HasGridPosition)
                    return;
            }

            AccumulateSurfaceContact(collision);
        }

        private void AccumulateSurfaceContact(Collision collision)
        {
            BallView hitGridBall = collision.collider != null
                ? collision.collider.GetComponentInParent<BallView>()
                : null;
            bool isGridBall = hitGridBall != null && hitGridBall.HasGridPosition;

            int count = collision.contactCount;
            for (int i = 0; i < count; i++)
            {
                Vector3 n = collision.GetContact(i).normal;
                if (Vector3.Dot(n, cachedSurfaceNormal) > -0.25f)
                {
                    contactNormalAccum += n;
                    contactNormalCount++;
                }

                if (!isPassingUnderGrid &&
                    isGridBall &&
                    cachedDownSlope.sqrMagnitude > 0.001f &&
                    Vector3.Dot(n, cachedDownSlope) < -0.35f)
                {
                    hasBlockingGridContact = true;
                }
            }
        }

        /// <summary>
        /// 撞到木桩导流柱时调用：放开短时横向阻尼并保证侧向滑开，防止卡在木桩正上方。
        /// </summary>
        public void NotifyHitGuidePeg(Vector3 pushOutDir, float minLateralBoost, float outwardHopBoost)
        {
            if (!isFalling || isDetaching || body == null)
                return;

            pegDeflectTimer = 0.50f;

            if (cachedDownSlope.sqrMagnitude > 0.001f)
            {
                Vector3 lateralAxis = Vector3.Cross(cachedSurfaceNormal, cachedDownSlope).normalized;
                float contactLateral = Vector3.Dot(pushOutDir, lateralAxis);
                float curLateral = Vector3.Dot(body.velocity, lateralAxis);

                float sideSign;
                if (Mathf.Abs(contactLateral) > 0.2f)
                    sideSign = Mathf.Sign(contactLateral);
                else if (Mathf.Abs(curLateral) > 0.2f)
                    sideSign = Mathf.Sign(curLateral);
                else
                    sideSign = (GetInstanceID() & 1) == 0 ? 1f : -1f;

                if (Mathf.Abs(curLateral) < minLateralBoost || Mathf.Sign(curLateral) != sideSign)
                {
                    float targetLateral = sideSign * Mathf.Max(minLateralBoost, Mathf.Abs(curLateral));
                    body.velocity += lateralAxis * (targetLateral - curLateral);
                }

                float curDown = Vector3.Dot(body.velocity, cachedDownSlope);
                if (curDown < 2.2f)
                    body.velocity += cachedDownSlope * (2.2f - curDown);
            }

            if (outwardHopBoost > 0f)
            {
                float curOutward = Vector3.Dot(body.velocity, cachedSurfaceNormal);
                if (curOutward < outwardHopBoost)
                    body.velocity += cachedSurfaceNormal * (outwardHopBoost - curOutward);
            }

            TriggerSquashPulse(pushOutDir, maxSquashAmplitude);
        }

        private void TriggerSquashPulse(Vector3 worldNormal, float amplitude)
        {
            if (amplitude <= 0.001f)
                return;

            squashWorldNormal = worldNormal.sqrMagnitude > 0.001f
                ? worldNormal.normalized
                : Vector3.up;
            squashStrength = Mathf.Max(squashStrength * 0.72f, Mathf.Min(amplitude, maxSquashAmplitude));
            squashTimer = Mathf.Max(0.05f, squashDuration);
        }

        private void UpdateSquashVisual()
        {
            if (squashTimer <= 0f || squashStrength <= 0.001f)
                return;

            squashTimer -= Time.fixedDeltaTime;
            float duration = Mathf.Max(0.05f, squashDuration);
            float u = 1f - Mathf.Clamp01(squashTimer / duration);

            // 每帧把世界接触法线转到自转中的局部坐标系，确保滚动时始终垂直接触面Q弹压扁
            Vector3 localDir = transform.InverseTransformDirection(squashWorldNormal);
            if (localDir.sqrMagnitude < 0.0001f)
                localDir = Vector3.up;
            else
                localDir.Normalize();

            // 先压扁后回弹微拉长，阻尼更轻以减小每次弹性衰减
            float wave = -Mathf.Sin(u * Mathf.PI * 2.6f) * Mathf.Exp(-2.0f * u);
            float primaryScale = 1f + squashStrength * wave;
            float orthoScale = 1f - squashStrength * 0.48f * wave;

            Vector3 absAxis = new Vector3(
                Mathf.Abs(localDir.x),
                Mathf.Abs(localDir.y),
                Mathf.Abs(localDir.z)
            );
            Vector3 scaleMul = new Vector3(
                Mathf.Lerp(orthoScale, primaryScale, absAxis.x),
                Mathf.Lerp(orthoScale, primaryScale, absAxis.y),
                Mathf.Lerp(orthoScale, primaryScale, absAxis.z)
            );

            transform.localScale = Vector3.Scale(originalLocalScale, scaleMul);

            if (squashTimer <= 0f)
            {
                squashStrength = 0f;
                transform.localScale = originalLocalScale;
            }
        }

        private void ApplyRollingSpin(Vector3 normal, Vector3 velocity)
        {
            Vector3 tangentVel = Vector3.ProjectOnPlane(velocity, normal);
            if (tangentVel.sqrMagnitude < 0.001f)
                return;

            Vector3 rotationAxis = Vector3.Cross(normal, tangentVel);
            if (rotationAxis.sqrMagnitude > 0.0001f)
            {
                body.angularVelocity =
                    rotationAxis / cachedRollRadius *
                    Mathf.Max(0.2f, rollingSpeedMultiplier);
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

            activeFallElapsed += Time.fixedDeltaTime;

            if (isDetaching)
            {
                UpdateDetach();
                return;
            }

            UpdateFreeFall();
        }

        private void UpdateFreeFall()
        {
            float thresholdY = overrideMinWorldY ?? minWorldY;
            if (transform.position.y <= thresholdY)
            {
                FinishFall();
                return;
            }

            UpdateSquashVisual();

            if (pegDeflectTimer > 0f)
                pegDeflectTimer -= Time.fixedDeltaTime;

            float ballDiameter = cachedRollRadius * 2f;
            bool hasContact = contactNormalCount > 0;
            Vector3 activeContactNormal = hasContact && contactNormalAccum.sqrMagnitude > 0.0001f
                ? contactNormalAccum.normalized
                : cachedSurfaceNormal;
            float heightAbovePlane = Vector3.Dot(body.position - cachedGridPlanePoint, cachedSurfaceNormal);

            bool hasEnvelopeSupport = false;
            if (useMatchedGridEnvelope && cachedGrid != null &&
                cachedGrid.TryGetTopEnvelopeAhead(body.position, out float approxRow, envelopeLaneHalfWidth))
            {
                hasEnvelopeSupport = true;

                if (continuousRollingRhythm)
                    rhythmCooldown -= Time.fixedDeltaTime;

                float rowWave = Mathf.Abs(Mathf.Sin(approxRow * Mathf.PI));
                float targetEnvelopeHeight = Mathf.Lerp(0.90f, 1.00f, rowWave) * ballDiameter;
                float outwardVel = Vector3.Dot(body.velocity, cachedSurfaceNormal);

                if (heightAbovePlane <= targetEnvelopeHeight)
                {
                    // 托举在包络球面上，跨过下方空洞而不坠落卡死
                    if (targetEnvelopeHeight - heightAbovePlane > 0.0005f)
                        body.position += cachedSurfaceNormal * (targetEnvelopeHeight - heightAbovePlane);

                    if (outwardVel <= 0.25f)
                    {
                        float bounceTarget = continuousRollingRhythm
                            ? (rhythmCooldown <= 0f || -outwardVel > 0.35f
                                ? Mathf.Max(-outwardVel * rollingBouncePhysicsBounciness, rhythmHopSpeed)
                                : 0f)
                            : Mathf.Max(0f, -outwardVel * 0.25f);

                        if (bounceTarget > 0.01f)
                        {
                            body.velocity += cachedSurfaceNormal * (bounceTarget - outwardVel);
                            if (continuousRollingRhythm)
                            {
                                TriggerSquashPulse(cachedSurfaceNormal, rhythmSquashAmplitude);
                                rhythmCooldown = Mathf.Max(0.04f, rhythmBeatInterval);
                            }
                        }
                        else if (outwardVel < 0f)
                        {
                            body.velocity -= cachedSurfaceNormal * outwardVel;
                        }
                    }
                }
                else
                {
                    if (continuousRollingRhythm && rhythmReturnGravity > 0f)
                        body.AddForce(-cachedSurfaceNormal * rhythmReturnGravity, ForceMode.Acceleration);
                    else if (heightAbovePlane > ballDiameter * 1.25f && slopeStickAcceleration > 0f)
                        body.AddForce(-cachedSurfaceNormal * slopeStickAcceleration, ForceMode.Acceleration);
                }
            }
            else if (hugSlopeOnFall && !isPassingUnderGrid && !useMatchedGridEnvelope)
            {
                if (hasBlockingGridContact && heightAbovePlane < ballDiameter * 0.78f)
                {
                    // 在球阵缺口/木板平面正面顶住下方网格球：平滑爬上 0.866D 球阵表面滚落
                    Vector3 vel = body.velocity;
                    float curOutward = Vector3.Dot(vel, cachedSurfaceNormal);
                    if (curOutward < climbOverGridSpeed)
                        vel += cachedSurfaceNormal * (climbOverGridSpeed - curOutward);

                    if (cachedDownSlope.sqrMagnitude > 0.001f)
                    {
                        float curDown = Vector3.Dot(vel, cachedDownSlope);
                        if (curDown < 2.2f)
                            vel += cachedDownSlope * (2.2f - curDown);
                    }

                    body.velocity = vel;
                }
                else if (heightAbovePlane > ballDiameter * 1.25f)
                {
                    // 允许适当高度的 Q 弹跳跃起伏，飞得过高时温和拉回球面
                    if (slopeStickAcceleration > 0f)
                        body.AddForce(-cachedSurfaceNormal * slopeStickAcceleration, ForceMode.Acceleration);

                    float outwardSpeed = Vector3.Dot(body.velocity, cachedSurfaceNormal);
                    if (outwardSpeed > maxOutwardBounceSpeed)
                        body.velocity -= cachedSurfaceNormal * (outwardSpeed - maxOutwardBounceSpeed);
                }
            }

            if (hugSlopeOnFall && cachedDownSlope.sqrMagnitude > 0.001f)
            {
                if (isFloatingDrop && floatingExtraSlopeAcceleration > 0f)
                    body.AddForce(cachedDownSlope * floatingExtraSlopeAcceleration, ForceMode.Acceleration);

                Vector3 lateral = Vector3.Cross(cachedSurfaceNormal, cachedDownSlope).normalized;
                float lateralSpeed = Vector3.Dot(body.velocity, lateral);
                if (Mathf.Abs(lateralSpeed) > 0.001f)
                {
                    float effectiveLateralDamping = pegDeflectTimer > 0f
                        ? 0.25f
                        : (keepOrderlyColumn
                            ? Mathf.Max(lateralDamping, floatingLateralDamping)
                            : lateralDamping);
                    float nextLateral = lateralSpeed;
                    if (effectiveLateralDamping > 0f)
                        nextLateral *= 1f - Mathf.Clamp01(effectiveLateralDamping * Time.fixedDeltaTime);
                    if (Mathf.Abs(nextLateral) > maxLateralSpeed)
                        nextLateral = Mathf.Sign(nextLateral) * maxLateralSpeed;

                    body.velocity += lateral * (nextLateral - lateralSpeed);
                }
            }

            if (syncAngularVelocityWithSlope && (hasContact || hasEnvelopeSupport || body.velocity.sqrMagnitude > 0.05f))
            {
                ApplyRollingSpin(hasEnvelopeSupport ? cachedSurfaceNormal : activeContactNormal, body.velocity);
            }

            if (continuousRollingRhythm && !hasEnvelopeSupport)
            {
                rhythmCooldown -= Time.fixedDeltaTime;

                // 轻弹滞空阶段施加快速回落重力（覆盖底层木板通道及球阵表面），保持快落快弹的律动频率
                if (!hasContact && rhythmReturnGravity > 0f && (!hasBlockingGridContact || heightAbovePlane >= ballDiameter * 0.78f))
                {
                    bool safeToPullBack =
                        isFloatingDrop ||
                        isPassingUnderGrid ||
                        useMatchedGridEnvelope ||
                        heightAbovePlane < -ballDiameter * 0.45f ||
                        heightAbovePlane > ballDiameter * 0.85f;

                    if (safeToPullBack)
                        body.AddForce(-cachedSurfaceNormal * rhythmReturnGravity, ForceMode.Acceleration);
                }

                float downSpeedNow = cachedDownSlope.sqrMagnitude > 0.001f
                    ? Vector3.Dot(body.velocity, cachedDownSlope)
                    : body.velocity.magnitude;

                if (rhythmCooldown <= 0f && hasContact && downSpeedNow > 0.35f)
                {
                    float curNormalVel = Vector3.Dot(body.velocity, activeContactNormal);
                    if (curNormalVel < rhythmHopSpeed)
                        body.velocity += activeContactNormal * (rhythmHopSpeed - curNormalVel);

                    TriggerSquashPulse(activeContactNormal, rhythmSquashAmplitude);
                    rhythmCooldown = Mathf.Max(0.04f, rhythmBeatInterval);
                }
            }

            if (autoHopOverGridPockets && !isPassingUnderGrid && !useMatchedGridEnvelope && cachedDownSlope.sqrMagnitude > 0.001f)
            {
                progressCheckTimer += Time.fixedDeltaTime;
                if (progressCheckTimer >= 0.18f)
                {
                    progressCheckTimer = 0f;
                    float downProgress = Vector3.Dot(body.position - progressAnchor, cachedDownSlope);
                    progressAnchor = body.position;

                    if (downProgress >= 0.16f * ballDiameter)
                    {
                        stallEscapeCount = 0;
                    }
                    else
                    {
                        stallEscapeCount++;
                        if (stallEscapeCount >= 10)
                        {
                            FinishFall();
                            return;
                        }

                        Vector3 lateral = Vector3.Cross(cachedSurfaceNormal, cachedDownSlope).normalized;
                        float currentLateral = Vector3.Dot(body.velocity, lateral);
                        float sideSign = Mathf.Abs(currentLateral) > 0.08f
                            ? Mathf.Sign(currentLateral)
                            : (((GetInstanceID() + stallEscapeCount) & 1) == 0 ? 1f : -1f);

                        float boostScale = Mathf.Min(1.5f, 0.9f + stallEscapeCount * 0.15f);
                        body.velocity =
                            cachedDownSlope * (2.4f * boostScale) +
                            lateral * (sideSign * pocketSlipImpulse * boostScale) +
                            cachedSurfaceNormal * climbOverGridSpeed;
                    }
                }
            }

            contactNormalAccum = Vector3.zero;
            contactNormalCount = 0;
            hasBlockingGridContact = false;

            if (preventOverlapWithFallingBalls)
                ApplySoftBallSeparation();

            lifeTimer -= Time.fixedDeltaTime;

            if (lifeTimer <= 0f)
            {
                FinishFall();
                return;
            }

            CheckStuck();
        }

        private void RegisterActiveFaller()
        {
            if (!activeFallers.Contains(this))
                activeFallers.Add(this);
        }

        private void UnregisterActiveFaller()
        {
            activeFallers.Remove(this);
        }

        /// <summary>
        /// 是否仍有掉落球停留在球阵底部安全距离以内。
        /// 只要所有掉落球都离开球阵底部超过指定球径倍率（或超过最大阻塞时间兜底），就允许发射下一颗。
        /// </summary>
        public static bool HasFallerNearGrid(
            BallGrid activeGrid,
            float fallbackRadius,
            float clearanceDiameters = 2.0f,
            float maxBlockSeconds = 0.6f)
        {
            int count = activeFallers.Count;
            if (count == 0)
                return false;

            // 先确定斜面法线和向下的斜坡方向
            Vector3 normal = Vector3.up;

            for (int i = 0; i < count; i++)
            {
                BallFallController f = activeFallers[i];
                if (f != null && f.isFalling && f.gridLayout != null)
                {
                    normal = f.gridLayout.SurfaceNormal;
                    break;
                }
            }

            if (normal.sqrMagnitude < 0.001f)
                normal = Vector3.up;
            normal.Normalize();

            Vector3 downSlope = Vector3.ProjectOnPlane(Physics.gravity, normal);
            if (downSlope.sqrMagnitude < 0.001f)
                downSlope = Vector3.down;
            else
                downSlope.Normalize();

            // 找出当前球阵最靠下（沿 downSlope 投影最大）的那颗球的位置作为基准线
            bool hasGridBottom = false;
            float gridBottomProj = float.NegativeInfinity;

            if (activeGrid != null)
            {
                // 从最底行向上找第一个非空行即停止，复杂度从 O(1000) 降到 O(20)
                for (int r = activeGrid.RowCount - 1; r >= 0; r--)
                {
                    bool rowFound = false;
                    for (int c = 0; c < activeGrid.ColumnCount; c++)
                    {
                        BallView b = activeGrid.GetBall(new GridPosition(r, c));
                        if (b == null || b.IsReleased)
                            continue;

                        rowFound = true;
                        float proj = Vector3.Dot(b.transform.position, downSlope);
                        if (!hasGridBottom || proj > gridBottomProj)
                        {
                            hasGridBottom = true;
                            gridBottomProj = proj;
                        }
                    }

                    if (rowFound)
                        break;
                }
            }

            // 球阵已经清空时，不阻挡（交由结算逻辑处理）
            if (!hasGridBottom)
                return false;

            float diameter = Mathf.Max(0.1f, fallbackRadius * 2f);
            float requiredClearance = diameter * Mathf.Max(0f, clearanceDiameters);

            for (int i = 0; i < count; i++)
            {
                BallFallController f = activeFallers[i];
                if (f == null || !f.isFalling || f.body == null)
                    continue;

                // 超过最大阻塞时间直接放行，避免个别球被木桩/凹槽挡住导致手感卡死
                if (maxBlockSeconds > 0f && f.activeFallElapsed >= maxBlockSeconds)
                    continue;

                // 刚脱离球阵的瞬间先短暂锁一下
                if (f.isDetaching)
                    return true;

                float ballProj = Vector3.Dot(f.body.position, downSlope);
                if (ballProj - gridBottomProj < requiredClearance)
                    return true;
            }

            return false;
        }

        private static float lastSoftSeparationFixedTime = -1f;

        /// <summary>
        /// 高效单遍成对防穿模（每个物理帧只执行一次 i &lt; j 成对遍历 + AABB 快速剔除）：
        /// 消除球与悬空掉落球之间始终保持不穿模，且不重复计算、不做 36 颗硬截断，兼顾不穿模与高帧率。
        /// </summary>
        private void ApplySoftBallSeparation()
        {
            float now = Time.fixedTime;
            if (Mathf.Approximately(lastSoftSeparationFixedTime, now))
                return;
            lastSoftSeparationFixedTime = now;

            int count = activeFallers.Count;
            if (count <= 1)
                return;

            Vector3 normal = cachedSurfaceNormal.sqrMagnitude > 0.001f
                ? cachedSurfaceNormal
                : Vector3.up;
            Vector3 downSlope = cachedDownSlope.sqrMagnitude > 0.001f
                ? cachedDownSlope
                : Vector3.down;
            Vector3 lateral = Vector3.Cross(normal, downSlope);
            lateral = lateral.sqrMagnitude > 0.0001f ? lateral.normalized : Vector3.right;

            float maxStep = Mathf.Max(0.02f, maxSeparationStep);
            float maxAbsX = softSeparationMaxAbsX;
            float padding = softSeparationPadding;
            float stiffness = softSeparationStiffness;
            float velDamp = softSeparationVelocityDamp;

            for (int i = 0; i < count - 1; i++)
            {
                BallFallController a = activeFallers[i];
                if (a == null || !a.isFalling || a.isDetaching || a.body == null || !a.preventOverlapWithFallingBalls)
                    continue;

                Vector3 posA = a.body.position;
                float rA = a.cachedRollRadius;

                for (int j = i + 1; j < count; j++)
                {
                    BallFallController b = activeFallers[j];
                    if (b == null || !b.isFalling || b.isDetaching || b.body == null || !b.preventOverlapWithFallingBalls)
                        continue;

                    Vector3 posB = b.body.position;
                    float minDist = (rA + b.cachedRollRadius) * padding;

                    // 极速 1D AABB 预剔除（95% 不重叠球对 2 次减法直接跳过）
                    float dx = posA.x - posB.x;
                    if (dx >= minDist || dx <= -minDist)
                        continue;
                    float dy = posA.y - posB.y;
                    if (dy >= minDist || dy <= -minDist)
                        continue;
                    float dz = posA.z - posB.z;
                    if (dz >= minDist || dz <= -minDist)
                        continue;

                    float sqrDist = dx * dx + dy * dy + dz * dz;
                    if (sqrDist >= minDist * minDist)
                        continue;

                    float dist = Mathf.Sqrt(sqrDist);
                    float overlap = minDist - dist;
                    Vector3 delta = new Vector3(dx, dy, dz);

                    Vector3 planar = Vector3.ProjectOnPlane(delta, normal);
                    Vector3 sepDir;
                    if (planar.sqrMagnitude > 0.0001f)
                    {
                        sepDir = planar.normalized;
                    }
                    else
                    {
                        float side = a.GetInstanceID() > b.GetInstanceID() ? 1f : -1f;
                        sepDir = lateral * side;
                    }

                    // 追尾时轻微左右错开，避免把后球顶回坡上
                    float slopeAlign = Vector3.Dot(sepDir, downSlope);
                    float lateralAlign = Vector3.Dot(sepDir, lateral);
                    if (Mathf.Abs(slopeAlign) > 0.72f && Mathf.Abs(lateralAlign) < 0.32f)
                    {
                        float side = a.GetInstanceID() > b.GetInstanceID() ? 1f : -1f;
                        sepDir = (sepDir + lateral * (side * 0.55f)).normalized;
                    }

                    float pushMag = Mathf.Min(maxStep, overlap * 0.5f * stiffness);
                    Vector3 push = sepDir * pushMag;

                    Vector3 nextA = posA + push;
                    Vector3 nextB = posB - push;
                    if (Mathf.Abs(nextA.x) > maxAbsX && Mathf.Abs(nextA.x) > Mathf.Abs(posA.x))
                        nextA.x = Mathf.Clamp(nextA.x, -maxAbsX, maxAbsX);
                    if (Mathf.Abs(nextB.x) > maxAbsX && Mathf.Abs(nextB.x) > Mathf.Abs(posB.x))
                        nextB.x = Mathf.Clamp(nextB.x, -maxAbsX, maxAbsX);

                    a.body.position = nextA;
                    b.body.position = nextB;
                    posA = nextA;

                    if (velDamp > 0f)
                    {
                        Vector3 velA = a.body.velocity;
                        Vector3 velB = b.body.velocity;
                        float approach = Vector3.Dot(velB - velA, sepDir);
                        if (approach > 0f)
                        {
                            Vector3 velFix = sepDir * Mathf.Min(2.5f, approach * 0.5f * velDamp);
                            a.body.velocity = velA + velFix;
                            b.body.velocity = velB - velFix;
                        }
                    }
                }
            }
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
            UnregisterActiveFaller();

            if (!isFalling)
                return;

            isFalling = false;
            isDetaching = false;
            isPassingUnderGrid = false;
            isFloatingDrop = false;
            keepOrderlyColumn = false;
            useMatchedGridEnvelope = false;
            overrideMinWorldY = null;
            detachRadialVelocity = Vector3.zero;
            contactNormalAccum = Vector3.zero;
            contactNormalCount = 0;
            hasBlockingGridContact = false;
            squashTimer = 0f;
            squashStrength = 0f;
            pegDeflectTimer = 0f;
            activeFallElapsed = 0f;

            RestoreIgnoredGridColliders();
            RestoreColliderMaterial();
            transform.localScale = originalLocalScale;

            enabled = false;

            Action<BallView> callback = OnFallFinished;
            OnFallFinished = null;

            if (ballView != null)
                callback?.Invoke(ballView);
        }

        /// <summary>
        /// 对象池回收或取出时重置掉落状态与事件订阅。
        /// </summary>
        public void ResetForPool()
        {
            UnregisterActiveFaller();
            isFalling = false;
            isDetaching = false;
            isPassingUnderGrid = false;
            isFloatingDrop = false;
            keepOrderlyColumn = false;
            useMatchedGridEnvelope = false;
            overrideMinWorldY = null;
            detachRadialVelocity = Vector3.zero;
            contactNormalAccum = Vector3.zero;
            contactNormalCount = 0;
            hasBlockingGridContact = false;
            squashTimer = 0f;
            squashStrength = 0f;
            pegDeflectTimer = 0f;
            activeFallElapsed = 0f;
            OnFallFinished = null;

            RestoreIgnoredGridColliders();
            RestoreColliderMaterial();

            if (originalLocalScale != Vector3.zero)
                transform.localScale = originalLocalScale;

            enabled = false;
        }

        private void OnDisable()
        {
            UnregisterActiveFaller();
            isFalling = false;
            isDetaching = false;
            isPassingUnderGrid = false;
            isFloatingDrop = false;
            keepOrderlyColumn = false;
            useMatchedGridEnvelope = false;
            overrideMinWorldY = null;
            detachRadialVelocity = Vector3.zero;
            contactNormalAccum = Vector3.zero;
            contactNormalCount = 0;
            hasBlockingGridContact = false;
            squashTimer = 0f;
            squashStrength = 0f;
            pegDeflectTimer = 0f;
            activeFallElapsed = 0f;

            RestoreIgnoredGridColliders();
            RestoreColliderMaterial();

            if (originalLocalScale != Vector3.zero)
                transform.localScale = originalLocalScale;
        }

        private void OnDestroy()
        {
            UnregisterActiveFaller();
        }

        private void RestoreColliderMaterial()
        {
            if (hasSavedPhysicMaterial && ballCollider != null)
                ballCollider.sharedMaterial = originalPhysicMaterial;
        }

        private PhysicMaterial GetRollingPhysicMaterial()
        {
            if (sharedRollingMaterial != null)
            {
                sharedRollingMaterial.bounciness = rollingBouncePhysicsBounciness;
                return sharedRollingMaterial;
            }

            sharedRollingMaterial = new PhysicMaterial("BallRollingPhysics(Runtime)")
            {
                dynamicFriction = 0.02f,
                staticFriction = 0.005f,
                bounciness = rollingBouncePhysicsBounciness,
                frictionCombine = PhysicMaterialCombine.Minimum,
                bounceCombine = PhysicMaterialCombine.Minimum
            };

            return sharedRollingMaterial;
        }
    }
}