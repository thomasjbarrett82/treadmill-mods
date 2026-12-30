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
    public void Uses_the_measured_speeds()
    {
        var game = TheGame.Open(null, null);
        Assert.InRange(game.Mps(3, IniFile.Parse("")) * PaceSelector.MphPerMps, 2.9, 3.1);
        Assert.NotEqual(game.Mps(9, IniFile.Parse("")), game.Mps(9, IniFile.Parse("[SPEEDS]\nSprintMph=4\nJogMph=3")));
    }
}
