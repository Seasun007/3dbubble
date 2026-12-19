
using System;
using UnityEngine;

namespace HexBubble
{
    public class BasketController : MonoBehaviour
    {
        /// <summary>任一球落入底部收集区时触发（参数为球的世界坐标）。</summary>
        public static event Action<Vector3> BallCollected;

        [SerializeField]
        private BallPool pool;

        [Tooltip("可选：接入后奖励球掉进篮子会被计为收集")]
        [SerializeField]
        private BonusBallManager bonusManager;

        [Tooltip("可选：接入对应的 3D 篮筐受击弹性动画")]
        [SerializeField]
        private BasketCrateBounce bounceFeedback;

        public void Configure(
            BallPool targetPool,
            BonusBallManager targetBonusManager,
            BasketCrateBounce targetBounce = null)
        {
            pool = targetPool;
            bonusManager = targetBonusManager;
            bounceFeedback = targetBounce;
        }

        private void Awake()
        {
            if (bonusManager == null)
                bonusManager = FindObjectOfType<BonusBallManager>();
        }

        private void OnTriggerEnter(Collider other)
        {
            BallView ball =
                other.GetComponentInParent<BallView>();

            if (ball == null)
                return;

            // 防止重复回收
            if (ball.IsReleased)
                return;

            // 球阵中的球不能被篮子回收
            if (ball.HasGridPosition)
                return;

            if (pool == null)
            {
                Debug.LogError(
                    "[篮子] BallPool 未设置",
                    this
                );
                return;
            }

            // 正在飞行的发射球不在这里处理，交给发射器自己收尾
            ProjectileController projectile =
                ball.GetComponent<ProjectileController>();

            if (projectile != null && projectile.enabled)
                return;

            // 奖励球掉进篮子：通知管理器统计，再交给对象池回收。
            if (bonusManager == null)
                bonusManager = FindObjectOfType<BonusBallManager>();

            bool isBonus =
                ball.ColorType == BonusBallManager.BonusColorIndex ||
                (bonusManager != null && bonusManager.IsBonusBall(ball));

            if (isBonus)
            {
#if UNITY_EDITOR
                Debug.Log(
                    $"<color=yellow>[篮子] 收集奖励球: {ball.name}</color>");
#endif

                if (bonusManager != null)
                    bonusManager.ReportBonusCleared(ball);
            }
#if UNITY_EDITOR
            else
            {
                Debug.Log(
                    $"<color=green>[篮子] 收集球: {ball.name}</color>");
            }
#endif

            BallCollected?.Invoke(ball.transform.position);
            if (!isBonus)
                GameAudioManager.PlayBasketScore();

            if (bounceFeedback != null)
            {
                float localX = transform.InverseTransformPoint(ball.transform.position).x;
                bounceFeedback.PlayBounce(localX);
            }

            // 若球正在由 BallFallController 控制掉落，优先走 FinishFall() 统一清理状态、解绑回调并由管理方回池；
            // 若回池未在回调中执行（或没有掉落控制器），再由篮子兜底直接回池。
            BallFallController fallController =
                ball.GetComponent<BallFallController>();

            if (fallController != null && fallController.IsFalling)
            {
                fallController.FinishFall();
            }

            if (!ball.IsReleased)
            {
                pool.Release(ball);
            }
        }
    }
}
