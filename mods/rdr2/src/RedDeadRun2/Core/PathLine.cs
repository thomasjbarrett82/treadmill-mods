using System;
using System.Collections.Generic;
using System.Linq;

namespace RedDeadRun2.Core;

public static class PathLine
{
    /// Leaves out the points that matter least to the shape of a line, until few enough are left.
    /// Keeps detail near the start, where the walker is.
    public static List<Spot> Simplify(IReadOnlyList<Spot> line, int most)
    {
        for (double tolerance = 0.5; ; tolerance *= 1.6)
        {
            var kept = new List<Spot>();
            if (line.Count > 0) kept.Add(line[0]);
            if (line.Count > 1) Split(line, 0, line.Count - 1, tolerance, kept);
            if (kept.Count <= Math.Max(most, 2)) return kept;
        }
    }

    /// Adds the points after the first one that are needed to stay within the tolerance.
    static void Split(IReadOnlyList<Spot> line, int first, int last, double tolerance, List<Spot> kept)
    {
        int furthest = -1;
        double worst = 1;
        for (int i = first + 1; i < last; i++)
        {
            double off = Offset(line[i], line[first], line[last]) / (tolerance * (1 + line[i].DistanceTo(line[0]) / 200));
            if (off > worst) (worst, furthest) = (off, i);
        }
        if (furthest < 0) { kept.Add(line[last]); return; }
        Split(line, first, furthest, tolerance, kept);
        Split(line, furthest, last, tolerance, kept);
    }

    static double Offset(Spot p, Spot a, Spot b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y, length = dx * dx + dy * dy;
        double t = length == 0 ? 0 : Math.Max(0, Math.Min(1, ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / length));
        return p.DistanceTo(new Spot(a.X + t * dx, a.Y + t * dy, 0));
    }
}
