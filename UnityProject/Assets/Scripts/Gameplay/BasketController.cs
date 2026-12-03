using UnityEngine;
namespace HexBubble
{
    public class BasketController : MonoBehaviour
    {
        [SerializeField] private BallPool pool;

        private void OnTriggerEnter(Collider other)
        {
            BallView ball = other.GetComponentInParent<BallView>();
            if (ball == null) return;

            if (ball.HasGridPosition) return;
            if (ball.GetComponent<ProjectileController>() != null) return;
            if (ball.Body != null && ball.Body.isKinematic && !ball.Body.useGravity) return;

            Debug.Log($"<color=green>[篮子] 收集掉落球: {ball.name}</color>");
            if (pool != null)
                pool.Release(ball);
        }
    }
}
