using System;
using System.Collections.Generic;
using System.Linq;

namespace RedDeadRun2.Core;

/// The points of the game's roads, without the links between them.
public interface IRoadPoints
{
    /// Those around a place, nearest first. z null = the height is not known.
    IEnumerable<RoadNode> Near(double x, double y, double? z);
}

/// Works out which road points are linked, because the game does not tell scripts. Two points are linked if they are close
/// enough and no third is nearer to both (a "relative neighbourhood graph"). Along a road that gives a chain, and
/// at a junction it joins the roads. Roads over and under a bridge stay apart.
public sealed class RoadGraph : IRoadMap
{
    /// The longest link, in metres.
    public const double LongestLink = 90;
    const int MostPoints = 16;

    readonly IRoadPoints points;
    readonly Dictionary<int, List<RoadNode>> links = new();

    public RoadGraph(IRoadPoints points) => this.points = points;

    public IEnumerable<RoadNode> Neighbours(RoadNode node)
    {
        if (links.TryGetValue(node.Id, out var known)) return known;
        var near = new List<RoadNode>();
        foreach (var other in points.Near(node.X, node.Y, node.Z).Take(MostPoints + 1))
        {
            // Not at the first one too far away: the game counts height differently.
            if (Flat(node, other.X, other.Y) > LongestLink) break;
            if (other.Id != node.Id && CanLink(node, other)) near.Add(other);
        }
        // Every third point nearer to both is nearer to this one, so it is in the list as well. One that cannot be walked over does not count.
        var linked = near.Where(b => !near.Any(c => c.Id != b.Id && CanLink(b, c) && Math.Max(node.DistanceTo(c), b.DistanceTo(c)) < node.DistanceTo(b))).ToList();
        links[node.Id] = linked;
        return linked;
    }

    /// Near enough, and not steeper than any road.
    public static bool CanLink(RoadNode a, RoadNode b) =>
        a.DistanceTo(b) <= LongestLink && Math.Abs(a.Z - b.Z) <= 2 + 0.3 * Flat(a, b.X, b.Y);

    public RoadNode? Nearest(double x, double y, double? z) => points.Near(x, y, z).FirstOrDefault();

    /// The road point to head for, and whether it is only part of the way. The game keeps only some of the roads in
    /// memory, so a destination far away is reached in stages. Null if no road leads nearer to it.
    public (RoadNode Node, bool Partial)? Goal(RoadNode start, double x, double y, double? z)
    {
        const double Beside = 250;
        if (Nearest(x, y, z) is { } last && Flat(last, x, y) <= Beside) return (last, false);
        double distance = Flat(start, x, y);
        foreach (double stage in new[] { 2000.0, 1200, 700, 400, 200 })
        {
            if (stage >= distance) continue;
            double px = start.X + (x - start.X) * stage / distance, py = start.Y + (y - start.Y) * stage / distance;
            if (Nearest(px, py, null) is { } node && Flat(node, px, py) <= Beside && Flat(node, x, y) < distance - 50) return (node, true);
        }
        return null;
    }

    static double Flat(RoadNode n, double x, double y) => Math.Sqrt((n.X - x) * (n.X - x) + (n.Y - y) * (n.Y - y));
}
