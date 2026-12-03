using System.Collections.Generic;
using UnityEngine;

namespace HexBubble
{
    public class BallDetachManager : MonoBehaviour
    {
        [SerializeField] private Transform fallingBallRoot;
        [SerializeField] private BallPool ballPool;

        public void DetachBalls(BallGrid grid, IList<BallView> balls, Vector3 popCenter)
        {
            if (balls == null) return;
            for (int i = 0; i < balls.Count; i++)
            {
                BallView ball = balls[i];
                if (ball == null || ball.IsReleased) continue;

                // 只有真正在网格里的球才需要从网格移除
                if (ball.HasGridPosition && grid != null)
                {
                    grid.RemoveBall(ball);
                }

                // 所有球（含发射球）统一走掉落动画
                ball.transform.SetParent(fallingBallRoot, true);

                if (ball.Body != null)
                {
                    ball.Body.isKinematic = false;
                    ball.Body.useGravity = true;
                }

                BallFallController fallController = ball.GetComponent<BallFallController>();
                if (fallController == null)
                    fallController = ball.gameObject.AddComponent<BallFallController>();

                fallController.OnFallFinished -= OnBallFallFinished;
                fallController.OnFallFinished += OnBallFallFinished;

                Collider ballCollider = ball.GetComponent<Collider>();
                if (ballCollider != null) ballCollider.enabled = true;

                fallController.PopAndFall(popCenter);
            }
        }

        private void OnBallFallFinished(BallView bv)
        {
            if (bv != null && !bv.IsReleased && ballPool != null)
            {
                ballPool.Release(bv);
            }
        }

        private void OnDestroy()
{
    // 父物体销毁前，把掉落中的球收回池，避免连带销毁
    if (fallingBallRoot != null)
    {
        foreach (Transform child in fallingBallRoot)
        {
            BallView bv = child.GetComponent<BallView>();
            if (bv != null && !bv.IsReleased && ballPool != null)
                ballPool.Release(bv);
        }
    }
}
    }
}