using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using RedDeadRun2.Core;

namespace RedDeadRun2;

/// Saves the points of the game's roads to a file for the course builder. Takes some minutes, during which one can walk on.
public sealed class MapSaver
{
    const int MsPerTick = 3, FewestPoints = 2000;
    readonly Action<string> notice;
    readonly Func<bool> roadsInUse;
    readonly Stopwatch clock = new(), sinceNotice = new();
    RoadSurvey? survey;

    /// roadsInUse: whether the autopilot asks the game for roads. Only one can, so this then waits.
    public MapSaver(Action<string> notice, Func<bool> roadsInUse) => (this.notice, this.roadsInUse) = (notice, roadsInUse);

    public void Start()
    {
        if (survey != null) return;
        // All of the five states, with the mountains in the north.
        survey = new RoadSurvey(new GameRoads(), GameRoads.Request, -7168, -5120, 4600, 4600);
        clock.Restart();
        sinceNotice.Restart();
        notice("Saving the map for the course builder. That takes some minutes. You can walk on, but it waits while the autopilot is on.");
    }

    /// Call every frame.
    public void Tick()
    {
        if (survey == null) return;
        if (roadsInUse()) { survey.Pause(); return; }
        var slice = Stopwatch.StartNew();
        survey.Tick(clock.Elapsed.TotalSeconds, () => slice.ElapsedMilliseconds < MsPerTick);
        int count = survey.Found.Count;
        if (!survey.Done)
        {
            if (sinceNotice.Elapsed.TotalSeconds < 30) return;
            sinceNotice.Restart();
            notice($"Saving the map: {count} points so far, {survey.SquaresLeft} squares to go.");
            return;
        }
        var found = survey.Found;
        var missing = survey.NeverLoaded;
        survey = null;
        try
        {
            IniFile.Write(Path.Combine(Path.GetDirectoryName(ModSettings.RoadsFile)!, "map.log"), FormattableString.Invariant(
                $"{count} points in {clock.Elapsed.TotalSeconds:0} s. Squares of {RoadSurvey.Side} m that the game never loaded: {missing.Count}\r\n")
                + string.Join(" ", missing.Select(s => FormattableString.Invariant($"({s.X * RoadSurvey.Side:0},{s.Y * RoadSurvey.Side:0})"))) + "\r\n");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        if (count < FewestPoints) { notice($"Only {count} points of roads were found, so the map was not saved. Try again."); return; }
        try
        {
            RoadBook.Write(ModSettings.RoadsFile, found.Select(n => (n, (System.Collections.Generic.IReadOnlyList<int>)Array.Empty<int>())).ToList());
            notice($"Saved the map for the course builder: {count} points."
                + (missing.Count > 0 ? $" The game did not load {missing.Count} squares of the map: see map.log." : ""));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { notice("Could not save the map: " + e.Message); }
    }
}
