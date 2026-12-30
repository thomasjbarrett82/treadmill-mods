using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using GTRunV.Core;

namespace GTRunV;

/// Saves the game's roads to a file for the course builder. Takes some seconds, during which one can walk on.
public sealed class MapSaver
{
    const int MsPerTick = 3, FewestRoads = 5000;
    readonly Func<bool> roadsInUse;
    GameRoads? roads;
    RoadSurvey? survey;
    Stopwatch? loading;

    /// roadsInUse: whether the autopilot needs all roads to stay in memory.
    public MapSaver(Func<bool> roadsInUse) => this.roadsInUse = roadsInUse;

    public void Start()
    {
        if (roads != null) return;
        (roads, survey, loading) = (new GameRoads(), null, Stopwatch.StartNew());
        Notification.PostTicker("GTRunV: saving the map for the course builder. That takes a moment.", true);
    }

    /// Call every frame.
    public void Tick()
    {
        if (roads == null) return;
        // Again in every frame, as the autopilot lets go of them when it is turned off.
        if (!Function.Call<bool>(Hash.LOAD_ALL_PATH_NODES, true))
        {
            if (loading!.Elapsed.TotalSeconds > 30) End("The game did not load its roads. Try again.");
            return;
        }
        if (survey == null)
        {
            var from = Place.All.Select(p => new Vector3(p.At.X, p.At.Y, p.At.Z)).Append(Game.Player.Character.Position);
            survey = new RoadSurvey(roads, from.Select(roads.Nearest).Where(n => n != null).Select(n => n!));
        }
        var clock = Stopwatch.StartNew();
        while (!survey.Done && clock.ElapsedMilliseconds < MsPerTick) survey.Run(5);
        if (!survey.Done) return;
        int count = survey.Found.Count;
        if (count < FewestRoads) { End($"Only {count} points of roads were found, so the map was not saved. Try again."); return; }
        try
        {
            RoadBook.Write(ModSettings.RoadsFile, survey.Found);
            End($"Saved the map for the course builder: {count} points.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { End("Could not save the map: " + e.Message); }
    }

    void End(string notice)
    {
        (roads, survey, loading) = (null, null, null);
        if (!roadsInUse()) Function.Call<bool>(Hash.LOAD_ALL_PATH_NODES, false);
        Notification.PostTicker("GTRunV: " + notice, true);
    }
}
