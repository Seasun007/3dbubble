using System.Collections.Generic;
using UnityEngine;

namespace HexBubble
{
    /// <summary>
    /// 瞄准线预测器。
    ///
    /// 职责：
    ///   1. 用和实际飞行完全一致的算法（BallFlightSolver + SphereCast）推演轨迹；
    ///   2. 普通球阵：命中即停止（会被吸附）；
    ///   3. 奖励球：当作墙壁做镜面反弹，继续往后预测；
    ///   4. 用「点 + 直线」几何画轨迹，碰撞点 / 落点用更大的点表示；
    ///   5. 颜色直接取当前发射球色烘进顶点色，不依赖任何线材质。
    /// </summary>
    [RequireComponent(typeof(LineRenderer))]
    public class TrajectoryPredictor : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private AimPlaneController planeController;
        [SerializeField] private LineRenderer line;

        [Tooltip("碰撞点 / 落点标记的渲染器，留空则自动在本物体上创建")]
        [SerializeField] private AimMarkRenderer markRenderer;

        [Tooltip("当前主球颜色来源。留空则自动查找场景中的 BallLauncher")]
        [SerializeField] private BallLauncher launcher;

        [Tooltip("可选：用于预判并高亮显示碰球后的吸附目标格")]
        [SerializeField] private BallGrid grid;

        [Tooltip("可选：用于与实际吸附完全一致的目标格预测。留空则自动查找")]
        [SerializeField] private ColorAttachSystem attachSystem;

        [Tooltip("可选：用于判断命中是否直接触发同色消除。留空则自动查找")]
        [SerializeField] private BallMatchManager matchManager;

        [Header("Prediction")]
        [SerializeField] private float sampleDistance = 0.05f;
        [SerializeField] private int maxSamples = 600;

        [Header("Wall")]
        [SerializeField] private float minX = -14f;
        [SerializeField] private float maxX = 14f;
        [SerializeField] private bool bounceEnabled = true;

        [Tooltip("墙壁 + 奖励球的总反弹次数上限，需与 BallLauncher.maxWallBounceCount 一致")]
        [SerializeField] private int maxBounceCount = 3;

        [Header("Collision")]
        [SerializeField] private LayerMask ballLayers;

        [Header("Color")]
        [Tooltip("取不到球色时使用的兜底颜色")]
        [SerializeField] private Color fallbackColor = Color.white;

        [Tooltip("在球色基础上向白色提亮，1 = 完全使用球色")]
        [SerializeField, Range(1f, 2f)] private float colorBrightness = 1.15f;

        [Tooltip("瞄准线整体透明度")]
        [SerializeField, Range(0.05f, 1f)] private float lineAlpha = 0.95f;

        [Tooltip("撞到奖励球时的标记颜色，区别于普通碰撞点")]
        [SerializeField] private Color bonusHitColor =
            new Color(1f, 0.82f, 0.25f, 1f);

        [Header("Dots And Lines")]
        [Tooltip("直线宽度，相对发射球半径。0.18 约为 2.7 像素 @1080p，低于 0.1 会细到看不清")]
        [SerializeField, Range(0.005f, 0.5f)] private float lineThicknessScale = 0.18f;

        [Tooltip("沿轨迹等距小点的间距（世界单位）")]
        [SerializeField, Min(0.05f)] private float pathDotSpacing = 0.36f;

        [Tooltip("沿线小点半径，相对发射球半径。应略大于线宽才看得出来")]
        [SerializeField, Range(0.01f, 0.5f)] private float pathDotScale = 0.15f;

        [Tooltip("沿线小点数量上限，防止超长轨迹生成过多几何")]
        [SerializeField, Min(8)] private int maxPathDots = 320;

        [Header("Key Points")]
        [Tooltip("碰撞点的大点半径，相对发射球半径")]
        [SerializeField, Range(0.05f, 1.5f)] private float hitDotScale = 0.30f;

        [Tooltip("落点的大点半径，要比碰撞点更大")]
        [SerializeField, Range(0.05f, 1.5f)] private float landDotScale = 0.48f;

        [Tooltip("大点外圈半透明光晕的放大倍数，1 = 不画光晕")]
        [SerializeField, Range(1f, 3f)] private float keyDotGlowScale = 1.5f;

        [Header("Glow & Animation Style")]
        [Tooltip("核心光束最小世界宽度，保证在远视角下依然足够粗壮醒目")]
        [SerializeField, Range(0.05f, 0.5f)] private float minCoreLineWidth = 0.16f;

