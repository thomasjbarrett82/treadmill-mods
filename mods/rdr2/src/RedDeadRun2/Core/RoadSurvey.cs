using System;
using System.Collections.Generic;
using System.Linq;

namespace RedDeadRun2.Core;

/// Finds the road points of the whole map: looks all over each square of it, and follows what it finds. Following alone misses the roads that do
/// not come near another. The game keeps only the roads of an area in memory, so this goes through the
/// map in squares, a slice at a time so that the game does not freeze.
public sealed class RoadSurvey
{
    /// Asks for the roads of an area. Called again until it returns true, and while they are needed.
    public delegate bool Request(float x1, float y1, float x2, float y2);

    public const float Side = 256; // metres
    const float Around = 400;
    const double LoadSeconds = 5;
    /// The game once said that roads were in memory and then gave none for some neighbouring blocks. So it must say so for this long.
    const double SettleSeconds = 0.1;
    const int Probes = 4; // of a square, each way: one every 64 m
    /// More than RoadGraph looks at, so that it finds the same links.
    const int Near = 24;

    readonly IRoadPoints points;
    readonly Request request;
    readonly Dictionary<int, RoadNode> found = new();
    readonly Dictionary<(int X, int Y), Queue<RoadNode?>> open = new(); // null = all over the square, to begin with
    (int X, int Y)? square;
    double since;
    double? thereSince;
    bool loaded, paused;

    /// Goes through the squares from one corner to the other. Those outside are added if roads lead there.
    public RoadSurvey(IRoadPoints points, Request request, float x1, float y1, float x2, float y2)
    {
        (this.points, this.request) = (points, request);
        var (from, to) = (Square(x1, y1), Square(x2, y2));
        for (int x = from.Item1; x <= to.Item1; x++)
            for (int y = from.Item2; y <= to.Item2; y++) Open((x, y)).Enqueue(null);
    }

    /// The squares whose roads the game never said were in memory, so that some may be missing.
    public IReadOnlyCollection<(int X, int Y)> NeverLoaded => neverLoaded;
    readonly HashSet<(int X, int Y)> neverLoaded = new();

    public bool Done => square == null && open.Count == 0;
    public int SquaresLeft => open.Count;
    public IReadOnlyCollection<RoadNode> Found => found.Values;

    /// Call instead of Tick while something else asks for roads: this area's may then be gone from memory.
    public void Pause() => paused = true;

    /// Call every frame. now: in seconds. more: whether there is time for another step.
    public void Tick(double now, Func<bool> more)
    {
        if (Done) return;
        if (square == null || !open.ContainsKey(square.Value))
        {
            // The nearest one, as most of its roads are in memory already.
            var last = square ?? open.Keys.First();
            square = open.Count == 0 ? null : open.Keys.OrderBy(s => Math.Abs(s.X - last.X) + Math.Abs(s.Y - last.Y)).First();
            (since, thereSince, loaded) = (now, null, false);
            if (square == null) return;
        }
        if (paused) (since, thereSince, loaded, paused) = (now, null, false, false);
        var (x, y) = square.Value;
        // Asked for in every frame, so that they stay loaded.
        bool there = request(x * Side - Around, y * Side - Around, (x + 1) * Side + Around, (y + 1) * Side + Around);
        if (!loaded && !there && now - since > LoadSeconds) neverLoaded.Add(square.Value);
        else if (there) neverLoaded.Remove(square.Value);
        thereSince = there ? thereSince ?? now : null;
        loaded |= now - thereSince >= SettleSeconds || now - since > LoadSeconds;
        if (!loaded) return;
        var todo = open[square.Value];
        while (todo.Count > 0 && more())
        {
            var node = todo.Dequeue();
            var near = node == null ? Enumerable.Range(0, Probes * Probes).SelectMany(i =>
                points.Near((x + (i % Probes + 0.5f) / Probes) * Side, (y + (i / Probes + 0.5f) / Probes) * Side, null).Take(Near)) : points.Near(node.X, node.Y, node.Z).Take(Near);
            foreach (var next in near)
            {
                if (found.ContainsKey(next.Id)) continue;
                found[next.Id] = next;
                Open(Square(next.X, next.Y)).Enqueue(next);
            }
        }
        if (todo.Count == 0) open.Remove(square.Value);
        if (open.Count == 0) square = null;
    }

    Queue<RoadNode?> Open((int, int) at) => open.TryGetValue(at, out var queue) ? queue : open[at] = new Queue<RoadNode?>();
    static (int, int) Square(float x, float y) => ((int)Math.Floor(x / Side), (int)Math.Floor(y / Side));
}
