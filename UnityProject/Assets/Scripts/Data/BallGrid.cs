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

        [SerializeField]
        private BallLauncher launcher;

        [Header("球阵平滑移动设置")]
        [SerializeField, Min(0.01f)]
        private float shiftDuration = 0.3f;

        [SerializeField]
        private AnimationCurve shiftCurve =
            AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

        [Tooltip("所有掉落球落到发射点上方多少距离后，允许球阵前移")]
        [SerializeField, Min(0f)]
        private float shiftTriggerAboveLauncher = 2.0f;

        private bool isShifting;
        private bool pendingForwardShift;

        private Vector3 targetLocalOrigin;

        private BallView[,] cells;

        public int TotalBallCount { get; private set; }
        public int NormalBallCount { get; private set; }

        public int RowCount => rowCount;
        public int ColumnCount => columnCount;
        public float Spacing => layout != null ? layout.HorizontalSpacing : 1f;
        public int RowParityOffset => layout != null ? layout.RowParityOffset : 0;
        public bool IsShifting => isShifting;
        public bool HasPendingForwardShift => pendingForwardShift;

        /// <summary>
        /// 只要“正在前移”或“待前移”或“最前排已经全空（哪怕 RequestShiftForward 还没来得及调用）”，
        /// 立刻锁死发射，从根源上杜绝抢发。
        /// </summary>
        public bool ShouldBlockNewShotForShift =>
            isShifting || pendingForwardShift || NeedsForwardShift();

        public void GetNeighbors(GridPosition pos, List<GridPosition> results)
        {
            HexGridNeighbor.GetNeighbors(pos, results, RowParityOffset);
        }

        private void Awake()
        {
            if (layout == null)
                layout = GetComponent<HexGridLayout>();

            if (detachManager == null)
                detachManager = FindObjectOfType<BallDetachManager>();

            if (launcher == null)
                launcher = FindObjectOfType<BallLauncher>();

            if (layout != null)
                targetLocalOrigin = layout.LocalOrigin;
        }

        private void Update()
        {
            if (!pendingForwardShift)
                return;

            TryFlushPendingForwardShift();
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
            pendingForwardShift = false;
            TotalBallCount = 0;
            NormalBallCount = 0;
        }

        /// <summary>同步内部目标原点到当前 HexGridLayout 原点（用于短关卡加载前对齐前排线）。</summary>
        public void SyncTargetOriginToLayout()
        {
            if (layout != null)
                targetLocalOrigin = layout.LocalOrigin;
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
            TotalBallCount++;
            if (ball.ColorType >= 0)
                NormalBallCount++;

            ball.transform.position =
                GetWorldPosition(position);

            ball.SetGridPosition(position);

            ball.ResetBodyToKinematic(true);

            Collider col = ball.GetComponent<Collider>();

            if (col != null)
                col.enabled = true;

            Physics.SyncTransforms();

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
            TotalBallCount = Mathf.Max(0, TotalBallCount - 1);
            if (ball.ColorType >= 0)
                NormalBallCount = Mathf.Max(0, NormalBallCount - 1);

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
        /// </summary>
        public int PrependEmptyRows(int count)
        {
            if (cells == null || layout == null || count <= 0)
                return 0;

            BallView[,] expanded =
                new BallView[rowCount + count, columnCount];

            for (int r = 0; r < rowCount; r++)
            {
                for (int c = 0; c < columnCount; c++)
                {
                    expanded[r + count, c] = cells[r, c];
                }
            }

            cells = expanded;
            rowCount += count;

            targetLocalOrigin.y += layout.VerticalSpacing * count;
            layout.SetLocalOrigin(targetLocalOrigin);
            layout.AddRowParityOffset(count);

            RefreshBallWorldPositions();

            Debug.Log(
                $"[BallGrid] 顶部插入 {count} 行，当前行数={rowCount}"
            );

            return 0;
        }

        /// <summary>
        /// 在球阵末尾（行号最大的位置，最靠近发射口）追加若干空行。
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

            RefreshBallWorldPositions();

            StartShiftAnimation();

            Debug.Log(
                $"[BallGrid] 末尾追加 {count} 行，起始行={startRow}，当前行数={rowCount}"
            );

            return startRow;
        }

        public void RequestShiftForward()
        {
            if (!NeedsForwardShift())
            {
                pendingForwardShift = false;
                return;
            }

            // 不在消除当帧立刻前移，统一延迟到下一帧 Update() 检查掉落球距离后再执行
            pendingForwardShift = true;
        }

        public void TryFlushPendingForwardShift()
        {
            if (!pendingForwardShift)
                return;

            if (!NeedsForwardShift())
            {
                pendingForwardShift = false;
                return;
            }

            if (!CanExecutePendingForwardShift())
                return;

            pendingForwardShift = false;
            ExecuteAllPossibleForwardShifts();
        }

        private bool NeedsForwardShift()
        {
            if (cells == null || rowCount <= 1 || layout == null)
                return false;

            int frontRow = rowCount - 1;
            for (int c = 0; c < columnCount; c++)
            {
                if (cells[frontRow, c] != null)
                    return false;
            }

            return true;
        }

        /// <summary>
        /// 查询指定世界位置所在纵向通道（当前行至最前排）是否仍有静止网格球，并返回当前近似行号。
        /// </summary>
        public bool TryGetTopEnvelopeAhead(
            Vector3 worldPosition,
            out float approxRow,
            float laneHalfWidthInSpacings = 1.15f)
        {
            if (cells == null || layout == null || rowCount <= 0)
            {
                approxRow = 0f;
                return false;
            }

            Vector3 localPos = layout.transform.InverseTransformPoint(worldPosition);
            float vSpacing = Mathf.Max(0.01f, layout.VerticalSpacing);
            float hSpacing = Mathf.Max(0.01f, layout.HorizontalSpacing);

            approxRow = (layout.LocalOrigin.y - localPos.y) / vSpacing;
            int startRow = Mathf.Clamp(Mathf.CeilToInt(approxRow - 0.55f), 0, rowCount);
            float maxDx = hSpacing * laneHalfWidthInSpacings;

            // 只扫描落点 X 附近的 4~5 列而非整行 20 列，大幅降低大量掉落球每物理帧查询开销
            int approxCol = Mathf.RoundToInt((localPos.x - layout.LocalOrigin.x) / hSpacing);
            int colRadius = Mathf.CeilToInt(laneHalfWidthInSpacings) + 1;
            int minCol = Mathf.Clamp(approxCol - colRadius, 0, columnCount - 1);
            int maxCol = Mathf.Clamp(approxCol + colRadius, 0, columnCount - 1);

            for (int r = startRow; r < rowCount; r++)
            {
                for (int c = minCol; c <= maxCol; c++)
                {
                    if (cells[r, c] == null)
                        continue;

                    float cellLocalX = layout.GetLocalPosition(new GridPosition(r, c)).x;
                    if (Mathf.Abs(cellLocalX - localPos.x) <= maxDx)
                        return true;
                }
            }

            return false;
        }

        private bool CanExecutePendingForwardShift()
        {
            if (isShifting)
                return false;

            if (launcher == null)
                launcher = FindObjectOfType<BallLauncher>();

            // 条件 1：有发射球在飞时，不前移
            if (launcher != null && launcher.IsProjectileInFlight)
                return false;

            if (detachManager == null)
                detachManager = FindObjectOfType<BallDetachManager>();

            // 条件 2：等所有掉落球都落到「发射点上方 shiftTriggerAboveLauncher」这条线以下再前移
            if (detachManager != null && detachManager.HasActiveFalls)
            {
                float launcherY = launcher != null ? launcher.transform.position.y : 0f;
                float triggerY = launcherY + shiftTriggerAboveLauncher;

                if (!detachManager.AreAllFallingBallsBelowY(triggerY))
                    return false;
            }

            return true;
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
            Physics.SyncTransforms();

            isShifting = false;
            pendingForwardShift = false;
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
            StopAllCoroutines();

            BallImpactFeedback.TryGet()?.ClearAll();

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

            TotalBallCount = 0;
            NormalBallCount = 0;

            isShifting = false;
            pendingForwardShift = false;

            if (layout != null)
            {
                layout.ResetShift();
                targetLocalOrigin = layout.LocalOrigin;
            }

            Debug.Log("[BallGrid] 球阵清理完成");
        }

    }
}