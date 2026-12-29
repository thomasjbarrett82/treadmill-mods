using System.Collections.Generic;
using System.Linq;

namespace GTRunIV.Core;

/// Dots along the way ahead. GTA IV cannot draw a line of our own on its map. Dots stay where they are while the walker
/// goes along, so that they do not flicker.
public sealed class Breadcrumbs
{
    const double Step = 25, Passed = 8, Off = 12;
    readonly int most;
    readonly List<Spot> dots = new();

    public Breadcrumbs(int most) => this.most = most;

    public IReadOnlyList<Spot> Dots => dots;

    /// path: from the walker on. Returns whether the dots changed.
    public bool Update(IReadOnlyList<Spot> path)
    {
        var line = path.Where((p, i) => i == 0 || p.DistanceTo(path[i - 1]) > 0.1).ToList();
        if (line.Count < 2) return Clear();
        int gone = dots.RemoveAll(d => d.DistanceTo(line[0]) < Passed || Along(line, d).Off > Off);
        double next = dots.Count == 0 ? Step : Along(line, dots[dots.Count - 1]).Metres + Step;
        bool added = false;
        double from = 0;
        for (int i = 1; i < line.Count && dots.Count < most; i++)
        {
            var (a, b) = (line[i - 1], line[i]);
            double length = a.DistanceTo(b);
            for (; next <= from + length && dots.Count < most; next += Step)
            {
                double t = (next - from) / length;
                dots.Add(new Spot(a.X + t * (b.X - a.X), a.Y + t * (b.Y - a.Y), a.Z + t * (b.Z - a.Z)));
                added = true;
            }
            from += length;
        }
        return gone > 0 || added;
    }

    public bool Clear()
    {
        if (dots.Count == 0) return false;
        dots.Clear();
        return true;
    }

    /// How far along the line the nearest point to a spot is, and how far off.
    static (double Metres, double Off) Along(List<Spot> line, Spot p)
    {
        double from = 0, metres = 0, off = double.MaxValue;
        for (int i = 1; i < line.Count; i++)
        {
            var (a, b) = (line[i - 1], line[i]);
            double length = a.DistanceTo(b), dx = b.X - a.X, dy = b.Y - a.Y;
            double t = System.Math.Max(0, System.Math.Min(1, ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / (length * length)));
            double distance = p.DistanceTo(new Spot(a.X + t * dx, a.Y + t * dy, 0));
            if (distance < off) (off, metres) = (distance, from + t * length);
            from += length;
        }
        return (metres, off);
    }
}
