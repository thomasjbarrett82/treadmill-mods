namespace CourseBuilder.Tests;

public class FrontierTests
{
    [Fact]
    public void Asks_for_the_map_and_then_works_out_the_roads()
    {
        using var folder = new TempFolder();
        var game = TheGame.Open(folder.Path, null);
        Assert.Contains("Save the map for the course builder", game.Missing);
        // A road with a side road, as points without links.
        var nodes = Enumerable.Range(0, 20).Select(i => new RoadNode(i, i * 40, 0, 50, 1, 3)).Concat(Enumerable.Range(1, 9).Select(i => new RoadNode(100 + i, 400, i * 40, 50, 1, 2)));
        RoadBook.Write(folder["roads.txt"], [.. nodes.Select(n => (n, (IReadOnlyList<int>)[]))]);
        Assert.Null(game.Missing);
        var world = game.Load();
        Assert.Equal(28, world.Streets.Lines.Count);
        var leg = Leg.Find(world, new(0, 0, 50), new(400, 360, 50), true);
        Assert.Equal("", leg.Warning);
        Assert.InRange(leg.Metres, 700, 761);
        Assert.Null(world.Nearest(5000, 5000, null));
    }

    [Fact]
    public void Uses_the_map_that_comes_with_the_mod_until_one_is_saved()
    {
        using var folder = new TempFolder();
        var game = TheGame.Open(folder.Path, null);
        File.Copy(Path.Combine(AppContext.BaseDirectory, Frontier.ShippedRoads), folder["roads.default.txt"]);
        Assert.Null(game.Missing);
        var world = game.Load();
        Assert.True(world.Streets.Nodes.Count() > 45000);
        // The game has no road within 250 m of this one, up in the snow.
        Assert.Equal(["Adler Ranch"], Place.All.Where(p => world.Nearest(p.At.X, p.At.Y, p.At.Z) == null).Select(p => p.Name));

        // There is a way along the roads through all of the mod's courses.
        var courses = CourseLibrary.Load([Path.Combine(AppContext.BaseDirectory, "ShippedCourses")]).Courses;
        Assert.Equal(10, courses.Count);
        foreach (var course in courses)
        {
            var from = Vec.Of(course.StartPoint);
            foreach (var next in course.WayPointList)
            {
                var leg = Leg.Find(world, from, Vec.Of(next), true);
                Assert.True(leg.Warning == "", $"{course.Name}: {leg.Warning}");
                from = Vec.Of(next);
            }
        }

        RoadBook.Write(folder["roads.txt"], [(new RoadNode(1, 0, 0, 0, 1, 5), [])]);
        Assert.Single(game.Load().Streets.Nodes);
    }

    [Fact]
    public void Uses_the_measured_speeds()
    {
        var game = TheGame.Open(null, null);
        Assert.InRange(game.Mps(3, IniFile.Parse("")) * PaceSelector.MphPerMps, 2.9, 3.1);
        Assert.NotEqual(game.Mps(9, IniFile.Parse("")), game.Mps(9, IniFile.Parse("[SPEEDS]\nCurve=1:3 2:6 3:9")));
    }
}
