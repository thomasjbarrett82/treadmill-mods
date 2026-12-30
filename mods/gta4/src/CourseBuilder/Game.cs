namespace CourseBuilder;

public static class TheGame
{
    /// folder: instead of the mod's in Documents.
    public static Game Open(string? folder, string? place) => new LibertyCity(
        folder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Rockstar Games", "GTA IV", "GTRunIV"),
        place ?? Environment.GetEnvironmentVariable("GTAIV_DIR") ?? @"C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto IV\GTAIV");
}

public sealed class LibertyCity(string folder, string place) : Game
{
    public override string Title => "GTRunIV course builder";
    public override string WorldId => "liberty_city";
    public override string WorldName => "Liberty City";
    public override string Courses => Path.Combine(folder, "Courses");
    public override string SettingsFile => Path.Combine(folder, "GTRunIVConfig.ini");

    string Roads => Path.Combine(place, @"pc\data\cdimages\paths.img");

    public override string? Missing => File.Exists(Roads) ? null
        : $"GTA IV was not found in {place}. Start this with --game \"<the folder with GTAIV.exe>\", or set GTAIV_DIR.";

    public override World Load()
    {
        var roads = RoadFile.Load(Roads);
        var streets = new Streets([.. roads.Roads], roads.Neighbours);
        // The corners that Wander goes to, which have the names of streets.
        var corners = CourseLibrary.Load([Courses]).Destinations.Select(d => new Sign(d.Name, Vec.Of(d)));
        return new()
        {
            Streets = streets, Reach = 3000, Tiles = 24, Nearest = roads.Nearest, Signs = [.. SignsOf(Place.All).Concat(corners).DistinctBy(s => s.Name)],
            Picture = new(streets, City.Read(place), roads.Crosswalks.Select(c => (Vec.Of(c.A), Vec.Of(c.B))), water: true),
        };
    }

    public override double Mps(double beltMph, IniFile settings)
    {
        var pace = new PaceSelector();
        pace.WalkMph = settings.Number("SPEEDS.WalkMph", pace.WalkMph, 1, 10);
        pace.JogMph = settings.Number("SPEEDS.JogMph", pace.JogMph, 2, 20);
        pace.SprintMph = settings.Number("SPEEDS.SprintMph", pace.SprintMph, 3, 30);
        pace.Update(beltMph);
        return pace.GameMps;
    }
}
