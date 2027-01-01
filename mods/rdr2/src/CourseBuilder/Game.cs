namespace CourseBuilder;

public static class TheGame
{
    /// folder: instead of the mod's in Documents. The builder does not need the game itself.
    public static Game Open(string? folder, string? place) => new Frontier(
        folder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Rockstar Games", "Red Dead Redemption 2", "RedDeadRun2"));
}

public sealed class Frontier(string folder) : Game
{
    public override string Title => "Red Dead Run 2 course builder";
    public override string WorldId => "frontier";
    public override string WorldName => "The five states";
    public override string Courses => Path.Combine(folder, "Courses");
    public override string SettingsFile => Path.Combine(folder, "RedDeadRun2Config.ini");

    /// The map that comes with the mod. deploy.ps1 puts it there.
    public const string ShippedRoads = "roads.default.txt";

    string Saved => Path.Combine(folder, RoadBook.FileName);
    string Default => Path.Combine(folder, ShippedRoads);
    /// One saved in the game goes first, as a mod or an update may have changed the roads there.
    string Roads => File.Exists(Saved) ? Saved : Default;

    public override string? Missing => File.Exists(Roads) ? null : $"""
        There is no map. Run the mod's deploy.ps1 again, which installs one. Or save it in the game:

          1. Start Red Dead Redemption 2 and load your game.
          2. In the mod's menu, choose Options, Advanced, "Save the map for the course builder".
          3. When the game says that it is saved, some minutes later, start this again.

        That makes the file {Saved}
        """;

    public override World Load()
    {
        var points = new RoadPoints(RoadBook.Read(Roads).Select(r => r.Node));
        // The mod works the links out in the same way.
        var graph = new RoadGraph(points);
        var streets = new Streets(points.All, graph.Neighbours);
        return new()
        {
            Streets = streets, Picture = new(streets), Reach = 7168, Tiles = 56, Signs = [.. SignsOf(Place.All)],
            // As far as RoadGraph.Goal looks for one.
            Nearest = (x, y, z) => points.Near(x, y, z).FirstOrDefault() is { } n && new Vec(x, y, 0).Flat(Vec.Of(n)) <= 250 ? n : null,
        };
    }

    public override double Mps(double beltMph, IniFile settings)
    {
        var pace = new PaceSelector { Curve = SpeedCurve.Parse(settings.Text("SPEEDS.Curve", "")) ?? SpeedCurve.Guess };
        pace.Update(beltMph);
        return pace.GameMps;
    }
}

/// The saved points, found by place as the game does it.
public sealed class RoadPoints : IRoadPoints
{
    const double Cell = 200;
    readonly Dictionary<(int, int), List<RoadNode>> grid = [];

    public RoadPoints(IEnumerable<RoadNode> nodes)
    {
        All = [.. nodes];
        foreach (var n in All) (grid.TryGetValue((Of(n.X), Of(n.Y)), out var cell) ? cell : grid[(Of(n.X), Of(n.Y))] = []).Add(n);
    }

    public IReadOnlyCollection<RoadNode> All { get; }

    /// All of those within the nearest cells, or the nearest of all if there are none.
    public IEnumerable<RoadNode> Near(double x, double y, double? z)
    {
        double Squared(RoadNode n) => (n.X - x) * (n.X - x) + (n.Y - y) * (n.Y - y) + (z is { } h ? (n.Z - h) * (n.Z - h) : 0);
        var near = new List<RoadNode>();
        for (int cx = Of(x) - 1; cx <= Of(x) + 1; cx++)
            for (int cy = Of(y) - 1; cy <= Of(y) + 1; cy++) near.AddRange(grid.GetValueOrDefault((cx, cy)) ?? []);
        return near.Count > 0 ? near.OrderBy(Squared) : All.OrderBy(Squared).Take(1);
    }

    static int Of(double v) => (int)Math.Floor(v / Cell);
}
