using UnityEngine;

namespace HexBubble
{
    /// <summary>
    /// 单个木桩导流柱碰撞响应组件：
    /// 仅对 FallingBall 层的掉落球产生弹性导流与轻微 Q 弹缩放反馈，不影响发射瞄准。
    /// </summary>
    public class GuidePegBumper : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float minLateralDeflectBoost = 2.4f;
        [SerializeField, Min(0f)] private float outwardHopBoost = 0.85f;
        [SerializeField, Min(0f)] private float punchScaleMultiplier = 1.18f;
        [SerializeField, Min(0.05f)] private float punchDuration = 0.16f;

        private Vector3 baseLocalScale = Vector3.one;
        private float punchTimer;
        private float hitCooldown;

        public void Configure(
            float lateralDeflectBoost,
            float outwardBounceBoost,
            float hitScaleMultiplier = 1.18f)
        {
            minLateralDeflectBoost = Mathf.Max(0f, lateralDeflectBoost);
            outwardHopBoost = Mathf.Max(0f, outwardBounceBoost);
            punchScaleMultiplier = Mathf.Max(1f, hitScaleMultiplier);
            baseLocalScale = transform.localScale;
        }

        private void Awake()
        {
            baseLocalScale = transform.localScale;
        }

        private void Update()
        {
            if (hitCooldown > 0f)
                hitCooldown -= Time.deltaTime;

            if (punchTimer <= 0f)
                return;

            punchTimer -= Time.deltaTime;
            float duration = Mathf.Max(0.05f, punchDuration);
            float u = 1f - Mathf.Clamp01(punchTimer / duration);
            float wave = Mathf.Sin(u * Mathf.PI) * Mathf.Exp(-3f * u);
            float factor = 1f + (punchScaleMultiplier - 1f) * wave;

            transform.localScale = baseLocalScale * factor;

            if (punchTimer <= 0f)
                transform.localScale = baseLocalScale;
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (collision == null || collision.collider == null)
                return;

            BallFallController fallController =
                collision.collider.GetComponentInParent<BallFallController>();

            if (fallController == null || !fallController.IsFalling)
                return;

            Vector3 contactNormal = collision.contactCount > 0
                ? collision.GetContact(0).normal
                : (collision.transform.position - transform.position).normalized;

            // 碰撞返回的 normal 对当前 Collider 是从碰撞球指向木桩，取反得到从木桩推开球的方向
            Vector3 pushOutDir = Vector3.Dot(contactNormal, collision.transform.position - transform.position) >= 0f
                ? contactNormal
                : -contactNormal;

            fallController.NotifyHitGuidePeg(
                pushOutDir,
                minLateralDeflectBoost,
                outwardHopBoost
            );

            if (hitCooldown <= 0f)
            {
                baseLocalScale = baseLocalScale == Vector3.zero ? transform.localScale : baseLocalScale;
                punchTimer = punchDuration;
                hitCooldown = 0.06f;
                GameAudioManager.PlayPegHit();
            }
        }
    }
}
