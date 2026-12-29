
using UnityEngine;
using UnityEngine.EventSystems;

namespace HexBubble
{
    public class AimController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Camera inputCamera;
        [SerializeField] private AimPlaneController planeController;
        [SerializeField] private BallLauncher launcher;
        [SerializeField] private TrajectoryPredictor predictor;
        [SerializeField] private Transform launcherMuzzle;
        [SerializeField] private BubbleGameFlow gameFlow;

        [Header("Aim Settings")]
        [SerializeField] private float minimumAimDistance = 0.15f;

        // 最大允许瞄准角度，以正上方为 0°
        [SerializeField] private float maxAimAngle = 60f;

        private bool aiming;
        // 间隙快速点击时的预输入缓冲：松手时若 CanShoot 暂未解锁，记录瞄准方向并在解锁瞬间自动补发
        private bool hasQueuedShot;
        private Vector2 queuedShotDirection;
        private float queuedShotExpireTime;
        private const float QueuedShotWindowSeconds = 1.2f;
        private int activeFingerId = -1;
        private Vector2 currentDirection;

        // 区分是“点击切换”还是“拖拽瞄准”
        private bool isClickingBall = false;
        private Vector2 pointerDownPos;

        private void Awake()
        {
            if (inputCamera == null)
                inputCamera = Camera.main;

            if (gameFlow == null)
                gameFlow = FindObjectOfType<BubbleGameFlow>();
        }

        private bool IsGameplayInputAllowed()
        {
            if (Time.timeScale <= 0f)
                return false;

            if (BubbleGameFlow.IsInMainMenu)
                return false;

            if (Launcher.LoadingTransitionAnimator.IsTransitioning)
                return false;

            if (gameFlow != null && gameFlow.State != BubbleGameState.Playing)
                return false;

            return true;
        }

        private void Update()
        {
            if (!IsGameplayInputAllowed())
            {
                if (aiming || hasQueuedShot || isClickingBall)
                {
                    CancelAim();
                    hasQueuedShot = false;
                    isClickingBall = false;
                    activeFingerId = -1;
                }
                return;
            }

            // 若有间隙预点击缓冲的发射指令，一旦发射器解锁立即自动发射
            if (hasQueuedShot && !aiming)
            {
                if (Time.unscaledTime > queuedShotExpireTime || launcher == null || !launcher.HasAmmo)
                {
                    hasQueuedShot = false;
                }
                else if (launcher.CanShoot)
                {
                    Vector2 dir = queuedShotDirection;
                    hasQueuedShot = false;
                    if (dir.sqrMagnitude > 0.0001f)
                        launcher.TryShoot(0, dir);
                }
            }

            if (Input.touchCount > 0)
            {
                HandleTouch();
                return;
            }

            HandleMouse();
        }

        private void HandleMouse()
        {
            if (Input.GetMouseButtonDown(0))
            {
                if (IsPointerOverUI(-1)) return;

                ProcessPointerDown(Input.mousePosition);
            }
            else if (Input.GetMouseButton(0))
            {
                if (aiming)
                    UpdateAim(Input.mousePosition);
            }
            else if (Input.GetMouseButtonUp(0))
            {
                ProcessPointerUp(Input.mousePosition);
            }
        }

