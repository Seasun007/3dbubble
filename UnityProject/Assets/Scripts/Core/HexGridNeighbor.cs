using System.Collections.Generic;

namespace HexBubble
{
    public static class HexGridNeighbor
    {
        private static readonly GridPosition[] EvenRowOffsets =
        {
            new GridPosition(0, -1), new GridPosition(0, 1),
            new GridPosition(-1, -1), new GridPosition(-1, 0),
            new GridPosition(1, -1), new GridPosition(1, 0)
        };

        private static readonly GridPosition[] OddRowOffsets =
        {
            new GridPosition(0, -1), new GridPosition(0, 1),
            new GridPosition(-1, 0), new GridPosition(-1, 1),
            new GridPosition(1, 0), new GridPosition(1, 1)
        };

        public static void GetNeighbors(GridPosition position, List<GridPosition> results, int parityOffset = 0)
        {
            results.Clear();
            int parity = (position.Row + parityOffset) & 1;
            GridPosition[] offsets = (parity == 0) ? EvenRowOffsets : OddRowOffsets;
            for (int i = 0; i < offsets.Length; i++)
                results.Add(new GridPosition(position.Row + offsets[i].Row, position.Col + offsets[i].Col));
        }
    }
}