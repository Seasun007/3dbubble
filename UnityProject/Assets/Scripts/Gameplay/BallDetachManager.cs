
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

        [Header("按排分批启动设置")]
        [Tooltip("每排之间的启动间隔")]
        [SerializeField, Min(0f)]
        private float batchInterval = 0.7f;

        // 记录所有尚未完成回收的掉落球
        private readonly HashSet<BallView> activeFallingBalls =
            new HashSet<BallView>();

        // 等待掉落完成后执行的操作
        private readonly Queue<Action> waitingActions =
            new Queue<Action>();

        /// <summary>
        /// 是否还有球正在等待回收。
        /// </summary>
        public bool HasActiveFalls => activeFallingBalls.Count > 0;

        /// <summary>
        /// 等待所有掉落球完成回收后执行操作。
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

            Debug.Log(
                $"[掉落等待] 当前掉落球={activeFallingBalls.Count}，" +
                $"等待操作数={waitingActions.Count}"
            );
        }

        /// <summary>
        /// 同色消除球：
        /// 先保存原始排号，再统一脱离网格，
        /// 最后按照 Row 从大到小分批启动。
        /// </summary>
        public void DetachMatchedBalls(
    BallGrid grid,
    IList<BallView> balls,
    Vector3 popCenter)
        {
            Dictionary<BallView, int> originalRows =
                new Dictionary<BallView, int>();

            if (balls != null)
            {
                for (int i = 0; i < balls.Count; i++)
                {
                    BallView ball = balls[i];

                    if (ball == null || ball.IsReleased)
                        continue;

                    // 只有真正位于球阵中的球才保存 Row
                    if (ball.HasGridPosition)
                    {
                        originalRows[ball] = ball.GridPosition.Row;
                    }
                    else
                    {
                        Debug.Log(
                            $"[发射球Row待分配] {ball.name} " +
                            "没有 GridPosition，将加入第一批"
                        );
                    }
                }
            }

            List<BallView> preparedBalls =
                PrepareBalls(grid, balls);

            if (preparedBalls.Count == 0)
                return;

            Debug.Log(
                $"[同色球分离] 数量={preparedBalls.Count}，" +
                $"成功保存Row={originalRows.Count}"
            );

            StartCoroutine(
                ProcessMatchedBalls(
                    preparedBalls,
                    popCenter,
                    originalRows
                )
            );
        }

        /// <summary>
        /// 悬空球：
        /// 脱离网格后直接开启重力，不执行定向移动。
        /// </summary>
        public void DetachFloatingBalls(
            BallGrid grid,
            IList<BallView> balls)
        {
            List<BallView> preparedBalls =
                PrepareBalls(grid, balls);

            if (preparedBalls.Count == 0)
                return;

            Debug.Log(
                $"[悬空球分离] 数量={preparedBalls.Count}，直接掉落"
            );

            for (int i = 0; i < preparedBalls.Count; i++)
            {
                BallView ball = preparedBalls[i];

                if (ball == null || ball.IsReleased)
                    continue;

                BallFallController fallController =
                    ball.GetComponent<BallFallController>();

                if (fallController == null)
                    continue;

                fallController.FallDirectly();
            }
        }

        /// <summary>
        /// 从网格中移除球，分离层级并准备刚体。
        /// </summary>
        private List<BallView> PrepareBalls(
            BallGrid grid,
            IList<BallView> balls)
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

                // 从网格数据中移除
                if (ball.HasGridPosition && grid != null)
                {
                    grid.RemoveBall(ball);
                }

                // 从原来的层级分离，保持世界坐标
                if (fallingBallRoot != null)
                {
                    ball.transform.SetParent(
                        fallingBallRoot,
                        true
                    );
                }
                else
                {
                    ball.transform.SetParent(null, true);
                }

                Collider ballCollider =
                    ball.GetComponent<Collider>();

                if (ballCollider != null)
                {
                    ballCollider.enabled = true;
                    ballCollider.isTrigger = false;
                }

                // 获取掉落控制器
                BallFallController fallController =
                    ball.GetComponent<BallFallController>();

                if (fallController == null)
                {
                    fallController =
                        ball.gameObject.AddComponent<BallFallController>();
                }

                // 防止重复订阅回收事件
                fallController.OnFallFinished -= OnBallFallFinished;
                fallController.OnFallFinished += OnBallFallFinished;

                // 登记正在掉落的球
                activeFallingBalls.Add(ball);

                // 先统一保持 Kinematic，等待分批启动
                Rigidbody body = ball.Body;

                if (body != null)
                {
                    body.isKinematic = false;

                    body.velocity = Vector3.zero;
                    if (!body.isKinematic)
                    {
                        body.angularVelocity = Vector3.zero;
                    }

                    body.useGravity = false;
                    body.isKinematic = true;
                    body.detectCollisions = true;
                }

                preparedBalls.Add(ball);
            }

            return preparedBalls;
        }

        /// <summary>
        /// 按保存的原始 Row 分组。
        /// Row 越大越靠近玩家，因此从大到小启动。
        /// 同一排的球同时启动。
        /// </summary>
        private IEnumerator ProcessMatchedBalls(
            List<BallView> balls,
            Vector3 popCenter,
            Dictionary<BallView, int> originalRows)
        {
            // 使用降序排列
            SortedDictionary<int, List<BallView>> rowGroups =
                new SortedDictionary<int, List<BallView>>(
                    Comparer<int>.Create(
                        (a, b) => b.CompareTo(a)
                    )
                );

            // 第一步：按照原始Row分组
            for (int i = 0; i < balls.Count; i++)
            {
                BallView ball = balls[i];

                if (ball == null || ball.IsReleased)
                    continue;
                int row;

                if (!originalRows.TryGetValue(ball, out row))
                {
                    // 没有 GridPosition 的发射球，直接加入第一批。
                    // Row 越大越靠近玩家，因此寻找最大 Row。

                    row = 0;

                    foreach (KeyValuePair<BallView, int> pair in originalRows)
                    {
                        if (pair.Value > row)
                        {
                            row = pair.Value;
                        }
                    }

                    Debug.Log(
                        $"[发射球批次修正] {ball.name} " +
                        $"加入第一批，Row={row}"
                    );
                }

                if (!rowGroups.TryGetValue(
                    row,
                    out List<BallView> rowBalls))
                {
                    rowBalls = new List<BallView>();
                    rowGroups.Add(row, rowBalls);
                }

                rowBalls.Add(ball);
            }

            // 第二步：从最靠近玩家的排开始启动
            int batchIndex = 0;
            int totalStarted = 0;

            foreach (KeyValuePair<int, List<BallView>> group in rowGroups)
            {
                int row = group.Key;
                List<BallView> rowBalls = group.Value;

                int rowStarted = 0;

                Debug.Log(
                    $"[同色球批次开始] 批次={batchIndex + 1}，" +
                    $"Row={row}，球数量={rowBalls.Count}"
                );

                // 同一排的球同时启动
                for (int i = 0; i < rowBalls.Count; i++)
                {
                    BallView ball = rowBalls[i];

                    if (ball == null || ball.IsReleased)
                        continue;

                    BallFallController fallController =
                        ball.GetComponent<BallFallController>();

                    if (fallController == null)
                        continue;

                    fallController.PopAndFall(popCenter);

                    rowStarted++;
                    totalStarted++;
                }

                Debug.Log(
                    $"[同色球批次完成] 批次={batchIndex + 1}，" +
                    $"Row={row}，启动数量={rowStarted}"
                );

                batchIndex++;

                // 最后一排不需要等待
                if (batchIndex < rowGroups.Count &&
                    batchInterval > 0f)
                {
                    yield return new WaitForSeconds(batchInterval);
                }
            }

            Debug.Log(
                $"[同色球分批启动完成] " +
                $"批次数量={batchIndex}，" +
                $"总启动数量={totalStarted}"
            );
        }

        /// <summary>
        /// 掉落结束后，交由对象池回收。
        /// </summary>
        private void OnBallFallFinished(BallView ball)
        {
            if (ball == null || ball.IsReleased)
                return;

            if (ballPool != null)
            {
                // BallPool.Release 完成回收后会调用 NotifyBallReleased
                ballPool.Release(ball);
            }
            else
            {
                // 没有对象池时，至少清除掉落登记，避免等待永久卡住
                NotifyBallReleased(ball);
            }
        }

        /// <summary>
        /// 球完成对象池回收后，由 BallPool 调用。
        /// </summary>
        public void NotifyBallReleased(BallView ball)
        {
            if (ball == null)
                return;

            bool removed = activeFallingBalls.Remove(ball);

            if (!removed)
                return;

            Debug.Log(
                $"[掉落回收通知] {ball.name}，" +
                $"剩余掉落球={activeFallingBalls.Count}"
            );

            // 最后一个球完成回收后，执行等待操作
            if (activeFallingBalls.Count == 0)
            {
                ExecuteWaitingActions();
            }
        }

        /// <summary>
        /// 执行等待中的操作。
        /// 如果某个操作又启动了新的掉落，则暂停后续操作。
        /// </summary>
        private void ExecuteWaitingActions()
        {
            while (activeFallingBalls.Count == 0 &&
                   waitingActions.Count > 0)
            {
                Action action = waitingActions.Dequeue();

                if (action != null)
                {
                    action.Invoke();
                }
            }
        }

        /// <summary>
        /// 管理器销毁时回收剩余掉落球。
        /// </summary>
        private void OnDestroy()
        {
            if (fallingBallRoot == null || ballPool == null)
                return;

            List<BallView> remainingBalls =
                new List<BallView>();

            foreach (Transform child in fallingBallRoot)
            {
                BallView ball =
                    child.GetComponent<BallView>();

                if (ball != null && !ball.IsReleased)
                {
                    remainingBalls.Add(ball);
                }
            }

            for (int i = 0; i < remainingBalls.Count; i++)
            {
                ballPool.Release(remainingBalls[i]);
            }
        }
    }
}