        [Tooltip("线条视觉加粗倍率，确保在不同分辨率下清晰醒目")]
        [SerializeField, Range(1f, 12f)] private float visualWidthBoost = 6.5f;

        [Tooltip("外层柔光宽度相对核心线宽的倍率")]
        [SerializeField, Range(1.2f, 5f)] private float glowWidthMultiplier = 2.8f;

        [Tooltip("外层柔光透明度")]
        [SerializeField, Range(0f, 1f)] private float glowAlpha = 0.35f;

        [Tooltip("沿瞄准线流动光点的推进速度（世界单位/秒）")]
        [SerializeField, Min(0f)] private float beadFlowSpeed = 2.2f;

        [Tooltip("是否在碰撞球旁高亮显示预测吸附的目标六角格")]
        [SerializeField] private bool showSnapPreview = true;

        /// <summary>轨迹折线点缓存（仅保存关键折点，避免百段重叠接缝）。</summary>
        private readonly List<Vector3> points = new List<Vector3>(16);

        /// <summary>侧墙反弹点缓存（用于绘制墙面反弹光环）。</summary>
        private readonly List<Vector3> wallBouncePoints = new List<Vector3>(8);

        /// <summary>每个碰撞点的世界坐标。</summary>
        private readonly List<Vector3> hitPoints = new List<Vector3>(8);

        /// <summary>每个碰撞点是否为奖励球（用于区分标记颜色）。</summary>
        private readonly List<bool> hitIsBonus = new List<bool>(8);

        private readonly List<GridPosition> neighborBuffer = new List<GridPosition>(6);
        private readonly RaycastHit[] hitBuffer = new RaycastHit[16];

        private bool hasSnapTarget;
        private Vector3 snapTargetWorld;
        private bool snapIsMatch;
        private bool hasHitGridBall;
        private bool hasMatchedHitBall;
        private Vector3 hitGridBallWorld;

        private void Awake()
        {
            // 旧的 LineRenderer 只保留为场景遗留引用，彻底停用：
            // 它挂的是内置 Default-Line 材质，不保证采用顶点色，
            // 所以 startColor / endColor 写进去也未必能让线跟随球色。
            // 现在整条轨迹改由 AimMarkRenderer 用点线几何绘制。
            if (line == null)
                line = GetComponent<LineRenderer>();

            if (line != null)
            {
                line.positionCount = 0;
                line.enabled = false;
            }

            if (markRenderer == null)
                markRenderer = GetComponent<AimMarkRenderer>();

            if (markRenderer == null)
                markRenderer = gameObject.AddComponent<AimMarkRenderer>();

            if (launcher == null)
                launcher = FindObjectOfType<BallLauncher>();

            if (grid == null)
                grid = FindObjectOfType<BallGrid>();

            if (attachSystem == null)
                attachSystem = FindObjectOfType<ColorAttachSystem>();

            if (matchManager == null)
                matchManager = FindObjectOfType<BallMatchManager>();

            Hide();
        }

        // 保留旧接口，方便其他脚本继续调用
        public void Show(Vector2 start, Vector2 direction)
        {
            Show(start, direction, 0.4f);
        }

