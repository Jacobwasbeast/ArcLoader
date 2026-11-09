using System;

namespace ArcSelfTest;

public struct Point : IShape, IEquatable<Point>
{
    public int X;
    public int Y;
    public int Z;

    public Point(int x, int y, int z)
    {
        X = x;
        Y = y;
        Z = z;
    }

    public int Area()
    {
        return X * Y;
    }

    public bool Equals(Point other)
    {
        return X == other.X && Y == other.Y && Z == other.Z;
    }

    public override bool Equals(object obj)
    {
        return obj is Point p && Equals(p);
    }

    public override int GetHashCode()
    {
        return X * 31 * 31 + Y * 31 + Z;
    }

    public override string ToString()
    {
        return "(" + X + "," + Y + "," + Z + ")";
    }
}
