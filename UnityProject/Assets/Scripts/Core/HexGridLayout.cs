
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

        public Vector3 LocalOrigin => localOrigin;

        public Vector3 ForwardDirection => -transform.up;

        public Vector3 BackwardDirection => transform.up;

        public Vector3 SurfaceNormal => -transform.forward;

        private void Awake()
        {
            initialLocalOrigin = localOrigin;
        }

        public Vector3 GetLocalPosition(GridPosition position)
        {
            return GetLocalPosition(position, localOrigin);
        }

        // 新增：使用指定原点计算局部位置
        public Vector3 GetLocalPosition(
            GridPosition position,
            Vector3 origin)
        {
            float rowOffset =
                (position.Row % 2 == 0)
                ? 0f
                : horizontalSpacing * 0.5f;

            return origin + new Vector3(
                position.Col * horizontalSpacing + rowOffset,
                -position.Row * verticalSpacing,
                0f
            );
        }

        public Vector3 GetWorldPosition(GridPosition position)
        {
            return GetWorldPositionAtOrigin(
                position,
                localOrigin
            );
        }

        // 新增：使用指定原点计算世界位置
        public Vector3 GetWorldPositionAtOrigin(
            GridPosition position,
            Vector3 origin)
        {
            return transform.TransformPoint(
                GetLocalPosition(position, origin)
            );
        }

        public void SetLocalOrigin(Vector3 origin)
        {
            localOrigin = origin;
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
