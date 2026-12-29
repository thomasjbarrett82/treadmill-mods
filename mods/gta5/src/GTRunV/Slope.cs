using GTA;
using GTA.Math;

namespace GTRunV;

/// Measures the slope of the ground. The bridge turns it into treadmill inclines.
public static class Slope
{
    /// The slope over the next 20 m in percent, or null if the ground there makes no sense.
    public static double? Ahead()
    {
        var here = Game.Player.Character.Position;
        var forward = Game.Player.Character.ForwardVector;
        forward.Z = 0;
        if (forward.Length() < 0.1f) return null;
        forward.Normalize();
        if (!Ground(here, here.Z, out float z0) || !Ground(here + forward * 10f, z0, out float z10) || !Ground(here + forward * 20f, z10, out float z20))
            return null;
        double first = (z10 - z0) * 10, second = (z20 - z10) * 10;
        // Walls, bridges and drops are not hills.
        return first is < -35 or > 35 || second is < -35 or > 35 ? null : (first + second) / 2;
    }

    static bool Ground(Vector3 at, float near, out float z) =>
        World.GetGroundHeight(new Vector3(at.X, at.Y, near + 4f), out z, GetGroundHeightMode.Normal);
}
