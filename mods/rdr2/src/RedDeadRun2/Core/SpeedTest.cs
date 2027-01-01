using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace RedDeadRun2.Core;

/// Measures how fast the character moves for the game's numbers from a slow walk to a sprint, which the pace is chosen from.
public sealed class SpeedTest
{
    const double Settle = 1.5, Measure = 2.5;
    static readonly double[] Steps = { 0.25, 0.5, 0.75, 1, 1.25, 1.5, 1.75, 2, 2.5, 3 };

    readonly List<double> speeds = new(); // mph, one for each step done
    double time, metres;
    (double X, double Y)? last;

    public bool Done => speeds.Count == Steps.Length;
    public float Blend => (float)Steps[Math.Min(speeds.Count, Steps.Length - 1)];
    public string Progress => $"{Math.Min(speeds.Count + 1, Steps.Length)} of {Steps.Length}";

    /// Call every frame with the time since the last one and where the character is.
    public void Update(double elapsed, double x, double y)
    {
        if (Done) return;
        if (last is { } from && time >= Settle) metres += Math.Sqrt((x - from.X) * (x - from.X) + (y - from.Y) * (y - from.Y));
        last = (x, y);
        time += elapsed;
        if (time < Settle + Measure) return;
        speeds.Add(metres / (time - Settle) * PaceSelector.MphPerMps);
        (time, metres) = (0, 0);
    }

    double At(double blend) => speeds[Array.IndexOf(Steps, blend)];
    public double Walk => At(1);
    public double Jog => At(2);
    public double Sprint => At(3);

    /// Null if the result makes sense, or what is wrong with it.
    public string? Problem =>
        Walk < 1 || Jog < Walk * 1.2 || Sprint < Jog * 1.05 || Sprint > 30 ? "something was in the way" : null;

    /// Whether the character can walk slower than by itself.
    public bool CanWalkSlowly => Steps.Zip(speeds, (blend, mph) => blend < 1 && mph >= 0.3 && mph < Walk * 0.8).Any(slow => slow);

    public SpeedCurve Curve => new(Steps.Zip(speeds, (blend, mph) => (blend, mph)));

    public string Csv => "blend,mph\r\n" + string.Concat(Steps.Zip(speeds, (blend, mph) =>
        string.Format(CultureInfo.InvariantCulture, "{0},{1:0.00}\r\n", blend, mph)));
}
