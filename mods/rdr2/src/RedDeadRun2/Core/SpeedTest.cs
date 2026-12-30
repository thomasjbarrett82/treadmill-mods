using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace RedDeadRun2.Core;

/// Measures how fast the character walks, jogs and sprints by itself, which the pace is calculated from. Each gait is
/// also tried slowed down, to see whether the speed follows the animation.
public sealed class SpeedTest
{
    const double Settle = 2, Measure = 3, Slow = 0.6;
    static readonly (Gait Gait, double Rate)[] Steps =
    {
        (Gait.Walk, 1), (Gait.Walk, Slow), (Gait.Jog, 1), (Gait.Jog, Slow), (Gait.Sprint, 1), (Gait.Sprint, Slow),
    };

    readonly List<double> speeds = new(); // mph, one for each step done
    double time, metres;
    (double X, double Y)? last;

    public bool Done => speeds.Count == Steps.Length;
    public Gait Gait => Steps[Math.Min(speeds.Count, Steps.Length - 1)].Gait;
    public float Rate => (float)Steps[Math.Min(speeds.Count, Steps.Length - 1)].Rate;
    public string Progress => $"{Math.Min(speeds.Count + 1, Steps.Length)} of {Steps.Length}";

    /// Call every frame with the time since the last one and where the character is.
    public void Update(double elapsed, double x, double y)
    {
        if (Done) return;
        if (last is { } from && time >= Settle) metres += Math.Sqrt((x - from.X) * (x - from.X) + (y - from.Y) * (y - from.Y));
        last = (x, y);
        time += elapsed;
        if (time < Settle + Measure) return;
        speeds.Add(metres / Measured * PaceSelector.MphPerMps);
        (time, metres) = (0, 0);
    }

    double Measured => time - Settle;

    public double Walk => speeds[0];
    public double Jog => speeds[2];
    public double Sprint => speeds[4];

    /// Null if the result makes sense, or what is wrong with it.
    public string? Problem =>
        Walk < 1 || Jog < Walk * 1.2 || Sprint < Jog * 1.05 || Sprint > 30 ? "something was in the way" : null;

    /// Whether the character slows down as much as the animation does.
    public bool Proportional => Enumerable.Range(0, 3).All(i => Math.Abs(speeds[i * 2 + 1] / speeds[i * 2] / Slow - 1) < 0.15);

    public string Csv => "gait,rate,mph\r\n" + string.Concat(Steps.Take(speeds.Count).Select((s, i) =>
        string.Format(CultureInfo.InvariantCulture, "{0},{1},{2:0.00}\r\n", s.Gait, s.Rate, speeds[i])));
}
