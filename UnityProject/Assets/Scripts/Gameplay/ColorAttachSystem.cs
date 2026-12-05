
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

        [SerializeField, Min(1)]
        private int maxBackwardShiftCount = 20;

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

            // 第一步：确定原始目标格
            GridPosition originalTargetCell =
                GetDirectionalTargetCell(
                    hitBall,
                    originalCollisionPosition,
                    originalProjectileDirection
                );

            Vector3 fixedTargetWorldPosition =
                originalCollisionPosition;

            GridPosition targetCell = originalTargetCell;

            bool placed = false;

            // 第二步：如果原始目标格被占用，先进行虚拟消除预判
            if (originalTargetCell.Row >= 0 &&
                !grid.IsEmpty(originalTargetCell))
            {
                if (TryResolveBeforeBackwardShift(
                    projectile,
                    fixedTargetWorldPosition))
                {
                    // 直接消除，不执行球阵后退
                    return;
                }
            }

            // 第三步：没有直接消除，执行原来的后退和吸附逻辑
            for (int i = 0; i <= maxBackwardShiftCount; i++)
            {
                if (i > 0)
                {
                    // 使用逻辑目标布局，而不是动画中的临时位置
                    targetCell =
                        grid.FindNearestGridPositionAtTargetLayout(
                            fixedTargetWorldPosition
                        );
                }

                if (targetCell.Row >= 0 &&
                    grid.IsEmptyAtTargetLayout(targetCell))
                {
                    placed = grid.TryPlaceBall(
                        projectile,
                        targetCell
                    );

                    if (placed)
                        break;
                }

                if (i == maxBackwardShiftCount)
                    break;

                grid.ShiftBackwardOneRow();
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
                $"原始碰撞点={originalCollisionPosition}"
            );

            // 先完成正常吸附后的同色检测
            if (matchManager != null)
                matchManager.ResolveMatch(projectile);

            // 没有消除时也保留原来的自动前移检查
            // 如果发生消除，BallMatchManager 内部也会请求前移
            grid.RequestShiftForward();
        }

        // 新增：模拟原有后退过程，寻找第一个可吸附的位置
        private bool TryResolveBeforeBackwardShift(
            BallView projectile,
            Vector3 fixedTargetWorldPosition)
        {
            if (matchManager == null)
                return false;

            for (int shiftCount = 1;
                 shiftCount <= maxBackwardShiftCount;
                 shiftCount++)
            {
                // 模拟后退 shiftCount 行后，原碰撞点对应的目标格
                GridPosition previewCell =
                    grid.FindNearestGridPositionAtTargetLayout(
                        fixedTargetWorldPosition,
                        shiftCount
                    );

                // 如果模拟位置仍然被占用，继续模拟下一次后退
                if (!grid.IsEmptyAfterBackwardShifts(
                    previewCell,
                    shiftCount))
                {
                    continue;
                }

                // 找到了原有逻辑中第一个可以吸附的空格
                Vector3 previewWorldPosition =
                    grid.GetTargetWorldPosition(
                        previewCell,
                        shiftCount
                    );

                // 只进行颜色预判，不修改网格
                return matchManager.TryResolveVirtualMatch(
                    projectile,
                    previewCell,
                    previewWorldPosition
                );
            }

            return false;
        }

        private GridPosition GetDirectionalTargetCell(
            BallView hitBall,
            Vector3 originalCollisionPosition,
            Vector3 projectileDirection)
        {
            HexGridNeighbor.GetNeighbors(
                hitBall.GridPosition,
                neighborBuffer
            );

            Vector3 outwardFromHit =
                -projectileDirection.normalized;

            GridPosition bestPosition =
                new GridPosition(-1, -1);

            float bestScore = float.MaxValue;

            for (int i = 0; i < neighborBuffer.Count; i++)
            {
                GridPosition candidate =
                    neighborBuffer[i];

                Vector3 candidateWorld =
                    grid.GetWorldPosition(candidate);

                Vector3 offset =
                    candidateWorld - hitBall.transform.position;

                if (offset.sqrMagnitude < 0.000001f)
                    continue;

                float distanceScore =
                    (candidateWorld -
                     originalCollisionPosition).sqrMagnitude;

                float directionDot =
                    Vector3.Dot(
                        offset.normalized,
                        outwardFromHit
                    );

                float score =
                    distanceScore +
                    (directionDot < 0f ? 1000f : 0f);

                if (score < bestScore)
                {
                    bestScore = score;
                    bestPosition = candidate;
                }
            }

            return bestPosition;
        }
    }
}
