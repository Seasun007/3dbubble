
using UnityEngine;
using System;
using System.Collections.Generic;

namespace HexBubble
{
    public class ColorAttachSystem : MonoBehaviour
    {
        [SerializeField]
        private BallMatchManager matchManager;

        [SerializeField]
        private BallGrid grid;

        [SerializeField]
        private BallPool pool;

        [SerializeField]
        private BallDetachManager detachManager;

        [SerializeField]
        private BallLauncher launcher;

        [SerializeField, Min(1)]
        private int maxBackwardShiftCount = 20;

        public int MaxBackwardShiftCount => maxBackwardShiftCount;

        public struct AttachPlan
        {
            public bool IsValid;
            public GridPosition OriginalTargetCell;
            public GridPosition FinalTargetCell;
            public int RequiredBackwardShifts;
            public Vector3 PreviewWorldPosition;
        }

        private readonly List<GridPosition> neighborBuffer =
            new List<GridPosition>(6);

        private void Awake()
        {
            if (grid == null)
                grid = FindObjectOfType<BallGrid>();

            if (matchManager == null)
                matchManager = FindObjectOfType<BallMatchManager>();

            if (pool == null)
                pool = FindObjectOfType<BallPool>();

            if (detachManager == null)
                detachManager = FindObjectOfType<BallDetachManager>();

            if (launcher == null)
                launcher = FindObjectOfType<BallLauncher>();
        }

        private void OnEnable()
        {
            if (matchManager != null)
            {
                matchManager.DifferentColorHit +=
                    OnDifferentColorHit;
            }
        }

        private void OnDisable()
        {
            if (matchManager != null)
            {
                matchManager.DifferentColorHit -=
                    OnDifferentColorHit;
            }
        }

        private void OnDifferentColorHit(
            BallView projectile,
            BallView hitBall,
            Vector3 originalCollisionPosition,
            Vector3 originalProjectileDirection)
        {
            ExecuteDifferentColorHit(
                projectile,
                hitBall,
                originalCollisionPosition,
                originalProjectileDirection
            );
        }

        /// <summary>
        /// 供瞄准预测器复用的权威吸附目标计算入口，确保预测落点与实际落点完全一致。
        /// </summary>
        public bool TryPredictAttachPlan(
            BallView hitBall,
            Vector3 collisionPosition,
            Vector3 projectileDirection,
            out AttachPlan plan)
        {
            return TryComputeAttachPlan(
                grid,
                hitBall,
                collisionPosition,
                projectileDirection,
                maxBackwardShiftCount,
                neighborBuffer,
                out plan
            );
        }

        /// <summary>
        /// 统一计算命中某颗球后的最终吸附格、所需后移行数及预览世界坐标。
        /// 实际吸附与瞄准预测必须走同一套逻辑。
        /// </summary>
        public static bool TryComputeAttachPlan(
            BallGrid targetGrid,
            BallView hitBall,
            Vector3 originalCollisionPosition,
            Vector3 originalProjectileDirection,
            int maxBackwardShifts,
            List<GridPosition> neighborCache,
            out AttachPlan plan)
        {
            plan = default;

            if (targetGrid == null || hitBall == null || !hitBall.HasGridPosition)
                return false;

            GridPosition originalTargetCell = GetDirectionalTargetCell(
                targetGrid,
                hitBall,
                originalCollisionPosition,
                originalProjectileDirection,
                neighborCache
            );

            plan.OriginalTargetCell = originalTargetCell;

            // 情况 0：原始方向目标格在当前球阵范围内且为空，直接吸附（0 次后移）
            if (originalTargetCell.Row >= 0 &&
                targetGrid.IsEmptyAtTargetLayout(originalTargetCell))
            {
                plan.IsValid = true;
                plan.FinalTargetCell = originalTargetCell;
                plan.RequiredBackwardShifts = 0;
                plan.PreviewWorldPosition =
                    targetGrid.GetTargetWorldPosition(originalTargetCell, 0);
                return true;
            }

            // 情况 1：打在最前排，目标格是紧贴被撞球前方的新增行六角邻格（后移 1 行即可精准落入该邻格）
            if (maxBackwardShifts >= 1 &&
                originalTargetCell.Row == targetGrid.RowCount &&
                originalTargetCell.Col >= 0 &&
                originalTargetCell.Col < targetGrid.ColumnCount &&
                targetGrid.IsEmptyAfterBackwardShifts(originalTargetCell, 1))
            {
                plan.IsValid = true;
                plan.FinalTargetCell = originalTargetCell;
                plan.RequiredBackwardShifts = 1;
                // 预览时球阵尚未后移，直接显示在被撞球前方对应的六角槽位
                plan.PreviewWorldPosition =
                    targetGrid.GetWorldPosition(originalTargetCell);
                return true;
            }

            // 情况 2：来向所有邻格都被占用时，模拟球阵逐行后移找到第一个可落格
            for (int shiftCount = 1; shiftCount <= maxBackwardShifts; shiftCount++)
            {
                GridPosition candidateCell =
                    targetGrid.FindNearestGridPositionAtTargetLayout(
                        originalCollisionPosition,
                        shiftCount
                    );

                if (candidateCell.Row >= 0 &&
                    targetGrid.IsEmptyAfterBackwardShifts(candidateCell, shiftCount))
                {
                    plan.IsValid = true;
                    plan.FinalTargetCell = candidateCell;
                    plan.RequiredBackwardShifts = shiftCount;
                    plan.PreviewWorldPosition =
                        targetGrid.GetTargetWorldPosition(candidateCell, shiftCount);
                    return true;
                }
            }

            return false;
        }

