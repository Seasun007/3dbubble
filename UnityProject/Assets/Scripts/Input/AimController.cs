using UnityEngine;
using UnityEngine.EventSystems;

namespace HexBubble
{
    public class AimController : MonoBehaviour
    {
        [SerializeField] private Camera inputCamera;
        [SerializeField] private AimPlaneController planeController;
        [SerializeField] private BallLauncher launcher;
        [SerializeField] private TrajectoryPredictor predictor;
        [SerializeField] private Transform launcherMuzzle;
        [SerializeField] private float minimumAimDistance = 0.15f;

        private bool aiming;
        private int activeFingerId = -1;
        private Vector2 currentDirection;
        private int selectedBallIndex = -1; // ★ 记录当前选中的球

        private void Awake() { if (inputCamera == null) inputCamera = Camera.main; }

        private void Update()
        {
            if (Input.touchCount > 0) { HandleTouch(); return; }
            HandleMouse();
        }

        private void HandleMouse()
        {
            if (Input.GetMouseButtonDown(0)) 
            { 
                if (IsPointerOverUI(-1)) return; 

                // ★ 尝试判断点击的是哪颗球，如果没点到球，默认选中第一颗
                int clickedIdx = launcher.GetClickedBallIndex(Input.mousePosition);
                BeginAim(Input.mousePosition, clickedIdx >= 0 ? clickedIdx : 0); 
            }
            if (aiming && Input.GetMouseButton(0)) UpdateAim(Input.mousePosition);
            if (aiming && Input.GetMouseButtonUp(0)) ReleaseAim();
        }

        private void HandleTouch()
        {
            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch touch = Input.GetTouch(i);
                if (touch.phase == TouchPhase.Began)
                {
                    if (!aiming && !IsPointerOverUI(touch.fingerId)) 
                    { 
                        activeFingerId = touch.fingerId; 
                        int clickedIdx = launcher.GetClickedBallIndex(touch.position);
                        BeginAim(touch.position, clickedIdx >= 0 ? clickedIdx : 0); 
                    }
                }
                else if (aiming && touch.fingerId == activeFingerId)
                {
                    if (touch.phase == TouchPhase.Moved || touch.phase == TouchPhase.Stationary) UpdateAim(touch.position);
                    else if (touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled) ReleaseAim();
                }
            }
        }

        private bool IsPointerOverUI(int fingerId)
        {
            if (EventSystem.current == null) return false;
            return fingerId >= 0 ? EventSystem.current.IsPointerOverGameObject(fingerId) : EventSystem.current.IsPointerOverGameObject();
        }

        private void BeginAim(Vector2 screenPosition, int ballIndex)
        {
            if (launcher == null || launcherMuzzle == null || !launcher.CanShoot) return;
            aiming = true; 
            selectedBallIndex = ballIndex; // 锁定选择
            UpdateAim(screenPosition);
        }

        private void UpdateAim(Vector2 screenPosition)
{
    if (!planeController.TryGetPlanePoint(screenPosition, out Vector2 pointerPoint)) return;
    
    Vector2 muzzlePoint = planeController.WorldToPlane(launcherMuzzle.position);
    Vector2 direction = pointerPoint - muzzlePoint;

    // ★ 核心限制：只允许向前（向上）发射！
    // 如果算出来的方向是向下的（Y < 0），强制把它拉平
    if (direction.y < 0f)
    {
        direction.y = 0f; // 强制水平
    }

    // 如果方向向量太小，直接忽略
    if (direction.sqrMagnitude < minimumAimDistance * minimumAimDistance) return;

    currentDirection = direction.normalized;
    
    // 更新预测线
    if (predictor != null) predictor.Show(muzzlePoint, currentDirection);
}

        private void ReleaseAim()
        {
            if (!aiming) return;
            aiming = false;
            if (predictor != null) predictor.Hide();

            // ★ 发射选中的那颗球
            if (currentDirection.sqrMagnitude > 0.0001f && selectedBallIndex >= 0) 
                launcher.TryShoot(selectedBallIndex, currentDirection);
            
            currentDirection = Vector2.zero;
            activeFingerId = -1;
            selectedBallIndex = -1;
        }
    }
}