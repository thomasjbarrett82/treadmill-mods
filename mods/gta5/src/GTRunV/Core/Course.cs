using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace GTRunV.Core;

[DataContract]
public class Point
{
    [DataMember(IsRequired = true)] public float X { get; set; }
    [DataMember(IsRequired = true)] public float Y { get; set; }
    [DataMember(IsRequired = true)] public float Z { get; set; }

    public double FlatDistanceTo(double x, double y) => Math.Sqrt((X - x) * (X - x) + (Y - y) * (Y - y));
}

[DataContract]
public sealed class WayPoint : Point
{
    [DataMember(Name = "Routed")] string? routed = null;
    [DataMember] public double? CloseByRange { get; private set; }

    /// False for a straight line to this waypoint, true to follow roads.
    public bool Routed => !string.Equals(routed, "False", StringComparison.OrdinalIgnoreCase);

    /// How close counts as reached. Some files say 1 to 3 m, which someone on foot can miss.
    public double Range => Math.Max(CloseByRange ?? 20, 5);
}

[DataContract]
public sealed class CourseProp
{
    [DataMember(IsRequired = true)] public string Name { get; private set; } = "";
    [DataMember(IsRequired = true)] public Point Position { get; private set; } = new();
    [DataMember] public Point? Rotation { get; private set; }
}

/// A course file in GTBikeV's format.
[DataContract]
public sealed class Course
{
    [DataMember(IsRequired = true)] public string Name { get; private set; } = "";
    [DataMember(IsRequired = true)] public Point StartPoint { get; private set; } = new();
    [DataMember] public List<CourseProp>? Props { get; private set; }
    [DataMember(IsRequired = true)] public List<WayPoint> WayPointList { get; private set; } = new();

    // Set in Parse: the JSON reader skips the usual starting values.
    [DataMember] public string Description { get; internal set; } = "";

    /// False only when the index says the course is not for running.
    public bool ForRunning { get; internal set; } = true;

    /// Where to stand when setting off for the given waypoint.
    public Point StartFor(int index) => index <= 0 ? StartPoint : WayPointList[index - 1];

    /// Null if the text is not a usable course.
    public static Course? Parse(string text)
    {
        var course = Json.Read<Course>(text);
        if (course != null) (course.Description, course.ForRunning) = (course.Description ?? "", true);
        return course is { WayPointList.Count: > 0, StartPoint: not null } && !string.IsNullOrWhiteSpace(course.Name)
            && course.WayPointList.All(w => w != null) ? course : null;
    }
}

[DataContract]
public sealed class Destination : Point
{
    [DataMember(IsRequired = true)] public string Name { get; private set; } = "";
}

public sealed class CourseLibrary
{
    [DataContract]
    sealed class Index
    {
        [DataMember] public List<Entry>? CourseList { get; set; }
        [DataMember] public List<Destination>? DestinationList { get; set; }
    }

    [DataContract]
    sealed class Entry
    {
        [DataMember] public string? Name { get; set; }
        [DataMember] public string? Description { get; set; }
        [DataMember] public List<string>? Type { get; set; }
    }

    public List<Course> Courses { get; } = new();
    public List<Destination> Destinations { get; } = new();

    /// Reads every course in the folders. The first of several with the same name wins.
    /// Other JSON files, unreadable files and missing folders are skipped.
    public static CourseLibrary Load(IEnumerable<string> folders)
    {
        var library = new CourseLibrary();
        var entries = new Dictionary<string, Entry>();
        var names = new HashSet<string>();
        foreach (string folder in folders)
        {
            string[] files;
            try { files = Directory.GetFiles(folder, "*.json"); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { continue; }
            foreach (string file in files)
            {
                string text;
                try { text = File.ReadAllText(file); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }

                if (Path.GetFileName(file).Equals("courses.json", StringComparison.OrdinalIgnoreCase))
                {
                    var index = Json.Read<Index>(text);
                    foreach (var entry in index?.CourseList ?? new())
                        if (entry?.Name != null && !entries.ContainsKey(entry.Name)) entries.Add(entry.Name, entry);
                    library.Destinations.AddRange((index?.DestinationList ?? new()).Where(d => d != null));
                }
                else if (Course.Parse(text) is { } course && names.Add(course.Name)) library.Courses.Add(course);
            }
        }
        foreach (var course in library.Courses)
            if (entries.TryGetValue(course.Name, out var entry))
            {
                if (!string.IsNullOrEmpty(entry.Description)) course.Description = entry.Description!;
                course.ForRunning = entry.Type == null || entry.Type.Contains("run");
            }
        library.Courses.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
        return library;
    }

    /// A random destination at a sensible distance, or null if there are none.
    public Destination? RandomDestination(double x, double y, Random random)
    {
        var near = Destinations.Where(d => d.FlatDistanceTo(x, y) is > 400 and < 3000).ToList();
        if (near.Count == 0) near = Destinations.Where(d => d.FlatDistanceTo(x, y) > 400).OrderBy(d => d.FlatDistanceTo(x, y)).Take(3).ToList();
        return near.Count == 0 ? null : near[random.Next(near.Count)];
    }
}

static class Json
{
    public static T? Read<T>(string text) where T : class
    {
        try
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text.TrimStart('\uFEFF')));
            return (T?)new DataContractJsonSerializer(typeof(T)).ReadObject(stream);
        }
        catch (Exception e) when (e is SerializationException or FormatException or OverflowException or InvalidCastException or System.Xml.XmlException)
        {
            return null;
        }
    }
}
