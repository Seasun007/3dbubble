using UnityEngine;

namespace HexBubble
{
    public class BallGrid : MonoBehaviour
    {
        private int rowCount;
        private int columnCount;
        [SerializeField] private HexGridLayout layout;
        private BallView[,] cells;

        public int RowCount => rowCount;
        public int ColumnCount => columnCount;

        private void Awake()
        {
            if (layout == null) layout = GetComponent<HexGridLayout>();
        }

        public void InitializeDimensions(int rows, int cols)
        {
            
            rowCount = rows; columnCount = cols;
            cells = new BallView[rowCount, columnCount];
        }

        public bool IsInside(GridPosition pos) => pos.Row >= 0 && pos.Row < rowCount && pos.Col >= 0 && pos.Col < columnCount;
        public BallView GetBall(GridPosition pos) => IsInside(pos) && cells != null ? cells[pos.Row, pos.Col] : null;
        public bool IsEmpty(GridPosition pos) => IsInside(pos) && GetBall(pos) == null;

        public bool TryPlaceBall(BallView ball, GridPosition position)
        {
            if (ball == null || !IsInside(position) || GetBall(position) != null) return false;

            cells[position.Row, position.Col] = ball;
            // ★ 新增：吸附进网格时，强制恢复为正常大小
    ball.transform.localScale = Vector3.one * 1.0f; // 假设 1.0 是正常大小
            ball.transform.position = layout != null ? layout.GetWorldPosition(position) : transform.position;
            ball.SetGridPosition(position);

            // ★ 不在 kinematic 状态下设 velocity，避免警告
            if (ball.Body != null)
            {
                ball.Body.useGravity = false;
                ball.Body.isKinematic = true;
            }

            Collider col = ball.GetComponent<Collider>();
            if (col != null) col.enabled = true;

            return true;
        }

        public bool RemoveBall(BallView ball)
        {
            if (ball == null || !ball.HasGridPosition) return false;
            GridPosition pos = ball.GridPosition;
            if (!IsInside(pos) || cells[pos.Row, pos.Col] != ball) return false;
            cells[pos.Row, pos.Col] = null;
            ball.ClearGridPosition();
            return true;
        }

        public int CountBalls()
        {
            if (cells == null) return 0;
            int count = 0;
            for (int r = 0; r < rowCount; r++)
                for (int c = 0; c < columnCount; c++)
                    if (cells[r, c] != null) count++;
            return count;
        }

        public Vector3 GetWorldPosition(GridPosition pos) => layout != null ? layout.GetWorldPosition(pos) : transform.position;
    }
}