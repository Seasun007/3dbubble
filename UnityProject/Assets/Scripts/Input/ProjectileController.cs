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

        private Color effectColor = Color.white;

        [SerializeField]
        private float maxSubstepDistance = 0.05f;

        [Header("发射力量感")]
        [SerializeField, Min(0.02f)] private float launchBurstDuration = 0.14f;
        [SerializeField, Range(1f, 1.8f)] private float launchSpeedBoost = 1.55f;
        [SerializeField, Range(0f, 0.45f)] private float launchStretchAmount = 0.32f;

        private const float ScalePulseDuration = 0.14f;
        private Vector3 launchBaseScale = Vector3.one;
        private Quaternion launchBaseRotation = Quaternion.identity;
        private float scalePulseTimer;
        private float launchBurstTimer;
        private bool isLaunchStretch;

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
            launchBaseRotation = transform.rotation;
            collisionRadius = radius * launchBaseScale.x;
            scalePulseTimer = ScalePulseDuration;
            launchBurstTimer = launchBurstDuration;
            isLaunchStretch = true;

            ballLayers = layers;

            minX = wallMinX;
            maxX = wallMaxX;

            maxBounceCount = bounceLimit;
            maxTravelDistance = Mathf.Max(20f, travelDistanceLimit);

            launched = true;
            resolved = false;

            bounceCount = 0;
            travelled = 0f;

            Collider projectileCollider = GetComponent<Collider>();
            if (projectileCollider != null)
                projectileCollider.enabled = false;

            transform.position = planeController.PlaneToWorld(planePosition);

            effectColor = Color.white;
            if (pool != null && ballView != null)
                pool.TryGetColorOfType(ballView.ColorType, out effectColor);

            BallFlightEffects fx = BallFlightEffects.Get();
            fx.BeginTrail(effectColor, collisionRadius);
            fx.PushTrailPoint(transform.position);

            enabled = true;
        }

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
            launchBaseRotation = transform.rotation;
            collisionRadius = radius * launchBaseScale.x;
            scalePulseTimer = ScalePulseDuration;
            launchBurstTimer = launchBurstDuration;
            isLaunchStretch = true;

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
            BallFlightEffects.TryGet()?.EndTrail();

            if (scalePulseTimer > 0f)
            {
                scalePulseTimer = 0f;
                transform.localScale = launchBaseScale;
                transform.rotation = launchBaseRotation;
            }

            launchBurstTimer = 0f;
            isLaunchStretch = false;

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

            if (isLaunchStretch && planeController != null && planeDirection.sqrMagnitude > 0.0001f)
            {
                float stretch = Mathf.Sin(t * Mathf.PI) * Mathf.Exp(-1.8f * t) * launchStretchAmount;
                float squash = stretch * 0.55f;

                Vector3 worldDir = planeController.PlaneToWorld(planePosition + planeDirection)
                                 - planeController.PlaneToWorld(planePosition);
                if (worldDir.sqrMagnitude > 0.0001f)
                {
                    transform.rotation = Quaternion.LookRotation(
                        planeController.AimPlane != null ? planeController.AimPlane.forward : Vector3.forward,
                        worldDir.normalized
                    );
                }

                transform.localScale = Vector3.Scale(
                    launchBaseScale,
                    new Vector3(1f - squash, 1f + stretch, 1f - squash)
                );
            }
            else
            {
                float pulse = 1f + 0.18f * Mathf.Sin(t * Mathf.PI) * (1f - t * 0.5f);
                transform.localScale = launchBaseScale * pulse;
            }

            if (scalePulseTimer <= 0f)
            {
                transform.localScale = launchBaseScale;
                transform.rotation = launchBaseRotation;
                isLaunchStretch = false;
            }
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

            if (!launched || resolved || planeController == null)
            {
                enabled = false;
                return;
            }

            if (ballView != null && ballView.HasGridPosition)
            {
                StopProjectile();
                return;
            }

            if (isHoming)
            {
                StepHomingFlight();
                return;
            }

            float speedMul = 1f;
            if (launchBurstTimer > 0f)
            {
                launchBurstTimer -= Time.fixedDeltaTime;
                float burstT = Mathf.Clamp01(launchBurstTimer / Mathf.Max(0.01f, launchBurstDuration));
                speedMul = Mathf.Lerp(1f, launchSpeedBoost, burstT * burstT);
            }

            float stepDistance = speed * speedMul * Time.fixedDeltaTime;

            float safeSubstepLimit = Mathf.Max(0.01f, maxSubstepDistance);
            float remainingStep = stepDistance;

            while (remainingStep > 0.00001f)
            {
                float substepDistance = Mathf.Min(safeSubstepLimit, remainingStep);
                remainingStep -= substepDistance;

                Vector2 previousPosition = planePosition;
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

                Vector3 previousWorld = planeController.PlaneToWorld(previousPosition);
                Vector3 nextWorld = planeController.PlaneToWorld(planePosition);

                bouncedThisStep = false;

                if (bouncedWall || hitWallLimit)
                {
                    int bounceAfterWall = bounceCount;
                    Vector3 wallHitWorld = planeController.PlaneToWorld(wallHitPlane);

                    Vector3 firstSeg = wallHitWorld - previousWorld;
                    float firstDist = firstSeg.magnitude;

                    if (firstDist > 0.00001f)
                    {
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

                        isLaunchStretch = false;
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
                    Vector3 movement = nextWorld - previousWorld;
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

                if (bouncedThisStep)
                {
                    travelled += substepDistance;
                    continue;
                }

                transform.position = nextWorld;
                travelled += substepDistance;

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

            if (pool != null && ballView != null && !ballView.IsReleased)
            {
                pool.Release(ballView);
            }
            else
            {
                Debug.LogError("ProjectileController pool为空，不能归还球", this);
            }
        }

        private static bool IsBonusWall(BallView ball)
        {
            return ball != null && ball.ColorType == BonusBallManager.BonusColorIndex;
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
            float nearestDistance = float.MaxValue;

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = hitBuffer[i];
                if (hit.collider == null)
                    continue;

                BallView hitBall = hit.collider.GetComponentInParent<BallView>();
                if (hitBall == null || hitBall == ballView || !hitBall.HasGridPosition)
                    continue;

                if (hit.distance < nearestDistance)
                {
                    nearestDistance = hit.distance;
                    nearestBall = hitBall;
                }
            }

            if (nearestBall == null)
                return false;

            Vector3 originalCollisionPosition = origin + direction * nearestDistance;
            Vector3 originalProjectileDirection = direction.normalized;

            if (IsBonusWall(nearestBall))
            {
                Vector3 hitPoint = origin + direction * nearestDistance;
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

                BallFlightEffects bonusFx = BallFlightEffects.Get();
                bonusFx.PushTrailPoint(hitPoint);
                bonusFx.PlayImpact(
                    hitPoint,
                    localNormal,
                    effectColor,
                    BallImpactKind.Bonus);

                isLaunchStretch = false;
                scalePulseTimer = ScalePulseDuration;
                BallImpactFeedback.Get().PlayBonusBounceFeedback();
                GameAudioManager.PlayBonusBounce();

                bouncedThisStep = true;

                if (maxBounceCount >= 0 && bounceCount >= maxBounceCount)
                {
                    resolved = true;
                    launched = false;

                    RefundPropOnMiss();

                    if (launcher != null)
                        launcher.OnProjectileMiss();

                    ReturnToPool();
                    return true;
                }

                Debug.Log("<color=yellow>[奖励球] 墙壁反弹</color>");
                return false;
            }

            transform.position = originalCollisionPosition;

            BallFlightEffects fx = BallFlightEffects.Get();
            fx.PushTrailPoint(originalCollisionPosition);
            fx.PlayImpact(
                originalCollisionPosition,
                new Vector2(-originalProjectileDirection.x, -originalProjectileDirection.y),
                effectColor,
                BallImpactKind.Land);

            resolved = true;
            launched = false;

            Collider projectileCollider = GetComponent<Collider>();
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