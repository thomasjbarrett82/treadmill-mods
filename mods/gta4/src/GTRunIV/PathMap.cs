using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GTA;
using GTRunIV.Core;

namespace GTRunIV;

/// Dots on the minimap and the map that show where the autopilot is going.
public sealed class PathMap
{
    readonly Stopwatch sinceDrawn = Stopwatch.StartNew(), sinceUse = Stopwatch.StartNew();
    readonly Breadcrumbs crumbs = new(12);
    readonly Dictionary<Spot, Blip> blips = new();

    /// Call every frame while there is a path. path is only asked for when it is time to look again.
    public void Show(Func<IEnumerable<Spot>> path)
    {
        sinceUse.Restart();
        if (blips.Count > 0 && sinceDrawn.ElapsedMilliseconds < 1000) return;
        sinceDrawn.Restart();
        if (crumbs.Update(path().ToList())) Draw();
    }

    void Draw()
    {
        foreach (var old in blips.Keys.Except(crumbs.Dots).ToList())
        {
            if (blips[old].Exists()) blips[old].Delete();
            blips.Remove(old);
        }
        foreach (var dot in crumbs.Dots)
        {
            if (blips.ContainsKey(dot) || Blip.AddBlip(new Vector3((float)dot.X, (float)dot.Y, (float)dot.Z)) is not { } blip) continue;
            blip.Color = BlipColor.Cyan;
            blip.Scale = 0.35f;
            blip.Name = "GTRunIV path";
            blips[dot] = blip;
        }
    }

    /// Call every frame: removes the dots once the autopilot no longer steers.
    public void Tick()
    {
        if (sinceUse.ElapsedMilliseconds > 500) Clear();
    }

    public void Clear()
    {
        if (crumbs.Clear()) Draw();
    }
}
