
using System;
using System.Collections.Generic;
using UnityEngine;

namespace HexBubble
{
    public class BallMatchManager : MonoBehaviour
    {
        [SerializeField]
        private BallGrid grid;

        [SerializeField]
        private BallDetachManager detachManager;

        [SerializeField]
        private BallLauncher launcher;

        public event Action<
            BallView,
            BallView,
            Vector3,
            Vector3
        > DifferentColorHit;

        private ConnectedRegionFinder regionFinder;

        [Header("消除规则")]
        [SerializeField]
        private int minMatchCount = 3;

        private void Awake()
        {
            if (grid == null)
                grid = FindObjectOfType<BallGrid>();

            if (detachManager == null)
                detachManager = GetComponent<BallDetachManager>();

            if (launcher == null)
                launcher = FindObjectOfType<BallLauncher>();

            regionFinder = new ConnectedRegionFinder(grid);
        }

        public void HandleProjectileHit(
            BallView projectile,
            BallView hitBall,
            Vector3 originalCollisionPosition,
            Vector3 originalProjectileDirection)
        {
            if (projectile == null ||
                hitBall == null ||
                grid == null)
            {
                if (launcher != null)
                    launcher.OnRoundResolved();

                return;
            }

            Debug.Log(
                $"<color=cyan>[碰撞] 发射球={projectile.ColorType} " +
                $"被撞球={hitBall.ColorType}</color>"
            );

            if (projectile.ColorType != hitBall.ColorType)
            {
                Debug.Log(
                    "<color=yellow>[异色] 触发方向目标吸附事件</color>"
                );

                ResolveDifferentColorHit(
                    projectile,
                    hitBall,
                    originalCollisionPosition,
                    originalProjectileDirection
                );

                return;
            }

            Debug.Log(
                "<color=green>[同色] BFS 连通同色球</color>"
            );

            List<BallView> matchedBalls =
                regionFinder.Find(hitBall);

            int totalCount =
                matchedBalls.Count +
                (projectile.HasGridPosition ? 0 : 1);

            Debug.Log(
                $"<color=green>[同色] 连通数={matchedBalls.Count}, " +
                $"含发射球={totalCount}</color>"
            );

            if (totalCount < minMatchCount)
            {
                Debug.Log(
                    $"<color=orange>[同色] 不足{minMatchCount}个，转为方向吸附</color>"
                );

                ResolveDifferentColorHit(
                    projectile,
                    hitBall,
                    originalCollisionPosition,
                    originalProjectileDirection
                );

                return;
            }

            if (!projectile.HasGridPosition &&
                !matchedBalls.Contains(projectile))
            {
                matchedBalls.Add(projectile);
            }

            DoDetachAndFloating(
                matchedBalls,
                hitBall.transform.position
            );

            if (launcher != null)
                launcher.OnRoundResolved();
        }

        private void ResolveDifferentColorHit(
            BallView projectile,
            BallView hitBall,
            Vector3 collisionPosition,
            Vector3 projectileDirection)
        {
            if (DifferentColorHit != null)
            {
                DifferentColorHit.Invoke(
                    projectile,
                    hitBall,
                    collisionPosition,
                    projectileDirection
                );
            }
            else if (launcher != null)
            {
                launcher.OnRoundResolved();
            }
        }

        public void ResolveMatch(BallView centerBall)
        {
            if (centerBall == null ||
                !centerBall.HasGridPosition ||
                grid == null)
            {
                if (launcher != null)
                    launcher.OnRoundResolved();

                return;
            }

            List<BallView> matched =
                regionFinder.Find(centerBall);

            Debug.Log(
                $"<color=green>[ResolveMatch] " +
                $"{centerBall.name} 连通数={matched.Count}</color>"
            );

            if (matched.Count < minMatchCount)
            {
                if (launcher != null)
                    launcher.OnRoundResolved();

                return;
            }

            DoDetachAndFloating(
                matched,
                centerBall.transform.position
            );

            if (launcher != null)
                launcher.OnRoundResolved();
        }