        private void HandleTouch()
        {
            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch touch = Input.GetTouch(i);

                if (touch.phase == TouchPhase.Began)
                {
                    if (!aiming && !isClickingBall &&
                        !IsPointerOverUI(touch.fingerId))
                    {
                        activeFingerId = touch.fingerId;
                        ProcessPointerDown(touch.position);
                    }
                }
                else if (touch.fingerId == activeFingerId)
                {
                    if (touch.phase == TouchPhase.Moved ||
                        touch.phase == TouchPhase.Stationary)
                    {
                        if (aiming)
                            UpdateAim(touch.position);
                    }
                    else if (touch.phase == TouchPhase.Ended)
                    {
                        ProcessPointerUp(touch.position);
                    }
                    else if (touch.phase == TouchPhase.Canceled)
                    {
                        CancelAim();
                        isClickingBall = false;
                        activeFingerId = -1;
                    }
                }
            }
        }

        // 按下时的处理
        private void ProcessPointerDown(Vector2 screenPos)
        {
            pointerDownPos = screenPos;

            // 1. 点到主球或备选球，不进入瞄准
            if (launcher.IsPointerOnMainBall(screenPos) ||
                launcher.IsPointerOnBackupBall(screenPos))
            {
                isClickingBall = true;
                return;
            }

            // 2. 判断是否点在发射点前方
            if (!planeController.TryGetPlanePoint(
                    screenPos, out Vector2 pointerPoint))
                return;

            Vector2 muzzlePoint =
                planeController.WorldToPlane(
                    launcher.GetLaunchWorldPosition());

            // 点击位置在发射口下方，忽略
            if (pointerPoint.y < muzzlePoint.y)
                return;

            // 3. 只要还有剩余球数，间隙按下也立刻弹出瞄准线（0 延迟反馈）；若松手时仍未解锁则由预输入缓冲自动补发
            if (launcher != null && launcher.HasAmmo)
            {
                hasQueuedShot = false;
                aiming = true;
                currentDirection = Vector2.zero;

                UpdateAim(screenPos);
            }
        }

        // 抬起时的处理
        private void ProcessPointerUp(Vector2 screenPos)
        {
            // 如果刚才是点球动作
            if (isClickingBall)
            {
                float dragDist =
                    Vector2.Distance(screenPos, pointerDownPos);

                float maxClickDrag = 50f * Mathf.Max(0.5f, Screen.height > 0 ? Screen.height / 1080f : 1f);

                if (dragDist < maxClickDrag)
                {
                    if (launcher.IsPointerOnMainBall(screenPos) ||
                        launcher.IsPointerOnBackupBall(screenPos))
                    {
                        launcher.SwapQueue();
                    }
                }

                isClickingBall = false;
                activeFingerId = -1;
                return;
            }

            // 如果瞄准仍然有效，松手立即发射；若仍在发射间隙中，写入预输入缓冲，解锁瞬间自动发射
            if (aiming)
            {
                aiming = false;

                if (predictor != null)
                    predictor.Hide();

                if (currentDirection.sqrMagnitude > 0.0001f)
                {
                    if (launcher != null && launcher.CanShoot)
                    {
                        launcher.TryShoot(0, currentDirection);
                    }
                    else if (launcher != null && launcher.HasAmmo)
                    {
                        hasQueuedShot = true;
                        queuedShotDirection = currentDirection;
                        queuedShotExpireTime = Time.unscaledTime + QueuedShotWindowSeconds;
                    }
                }
            }

            currentDirection = Vector2.zero;
            activeFingerId = -1;
        }

        // 更新瞄准方向
        private void UpdateAim(Vector2 screenPosition)
        {
            if (!planeController.TryGetPlanePoint(
                    screenPosition, out Vector2 pointerPoint))
                return;

            Vector2 launchPoint =
                planeController.WorldToPlane(
                    launcher.GetLaunchWorldPosition());

            Vector2 direction = pointerPoint - launchPoint;

            // 太靠近发射点，不形成有效瞄准
            if (direction.sqrMagnitude <
                minimumAimDistance * minimumAimDistance)
                return;

            direction.Normalize();

            // 计算与正上方之间的夹角
            float angle = Vector2.Angle(
                Vector2.up,
                direction
            );

            // 超出允许角度时暂隐瞄准线并清空方向，但不中断 aiming，拖回有效区可无缝恢复瞄准
            if (angle > maxAimAngle)
            {
                currentDirection = Vector2.zero;

                if (predictor != null)
                    predictor.Hide();

                return;
            }

            currentDirection = direction;

            // 显示预测轨迹
            if (predictor != null)
            {
                predictor.Show(
                    launchPoint,
                    currentDirection,
                    launcher.GetProjectileCollisionRadius()
                );
            }
        }

        // 取消瞄准
        private void CancelAim()
        {
            aiming = false;
            hasQueuedShot = false;
            currentDirection = Vector2.zero;

            if (predictor != null)
                predictor.Hide();
        }

        private bool IsPointerOverUI(int fingerId)
        {
            if (EventSystem.current == null)
                return false;

            return fingerId >= 0
                ? EventSystem.current.IsPointerOverGameObject(fingerId)
                : EventSystem.current.IsPointerOverGameObject();
        }
    }
}
