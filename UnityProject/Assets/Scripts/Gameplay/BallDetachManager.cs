using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace HexBubble
{
    public class BallDetachManager : MonoBehaviour
    {
        [Header("掉落球设置")]
        [SerializeField]
        private Transform fallingBallRoot;

        [Header("对象池")]
        [SerializeField]
        private BallPool ballPool;

        [Header("连锁脱离设置")]
        [Tooltip("距离命中中心每增加1米，增加的启动延迟")]
        [SerializeField, Min(0f)]
        private float spreadDelayPerUnit = 0.025f;

        [Tooltip("最远球体允许的最大启动延迟")]
        [SerializeField, Min(0f)]
        private float maxSpreadDelay = 0.08f;

        [Header("多米诺波浪律动设置")]
        [SerializeField]
        private bool useDominoCascade = true;

        [Tooltip("同色球多米诺波浪扩散每单位延迟")]
        [SerializeField, Min(0f)]
        private float cascadeSpreadPerUnit = 0.018f;

        [Tooltip("同色球波浪最大总延迟")]
        [SerializeField, Min(0f)]
        private float cascadeMaxDelay = 0.08f;

        [Tooltip("同一批悬空球是否统一起落时间（关闭后再按浮空组内依次间隔掉落）")]
        [SerializeField]
        private bool syncFloatingDropStartTime = true;

        [Tooltip("悬空球非同步模式下的组内步长（秒）")]
        [SerializeField, Min(0f)]
        private float floatCascadeStepDelay = 0.014f;

        [Tooltip("悬空球非同步模式下的总延迟上限（秒）")]
        [SerializeField, Min(0f)]
        private float floatCascadeMaxDelay = 0.14f;

        [Header("掉落球图层")]
        [SerializeField]
        private string fallingLayerName = "FallingBall";

        // 正在掉落或等待回收的球
        private readonly HashSet<BallView> activeFallingBalls =
            new HashSet<BallView>();

        // 等待所有掉落球回收后执行的操作
        private readonly Queue<Action> waitingActions =
            new Queue<Action>();

        private int fallingLayer = -1;

        /// <summary>
        /// 当前是否还有球正在掉落或等待回收。
        /// 供 BallGrid 等其他脚本查询。
        /// </summary>
        public bool HasActiveFalls
        {
            get
            {
                return activeFallingBalls.Count > 0;
            }
        }

        /// <summary>
        /// 是否所有掉落球都已经落到指定世界坐标 Y 的下方。
        /// </summary>
        public bool AreAllFallingBallsBelowY(float thresholdY)
        {
            foreach (BallView ball in activeFallingBalls)
            {
                if (ball == null || ball.IsReleased)
                    continue;

                if (ball.transform.position.y > thresholdY)
                    return false;
            }

            return true;
        }

        private void Awake()
        {
            fallingLayer = LayerMask.NameToLayer(fallingLayerName);

            if (fallingLayer == -1)
            {
                Debug.LogError(
                    $"[BallDetachManager] 找不到 Layer：{fallingLayerName}，" +
                    "请先在 Unity 中创建该 Layer。"
                );
            }
            else
            {
                // 掉落球之间 & 掉落球与静止球阵之间统一走 Layer 级忽略（O(1)），
                // 彻底避免每次大消除调用数万次 Physics.IgnoreCollision 导致 WebGL/手机掉帧卡顿
                Physics.IgnoreLayerCollision(fallingLayer, fallingLayer, true);

                int gridLayer = LayerMask.NameToLayer("GridBall");
                if (gridLayer != -1)
                    Physics.IgnoreLayerCollision(gridLayer, fallingLayer, true);
            }

            if (fallingBallRoot == null)
                fallingBallRoot = transform;

            if (ballPool == null)
                ballPool = FindObjectOfType<BallPool>();
        }

        /// <summary>
        /// 分离同色消除球。
        /// 根据球距离命中中心的远近，安排轻微启动时间差。
        /// </summary>
        public void DetachMatchedBalls(
            BallGrid grid,
            List<BallView> matchedBalls,
            Vector3 popCenter)
        {
            if (matchedBalls == null || matchedBalls.Count == 0)
                return;

            List<BallView> preparedBalls = PrepareBalls(
                grid,
                matchedBalls
            );

            if (preparedBalls.Count == 0)
                return;

            StartCoroutine(
                ProcessMatchedBalls(preparedBalls, popCenter, grid)
            );
        }

        /// <summary>
        /// 分离失去支撑的悬空球。
        /// 先按六边形连通性划分为独立悬空组，整组统一判定正常掉落或下穿，并以统一时间整齐脱离，避免多组混杂分裂。
        /// </summary>
        public void DetachFloatingBalls(
            BallGrid grid,
            List<BallView> floatingBalls,
            Vector3? cascadeOrigin = null)
        {
            if (floatingBalls == null || floatingBalls.Count == 0)
                return;

            var originalPositions = new Dictionary<BallView, GridPosition>(floatingBalls.Count);
            var posToBall = new Dictionary<GridPosition, BallView>(floatingBalls.Count);
            for (int i = 0; i < floatingBalls.Count; i++)
            {
                BallView b = floatingBalls[i];
                if (b != null && b.HasGridPosition)
                {
                    originalPositions[b] = b.GridPosition;
                    posToBall[b.GridPosition] = b;
                }
            }

            List<BallView> preparedBalls = PrepareBalls(
                grid,
                floatingBalls
            );

            if (preparedBalls.Count == 0)
                return;

            // 先按六边形连通性分成各个独立悬空组；整组统一判定是否下方有阻挡球，防止同一片球被撕成两层速度
            var passUnderMap = BuildIslandPassUnderMap(grid, preparedBalls, originalPositions, posToBall);

            if (syncFloatingDropStartTime || !useDominoCascade)
            {
                for (int i = 0; i < preparedBalls.Count; i++)
                {
                    BallView ball = preparedBalls[i];
                    if (ball == null || ball.IsReleased || !activeFallingBalls.Contains(ball))
                        continue;

                    BallFallController fallController = ball.GetComponent<BallFallController>();
                    if (fallController == null)
                        continue;

                    bool passUnderGrid = passUnderMap.TryGetValue(ball, out bool under) && under;
                    fallController.FallDirectly(passUnderGrid, grid);
                }
                return;
            }

            var passUnderFlags = new List<bool>(preparedBalls.Count);
            for (int i = 0; i < preparedBalls.Count; i++)
            {
                BallView ball = preparedBalls[i];
                passUnderFlags.Add(ball != null && passUnderMap.TryGetValue(ball, out bool under) && under);
            }

            StartCoroutine(ProcessFloatingBalls(preparedBalls, passUnderFlags, grid));
        }

        private static Dictionary<BallView, bool> BuildIslandPassUnderMap(
            BallGrid grid,
            List<BallView> preparedBalls,
            Dictionary<BallView, GridPosition> originalPositions,
            Dictionary<GridPosition, BallView> posToBall)
        {
            var result = new Dictionary<BallView, bool>(preparedBalls.Count);
            var visited = new HashSet<BallView>();
            var queue = new Queue<BallView>();
            var island = new List<BallView>();
            var neighbors = new List<GridPosition>(6);

            for (int i = 0; i < preparedBalls.Count; i++)
            {
                BallView seed = preparedBalls[i];
                if (seed == null || visited.Contains(seed))
                    continue;

                island.Clear();
                queue.Clear();
                visited.Add(seed);
                queue.Enqueue(seed);

                bool islandBlockedBelow = false;

                while (queue.Count > 0)
                {
                    BallView cur = queue.Dequeue();
                    island.Add(cur);

                    if (!originalPositions.TryGetValue(cur, out GridPosition curPos))
                        continue;

                    if (!islandBlockedBelow && HasRemainingBlockerBelow(grid, curPos))
                        islandBlockedBelow = true;

                    if (grid == null)
                        continue;

                    neighbors.Clear();
                    grid.GetNeighbors(curPos, neighbors);
                    for (int n = 0; n < neighbors.Count; n++)
                    {
                        if (posToBall.TryGetValue(neighbors[n], out BallView nb) &&
                            nb != null &&
                            visited.Add(nb))
                        {
                            queue.Enqueue(nb);
                        }
                    }
                }

                for (int k = 0; k < island.Count; k++)
                    result[island[k]] = islandBlockedBelow;
            }

            return result;
        }

        private static bool HasRemainingBlockerBelow(BallGrid grid, GridPosition origPos)
        {
            if (grid == null || grid.RowCount <= 0)
                return false;

            int minCol = Mathf.Max(0, origPos.Col - 2);
            int maxCol = Mathf.Min(grid.ColumnCount - 1, origPos.Col + 2);

            for (int r = origPos.Row + 1; r < grid.RowCount; r++)
            {
                for (int c = minCol; c <= maxCol; c++)
                {
                    if (!grid.IsEmpty(new GridPosition(r, c)))
                        return true;
                }
            }

            return false;
        }

        private IEnumerator ProcessFloatingBalls(
            List<BallView> balls,
            List<bool> passUnderFlags,
            BallGrid grid)
        {
            if (balls == null || balls.Count == 0)
                yield break;

            float totalDuration = balls.Count > 1
                ? Mathf.Min(floatCascadeMaxDelay, floatCascadeStepDelay * (balls.Count - 1))
                : 0f;
            float stepDelay = (balls.Count > 1 && totalDuration > 0f)
                ? totalDuration / (balls.Count - 1)
                : 0f;

            float elapsed = 0f;
            int index = 0;

            while (index < balls.Count)
            {
                while (index < balls.Count && (stepDelay <= 0f || elapsed >= index * stepDelay))
                {
                    BallView ball = balls[index];
                    bool passUnderGrid = index < passUnderFlags.Count && passUnderFlags[index];
                    index++;

                    if (ball == null || ball.IsReleased || !activeFallingBalls.Contains(ball))
                        continue;

                    BallFallController fallController = ball.GetComponent<BallFallController>();
                    if (fallController == null)
                        continue;

                    fallController.FallDirectly(passUnderGrid, grid);
                }

                if (index < balls.Count)
                {
                    yield return null;
                    elapsed += Time.deltaTime;
                }
            }
        }

        /// <summary>
        /// 准备所有需要掉落的球：
        /// 1. 从网格移除。
        /// 2. 移动到掉落球根节点。
        /// 3. 设置 FallingBall 图层。
        /// 4. 准备 Rigidbody 和 Collider。
        /// 5. 注册掉落完成事件。
        /// </summary>
        private List<BallView> PrepareBalls(
            BallGrid grid,
            List<BallView> balls)
        {
            List<BallView> preparedBalls =
                new List<BallView>();

            if (balls == null)
                return preparedBalls;

            for (int i = 0; i < balls.Count; i++)
            {
                BallView ball = balls[i];

                if (ball == null || ball.IsReleased)
                    continue;

                // 防止同一个球重复进入掉落流程。
                if (activeFallingBalls.Contains(ball))
                    continue;

                // 若该球仍有受击弹簧偏移/缩放，脱离前先复位，避免捕获到受击临时缩放
                BallImpactFeedback.TryGet()?.ClearBall(ball);

                // 从网格移除。
                if (grid != null && ball.HasGridPosition)
                {
                    grid.RemoveBall(ball);
                }

                // 移动到掉落球根节点，保留世界坐标。
                if (fallingBallRoot != null)
                {
                    ball.transform.SetParent(
                        fallingBallRoot,
                        true
                    );
                }

                // 设置 FallingBall 图层。
                if (fallingLayer != -1)
                {
                    SetLayerRecursively(
                        ball.gameObject,
                        fallingLayer
                    );
                }

                // 确保碰撞体有效。
                Collider ballCollider =
                    ball.GetComponent<Collider>();

                if (ballCollider != null)
                {
                    ballCollider.enabled = true;
                    ballCollider.isTrigger = false;
                }

                // 获取或添加掉落控制器。
                BallFallController fallController =
                    ball.GetComponent<BallFallController>();

                if (fallController == null)
                {
                    fallController =
                        ball.gameObject.AddComponent<BallFallController>();
                }

                // 避免重复订阅事件。
                fallController.OnFallFinished -= OnBallFallFinished;
                fallController.OnFallFinished += OnBallFallFinished;

                // 准备 Rigidbody（确保为干净的 Kinematic + Discrete 状态）。
                ball.ResetBodyToKinematic(true);

                // 加入正在掉落的集合。
                activeFallingBalls.Add(ball);

                preparedBalls.Add(ball);
            }

            return preparedBalls;
        }

        /// <summary>
        /// 递归设置物体及其所有子物体的 Layer。
        /// </summary>
        private void SetLayerRecursively(
            GameObject target,
            int layer)
        {
            if (target == null)
                return;

            target.layer = layer;

            foreach (Transform child in target.transform)
            {
                SetLayerRecursively(
                    child.gameObject,
                    layer
                );
            }
        }

        /// <summary>
        /// 安排同色球脱离。
        /// 距离命中中心越近，越早开始脱离。
        /// </summary>
        private IEnumerator ProcessMatchedBalls(
            List<BallView> balls,
            Vector3 popCenter,
            BallGrid grid)
        {
            int totalStarted = 0;
            float unitDelay = useDominoCascade
                ? Mathf.Min(spreadDelayPerUnit, cascadeSpreadPerUnit)
                : spreadDelayPerUnit;
            float delayCap = useDominoCascade
                ? Mathf.Min(maxSpreadDelay, cascadeMaxDelay)
                : maxSpreadDelay;

            for (int i = 0; i < balls.Count; i++)
            {
                BallView ball = balls[i];

                if (ball == null || ball.IsReleased)
                    continue;

                float distance = Vector3.Distance(
                    ball.transform.position,
                    popCenter
                );

                float delay = Mathf.Clamp(
                    distance * unitDelay,
                    0f,
                    delayCap
                );

                StartCoroutine(
                    PopBallAfterDelay(
                        ball,
                        delay,
                        popCenter,
                        grid
                    )
                );

                totalStarted++;
            }

#if UNITY_EDITOR
            Debug.Log(
                $"[BallDetachManager] 已安排 {totalStarted} 个同色球脱离。"
            );
#endif

            yield break;
        }

        /// <summary>
        /// 等待指定时间后，让球开始脱离。
        /// </summary>
        private IEnumerator PopBallAfterDelay(
            BallView ball,
            float delay,
            Vector3 popCenter,
            BallGrid grid)
        {
            if (delay > 0f)
                yield return new WaitForSeconds(delay);

            if (ball == null || ball.IsReleased)
                yield break;

            if (!activeFallingBalls.Contains(ball))
                yield break;

            BallFallController fallController =
                ball.GetComponent<BallFallController>();

            if (fallController == null)
                yield break;

            fallController.PopAndFall(popCenter, grid);
        }

        /// <summary>
        /// 球掉落完成。
        /// 通知对象池回收，并更新掉落球计数。
        /// </summary>
        private void OnBallFallFinished(BallView ball)
        {
            if (ball == null)
                return;

            BallFallController fallController =
                ball.GetComponent<BallFallController>();

            if (fallController != null)
            {
                fallController.OnFallFinished -= OnBallFallFinished;
            }

            if (ballPool != null && !ball.IsReleased)
            {
                // Release 内部会回调 NotifyBallReleased
                ballPool.Release(ball);
            }
            else
            {
                NotifyBallReleased(ball);
            }
        }

        /// <summary>
        /// 通知一个掉落球已经完成回收。
        /// 所有掉落球都完成后，执行等待操作。
        /// </summary>
        public void NotifyBallReleased(BallView ball)
        {
            if (ball != null)
                activeFallingBalls.Remove(ball);

            if (activeFallingBalls.Count == 0)
            {
                ExecuteWaitingActions();
            }
        }

        /// <summary>
        /// 所有掉落球回收后执行指定操作。
        /// 如果当前没有掉落球，则立即执行。
        /// </summary>
        public void RunAfterAllFallsFinished(Action action)
        {
            if (action == null)
                return;

            if (activeFallingBalls.Count == 0)
            {
                action.Invoke();
                return;
            }

            waitingActions.Enqueue(action);
        }

        /// <summary>
        /// 执行所有等待操作。
        /// </summary>
        private void ExecuteWaitingActions()
        {
            while (waitingActions.Count > 0)
            {
                Action action = waitingActions.Dequeue();

                try
                {
                    action?.Invoke();
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                }
            }
        }

        /// <summary>
        /// 重开关卡时清理掉落状态。
        /// </summary>
        public void ResetForRestart()
        {
            StopAllCoroutines();

            List<BallView> ballsToRelease =
                new List<BallView>(activeFallingBalls);

            activeFallingBalls.Clear();
            waitingActions.Clear();

            for (int i = 0; i < ballsToRelease.Count; i++)
            {
                BallView ball = ballsToRelease[i];

                if (ball == null)
                    continue;

                BallFallController fallController =
                    ball.GetComponent<BallFallController>();

                if (fallController != null)
                {
                    fallController.OnFallFinished -= OnBallFallFinished;
                }

                if (ballPool != null && !ball.IsReleased)
                {
                    ballPool.Release(ball);
                }
            }
        }

        private void OnDestroy()
        {
            StopAllCoroutines();

            List<BallView> remainingBalls =
                new List<BallView>(activeFallingBalls);

            activeFallingBalls.Clear();
            waitingActions.Clear();

            for (int i = 0; i < remainingBalls.Count; i++)
            {
                BallView ball = remainingBalls[i];

                if (ball == null)
                    continue;

                BallFallController fallController =
                    ball.GetComponent<BallFallController>();

                if (fallController != null)
                {
                    fallController.OnFallFinished -= OnBallFallFinished;
                }

                if (ballPool != null && !ball.IsReleased)
                {
                    ballPool.Release(ball);
                }
            }
        }
    }
}