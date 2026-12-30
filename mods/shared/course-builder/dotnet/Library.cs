using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.VisualBasic.FileIO;

namespace CourseBuilder;

public sealed record Stop(Vec At, bool Routed = true, double Range = 20);

/// A course as the page edits it.
public sealed record Draft(string Name, string Description, Vec Start, List<Stop> Points)
{
    public static Draft Of(Course c) => new(c.Name, c.Description, Vec.Of(c.StartPoint), [.. c.WayPointList.Select(w => new Stop(Vec.Of(w), w.Routed, w.Range))]);

    /// What is wrong with it, for the user, or empty.
    public string Check()
    {
        if (Name == "") return "Give the course a name.";
        // The mod keeps the progress by name, one line each.
        if (Name.Length > 100 || Name.Any(c => c < 32)) return "That name is too long, or has characters that cannot be used.";
        if (Description.Length > 2000) return "The description is too long.";
        if (Points.Count == 0) return "Add at least one waypoint after the start.";
        if (Points.Count > 1000) return "A course can have at most 1000 waypoints.";
        static bool Good(Vec p) => Math.Abs(p.X) < 20000 && Math.Abs(p.Y) < 20000 && Math.Abs(p.Z) < 5000; // not if it is no number
        return Good(Start) && Points.All(p => Good(p.At) && p.Range is >= 5 and <= 200) ? "" : "A waypoint is outside of the map, or is reached from less than 5 m or more than 200 m.";
    }

    /// The course as a file. old: what the file had, of which everything that is not ours is kept.
    public string Write(string old = "")
    {
        JsonObject? file = null;
        try { file = JsonNode.Parse(old.TrimStart('\uFEFF')) as JsonObject; }
        catch (Exception e) when (e is JsonException or ArgumentException) { }
        file ??= [];
        static JsonObject At(Vec p) => new() { ["X"] = Math.Round(p.X, 2), ["Y"] = Math.Round(p.Y, 2), ["Z"] = Math.Round(p.Z, 2) };
        file["Name"] = Name;
        if (Description == "") file.Remove("Description");
        else file["Description"] = Description;
        file["StartPoint"] = At(Start);
        var list = new JsonArray();
        foreach (var p in Points)
        {
            var w = At(p.At);
            if (!p.Routed) w["Routed"] = "False"; // as GTBikeV writes it
            if (p.Range != 20) w["CloseByRange"] = Math.Round(p.Range, 2);
            list.Add(w);
        }
        file["WayPointList"] = list;
        return file.ToJsonString(new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + "\n";
    }
}

/// The user's own course files, in one folder. Courses that came with the mod are there too, but can only be copied, as the next install
/// writes them again.
/// others: folders whose courses the mod reads too. Only looked at, for their names. shipped: whether a file came with the mod.
public sealed class Library(string folder, IEnumerable<string> others, Func<string, bool> shipped)
{
    /// How to delete a file. By default to the Recycle Bin.
    public Action<string> Remove { get; set; } = file => FileSystem.DeleteFile(file, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);

    readonly string[] others = [.. others];

    public List<(string Id, Draft Course)> List() => [.. All().Where(c => !c.Theirs).Select(c => (c.Id, c.Course))];
    /// Those that came with the mod.
    public List<Draft> Theirs() => [.. All().Where(c => c.Theirs).Select(c => c.Course)];

    List<(string Id, Draft Course, bool Theirs)> All()
    {
        string[] files;
        try { files = Directory.GetFiles(folder, "*.json"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
        var index = Index();
        var all = new List<(string, Draft, bool)>();
        foreach (string file in files)
        {
            string name = Path.GetFileName(file);
            if (name.Equals("courses.json", StringComparison.OrdinalIgnoreCase) || Read(file) is not { } text || Course.Parse(text) is not { } course) continue;
            bool listed = index.TryGetValue(course.Name, out string? about);
            var draft = Draft.Of(course);
            all.Add((name, string.IsNullOrEmpty(about) ? draft : draft with { Description = about }, listed || shipped(name)));
        }
        return [.. all.OrderBy(c => c.Item2.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// The names in courses.json, and what it says about them.
    Dictionary<string, string> Index()
    {
        var names = new Dictionary<string, string>();
        try
        {
            foreach (var entry in JsonNode.Parse(Read(Path.Combine(folder, "courses.json")) ?? "{}")?["CourseList"] as JsonArray ?? [])
                if (entry is JsonObject o && o["Name"] is JsonValue n && n.TryGetValue(out string? name))
                    names[name] = o["Description"] is JsonValue d && d.TryGetValue(out string? about) ? about : "";
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { }
        return names;
    }

    static string? Read(string file)
    {
        try { return File.ReadAllText(file); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// Never made from what somebody says: the file must be in the folder.
    string? FileOf(string id) => List().Any(c => c.Id == id) ? Path.Combine(folder, id) : null;

    static string FileName(string course)
    {
        var name = new StringBuilder();
        foreach (char c in course.Take(60))
            if (char.IsAsciiLetterOrDigit(c) || c == '-') name.Append(c);
            else if (name.Length > 0 && name[^1] != '_') name.Append('_');
        string plain = name.ToString().TrimEnd('_');
        // Some short names, such as CON, are devices. And courses.json is the index.
        return plain.Length < 5 || plain.Equals("courses", StringComparison.OrdinalIgnoreCase) ? "course_" + plain : plain;
    }

    /// id: the course that is changed, or empty for a new one. Afterwards the one it was saved as. Returns the problem, or empty.
    public string Save(ref string id, Draft course)
    {
        if (course.Check() is { Length: > 0 } problem) return problem;
        string? file = id == "" ? null : FileOf(id);
        if (id != "" && file == null) return "The file of this course is no longer there. Save it as a new course.";
        // The mod shows only the first of several with the same name.
        string mine = id;
        if (All().Where(c => c.Id != mine).Select(c => c.Course.Name).Concat(CourseLibrary.Load(others).Courses.Select(c => c.Name)).Contains(course.Name, StringComparer.OrdinalIgnoreCase))
            return "There is already a course with this name.";
        string? old = file == null ? "" : Read(file);
        if (old == null) return "Could not read the course's file.";
        for (int i = 1; file == null || (id == "" && File.Exists(file)); i++) file = Path.Combine(folder, FileName(course.Name) + (i > 1 ? $"_{i}" : "") + ".json");
        try { IniFile.Write(file, course.Write(old)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return $"Could not write the file {file}."; }
        id = Path.GetFileName(file);
        return "";
    }

    public string Delete(string id)
    {
        if (FileOf(id) is not { } file) return "The file of this course is no longer there.";
        try { Remove(file); return ""; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException) { return "Could not delete the file."; }
    }
}
