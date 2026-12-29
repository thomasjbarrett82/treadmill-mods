using System;
using System.Collections.Generic;
using System.Linq;

namespace GTRunV.Core;

public enum Surface { Road, Sidewalk, Crosswalk }

public readonly struct Spot
{
    public Spot(double x, double y, double z, Surface surface = Surface.Sidewalk) => (X, Y, Z, Surface) = (x, y, z, surface);
    public double X { get; }
    public double Y { get; }
    public double Z { get; }
    /// What the way to this spot leads over.
    public Surface Surface { get; }
    public double DistanceTo(Spot o) => Math.Sqrt((X - o.X) * (X - o.X) + (Y - o.Y) * (Y - o.Y));
    public Spot On(Surface surface) => new(X, Y, Z, surface);
}

/// The streets around the walker, as lines down their middles, and the crosswalks over them.
public sealed class StreetMap
{
    const double MaxDetour = 60, MidRoad = 3.5;
    readonly List<(Spot A, Spot B)> streets = new();
    readonly Dictionary<int, Spot> ends = new();
    readonly HashSet<(int, int)> crosswalks = new();

    public void AddStreet(Spot a, Spot b) => streets.Add((a, b));

    /// A crosswalk, or part of one, between two numbered points.
    public void AddCrosswalk(int idA, Spot a, int idB, Spot b)
    {
        (ends[idA], ends[idB]) = (a, b);
        crosswalks.Add((idA, idB));
        crosswalks.Add((idB, idA));
    }

    public bool CrossesStreet(Spot a, Spot b) => streets.Any(s => Intersect(a, b, s.A, s.B));

    /// The points to pass on the way so that streets are crossed only at crosswalks. Empty if no
    /// street is in the way, or if there is no crosswalk near enough.
    public List<Spot> Via(Spot from, Spot to)
    {
        if (!CrossesStreet(from, to)) return new();
        double limit = from.DistanceTo(to) + MaxDetour;
        // Shortest path over: from, to, and the crosswalk ends that could be on a short enough way.
        var ids = ends.Where(e => from.DistanceTo(e.Value) + e.Value.DistanceTo(to) <= limit).Select(e => e.Key).ToList();
        var spots = ids.Select(id => ends[id]).ToList();
        spots.Add(from);
        spots.Add(to);
        int start = spots.Count - 2, goal = spots.Count - 1;
        // Points in the middle of the road join two halves of a crosswalk: no stepping off there.
        var midRoad = spots.Select((s, i) => i < ids.Count && streets.Any(t => Distance(s, t.A, t.B) < MidRoad)).ToArray();
        var cost = Enumerable.Repeat(double.PositiveInfinity, spots.Count).ToArray();
        var previous = new int[spots.Count];
        var over = new bool[spots.Count];
        var done = new bool[spots.Count];
        cost[start] = 0;
        while (true)
        {
            int at = -1;
            for (int i = 0; i < spots.Count; i++)
                if (!done[i] && cost[i] <= limit && (at < 0 || cost[i] < cost[at])) at = i;
            if (at < 0) return new();
            if (at == goal) break;
            done[at] = true;
            for (int i = 0; i < spots.Count; i++)
            {
                double total = cost[at] + spots[at].DistanceTo(spots[i]);
                if (done[i] || total >= cost[i]) continue;
                bool crosswalk = at < ids.Count && i < ids.Count && crosswalks.Contains((ids[at], ids[i]));
                if (!crosswalk && (midRoad[at] || midRoad[i])) continue;
                if (!crosswalk && CrossesStreet(spots[at], spots[i])) continue;
                (cost[i], previous[i], over[i]) = (total, at, crosswalk);
            }
        }
        var via = new List<Spot>();
        for (int i = previous[goal]; i != start; i = previous[i])
            via.Add(spots[i].On(over[i] ? Surface.Crosswalk : Surface.Sidewalk));
        via.Reverse();
        return via;
    }

    static double Distance(Spot p, Spot a, Spot b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y, length = dx * dx + dy * dy;
        double t = length == 0 ? 0 : Math.Max(0, Math.Min(1, ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / length));
        return p.DistanceTo(new Spot(a.X + t * dx, a.Y + t * dy, 0));
    }

    static bool Intersect(Spot a, Spot b, Spot c, Spot d)
    {
        static double Side(Spot p, Spot q, Spot r) => (q.X - p.X) * (r.Y - p.Y) - (q.Y - p.Y) * (r.X - p.X);
        return Side(a, b, c) > 0 != Side(a, b, d) > 0 && Side(c, d, a) > 0 != Side(c, d, b) > 0;
    }
}

/// The spots to walk to next, in order.
public sealed class SidewalkPlan
{
    const double Reached = 2.5, GiveUpSeconds = 40;
    readonly List<(Spot Spot, double Metres, bool Must)> spots = new();
    double mustSince = double.NaN;

    public bool Empty => spots.Count == 0;

    /// metres: how far along the road this is. must: walk right to it, as with the ends of a crosswalk.
    public void Add(Spot spot, double metres, bool must) => spots.Add((spot, metres, must));

    /// now is in seconds, progress in metres along the road.
    public Spot? Next(double x, double y, double progress, double lookahead, double now)
    {
        var here = new Spot(x, y, 0);
        while (spots.Count > 0)
        {
            var (spot, metres, must) = spots[0];
            if (must)
            {
                if (double.IsNaN(mustSince)) mustSince = now;
                if (here.DistanceTo(spot) > Reached && now - mustSince < GiveUpSeconds) return spot;
                mustSince = double.NaN;
            }
            else if (metres > progress + 3) break;
            spots.RemoveAt(0);
        }
        if (spots.Count == 0) return null;
        int pick = 0;
        while (pick + 1 < spots.Count && !spots[pick].Must && spots[pick + 1].Metres <= progress + lookahead
            && here.DistanceTo(spots[pick + 1].Spot) < lookahead + 5) pick++;
        return spots[pick].Spot;
    }
}
