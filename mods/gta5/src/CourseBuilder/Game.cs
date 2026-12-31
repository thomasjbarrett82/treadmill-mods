namespace CourseBuilder;

public static class TheGame
{
    /// folder: instead of the game's in Documents. The builder does not need the game itself.
    public static Game Open(string? folder, string? place) => new LosSantos(
        folder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Rockstar Games", "GTAV Enhanced"));
}

/// folder: as ModSettings.GameFolder.
public sealed class LosSantos(string folder) : Game
{
    public override string Title => "GTRunV course builder";
    public override string WorldId => "san_andreas";
    public override string WorldName => "Los Santos and Blaine County";
    public override string Courses => Path.Combine(folder, "ModSettings", "GTRunV", "Courses");
    // As in ModSettings.AllCourseFolders.
    public override IEnumerable<string> OtherCourses => [Path.Combine(folder, "ModSettings"), Path.Combine(Path.GetDirectoryName(Path.GetFullPath(folder))!, "GTA V", "ModSettings")];
    public override string SettingsFile => Path.Combine(folder, "ModSettings", "GTRunVConfig.ini");
    /// The courses of GTBikeV are only numbered. The builder's own are never called that.
    public override bool Shipped(string file) => int.TryParse(Path.GetFileNameWithoutExtension(file), out _);

    /// The map that comes with the mod. deploy.ps1 puts it there.
    public const string ShippedRoads = "roads.default.txt";

    string Saved => Path.Combine(folder, "GTRunV", RoadBook.FileName);
    string Default => Path.Combine(folder, "GTRunV", ShippedRoads);
    /// One saved in the game goes first, as a mod or an update may have changed the roads there.
    string Roads => File.Exists(Saved) ? Saved : Default;

    public override string? Missing => File.Exists(Roads) ? null : $"""
        There is no map. Run the mod's deploy.ps1 again, which installs one. Or save it in the game:

          1. Start GTA V and load your game.
          2. In the mod's menu, choose Options, Advanced, "Save the map for the course builder".
          3. When the game says that it is saved, start this again.

        That makes the file {Saved}
        """;

    public override World Load()
    {
        var roads = RoadBook.Read(Roads);
        var known = roads.ToDictionary(r => r.Node.Id);
        var streets = new Streets([.. roads.Select(r => r.Node)], n => known[n.Id].Links.Where(known.ContainsKey).Select(id => known[id].Node));
        // Those that Wander goes to.
        var more = CourseLibrary.Load([Courses]).Destinations.Select(d => new Sign(d.Name.Trim(), Vec.Of(d)));
        return new()
        {
            Streets = streets, Picture = new(streets), Reach = 8192, Tiles = 64, Signs = [.. SignsOf(Place.All).Concat(more).DistinctBy(s => s.Name)],
            Nearest = (x, y, z) => Closest(streets.Nodes, x, y, z),
        };
    }

    /// As far as the mod looks for one.
    static RoadNode? Closest(IEnumerable<RoadNode> nodes, double x, double y, double? z)
    {
        double Squared(RoadNode n) => (n.X - x) * (n.X - x) + (n.Y - y) * (n.Y - y) + (z is { } h ? (n.Z - h) * (n.Z - h) : 0);
        return nodes.MinBy(Squared) is { } nearest && Squared(nearest) < 600 * 600 ? nearest : null;
    }

    public override double Mps(double beltMph, IniFile settings)
    {
        var pace = new PaceSelector();
        pace.Update(beltMph);
        return pace.GameMps;
    }
}
