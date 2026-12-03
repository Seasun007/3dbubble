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
            BallFlightSolver.Step(ref planePosition, ref planeDirection, stepDistance, minX, maxX, true, maxBounceCount, ref bounceCount);
            travelled += stepDistance;
            transform.position = planeController.PlaneToWorld(planePosition);

            CheckBallCollision();

            if (travelled >= maxTravelDistance)
            {
                resolved = true;
                if (launcher != null) launcher.OnProjectileMiss();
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

        private void CheckBallCollision()
        {
            int count = Physics.OverlapSphereNonAlloc(transform.position, collisionRadius, overlapResults, ballLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider other = overlapResults[i];
                if (other == null || other.transform == transform || other.transform.IsChildOf(transform)) continue;
                BallView hitBall = other.GetComponentInParent<BallView>();
                if (hitBall == null || hitBall == ballView || !hitBall.HasGridPosition) continue;

                resolved = true;
                launched = false;
                GetComponent<Collider>().enabled = true;

                // ★ 球的去留交给 matchManager（吸附 / 消除 / 回收都由它决定）
                if (matchManager != null)
                    matchManager.HandleProjectileHit(ballView, hitBall);

                // ★ 只停住自己，不回收球，也不重复调 OnRoundResolved
                StopProjectile();
                return;
            }
        }
    }
}