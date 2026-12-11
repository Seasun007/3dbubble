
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
        [SerializeField] private BallGrid grid;

        [Header("Color Selection")]
        [Tooltip("按球阵中剩余球色占比加权抽取发射球，避免发出场上没有的球色")]
        [SerializeField] private bool useWeightedColor = true;

        [Tooltip("加权抽取时给每种剩余颜色保底的最小权重，防止稀有颜色永远抽不到")]
        [SerializeField, Min(0.01f)] private float minColorWeight = 0.6f;

        [Tooltip("关闭加权抽取时使用的颜色总数")]
        [SerializeField, Min(1)] private int totalColors = 6;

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

        // 颜色权重缓存，避免每发球都遍历整张球阵
        private readonly Dictionary<int, int> colorCounts =
            new Dictionary<int, int>();

        private readonly List<int> colorKeys =
            new List<int>();

        private bool colorCacheDirty = true;

        public bool CanShoot =>
            ready &&
            !isAnimatingQueue &&
            remainingShots > 0 &&
            waitingBalls.Count > 0;

        /// <summary>是否还有剩余弹药。</summary>
        public bool HasAmmo => remainingShots > 0;

        /// <summary>剩余弹药数量，供 UI 显示。</summary>
        public int RemainingShots => remainingShots;

        /// <summary>本局初始弹药上限。</summary>
        public int InitialShotCount => initialShotCount;

        /// <summary>
        /// 当前主球（即将发射的那颗）的颜色索引。
        /// 取不到时返回 -1，调用方应自行决定兜底颜色
        /// （注意 -1 同时也是奖励球的 BonusColorIndex，
        ///  但奖励球永远不会进入发射队列，所以这里不会有歧义）。
        /// 供瞄准线按球色染色使用。
        /// </summary>
        public int CurrentBallColorType
        {
            get
            {
                if (waitingBalls.Count == 0)
                    return -1;

                BallView mainBall = waitingBalls.Peek();

                return mainBall != null ? mainBall.ColorType : -1;
            }
        }

        /// <summary>
        /// 按颜色索引取该颜色的代表色。
        /// 优先从球池的 BallColorConfig 里取材质主色，
        /// 这样瞄准线颜色和球体颜色永远一致。
        /// 索引 &lt; 0 时返回 false，由调用方使用兜底色。
        /// </summary>
        public bool TryGetColorOfType(int colorType, out Color color)
        {
            color = Color.white;

            if (colorType < 0 || pool == null)
                return false;

            return pool.TryGetColorOfType(colorType, out color);
        }

        /// <summary>
        /// 是否有一发球正在飞行 / 尚未结算。
        /// 供 GameFlow 判断「弹药耗尽」时避免误判。
        /// </summary>
        public bool IsRoundResolving => !ready || isAnimatingQueue;

        private void Awake()
        {
            if (grid == null)
                grid = FindObjectOfType<BallGrid>();
        }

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

            int randomColor = PickNextColor();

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
        /// 选择下一发球的颜色。
        /// 加权模式下按球阵剩余各色球的数量占比抽取：
        /// 场上剩得多的颜色更容易被发到，已清空的颜色不会再出现。
        /// </summary>
        private int PickNextColor()
        {
            if (!useWeightedColor || grid == null)
                return Random.Range(0, Mathf.Max(1, totalColors));

            RefreshColorCache();

            if (colorKeys.Count == 0)
                return Random.Range(0, Mathf.Max(1, totalColors));

            float totalWeight = 0f;

            for (int i = 0; i < colorKeys.Count; i++)
                totalWeight += GetWeight(colorCounts[colorKeys[i]]);

            if (totalWeight <= 0f)
                return colorKeys[Random.Range(0, colorKeys.Count)];

            float roll = Random.value * totalWeight;

            for (int i = 0; i < colorKeys.Count; i++)
            {
                int key = colorKeys[i];

                roll -= GetWeight(colorCounts[key]);

                if (roll < 0f)
                    return key;
            }

            return colorKeys[colorKeys.Count - 1];
        }

        /// <summary>
        /// 剩余数量越多权重越高，但保留一个最小值，
        /// 让只剩一两个的稀有颜色也有机会被抽到。
        /// </summary>
        private float GetWeight(int remaining)
        {
            return Mathf.Max(minColorWeight, remaining);
        }

        /// <summary>
        /// 重新统计球阵中各颜色剩余数量。
        /// 仅在颜色缓存被标记为脏时执行，避免每发球都全表扫描。
        /// </summary>
        private void RefreshColorCache()
        {
            if (!colorCacheDirty)
                return;

            colorCacheDirty = false;
            colorCounts.Clear();
            colorKeys.Clear();

            if (grid == null)
            {
                // 此时拿不到球阵，保持脏标记，下次再算，
                // 否则会缓存一个空结果导致永远发出默认色。
                colorCacheDirty = true;
                return;
            }

            for (int r = 0; r < grid.RowCount; r++)
            {
                for (int c = 0; c < grid.ColumnCount; c++)
                {
                    BallView ball = grid.GetBall(new GridPosition(r, c));

                    if (ball == null || ball.ColorType < 0)
                        continue;

                    if (colorCounts.TryGetValue(ball.ColorType, out int count))
                    {
                        colorCounts[ball.ColorType] = count + 1;
                    }
                    else
                    {
                        colorCounts.Add(ball.ColorType, 1);
                        colorKeys.Add(ball.ColorType);
                    }
                }
            }
        }

        /// <summary>
        /// 标记颜色缓存失效。消除、吸附、重开关卡后都需要调用。
        /// </summary>
        public void InvalidateColorCache()
        {
            colorCacheDirty = true;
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

            // 重开后球色分布已变化，强制重算权重
            InvalidateColorCache();

            Debug.Log("[BallLauncher] 发射器重置完成");
        }
    }
}
