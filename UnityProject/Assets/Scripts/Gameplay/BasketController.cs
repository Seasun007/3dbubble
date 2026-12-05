
using UnityEngine;

namespace HexBubble
{
    public class BasketController : MonoBehaviour
    {
        [SerializeField]
        private BallPool pool;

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

            // 如果是正在飞行的发射球，先停止发射控制
            ProjectileController projectile =
                ball.GetComponent<ProjectileController>();
            if (projectile != null && projectile.enabled)
                return;
            if (projectile != null && projectile.enabled)
            {
                projectile.OnCollectedByBasket();
            }

            Debug.Log(
                $"<color=green>[篮子] 收集球: {ball.name}</color>"
            );

            // 统一交给对象池回收
            pool.Release(ball);
        }
    }
}
