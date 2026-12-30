using System;
using System.Collections.Generic;
using System.Linq;

namespace RedDeadRun2.Core;

/// A point on the game's road network. Cost multiplies the length of roads best avoided on foot.
public sealed class RoadNode
{
    public RoadNode(int id, float x, float y, float z, double cost = 1, double halfWidth = 5)
    {
        (Id, X, Y, Z, Cost, HalfWidth) = (id, x, y, z, cost, halfWidth);
    }

    public int Id { get; }
    public float X { get; }
    public float Y { get; }
    public float Z { get; }
    public double Cost { get; }
    public double HalfWidth { get; }

    public double DistanceTo(RoadNode o) => Math.Sqrt((X - o.X) * (X - o.X) + (Y - o.Y) * (Y - o.Y) + (Z - o.Z) * (Z - o.Z));
}

public interface IRoadMap
{
    IEnumerable<RoadNode> Neighbours(RoadNode node);
}

/// Finds the shortest way along the roads (A*), a slice at a time so that the game does not freeze.
public sealed class RoadSearch
{
    const int MaxNodes = 60000;
    readonly IRoadMap map;
    readonly RoadNode goal;
    readonly SortedSet<(double Estimate, int Id)> open = new();
    readonly Dictionary<int, (RoadNode Node, double Cost, int From)> best = new();
    readonly HashSet<int> closed = new();

    public RoadSearch(IRoadMap map, RoadNode start, RoadNode goal)
    {
        (this.map, this.goal) = (map, goal);
        best[start.Id] = (start, 0, start.Id);
        open.Add((start.DistanceTo(goal), start.Id));
    }

    public bool Done { get; private set; }

    /// The nodes from start to goal, or null if there is no way.
    public List<RoadNode>? Result { get; private set; }

    public void Run(int steps)
    {
        while (!Done && steps-- > 0)
        {
            if (open.Count == 0 || closed.Count > MaxNodes) { Done = true; return; }
            var first = open.Min;
            open.Remove(first);
            closed.Add(first.Id);
            var (node, cost, _) = best[first.Id];
            if (node.Id == goal.Id) { Finish(); return; }
            foreach (var next in map.Neighbours(node))
            {
                if (closed.Contains(next.Id)) continue;
                double total = cost + node.DistanceTo(next) * Math.Max(node.Cost, next.Cost);
                if (best.TryGetValue(next.Id, out var known))
                {
                    if (known.Cost <= total) continue;
                    open.Remove((known.Cost + next.DistanceTo(goal), next.Id));
                }
                best[next.Id] = (next, total, node.Id);
                open.Add((total + next.DistanceTo(goal), next.Id));
            }
        }
    }

    void Finish()
    {
        Done = true;
        Result = new List<RoadNode>();
        for (int id = goal.Id; ; id = best[id].From)
        {
            Result.Add(best[id].Node);
            if (best[id].From == id) break;
        }
        Result.Reverse();
    }
}

/// Carries on along the road when there is no destination: straight on at junctions, preferring
/// roads not walked yet, and back again at a dead end.
public sealed class RoadWanderer
{
    readonly IRoadMap map;
    readonly Dictionary<int, int> visits = new();

    public RoadWanderer(IRoadMap map) => this.map = map;

    /// Adds nodes until the route is long enough. (dx, dy) is the direction to set off in.
    public void Extend(List<RoadNode> nodes, double metres, double dx, double dy)
    {
        double added = 0;
        if (nodes.Count == 1) Visit(nodes[0]);
        for (int i = 0; i < 200 && added < metres; i++)
        {
            var at = nodes[nodes.Count - 1];
            var from = nodes.Count > 1 ? nodes[nodes.Count - 2] : null;
            if (from != null) (dx, dy) = (at.X - from.X, at.Y - from.Y);
            var choices = map.Neighbours(at).Where(n => n.Id != at.Id).ToList();
            if (choices.Count == 0) return;
            var next = choices.OrderBy(n => Turn(dx, dy, n.X - at.X, n.Y - at.Y)
                + (n.Id == from?.Id ? 1000 : 0)
                + (visits.TryGetValue(n.Id, out int seen) ? 100 * Math.Min(seen, 5) : 0)
                + 45 * (n.Cost - 1)).First();
            Visit(next);
            nodes.Add(next);
            added += at.DistanceTo(next);
        }
    }

