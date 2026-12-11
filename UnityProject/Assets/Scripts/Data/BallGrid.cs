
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

        /// <summary>
        /// 统计不满足指定条件的球数量。
        /// 用于「普通球还剩多少」这类查询，避免每帧分配集合。
        /// </summary>
        public int CountBallsWhereNot(System.Predicate<BallView> isExcluded)
        {
            if (cells == null || isExcluded == null)
                return CountBalls();

            int count = 0;

            for (int r = 0; r < rowCount; r++)
            {
                for (int c = 0; c < columnCount; c++)
                {
                    BallView ball = cells[r, c];

                    if (ball != null && !isExcluded(ball))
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

        /// <summary>
        /// 在球阵顶部（行 0 之前，最远离发射口的一侧）插入若干空行。
        ///
        /// 行号方向：GetLocalPosition 用 -Row * verticalSpacing，
        /// 行号越大越靠近发射口，所以行 0 是球阵最上方/最远端，
        /// 也就是视觉上的「最后面」。
        ///
        /// 插入后已有球整体下移 count 行（行号 +count），
        /// 世界位置保持不变（原点不下移），新增的 0..count-1 行留空给奖励球。
        /// 返回插入后的起始行号（恒为 0）。
        /// </summary>
        public int PrependEmptyRows(int count)
        {
            if (cells == null || layout == null || count <= 0)
                return 0;

            BallView[,] expanded =
                new BallView[rowCount + count, columnCount];

            // 已有球整体下移 count 行
            for (int r = 0; r < rowCount; r++)
            {
                for (int c = 0; c < columnCount; c++)
                {
                    expanded[r + count, c] = cells[r, c];
                }
            }

            cells = expanded;
            rowCount += count;

            // 已有球的行号变了（+count），但世界位置要保持在原处，
            // 因此把原点整体上移 count 行来抵消行号增加带来的下移。
            // 只改目标原点，由 StartShiftAnimation 平滑过渡（与 ShiftBackwardOneRow 一致）。
            targetLocalOrigin.y += layout.VerticalSpacing * count;

            RefreshBallWorldPositions();

            StartShiftAnimation();

            Debug.Log(
                $"[BallGrid] 顶部插入 {count} 行，当前行数={rowCount}"
            );

            return 0;
        }

        /// <summary>
        /// 在球阵末尾（行号最大的位置，最靠近发射口）追加若干空行。
        ///
        /// 与 ShiftBackwardOneRow 的区别：
        /// ShiftBackwardOneRow 是「内容整体往后挪，行数+1，原点跟着上移」，
        /// 本方法则是直接扩出末尾空行，已有球的行号与世界位置都保持不变，
        /// 原点无需移动，适合用来放奖励球。
        ///
        /// 返回追加后的起始行号（即追加前的最末行 + 1）。
        /// </summary>
        public int AppendEmptyRows(int count)
        {
            if (cells == null || layout == null || count <= 0)
                return rowCount;

            int startRow = rowCount;

            BallView[,] expanded =
                new BallView[rowCount + count, columnCount];

            for (int r = 0; r < rowCount; r++)
            {
                for (int c = 0; c < columnCount; c++)
                {
                    expanded[r, c] = cells[r, c];
                }
            }

            cells = expanded;
            rowCount += count;

            // 行号向下增长（GetLocalPosition 里是 -Row * verticalSpacing），
            // 追加的行自然落在更靠下的位置，已有球的行号不变、位置也不变，
            // 所以原点不需要移动。
            RefreshBallWorldPositions();

            StartShiftAnimation();

            Debug.Log(
                $"[BallGrid] 末尾追加 {count} 行，起始行={startRow}，当前行数={rowCount}"
            );

            return startRow;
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
