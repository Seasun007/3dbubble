using UnityEngine;

namespace HexBubble
{
    public class HexGridLayout : MonoBehaviour
    {
        [SerializeField, Min(0.01f)] private float horizontalSpacing = 1f;
        [SerializeField, Min(0.01f)] private float verticalSpacing = 0.8660254f;
        [SerializeField] private Vector3 localOrigin = Vector3.zero;

        public Vector3 GetLocalPosition(GridPosition position)
        {
            float rowOffset = (position.Row % 2 == 0) ? 0f : horizontalSpacing * 0.5f;
            return localOrigin + new Vector3(position.Col * horizontalSpacing + rowOffset, -position.Row * verticalSpacing, 0f);
        }

        public Vector3 GetWorldPosition(GridPosition position) => transform.TransformPoint(GetLocalPosition(position));

        public void SetSpacing(float ballDiameter)
        {
            horizontalSpacing = ballDiameter;
            verticalSpacing = ballDiameter * 0.8660254f;
        }
    }
}