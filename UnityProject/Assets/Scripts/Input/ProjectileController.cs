
using UnityEngine;

namespace HexBubble
{
    public class ProjectileController : MonoBehaviour
    {
        private BallView ballView;
        private AimPlaneController planeController;
        private BallMatchManager matchManager;
        private BallLauncher launcher;
        private BallPool pool;

        private float speed;
        private float collisionRadius;
        private float minX;
        private float maxX;
        private float maxTravelDistance = 450f;

        private int maxBounceCount;

        private LayerMask ballLayers;

        private Vector2 planePosition;
        private Vector2 planeDirection;
        private float launchPlaneY;
        private const float BottomOutMargin = 1.2f;

        /// <summary>
        /// 本次 substep 是否发生了「奖励球墙壁反弹」。
        /// 反弹时 planePosition 已经被重置到推出点，
        /// FixedUpdate 不能再用旧的 nextWorld 覆盖它。
        /// </summary>
        private bool bouncedThisStep;

        private int bounceCount;
        private float travelled;

        private bool launched;
        private bool resolved;

        private PropType activeProp = PropType.None;
        private bool isHoming;
        private BallView homingTarget;
        private Vector3 homingStartWorld;
        private Vector3 homingControlWorld;
        private float homingElapsed;
        private float homingDuration;

        /// <summary>
        /// 本次发射球的材质代表色。
        /// 拖尾、冲击环、火花都用它着色，保证和球体本身一致。
        /// </summary>
        private Color effectColor = Color.white;

        [SerializeField]
        private float maxSubstepDistance = 0.05f;

        private const float ScalePulseDuration = 0.12f;
        private Vector3 launchBaseScale = Vector3.one;
        private float scalePulseTimer;

        private readonly RaycastHit[] hitBuffer = new RaycastHit[16];

        private void Awake()
        {
            ballView = GetComponent<BallView>();
            enabled = false;
        }

        public void Launch(
            BallLauncher owner,
            AimPlaneController plane,
            Vector2 startLocal,
            Vector2 directionLocal,
            BallMatchManager manager,
            BallPool ballPool,
            float projectileSpeed,
            float radius,
            LayerMask layers,
            float wallMinX,
            float wallMaxX,
            int bounceLimit,
            float travelDistanceLimit = 450f,
            PropType propType = PropType.None)
        {
            launcher = owner;
            pool = ballPool;
            planeController = plane;
            activeProp = propType;
            isHoming = false;
            homingTarget = null;

            planePosition = startLocal;
            planeDirection = directionLocal.normalized;
            launchPlaneY = startLocal.y;

            matchManager = manager;

            speed = projectileSpeed;
            launchBaseScale = transform.localScale;
            collisionRadius = radius * launchBaseScale.x;
            scalePulseTimer = ScalePulseDuration;

            ballLayers = layers;

            minX = wallMinX;
            maxX = wallMaxX;

            maxBounceCount = bounceLimit;
            maxTravelDistance = Mathf.Max(20f, travelDistanceLimit);

            launched = true;
            resolved = false;

            bounceCount = 0;
            travelled = 0f;

            Collider projectileCollider =
                GetComponent<Collider>();

            if (projectileCollider != null)
                projectileCollider.enabled = false;

            transform.position =
                planeController.PlaneToWorld(planePosition);

            // 特效颜色直接取球池里该颜色的材质主色
            effectColor = Color.white;

            if (pool != null && ballView != null)
                pool.TryGetColorOfType(ballView.ColorType, out effectColor);

            BallFlightEffects fx = BallFlightEffects.Get();

            // 只重置拖尾，保留上一发残留的消除爆裂与庆典星尘自然播完
            fx.BeginTrail(effectColor, collisionRadius);
            fx.PushTrailPoint(transform.position);

            enabled = true;
        }

