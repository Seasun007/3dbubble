
using UnityEngine;
using System.Collections;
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
        [Tooltip("主球的缩放大小")]
        [SerializeField] private float mainBallScale = 1.0f;

        [Tooltip("备选球的缩放大小")]
        [SerializeField] private float backupBallScale = 0.5f;

        [Tooltip("备选球相对于炮口的位置偏移")]
        [SerializeField]
        private Vector3 backupBallOffset =
            new Vector3(0.8f, -0.5f, 0f);

        [Header("Queue Animation")]
        [Tooltip("球切换动画持续时间")]
        [SerializeField, Min(0.01f)]
        private float queueAnimationDuration = 0.3f;

        [Tooltip("圆弧高度倍率")]
        [SerializeField, Min(0f)]
        private float queueArcHeightMultiplier = 0.25f;

        [Tooltip("圆弧运动方向，默认世界向上")]
        [SerializeField]
        private Vector3 queueArcDirection = Vector3.up;

        [Header("Launch Position")]
        [SerializeField] private float launchHeightOffset = 0.5f;

        private int remainingShots;
        private bool ready = true;
        private bool isAnimatingQueue;

        private Queue<BallView> waitingBalls =
            new Queue<BallView>();

        private int totalColors = 6;

        public bool CanShoot =>
            ready &&
            !isAnimatingQueue &&
            remainingShots > 0 &&
            waitingBalls.Count > 0;

        private void Start()
        {
            remainingShots = initialShotCount;

            SpawnBallToQueue();
            SpawnBallToQueue();

            UpdateQueueVisuals();
        }

        private void SpawnBallToQueue()
        {
            if (pool == null)
                return;

            int randomColor = Random.Range(0, totalColors);

            BallView newBall = pool.Get(randomColor);

            if (newBall == null)
                return;

            if (newBall.Body != null)
            {
                newBall.Body.isKinematic = true;
                newBall.Body.useGravity = false;
            }

            Collider col = newBall.GetComponent<Collider>();

            if (col != null)
                col.enabled = false;

            newBall.transform.position = muzzle.position;
            newBall.transform.rotation = muzzle.rotation;
            newBall.transform.SetParent(muzzle, true);

            newBall.transform.localScale =
                Vector3.one * backupBallScale;

            waitingBalls.Enqueue(newBall);
        }

        /// <summary>
        /// 更新主球和备选球的静态位置。
        /// 发射期间和动画期间不更新。
        /// </summary>
        public void UpdateQueueVisuals()
        {
            if (!ready || isAnimatingQueue)
                return;

            Queue<BallView> cleanQueue =
                new Queue<BallView>();

            while (waitingBalls.Count > 0)
            {
                BallView ball = waitingBalls.Dequeue();

                if (ball != null)
                    cleanQueue.Enqueue(ball);
            }

            waitingBalls = cleanQueue;

            if (waitingBalls.Count == 0)
                return;

            BallView[] balls = waitingBalls.ToArray();

            if (balls.Length > 0 && balls[0] != null)
            {
                balls[0].transform.position =
                    GetLaunchWorldPosition();

                balls[0].transform.localScale =
                    Vector3.one * mainBallScale;

                balls[0].name = "MainBall";
            }

            if (balls.Length > 1 && balls[1] != null)
            {
                balls[1].transform.position =
                    GetBackupWorldPosition();

                balls[1].transform.localScale =
                    Vector3.one * backupBallScale;

                balls[1].name = "BackupBall";
            }
        }

        /// <summary>
        /// 获取备选球位置。
        /// </summary>
        private Vector3 GetBackupWorldPosition()
        {
            return muzzle.position +
                   muzzle.TransformVector(backupBallOffset);
        }

        /// <summary>
        /// 检查是否点中主球。
        /// </summary>
        public bool IsPointerOnMainBall(Vector2 screenPos)
        {
            if (!ready || isAnimatingQueue)
                return false;

            UpdateQueueVisuals();

            if (waitingBalls.Count == 0)
                return false;

            BallView mainBall = waitingBalls.Peek();

            if (mainBall == null)
                return false;

            Vector3 screenPt =
                Camera.main.WorldToScreenPoint(
                    mainBall.transform.position
                );

            return Vector2.Distance(screenPos, screenPt) < 150f;
        }

        /// <summary>
        /// 检查是否点中备选球。
        /// </summary>
        public bool IsPointerOnBackupBall(Vector2 screenPos)
        {
            if (!ready || isAnimatingQueue)
                return false;

            UpdateQueueVisuals();

            if (waitingBalls.Count < 2)
                return false;

            BallView backupBall =
                waitingBalls.ToArray()[1];

            if (backupBall == null)
                return false;

            Vector3 screenPt =
                Camera.main.WorldToScreenPoint(
                    backupBall.transform.position
                );

            return Vector2.Distance(screenPos, screenPt) < 120f;
        }

        /// <summary>
        /// 手动交换主球和备选球。
        /// </summary>
        public void SwapQueue()
        {
            if (!ready ||
                isAnimatingQueue ||
                waitingBalls.Count < 2)
            {
                return;
            }

            BallView[] ballsArray = waitingBalls.ToArray();

            BallView mainBall = ballsArray[0];
            BallView backupBall = ballsArray[1];

            waitingBalls.Clear();

            waitingBalls.Enqueue(backupBall);
            waitingBalls.Enqueue(mainBall);

            StartQueueAnimation();
        }

        /// <summary>
        /// 发射主球。
        /// 发射后主球位置保持空白。
        /// </summary>
        public bool TryShoot(int indexToShoot, Vector2 direction)
        {
            if (!CanShoot ||
                direction.sqrMagnitude < 0.0001f)
            {
                return false;
            }

            UpdateQueueVisuals();

            if (indexToShoot < 0 ||
                indexToShoot >= waitingBalls.Count)
            {
                return false;
            }

            BallView[] ballsArray = waitingBalls.ToArray();

            BallView projectile = ballsArray[indexToShoot];

            if (projectile == null)
                return false;

            waitingBalls.Clear();

            for (int i = 0; i < ballsArray.Length; i++)
            {
                if (i != indexToShoot &&
                    ballsArray[i] != null)
                {
                    waitingBalls.Enqueue(ballsArray[i]);
                }
            }

            projectile.transform.SetParent(null);

            projectile.transform.position =
                GetLaunchWorldPosition();

            projectile.transform.localScale =
                Vector3.one * mainBallScale;

            Collider col = projectile.GetComponent<Collider>();

            if (col != null)
                col.enabled = true;

            ProjectileController controller =
                projectile.GetComponent<ProjectileController>();

            if (controller == null)
            {
                controller =
                    projectile.gameObject.AddComponent<ProjectileController>();
            }

            Vector2 muzzleLocal =
                planeController.WorldToPlane(
                    GetLaunchWorldPosition()
                );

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

            // 锁定队列视觉。
            // 不移动备选球，主球位置保持空白。
            ready = false;

            return true;
        }

        /// <summary>
        /// 发射球完成碰撞处理后调用。
        /// </summary>
        public void OnRoundResolved()
        {
            if (isAnimatingQueue)
                return;

            ready = false;

            while (waitingBalls.Count < 2)
            {
                SpawnBallToQueue();
            }

            if (waitingBalls.Count == 0)
            {
                ready = true;
                return;
            }

            StartQueueAnimation();
        }

        /// <summary>
        /// 发射球未命中时调用。
        /// </summary>
        public void OnProjectileMiss()
        {
            OnRoundResolved();
        }

        /// <summary>
        /// 开始队列切换动画。
        /// </summary>
        private void StartQueueAnimation()
        {
            if (isAnimatingQueue)
                return;

            StartCoroutine(AnimateQueueTransition());
        }

        /// <summary>
        /// 两个球沿圆弧轨迹交换位置。
        /// 同时完成缩放动画。
        /// </summary>
        private IEnumerator AnimateQueueTransition()
        {
            BallView[] balls = waitingBalls.ToArray();

            if (balls.Length == 0)
            {
                ready = true;
                yield break;
            }

            isAnimatingQueue = true;
            ready = false;

            BallView mainBall =
                balls.Length > 0 ? balls[0] : null;

            BallView backupBall =
                balls.Length > 1 ? balls[1] : null;

            Vector3 mainStartPosition =
                mainBall != null
                    ? mainBall.transform.position
                    : Vector3.zero;

            Vector3 backupStartPosition =
                backupBall != null
                    ? backupBall.transform.position
                    : Vector3.zero;

            Vector3 mainStartScale =
                mainBall != null
                    ? mainBall.transform.localScale
                    : Vector3.zero;

            Vector3 backupStartScale =
                backupBall != null
                    ? backupBall.transform.localScale
                    : Vector3.zero;

            Vector3 mainTargetPosition =
                GetLaunchWorldPosition();

            Vector3 backupTargetPosition =
                GetBackupWorldPosition();

            Vector3 mainTargetScale =
                Vector3.one * mainBallScale;

            Vector3 backupTargetScale =
                Vector3.one * backupBallScale;

            if (mainBall != null)
                mainBall.name = "MainBall";

            if (backupBall != null)
                backupBall.name = "BackupBall";

            float timer = 0f;

            float duration =
                Mathf.Max(0.01f, queueAnimationDuration);

            float distance = Vector3.Distance(
                mainStartPosition,
                mainTargetPosition
            );

            float arcHeight =
                distance * queueArcHeightMultiplier;

            Vector3 arcDirection =
                queueArcDirection.sqrMagnitude > 0.001f
                    ? queueArcDirection.normalized
                    : Vector3.up;

            while (timer < duration)
            {
                timer += Time.deltaTime;

                float t = Mathf.Clamp01(timer / duration);

                float smoothT =
                    Mathf.SmoothStep(0f, 1f, t);

                if (mainBall != null)
                {
                    mainBall.transform.position =
                        GetArcPosition(
                            mainStartPosition,
                            mainTargetPosition,
                            smoothT,
                            arcHeight,
                            arcDirection
                        );

                    mainBall.transform.localScale =
                        Vector3.Lerp(
                            mainStartScale,
                            mainTargetScale,
                            smoothT
                        );
                }

                if (backupBall != null)
                {
                    backupBall.transform.position =
                        GetArcPosition(
                            backupStartPosition,
                            backupTargetPosition,
                            smoothT,
                            arcHeight,
                            arcDirection
                        );

                    backupBall.transform.localScale =
                        Vector3.Lerp(
                            backupStartScale,
                            backupTargetScale,
                            smoothT
                        );
                }

                yield return null;
            }

            if (mainBall != null)
            {
                mainBall.transform.position =
                    mainTargetPosition;

                mainBall.transform.localScale =
                    mainTargetScale;
            }

            if (backupBall != null)
            {
                backupBall.transform.position =
                    backupTargetPosition;

                backupBall.transform.localScale =
                    backupTargetScale;
            }

            isAnimatingQueue = false;
            ready = true;
        }

        /// <summary>
        /// 根据起点、终点和圆弧高度计算运动位置。
        /// </summary>
        private Vector3 GetArcPosition(
            Vector3 start,
            Vector3 end,
            float t,
            float height,
            Vector3 arcDirection)
        {
            Vector3 position = Vector3.Lerp(start, end, t);

            float arc =
                Mathf.Sin(t * Mathf.PI) * height;

            position += arcDirection * arc;

            return position;
        }

        /// <summary>
        /// 主球中心、瞄准线起点、实际发射起点统一使用这个位置。
        /// </summary>
        public Vector3 GetLaunchWorldPosition()
        {
            return muzzle.position +
                   muzzle.up * launchHeightOffset;
        }

        /// <summary>
        /// 预测器和实际发射使用相同的碰撞半径。
        /// </summary>
        public float GetProjectileCollisionRadius()
        {
            return projectileRadius * mainBallScale;
        }

        /// <summary>
        /// 重开关卡时重置发射器。
        /// </summary>
        public void ResetForRestart()
        {
            // 停止队列动画
            StopAllCoroutines();

            isAnimatingQueue = false;
            ready = true;

            // 回收等待发射的球
            while (waitingBalls.Count > 0)
            {
                BallView ball = waitingBalls.Dequeue();

                if (ball != null &&
                    !ball.IsReleased &&
                    pool != null)
                {
                    pool.Release(ball);
                }
            }

            // 清理当前正在飞行的发射球
            ProjectileController[] projectiles =
                FindObjectsOfType<ProjectileController>();

            foreach (ProjectileController projectile in projectiles)
            {
                if (projectile == null)
                    continue;

                BallView ball = projectile.GetComponent<BallView>();

                projectile.StopProjectile();

                if (ball != null &&
                    !ball.IsReleased &&
                    pool != null)
                {
                    pool.Release(ball);
                }
            }

            // 恢复初始发射次数
            remainingShots = initialShotCount;

            Debug.Log("[BallLauncher] 发射器重置完成");
        }
    }
}
