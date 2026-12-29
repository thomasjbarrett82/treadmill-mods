using System;
using System.Diagnostics;
using GTA;
using GTA.Math;
using GTRunV.Core;

namespace GTRunV;

/// Measures the slope ahead and, if the user turned it on, asks the bridge to match it.
public sealed class InclineControl
{
    readonly ModSettings settings;
    readonly InclineFollower follower;
    readonly Stopwatch clock = Stopwatch.StartNew();
    double last;

    public InclineControl(ModSettings settings, BridgeClient bridge)
    {
        this.settings = settings;
        follower = new InclineFollower(bridge.RequestIncline);
    }

    public double GradePct => follower.GradePct;
    public string Status { get; private set; } = "";

    /// Call on every tick while following the treadmill. moving: it is moving the character.
    public void Update(Telemetry? data, bool moving)
    {
        double now = clock.Elapsed.TotalSeconds, elapsed = now - last;
        if (elapsed < 0.2) return;
        last = now;

        bool allowed = data?.CanIncline == true;
        var mode = !settings.InclineControl ? InclineMode.Off
            : settings.InclineDryRun ? InclineMode.Practice
            : allowed ? InclineMode.On : InclineMode.Off;
        follower.Update(now, Math.Min(elapsed, 1), mode, moving, (moving ? Slope() : null) ?? GradePct, data?.InclinePct,
            settings.InclineScale, settings.InclineMin, settings.InclineMax);

        Status = !settings.InclineControl || data == null ? ""
            : settings.InclineDryRun ? $"incline {follower.PracticePct:0.0}% (practice)"
            : !allowed ? "incline control is off in the bridge"
            : $"incline {data.InclinePct ?? 0:0.0}%";
    }

    /// Puts the treadmill back. Call on every tick while not following, in case the first try fails.
    public void Release() => follower.PutBack();

    /// The slope over the next 20 m in percent, or null if the ground there makes no sense.
    static double? Slope()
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