        /// <summary>
        /// 追踪球模式发射：无视发射角度与沿途异色/奖励球阻挡，沿平滑曲线直奔目标同色球。
        /// </summary>
        public void LaunchHoming(
            BallLauncher owner,
            AimPlaneController plane,
            Vector2 startLocal,
            Vector2 directionLocal,
            BallView targetBall,
            BallMatchManager manager,
            BallPool ballPool,
            float projectileSpeed,
            float radius)
        {
            launcher = owner;
            pool = ballPool;
            planeController = plane;
            matchManager = manager;
            activeProp = PropType.Homing;
            isHoming = true;
            homingTarget = targetBall;

            planePosition = startLocal;
            planeDirection = directionLocal.sqrMagnitude > 0.0001f ? directionLocal.normalized : Vector2.up;

            speed = Mathf.Max(8f, projectileSpeed);
            launchBaseScale = transform.localScale;
            collisionRadius = radius * launchBaseScale.x;
            scalePulseTimer = ScalePulseDuration;

            launched = true;
            resolved = false;
            bounceCount = 0;
            travelled = 0f;

            Collider projectileCollider = GetComponent<Collider>();
            if (projectileCollider != null)
                projectileCollider.enabled = false;

            homingStartWorld = planeController != null
                ? planeController.PlaneToWorld(planePosition)
                : transform.position;
            transform.position = homingStartWorld;

            Vector3 targetWorld = targetBall != null ? targetBall.transform.position : homingStartWorld + Vector3.up * 5f;
            float dist = Vector3.Distance(homingStartWorld, targetWorld);
            homingDuration = Mathf.Clamp(dist / speed, 0.18f, 0.72f);
            homingElapsed = 0f;

            // 控制点稍微顺着出手方向柔和拐弯，再直扑同色目标，既有手感又完全无视出手角度
            Vector3 launchDirWorld = planeController != null
                ? (planeController.PlaneToWorld(startLocal + planeDirection) - homingStartWorld).normalized
                : Vector3.up;
            Vector3 mid = (homingStartWorld + targetWorld) * 0.5f;
            homingControlWorld = Vector3.Lerp(mid, homingStartWorld + launchDirWorld * (dist * 0.45f), 0.35f);

            effectColor = Color.white;
            if (pool != null && ballView != null)
                pool.TryGetColorOfType(ballView.ColorType, out effectColor);

            BallFlightEffects fx = BallFlightEffects.Get();
            fx.BeginTrail(effectColor, collisionRadius * 1.15f);
            fx.PushTrailPoint(transform.position);

            enabled = true;
        }

        public void StopProjectile()
        {
            // 让残留拖尾淡出，避免球入池后拖尾瞬间消失或串到下一发球；退场时不再新建特效对象
            BallFlightEffects.TryGet()?.EndTrail();

            if (scalePulseTimer > 0f)
            {
                scalePulseTimer = 0f;
                transform.localScale = launchBaseScale;
            }

            resolved = true;
            launched = false;
            isHoming = false;
            homingTarget = null;
            activeProp = PropType.None;
            enabled = false;
        }

