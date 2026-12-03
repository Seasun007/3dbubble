using UnityEngine;
using System.Collections.Generic;

namespace HexBubble
{
    public class ColorAttachSystem : MonoBehaviour
    {
        [SerializeField] private BallMatchManager matchManager;
        [SerializeField] private BallGrid grid;
        [SerializeField] private BallPool pool;

        private void OnEnable()
        {
            if (matchManager != null) matchManager.DifferentColorHit += OnDifferentColorHit;
        }

        private void OnDisable()
        {
            if (matchManager != null) matchManager.DifferentColorHit -= OnDifferentColorHit;
        }

        private void OnDifferentColorHit(BallView projectile, BallView hitBall)
        {
            if (projectile == null || hitBall == null || grid == null) return;

            GridPosition bestPos = FindNearestEmptyPosition(hitBall.GridPosition, projectile.transform.position);

            if (bestPos.Row >= 0)
            {
                // 1. 吸附进网格
                if (!grid.TryPlaceBall(projectile, bestPos))
                {
                    // 目标格被占（理论上不会，因为已判空），兜底回收
                    Debug.LogWarning($"[Attach] TryPlaceBall 失败 pos={bestPos}，回收发射球");
                    if (pool != null) pool.Release(projectile);
                    if (matchManager != null) matchManager.ResolveMatch(hitBall);
                    return;
                }

                // 2. 停住发射组件
                var controller = projectile.GetComponent<ProjectileController>();
                if (controller != null) controller.StopProjectile();

                // 3. 确保碰撞体开着
                var col = projectile.GetComponent<Collider>();
                if (col != null) col.enabled = true;

                // ★ 4. 吸附成功后二次检测同色连通
                if (matchManager != null)
                    matchManager.ResolveMatch(projectile);
            }
            else
            {
                // 周边无空位：回收发射球
                Debug.Log("[Attach] 周围无空位，回收发射球");
                if (pool != null) pool.Release(projectile);
                else Debug.LogError("ColorAttachSystem pool为空，无法回收");

                // 被撞球附近仍检查一次（球飞了也可能触发悬空）
                if (matchManager != null)
                    matchManager.ResolveMatch(hitBall);
            }
        }

        private GridPosition FindNearestEmptyPosition(GridPosition hitPos, Vector3 hitWorldPos)
        {
            List<GridPosition> neighbors = new List<GridPosition>();
            HexGridNeighbor.GetNeighbors(hitPos, neighbors);

            GridPosition best = new GridPosition(-1, -1);
            float minDist = float.MaxValue;
            foreach (var pos in neighbors)
            {
                if (grid.IsEmpty(pos))
                {
                    float dist = Vector3.Distance(grid.GetWorldPosition(pos), hitWorldPos);
                    if (dist < minDist)
                    {
                        minDist = dist;
                        best = pos;
                    }
                }
            }
            return best;
        }
    }
}