using UnityEngine;

namespace HexBubble
{
    /// <summary>
    /// 3D 编织木筐的受击 Q 弹动画：球落入筐内时以筐底为基准产生短暂压扁-回弹与微斜晃动。
    /// 只作用在 VisualRoot 上，不影响外框物理碰撞体稳定性。
    /// </summary>
    public class BasketCrateBounce : MonoBehaviour
    {
        [SerializeField, Min(0.1f)] private float bounceDuration = 0.34f;
        [SerializeField, Range(0f, 0.35f)] private float squashAmount = 0.16f;
        [SerializeField, Min(0f)] private float dipDistance = 0.14f;
        [SerializeField, Min(0f)] private float tiltDegrees = 3.2f;

        private Vector3 baseLocalPos;
        private Vector3 baseLocalScale = Vector3.one;
        private Quaternion baseLocalRot = Quaternion.identity;
        private bool initialized;

        private float animTimer;
        private float tiltSign = 1f;

        private void Awake()
        {
            CacheBaseTransform();
        }

        private void OnDisable()
        {
            ResetVisual();
        }

        private void Update()
        {
            if (animTimer <= 0f)
                return;

            animTimer = Mathf.Max(0f, animTimer - Time.deltaTime);
            if (animTimer <= 0f)
            {
                ResetVisual();
                return;
            }

            float progress = 1f - (animTimer / Mathf.Max(0.01f, bounceDuration));
            float wave = Mathf.Sin(progress * Mathf.PI * 2f) * (1f - progress);

            float scaleY = 1f - wave * squashAmount;
            float scaleXZ = 1f + wave * (squashAmount * 0.65f);
            transform.localScale = new Vector3(baseLocalScale.x * scaleXZ, baseLocalScale.y * scaleY, baseLocalScale.z * scaleXZ);
            transform.localPosition = baseLocalPos + new Vector3(0f, -wave * dipDistance, 0f);
            transform.localRotation = baseLocalRot * Quaternion.Euler(0f, 0f, wave * tiltDegrees * tiltSign);
        }

        public void CacheBaseTransform()
        {
            baseLocalPos = transform.localPosition;
            baseLocalScale = transform.localScale;
            baseLocalRot = transform.localRotation;
            initialized = true;
        }

        public void PlayBounce(float localHitX = 0f)
        {
            if (!initialized)
                CacheBaseTransform();

            animTimer = bounceDuration;
            tiltSign = localHitX >= 0f ? -1f : 1f;
        }

        private void ResetVisual()
        {
            if (!initialized)
                return;

            transform.localPosition = baseLocalPos;
            transform.localScale = baseLocalScale;
            transform.localRotation = baseLocalRot;
        }
    }
}