        // 新接口：使用发射球的真实碰撞半径
        public void Show(
            Vector2 start,
            Vector2 direction,
            float projectileRadius)
        {
            if (planeController == null ||
                markRenderer == null ||
                direction.sqrMagnitude < 0.0001f)
            {
                Hide();
                return;
            }

            direction.Normalize();

            float radius = Mathf.Max(0.001f, projectileRadius);

            // 直接同步 BallLauncher 的权威物理参数，杜绝预测器与发射器参数漂移
            float activeMinX = launcher != null ? launcher.WallMinX : minX;
            float activeMaxX = launcher != null ? launcher.WallMaxX : maxX;
            int activeMaxBounce = launcher != null ? launcher.MaxWallBounceCount : maxBounceCount;
            LayerMask activeBallLayers = launcher != null ? launcher.BallLayers : ballLayers;
            float activeMaxTravel = launcher != null
                ? launcher.MaxTravelDistance
                : sampleDistance * maxSamples;

            // 球心不能越过墙壁边界
            float safeMinX = activeMinX + radius;
            float safeMaxX = activeMaxX - radius;

            if (safeMinX >= safeMaxX)
            {
                Hide();
                return;
            }

            Vector2 position = start;
            int bounceCount = 0;
            float travelled = 0f;

            points.Clear();
            wallBouncePoints.Clear();
            hitPoints.Clear();
            hitIsBonus.Clear();
            hasSnapTarget = false;
            snapIsMatch = false;
            hasHitGridBall = false;
            hasMatchedHitBall = false;

            // 物理推演仍走平面坐标；但绘制起点改用主球的真实世界位置。
            // WorldToPlane 会丢掉相对 aimPlane 的 z（本场景约 0.96），
            // 直接用 PlaneToWorld 的结果会让屏幕上的起点偏出球心。
            Vector3 startWorld = planeController.PlaneToWorld(position);

            if (launcher != null)
                startWorld = launcher.GetLaunchWorldPosition();

            points.Add(startWorld);

            Vector3 lastSampleWorld = startWorld;
            bool endedOnExplicitPoint = false;
            float stepSize = Mathf.Max(0.01f, sampleDistance);

            for (int i = 0; i < maxSamples && travelled < activeMaxTravel; i++)
            {
                Vector2 previousPosition = position;
                int bounceBefore = bounceCount;
                float currentStep = Mathf.Min(stepSize, activeMaxTravel - travelled);

                // 与实际发射使用同一个移动和反弹算法
                BallFlightSolver.Step(
                    ref position,
                    ref direction,
                    currentStep,
                    safeMinX,
                    safeMaxX,
                    bounceEnabled,
                    activeMaxBounce,
                    ref bounceCount,
                    out bool bouncedWall,
                    out Vector2 wallHitPlane,
                    out _,
                    out bool hitWallLimit
                );

                Vector3 previousWorld =
                    planeController.PlaneToWorld(previousPosition);

                Vector3 nextWorld =
                    planeController.PlaneToWorld(position);

                if (bouncedWall || hitWallLimit)
                {
                    int bounceAfterWall = bounceCount;
                    Vector3 wallHitWorld =
                        planeController.PlaneToWorld(wallHitPlane);

                    Vector3 firstSeg = wallHitWorld - previousWorld;
                    float firstDist = firstSeg.magnitude;

                    if (firstDist > 0.00001f)
                    {
                        // 撞墙前段先恢复为未撞墙的反弹次数，与 ProjectileController 严格一致
                        bounceCount = bounceBefore;
                        bool hitBeforeWall = TryHandleSegmentBallHit(
                            previousWorld,
                            firstSeg / firstDist,
                            firstDist,
                            radius,
                            activeBallLayers,
                            activeMaxBounce,
                            ref position,
                            ref direction,
                            ref bounceCount,
                            out bool shouldStop);

                        if (hitBeforeWall)
                        {
                            lastSampleWorld = points[points.Count - 1];
                            travelled += currentStep;
                            if (shouldStop)
                            {
                                endedOnExplicitPoint = true;
                                break;
                            }
                            continue;
                        }
                    }

                    bounceCount = bounceAfterWall;
                    points.Add(wallHitWorld);
                    wallBouncePoints.Add(wallHitWorld);
                    lastSampleWorld = wallHitWorld;

                    if (hitWallLimit)
                    {
                        endedOnExplicitPoint = true;
                        break;
                    }

                    Vector3 secondSeg = nextWorld - wallHitWorld;
                    float secondDist = secondSeg.magnitude;

                    if (secondDist > 0.00001f)
                    {
                        bool hitAfterWall = TryHandleSegmentBallHit(
                            wallHitWorld,
                            secondSeg / secondDist,
                            secondDist,
                            radius,
                            activeBallLayers,
                            activeMaxBounce,
                            ref position,
                            ref direction,
                            ref bounceCount,
                            out bool shouldStop);

                        if (hitAfterWall)
                        {
                            lastSampleWorld = points[points.Count - 1];
                            travelled += currentStep;
                            if (shouldStop)
                            {
                                endedOnExplicitPoint = true;
                                break;
                            }
                            continue;
                        }
                    }

                    lastSampleWorld = nextWorld;
                }
                else
                {
                    Vector3 movement = nextWorld - previousWorld;
                    float distance = movement.magnitude;

                    if (distance <= 0.00001f)
                        break;

                    if (TryHandleSegmentBallHit(
                            previousWorld,
                            movement / distance,
                            distance,
                            radius,
                            activeBallLayers,
                            activeMaxBounce,
                            ref position,
                            ref direction,
                            ref bounceCount,
                            out bool shouldStop))
                    {
                        lastSampleWorld = points[points.Count - 1];
                        travelled += currentStep;
                        if (shouldStop)
                        {
                            endedOnExplicitPoint = true;
                            break;
                        }
                        continue;
                    }

                    lastSampleWorld = nextWorld;
                }

                travelled += currentStep;

                // 防止预测线无限延伸
                if (i == maxSamples - 1)
                    break;
            }

            if (!endedOnExplicitPoint && (lastSampleWorld - points[points.Count - 1]).sqrMagnitude > 0.0001f)
                points.Add(lastSampleWorld);

            DrawDotLine(radius);
        }