        private void ExecuteDifferentColorHit(
            BallView projectile,
            BallView hitBall,
            Vector3 originalCollisionPosition,
            Vector3 originalProjectileDirection)
        {
            if (projectile == null ||
                hitBall == null ||
                grid == null)
            {
                return;
            }

            // 第一步：走与瞄准预测器完全相同的统一吸附规划
            bool hasPlan = TryComputeAttachPlan(
                grid,
                hitBall,
                originalCollisionPosition,
                originalProjectileDirection,
                maxBackwardShiftCount,
                neighborBuffer,
                out AttachPlan plan
            );

            GridPosition originalTargetCell = plan.OriginalTargetCell;
            GridPosition targetCell = plan.FinalTargetCell;

            // 第二步：若需要后移，先在规划出的准确目标格做虚拟消除预判，满足消除则不后移
            if (hasPlan && plan.RequiredBackwardShifts > 0 && matchManager != null)
            {
                Vector3 virtualPopWorld = grid.GetTargetWorldPosition(
                    plan.FinalTargetCell,
                    plan.RequiredBackwardShifts
                );

                if (matchManager.TryResolveVirtualMatch(
                    projectile,
                    plan.FinalTargetCell,
                    virtualPopWorld))
                {
                    return;
                }
            }

            // 第三步：按规划执行后移并放置到目标格
            bool placed = false;

            if (hasPlan)
            {
                for (int s = 0; s < plan.RequiredBackwardShifts; s++)
                {
                    grid.ShiftBackwardOneRow();
                }

                if (targetCell.Row >= 0 &&
                    grid.IsEmptyAtTargetLayout(targetCell))
                {
                    placed = grid.TryPlaceBall(projectile, targetCell);
                }
            }

            // 极端兜底：仅当规划格意外失败时才继续尝试后移寻找最近空格
            if (!placed)
            {
                int remainingShifts = Mathf.Max(
                    0,
                    maxBackwardShiftCount - (hasPlan ? plan.RequiredBackwardShifts : 0)
                );

                for (int i = 0; i <= remainingShifts; i++)
                {
                    if (i > 0)
                        grid.ShiftBackwardOneRow();

                    targetCell = grid.FindNearestGridPositionAtTargetLayout(
                        originalCollisionPosition
                    );

                    if (targetCell.Row >= 0 &&
                        grid.IsEmptyAtTargetLayout(targetCell))
                    {
                        placed = grid.TryPlaceBall(projectile, targetCell);
                        if (placed)
                            break;
                    }
                }
            }

            if (!placed)
            {
                Debug.LogWarning(
                    "[ColorAttachSystem] 原始目标位置经过多次后移仍无法放置，回收发射球"
                );

                if (pool != null)
                    pool.Release(projectile);
                else
                    Debug.LogError(
                        "ColorAttachSystem pool为空，无法回收发射球"
                    );

                if (matchManager != null)
                    matchManager.ResolveMatch(hitBall);

                return;
            }

            // 停止发射组件
            ProjectileController controller =
                projectile.GetComponent<ProjectileController>();

            if (controller != null)
                controller.StopProjectile();

            Collider projectileCollider =
                projectile.GetComponent<Collider>();

            if (projectileCollider != null)
                projectileCollider.enabled = true;

            Debug.Log(
                $"[Attach] 原始目标格={originalTargetCell}，" +
                $"最终目标格={targetCell}，" +
                $"后移排数={plan.RequiredBackwardShifts}，" +
                $"原始碰撞点={originalCollisionPosition}"
            );

            // 吸附后网格颜色分布已变化，必须在 ResolveMatch（可能直接触发 OnRoundResolved）之前标脏
            if (launcher != null)
                launcher.InvalidateColorCache();

            // 先完成正常吸附后的同色检测
            if (matchManager != null)
                matchManager.ResolveMatch(projectile);

            // 若未触发消除仍停留在网格中，播放磁吸拉入、收缩锁定特效与周边球震波反馈
            if (projectile.HasGridPosition)
            {
                Color snapColor = Color.white;
                if (pool != null)
                    pool.TryGetColorOfType(projectile.ColorType, out snapColor);

                Vector3 slotWorld = grid.GetWorldPosition(projectile.GridPosition);
                BallFlightEffects.Get().PlaySnapEffect(
                    slotWorld,
                    originalCollisionPosition,
                    snapColor,
                    grid.Spacing * 0.48f
                );

                BallImpactFeedback.Get().PlayAttachFeedback(
                    grid,
                    projectile,
                    originalCollisionPosition,
                    originalProjectileDirection,
                    grid.Spacing
                );
            }

            // 没有消除时也保留原来的自动前移检查
            // 如果发生消除，BallMatchManager 内部也会请求前移
            grid.RequestShiftForward();
        }

