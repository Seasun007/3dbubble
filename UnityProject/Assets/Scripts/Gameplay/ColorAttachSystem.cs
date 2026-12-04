
using UnityEngine;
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

            // 原始碰撞位置固定，不随球阵移动而改变
            Vector3 fixedTargetWorldPosition =
                originalCollisionPosition;

            GridPosition targetCell = originalTargetCell;

            bool placed = false;

            // 第二步：目标格被占用时，球阵后移
            for (int i = 0; i <= maxBackwardShiftCount; i++)
            {
                if (i > 0)
                {
                    targetCell =
                        grid.FindNearestGridPosition(
                            fixedTargetWorldPosition
                        );
                }

                // 只检查已经确定的目标格
                if (targetCell.Row >= 0 &&
                    grid.IsEmpty(targetCell))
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

                // 目标被占用，球阵后移一行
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

            // 后移后，如果前方仍有完整空行，则自动前移
            grid.TryShiftForwardIfFrontRowEmpty();

            // 保留原来的同色连通消除逻辑
            if (matchManager != null)
                matchManager.ResolveMatch(projectile);
        }

        // 根据原始碰撞位置和方向确定唯一目标格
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

            // 只在命中球的六个几何邻格中确定目标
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

                // 优先选择最接近原始碰撞点的格子
                float distanceScore =
                    (candidateWorld -
                     originalCollisionPosition).sqrMagnitude;

                // 确保选择的是发射球所在的一侧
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
