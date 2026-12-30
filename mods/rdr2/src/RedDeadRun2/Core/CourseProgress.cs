using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace RedDeadRun2.Core;

/// How far along a course the runner is.
public sealed class CourseProgress
{
    public CourseProgress(Course course, int index)
    {
        Course = course;
        Index = index >= 0 && index < course.WayPointList.Count ? index : 0;
    }

    public Course Course { get; }
    public int Index { get; private set; }
    public bool Finished => Index >= Course.WayPointList.Count;
    public WayPoint? Next => Finished ? null : Course.WayPointList[Index];

    /// Returns true when this position reaches the next waypoint.
    public bool Update(double x, double y)
    {
        if (Next is not { } next || next.FlatDistanceTo(x, y) > next.Range) return false;
        Index++;
        return true;
    }
}

/// Remembers the next waypoint of unfinished courses, one "index name" line each.
public sealed class ProgressStore
{
    readonly string path;
    readonly Dictionary<string, int> saved = new();

    public ProgressStore(string path)
    {
        this.path = path;
        try
        {
            if (!File.Exists(path)) return;
            foreach (string line in File.ReadAllLines(path))
            {
                int space = line.IndexOf(' ');
                if (space > 0 && int.TryParse(line.Substring(0, space), out int index)) saved[line.Substring(space + 1)] = index;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public int Get(string course) => saved.TryGetValue(course, out int index) ? index : 0;

    public void Set(string course, int index)
    {
        if (index <= 0) saved.Remove(course);
        else saved[course] = index;
        try { IniFile.Write(path, string.Concat(saved.Select(p => $"{p.Value} {p.Key}\n"))); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
