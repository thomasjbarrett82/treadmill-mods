namespace GTRunV.Core;

/// Distance and moving time since the mod was switched on, from the treadmill's own counter.
public sealed class Trip
{
    double? last;

    public double Metres { get; private set; }
    public double MovingSeconds { get; private set; }

    public void Update(double? deviceMetres, bool moving, double elapsedSeconds)
    {
        if (moving) MovingSeconds += elapsedSeconds;
        if (deviceMetres is not { } now) return;
        // The counter goes back to 0 when a new treadmill session starts.
        if (last is { } before) Metres += now >= before ? now - before : now;
        last = now;
    }
}