    void Visit(RoadNode node) => visits[node.Id] = (visits.TryGetValue(node.Id, out int count) ? count : 0) + 1;

    /// Degrees between two directions.
    static double Turn(double ax, double ay, double bx, double by) =>
        Math.Abs(Math.Atan2(ax * by - ay * bx, ax * bx + ay * by)) * 180 / Math.PI;
}

/// Tracks how far along a list of road nodes the walker is.
public sealed class RoadRoute
{
    readonly List<double> at = new(); // metres from the start to each node
    double progress;
    bool started;

    public RoadRoute(List<RoadNode> nodes)
    {
        Nodes = nodes;
        Measure();
    }

    public List<RoadNode> Nodes { get; }
    public double Progress => progress;
    public double Remaining => at[at.Count - 1] - progress;

    /// Metres from the walker to the nearest point of the route.
    public double OffRoute { get; private set; }

    /// Call after adding nodes to the end.
    public void Measure()
    {
        for (int i = at.Count; i < Nodes.Count; i++)
            at.Add(i == 0 ? 0 : at[i - 1] + Flat(Nodes[i - 1], Nodes[i]));
    }

    static double Flat(RoadNode a, RoadNode b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    /// Finds the nearest point of the route. Never goes back, and looks only a little way ahead, so
    /// that a route that passes the same place twice is followed in order.
    public void Update(double x, double y)
    {
        double from = progress, to = progress + (started ? 40 : 100);
        double nearest = double.MaxValue, found = progress;
        for (int i = 1; i < Nodes.Count; i++)
        {
            if (at[i] < from || at[i - 1] > to) continue;
            RoadNode a = Nodes[i - 1], b = Nodes[i];
            double length = at[i] - at[i - 1];
            double t = length < 0.01 ? 0 : ((x - a.X) * (b.X - a.X) + (y - a.Y) * (b.Y - a.Y)) / (length * length);
            if (length >= 0.01) t = Math.Max((from - at[i - 1]) / length, Math.Min((to - at[i - 1]) / length, t));
            t = Math.Max(0, Math.Min(1, t));
            double px = a.X + t * (b.X - a.X) - x, py = a.Y + t * (b.Y - a.Y) - y;
            double distance = Math.Sqrt(px * px + py * py);
            if (distance >= nearest) continue;
            (nearest, found) = (distance, at[i - 1] + t * length);
        }
        if (nearest == double.MaxValue) nearest = Math.Sqrt(Math.Pow(Nodes[0].X - x, 2) + Math.Pow(Nodes[0].Y - y, 2));
        (progress, OffRoute, started) = (found, nearest, true);
    }

    /// The nodes more than this many metres from the start.
    public IEnumerable<RoadNode> After(double metres) => Nodes.Where((_, i) => at[i] > metres);

    /// The point this many metres from the start, the road's direction there (length 1) and its half width.
    public (double X, double Y, double Z, double DirX, double DirY, double HalfWidth) PointAt(double metres)
    {
        if (Nodes.Count == 1) return (Nodes[0].X, Nodes[0].Y, Nodes[0].Z, 0, 0, Nodes[0].HalfWidth);
        int i = 1;
        while (i < Nodes.Count - 1 && at[i] < metres) i++;
        RoadNode a = Nodes[i - 1], b = Nodes[i];
        double length = Math.Max(at[i] - at[i - 1], 0.01);
        double t = Math.Max(0, Math.Min(1, (metres - at[i - 1]) / length));
        return (a.X + t * (b.X - a.X), a.Y + t * (b.Y - a.Y), a.Z + t * (b.Z - a.Z),
            (b.X - a.X) / length, (b.Y - a.Y) / length, a.HalfWidth + t * (b.HalfWidth - a.HalfWidth));
    }
}
