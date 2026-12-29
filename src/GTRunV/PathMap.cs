using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GTA.Native;
using GTRunV.Core;

namespace GTRunV;

/// The line on the minimap and the map that shows where the autopilot is going.
public sealed class PathMap
{
    const int Blue = 9, MostPoints = 60, Width = 10;
    readonly Stopwatch sinceDrawn = Stopwatch.StartNew(), sinceUse = Stopwatch.StartNew();
    List<Spot> drawn = new();

    /// Call every frame while there is a path. path is only asked for when it is time to look again.
    public void Show(Func<IEnumerable<Spot>> path)
    {
        sinceUse.Restart();
        if (drawn.Count > 0 && sinceDrawn.ElapsedMilliseconds < 1000) return;
        sinceDrawn.Restart();
        var line = PathLine.Simplify(path().ToList(), MostPoints);
        if (line.Count < 2) { Clear(); return; }
        // Drawing it again can flicker, so only for a reason.
        if (line.Count == drawn.Count && line.Zip(drawn, (a, b) => a.DistanceTo(b)).Max() < 4) return;
        Clear();
        Function.Call(Hash.START_GPS_CUSTOM_ROUTE, Blue, true, false); // also on foot; as given, not cut off at the player
        foreach (var p in line) Function.Call(Hash.ADD_POINT_TO_GPS_CUSTOM_ROUTE, (float)p.X, (float)p.Y, (float)p.Z);
        Function.Call(Hash.SET_GPS_CUSTOM_ROUTE_RENDER, true, Width, Width);
        drawn = line;
    }

    /// Call every frame: removes the line once the autopilot no longer steers.
    public void Tick()
    {
        if (sinceUse.ElapsedMilliseconds > 500) Clear();
    }

    public void Clear()
    {
        if (drawn.Count == 0) return;
        drawn = new();
        Function.Call(Hash.SET_GPS_CUSTOM_ROUTE_RENDER, false, Width, Width);
        Function.Call(Hash.CLEAR_GPS_CUSTOM_ROUTE);
    }
}
