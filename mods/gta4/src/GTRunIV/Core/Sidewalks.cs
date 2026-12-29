using System;
using System.Collections.Generic;
using System.Linq;

namespace GTRunIV.Core;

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
    const double Reached = 2.5, Arrived = 2, StallSeconds = 6;
    readonly List<(Spot Spot, double Metres, bool Must)> spots = new();
    Spot target;
    double nearest = double.PositiveInfinity, nearestAt, lastCall = double.NegativeInfinity;

    public bool Empty => spots.Count == 0;
    public int Count => spots.Count;

    /// Called with a description of anything unusual.
    public Action<string>? Log { get; set; }

    /// metres: how far along the road this is. must: walk right to it, as with the ends of a crosswalk.
    public void Add(Spot spot, double metres, bool must) => spots.Add((spot, metres, must));

    /// The spots still to come.
    public IEnumerable<Spot> Ahead => spots.Select(s => s.Spot);

    /// Adds a spot, crossing any street on the way to it at a crosswalk. Spots already planned past
    /// that crosswalk are dropped, so that nobody walks on and then back again. If onlyAhead and the
    /// crosswalk is behind the walker, adds nothing and returns false.
    public bool AddAcross(StreetMap map, Spot here, Spot last, Spot next, double metres, bool onlyAhead = false)
    {
        var via = map.Via(last, next);
        if (via.Count > 0)
        {
            int first = spots.Count, keep = spots.Count;
            while (first > 0 && !spots[first - 1].Must) first--;
            // The walk could leave the plan for the crosswalk at any of these.
            var from = new List<Spot> { first == 0 ? here : spots[first - 1].Spot };
            from.AddRange(spots.Skip(first).Select(s => s.Spot));
            var walked = new List<double> { 0 };
            for (int i = 1; i < from.Count; i++) walked.Add(walked[i - 1] + from[i - 1].DistanceTo(from[i]));
            double best = double.PositiveInfinity;
            for (int i = from.Count - 1; i >= 0; i--)
            {
                var way = map.Via(from[i], next);
                if (way.Count == 0) continue;
                double total = walked[i] + Length(from[i], way, next);
                if (total >= best - 1) continue;
                (best, keep, via) = (total, first + i, way);
            }
            if (onlyAhead && TurnsBack(here, keep, via[0])) return false;
            if (keep < spots.Count) Log?.Invoke($"dropped {spots.Count - keep} spots past the crosswalk");
            spots.RemoveRange(keep, spots.Count - keep);
            foreach (var spot in via) Add(spot, metres, true);
            Log?.Invoke("crosswalk via " + string.Join(" ", via.Select(Show)));
        }
        Add(next, metres, false);
        return true;
    }

    /// Whether going from the first so many spots to a point means turning round.
    bool TurnsBack(Spot here, int keep, Spot to)
    {
        if (spots.Count == 0) return false;
        // At the walker's own position, forwards is towards the first spot.
        Spot at = keep == 0 ? here : spots[keep - 1].Spot, a = keep > 1 ? spots[keep - 2].Spot : here, b = keep == 0 ? spots[0].Spot : at;
        double dx = b.X - a.X, dy = b.Y - a.Y, length = Math.Sqrt(dx * dx + dy * dy);
        return length > 0.5 && ((to.X - at.X) * dx + (to.Y - at.Y) * dy) / length < -4;
    }

    static double Length(Spot from, List<Spot> via, Spot to)
    {
        double total = 0;
        foreach (var spot in via.Append(to))
        {
            total += from.DistanceTo(spot);
            from = spot;
        }
        return total;
    }

    static string Show(Spot s) => FormattableString.Invariant($"({s.X:0.0}, {s.Y:0.0} {s.Surface})");

    /// now is in seconds, progress in metres along the road.
    public Spot? Next(double x, double y, double progress, double lookahead, double now)
    {
        var here = new Spot(x, y, 0);
        if (now - lastCall > 1) nearest = double.PositiveInfinity; // the walker had stopped
        lastCall = now;
        while (true)
        {
            // Arriving counts too: at a corner the walker can stand on a spot that is still "ahead" along the road.
            while (spots.Count > 0 && (spots[0].Must ? here.DistanceTo(spots[0].Spot) <= Reached
                : spots[0].Metres <= progress + 3 || here.DistanceTo(spots[0].Spot) <= Arrived)) spots.RemoveAt(0);
            if (spots.Count == 0) return null;
            int pick = 0;
            while (pick + 1 < spots.Count && !spots[pick].Must && spots[pick + 1].Metres <= progress + lookahead
                && here.DistanceTo(spots[pick + 1].Spot) < lookahead + 5) pick++;
            // Never back to an earlier spot: at the limit of the lookahead that would go to and fro.
            pick = Math.Max(pick, spots.FindIndex(s => s.Spot.DistanceTo(target) < 0.01));
            // On the way to a later spot the walker can already have arrived there.
            if (pick > 0 && here.DistanceTo(spots[pick].Spot) <= (spots[pick].Must ? Reached : Arrived))
            {
                spots.RemoveRange(0, pick + 1);
                continue;
            }

            // Some spots cannot be reached, such as a crosswalk end behind a pole. Skip one that gets no nearer.
            var spot = spots[pick].Spot;
            double distance = here.DistanceTo(spot);
            if (spot.DistanceTo(target) > 0.01 || distance < nearest - 0.5) (target, nearest, nearestAt) = (spot, distance, now);
            if (now - nearestAt < StallSeconds) return spot;
            Log?.Invoke(FormattableString.Invariant($"skipped {Show(spot)}: no nearer than {distance:0.0} m{(spots[pick].Must ? ", crosswalk" : "")}"));
            spots.RemoveRange(0, pick + 1);
            nearest = double.PositiveInfinity;
        }
    }
}