        private void Update()
        {
            if (scalePulseTimer <= 0f)
                return;

            scalePulseTimer -= Time.deltaTime;
            float t = 1f - Mathf.Clamp01(scalePulseTimer / ScalePulseDuration);
            float pulse = 1f + 0.18f * Mathf.Sin(t * Mathf.PI) * (1f - t * 0.5f);
            transform.localScale = launchBaseScale * pulse;

            if (scalePulseTimer <= 0f)
                transform.localScale = launchBaseScale;
        }
        public void OnCollectedByBasket()
        {
            StopProjectile();
        }
        private void FixedUpdate()
        {
            if (!gameObject.activeSelf)
            {
                StopProjectile();
                return;
            }

            if (!launched ||
                resolved ||
                planeController == null)
            {
                enabled = false;
                return;
            }

            if (ballView != null &&
                ballView.HasGridPosition)
            {
                StopProjectile();
                return;
            }

            if (isHoming)
            {
                StepHomingFlight();
                return;
            }

            float stepDistance =
                speed * Time.fixedDeltaTime;

            float safeSubstepLimit = Mathf.Max(0.01f, maxSubstepDistance);
            float remainingStep = stepDistance;

            while (remainingStep > 0.00001f)
            {
                float substepDistance = Mathf.Min(safeSubstepLimit, remainingStep);
                remainingStep -= substepDistance;

                Vector2 previousPosition =
                    planePosition;
                int bounceBefore = bounceCount;

                BallFlightSolver.Step(
                    ref planePosition,
                    ref planeDirection,
                    substepDistance,
                    minX + collisionRadius,
                    maxX - collisionRadius,
                    true,
                    maxBounceCount,
                    ref bounceCount,
                    out bool bouncedWall,
                    out Vector2 wallHitPlane,
                    out Vector2 wallInwardNormal,
                    out bool hitWallLimit
                );

                Vector3 previousWorld =
                    planeController.PlaneToWorld(
                        previousPosition
                    );

                Vector3 nextWorld =
                    planeController.PlaneToWorld(
                        planePosition
                    );

                bouncedThisStep = false;

                if (bouncedWall || hitWallLimit)
                {
                    int bounceAfterWall = bounceCount;
                    Vector3 wallHitWorld =
                        planeController.PlaneToWorld(wallHitPlane);

                    Vector3 firstSeg = wallHitWorld - previousWorld;
                    float firstDist = firstSeg.magnitude;

                    if (firstDist > 0.00001f)
                    {
                        // 撞墙前段先恢复为未撞墙时的反弹次数，避免在撞墙前命中奖励球时多算一次墙反弹
                        bounceCount = bounceBefore;
                        if (CheckBallCollision(
                            previousWorld,
                            firstSeg / firstDist,
                            firstDist
                        ))
                        {
                            return;
                        }
                    }

                    if (bouncedThisStep)
                    {
                        // 已在撞墙前被奖励球反弹，bounceCount 已在 CheckBallCollision 中准确 +1
                        travelled += substepDistance;
                        continue;
                    }

                    bounceCount = bounceAfterWall;

                    if (hitWallLimit)
                    {
                        transform.position = wallHitWorld;
                        resolved = true;
                        launched = false;

                        RefundPropOnMiss();

                        if (launcher != null)
                            launcher.OnProjectileMiss();

                        ReturnToPool();
                        return;
                    }

                    if (!bouncedThisStep)
                    {
                        BallFlightEffects fx = BallFlightEffects.Get();
                        fx.PushTrailPoint(wallHitWorld);
                        fx.PlayImpact(
                            wallHitWorld,
                            wallInwardNormal,
                            effectColor,
                            BallImpactKind.Wall);

                        scalePulseTimer = ScalePulseDuration;
                        BallImpactFeedback.Get().PlayWallBounceFeedback();
                        GameAudioManager.PlayWallBounce();

                        Vector3 secondSeg = nextWorld - wallHitWorld;
                        float secondDist = secondSeg.magnitude;

                        if (secondDist > 0.00001f &&
                            CheckBallCollision(
                                wallHitWorld,
                                secondSeg / secondDist,
                                secondDist
                            ))
                        {
                            return;
                        }
                    }
                }
                else
                {
                    Vector3 movement =
                        nextWorld - previousWorld;

                    float distance = movement.magnitude;

                    if (distance > 0.00001f &&
                        CheckBallCollision(
                            previousWorld,
                            movement / distance,
                            distance
                        ))
                    {
                        return;
                    }
                }

                // 奖励球反弹时位置已在 CheckBallCollision 里设置好，
                // 这里不能再用旧的 nextWorld 覆盖，否则会被拉回球内。
                if (bouncedThisStep)
                {
                    travelled += substepDistance;

                    continue;
                }

                transform.position = nextWorld;

                travelled += substepDistance;

                // 若打在奖励球上向下弹回，飞过底部炮口线后立刻回收，防止在屏幕外空飞卡住发射器
                if (planeDirection.y < 0f && planePosition.y < launchPlaneY - BottomOutMargin)
                {
                    resolved = true;
                    launched = false;

                    RefundPropOnMiss();

                    if (launcher != null)
                        launcher.OnProjectileMiss();

                    ReturnToPool();
                    return;
                }

                if (travelled >= maxTravelDistance)
                    break;
            }

            // 一个 FixedUpdate 记一个拖尾点，按时间剔除旧点，与帧率无关
            BallFlightEffects.Get().PushTrailPoint(transform.position);

            if (travelled >= maxTravelDistance)
            {
                resolved = true;

                RefundPropOnMiss();

                if (launcher != null)
                    launcher.OnProjectileMiss();

                ReturnToPool();
            }
        }