        private bool TryHandleSegmentBallHit(
            Vector3 segOrigin,
            Vector3 segWorldDirection,
            float segDistance,
            float radius,
            LayerMask activeBallLayers,
            int activeMaxBounce,
            ref Vector2 position,
            ref Vector2 direction,
            ref int bounceCount,
            out bool shouldStop)
        {
            shouldStop = false;

            if (!FindNearestGridBall(
                    segOrigin,
                    segWorldDirection,
                    segDistance,
                    radius,
                    activeBallLayers,
                    out BallView nearestBall,
                    out float nearestDistance,
                    out bool hitBonus))
            {
                return false;
            }

            Vector3 contactCenter =
                segOrigin + segWorldDirection * nearestDistance;

            points.Add(contactCenter);
            hitPoints.Add(contactCenter);
            hitIsBonus.Add(hitBonus);

            if (!hitBonus)
            {
                if (showSnapPreview)
                    TryResolveSnapTarget(nearestBall, contactCenter, segWorldDirection);

                shouldStop = true;
                return true;
            }

            // 在 aimPlane 局部空间做二维镜面反射，保证倾斜 3D 球桌下预测和飞行一致
            Transform aimPlane = planeController.AimPlane;

            Vector3 localNormal3 = aimPlane != null
                ? aimPlane.InverseTransformDirection(contactCenter - nearestBall.transform.position)
                : (contactCenter - nearestBall.transform.position);
            localNormal3.z = 0f;

            Vector3 localDir3 = aimPlane != null
                ? aimPlane.InverseTransformDirection(segWorldDirection)
                : segWorldDirection;
            localDir3.z = 0f;

            Vector2 localNormal = new Vector2(localNormal3.x, localNormal3.y);
            Vector2 localDir = new Vector2(localDir3.x, localDir3.y);

            if (localDir.sqrMagnitude < 0.000001f)
                localDir = direction;
            else
                localDir.Normalize();

            if (localNormal.sqrMagnitude < 0.000001f)
                localNormal = -localDir;
            else
                localNormal.Normalize();

            Vector2 reflectedPlane = Vector2.Reflect(localDir, localNormal);

            if (reflectedPlane.sqrMagnitude < 0.000001f)
                reflectedPlane = localDir;

            direction = reflectedPlane.normalized;

            Vector2 hitPlane = planeController.WorldToPlane(contactCenter);
            position = hitPlane + localNormal * 0.02f;

            // 与 ProjectileController 共用同一反弹计数与上限判断
            bounceCount++;

            if (activeMaxBounce >= 0 && bounceCount >= activeMaxBounce)
            {
                shouldStop = true;
            }

            return true;
        }

        /// <summary>
        /// 在一条线段上找最近的「球阵内的球」。
        /// 返回 true 时 nearestBall 一定非空，hitBonus 表示它是不是奖励球。
        /// </summary>
        private bool FindNearestGridBall(
            Vector3 origin,
            Vector3 direction,
            float distance,
            float radius,
            LayerMask activeBallLayers,
            out BallView nearestBall,
            out float nearestDistance,
            out bool hitBonus)
        {
            nearestBall = null;
            nearestDistance = float.MaxValue;
            hitBonus = false;

            int hitCount = Physics.SphereCastNonAlloc(
                origin,
                radius,
                direction,
                hitBuffer,
                distance,
                activeBallLayers,
                QueryTriggerInteraction.Ignore
            );

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = hitBuffer[i];
                if (hit.collider == null)
                    continue;

                BallView ball = hit.collider.GetComponentInParent<BallView>();

                // 只检测真正属于球阵的球
                if (ball == null || !ball.HasGridPosition)
                    continue;

                if (hit.distance < nearestDistance)
                {
                    nearestDistance = hit.distance;
                    nearestBall = ball;
                    hitBonus = ball.ColorType == BonusBallManager.BonusColorIndex;
                }
            }

