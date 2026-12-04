
using UnityEngine;

namespace HexBubble
{
    public class BallGrid : MonoBehaviour
    {
        private int rowCount;
        private int columnCount;

        [SerializeField]
        private HexGridLayout layout;

        private BallView[,] cells;

        public int RowCount => rowCount;
        public int ColumnCount => columnCount;

        private void Awake()
        {
            if (layout == null)
                layout = GetComponent<HexGridLayout>();
        }

        public void InitializeDimensions(int rows, int cols)
        {
            rowCount = Mathf.Max(1, rows);
            columnCount = Mathf.Max(1, cols);

            cells = new BallView[rowCount, columnCount];

            if (layout == null)
                layout = GetComponent<HexGridLayout>();

            if (layout != null)
                layout.ResetShift();
        }

        public bool IsInside(GridPosition pos)
        {
            return pos.Row >= 0 &&
                   pos.Row < rowCount &&
                   pos.Col >= 0 &&
                   pos.Col < columnCount;
        }

        public BallView GetBall(GridPosition pos)
        {
            return IsInside(pos) && cells != null
                ? cells[pos.Row, pos.Col]
                : null;
        }

        public bool IsEmpty(GridPosition pos)
        {
            return IsInside(pos) &&
                   GetBall(pos) == null;
        }

        public bool TryPlaceBall(
            BallView ball,
            GridPosition position)
        {
            if (ball == null ||
                !IsInside(position) ||
                GetBall(position) != null)
            {
                return false;
            }

            cells[position.Row, position.Col] = ball;

            ball.transform.localScale = Vector3.one;

            ball.transform.position =
                GetWorldPosition(position);

            ball.SetGridPosition(position);

            if (ball.Body != null)
            {
                ball.Body.velocity = Vector3.zero;
                ball.Body.angularVelocity = Vector3.zero;
                ball.Body.useGravity = false;
                ball.Body.isKinematic = true;
            }

            Collider col = ball.GetComponent<Collider>();

            if (col != null)
                col.enabled = true;

            return true;
        }

        public bool RemoveBall(BallView ball)
        {
            if (ball == null || !ball.HasGridPosition)
                return false;

            GridPosition pos = ball.GridPosition;

            if (!IsInside(pos) ||
                cells[pos.Row, pos.Col] != ball)
            {
                return false;
            }

            cells[pos.Row, pos.Col] = null;

            ball.ClearGridPosition();

            return true;
        }

        public int CountBalls()
        {
            if (cells == null)
                return 0;

            int count = 0;

            for (int r = 0; r < rowCount; r++)
            {
                for (int c = 0; c < columnCount; c++)
                {
                    if (cells[r, c] != null)
                        count++;
                }
            }

            return count;
        }

        public Vector3 GetWorldPosition(GridPosition pos)
        {
            return layout != null
                ? layout.GetWorldPosition(pos)
                : transform.position;
        }

        // 根据固定世界位置寻找最近的网格单元
        public GridPosition FindNearestGridPosition(
            Vector3 worldPosition)
        {
            GridPosition best =
                new GridPosition(-1, -1);

            float bestSqrDistance = float.MaxValue;

            for (int r = 0; r < rowCount; r++)
            {
                for (int c = 0; c < columnCount; c++)
                {
                    GridPosition candidate =
                        new GridPosition(r, c);

                    float sqrDistance =
                        (GetWorldPosition(candidate) -
                         worldPosition).sqrMagnitude;

                    if (sqrDistance < bestSqrDistance)
                    {
                        bestSqrDistance = sqrDistance;
                        best = candidate;
                    }
                }
            }

            return best;
        }

        // 球阵后移一行
        public void ShiftBackwardOneRow()
        {
            if (cells == null || layout == null)
                return;

            BallView[,] expanded =
                new BallView[rowCount + 1, columnCount];

            for (int r = 0; r < rowCount; r++)
            {
                for (int c = 0; c < columnCount; c++)
                {
                    expanded[r, c] = cells[r, c];
                }
            }

            cells = expanded;
            rowCount++;

            layout.ShiftBackwardOneRow();

            RefreshBallWorldPositions();

            Debug.Log(
                $"[BallGrid] 球阵后移一行，当前行数={rowCount}"
            );
        }

        // 检查靠近发射器的一排是否为空
        public bool TryShiftForwardIfFrontRowEmpty()
        {
            if (cells == null ||
                rowCount <= 1 ||
                layout == null)
            {
                return false;
            }

            int frontRow = rowCount - 1;

            for (int c = 0; c < columnCount; c++)
            {
                if (cells[frontRow, c] != null)
                    return false;
            }

            BallView[,] reduced =
                new BallView[rowCount - 1, columnCount];

            for (int r = 0; r < rowCount - 1; r++)
            {
                for (int c = 0; c < columnCount; c++)
                {
                    reduced[r, c] = cells[r, c];
                }
            }

            cells = reduced;
            rowCount--;

            layout.ShiftForwardOneRow();

            RefreshBallWorldPositions();

            Debug.Log(
                $"[BallGrid] 前方空行已清除，球阵自动前移，当前行数={rowCount}"
            );

            return true;
        }

        // 根据最新布局重新设置所有网格球的位置
        private void RefreshBallWorldPositions()
        {
            if (cells == null)
                return;

            for (int r = 0; r < rowCount; r++)
            {
                for (int c = 0; c < columnCount; c++)
                {
                    BallView ball = cells[r, c];

                    if (ball == null)
                        continue;

                    GridPosition position =
                        new GridPosition(r, c);

                    ball.transform.position =
                        GetWorldPosition(position);

                    ball.SetGridPosition(position);
                }
            }
        }
    }
}
