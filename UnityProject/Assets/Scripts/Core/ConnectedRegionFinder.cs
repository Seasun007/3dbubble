using System.Collections.Generic;
using UnityEngine;
namespace HexBubble
{
    public class ConnectedRegionFinder
    {
        private readonly BallGrid grid;
        private readonly List<GridPosition> neighborBuffer = new List<GridPosition>(6);

        public ConnectedRegionFinder(BallGrid ballGrid) { grid = ballGrid; }

       public List<BallView> Find(BallView startBall)
{
    List<BallView> result = new List<BallView>();
    if (grid == null || startBall == null || !startBall.HasGridPosition) return result;

    GridPosition start = startBall.GridPosition;
    // ✅双重校验：网格该位置存的球必须等于startBall！防止HasGridPosition脏状态
    if (grid.GetBall(start) != startBall)
    {
        Debug.LogWarning("ConnectedRegionFinder:脏状态，HasGridPosition但网格没有该球");
        return result;
    }

    int targetColorType = startBall.ColorType;
    if (targetColorType < 0) return result;
    Queue<GridPosition> queue = new Queue<GridPosition>();
    HashSet<GridPosition> visited = new HashSet<GridPosition>();
    queue.Enqueue(start); visited.Add(start);
    while (queue.Count > 0)
    {
        GridPosition current = queue.Dequeue();
        BallView currentBall = grid.GetBall(current);
        // ✅必须从grid取球，绝对不要拿旧缓存的BallView
        if (currentBall == null || currentBall.ColorType != targetColorType) continue;

        result.Add(currentBall);
        HexGridNeighbor.GetNeighbors(current, neighborBuffer);
        for (int i = 0; i < neighborBuffer.Count; i++)
        {
            GridPosition neighbor = neighborBuffer[i];
            if (!grid.IsInside(neighbor) || visited.Contains(neighbor)) continue;
            BallView neighborBall = grid.GetBall(neighbor);
            if (neighborBall == null || neighborBall.ColorType != targetColorType) continue;
            visited.Add(neighbor); queue.Enqueue(neighbor);
        }
    }
    return result;
}

    }
}