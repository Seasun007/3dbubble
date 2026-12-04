
using UnityEngine;

namespace HexBubble
{
    public class HexGridLayout : MonoBehaviour
    {
        [SerializeField, Min(0.01f)]
        private float horizontalSpacing = 1f;

        [SerializeField, Min(0.01f)]
        private float verticalSpacing = 0.8660254f;

        [SerializeField]
        private Vector3 localOrigin = Vector3.zero;

        private Vector3 initialLocalOrigin;

        public float HorizontalSpacing => horizontalSpacing;
        public float VerticalSpacing => verticalSpacing;

        // 球阵向发射器方向移动的世界方向
        public Vector3 ForwardDirection =>
            -transform.up;

        // 球阵后退方向的世界方向
        public Vector3 BackwardDirection =>
            transform.up;

        // 斜面正面法线：本地 -Z
        public Vector3 SurfaceNormal =>
            -transform.forward;

        private void Awake()
        {
            initialLocalOrigin = localOrigin;
        }

        public Vector3 GetLocalPosition(GridPosition position)
        {
            float rowOffset =
                (position.Row % 2 == 0)
                ? 0f
                : horizontalSpacing * 0.5f;

            return localOrigin + new Vector3(
                position.Col * horizontalSpacing + rowOffset,
                -position.Row * verticalSpacing,
                0f
            );
        }

        public Vector3 GetWorldPosition(GridPosition position)
        {
            return transform.TransformPoint(
                GetLocalPosition(position)
            );
        }

        public void SetSpacing(float ballDiameter)
        {
            horizontalSpacing = ballDiameter;
            verticalSpacing = ballDiameter * 0.8660254f;
        }

        public void ShiftBackwardOneRow()
        {
            localOrigin.y += verticalSpacing;
        }

        public void ShiftForwardOneRow()
        {
            localOrigin.y -= verticalSpacing;
        }

        public void ResetShift()
        {
            localOrigin = initialLocalOrigin;
        }
    }
}
