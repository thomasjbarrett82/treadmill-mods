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
        var here = Natives.Position(Natives.Me);
        survey = new RoadSurvey(new GameRoads(), GameRoads.Request, Place.All.Select(p => p.At).Append(new Point { X = here.X, Y = here.Y, Z = here.Z }));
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
            notice($"Saving the map: {count} points so far.");
            return;
        }
        var found = survey.Found;
        survey = null;
        if (count < FewestPoints) { notice($"Only {count} points of roads were found, so the map was not saved. Try again."); return; }
        try
        {
            RoadBook.Write(ModSettings.RoadsFile, found.Select(n => (n, (System.Collections.Generic.IReadOnlyList<int>)Array.Empty<int>())).ToList());
            notice($"Saved the map for the course builder: {count} points.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { notice("Could not save the map: " + e.Message); }
    }
}
