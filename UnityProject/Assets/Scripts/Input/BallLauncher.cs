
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

        [Header("Queue Visual Settings")]
        [Tooltip("待发射球（主球）的缩放大小")]
        [SerializeField] private float mainBallScale = 1.0f;

        [Tooltip("备选球的缩放大小")]
        [SerializeField] private float backupBallScale = 0.5f;

        [Tooltip("备选球相对于炮口的位置偏移（右下角可设为正X，负Y）")]
        [SerializeField] private Vector3 backupBallOffset = new Vector3(0.8f, -0.5f, 0f);

        private int remainingShots;
        private bool ready = true;
        private Queue<BallView> waitingBalls = new Queue<BallView>();
        private int totalColors = 6;

        public bool CanShoot => ready && remainingShots > 0 && waitingBalls.Count > 0;

        [Header("Launch Position")]
        [SerializeField] private float launchHeightOffset = 0.5f;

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
            newBall.transform.SetParent(muzzle, true);

            // 默认刚进队列时缩小
            newBall.transform.localScale = Vector3.one * backupBallScale;

            waitingBalls.Enqueue(newBall);
        }

        public void UpdateQueueVisuals()
        {
            // 清理空引用
            Queue<BallView> cleanQueue = new Queue<BallView>();

            while (waitingBalls.Count > 0)
            {
                BallView b = waitingBalls.Dequeue();

                if (b != null)
                    cleanQueue.Enqueue(b);
            }

            waitingBalls = cleanQueue;

            if (waitingBalls.Count == 0) return;

            BallView[] balls = waitingBalls.ToArray();

            // 1. 设置主球（第0个）
            if (balls.Length > 0 && balls[0] != null)
            {
                // 位置：炮口正上方
                balls[0].transform.position = GetLaunchWorldPosition();
                balls[0].transform.localScale = Vector3.one * mainBallScale;
                balls[0].name = "MainBall";
            }

            // 2. 设置备选球（第1个）
            if (balls.Length > 1 && balls[1] != null)
            {
                // 位置：炮口位置 + 面板设置的偏移量
                balls[1].transform.position =
                    muzzle.position + muzzle.TransformVector(backupBallOffset);

                balls[1].transform.localScale = Vector3.one * backupBallScale;
                balls[1].name = "BackupBall";
            }
        }

        // 检查是否点中主球
        public bool IsPointerOnMainBall(Vector2 screenPos)
        {
            UpdateQueueVisuals();

            if (waitingBalls.Count == 0) return false;

            BallView mainBall = waitingBalls.Peek();

            if (mainBall == null) return false;

            Vector3 screenPt = Camera.main.WorldToScreenPoint(mainBall.transform.position);

            return Vector2.Distance(screenPos, screenPt) < 150f;
        }

        // 检查是否点中备选球
        public bool IsPointerOnBackupBall(Vector2 screenPos)
        {
            UpdateQueueVisuals();

            if (waitingBalls.Count < 2) return false;

            BallView backupBall = waitingBalls.ToArray()[1];

            if (backupBall == null) return false;

            Vector3 screenPt = Camera.main.WorldToScreenPoint(backupBall.transform.position);

            return Vector2.Distance(screenPos, screenPt) < 120f;
        }

        // 执行主备球切换
        public void SwapQueue()
        {
            if (waitingBalls.Count < 2) return;

            BallView[] ballsArray = waitingBalls.ToArray();

            BallView mainBall = ballsArray[0];
            BallView backupBall = ballsArray[1];

            waitingBalls.Clear();

            waitingBalls.Enqueue(backupBall);
            waitingBalls.Enqueue(mainBall);

            UpdateQueueVisuals();
        }

        // 执行发射（AimController里固定传入0即可）
        public bool TryShoot(int indexToShoot, Vector2 direction)
        {
            if (!CanShoot || direction.sqrMagnitude < 0.0001f)
                return false;

            UpdateQueueVisuals();

            if (indexToShoot >= waitingBalls.Count)
                return false;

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
            projectile.transform.position = GetLaunchWorldPosition();

            // 发射瞬间，强制恢复正常尺寸
            projectile.transform.localScale = Vector3.one * mainBallScale;

            Collider col = projectile.GetComponent<Collider>();

            if (col != null) col.enabled = true;

            ProjectileController controller =
                projectile.GetComponent<ProjectileController>();

            if (controller == null)
                controller = projectile.gameObject.AddComponent<ProjectileController>();

            Vector2 muzzleLocal =
                planeController.WorldToPlane(GetLaunchWorldPosition());

            controller.Launch(
                this,
                planeController,
                muzzleLocal,
                direction.normalized,
                matchManager,
                pool,
                projectileSpeed,
                projectileRadius,
                ballLayers,
                minX,
                maxX,
                maxWallBounceCount
            );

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

        // 主球中心、瞄准线起点、实际发射起点统一使用这个位置
        public Vector3 GetLaunchWorldPosition()
        {
            return muzzle.position + muzzle.up * launchHeightOffset;
        }

        // 预测器和实际发射使用相同的碰撞半径
        public float GetProjectileCollisionRadius()
        {
            return projectileRadius * mainBallScale;
        }
    }
}
