using UnityEngine;
using System.Collections.Generic;
namespace HexBubble
{
    public class BallLauncher : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Transform muzzle;
        [SerializeField] private AimPlaneController planeController;
        [SerializeField] private BallMatchManager matchManager;
        [SerializeField] private BallPool pool;
        [Header("Projectile Settings")]
        [SerializeField] private float projectileSpeed = 15f;
        [SerializeField] private float projectileRadius = 0.4f;
        [SerializeField] private LayerMask ballLayers;
        [SerializeField] private float minX = -4f;
        [SerializeField] private float maxX = 4f;
        [SerializeField] private int maxWallBounceCount = 3;
        [Header("Ammo")]
        [SerializeField] private int initialShotCount = 20;
        [Header("Double Ball Queue")]
        [SerializeField] private float queueSpacing = 1.0f;

        private int remainingShots;
        private bool ready = true;
        private Queue<BallView> waitingBalls = new Queue<BallView>();
        private int totalColors = 6;

        public bool CanShoot => ready && remainingShots > 0 && waitingBalls.Count > 0;

        private void Start()
        {
            remainingShots = initialShotCount;
            SpawnBallToQueue();
            SpawnBallToQueue();
            UpdateQueueVisuals();
        }

        private void SpawnBallToQueue()
        {
            if (pool == null) return;
            int randomColor = Random.Range(0, totalColors);
            BallView newBall = pool.Get(randomColor);

            if (newBall == null) return;

            if (newBall.Body != null)
            {
                newBall.Body.isKinematic = true;
                newBall.Body.useGravity = false;
            }
            Collider col = newBall.GetComponent<Collider>();
            if (col != null) col.enabled = false;
            newBall.transform.position = muzzle.position;
            newBall.transform.rotation = muzzle.rotation;
            newBall.transform.SetParent(muzzle);

            var fallComp = newBall.GetComponent<BallFallController>();


            waitingBalls.Enqueue(newBall);
        }

        public void UpdateQueueVisuals()
        {
            Queue<BallView> cleanQueue = new Queue<BallView>();
            while (waitingBalls.Count > 0)
            {
                BallView b = waitingBalls.Dequeue();
                if (b != null) cleanQueue.Enqueue(b);
            }
            waitingBalls = cleanQueue;
            if (waitingBalls.Count == 0) return;

            BallView[] balls = waitingBalls.ToArray();
            if (balls.Length > 0)
            {
                balls[0].transform.position = muzzle.position + muzzle.right * (queueSpacing * -0.5f);
                balls[0].name = "LeftBall";
            }
            if (balls.Length > 1)
            {
                balls[1].transform.position = muzzle.position + muzzle.right * (queueSpacing * 0.5f);
                balls[1].name = "RightBall";
            }
        }

        public int GetClickedBallIndex(Vector2 screenPos)
        {
            UpdateQueueVisuals();
            if (waitingBalls.Count == 0) return -1;
            BallView[] balls = waitingBalls.ToArray();
            Camera cam = Camera.main;
            float minDist = float.MaxValue;
            int clickedIndex = -1;
            for (int i = 0; i < balls.Length; i++)
            {
                if (balls[i] == null) continue;
                Vector3 screenPt = cam.WorldToScreenPoint(balls[i].transform.position);
                float dist = Vector2.Distance(screenPos, screenPt);
                if (dist < 150f && dist < minDist)
                {
                    minDist = dist;
                    clickedIndex = i;
                }
            }
            return clickedIndex;
        }

        public bool TryShoot(int indexToShoot, Vector2 direction)
        {
            if (!CanShoot || direction.sqrMagnitude < 0.0001f) return false;
            UpdateQueueVisuals();
            if (indexToShoot >= waitingBalls.Count) return false;

            BallView[] ballsArray = waitingBalls.ToArray();
            BallView projectile = ballsArray[indexToShoot];
            if (projectile == null) return false;

            waitingBalls.Clear();
            for (int i = 0; i < ballsArray.Length; i++)
            {
                if (i != indexToShoot && ballsArray[i] != null)
                    waitingBalls.Enqueue(ballsArray[i]);
            }

            projectile.transform.SetParent(null);
            projectile.transform.position = muzzle.position;

            Collider col = projectile.GetComponent<Collider>();
            if (col != null) col.enabled = true;

            ProjectileController controller = projectile.GetComponent<ProjectileController>();
            if (controller == null) controller = projectile.gameObject.AddComponent<ProjectileController>();

            Vector2 muzzleLocal = planeController.WorldToPlane(muzzle.position);
            controller.Launch(this, planeController, muzzleLocal, direction.normalized, matchManager,
                pool, // 新增传入pool
                projectileSpeed, projectileRadius, ballLayers, minX, maxX, maxWallBounceCount);

            remainingShots--;
            ready = false;
            UpdateQueueVisuals();
            return true;
        }

        public void OnRoundResolved()
        {
            ready = true;
            while (waitingBalls.Count < 2)
            {
                SpawnBallToQueue();
            }
            UpdateQueueVisuals();
        }

        public void OnProjectileMiss()
        {
            OnRoundResolved();
        }
    }
}
