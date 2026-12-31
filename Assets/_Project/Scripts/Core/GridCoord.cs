using System;

namespace TheWarOfLogistic.Core
{
    /// <summary>
    /// Immutable coordinate on the invisible square simulation grid.
    /// </summary>
    public readonly struct GridCoord : IEquatable<GridCoord>
    {
        public readonly int X;
        public readonly int Z;

        public GridCoord(int x, int z)
        {
            X = x;
            Z = z;
        }

        public static GridCoord Zero => new GridCoord(0, 0);

        public static readonly GridCoord[] CardinalDirections = new GridCoord[]
        {
            new GridCoord(0, 1),   // North
            new GridCoord(1, 0),   // East
            new GridCoord(0, -1),  // South
            new GridCoord(-1, 0)   // West
        };

        public static readonly GridCoord[] AllDirections = new GridCoord[]
        {
            new GridCoord(0, 1),
            new GridCoord(1, 1),
            new GridCoord(1, 0),
            new GridCoord(1, -1),
            new GridCoord(0, -1),
            new GridCoord(-1, -1),
            new GridCoord(-1, 0),
            new GridCoord(-1, 1)
        };

        public int ManhattanDistanceTo(GridCoord other)
        {
            return Math.Abs(X - other.X) + Math.Abs(Z - other.Z);
        }

        public static GridCoord operator +(GridCoord a, GridCoord b) => new GridCoord(a.X + b.X, a.Z + b.Z);
        public static GridCoord operator -(GridCoord a, GridCoord b) => new GridCoord(a.X - b.X, a.Z - b.Z);
        public static bool operator ==(GridCoord a, GridCoord b) => a.X == b.X && a.Z == b.Z;
        public static bool operator !=(GridCoord a, GridCoord b) => !(a == b);

        public bool Equals(GridCoord other) => X == other.X && Z == other.Z;
        public override bool Equals(object obj) => obj is GridCoord other && Equals(other);
        public override int GetHashCode() => (X * 397) ^ Z;
        public override string ToString() => $"({X}, {Z})";
    }
}
