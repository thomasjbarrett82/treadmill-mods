namespace CourseBuilder;

/// A position in the game, in metres: x east, y north, z up.
public readonly record struct Vec(double X, double Y, double Z)
{
    public double Flat(Vec o) => Math.Sqrt((X - o.X) * (X - o.X) + (Y - o.Y) * (Y - o.Y));
    public static Vec Between(Vec a, Vec b, double t) => new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t);
    public static Vec Of(Point p) => new(p.X, p.Y, p.Z);
    public static Vec Of(RoadNode n) => new(n.X, n.Y, n.Z);
}

/// Somewhere with a name on the map.
public sealed record Sign(string Name, Vec At);

/// The game's map, once it has been read. It is a square around 0, 0, in so many tiles a side. May be used from several threads.
public sealed class World
{
    public required Streets Streets { get; init; }
    public required Picture Picture { get; init; }
    public required IReadOnlyList<Sign> Signs { get; init; }
    /// From the middle to the edge, in metres.
    public required double Reach { get; init; }
    public required int Tiles { get; init; }
    /// The nearest point of the roads, as the mod finds it. Without a height, the nearest on the map.
    public required Func<double, double, double?, RoadNode?> Nearest { get; init; }
}

/// What differs between the games. Each mod's Game.cs has one, and TheGame.Open.
public abstract class Game
{
    public abstract string Title { get; }
    /// Of the map, as in the courses that the page gets.
    public abstract string WorldId { get; }
    public abstract string WorldName { get; }
    /// The folder that new courses go to.
    public abstract string Courses { get; }
    /// Other folders whose courses the mod reads too.
    public virtual IEnumerable<string> OtherCourses => [];
    public abstract string SettingsFile { get; }
    /// Whether a file came with the mod although courses.json does not say so.
    public virtual bool Shipped(string file) => false;
    /// Why the map cannot be read, with what to do about it, or null.
    public abstract string? Missing { get; }
    /// Takes some seconds.
    public abstract World Load();
    /// The character's speed in metres per second.
    public abstract double Mps(double beltMph, IniFile settings);

    protected static IEnumerable<Sign> SignsOf(IEnumerable<Place> places) => places.Select(p => new Sign(p.Name, Vec.Of(p.At)));
}

/// What the user has set in the mod. Only read here.
public sealed class Settings
{
    enum Walk { Roads, Sidewalks, Direct }

    readonly Game game;
    public IniFile Ini { get; }

    public Settings(Game game)
    {
        this.game = game;
        string text = "";
        try { text = File.ReadAllText(game.SettingsFile); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        Ini = IniFile.Parse(text);
    }

    public bool Imperial => Ini.Choice("MAIN.Units", Units.Imperial) == Units.Imperial;
    public bool Direct => Ini.Choice("MAIN.WalkOn", Walk.Roads) == Walk.Direct;
    public IEnumerable<string> OtherCourses => game.OtherCourses.Concat(Ini.Text("COURSES.Folders", "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
}
