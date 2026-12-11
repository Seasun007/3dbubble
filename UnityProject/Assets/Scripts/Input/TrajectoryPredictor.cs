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

        /// <summary>轨迹折线点缓存。</summary>
        private readonly List<Vector3> points = new List<Vector3>(256);

        /// <summary>每个碰撞点的世界坐标。</summary>
        private readonly List<Vector3> hitPoints = new List<Vector3>(8);

        /// <summary>每个碰撞点是否为奖励球（用于区分标记颜色）。</summary>
        private readonly List<bool> hitIsBonus = new List<bool>(8);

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

            // 球心不能越过墙壁边界
            float safeMinX = minX + radius;
            float safeMaxX = maxX - radius;

            if (safeMinX >= safeMaxX)
            {
                Hide();
                return;
            }

            Vector2 position = start;
            int bounceCount = 0;

            // 奖励球反弹不经过 BallFlightSolver，bounceCount 不会增长，
            // 单独计数防止在两颗奖励球之间反复弹射导致空转。
            int bonusBounceCount = 0;
            int bonusBounceLimit = Mathf.Max(1, maxBounceCount);

            points.Clear();
            hitPoints.Clear();
            hitIsBonus.Clear();

            // 物理推演仍走平面坐标；但绘制起点改用主球的真实世界位置。
            // WorldToPlane 会丢掉相对 aimPlane 的 z（本场景约 0.96），
            // 直接用 PlaneToWorld 的结果会让屏幕上的起点偏出球心。
            Vector3 startWorld = planeController.PlaneToWorld(position);

            if (launcher != null)
                startWorld = launcher.GetLaunchWorldPosition();

            points.Add(startWorld);

            for (int i = 0; i < maxSamples; i++)
            {
                Vector2 previousPosition = position;

                // Step 内部会就地修改 bounceCount（撞侧墙时自增），
                // 先存一份快照，用于判断这一小段是否发生了侧墙反弹
                int bounceBefore = bounceCount;

                // 与实际发射使用同一个移动和反弹算法
                BallFlightSolver.Step(
                    ref position,
                    ref direction,
                    sampleDistance,
                    safeMinX,
                    safeMaxX,
                    bounceEnabled,
                    maxBounceCount,
                    ref bounceCount
                );

                Vector3 previousWorld =
                    planeController.PlaneToWorld(previousPosition);

                Vector3 nextWorld =
                    planeController.PlaneToWorld(position);

                Vector3 movement = nextWorld - previousWorld;
                float distance = movement.magnitude;

                if (distance <= 0.00001f)
                    break;

                Vector3 worldDirection = movement / distance;

                // 这一段内发生了侧墙反弹时，直线段其实是「折线」，
                // 直接当成一条直线做检测会漏掉撞墙点附近的球。
                // 这里按折点把线段拆开，逐段检测。
                bool bouncedThisStep = bounceCount > bounceBefore;

                if (bouncedThisStep)
                {
                    AppendWallBouncePoint(
                        previousPosition,
                        position,
                        safeMinX,
                        safeMaxX);
                }

                // 检测这一整段路径，而不是只检测终点
                BallView nearestBall;
                float nearestDistance;
                bool hitBonus;

                if (FindNearestGridBall(
                        previousWorld,
                        worldDirection,
                        distance,
                        radius,
                        out nearestBall,
                        out nearestDistance,
                        out hitBonus))
                {
                    Vector3 contactCenter =
                        previousWorld +
                        worldDirection * nearestDistance;

                    points.Add(contactCenter);
                    hitPoints.Add(contactCenter);
                    hitIsBonus.Add(hitBonus);

                    if (!hitBonus)
                    {
                        // 普通球：会被吸附，预测到此结束
                        break;
                    }

                    // 奖励球：当作墙壁做镜面反弹，继续往后预测。
                    // 反射公式必须和 ProjectileController 里的实现保持一致：
                    //   normal = 碰撞点 - 奖励球球心（去 z）
                    //   reflected = Reflect(direction, normal)
                    Vector3 normal = contactCenter - nearestBall.transform.position;
                    normal.z = 0f;

                    if (normal.sqrMagnitude < 0.000001f)
                        normal = -worldDirection;
                    else
                        normal.Normalize();

                    Vector3 reflected = Vector3.Reflect(worldDirection, normal);

                    Vector2 reflectedPlane = new Vector2(reflected.x, reflected.y);

                    if (reflectedPlane.sqrMagnitude < 0.000001f)
                        reflectedPlane = direction;

                    direction = reflectedPlane.normalized;

                    // 把起点推到墙外一点，避免下一段立刻重复命中同一颗球
                    position = planeController.WorldToPlane(
                        contactCenter + normal * 0.02f);

                    bonusBounceCount++;

                    // 反弹次数上限：侧墙由 BallFlightSolver 维护，
                    // 奖励球单独计数，两者任一用尽就停止预测。
                    if (bonusBounceCount >= bonusBounceLimit ||
                        bounceCount >= maxBounceCount)
                    {
                        break;
                    }

                    continue;
                }

                points.Add(nextWorld);

                // 防止预测线无限延伸
                if (i == maxSamples - 1)
                    break;
            }

            DrawDotLine(radius);
        }

        /// <summary>
        /// 当一小段采样内发生了侧墙反弹时，把折点补进 points，
        /// 让线看起来是「折线」而不是从墙外直接连过去的斜线。
        /// 折点 = 线段与球心可达边界（safeMinX / safeMaxX）的交点。
        /// </summary>
        private void AppendWallBouncePoint(
            Vector2 previousPlane,
            Vector2 nextPlane,
            float safeMinX,
            float safeMaxX)
        {
            float dx = nextPlane.x - previousPlane.x;

            if (Mathf.Abs(dx) < 0.00001f)
                return;

            float tLeft = (safeMinX - previousPlane.x) / dx;
            float tRight = (safeMaxX - previousPlane.x) / dx;

            bool hasLeft = tLeft > 0.001f && tLeft < 0.999f;
            bool hasRight = tRight > 0.001f && tRight < 0.999f;

            if (!hasLeft && !hasRight)
                return;

            float t = hasLeft && hasRight
                ? Mathf.Min(tLeft, tRight)
                : (hasLeft ? tLeft : tRight);

            Vector2 crossPlane = Vector2.Lerp(previousPlane, nextPlane, t);

            points.Add(planeController.PlaneToWorld(crossPlane));

            // 一段 sampleDistance 内不可能连撞两次侧墙，补一个折点即可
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
            out BallView nearestBall,
            out float nearestDistance,
            out bool hitBonus)
        {
            nearestBall = null;
            nearestDistance = float.MaxValue;
            hitBonus = false;

            RaycastHit[] hits = Physics.SphereCastAll(
                origin,
                radius,
                direction,
                distance,
                ballLayers,
                QueryTriggerInteraction.Ignore
            );

            foreach (RaycastHit hit in hits)
            {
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

        /// <summary>
        /// 用「点 + 直线」画出整条轨迹，颜色直接烘进顶点色：
        ///   · 细直线连接所有预测采样点
        ///   · 沿轨迹等距撒小点
        ///   · 每个碰撞点画一个大点（奖励球用金色）
        ///   · 最终落点画最大的点
        /// 不再使用 LineRenderer 与任何线材质资产。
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

            Color color = ResolveLineColor();

            Color solid = color;
            solid.a = 1f;

            float lineWidth = Mathf.Max(0.004f, radius * lineThicknessScale);

            // 1. 细直线：逐段连接采样点，反弹处的折线自然保留
            for (int i = 0; i < points.Count - 1; i++)
            {
                markRenderer.AddLine(
                    points[i],
                    points[i + 1],
                    lineWidth,
                    color);
            }

            // 2. 沿线等距小点
            DrawPathDots(radius, solid);

            // 3. 每个碰撞点一个更大的点
            float hitRadius = radius * hitDotScale;

            for (int i = 0; i < hitPoints.Count; i++)
            {
                Color c = hitIsBonus[i] ? bonusHitColor : solid;
                AddKeyDot(hitPoints[i], hitRadius, c);
            }

            // 4. 最终落点：最大的点
            AddKeyDot(
                points[points.Count - 1],
                radius * landDotScale,
                solid);

            markRenderer.Flush();
        }

        /// <summary>沿轨迹按固定世界间距撒小圆点，与分段疏密无关。</summary>
        private void DrawPathDots(float radius, Color color)
        {
            float spacing = Mathf.Max(0.05f, pathDotSpacing);
            float dotRadius = Mathf.Max(0.004f, radius * pathDotScale);

            float targetDistance = spacing;
            float travelledLocal = 0f;
            int drawn = 0;

            for (int i = 0;
                 i < points.Count - 1 && drawn < maxPathDots;
                 i++)
            {
                Vector3 a = points[i];
                Vector3 b = points[i + 1];

                Vector3 seg = b - a;
                float length = seg.magnitude;

                if (length <= 0.00001f)
                    continue;

                Vector3 dir = seg / length;

                while (targetDistance <= travelledLocal + length &&
                       drawn < maxPathDots)
                {
                    float along = targetDistance - travelledLocal;

                    // 小点用 8 段足够，避免几何量膨胀
                    markRenderer.AddDot(
                        a + dir * along,
                        dotRadius,
                        color,
                        8);

                    drawn++;
                    targetDistance += spacing;
                }

                travelledLocal += length;
            }
        }

        /// <summary>画一个关键点：半透明光晕点 + 实心大点。</summary>
        private void AddKeyDot(Vector3 center, float radius, Color color)
        {
            if (keyDotGlowScale > 1f)
            {
                Color glow = color;
                glow.a = 0.3f;

                markRenderer.AddDot(
                    center,
                    radius * keyDotGlowScale,
                    glow,
                    24);
            }

            markRenderer.AddDot(center, radius, color, 24);
        }

        /// <summary>
        /// 取瞄准线颜色：跟随当前发射球的颜色，并做轻微提亮。
        /// 取的是 BallPool 里该颜色的代表色，不再依赖任何材质资产。
        /// </summary>
        private Color ResolveLineColor()
        {
            Color color = fallbackColor;

            if (launcher != null)
            {
                int colorType = launcher.CurrentBallColorType;

                Color ballColor;

                if (launcher.TryGetColorOfType(colorType, out ballColor))
                    color = ballColor;
            }

            // 轻微提亮，让线在深色球桌上更醒目
            float boost = Mathf.Max(0f, colorBrightness - 1f);
            color = Color.Lerp(color, Color.white, Mathf.Clamp01(boost * 0.5f));

            color.a = lineAlpha;

            return color;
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
