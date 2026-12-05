
using System;
using UnityEngine;

namespace HexBubble
{
    [RequireComponent(typeof(Rigidbody))]
    [RequireComponent(typeof(Collider))]
    public class BallFallController : MonoBehaviour
    {
        [Header("方向引用")]
        [SerializeField]
        private HexGridLayout gridLayout;

        [Header("定向移动设置")]
        [Tooltip("同色消除球沿斜面法线移动的距离")]
        [SerializeField]
        private float popDistance = 0.8f;

        [Tooltip("定向移动所需时间")]
        [SerializeField]
        private float popDuration = 0.2f;

        [Tooltip("到达目标位置后的停留时间")]
        [SerializeField]
        private float popStayDuration = 0.5f;

        [Header("斜面脱离设置")]
        [Tooltip("定向移动结束后，沿斜面向下的初始速度")]
        [SerializeField, Min(0f)]
        private float downSlopeSpeed = 2f;

        [Header("掉落设置")]
        [SerializeField]
        private float maxFallLifeTime = 45f;

        [SerializeField]
        private float stuckDuration = 8f;

        [SerializeField]
        private float stuckVelocityThreshold = 0.08f;

        [SerializeField]
        private float stuckAngularThreshold = 0.08f;

        [Header("物理设置")]
        [SerializeField]
        private CollisionDetectionMode collisionMode =
            CollisionDetectionMode.ContinuousDynamic;

        [SerializeField]
        private RigidbodyInterpolation interpolation =
            RigidbodyInterpolation.Interpolate;

        [SerializeField]
        private float angularDragValue = 0.05f;

        private Rigidbody body;
        private Collider ballCollider;
        private BallView ballView;

        private float lifeTimer;
        private float stuckTimer;

        private float popTimer;
        private float popStayTimer;

        private bool isFalling;
        private bool isPopping;
        private bool isWaitingAtPopTarget;

        private Vector3 popStartPosition;
        private Vector3 popTargetPosition;
        private Vector3 movementDirection;

        public event Action<BallView> OnFallFinished;

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            ballCollider = GetComponent<Collider>();
            ballView = GetComponent<BallView>();

            enabled = false;
        }

        private void EnsureReferences()
        {
            if (body == null)
                body = GetComponent<Rigidbody>();

            if (ballCollider == null)
                ballCollider = GetComponent<Collider>();

            if (ballView == null)
                ballView = GetComponent<BallView>();

            // 自动获取场景中的 HexGridLayout
            if (gridLayout == null)
                gridLayout = FindObjectOfType<HexGridLayout>();

            if (gridLayout == null)
            {
                Debug.LogError(
                    $"[BallFallController] {name} 找不到场景中的 HexGridLayout！"
                );
            }
        }

        // 获取斜面法线
        private Vector3 GetSurfaceNormal()
        {
            if (gridLayout == null)
            {
                Debug.LogWarning(
                    $"[BallFallController] {name} 没有设置 GridLayout，暂时使用世界向上方向"
                );

                return Vector3.up;
            }

            return gridLayout.SurfaceNormal.normalized;
        }

        // 获取斜面向下方向
        private Vector3 GetDownSlopeDirection()
        {
            Vector3 normal = GetSurfaceNormal();

            Vector3 downSlope = Vector3.ProjectOnPlane(
                Physics.gravity,
                normal
            );

            if (downSlope.sqrMagnitude < 0.001f)
                return Vector3.zero;

            return downSlope.normalized;
        }

        /// <summary>
        /// 同色消除球：
        /// 定向移动 -> 停留 -> 沿斜面向下移动 -> 开启自由掉落。
        /// </summary>
        public void PopAndFall(Vector3 hitCenter)
        {
            EnsureReferences();

            if (isFalling)
                return;

            if (body == null || ballCollider == null)
            {
                Debug.LogError(
                    $"[BallFallController] {name} 缺少 Rigidbody 或 Collider"
                );
                return;
            }

            PrepareCollider();

            movementDirection = GetSurfaceNormal();

            if (movementDirection.sqrMagnitude < 0.001f)
                movementDirection = Vector3.up;

            movementDirection.Normalize();

            // 清理速度，进入 Kinematic 定向移动状态
            SetKinematicAndClearVelocity();

            popStartPosition = body.position;

            popTargetPosition =
                popStartPosition + movementDirection * popDistance;

            popTimer = 0f;
            popStayTimer = 0f;

            BeginFallState();

            isPopping = true;
            isWaitingAtPopTarget = false;

            Debug.Log(
                $"[同色球弹出开始] {name} " +
                $"方向={movementDirection:F3} " +
                $"距离={popDistance}"
            );
        }

        /// <summary>
        /// 悬空球：
        /// 不执行定向移动，直接开启重力。
        /// </summary>
        public void FallDirectly()
        {
            EnsureReferences();

            if (isFalling)
                return;

            if (body == null || ballCollider == null)
            {
                Debug.LogError(
                    $"[BallFallController] {name} 缺少 Rigidbody 或 Collider"
                );
                return;
            }

            PrepareCollider();

            BeginFallState();

            isPopping = false;
            isWaitingAtPopTarget = false;

            EnableDynamicGravity();

            Debug.Log(
                $"[悬空球直接掉落] {name}"
            );
        }

