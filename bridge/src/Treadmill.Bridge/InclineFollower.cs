using System;

namespace Treadmill.Bridge;

public enum InclineMode { Off, Practice, On }

/// Turns the slope in the game into occasional, limited treadmill incline requests, and puts the
/// treadmill back afterwards.
public sealed class InclineFollower
{
    public const double MinStep = 0.5, MaxStep = 2, MinIntervalSeconds = 3, RepeatSeconds = 10, SmoothingSeconds = 2;
    /// More than half a step, or a slope between two steps would tilt the treadmill to and fro.
    const double MinDifference = 0.4;

    readonly Func<double?, bool> send;
    double? askedAt, asked;
    bool changed; // we asked for an incline and have not put it back

    /// send gets a percentage, or null for "put it back", and returns false if it could not be sent.
    public InclineFollower(Func<double?, bool> send) => this.send = send;

    /// The slope in the game, in percent, smoothed over about two seconds.
    public double GradePct { get; private set; }

    /// What practice mode would have set.
    public double PracticePct { get; private set; }

    /// Call often, also while the belt is stopped. actual is what the treadmill reports.
    public void Update(double now, double elapsed, InclineMode mode, bool moving, double gradePct, double? actual,
        double scale, double min, double max)
    {
        if (!double.IsNaN(gradePct) && !double.IsInfinity(gradePct))
            GradePct += (1 - Math.Exp(-Math.Max(elapsed, 0) / SmoothingSeconds)) * (gradePct - GradePct);
        if (mode != InclineMode.On) PutBack();
        if (mode != InclineMode.Practice) PracticePct = 0;
        if (mode == InclineMode.Off || !moving || (mode == InclineMode.On ? actual : PracticePct) is not { } current) return;
        if (askedAt is { } at && now - at < MinIntervalSeconds) return;

        // Working from the treadmill's own reading means a lost request is simply made again.
        double target = Math.Max(min, Math.Min(max, GradePct * scale));
        if (Math.Abs(target - current) < MinDifference) return;
        target = Math.Max(current - MaxStep, Math.Min(current + MaxStep, target));
        target = Math.Max(min, Math.Min(max, Math.Round(target * 2, MidpointRounding.AwayFromZero) / 2));
        if (Math.Abs(target - current) < MinStep) return;
        if (target == asked && now - askedAt < RepeatSeconds) return; // it may still be on its way there
        (askedAt, asked) = (now, target);
        if (mode == InclineMode.Practice) PracticePct = target;
        else if (send(target)) changed = true;
    }

    /// Forgets the slope, for a new walk somewhere else.
    public void Reset() => GradePct = PracticePct = 0;

    /// Asks for the treadmill to be put back if we changed it. Safe to call on every tick.
    public void PutBack()
    {
        asked = null;
        if (changed && send(null)) changed = false;
    }
}
