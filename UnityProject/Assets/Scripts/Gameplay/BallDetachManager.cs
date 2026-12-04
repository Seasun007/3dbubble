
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

        [Header("同色球连续弹出设置")]
        [Tooltip("相邻两个同色球开始弹出的时间间隔")]
        [SerializeField, Min(0f)]
        private float matchedBallStartInterval = 0.05f;

        [Header("对象池")]
        [SerializeField]
        private BallPool ballPool;

        /// <summary>
        /// 同色消除球：
        /// 先统一脱离网格，再逐个错开启动弹出效果。
        /// </summary>
        public void DetachMatchedBalls(
            BallGrid grid,
            IList<BallView> balls,
            Vector3 popCenter)
        {
            List<BallView> preparedBalls =
                PrepareBalls(grid, balls);

            if (preparedBalls.Count == 0)
                return;

            Debug.Log(
                $"[同色球分离] 数量={preparedBalls.Count}"
            );

            StartCoroutine(
                ProcessMatchedBalls(preparedBalls, popCenter)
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

                // 先统一保持 Kinematic，避免尚未轮到的同色球提前掉落
                Rigidbody body = ball.Body;

                if (body != null)
                {
                    body.isKinematic = false;

                    body.velocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;

                    body.useGravity = false;
                    body.isKinematic = true;
                    body.detectCollisions = true;
                }

                preparedBalls.Add(ball);
            }

            return preparedBalls;
        }

        /// <summary>
        /// 同色球逐个错开启动。
        /// 上一个球不必落地，下一个球就可以开始弹出。
        /// </summary>
        private IEnumerator ProcessMatchedBalls(
            List<BallView> balls,
            Vector3 popCenter)
        {
            int startedCount = 0;

            for (int i = 0; i < balls.Count; i++)
            {
                BallView ball = balls[i];

                if (ball != null && !ball.IsReleased)
                {
                    BallFallController fallController =
                        ball.GetComponent<BallFallController>();

                    if (fallController != null)
                    {
                        fallController.PopAndFall(popCenter);
                        startedCount++;

                        Debug.Log(
                            $"[同色球启动] {ball.name}，" +
                            $"序号={startedCount}/{balls.Count}"
                        );
                    }
                }

                // 最后一个球启动后不再等待
                if (i < balls.Count - 1 &&
                    matchedBallStartInterval > 0f)
                {
                    yield return new WaitForSeconds(
                        matchedBallStartInterval
                    );
                }
            }

            Debug.Log(
                $"[同色球启动完成] 共启动 {startedCount} 个"
            );
        }

        /// <summary>
        /// 掉落结束后回收到对象池。
        /// </summary>
        private void OnBallFallFinished(BallView ball)
        {
            if (ball == null || ball.IsReleased)
                return;

            if (ballPool != null)
            {
                ballPool.Release(ball);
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
