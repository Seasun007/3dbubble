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

        public int GetCell(int x, int y)
        {
            if (x < 0 || x >= width || y < 0 || y >= height) return -1;
            return grid[y * width + x];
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
                (r, c) => data.GetCell(c, r),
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
            Action<GridPosition, List<GridPosition>> getNeighbors,
            float difficultyMultiplier,
            int minShots,
            int extraBuffer,
            out int normalBallCount,
            out int clusterCount)
        {
            normalBallCount = 0;
            clusterCount = 0;

            bool[,] visited = new bool[rows, cols];
            var queue = new Queue<GridPosition>();
            var neighborBuf = new List<GridPosition>(6);

            int singletons = 0;
            int pairs = 0;
            int groups3Plus = 0;
            int minRow = rows;
            int maxRow = -1;

            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    int color = getColor(r, c);
                    if (color < 0)
                        continue;

                    normalBallCount++;
                    if (r < minRow) minRow = r;
                    if (r > maxRow) maxRow = r;

                    if (visited[r, c])
                        continue;

                    clusterCount++;
                    visited[r, c] = true;
                    queue.Enqueue(new GridPosition(r, c));

                    int size = 0;
                    while (queue.Count > 0)
                    {
                        GridPosition cur = queue.Dequeue();
                        size++;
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

                    if (size == 1) singletons++;
                    else if (size == 2) pairs++;
                    else groups3Plus++;
                }
            }

            if (normalBallCount == 0)
                return Mathf.Max(1, minShots);

            int occupiedRows = maxRow >= minRow ? (maxRow - minRow + 1) : 0;

            // 大簇约 1 发可消，2 连需补 1 发，孤立球需垫球或连带掉落
            float clusterWeightedShots =
                groups3Plus * 0.9f +
                pairs * 1.0f +
                singletons * 1.15f;

            // 行数越深时，断层造成的整片悬空掉落收益越高
            float heightFactor = Mathf.Lerp(
                1.0f,
                0.65f,
                Mathf.Clamp01((occupiedRows - 6f) / 42f));

            float estimated = clusterWeightedShots * heightFactor * Mathf.Max(0.1f, difficultyMultiplier);
            int total = Mathf.CeilToInt(estimated) + Mathf.Max(0, extraBuffer);

            return Mathf.Max(Mathf.Max(1, minShots), total);
        }
    }
}