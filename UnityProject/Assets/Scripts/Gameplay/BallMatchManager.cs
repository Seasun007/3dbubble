using System;
using System.Collections.Generic;
using UnityEngine;

namespace HexBubble
{
    public class BallMatchManager : MonoBehaviour
    {
        [SerializeField] private BallGrid grid;
        [SerializeField] private BallDetachManager detachManager;
        [SerializeField] private BallLauncher launcher;
        public event Action<BallView, BallView> DifferentColorHit;
        private ConnectedRegionFinder regionFinder;

        [Header("消除规则")]
        [SerializeField] private int minMatchCount = 3; // ★ 最少几个同色才消除

        private void Awake()
        {
            if (grid == null) grid = FindObjectOfType<BallGrid>();
            if (detachManager == null) detachManager = GetComponent<BallDetachManager>();
            if (launcher == null) launcher = FindObjectOfType<BallLauncher>();
            regionFinder = new ConnectedRegionFinder(grid);
        }

        // ============================================================
        // 发射球碰撞入口
        // ============================================================
        public void HandleProjectileHit(BallView projectile, BallView hitBall)
        {
            if (projectile == null || hitBall == null || grid == null)
            {
                if (launcher != null) launcher.OnRoundResolved();
                return;
            }

            Debug.Log($"<color=cyan>[碰撞] 发射球={projectile.ColorType} 被撞球={hitBall.ColorType}</color>");

            // ---------- 异色：吸附 ----------
            if (projectile.ColorType != hitBall.ColorType)
            {
                Debug.Log("<color=yellow>[异色] 触发吸附事件</color>");
                // 订阅者（ColorAttachSystem）负责 TryPlaceBall 并调用 ResolveMatch
                DifferentColorHit?.Invoke(projectile, hitBall);

                // ★ 若没有订阅者处理（例如 ColorAttachSystem 未挂），兜底结束回合
                if (DifferentColorHit == null && launcher != null)
                    launcher.OnRoundResolved();
                return;
            }

            // ---------- 同色：发射球还没进网格，直接 BFS 被撞球 ----------
            Debug.Log("<color=green>[同色] BFS 连通同色球</color>");
            List<BallView> matchedBalls = regionFinder.Find(hitBall);

            // 把发射球也计入数量（它尚未吸附，但视觉上参与消除）
            int totalCount = matchedBalls.Count + (projectile.HasGridPosition ? 0 : 1);
            Debug.Log($"<color=green>[同色] 连通数={matchedBalls.Count}, 含发射球={totalCount}</color>");

            if (totalCount < minMatchCount)
            {
                // 不足消除数量：发射球吸附到被撞球旁边（按异色吸附处理）
                Debug.Log($"<color=orange>[同色] 不足{minMatchCount}个，转为吸附</color>");
                DifferentColorHit?.Invoke(projectile, hitBall);
                if (DifferentColorHit == null && launcher != null)
                    launcher.OnRoundResolved();
                return;
            }

            // 达到消除数量：把发射球加入消除列表
            if (!projectile.HasGridPosition && !matchedBalls.Contains(projectile))
                matchedBalls.Add(projectile);

            DoDetachAndFloating(matchedBalls, hitBall.transform.position);

            if (launcher != null) launcher.OnRoundResolved();
        }

        // ============================================================
        // ★ 异色吸附成功后调用：检测吸附球是否形成同色块
        // ============================================================
        public void ResolveMatch(BallView centerBall)
        {
            if (centerBall == null || !centerBall.HasGridPosition || grid == null)
            {
                if (launcher != null) launcher.OnRoundResolved();
                return;
            }

            List<BallView> matched = regionFinder.Find(centerBall);
            Debug.Log($"<color=green>[ResolveMatch] {centerBall.name} 连通数={matched.Count}</color>");

            if (matched.Count < minMatchCount)
            {
                if (launcher != null) launcher.OnRoundResolved();
                return;
            }

            DoDetachAndFloating(matched, centerBall.transform.position);

            if (launcher != null) launcher.OnRoundResolved();
        }

        // ============================================================
        // 消除 + 悬空检测（供同色/异色复用）
        // ============================================================
        private void DoDetachAndFloating(List<BallView> matchedBalls, Vector3 popCenter)
        {
            if (matchedBalls == null || matchedBalls.Count == 0) return;

            if (detachManager != null)
            {
                detachManager.DetachBalls(grid, matchedBalls, popCenter);
            }
            else
            {
                Debug.LogError("❌ BallMatchManager 缺少 BallDetachManager");
            }

            List<BallView> floating = FindFloatingBalls();
            if (floating.Count > 0 && detachManager != null)
            {
                Debug.Log($"<color=orange>[悬空] {floating.Count} 个悬空球掉落</color>");
                detachManager.DetachBalls(grid, floating, popCenter);
            }
        }

        // ============================================================
        // 悬空检测
        // ============================================================
        private List<BallView> FindFloatingBalls()
        {
            var supported = new HashSet<GridPosition>();
            var queue = new Queue<GridPosition>();

            for (int c = 0; c < grid.ColumnCount; c++)
            {
                var pos = new GridPosition(0, c);
                if (!grid.IsEmpty(pos)) { supported.Add(pos); queue.Enqueue(pos); }
            }

            List<GridPosition> neighbors = new List<GridPosition>();
            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                HexGridNeighbor.GetNeighbors(current, neighbors);
                foreach (var next in neighbors)
                {
                    if (grid.IsInside(next) && !grid.IsEmpty(next) && supported.Add(next))
                        queue.Enqueue(next);
                }
            }

            var floating = new List<BallView>();
            for (int r = 0; r < grid.RowCount; r++)
                for (int c = 0; c < grid.ColumnCount; c++)
                {
                    var pos = new GridPosition(r, c);
                    if (!grid.IsEmpty(pos))
                    {
                        BallView b = grid.GetBall(pos);
                        if (b != null && !b.HasGridPosition)
                        {
                            Debug.LogWarning($"网格脏状态：单元格({r},{c})有球，但球 HasGridPosition=false");
                            continue;
                        }
                        if (!supported.Contains(pos))
                            floating.Add(b);
                    }
                }
            return floating;
        }
    }
}