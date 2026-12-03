using System;
using UnityEngine;

namespace HexBubble
{
    [Serializable]
    public struct GridPosition : IEquatable<GridPosition>
    {
        public int Row;
        public int Col;

        public GridPosition(int row, int col) { Row = row; Col = col; }
        public bool Equals(GridPosition other) => Row == other.Row && Col == other.Col;
        public override bool Equals(object obj) => obj is GridPosition other && Equals(other);
        public override int GetHashCode() => (Row * 397) ^ Col;
        public static bool operator ==(GridPosition a, GridPosition b) => a.Equals(b);
        public static bool operator !=(GridPosition a, GridPosition b) => !a.Equals(b);
        public override string ToString() => $"({Row},{Col})";
    }
}