        private static GridPosition GetDirectionalTargetCell(
            BallGrid targetGrid,
            BallView hitBall,
            Vector3 originalCollisionPosition,
            Vector3 projectileDirection,
            List<GridPosition> neighborCache)
        {
            List<GridPosition> neighbors = neighborCache ?? new List<GridPosition>(6);
            targetGrid.GetNeighbors(hitBall.GridPosition, neighbors);

            Vector3 outwardFromHit = projectileDirection.sqrMagnitude > 0.000001f
                ? -projectileDirection.normalized
                : Vector3.down;

            Vector3 hitBallWorld =
                targetGrid.GetTargetWorldPosition(hitBall.GridPosition, 0);

            GridPosition bestIncomingUnoccupied = new GridPosition(-1, -1);
            float bestIncomingUnoccupiedScore = float.MaxValue;

            GridPosition bestIncomingOccupied = new GridPosition(-1, -1);
            float bestIncomingOccupiedScore = float.MaxValue;

            GridPosition bestAnyUnoccupied = new GridPosition(-1, -1);
            float bestAnyUnoccupiedScore = float.MaxValue;

            GridPosition bestAny = new GridPosition(-1, -1);
            float bestAnyScore = float.MaxValue;

            for (int i = 0; i < neighbors.Count; i++)
            {
                GridPosition candidate = neighbors[i];

                // 过滤行号为负或横向超出网格列范围的无效格，避免触发无意义的整盘后移
                if (candidate.Row < 0 ||
                    candidate.Col < 0 ||
                    candidate.Col >= targetGrid.ColumnCount)
                {
                    continue;
                }

                Vector3 candidateWorld =
                    targetGrid.GetTargetWorldPosition(candidate, 0);

                Vector3 offset = candidateWorld - hitBallWorld;

                if (offset.sqrMagnitude < 0.000001f)
                    continue;

                float distanceScore =
                    (candidateWorld - originalCollisionPosition).sqrMagnitude;

                float directionDot = Vector3.Dot(
                    offset.normalized,
                    outwardFromHit
                );

                float score = distanceScore + (directionDot < 0f ? 1000f : 0f);

                bool isUnoccupied =
                    candidate.Row >= targetGrid.RowCount ||
                    targetGrid.IsEmptyAtTargetLayout(candidate);

                bool isIncomingHemisphere = directionDot >= -0.15f;

                if (isUnoccupied && isIncomingHemisphere && score < bestIncomingUnoccupiedScore)
                {
                    bestIncomingUnoccupiedScore = score;
                    bestIncomingUnoccupied = candidate;
                }

                if (!isUnoccupied && isIncomingHemisphere && score < bestIncomingOccupiedScore)
                {
                    bestIncomingOccupiedScore = score;
                    bestIncomingOccupied = candidate;
                }

                if (isUnoccupied && score < bestAnyUnoccupiedScore)
                {
                    bestAnyUnoccupiedScore = score;
                    bestAnyUnoccupied = candidate;
                }

                if (score < bestAnyScore)
                {
                    bestAnyScore = score;
                    bestAny = candidate;
                }
            }

            // 优先选来向半球内未被占用的邻格（含最前排前方可扩展格），
            // 避免因擦边靠近已占格而误触整盘后移，并防止穿球落到背面空位
            if (bestIncomingUnoccupied.Row >= 0)
                return bestIncomingUnoccupied;

            if (bestIncomingOccupied.Row >= 0)
                return bestIncomingOccupied;

            if (bestAnyUnoccupied.Row >= 0)
                return bestAnyUnoccupied;

            if (bestAny.Row >= 0)
                return bestAny;

            return targetGrid.FindNearestGridPositionAtTargetLayout(
                originalCollisionPosition,
                0
            );
        }
    }
}