            return nearestBall != null;
        }

        private void TryResolveSnapTarget(
            BallView hitBall,
            Vector3 contactCenter,
            Vector3 segWorldDirection)
        {
            if (grid == null || hitBall == null || !hitBall.HasGridPosition)
                return;

            if (matchManager == null)
                matchManager = FindObjectOfType<BallMatchManager>();

            if (attachSystem == null)
                attachSystem = FindObjectOfType<ColorAttachSystem>();

            int currentColor = launcher != null ? launcher.CurrentBallColorType : -1;

            bool willImmediateMatch =
                matchManager != null &&
                matchManager.WillTriggerImmediateMatch(hitBall, currentColor);

            hasHitGridBall = true;
            hitGridBallWorld = hitBall.transform.position;
            hasMatchedHitBall = willImmediateMatch;

            // 无论异色还是同色，都统一走 ColorAttachSystem 的吸附槽位规划，
            // 让玩家清楚看到发射球的准确落点六角格位
            int maxBackwardShifts = attachSystem != null ? attachSystem.MaxBackwardShiftCount : 20;

            if (ColorAttachSystem.TryComputeAttachPlan(
                grid,
                hitBall,
                contactCenter,
                segWorldDirection,
                maxBackwardShifts,
                neighborBuffer,
                out ColorAttachSystem.AttachPlan plan))
            {
                hasSnapTarget = true;
                snapTargetWorld = plan.PreviewWorldPosition;

                bool willAttachMatch =
                    matchManager != null &&
                    matchManager.WillTriggerMatchAtCell(plan.FinalTargetCell, currentColor);

                snapIsMatch = willImmediateMatch || willAttachMatch;
            }
            else if (willImmediateMatch)
            {
                // 极端情况（无可用邻格时）兜底显示在被命中球位置
                hasSnapTarget = true;
                snapTargetWorld = hitBall.transform.position;
                snapIsMatch = true;
            }
        }

        /// <summary>
        /// 用「丝滑双层引导光束 + 流动晶莹珍珠 + 星芒反弹节点 + 半透明虚影落点球」绘制瞄准轨迹。
        /// </summary>
        private void DrawDotLine(float radius)
        {
            if (markRenderer == null)
                return;

            markRenderer.Clear();

            if (points.Count < 2)
            {
                markRenderer.Flush();
                return;
            }

            float now = Time.time;
            Vector3 lineZ = new Vector3(0f, 0f, -0.08f);
            Vector3 targetZ = new Vector3(0f, 0f, -0.52f);

            Color richColor = ResolveRichLineColor();
            Color brightColor = Color.Lerp(richColor, Color.white, 0.45f);
            Color coreColor = Color.Lerp(richColor, Color.white, 0.72f);
            coreColor.a = lineAlpha * 0.85f;

            Color glowColor = richColor;
            glowColor.a = lineAlpha * Mathf.Clamp(glowAlpha * 1.45f, 0.35f, 0.65f);

            Color solid = richColor;
            solid.a = 1f;

            // 清晰饱满的引导芯 + 柔和彩晕底带
            float coreWidth = Mathf.Clamp(
                Mathf.Max(minCoreLineWidth * 1.45f, radius * lineThicknessScale * visualWidthBoost * 1.25f),
                0.24f,
                0.48f);
            float glowWidth = coreWidth * Mathf.Clamp(glowWidthMultiplier, 2.5f, 3.8f);

            // 1. 丝滑羽化引导光束（Alpha 饱满彩底 + Additive 白热内芯）
            for (int i = 0; i < points.Count - 1; i++)
            {
                markRenderer.AddGlowLine(
                    points[i] + lineZ,
                    points[i + 1] + lineZ,
                    coreWidth,
                    glowWidth,
                    coreColor,
                    glowColor);
            }

            // 2. 沿轨迹流畅滑动的晶莹彩色珍珠 + 间歇星芒微闪
            DrawPathDots(radius, richColor, brightColor, lineZ, now);

            // 3. 侧墙反弹节点（柔光环 + 旋转小四角星）
            float bounceRingRadius = Mathf.Max(0.24f, radius * hitDotScale * 1.75f);
            for (int i = 0; i < wallBouncePoints.Count; i++)
            {
                DrawBounceNode(wallBouncePoints[i] + lineZ, bounceRingRadius, solid, isBonus: false, now);
            }

            // 4. 球体碰撞节点（奖励球画金色星芒反弹环；有精确落点槽位时不重复画普通球空中碰撞环）
            float hitRadius = Mathf.Max(0.28f, radius * hitDotScale * 1.9f);
            for (int i = 0; i < hitPoints.Count; i++)
            {
                bool isFinalNonBonusWithSnap =
                    !hitIsBonus[i] &&
                    i == hitPoints.Count - 1 &&
                    showSnapPreview &&
                    hasSnapTarget;

                if (isFinalNonBonusWithSnap)
                    continue;

                Color c = hitIsBonus[i] ? bonusHitColor : solid;
                DrawBounceNode(hitPoints[i] + targetZ * 0.5f, hitRadius, c, hitIsBonus[i], now);
            }

            // 5. 最终落点槽位：半透明晶莹虚影球 + 旋转锁定光弧（同色可消额外亮起金色星芒）
            Vector3 endPoint = points[points.Count - 1];
            if (showSnapPreview && hasSnapTarget)
            {
                Vector3 targetVisual = snapTargetWorld + targetZ;
                Vector3 endVisual = endPoint + lineZ;

                // 碰撞点到落点槽位的柔光衔接线
                if ((snapTargetWorld - endPoint).sqrMagnitude > 0.01f)
                {
                    Color linkGlow = snapIsMatch ? bonusHitColor : richColor;
                    linkGlow.a = 0.45f;
                    Color linkCore = Color.Lerp(linkGlow, Color.white, 0.7f);
                    linkCore.a = 0.80f;

                    markRenderer.AddGlowLine(
                        endVisual,
                        targetVisual,
                        coreWidth * 0.72f,
                        glowWidth * 0.72f,
                        linkCore,
                        linkGlow);
                }

                // 无论同色还是异色，都在球阵中被命中的那颗球上画一圈半透明高亮环，
                // 同色可直消偏暖金亮环，异色/未成消用柔和半透明白/球色环区分
                if (hasHitGridBall && (hitGridBallWorld - snapTargetWorld).sqrMagnitude > 0.01f)
                {
                    float hitPulse = 0.96f + 0.07f * Mathf.Sin(now * (hasMatchedHitBall ? 9f : 6.5f));
                    float hitRingRadius = radius * 1.30f * hitPulse;

                    if (hasMatchedHitBall)
                    {
                        Color matchBase = Color.Lerp(bonusHitColor, Color.white, 0.25f);
                        matchBase.a = 0.52f;
                        markRenderer.AddRing(
                            hitGridBallWorld + targetZ,
                            hitRingRadius,
                            0.34f,
                            matchBase,
                            additive: false);

                        Color matchRing = Color.Lerp(bonusHitColor, Color.white, 0.45f);
                        matchRing.a = 0.82f;
                        markRenderer.AddRing(
                            hitGridBallWorld + targetZ,
                            hitRingRadius,
                            0.24f,
                            matchRing,
                            additive: true);
                    }
                    else
                    {
                        Color softRing = Color.Lerp(richColor, Color.white, 0.50f);
                        softRing.a = 0.54f;
                        markRenderer.AddRing(
                            hitGridBallWorld + targetZ,
                            hitRingRadius,
                            0.32f,
                            softRing,
                            additive: false);

                        Color rimGlow = Color.Lerp(richColor, Color.white, 0.78f);
                        rimGlow.a = 0.65f;
                        markRenderer.AddRing(
                            hitGridBallWorld + targetZ,
                            hitRingRadius,
                            0.20f,
                            rimGlow,
                            additive: true);
                    }
                }

                DrawSnapGhostPreview(targetVisual, radius, richColor, snapIsMatch, now);
            }
            else
            {
                DrawSnapGhostPreview(endPoint + lineZ, radius, richColor, isMatch: false, now);
            }

            markRenderer.Flush();
        }

        /// <summary>沿轨迹等距绘制流畅滑动的晶莹彩色珍珠与星芒微闪。</summary>
        private void DrawPathDots(
            float radius,
            Color richColor,
            Color brightColor,
            Vector3 zOffset,
            float now)
        {
            float spacing = Mathf.Max(0.52f, pathDotSpacing * 1.55f);
            float baseBeadDiameter = Mathf.Clamp(
                Mathf.Max(minCoreLineWidth * 2.35f, radius * pathDotScale * 9.5f),
                0.36f,
                radius * 1.15f);

            float flowOffset = beadFlowSpeed > 0f
                ? (now * beadFlowSpeed) % spacing
                : spacing * 0.5f;

            float targetDistance = Mathf.Max(0.18f, flowOffset);
            float travelledLocal = 0f;
            int drawn = 0;

            Color pearlColor = Color.Lerp(richColor, Color.white, 0.14f);
            pearlColor.a = 0.92f;

            Color glowHalo = brightColor;
            glowHalo.a = 0.50f;

            Color glintColor = Color.Lerp(brightColor, Color.white, 0.78f);

            for (int i = 0;
                 i < points.Count - 1 && drawn < maxPathDots;
                 i++)
            {
                Vector3 a = points[i] + zOffset;
                Vector3 b = points[i + 1] + zOffset;

                Vector3 seg = b - a;
                float length = seg.magnitude;

                if (length <= 0.00001f)
                    continue;

                Vector3 dir = seg / length;

                while (targetDistance <= travelledLocal + length &&
                       drawn < maxPathDots)
                {
                    float along = targetDistance - travelledLocal;
                    Vector3 pos = a + dir * along;

                    // 轻微律动缩放波，让珍珠串呈现向目标涌动的灵动感
                    float wave = 0.86f + 0.18f * Mathf.Sin(targetDistance * 1.5f - now * 7.5f);
                    float dia = baseBeadDiameter * wave;

                    // 外圈柔和辉光 + 晶莹球色珍珠
                    markRenderer.AddSprite(pos, dia * 1.65f, 0f, glowHalo, AimMarkRenderer.MarkTile.SoftGlow, additive: true);
                    markRenderer.AddSprite(pos, dia, 0f, pearlColor, AimMarkRenderer.MarkTile.GhostBubble, additive: false);

                    // 每隔 3 颗珍珠叠加一颗细小闪烁星芒，增加精致魔法质感
                    if ((drawn % 3) == 1)
                    {
                        float twinkle = 0.65f + 0.35f * Mathf.Sin(now * 11f + drawn * 1.7f);
                        Color sc = glintColor;
                        sc.a = 0.78f * twinkle;
                        markRenderer.AddSprite(
                            pos,
                            dia * 1.45f * twinkle,
                            now * 2.2f + drawn,
                            sc,
                            AimMarkRenderer.MarkTile.StarSparkle,
                            additive: true);
                    }

                    drawn++;
                    targetDistance += spacing;
                }

                travelledLocal += length;
            }
        }

        /// <summary>绘制侧墙或奖励球反弹处的柔和光环与星芒闪点。</summary>
        private void DrawBounceNode(
            Vector3 center,
            float ringRadius,
            Color color,
            bool isBonus,
            float now)
        {
            float pulse = 0.92f + 0.10f * Mathf.Sin(now * (isBonus ? 10f : 7f));

            Color halo = color;
            halo.a = isBonus ? 0.58f : 0.42f;
            markRenderer.AddSprite(center, ringRadius * 2.6f * pulse, 0f, halo, AimMarkRenderer.MarkTile.SoftGlow, additive: true);

            Color outerRing = color;
            outerRing.a = 0.78f;
            markRenderer.AddRing(center, ringRadius * pulse, 0.13f, outerRing, additive: false);

            Color innerRing = Color.Lerp(color, Color.white, 0.65f);
            innerRing.a = 0.92f;
            markRenderer.AddRing(center, ringRadius * pulse, 0.08f, innerRing, additive: true);

            if (isBonus)
            {
                Color secondRing = Color.Lerp(bonusHitColor, Color.white, 0.45f);
                secondRing.a = 0.65f;
                markRenderer.AddRing(center, ringRadius * 1.42f * pulse, 0.08f, secondRing, additive: true);
            }

            Color starCol = Color.Lerp(color, Color.white, 0.75f);
            starCol.a = 0.95f;
            markRenderer.AddSprite(
                center,
                ringRadius * (isBonus ? 2.5f : 1.75f) * pulse,
                now * (isBonus ? 3.5f : 2.0f),
                starCol,
                AimMarkRenderer.MarkTile.StarSparkle,
                additive: true);
        }

        /// <summary>
        /// 绘制预测落点槽位的「晶莹半透明虚影球 + 旋转锁定光弧 + 可消星芒」。
        /// </summary>
        private void DrawSnapGhostPreview(
            Vector3 center,
            float radius,
            Color richColor,
            bool isMatch,
            float now)
        {
            float breath = 0.95f + 0.06f * Mathf.Sin(now * 6.5f);
            float bubbleDiameter = Mathf.Max(0.72f, radius * 2.18f) * breath;
            float ringRadius = bubbleDiameter * 0.56f;

            // 1. 底层柔光扩散晕（同色可消时偏暖金白，更醒目）
            Color auraCol = isMatch ? Color.Lerp(richColor, bonusHitColor, 0.45f) : richColor;
            auraCol.a = isMatch ? 0.55f : 0.36f;
            markRenderer.AddSprite(center, bubbleDiameter * 1.65f, 0f, auraCol, AimMarkRenderer.MarkTile.SoftGlow, additive: true);

            // 2. 槽位中心晶莹半透明虚影球（Alpha 饱满轮廓 + 高光泡泡质感）
            Color ghostBody = Color.Lerp(richColor, Color.white, isMatch ? 0.25f : 0.12f);
            ghostBody.a = isMatch ? 0.76f : 0.64f;
            markRenderer.AddSprite(center, bubbleDiameter, 0f, ghostBody, AimMarkRenderer.MarkTile.GhostBubble, additive: false);

            // 内部淡淡的加法高光芯，让虚影球透亮不发灰
            Color innerGlow = Color.Lerp(richColor, Color.white, 0.65f);
            innerGlow.a = isMatch ? 0.48f : 0.30f;
            markRenderer.AddSprite(center, bubbleDiameter * 0.85f, 0f, innerGlow, AimMarkRenderer.MarkTile.SoftGlow, additive: true);

            // 3. 双层羽化锁定圆环
            Color outerRing = isMatch ? Color.Lerp(richColor, bonusHitColor, 0.5f) : richColor;
            outerRing.a = 0.85f;
            markRenderer.AddRing(center, ringRadius, 0.26f, outerRing, additive: false);

            Color innerRim = Color.Lerp(outerRing, Color.white, 0.72f);
            innerRim.a = 0.94f;
            markRenderer.AddRing(center, ringRadius, 0.16f, innerRim, additive: true);

            // 4. 4 段旋转流光锁定弧（顺时针旋转，精致有科技/魔法聚焦感）
            float arcRadius = ringRadius * 1.18f;
            float baseAngle = -now * (isMatch ? 2.6f : 1.5f);
            float sweep = Mathf.PI * 0.26f;
            Color arcColor = isMatch
                ? Color.Lerp(bonusHitColor, Color.white, 0.55f)
                : Color.Lerp(richColor, Color.white, 0.68f);
            arcColor.a = 0.95f;

            for (int k = 0; k < 4; k++)
            {
                markRenderer.AddArc(
                    center,
                    arcRadius,
                    0.18f,
                    baseAngle + k * (Mathf.PI * 0.5f),
                    sweep,
                    arcColor,
                    additive: true,
                    segments: 7);
            }

            // 5. 同色/连消可触发时，外圈环绕 3 颗闪烁四角星芒 + 中心轻闪星，给予强烈正反馈
            if (isMatch)
            {
                float starOrbitR = ringRadius * 1.38f;
                for (int s = 0; s < 3; s++)
                {
                    float a = now * 2.4f + s * (Mathf.PI * 2f / 3f);
                    Vector3 sp = center + new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * starOrbitR;
                    float twinkle = 0.72f + 0.32f * Mathf.Sin(now * 12f + s * 2.1f);
                    Color sc = s == 0
                        ? Color.Lerp(bonusHitColor, Color.white, 0.4f)
                        : Color.Lerp(richColor, Color.white, 0.75f);
                    sc.a = 0.95f * twinkle;

                    markRenderer.AddSprite(
                        sp,
                        bubbleDiameter * 0.46f * twinkle,
                        now * 4f + s,
                        sc,
                        AimMarkRenderer.MarkTile.StarSparkle,
                        additive: true);
                }

                Color centerStar = Color.Lerp(richColor, Color.white, 0.85f);
                centerStar.a = 0.82f;
                markRenderer.AddSprite(
                    center,
                    bubbleDiameter * 0.62f * breath,
                    now * 1.8f,
                    centerStar,
                    AimMarkRenderer.MarkTile.StarSparkle,
                    additive: true);
            }
            else
            {
                // 非消除状态在中心点一颗简洁的亮白定位星点
                Color centerDot = Color.Lerp(richColor, Color.white, 0.8f);
                centerDot.a = 0.75f;
                markRenderer.AddSprite(
                    center,
                    bubbleDiameter * 0.32f,
                    Mathf.PI * 0.25f,
                    centerDot,
                    AimMarkRenderer.MarkTile.StarSparkle,
                    additive: true);
            }
        }

        /// <summary>
        /// 取饱和且提亮后的发射球主色，确保在明亮木板背景上色彩鲜亮不发白。
        /// </summary>
        private Color ResolveRichLineColor()
        {
            Color color = fallbackColor;

            if (launcher != null)
            {
                int colorType = launcher.CurrentBallColorType;
                if (launcher.TryGetColorOfType(colorType, out Color ballColor))
                    color = ballColor;
            }

            Color.RGBToHSV(color, out float h, out float s, out float v);
            s = Mathf.Clamp01(s * 1.12f);
            v = Mathf.Clamp01(Mathf.Max(v, 0.62f) + Mathf.Max(0f, colorBrightness - 1f) * 0.25f);
            Color rich = Color.HSVToRGB(h, s, v);
            rich.a = lineAlpha;
            return rich;
        }

        public void Hide()
        {
            if (line != null)
            {
                line.positionCount = 0;
                line.enabled = false;
            }

            if (markRenderer != null)
            {
                markRenderer.Clear();
                markRenderer.Flush();
            }
        }
    }
}
