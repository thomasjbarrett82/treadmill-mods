using System;

namespace RedDeadRun2.Core;

/// A point on the way.
public readonly struct Spot
{
    public Spot(double x, double y, double z) => (X, Y, Z) = (x, y, z);
    public double X { get; }
    public double Y { get; }
    public double Z { get; }
    public double DistanceTo(Spot o) => Math.Sqrt((X - o.X) * (X - o.X) + (Y - o.Y) * (Y - o.Y));
}
