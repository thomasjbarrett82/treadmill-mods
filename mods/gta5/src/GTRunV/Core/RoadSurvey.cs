using System.Collections.Generic;
using System.Linq;

namespace GTRunV.Core;

/// Finds every road that can be reached from some places, a slice at a time so that the game does not freeze.
public sealed class RoadSurvey
{
    readonly IRoadMap map;
    readonly Queue<RoadNode> open = new();
    readonly HashSet<int> seen = new();
    readonly List<(RoadNode Node, IReadOnlyList<int> Links)> found = new();

    public RoadSurvey(IRoadMap map, IEnumerable<RoadNode> from)
    {
        this.map = map;
        foreach (var node in from) Add(node);
    }

    public bool Done => open.Count == 0;
    public IReadOnlyCollection<(RoadNode Node, IReadOnlyList<int> Links)> Found => found;

    public void Run(int steps)
    {
        while (steps-- > 0 && open.Count > 0)
        {
            var node = open.Dequeue();
            var next = map.Neighbours(node).ToList();
            found.Add((node, next.Select(n => n.Id).Distinct().ToList()));
            next.ForEach(Add);
        }
    }

    void Add(RoadNode node)
    {
        if (seen.Add(node.Id)) open.Enqueue(node);
    }
}
