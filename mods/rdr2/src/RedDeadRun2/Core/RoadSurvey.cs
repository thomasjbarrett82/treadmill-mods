using System;
using System.Collections.Generic;
using System.Linq;

namespace RedDeadRun2.Core;

/// Finds every road point that hangs together with some places. The game keeps only the roads of an area in memory, so this goes through the
/// map in squares, a slice at a time so that the game does not freeze.
public sealed class RoadSurvey
{
    /// Asks for the roads of an area. Called again until it returns true, and while they are needed.
    public delegate bool Request(float x1, float y1, float x2, float y2);

    const float Side = 256, Around = 400; // metres
    const double LoadSeconds = 5;
    /// More than RoadGraph looks at, so that it finds the same links.
    const int Near = 24;

    readonly IRoadPoints points;
    readonly Request request;
    readonly Dictionary<int, RoadNode> found = new();
    readonly Dictionary<(int X, int Y), Queue<RoadNode?>> open = new(); // null = the middle of the square, to begin with
    (int X, int Y)? square;
    double since;
    bool loaded, paused;

    public RoadSurvey(IRoadPoints points, Request request, IEnumerable<Point> from)
    {
        (this.points, this.request) = (points, request);
        foreach (var p in from) Open(Square(p.X, p.Y)).Enqueue(null);
    }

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
            (since, loaded) = (now, false);
            if (square == null) return;
        }
        if (paused) (since, loaded, paused) = (now, false, false);
        var (x, y) = square.Value;
        // Asked for in every frame, so that they stay loaded.
        bool there = request(x * Side - Around, y * Side - Around, (x + 1) * Side + Around, (y + 1) * Side + Around);
        loaded |= there || now - since > LoadSeconds;
        if (!loaded) return;
        var todo = open[square.Value];
        while (todo.Count > 0 && more())
        {
            var node = todo.Dequeue();
            var near = node == null ? points.Near((x + 0.5f) * Side, (y + 0.5f) * Side, null) : points.Near(node.X, node.Y, node.Z);
            foreach (var next in near.Take(Near))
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
