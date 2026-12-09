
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
                ProcessMatchedBalls(preparedBalls, popCenter)
            );
        }

        /// <summary>
        /// 分离失去支撑的悬空球。
        /// 悬空球直接进入物理掉落。
        /// </summary>
        public void DetachFloatingBalls(
            BallGrid grid,
            List<BallView> floatingBalls)
        {
            if (floatingBalls == null || floatingBalls.Count == 0)
                return;

            List<BallView> preparedBalls = PrepareBalls(
                grid,
                floatingBalls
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

                // 准备 Rigidbody。
                Rigidbody body = ball.GetComponent<Rigidbody>();

                if (body != null)
                {
                    body.isKinematic = false;

                    body.velocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;

                    body.useGravity = false;

                    body.isKinematic = true;
                    body.detectCollisions = true;
                }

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
            Vector3 popCenter)
        {
            int totalStarted = 0;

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
                    distance * spreadDelayPerUnit,
                    0f,
                    maxSpreadDelay
                );

                StartCoroutine(
                    PopBallAfterDelay(
                        ball,
                        delay,
                        popCenter
                    )
                );

                totalStarted++;
            }

            Debug.Log(
                $"[BallDetachManager] 已安排 {totalStarted} 个同色球脱离。"
            );

            yield break;
        }

        /// <summary>
        /// 等待指定时间后，让球开始脱离。
        /// </summary>
        private IEnumerator PopBallAfterDelay(
            BallView ball,
            float delay,
            Vector3 popCenter)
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

            fallController.PopAndFall(popCenter);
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
                ballPool.Release(ball);
            }

            NotifyBallReleased(ball);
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
