namespace Treadmill.Bridge;

/// Distance, calories, climb and moving time since the session began, from the treadmill's own counters.
public sealed class Trip
{
    double? lastMetres, lastKcal, lastClimb;

    public double Metres { get; private set; }
    /// Null if the treadmill has not reported any.
    public double? Kcal { get; private set; }
    /// Metres climbed at the treadmill's incline. Null if it has not reported any.
    public double? Climb { get; private set; }
    public double MovingSeconds { get; private set; }

    public void Update(double? deviceMetres, bool moving, double elapsedSeconds, double? deviceKcal = null, double? deviceClimb = null)
    {
        if (moving) MovingSeconds += elapsedSeconds;
        Metres += Gain(deviceMetres, ref lastMetres);
        if (deviceKcal != null) Kcal = (Kcal ?? 0) + Gain(deviceKcal, ref lastKcal);
        if (deviceClimb != null) Climb = (Climb ?? 0) + Gain(deviceClimb, ref lastClimb);
    }

    static double Gain(double? counter, ref double? last)
    {
        if (counter is not { } now) return 0;
        // The counters go back to 0 when a new treadmill session starts.
        double gain = last is { } before ? now >= before ? now - before : now : 0;
        last = now;
        return gain;
    }
}
