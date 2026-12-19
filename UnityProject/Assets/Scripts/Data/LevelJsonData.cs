using System;
using System.Collections.Generic;
using UnityEngine;

namespace HexBubble
{
    [Serializable]
    public class LevelJsonData
    {
        public int width;
        public int height;
        /// <summary>本关可发射球数（<= 0 表示加载时根据球阵自动匹配计算）。</summary>
        public int shotCount;
        public List<int> grid;
        /// <summary>可选：锁链障碍掩码（与 grid 等长，1=该格球初始被锁住，0=普通未锁定；留空或缺失则全部不锁定）。</summary>
        public List<int> lockedGrid;
        /// <summary>可选：石头球障碍掩码（与 grid 等长，1=该格为石头球，0=普通球；留空或缺失则无石头球）。</summary>
        public List<int> stoneGrid;

        public int GetCell(int x, int y)
        {
            if (x < 0 || x >= width || y < 0 || y >= height) return -1;
            return grid[y * width + x];
        }

        public bool IsCellLocked(int x, int y)
        {
            if (lockedGrid == null || x < 0 || x >= width || y < 0 || y >= height)
                return false;

            int idx = y * width + x;
            return idx >= 0 && idx < lockedGrid.Count && lockedGrid[idx] > 0;
        }

        public void SetCellLocked(int x, int y, bool locked)
        {
            if (x < 0 || x >= width || y < 0 || y >= height)
                return;

            int total = width * height;
            if (lockedGrid == null || lockedGrid.Count != total)
            {
                lockedGrid = new List<int>(total);
                for (int i = 0; i < total; i++)
                    lockedGrid.Add(0);
            }

            lockedGrid[y * width + x] = locked ? 1 : 0;
        }

        public bool IsCellStone(int x, int y)
        {
            if (stoneGrid == null || x < 0 || x >= width || y < 0 || y >= height)
                return false;

            int idx = y * width + x;
            return idx >= 0 && idx < stoneGrid.Count && stoneGrid[idx] > 0;
        }

        public void SetCellStone(int x, int y, bool stone)
        {
            if (x < 0 || x >= width || y < 0 || y >= height)
                return;

            int total = width * height;
            if (stoneGrid == null || stoneGrid.Count != total)
            {
                stoneGrid = new List<int>(total);
                for (int i = 0; i < total; i++)
                    stoneGrid.Add(0);
            }

            stoneGrid[y * width + x] = stone ? 1 : 0;
        }
    }

    /// <summary>
    /// 根据关卡普通球数量、同色连通簇分布与纵向层深，自动估算合理的可发射球数量。
    /// 运行时与关卡编辑器共用同一套算法，保证所见即所得。
    /// </summary>
    public static class LevelShotCalculator
    {
        public static int EstimateFromGrid(
            BallGrid grid,
            float difficultyMultiplier,
            int minShots,
            int extraBuffer,
            out int normalBallCount,
            out int clusterCount)
        {
            normalBallCount = 0;
            clusterCount = 0;

            if (grid == null || grid.RowCount <= 0 || grid.ColumnCount <= 0)
                return Mathf.Max(1, minShots);

            return EstimateCore(
                grid.RowCount,
                grid.ColumnCount,
                (r, c) =>
                {
                    BallView b = grid.GetBall(new GridPosition(r, c));
                    return (b != null && b.ColorType >= 0) ? b.ColorType : -1;
                },
                (r, c) =>
                {
                    BallView b = grid.GetBall(new GridPosition(r, c));
                    return b != null && b.IsLocked;
                },
                (pos, buf) => grid.GetNeighbors(pos, buf),
                difficultyMultiplier,
                minShots,
                extraBuffer,
                out normalBallCount,
                out clusterCount);
        }

        public static int EstimateFromLevelData(
            LevelJsonData data,
            float difficultyMultiplier,
            int minShots,
            int extraBuffer,
            out int normalBallCount,
            out int clusterCount)
        {
            normalBallCount = 0;
            clusterCount = 0;

            if (data == null || data.width <= 0 || data.height <= 0 || data.grid == null)
                return Mathf.Max(1, minShots);

            return EstimateCore(
                data.height,
                data.width,
                (r, c) => data.IsCellStone(c, r) ? BallView.StoneColorIndex : data.GetCell(c, r),
                (r, c) => data.IsCellLocked(c, r),
                (pos, buf) => HexGridNeighbor.GetNeighbors(pos, buf, 0),
                difficultyMultiplier,
                minShots,
                extraBuffer,
                out normalBallCount,
                out clusterCount);
        }

        private static int EstimateCore(
            int rows,
            int cols,
            Func<int, int, int> getColor,
            Func<int, int, bool> isLocked,
            Action<GridPosition, List<GridPosition>> getNeighbors,
            float difficultyMultiplier,
            int minShots,
            int extraBuffer,
            out int normalBallCount,
            out int clusterCount)
        {
            normalBallCount = 0;
            clusterCount = 0;
            int lockedBallCount = 0;

            bool[,] visited = new bool[rows, cols];
            var queue = new Queue<GridPosition>();
            var neighborBuf = new List<GridPosition>(6);
            var uniqueColors = new HashSet<int>();

            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    int color = getColor(r, c);
                    if (color < 0)
                        continue;

                    normalBallCount++;
                    if (isLocked != null && isLocked(r, c))
                        lockedBallCount++;
                    uniqueColors.Add(color);

                    if (visited[r, c])
                        continue;

                    clusterCount++;
                    visited[r, c] = true;
                    queue.Enqueue(new GridPosition(r, c));

                    while (queue.Count > 0)
                    {
                        GridPosition cur = queue.Dequeue();
                        getNeighbors(cur, neighborBuf);

                        for (int i = 0; i < neighborBuf.Count; i++)
                        {
                            GridPosition next = neighborBuf[i];
                            if (next.Row < 0 || next.Row >= rows ||
                                next.Col < 0 || next.Col >= cols ||
                                visited[next.Row, next.Col])
                            {
                                continue;
                            }

                            if (getColor(next.Row, next.Col) == color)
                            {
                                visited[next.Row, next.Col] = true;
                                queue.Enqueue(next);
                            }
                        }
                    }
                }
            }

            if (normalBallCount == 0)
                return Mathf.Max(1, minShots);

            // 简洁精准公式（对标 3D 斜坡大盘 ~22~25 球/发的黄金节奏）：
            //   1. 总球数主基准（68%）+ 同色连通块细碎度修正（32%）
            //   2. 颜色数越多，卡色/垫球越多，按颜色数线性微调（3色 0.97 -> 6色 1.12）
            int colorCount = Mathf.Clamp(uniqueColors.Count, 2, 6);
            float ballEstimate = normalBallCount / 25.0f;
            float clusterEstimate = clusterCount * 0.45f;
            float colorFactor = 0.82f + colorCount * 0.05f;

            float estimated = (ballEstimate * 0.68f + clusterEstimate * 0.32f)
                              * colorFactor
                              * Mathf.Max(0.1f, difficultyMultiplier);

            // 锁链障碍球需要二次消除，但玩家可通过打断下方支撑整片震落；
            // 因此仅给克制且封顶的少量补偿（最多 +8 发），保持后期关卡对道具与复活的强需求
            if (lockedBallCount > 0)
                estimated += Mathf.Min(8f, lockedBallCount * 0.055f);

            int total = Mathf.CeilToInt(estimated) + Mathf.Max(0, extraBuffer);
            return Mathf.Max(Mathf.Max(1, minShots), total);
        }
    }
}