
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

        /// <summary>
        /// 发射球碰撞入口。
        /// </summary>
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

            // 异色：方向目标吸附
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

            // 同色：六方向 BFS 连通检测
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

            // 达到消除数量，将发射球加入消除列表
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

        /// <summary>
        /// 异色吸附事件。
        /// </summary>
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

        /// <summary>
        /// 异色吸附成功后的同色检测。
        /// </summary>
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

        /// <summary>
        /// 消除同色球，并检测失去支撑的球。
        /// </summary>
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

            // 第一步：移除同色消除球
            // 同色球之后会逐个错开执行弹出效果
            detachManager.DetachMatchedBalls(
                grid,
                matchedBalls,
                popCenter
            );

            // 第二步：在同色球已经从网格移除后，
            // 检查剩余球阵是否存在失去支撑的球
            List<BallView> floating =
                FindFloatingBalls();

            if (floating.Count > 0)
            {
                Debug.Log(
                    $"<color=orange>[悬空] " +
                    $"{floating.Count} 个失去支撑的球，直接掉落</color>"
                );

                // 悬空球不执行向上定向移动
                detachManager.DetachFloatingBalls(
                    grid,
                    floating
                );
            }

            // 第三步：检查最靠近发射器的一排
            if (grid.TryShiftForwardIfFrontRowEmpty())
            {
                Debug.Log(
                    "[BallMatchManager] 消除结算后触发球阵自动前移"
                );
            }
        }

        /// <summary>
        /// 检查哪些球失去了支撑。
        /// 第0行仍然作为支撑边界。
        /// </summary>
        private List<BallView> FindFloatingBalls()
        {
            var supported =
                new HashSet<GridPosition>();

            var queue =
                new Queue<GridPosition>();

            // 第0行作为支撑边界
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

            // 六方向 BFS 寻找所有仍然有支撑的球
            while (queue.Count > 0)
            {
                GridPosition current =
                    queue.Dequeue();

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

            // 未被 BFS 访问到的球就是失去支撑的球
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
