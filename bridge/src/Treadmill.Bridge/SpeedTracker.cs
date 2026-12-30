using System.Diagnostics;

namespace Treadmill.Bridge;

/// Seconds since the program started, never going back.
delegate double Clock();

static class Clocks
{
    static readonly Stopwatch Since = Stopwatch.StartNew();
    public static readonly Clock Real = () => Since.Elapsed.TotalSeconds;
}

/// One reading. Kph is the target speed: CurrentKph always reads 0 on our treadmill.
/// Kcal is the console's own estimate. It and ClimbM, the metres climbed, keep their values during a pause.
sealed record Sample(double T, double Kph, int Mode, long? DistanceM = null, double? InclinePct = null, double? Kcal = null, double? ClimbM = null)
{
    public const int Active = 2, Paused = 3, Warmup = 10;

    public double BeltMps => Mode is Active or Warmup ? Math.Max(Kph, 0) / 3.6 : 0;
}

/// Smooths the speed, and reports 0 when the belt stops or readings dry up. Update is called by the
/// treadmill's task, Speed by the output loop. Speed decides for itself whether the reading is too
/// old, so it works even if the treadmill's task hangs.
sealed class SpeedTracker(double emaS, double staleS)
{
    volatile Sample? sample;
    double speed;
    double? lastTick;

    public Sample? Sample => sample;
    public void Update(Sample next) => sample = next;
    public bool IsStale(double now) => sample is not { } s || now - s.T > staleS;

    public double Speed(double now)
    {
        double elapsed = lastTick is { } last ? Math.Max(now - last, 0) : 0;
        lastTick = now;
        if (sample is not { } s || now - s.T > staleS || s.BeltMps == 0) return speed = 0;
        return speed += (emaS > 0 ? 1 - Math.Exp(-elapsed / emaS) : 1) * (s.BeltMps - speed);
    }
}
