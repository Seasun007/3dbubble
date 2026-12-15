using UnityEngine;

namespace HexBubble
{
    /// <summary>
    /// 3D 主相机横宽自适应组件：
    /// 透视相机默认固定垂直 FOV，在 19.5:9 / 20:9 / 21:9 等细长屏手机上会导致水平视野变窄、左右两列球与竹框被裁切。
    /// 本组件会在屏幕比基准宽高比更窄时，自动按“保持水平视野不变”公式拉大垂直 FOV，确保任何细长手机都能完整看到整块球盘。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Camera))]
    public class CameraAspectFitter : MonoBehaviour
    {
        [Tooltip("仅在比该宽高比更极端细长的屏幕（如 21:9 / 折叠屏外屏）才介入微调，常规 16:9 / 19.5:9 / 20:9 保持原 FOV 不露出球盘后沿")]
        [SerializeField, Min(0.2f)] private float referenceAspect = 0.44f;

        [Tooltip("自动拉大垂直 FOV 的安全上限，防止露出球盘顶部后沿")]
        [SerializeField, Range(60f, 85f)] private float maxVerticalFov = 74f;

        private Camera _cam;
        private float _baseVerticalFov;
        private int _lastWidth;
        private int _lastHeight;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void EnsureAttachedToMainCamera()
        {
            Camera mainCam = Camera.main;
            if (mainCam == null)
                return;

            if (mainCam.GetComponent<CameraAspectFitter>() == null)
                mainCam.gameObject.AddComponent<CameraAspectFitter>();
        }

        private void Awake()
        {
            _cam = GetComponent<Camera>();
            if (_cam != null)
                _baseVerticalFov = _cam.fieldOfView;

            ApplyFit();
        }

        private void Update()
        {
            if (Screen.width != _lastWidth || Screen.height != _lastHeight)
                ApplyFit();
        }

        public void ApplyFit()
        {
            if (_cam == null || _cam.orthographic || Screen.width <= 0 || Screen.height <= 0)
                return;

            _lastWidth = Screen.width;
            _lastHeight = Screen.height;

            float currentAspect = (float)Screen.width / Screen.height;
            if (currentAspect >= referenceAspect)
            {
                // 宽于或等于基准比例（9:16、平板、折叠屏展开）：保持原始垂直 FOV，完整铺满高度
                _cam.fieldOfView = _baseVerticalFov;
                return;
            }

            // 窄于基准比例（19.5:9 / 20:9 / 21:9 细长屏）：锁定水平视野不裁切左右竹框与外侧球列
            float refHalfVertRad = _baseVerticalFov * 0.5f * Mathf.Deg2Rad;
            float refHalfHorizTan = Mathf.Tan(refHalfVertRad) * referenceAspect;
            float targetHalfVertRad = Mathf.Atan(refHalfHorizTan / currentAspect);
            float targetFov = targetHalfVertRad * 2f * Mathf.Rad2Deg;

            _cam.fieldOfView = Mathf.Clamp(targetFov, _baseVerticalFov, maxVerticalFov);
        }
    }
}