        private void RefundPropOnMiss()
        {
            if (activeProp == PropType.Dye)
                PropSystem.RefundOne(PropType.Dye, "未命中球阵，染色球已返还");
            else if (activeProp == PropType.Rainbow)
                PropSystem.RefundOne(PropType.Rainbow, "未命中球阵，彩虹球已返还");
        }

        private void StepHomingFlight()
        {
            if (homingTarget == null || !homingTarget.HasGridPosition || homingTarget.IsReleased)
            {
                PropSystem.RefundOne(PropType.Homing, "目标区域已变化，追踪球已返还");
                resolved = true;
                launched = false;
                if (launcher != null)
                    launcher.OnProjectileMiss();
                ReturnToPool();
                return;
            }

            Vector3 prevPos = transform.position;
            homingElapsed += Time.fixedDeltaTime;
            float u = Mathf.Clamp01(homingElapsed / Mathf.Max(0.05f, homingDuration));
            // 轻微加速曲线，命中干脆利落
            float t = u * u * (2.2f - 1.2f * u);
            float oneMinusT = 1f - t;

            Vector3 targetPos = homingTarget.transform.position;
            Vector3 nextPos =
                oneMinusT * oneMinusT * homingStartWorld +
                2f * oneMinusT * t * homingControlWorld +
                t * t * targetPos;

            transform.position = nextPos;
            BallFlightEffects.Get().PushTrailPoint(nextPos);

            if (u < 1f)
                return;

            Vector3 finalDir = (nextPos - prevPos).sqrMagnitude > 0.00001f
                ? (nextPos - prevPos).normalized
                : (targetPos - homingStartWorld).normalized;

            BallFlightEffects fx = BallFlightEffects.Get();
            fx.PushTrailPoint(targetPos);
            fx.PlayImpact(
                targetPos,
                new Vector2(-finalDir.x, -finalDir.y),
                effectColor,
                BallImpactKind.Land);

            resolved = true;
            launched = false;

            Collider projectileCollider = GetComponent<Collider>();
            if (projectileCollider != null)
                projectileCollider.enabled = true;

            BallView target = homingTarget;
            if (matchManager != null)
            {
                matchManager.HandleProjectileHit(
                    ballView,
                    target,
                    targetPos,
                    finalDir,
                    PropType.Homing
                );
            }

            StopProjectile();
        }

        private void ReturnToPool()
        {
            StopProjectile();

            if (pool != null &&
                ballView != null &&
                !ballView.IsReleased)
            {
                pool.Release(ballView);
            }
            else
            {
                Debug.LogError(
                    "ProjectileController pool为空，不能归还球",
                    this
                );
            }
        }

        /// <summary>
        /// 判断撞到的是否为「奖励球墙壁」。
        /// 奖励球的颜色索引恒为 BonusBallManager.BonusColorIndex(-1)，
        /// 用它判定最可靠，不依赖 BonusBallManager 是否已初始化。
        /// </summary>
        private static bool IsBonusWall(BallView ball)
        {
            return ball != null &&
                   ball.ColorType == BonusBallManager.BonusColorIndex;
        }

        private bool CheckBallCollision(
            Vector3 origin,
            Vector3 direction,
            float distance)
        {
            int hitCount = Physics.SphereCastNonAlloc(
                origin,
                collisionRadius,
                direction,
                hitBuffer,
                distance,
                ballLayers,
                QueryTriggerInteraction.Ignore
            );

            BallView nearestBall = null;

            float nearestDistance =
                float.MaxValue;

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = hitBuffer[i];
                if (hit.collider == null)
                    continue;

                BallView hitBall =
                    hit.collider.GetComponentInParent<BallView>();

                if (hitBall == null ||
                    hitBall == ballView ||
                    !hitBall.HasGridPosition)
                {
                    continue;
                }

                if (hit.distance < nearestDistance)
                {
                    nearestDistance = hit.distance;
                    nearestBall = hitBall;
                }
            }

            if (nearestBall == null)
                return false;

            // 保存首次碰撞时的发射球球心位置
            Vector3 originalCollisionPosition =
                origin + direction * nearestDistance;

