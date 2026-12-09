
using System.Collections;
using UnityEngine;
using System.Collections.Generic;
namespace HexBubble
{
    public class BallGrid : MonoBehaviour
    {
        private int rowCount;
        private int columnCount;

        [SerializeField]
        private HexGridLayout layout;

        [SerializeField]
        private BallDetachManager detachManager;

        [Header("球阵平滑移动设置")]
        [SerializeField, Min(0.01f)]
        private float shiftDuration = 0.3f;

        [SerializeField]
        private AnimationCurve shiftCurve =
            AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

        private bool forwardShiftRequestQueued;
        private bool isShifting;

        private Vector3 targetLocalOrigin;

        private BallView[,] cells;

        public int RowCount => rowCount;
        public int ColumnCount => columnCount;

        private void Awake()
        {
            if (layout == null)
                layout = GetComponent<HexGridLayout>();

            if (detachManager == null)
                detachManager = FindObjectOfType<BallDetachManager>();

            if (layout != null)
                targetLocalOrigin = layout.LocalOrigin;
        }

        public void InitializeDimensions(int rows, int cols)
        {
            rowCount = Mathf.Max(1, rows);
            columnCount = Mathf.Max(1, cols);

            cells = new BallView[rowCount, columnCount];

            if (layout == null)
                layout = GetComponent<HexGridLayout>();

            if (layout != null)
            {
                layout.ResetShift();
                targetLocalOrigin = layout.LocalOrigin;
            }

            isShifting = false;
            forwardShiftRequestQueued = false;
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

        // 新增：检查当前逻辑网格是否为空
        public bool IsEmptyAtTargetLayout(GridPosition pos)
        {
            return IsInside(pos) &&
                   cells[pos.Row, pos.Col] == null;
        }

        // 新增：模拟后退若干行后，判断指定位置是否为空
        public bool IsEmptyAfterBackwardShifts(
            GridPosition pos,
            int additionalBackwardRows)
        {
            int futureRowCount =
                rowCount + additionalBackwardRows;

            if (pos.Row < 0 ||
                pos.Row >= futureRowCount ||
                pos.Col < 0 ||
                pos.Col >= columnCount)
            {
                return false;
            }

            // 新增出来的行没有球
            if (pos.Row >= rowCount)
                return true;

            // 原有行的数据不会改变
            return cells[pos.Row, pos.Col] == null;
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

            

            ball.transform.position =
                GetWorldPosition(position);

            ball.SetGridPosition(position);

            if (ball.Body != null)
            {
                if (!ball.Body.isKinematic)
                {
                    ball.Body.velocity = Vector3.zero;
                    ball.Body.angularVelocity = Vector3.zero;
                }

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

        // 新增：按照最终目标布局获取世界位置
        public Vector3 GetTargetWorldPosition(
            GridPosition pos,
            int additionalBackwardRows = 0)
        {
            if (layout == null)
                return transform.position;

            Vector3 origin = targetLocalOrigin;

            origin.y +=
                layout.VerticalSpacing * additionalBackwardRows;

            return layout.GetWorldPositionAtOrigin(
                pos,
                origin
            );
        }

        // 新增：按照最终目标布局寻找最近网格
        public GridPosition FindNearestGridPositionAtTargetLayout(
            Vector3 worldPosition,
            int additionalBackwardRows = 0)
        {
            GridPosition best =
                new GridPosition(-1, -1);

            float bestSqrDistance = float.MaxValue;

            int futureRowCount =
                rowCount + additionalBackwardRows;

            for (int r = 0; r < futureRowCount; r++)
            {
                for (int c = 0; c < columnCount; c++)
                {
                    GridPosition candidate =
                        new GridPosition(r, c);

                    Vector3 candidateWorld =
                        GetTargetWorldPosition(
                            candidate,
                            additionalBackwardRows
                        );

                    float sqrDistance =
                        (candidateWorld - worldPosition).sqrMagnitude;

                    if (sqrDistance < bestSqrDistance)
                    {
                        bestSqrDistance = sqrDistance;
                        best = candidate;
                    }
                }
            }

            return best;
        }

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

            targetLocalOrigin.y += layout.VerticalSpacing;

            RefreshBallWorldPositions();

            StartShiftAnimation();

            Debug.Log(
                $"[BallGrid] 球阵后移一行，当前行数={rowCount}"
            );
        }

        public void RequestShiftForward()
        {
            if (detachManager != null &&
                detachManager.HasActiveFalls)
            {
                if (forwardShiftRequestQueued)
                    return;

                forwardShiftRequestQueued = true;

                detachManager.RunAfterAllFallsFinished(
                    ExecuteQueuedShiftForward
                );

                Debug.Log(
                    "[BallGrid] 当前有掉落球，自动前移等待中"
                );

                return;
            }

            ExecuteAllPossibleForwardShifts();
        }

        private void ExecuteQueuedShiftForward()
        {
            forwardShiftRequestQueued = false;

            ExecuteAllPossibleForwardShifts();
        }

        private void ExecuteAllPossibleForwardShifts()
        {
            int shiftCount = 0;

            while (TryShiftForwardIfFrontRowEmpty())
            {
                shiftCount++;
            }

            Debug.Log(
                $"[BallGrid] 自动前移检查完成，" +
                $"连续前移排数={shiftCount}"
            );
        }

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

            targetLocalOrigin.y -= layout.VerticalSpacing;

            RefreshBallWorldPositions();

            StartShiftAnimation();

            Debug.Log(
                $"[BallGrid] 前方空行已清除，" +
                $"球阵自动前移，当前行数={rowCount}"
            );

            return true;
        }

        private void StartShiftAnimation()
        {
            if (isShifting)
                return;

            StartCoroutine(AnimateGridShift());
        }

        private IEnumerator AnimateGridShift()
        {
            isShifting = true;

            const float epsilon = 0.00001f;

            while (true)
            {
                Vector3 startOrigin = layout.LocalOrigin;
                Vector3 endOrigin = targetLocalOrigin;

                if ((endOrigin - startOrigin).sqrMagnitude <= epsilon)
                    break;

                float elapsed = 0f;
                float duration = Mathf.Max(0.01f, shiftDuration);

                while (elapsed < duration)
                {
                    if ((targetLocalOrigin - endOrigin).sqrMagnitude > epsilon)
                        break;

                    elapsed += Time.deltaTime;

                    float t = Mathf.Clamp01(elapsed / duration);
                    float smoothT = shiftCurve.Evaluate(t);

                    layout.SetLocalOrigin(
                        Vector3.Lerp(startOrigin, endOrigin, smoothT)
                    );

                    RefreshBallWorldPositions();

                    yield return null;
                }

                if ((targetLocalOrigin - endOrigin).sqrMagnitude <= epsilon)
                {
                    layout.SetLocalOrigin(endOrigin);
                    RefreshBallWorldPositions();
                }
            }

            layout.SetLocalOrigin(targetLocalOrigin);
            RefreshBallWorldPositions();

            isShifting = false;
        }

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
        /// <summary>
        /// 清理当前球阵中的所有球。
        /// </summary>
        public void ClearBalls(BallPool pool)
        {
            // 停止正在执行的球阵移动动画
            StopAllCoroutines();

            if (cells != null)
            {
                for (int r = 0; r < rowCount; r++)
                {
                    for (int c = 0; c < columnCount; c++)
                    {
                        BallView ball = cells[r, c];

                        if (ball == null)
                            continue;

                        ball.ClearGridPosition();

                        if (pool != null && !ball.IsReleased)
                            pool.Release(ball);
                    }
                }
            }

            cells = null;

            isShifting = false;
            forwardShiftRequestQueued = false;

            // 恢复球阵初始位置
            if (layout != null)
            {
                layout.ResetShift();
                targetLocalOrigin = layout.LocalOrigin;
            }

            Debug.Log("[BallGrid] 球阵清理完成");
        }
    }
}
