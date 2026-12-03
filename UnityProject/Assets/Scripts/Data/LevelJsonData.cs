using System;
using System.Collections.Generic;

namespace HexBubble
{
    [Serializable]
    public class LevelJsonData
    {
        public int width;
        public int height;
        public List<int> grid;

        public int GetCell(int x, int y)
        {
            if (x < 0 || x >= width || y < 0 || y >= height) return -1;
            return grid[y * width + x];
        }
    }
}