            // 保存首次碰撞时的真实飞行方向
            Vector3 originalProjectileDirection =
                direction.normalized;

            // 奖励球当墙壁：只反弹，不吸附、不消除。
            // 反弹后返回 false 让 FixedUpdate 继续推进，飞行不会中断。
            if (IsBonusWall(nearestBall))
            {
                Vector3 hitPoint =
                    origin + direction * nearestDistance;

                // 把法线与飞行方向转换到 aimPlane 局部空间做二维镜面反射，兼容倾斜 3D 球桌
                Transform aimPlane = planeController != null ? planeController.AimPlane : null;

                Vector3 localNormal3 = aimPlane != null
                    ? aimPlane.InverseTransformDirection(hitPoint - nearestBall.transform.position)
                    : (hitPoint - nearestBall.transform.position);
                localNormal3.z = 0f;

                Vector3 localDir3 = aimPlane != null
                    ? aimPlane.InverseTransformDirection(direction)
                    : direction;
                localDir3.z = 0f;

                Vector2 localNormal = new Vector2(localNormal3.x, localNormal3.y);
                Vector2 localDir = new Vector2(localDir3.x, localDir3.y);

                if (localDir.sqrMagnitude < 0.000001f)
                    localDir = planeDirection;
                else
                    localDir.Normalize();

                if (localNormal.sqrMagnitude < 0.000001f)
                    localNormal = -localDir;
                else
                    localNormal.Normalize();

                Vector2 reflectedLocal = Vector2.Reflect(localDir, localNormal);

                if (reflectedLocal.sqrMagnitude < 0.000001f)
                    reflectedLocal = localDir;

                planeDirection = reflectedLocal.normalized;

                bounceCount++;

                // 在平面内沿碰撞法线推出，防止下一子步重复命中同一颗奖励球
                if (planeController != null)
                {
                    Vector2 hitPlane = planeController.WorldToPlane(hitPoint);
                    Vector2 pushedPlane = hitPlane + localNormal * 0.02f;
                    planePosition = pushedPlane;
                    transform.position = planeController.PlaneToWorld(pushedPlane);
                }
                else
                {
                    transform.position = hitPoint + new Vector3(localNormal.x, localNormal.y, 0f) * 0.02f;
                }

                // 金色冲击环 + 沿碰撞法线喷射的火花，并补齐折角拖尾点
                BallFlightEffects bonusFx = BallFlightEffects.Get();
                bonusFx.PushTrailPoint(hitPoint);
                bonusFx.PlayImpact(
                    hitPoint,
                    localNormal,
                    effectColor,
                    BallImpactKind.Bonus);

                scalePulseTimer = ScalePulseDuration;
                BallImpactFeedback.Get().PlayBonusBounceFeedback();
                GameAudioManager.PlayBonusBounce();

                bouncedThisStep = true;

                if (maxBounceCount >= 0 &&
                    bounceCount >= maxBounceCount)
                {
                    // 反弹次数用尽，按未命中处理
                    resolved = true;
                    launched = false;

                    RefundPropOnMiss();

                    if (launcher != null)
                        launcher.OnProjectileMiss();

                    ReturnToPool();

                    return true;
                }

                Debug.Log(
                    "<color=yellow>[奖励球] 墙壁反弹</color>"
                );

                return false;
            }

            transform.position =
                originalCollisionPosition;

            // 落地吸附：拖尾补到碰撞点，再放球色环 + 整圈放射火花
            BallFlightEffects fx = BallFlightEffects.Get();
            fx.PushTrailPoint(originalCollisionPosition);
            fx.PlayImpact(
                originalCollisionPosition,
                new Vector2(
                    -originalProjectileDirection.x,
                    -originalProjectileDirection.y),
                effectColor,
                BallImpactKind.Land);

            resolved = true;
            launched = false;

            Collider projectileCollider =
                GetComponent<Collider>();

            if (projectileCollider != null)
                projectileCollider.enabled = true;

            if (matchManager != null)
            {
                matchManager.HandleProjectileHit(
                    ballView,
                    nearestBall,
                    originalCollisionPosition,
                    originalProjectileDirection,
                    activeProp
                );
            }

            StopProjectile();

            return true;
        }
    }
}
