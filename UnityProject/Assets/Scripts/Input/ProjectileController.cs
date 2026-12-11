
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
        private float maxTravelDistance = 100f;

        private int maxBounceCount;

        private LayerMask ballLayers;

        private Vector2 planePosition;
        private Vector2 planeDirection;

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

        /// <summary>
        /// 本次发射球的材质代表色。
        /// 拖尾、冲击环、火花都用它着色，保证和球体本身一致。
        /// </summary>
        private Color effectColor = Color.white;

        [SerializeField]
        private float maxSubstepDistance = 0.05f;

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
            int bounceLimit)
        {
            launcher = owner;
            pool = ballPool;
            planeController = plane;

            planePosition = startLocal;
            planeDirection = directionLocal.normalized;

            matchManager = manager;

            speed = projectileSpeed;
            collisionRadius = radius * transform.localScale.x;

            ballLayers = layers;

            minX = wallMinX;
            maxX = wallMaxX;

            maxBounceCount = bounceLimit;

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

            // 一回合只有一发球在飞，清掉上一回合的残留
            fx.ClearAll();
            fx.BeginTrail(effectColor, collisionRadius);
            fx.PushTrailPoint(transform.position);

            enabled = true;
        }

        public void StopProjectile()
        {
            // 让残留拖尾淡出，避免球入池后拖尾瞬间消失或串到下一发球
            BallFlightEffects.Get().EndTrail();

            resolved = true;
            launched = false;
            enabled = false;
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

            float stepDistance =
                speed * Time.fixedDeltaTime;

            int substeps = Mathf.Max(
                1,
                Mathf.CeilToInt(
                    stepDistance / maxSubstepDistance
                )
            );

            float substepDistance =
                stepDistance / substeps;

            for (int i = 0; i < substeps; i++)
            {
                Vector2 previousPosition =
                    planePosition;

                // Step 内部会就地自增 bounceCount，先存快照用于检测侧墙反弹
                int bounceBefore = bounceCount;

                BallFlightSolver.Step(
                    ref planePosition,
                    ref planeDirection,
                    substepDistance,
                    minX + collisionRadius,
                    maxX - collisionRadius,
                    true,
                    maxBounceCount,
                    ref bounceCount
                );

                if (bounceCount > bounceBefore)
                    PlayWallImpact(previousPosition, planePosition);

                Vector3 previousWorld =
                    planeController.PlaneToWorld(
                        previousPosition
                    );

                Vector3 nextWorld =
                    planeController.PlaneToWorld(
                        planePosition
                    );

                Vector3 movement =
                    nextWorld - previousWorld;

                float distance = movement.magnitude;

                bouncedThisStep = false;

                if (distance > 0.00001f &&
                    CheckBallCollision(
                        previousWorld,
                        movement / distance,
                        distance
                    ))
                {
                    return;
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
            }

            // 一个 FixedUpdate 记一个拖尾点，按时间剔除旧点，与帧率无关
            BallFlightEffects.Get().PushTrailPoint(transform.position);

            if (travelled >= maxTravelDistance)
            {
                resolved = true;

                if (launcher != null)
                    launcher.OnProjectileMiss();

                ReturnToPool();
            }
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

        /// <summary>
        /// 侧墙反弹特效。
        /// BallFlightSolver.Step 只改方向、不返回撞墙点，
        /// 这里用步进前后的平面坐标反推交点（与预测器补折点同一思路）。
        /// </summary>
        private void PlayWallImpact(Vector2 previousPlane, Vector2 nextPlane)
        {
            if (planeController == null)
                return;

            float safeMinX = minX + collisionRadius;
            float safeMaxX = maxX - collisionRadius;

            float dx = nextPlane.x - previousPlane.x;

            Vector2 point = nextPlane;

            bool hitLeft =
                nextPlane.x <= (safeMinX + safeMaxX) * 0.5f;

            if (Mathf.Abs(dx) > 0.00001f)
            {
                float tLeft = (safeMinX - previousPlane.x) / dx;
                float tRight = (safeMaxX - previousPlane.x) / dx;

                bool hasLeft = tLeft > 0.001f && tLeft < 0.999f;
                bool hasRight = tRight > 0.001f && tRight < 0.999f;

                if (hasLeft || hasRight)
                {
                    bool useLeft =
                        hasLeft && (!hasRight || tLeft <= tRight);

                    float t = useLeft ? tLeft : tRight;

                    point = Vector2.Lerp(previousPlane, nextPlane, t);
                    hitLeft = useLeft;
                }
            }

            // 把交点对齐到墙面，y 保留插值得到的真实高度
            point.x = hitLeft ? safeMinX : safeMaxX;

            // 撞左墙时内法线朝 +x，火花朝场内喷射
            Vector2 inward = hitLeft ? Vector2.right : Vector2.left;

            BallFlightEffects.Get().PlayImpact(
                planeController.PlaneToWorld(point),
                inward,
                effectColor,
                BallImpactKind.Wall);
        }

        private bool CheckBallCollision(
            Vector3 origin,
            Vector3 direction,
            float distance)
        {
            RaycastHit[] hits =
                Physics.SphereCastAll(
                    origin,
                    collisionRadius,
                    direction,
                    distance,
                    ballLayers,
                    QueryTriggerInteraction.Ignore
                );

            BallView nearestBall = null;

            float nearestDistance =
                float.MaxValue;

            foreach (RaycastHit hit in hits)
            {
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

                // 以「奖励球球心 -> 碰撞点」作为法线做镜面反射
                Vector3 normal =
                    (hitPoint - nearestBall.transform.position);

                normal.z = 0f;

                if (normal.sqrMagnitude < 0.000001f)
                    normal = -direction;
                else
                    normal.Normalize();

                Vector3 reflected =
                    Vector3.Reflect(direction, normal);

                // 把反射方向写回平面坐标系的飞行方向
                planeDirection =
                    new Vector2(reflected.x, reflected.y);

                if (planeDirection.sqrMagnitude < 0.000001f)
                    planeDirection = new Vector2(direction.x, direction.y);

                planeDirection.Normalize();

                bounceCount++;

                // 把球推到墙外一点，避免下一帧再次命中同一个球。
                // 必须同时同步 planePosition，否则 FixedUpdate 里的
                // transform.position = nextWorld 会把球拉回奖励球内部，
                // 造成反复命中/抖动。
                Vector3 pushedOut =
                    hitPoint + normal * 0.02f;

                transform.position = pushedOut;

                if (planeController != null)
                {
                    planePosition =
                        planeController.WorldToPlane(pushedOut);
                }

                // 金色冲击环 + 沿碰撞法线喷射的火花
                BallFlightEffects.Get().PlayImpact(
                    hitPoint,
                    new Vector2(normal.x, normal.y),
                    effectColor,
                    BallImpactKind.Bonus);

                bouncedThisStep = true;

                if (maxBounceCount >= 0 &&
                    bounceCount >= maxBounceCount)
                {
                    // 反弹次数用尽，按未命中处理
                    resolved = true;
                    launched = false;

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
                    originalProjectileDirection
                );
            }

            StopProjectile();

            return true;
        }
    }
}
