using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using RDR2.Native;
using RedDeadRun2.Core;

namespace RedDeadRun2;

/// The line on the minimap and the map that shows where the autopilot is going.
public sealed class PathMap
{
    const int MostPoints = 20;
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
        MAP.START_GPS_MULTI_ROUTE(Natives.Hash("COLOR_BLUE"), true, true);
        foreach (var p in line) MAP.ADD_POINT_TO_GPS_MULTI_ROUTE((float)p.X, (float)p.Y, (float)p.Z, false);
        MAP.SET_GPS_MULTI_ROUTE_RENDER(true);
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
        MAP.SET_GPS_MULTI_ROUTE_RENDER(false);
        MAP.CLEAR_GPS_MULTI_ROUTE();
    }
}
