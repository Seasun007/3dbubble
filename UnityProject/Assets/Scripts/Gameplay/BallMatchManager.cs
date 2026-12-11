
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

        [Tooltip("可选：接入后消除会参与计分。留空则不影响原有流程。")]
        [SerializeField]
        private BubbleGameFlow gameFlow;

        [Tooltip("可选：用于区分奖励球与普通球，奖励球单独计分")]
        [SerializeField]
        private BonusBallManager bonusManager;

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

            if (gameFlow == null)
                gameFlow = FindObjectOfType<BubbleGameFlow>();

            if (bonusManager == null)
                bonusManager = FindObjectOfType<BonusBallManager>();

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

            // 奖励球当墙壁用：只反弹，不吸附、不匹配。
            // 发射球的反弹由 ProjectileController 的物理反弹负责，
            // 这里只需要把它当作一次「本回合结束」即可。
            if (IsBonusBall(hitBall))
            {
                Debug.Log(
                    "<color=yellow>[奖励球] 视为墙壁，反弹不吸附</color>"
                );

                if (launcher != null)
                    launcher.OnRoundResolved();

                return;
            }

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

        /// <summary>
        /// 判断是否为奖励球。奖励球只当墙壁，不参与任何消除/吸附。
        /// </summary>
        private bool IsBonusBall(BallView ball)
        {
            if (ball == null)
                return false;

            // 奖励球的颜色索引恒为 BonusColorIndex(-1)，这是最可靠的判定，
            // 不依赖 BonusBallManager 是否已初始化。
            if (ball.ColorType == BonusBallManager.BonusColorIndex)
                return true;

            return bonusManager != null && bonusManager.IsBonusBall(ball);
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

            // 计分：奖励球单独计奖励分，其余球计入普通分
            int normalCount = 0;

            if (bonusManager == null)
                bonusManager = FindObjectOfType<BonusBallManager>();

            for (int i = 0; i < matchedBalls.Count; i++)
            {
                BallView ball = matchedBalls[i];

                if (ball == null)
                    continue;

                if (IsBonusBall(ball))
                {
                    if (bonusManager != null)
                        bonusManager.ReportBonusCleared(ball);
                }
                else
                {
                    normalCount++;
                }
            }

            if (gameFlow != null && normalCount > 0)
                gameFlow.ReportClear(normalCount);

            // 球阵颜色分布变了，通知发射器重算权重
            if (launcher != null)
                launcher.InvalidateColorCache();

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

            // 支撑锚点 = 行 0 上的所有球。
            // 奖励球固定占据最上面几行，它们本身就是天花板，
            // 必须一起作为锚点，否则奖励球下方整个球阵会被误判成悬空。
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

                    // 奖励球不参与悬空判定：它当墙壁用，永远不掉，
                    // 只有清空后的掉落演出才让它掉。
                    if (ball != null && IsBonusBall(ball))
                        continue;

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
