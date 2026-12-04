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
        private float speed, collisionRadius, minX, maxX, maxTravelDistance = 100f;
        private int maxBounceCount;
        private LayerMask ballLayers;
        private Vector2 planePosition, planeDirection;
        private int bounceCount;
        private float travelled;
        private bool launched, resolved;
        private Collider[] overlapResults = new Collider[16];

        [SerializeField] private float maxSubstepDistance = 0.05f;
        private void Awake()
        {
            ballView = GetComponent<BallView>();
            enabled = false;
        }

        public void Launch(BallLauncher owner, AimPlaneController plane, Vector2 startLocal, Vector2 directionLocal, BallMatchManager manager,
            BallPool ballPool,
            float projectileSpeed, float radius, LayerMask layers, float wallMinX, float wallMaxX, int bounceLimit)
        {
            launcher = owner;
            pool = ballPool;
            planeController = plane;
            planePosition = startLocal;
            planeDirection = directionLocal.normalized;
            matchManager = manager;
            speed = projectileSpeed;
            collisionRadius = radius;
            collisionRadius *= transform.localScale.x; 
            ballLayers = layers;
            minX = wallMinX;
            maxX = wallMaxX;
            maxBounceCount = bounceLimit;

            launched = true;
            resolved = false;
            bounceCount = 0;
            travelled = 0f;
            GetComponent<Collider>().enabled = false;
            transform.position = planeController.PlaneToWorld(planePosition);
            enabled = true; // 开启FixedUpdate
        }

        public void StopProjectile()
        {
            resolved = true;
            launched = false;
            enabled = false; // ✅关闭，不Destroy(this)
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

            float stepDistance = speed * Time.fixedDeltaTime;

            // 将每帧移动拆成小段，避免高速运动穿过球阵
            int substeps = Mathf.Max(
                1,
                Mathf.CeilToInt(stepDistance / maxSubstepDistance)
            );

            float substepDistance = stepDistance / substeps;

            for (int i = 0; i < substeps; i++)
            {
                Vector2 previousPosition = planePosition;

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

                Vector3 previousWorld =
                    planeController.PlaneToWorld(previousPosition);

                Vector3 nextWorld =
                    planeController.PlaneToWorld(planePosition);

                Vector3 movement = nextWorld - previousWorld;
                float distance = movement.magnitude;

                if (distance > 0.00001f &&
                    CheckBallCollision(previousWorld, movement / distance, distance))
                {
                    return;
                }

                transform.position = nextWorld;
                travelled += substepDistance;
            }

            if (travelled >= maxTravelDistance)
            {
                resolved = true;

                if (launcher != null)
                    launcher.OnProjectileMiss();

                ReturnToPool();
            }
        }

        void ReturnToPool()
        {
            StopProjectile();
            // ✅只关闭组件，不 Destroy
            if (pool != null && ballView != null && !ballView.IsReleased)
            {
                pool.Release(ballView);
            }
            else
            {
                Debug.LogError("ProjectileController pool为空，不能归还球", this);
            }
        }

        private bool CheckBallCollision(
     Vector3 origin,
     Vector3 direction,
     float distance)
        {
            RaycastHit[] hits = Physics.SphereCastAll(
                origin,
                collisionRadius,
                direction,
                distance,
                ballLayers,
                QueryTriggerInteraction.Ignore
            );

            BallView nearestBall = null;
            float nearestDistance = float.MaxValue;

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

            // 停在真正的碰撞位置
            transform.position =
                origin + direction * nearestDistance;

            resolved = true;
            launched = false;

            Collider projectileCollider = GetComponent<Collider>();

            if (projectileCollider != null)
                projectileCollider.enabled = true;

            if (matchManager != null)
                matchManager.HandleProjectileHit(ballView, nearestBall);

            StopProjectile();

            return true;
        }
    }
}