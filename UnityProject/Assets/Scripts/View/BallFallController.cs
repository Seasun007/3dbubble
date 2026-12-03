using UnityEngine;
using System;
namespace HexBubble
{
    [RequireComponent(typeof(Rigidbody))]
    public class BallFallController : MonoBehaviour
    {
        [SerializeField] private float upwardImpulse = 2.5f;
        [SerializeField] private float outwardImpulse = 1.2f;
        [SerializeField] private float randomImpulse = 0.35f;
        [SerializeField] private float fallLifeTime = 5f;

        private Rigidbody body;
        private BallView ballView;
        private float lifeTimer;
        private bool isFalling;

        public event Action<BallView> OnFallFinished;

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            ballView = GetComponent<BallView>();
            enabled = false; // 默认关闭，PopAndFall再打开
        }

        public void PopAndFall(Vector3 hitCenter)
        {
            if (body == null) body = GetComponent<Rigidbody>();
            body.isKinematic = false;
            body.useGravity = true;
            body.velocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.WakeUp();

            Vector3 outward = transform.position - hitCenter;
            if (outward.sqrMagnitude < 0.001f) outward = UnityEngine.Random.insideUnitSphere;
            outward.y = 0f;
            if (outward.sqrMagnitude < 0.001f) outward = transform.right;
            outward.Normalize();

            Vector3 impulse = Vector3.up * upwardImpulse + outward * outwardImpulse + UnityEngine.Random.insideUnitSphere * randomImpulse;
            body.AddForce(impulse, ForceMode.Impulse);
            body.AddTorque(UnityEngine.Random.insideUnitSphere * 0.4f, ForceMode.Impulse);

            lifeTimer = fallLifeTime;
            isFalling = true;
            enabled = true; // 启用Update
        }

        private void Update()
        {
            if (!gameObject.activeSelf || !isFalling)
            {
                enabled = false;
                return;
            }

            lifeTimer -= Time.deltaTime;
            if(lifeTimer <= 0)
            {
                ReturnPool();
            }
        }

        void ReturnPool()
        {
            if(!isFalling) return;
            isFalling = false;

            if (ballView != null && ballView.IsReleased)
            {
                OnFallFinished = null;
                enabled = false; // ✅关闭组件，不Destroy(this)
                return;
            }

            OnFallFinished?.Invoke(ballView);
            OnFallFinished = null;
            enabled = false; // ✅只关闭组件，绝不Destroy(this)
        }

        private void OnDisable()
        {
            isFalling = false;
            OnFallFinished = null;
        }
    }
}
