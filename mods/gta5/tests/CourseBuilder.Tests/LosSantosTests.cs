namespace CourseBuilder.Tests;

public class LosSantosTests
{
    [Fact]
    public void Asks_for_the_map_and_then_reads_it()
    {
        using var folder = new TempFolder();
        var game = TheGame.Open(folder.Path, null);
        Assert.Contains("Save the map for the course builder", game.Missing);
        // A made-up road along the first course's start, as the mod saves it.
        var nodes = Enumerable.Range(0, 20).Select(i => new RoadNode(i, i * 50, 100, 30, 1, 5)).ToList();
        RoadBook.Write(folder[@"GTRunV\roads.txt"], [.. nodes.Select(n => (n, (IReadOnlyList<int>)[.. new[] { n.Id - 1, n.Id + 1 }.Where(o => o is >= 0 and <= 20)]))]);
        Assert.Null(game.Missing);
        var world = game.Load();
        Assert.Equal(19, world.Streets.Lines.Count); // the link to a point that is not there does not count
        Assert.Equal((3, null), (world.Nearest(160, 90, 30)?.Id, world.Nearest(5000, 5000, null)?.Id));
        Assert.Equal("", Leg.Find(world, new(0, 100, 30), new(900, 100, 30), true).Warning);
        Assert.Contains(world.Signs, s => s.Name == Place.All.First().Name);
    }

    [Fact]
    public void Uses_the_map_that_comes_with_the_mod_until_one_is_saved()
    {
        using var folder = new TempFolder();
        var game = TheGame.Open(folder.Path, null);
        Directory.CreateDirectory(folder["GTRunV"]);
        File.Copy(Path.Combine(AppContext.BaseDirectory, LosSantos.ShippedRoads), folder[@"GTRunV\roads.default.txt"]);
        Assert.Null(game.Missing);
        var world = game.Load();
        Assert.True(world.Streets.Nodes.Count() > 50000);
        // Every place is near a road of it.
        Assert.All(Place.All, p => Assert.NotNull(world.Nearest(p.At.X, p.At.Y, p.At.Z)));

        RoadBook.Write(folder[@"GTRunV\roads.txt"], [(new RoadNode(1, 0, 0, 0, 1, 5), [])]);
        Assert.Single(game.Load().Streets.Nodes);
    }

    [Fact]
    public void Knows_which_courses_came_with_the_mod()
    {
        var game = TheGame.Open(null, null);
        Assert.True(game.Shipped("12.json") && !game.Shipped("course_12.json"));
        Assert.InRange(game.Mps(3, IniFile.Parse("")) * PaceSelector.MphPerMps, 2.9, 3.1);
    }
}
