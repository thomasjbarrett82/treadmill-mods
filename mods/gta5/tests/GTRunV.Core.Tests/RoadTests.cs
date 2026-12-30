using System;
using System.Collections.Generic;
using System.Linq;
using GTRunV.Core;
using Xunit;

public class RoadTests
{
    sealed class Map : IRoadMap
    {
        readonly Dictionary<int, RoadNode> nodes = new();
        readonly Dictionary<int, List<int>> links = new();

        public RoadNode Add(int id, float x, float y, double cost = 1)
        {
            links[id] = new List<int>();
            return nodes[id] = new RoadNode(id, x, y, 0, cost);
        }

        public void Link(params int[] ids)
        {
            for (int i = 1; i < ids.Length; i++) { links[ids[i - 1]].Add(ids[i]); links[ids[i]].Add(ids[i - 1]); }
        }

        public RoadNode this[int id] => nodes[id];
        public IEnumerable<RoadNode> Neighbours(RoadNode n) => links[n.Id].Select(id => nodes[id]);
    }

    static int[]? Search(Map map, int from, int to, int slice = 1)
    {
        var search = new RoadSearch(map, map[from], map[to]);
        for (int i = 0; i < 100000 && !search.Done; i++) search.Run(slice);
        Assert.True(search.Done);
        return search.Result?.Select(n => n.Id).ToArray();
    }

    [Fact]
    public void Finds_the_shortest_road_and_avoids_highways()
    {
        var map = new Map();
        map.Add(1, 0, 0); map.Add(2, 100, 0, 4); map.Add(3, 200, 0);
        map.Add(4, 0, 80); map.Add(5, 200, 80); map.Add(9, 500, 500);
        map.Link(1, 2, 3); map.Link(1, 4, 5, 3);
        Assert.Equal(new[] { 1, 4, 5, 3 }, Search(map, 1, 3)); // 360 m beats 200 m of highway
        Assert.Equal(new[] { 1, 2 }, Search(map, 1, 2));
        Assert.Null(Search(map, 1, 9));
        Assert.Equal(new[] { 1 }, Search(map, 1, 1));
    }

    [Fact]
    public void Search_matches_brute_force_on_random_maps()
    {
        var random = new Random(3);
        for (int round = 0; round < 30; round++)
        {
            var map = new Map();
            const int n = 40;
            for (int i = 0; i < n; i++) map.Add(i, random.Next(1000), random.Next(1000), random.Next(4) == 0 ? 4 : 1);
            var cost = new double[n, n];
            for (int i = 0; i < n; i++) for (int j = 0; j < n; j++) cost[i, j] = i == j ? 0 : double.PositiveInfinity;
            double Length(int a, int b) => map[a].DistanceTo(map[b]) * Math.Max(map[a].Cost, map[b].Cost);
            for (int k = 0; k < 70; k++)
            {
                int a = random.Next(n), b = random.Next(n);
                if (a == b) continue;
                map.Link(a, b);
                cost[a, b] = cost[b, a] = Length(a, b);
            }
            for (int k = 0; k < n; k++) for (int i = 0; i < n; i++) for (int j = 0; j < n; j++)
                cost[i, j] = Math.Min(cost[i, j], cost[i, k] + cost[k, j]);
            var path = Search(map, 0, 1, 7);
            double found = path == null ? double.PositiveInfinity : path.Zip(path.Skip(1), Length).Sum();
            Assert.Equal(cost[0, 1], found, 6);
        }
    }

    [Fact]
    public void Route_measures_progress_and_looks_ahead()
    {
        var map = new Map();
        var route = new RoadRoute(new List<RoadNode> { map.Add(1, 0, 0), map.Add(2, 50, 0), map.Add(3, 50, 50) });
        route.Update(20, 3);
        Assert.Equal((20, 3, 80), (route.Progress, route.OffRoute, route.Remaining));
        var p = route.PointAt(route.Progress + 40);
        Assert.Equal((50, 10, 0, 1), (p.X, p.Y, p.DirX, p.DirY));
        for (int x = 20; x <= 50; x += 5) route.Update(x, 0);
        route.Update(52, 30);
        Assert.Equal(80, route.Progress, 3);
        Assert.Equal(50, route.PointAt(1000).Y, 3);
        route.Update(500, 500);
        Assert.True(route.OffRoute > 400);
    }

