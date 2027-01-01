using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace RedDeadRun2.Core;

/// How fast the character moves for each of the game's numbers for a gait (1 = walk, 2 = run, 3 = sprint, and all between). It is the only
/// way to set the speed: the game ignores SET_PED_MOVE_RATE_OVERRIDE for the player.
public sealed class SpeedCurve
{
    /// Between two measured points from walk to run further apart than this, in mph, the game probably jumps from one to the other.
    const double Jump = 5;

    /// Measured on 2026-12-31.
    public static readonly SpeedCurve Guess = new(new[] { (0.25, 1.66), (0.5, 2.11), (0.75, 2.58), (1, 3.05), (1.25, 4.09), (1.5, 4.85), (1.75, 7.9), (2, 11.75), (2.5, 13.51), (3, 15.2) });

    readonly List<(double Blend, double Mph)> points = new();

    /// Points where the character stands, or is not faster than for a lower number, are left out.
    public SpeedCurve(IEnumerable<(double Blend, double Mph)> measured)
    {
        foreach (var p in measured.OrderBy(p => p.Blend))
            if (p.Mph >= 0.3 && (points.Count == 0 || p.Mph > points[points.Count - 1].Mph + 0.05)) points.Add(p);
        if (points.Count == 0) throw new ArgumentException("The character did not move.");
    }

    public double Mph(double blend)
    {
        if (blend <= points[0].Blend) return points[0].Mph;
        for (int i = 1; i < points.Count; i++)
            if (blend <= points[i].Blend) return Between(blend, points[i - 1].Blend, points[i].Blend, points[i - 1].Mph, points[i].Mph);
        return points[points.Count - 1].Mph;
    }

    /// The number that gives a speed, or the nearest speed that there is. Where the game jumps, a walk stays below and the others go above.
    public double Blend(double mph, bool walk)
    {
        if (mph <= points[0].Mph) return points[0].Blend;
        for (int i = 1; i < points.Count; i++)
        {
            var (a, b) = (points[i - 1], points[i]);
            if (mph > b.Mph) continue;
            if (a.Blend < 2 && b.Mph - a.Mph > Jump) return walk ? a.Blend : b.Blend;
            return Between(mph, a.Mph, b.Mph, a.Blend, b.Blend);
        }
        return points[points.Count - 1].Blend;
    }

    static double Between(double x, double x1, double x2, double y1, double y2) => y1 + (x - x1) / (x2 - x1) * (y2 - y1);

    /// For the settings, such as "0.5:1.52 1:3.07".
    public override string ToString() => string.Join(" ", points.Select(p => FormattableString.Invariant($"{p.Blend:0.###}:{p.Mph:0.00}")));

    /// Null if the text is not a curve.
    public static SpeedCurve? Parse(string text)
    {
        var read = new List<(double, double)>();
        foreach (string part in text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var pair = part.Split(':');
            if (pair.Length != 2 || !Number(pair[0], 3, out double blend) || !Number(pair[1], 30, out double mph)) return null;
            read.Add((blend, mph));
        }
        return read.Any(p => p.Item2 >= 0.3) ? new SpeedCurve(read) : null;
    }

    static bool Number(string text, double most, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && value >= 0 && value <= most;
}