        // 新增：发射球不进入网格，直接参与同色消除
        public bool TryResolveVirtualMatch(
            BallView projectile,
            GridPosition virtualPosition,
            Vector3 popCenter)
        {
            if (projectile == null ||
                grid == null ||
                !projectile.HasGridPosition == false)
            {
                // 发射球正常情况下不应该已经在网格中
                if (projectile == null || grid == null)
                    return false;
            }

            if (projectile.HasGridPosition)
                return false;

            List<BallView> matched =
                regionFinder.FindFromVirtualPosition(
                    virtualPosition,
                    projectile.ColorType
                );

            int totalCount = matched.Count + 1;

            Debug.Log(
                $"<color=cyan>[虚拟消除预判] " +
                $"位置={virtualPosition}，" +
                $"周围同色球={matched.Count}，" +
                $"加上发射球={totalCount}</color>"
            );

            if (totalCount < minMatchCount)
                return false;

            // 停止发射组件，避免消除后继续执行飞行逻辑
            ProjectileController controller =
                projectile.GetComponent<ProjectileController>();

            if (controller != null)
                controller.StopProjectile();

            Collider projectileCollider =
                projectile.GetComponent<Collider>();

            if (projectileCollider != null)
                projectileCollider.enabled = true;

            // 发射球不进入网格，直接加入掉落列表
            matched.Add(projectile);

            Debug.Log(
                "<color=green>[虚拟消除] 达到消除条件，" +
                "发射球直接参与消除，不执行球阵后退</color>"
            );

            DoDetachAndFloating(
                matched,
                popCenter
            );

            if (launcher != null)
                launcher.OnRoundResolved();

            return true;
        }

        private void DoDetachAndFloating(
            List<BallView> matchedBalls,
            Vector3 popCenter)
        {
            if (matchedBalls == null ||
                matchedBalls.Count == 0)
            {
                return;
            }

            if (detachManager == null)
            {
                Debug.LogError(
                    "BallMatchManager 缺少 BallDetachManager"
                );

                return;
            }

            detachManager.DetachMatchedBalls(
                grid,
                matchedBalls,
                popCenter
            );

            List<BallView> floating =
                FindFloatingBalls();

            if (floating.Count > 0)
            {
                Debug.Log(
                    $"<color=orange>[悬空] " +
                    $"{floating.Count} 个失去支撑的球，直接掉落</color>"
                );

                detachManager.DetachFloatingBalls(
                    grid,
                    floating
                );
            }

            if (grid != null)
                grid.RequestShiftForward();
        }

        private List<BallView> FindFloatingBalls()
        {
            var supported =
                new HashSet<GridPosition>();

            var queue =
                new Queue<GridPosition>();

            for (int c = 0; c < grid.ColumnCount; c++)
            {
                GridPosition pos =
                    new GridPosition(0, c);

                if (!grid.IsEmpty(pos))
                {
                    supported.Add(pos);
                    queue.Enqueue(pos);
                }
            }

            List<GridPosition> neighbors =
                new List<GridPosition>();

            while (queue.Count > 0)
            {
                GridPosition current = queue.Dequeue();

                HexGridNeighbor.GetNeighbors(
                    current,
                    neighbors
                );

                foreach (GridPosition next in neighbors)
                {
                    if (grid.IsInside(next) &&
                        !grid.IsEmpty(next) &&
                        supported.Add(next))
                    {
                        queue.Enqueue(next);
                    }
                }
            }

            List<BallView> floating =
                new List<BallView>();

            for (int r = 0; r < grid.RowCount; r++)
            {
                for (int c = 0; c < grid.ColumnCount; c++)
                {
                    GridPosition pos =
                        new GridPosition(r, c);

                    if (grid.IsEmpty(pos))
                        continue;

                    BallView ball =
                        grid.GetBall(pos);

                    if (ball != null &&
                        !ball.HasGridPosition)
                    {
                        Debug.LogWarning(
                            $"网格脏状态：单元格({r},{c})有球，" +
                            "但球 HasGridPosition=false"
                        );

                        continue;
                    }

                    if (ball != null &&
                        !supported.Contains(pos))
                    {
                        floating.Add(ball);
                    }
                }
            }

            return floating;
        }
    }
}
