
using System.Collections.Generic;
using UnityEngine;

namespace HexBubble
{
    public class ConnectedRegionFinder
    {
        private readonly BallGrid grid;

        private readonly List<GridPosition> neighborBuffer =
            new List<GridPosition>(6);

        public ConnectedRegionFinder(BallGrid ballGrid)
        {
            grid = ballGrid;
        }

        // 原有检测：从网格中的球开始寻找同色连通区域
        public List<BallView> Find(BallView startBall)
        {
            List<BallView> result = new List<BallView>();

            if (grid == null ||
                startBall == null ||
                !startBall.HasGridPosition)
            {
                return result;
            }

            GridPosition start = startBall.GridPosition;

            if (grid.GetBall(start) != startBall)
            {
                Debug.LogWarning(
                    "ConnectedRegionFinder: 脏状态，" +
                    "HasGridPosition但网格没有该球"
                );

                return result;
            }

            int targetColorType = startBall.ColorType;

            if (targetColorType < 0)
                return result;

            Queue<GridPosition> queue =
                new Queue<GridPosition>();

            HashSet<GridPosition> visited =
                new HashSet<GridPosition>();

            queue.Enqueue(start);
            visited.Add(start);

            while (queue.Count > 0)
            {
                GridPosition current = queue.Dequeue();

                BallView currentBall =
                    grid.GetBall(current);

                if (currentBall == null ||
                    currentBall.ColorType != targetColorType)
                {
                    continue;
                }

                result.Add(currentBall);

                HexGridNeighbor.GetNeighbors(
                    current,
                    neighborBuffer
                );

                for (int i = 0; i < neighborBuffer.Count; i++)
                {
                    GridPosition neighbor =
                        neighborBuffer[i];

                    if (!grid.IsInside(neighbor) ||
                        visited.Contains(neighbor))
                    {
                        continue;
                    }

                    BallView neighborBall =
                        grid.GetBall(neighbor);

                    if (neighborBall == null ||
                        neighborBall.ColorType != targetColorType)
                    {
                        continue;
                    }

                    visited.Add(neighbor);
                    queue.Enqueue(neighbor);
                }
            }

            return result;
        }

        // 新增：从一个尚未放入网格的虚拟位置寻找同色连通区域
        public List<BallView> FindFromVirtualPosition(
            GridPosition virtualPosition,
            int targetColorType)
        {
            List<BallView> result =
                new List<BallView>();

            if (grid == null || targetColorType < 0)
                return result;

            Queue<GridPosition> queue =
                new Queue<GridPosition>();

            HashSet<GridPosition> visited =
                new HashSet<GridPosition>();

            // 虚拟发射球的六个邻居作为 BFS 起点
            HexGridNeighbor.GetNeighbors(
                virtualPosition,
                neighborBuffer
            );

            for (int i = 0; i < neighborBuffer.Count; i++)
            {
                GridPosition neighbor =
                    neighborBuffer[i];

                if (!grid.IsInside(neighbor))
                    continue;

                BallView ball =
                    grid.GetBall(neighbor);

                if (ball == null ||
                    ball.ColorType != targetColorType)
                {
                    continue;
                }

                if (visited.Add(neighbor))
                    queue.Enqueue(neighbor);
            }

            // 合并所有与虚拟位置相邻的同色连通区域
            while (queue.Count > 0)
            {
                GridPosition current = queue.Dequeue();

                BallView currentBall =
                    grid.GetBall(current);

                if (currentBall == null ||
                    currentBall.ColorType != targetColorType)
                {
                    continue;
                }

                result.Add(currentBall);

                HexGridNeighbor.GetNeighbors(
                    current,
                    neighborBuffer
                );

                for (int i = 0; i < neighborBuffer.Count; i++)
                {
                    GridPosition next =
                        neighborBuffer[i];

                    if (!grid.IsInside(next) ||
                        visited.Contains(next))
                    {
                        continue;
                    }

                    BallView nextBall =
                        grid.GetBall(next);

                    if (nextBall == null ||
                        nextBall.ColorType != targetColorType)
                    {
                        continue;
                    }

                    visited.Add(next);
                    queue.Enqueue(next);
                }
            }

            return result;
        }
    }
}