    [Fact]
    public void Route_that_returns_the_same_way_is_not_cut_short()
    {
        var map = new Map();
        var a = map.Add(1, 0, 0); var b = map.Add(2, 200, 0);
        var route = new RoadRoute(new List<RoadNode> { a, b, a });
        for (int x = 0; x <= 200; x += 2) { route.Update(x, 0); Assert.Equal(x, route.Progress, 3); }
        for (int x = 198; x >= 0; x -= 2) route.Update(x, 0);
        Assert.Equal(400, route.Progress, 3);
    }

    [Fact]
    public void Wandering_goes_straight_on_and_turns_back_at_a_dead_end()
    {
        var map = new Map();
        // A straight road 1-2-3-4 with a side road at 3, and a dead end at 4.
        map.Add(1, 0, 0); map.Add(2, 100, 0); map.Add(3, 200, 0); map.Add(4, 300, 0); map.Add(5, 200, 100);
        map.Link(1, 2, 3, 4); map.Link(3, 5);
        var nodes = new List<RoadNode> { map[2] };
        new RoadWanderer(map).Extend(nodes, 500, 1, 0.1);
        Assert.Equal(new[] { 2, 3, 4, 3, 5, 3 }, nodes.Select(n => n.Id)); // back at 3, takes the new road
        var alone = new List<RoadNode> { map.Add(9, 0, 0) };
        new RoadWanderer(map).Extend(alone, 500, 1, 0);
        Assert.Single(alone);
    }

    sealed class Chain : IRoadMap
    {
        public readonly RoadNode[] Nodes = Enumerable.Range(0, 100).Select(i => new RoadNode(i, i * 10, 0, 0)).ToArray();
        /// 0 to 59 is one road in a ring, and the rest another.
        public IEnumerable<RoadNode> Neighbours(RoadNode n) => n.Id < 60 ? new[] { Nodes[(n.Id + 1) % 60], Nodes[(n.Id + 59) % 60] } : n.Id < 99 ? new[] { Nodes[n.Id + 1] } : new RoadNode[0];
    }

    [Fact]
    public void A_survey_finds_every_road_in_slices()
    {
        var map = new Chain();
        var survey = new RoadSurvey(map, new[] { map.Nodes[5], map.Nodes[5] });
        survey.Run(10);
        Assert.False(survey.Done);
        while (!survey.Done) survey.Run(7);
        Assert.Equal(Enumerable.Range(0, 60), survey.Found.Select(f => f.Node.Id).OrderBy(i => i));
        Assert.Equal(new[] { 0, 58 }, survey.Found.Single(f => f.Node.Id == 59).Links.OrderBy(i => i));
        survey = new RoadSurvey(map, new[] { map.Nodes[0], map.Nodes[60] });
        while (!survey.Done) survey.Run(7);
        Assert.Equal(100, survey.Found.Count);
    }

    [Fact]
    public void The_road_map_is_saved_whole_or_refused()
    {
        string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString(), "roads.txt");
        var a = new RoadNode(-5, 1.25f, -2000.5f, 3, 4, 5.4);
        RoadBook.Write(path, new[] { (a, (IReadOnlyList<int>)new[] { 7, -9 }), (new RoadNode(7, 0, 0, 0), new int[0]) });
        var read = RoadBook.Read(path);
        Assert.Equal((2, -5, 1.25f, -2000.5f, 4.0, 5.4), (read.Count, read[0].Node.Id, read[0].Node.X, read[0].Node.Y, read[0].Node.Cost, read[0].Node.HalfWidth));
        Assert.Equal(new[] { 7, -9 }, read[0].Links);
        string text = System.IO.File.ReadAllText(path);
        foreach (string bad in new[] { "", "roads 2 0\n", text.Substring(0, text.IndexOf("\n7") + 1), text.Replace("-2000.5", "x"), "roads 1 1\n5 1\n" })
        {
            System.IO.File.WriteAllText(path, bad);
            Assert.Throws<System.IO.InvalidDataException>(() => RoadBook.Read(path));
        }
        System.IO.Directory.Delete(System.IO.Path.GetDirectoryName(path)!, true);
    }
}