        /// <summary>
        /// 初始化掉落计时。
        /// </summary>
        private void BeginFallState()
        {
            isFalling = true;

            lifeTimer = maxFallLifeTime;
            stuckTimer = 0f;

            enabled = true;
        }

        /// <summary>
        /// 确保碰撞体可正常参与物理碰撞。
        /// </summary>
        private void PrepareCollider()
        {
            ballCollider.enabled = true;
            ballCollider.isTrigger = false;
        }

        /// <summary>
        /// 清理刚体速度并切换为 Kinematic。
        /// </summary>
        private void SetKinematicAndClearVelocity()
        {
            body.isKinematic = false;

            body.velocity = Vector3.zero;
            if (!body.isKinematic)
            {
                body.angularVelocity = Vector3.zero;
            }

            body.useGravity = false;
            body.isKinematic = true;
            body.detectCollisions = true;
        }

        /// <summary>
        /// 开启 Dynamic 和重力。
        /// </summary>
        private void EnableDynamicGravity()
        {
            body.isKinematic = false;

            body.useGravity = true;
            body.detectCollisions = true;

            body.collisionDetectionMode = collisionMode;
            body.interpolation = interpolation;
            body.angularDrag = angularDragValue;

            body.velocity = Vector3.zero;
            if (!body.isKinematic)
            {
                body.angularVelocity = Vector3.zero;
            }

            body.WakeUp();
        }

        private void FixedUpdate()
        {
            if (!isFalling)
                return;

            if (isPopping)
            {
                UpdatePopMovement();
                return;
            }

            if (isWaitingAtPopTarget)
            {
                UpdatePopStay();
                return;
            }

            UpdateFreeFall();
        }

        /// <summary>
        /// 同色球单段定向移动。
        /// </summary>
        private void UpdatePopMovement()
        {
            popTimer += Time.fixedDeltaTime;

            float duration = Mathf.Max(0.01f, popDuration);

            float t = Mathf.Clamp01(popTimer / duration);

            float smoothT = Mathf.SmoothStep(0f, 1f, t);

            Vector3 position = Vector3.Lerp(
                popStartPosition,
                popTargetPosition,
                smoothT
            );

            body.MovePosition(position);

            if (t >= 1f)
            {
                body.position = popTargetPosition;

                isPopping = false;
                isWaitingAtPopTarget = true;

                popStayTimer = 0f;

                Debug.Log(
                    $"[同色球定向移动完成] {name}"
                );
            }
        }

        /// <summary>
        /// 定向移动结束后的停留。
        /// </summary>
        private void UpdatePopStay()
        {
            popStayTimer += Time.fixedDeltaTime;

            if (popStayTimer >= popStayDuration)
            {
                isWaitingAtPopTarget = false;

                // 先开启 Dynamic 和重力
                EnableDynamicGravity();

                // 再赋予斜面向下的初速度
                Vector3 downDirection = GetDownSlopeDirection();

                if (downDirection.sqrMagnitude > 0.001f)
                {
                    body.velocity =
                        downDirection * downSlopeSpeed;
                }

                Debug.Log(
                    $"[同色球开启斜面掉落] {name} " +
                    $"方向={downDirection:F3} " +
                    $"速度={downSlopeSpeed}"
                );
            }
        }

        /// <summary>
        /// 自由掉落期间的计时。
        /// </summary>
        private void UpdateFreeFall()
        {
            lifeTimer -= Time.fixedDeltaTime;

            if (lifeTimer <= 0f)
            {
                FinishFall();
                return;
            }

            CheckStuck();
        }

        /// <summary>
        /// 检查是否长时间停止运动。
        /// </summary>
        private void CheckStuck()
        {
            bool isMoving =
                body.velocity.sqrMagnitude >
                stuckVelocityThreshold * stuckVelocityThreshold;

            bool isRotating =
                body.angularVelocity.sqrMagnitude >
                stuckAngularThreshold * stuckAngularThreshold;

            if (isMoving || isRotating)
            {
                stuckTimer = 0f;
                return;
            }

            stuckTimer += Time.fixedDeltaTime;

            if (stuckTimer >= stuckDuration)
            {
                Debug.Log(
                    $"[掉落球回收] {name} 长时间停止运动"
                );

                FinishFall();
            }
        }

        /// <summary>
        /// 掉落结束，通知对象池回收。
        /// </summary>
        public void FinishFall()
        {
            if (!isFalling)
                return;

            isFalling = false;
            isPopping = false;
            isWaitingAtPopTarget = false;

            enabled = false;

            if (ballView != null)
                OnFallFinished?.Invoke(ballView);
        }

        private void OnDisable()
        {
            isFalling = false;
            isPopping = false;
            isWaitingAtPopTarget = false;
        }
    }
}
