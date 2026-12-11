
using UnityEngine;

namespace HexBubble
{
    public class BasketController : MonoBehaviour
    {
        [SerializeField]
        private BallPool pool;

        [Tooltip("可选：接入后奖励球掉进篮子会被计为收集")]
        [SerializeField]
        private BonusBallManager bonusManager;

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
                Debug.Log(
                    $"<color=yellow>[篮子] 收集奖励球: {ball.name}</color>");

                if (bonusManager != null)
                    bonusManager.ReportBonusCleared(ball);
            }
            else
            {
                Debug.Log(
                    $"<color=green>[篮子] 收集球: {ball.name}</color>");
            }

            // 统一交给对象池回收
            pool.Release(ball);
        }
    }
}
