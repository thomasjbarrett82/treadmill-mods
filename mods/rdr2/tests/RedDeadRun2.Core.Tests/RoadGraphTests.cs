using System;
using System.Collections.Generic;
using System.Linq;
using RedDeadRun2.Core;
using Xunit;

public class RoadGraphTests
{
    /// Points along lines, as the game gives them: without links.
    sealed class Points : IRoadPoints
    {
        public readonly List<RoadNode> All = new();

        public Points Road(double x1, double y1, double x2, double y2, double gap = 20, double z = 0)
        {
            double length = Math.Sqrt((x2 - x1) * (x2 - x1) + (y2 - y1) * (y2 - y1));
            int parts = (int)Math.Round(length / gap);
            for (int i = 0; i <= parts; i++)
            {
                double x = x1 + (x2 - x1) * i / parts, y = y1 + (y2 - y1) * i / parts;
                if (!All.Any(n => Math.Abs(n.X - x) < 0.1 && Math.Abs(n.Y - y) < 0.1 && n.Z == z)) All.Add(new RoadNode(All.Count + 1, (float)x, (float)y, (float)z));
            }
            return this;
        }

        public IEnumerable<RoadNode> Near(double x, double y, double? z) =>
            All.OrderBy(n => (n.X - x) * (n.X - x) + (n.Y - y) * (n.Y - y) + (z == null ? 0 : (n.Z - z.Value) * (n.Z - z.Value)));

        public RoadNode At(double x, double y, double z = 0) => All.Single(n => Math.Abs(n.X - x) < 0.1 && Math.Abs(n.Y - y) < 0.1 && n.Z == z);
    }

    static List<RoadNode>? Search(RoadGraph graph, RoadNode from, RoadNode to)
    {
        var search = new RoadSearch(graph, from, to);
        while (!search.Done) search.Run(100);
        return search.Result;
    }

    [Fact]
    public void Links_a_road_in_order_and_joins_a_crossing()
    {
        var points = new Points().Road(-200, 0, 200, 0).Road(0, -200, 0, 200);
        var graph = new RoadGraph(points);
        Assert.Equal(new[] { 80f, 120f }, graph.Neighbours(points.At(100, 0)).Select(n => n.X).OrderBy(x => x));
        Assert.Equal(4, graph.Neighbours(points.At(0, 0)).Count());
        Assert.Single(graph.Neighbours(points.At(200, 0)));
        var way = Search(graph, points.At(-200, 0), points.At(0, 200))!;
        Assert.Equal(21, way.Count);
        Assert.Contains(points.At(0, 0), way);
    }

    [Fact]
    public void Links_go_both_ways_and_connect_everything_within_reach()
    {
        var random = new Random(3);
        for (int round = 0; round < 20; round++)
        {
            var points = new Points();
            // Fewer within reach of each other than the 16 that the graph looks at.
            for (int i = 0; i < 45; i++) points.All.Add(new RoadNode(i + 1, random.Next(400), random.Next(400), random.Next(25)));
            Assert.All(points.All, a => Assert.True(points.All.Count(b => a.DistanceTo(b) <= RoadGraph.LongestLink) <= 17));
            var graph = new RoadGraph(points);
            foreach (var a in points.All)
                foreach (var b in graph.Neighbours(a)) Assert.Contains(a, graph.Neighbours(b));

            // The same islands as with every link that is short enough.
            HashSet<int> Reached(Func<RoadNode, IEnumerable<RoadNode>> next)
            {
                var seen = new HashSet<int> { 1 };
                var queue = new Queue<RoadNode>(new[] { points.All[0] });
                while (queue.Count > 0) foreach (var n in next(queue.Dequeue())) if (seen.Add(n.Id)) queue.Enqueue(n);
                return seen;
            }
            Assert.True(Reached(graph.Neighbours).SetEquals(Reached(a => points.All.Where(b => RoadGraph.CanLink(a, b)))));
        }
    }

    [Fact]
    public void Does_not_link_across_a_wide_gap_or_to_a_bridge_overhead()
    {
        var points = new Points().Road(0, 0, 200, 0).Road(300, 0, 500, 0).Road(100, -100, 100, 100, z: 30);
        var graph = new RoadGraph(points);
        Assert.Null(Search(graph, points.At(0, 0), points.At(500, 0)));
        Assert.Equal(new[] { 80f, 120f }, graph.Neighbours(points.At(100, 0)).Select(n => n.X).OrderBy(x => x));
    }

    [Fact]
    public void Goes_in_stages_when_the_destination_is_not_loaded()
    {
        var points = new Points().Road(0, 0, 1500, 0);
        var graph = new RoadGraph(points);
        var start = points.At(0, 0);
        Assert.Equal((points.At(1400, 0), false), graph.Goal(start, 1400, 30, 0)!.Value);
        // 5 km away: the furthest stage near the loaded roads.
        Assert.Equal((points.At(1200, 0), true), graph.Goal(start, 5000, 0, null)!.Value);
        // From the end of the loaded roads nothing leads nearer.
        Assert.Null(graph.Goal(points.At(1500, 0), 5000, 0, null));
        Assert.Null(new RoadGraph(new Points()).Goal(start, 5000, 0, null));
    }

    [Fact]
    public void Wanders_along_the_inferred_road()
    {
        var points = new Points().Road(0, 0, 1000, 0).Road(500, 0, 500, 400);
        var nodes = new List<RoadNode> { points.At(100, 0) };
        new RoadWanderer(new RoadGraph(points)).Extend(nodes, 300, 1, 0);
        Assert.Equal(Enumerable.Range(0, nodes.Count).Select(i => 100f + 20 * i), nodes.Select(n => n.X));
    }
}
