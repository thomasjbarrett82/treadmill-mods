using RDR2.Math;

namespace RedDeadRun2;

/// Measures the slope of the ground. The bridge turns it into treadmill inclines.
public static class Slope
{
    /// The slope over the next 20 m in percent, or null if the ground there makes no sense.
    public static double? Ahead()
    {
        var here = Natives.Position(Natives.Me);
        var forward = Natives.Direction(Natives.Facing(Natives.Me));
        if (!Ground(here, here.Z, out float z0) || !Ground(here + forward * 10f, z0, out float z10) || !Ground(here + forward * 20f, z10, out float z20))
            return null;
        double first = (z10 - z0) * 10, second = (z20 - z10) * 10;
        // Walls, bridges and drops are not hills.
        return first is < -35 or > 35 || second is < -35 or > 35 ? null : (first + second) / 2;
    }

    static bool Ground(Vector3 at, float near, out float z) => Natives.Ground(new Vector3(at.X, at.Y, near), 4, out z);
}
