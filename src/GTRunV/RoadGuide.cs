using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GTA;
using GTA.Math;
using GTA.Native;
using GTRunV.Core;

namespace GTRunV;

/// Where the autopilot walks.
public enum WalkOn { Roads, Sidewalks, Direct }

/// The game's road network, read as it is needed.
sealed class GameRoads : IRoadMap
{
    readonly Dictionary<int, (PathNode Path, RoadNode Road)> known = new();

    static bool Usable(VehiclePathNodePropertyFlags f) => (f & VehiclePathNodePropertyFlags.Boat) == 0;

    /// The nearest road to a point. Height 0 means that the height is not known.
    public RoadNode? Nearest(Vector3 at)
    {
        if (at.Z == 0)
            return Enumerable.Range(0, 17).Select(i => Closest(new Vector3(at.X, at.Y, i * 50f)))
                .Where(n => n != null).OrderBy(n => (n!.X - at.X) * (n.X - at.X) + (n.Y - at.Y) * (n.Y - at.Y)).FirstOrDefault();
        return Closest(at);
    }

    RoadNode? Closest(Vector3 at)
    {
        foreach (float radius in new[] { 60f, 200f, 600f })
            if (PathFind.GetClosestVehicleNode(at, radius, Usable) is { } node) return Read(node);
        return null;
    }

    public IEnumerable<RoadNode> Neighbours(RoadNode node)
    {
        if (!known.TryGetValue(node.Id, out var entry) || !entry.Path.IsLoaded) yield break;
        foreach (var link in entry.Path.GetAllPathNodeLinks() ?? Array.Empty<PathNodeLink>())
            if (link.TargetPathNode is { IsLoaded: true } target && Usable(target.GetVehicleNodePropertyFlags()))
                yield return Read(target);
    }

    RoadNode Read(PathNode node)
    {
        if (known.TryGetValue(node.Handle, out var entry)) return entry.Road;
        var flags = node.GetVehicleNodePropertyFlags();
        double cost = (flags & VehiclePathNodePropertyFlags.Highway) != 0 ? 4 : (flags & VehiclePathNodePropertyFlags.TunnelOrInterior) != 0 ? 2 : 1;
        int lanes = 1;
        foreach (var link in node.GetAllPathNodeLinks() ?? Array.Empty<PathNodeLink>())
            lanes = Math.Max(lanes, link.ForwardLaneCount + link.BackwardLaneCount);
        var at = node.Position;
        var road = new RoadNode(node.Handle, at.X, at.Y, at.Z, cost, Math.Min(lanes, 6) * 2.7); // lanes are 5.4 m wide
        known[node.Handle] = (node, road);
        return road;
    }
}

/// Turns a destination, or none, into points to walk to along the roads or their sidewalks.
public sealed class RoadGuide
{
    const float Lookahead = 25f, Step = 10f;

    GameRoads roads = new();
    RoadSearch? search;
    RoadRoute? route;
    RoadWanderer? wanderer;
    Vector3? goal;
    WalkOn walkOn;
    bool planned, loaded;
    Stopwatch? loading; // since when
    readonly Stopwatch sincePlan = Stopwatch.StartNew();

    double aimAt = double.MinValue;
    Vector3 aim;
    int side = 1; // 1 = left, facing the traffic
    int missed;

    /// The current point is on a sidewalk.
    public bool OnPavement { get; private set; }

    /// What to show the user, or empty when all is well.
    public string Problem { get; private set; } = "";

    /// Finds the next point to walk to. destination null = follow the road. Returns false if there is none (yet).
    public bool TryGetPoint(Vector3 here, Vector3? destination, WalkOn on, out Vector3 point)
    {
        point = aim;
        // The game only keeps nearby roads in memory. Ask for all of them, to plan further.
        loading ??= Stopwatch.StartNew();
        if (!loaded) loaded = Function.Call<bool>(Hash.LOAD_ALL_PATH_NODES, true) || loading.Elapsed.TotalSeconds > 5;
        if (!loaded)
        {
            Problem = "loading the road map";
            return false;
        }

        bool lost = route != null && route.OffRoute > 60 + route.Nodes[0].HalfWidth && sincePlan.Elapsed.TotalSeconds > 5;
        bool retry = planned && route == null && search == null && sincePlan.Elapsed.TotalSeconds > 10;
        if (!planned || goal != destination || lost || retry) Plan(here, destination);
        if (on != walkOn) (walkOn, aimAt) = (on, double.MinValue);

        if (search != null)
        {
            search.Run(400);
            if (!search.Done)
            {
                Problem = "finding the way";
                return aim != default && here.DistanceTo2D(aim) is > 3 and < 60; // carry on meanwhile
            }
            if (search.Result is { Count: > 1 } nodes) route = new RoadRoute(nodes);
            Problem = route == null ? "no road there: heading straight" : "";
            search = null;
        }
        if (route == null) return false;

        route.Update(here.X, here.Y);
        if (wanderer != null && route.Remaining < 150)
        {
            wanderer.Extend(route.Nodes, 300, 0, 0);
            route.Measure();
        }
        // The last stretch leaves the road.
        if (destination is { } end && (route.Remaining < Lookahead || here.DistanceTo2D(end) < Lookahead)) return false;

        double ahead = route.Progress + Lookahead;
        if (aimAt == double.MinValue || ahead - aimAt >= Step || ahead < aimAt - Lookahead)
        {
            aimAt = ahead;
            aim = Place(ahead);
        }
        point = aim;
        return true;
    }

    public void Reset()
    {
        if (loading != null) Function.Call<bool>(Hash.LOAD_ALL_PATH_NODES, false);
        (planned, loaded, loading, route, search, wanderer, goal) = (false, false, null, null, null, null, null);
        (aim, aimAt, Problem, OnPavement) = (default, double.MinValue, "", false);
        roads = new GameRoads();
    }

    void Plan(Vector3 here, Vector3? destination)
    {
        (planned, goal, route, search, wanderer, aimAt) = (true, destination, null, null, null, double.MinValue);
        sincePlan.Restart();
        Problem = "no road here";
        if (roads.Nearest(here) is not { } start) return;
        if (destination is { } end)
        {
            if (roads.Nearest(end) is { } last && last.Id != start.Id) search = new RoadSearch(roads, start, last);
            else Problem = "";
            return;
        }
        var nodes = new List<RoadNode> { start };
        var facing = Game.Player.Character.ForwardVector;
        wanderer = new RoadWanderer(roads);
        wanderer.Extend(nodes, 300, facing.X, facing.Y);
        if (nodes.Count < 2) return;
        route = new RoadRoute(nodes);
        Problem = "";
    }

    /// Picks the spot across the road's width: near its edge, or on the sidewalk if there is one.
    Vector3 Place(double metres)
    {
        var p = route!.PointAt(metres);
        var middle = new Vector3((float)p.X, (float)p.Y, (float)p.Z);
        var left = new Vector3((float)-p.DirY, (float)p.DirX, 0);
        OnPavement = false;
        if (walkOn == WalkOn.Sidewalks)
        {
            if (Pavement(middle, left, side, p.HalfWidth) is { } same)
            {
                (missed, OnPavement) = (0, true);
                return same;
            }
            // Cross over only if this side has had none for a while, not at every driveway.
            if (++missed >= 3 && Pavement(middle, left, -side, p.HalfWidth) is { } other)
            {
                (side, missed, OnPavement) = (-side, 0, true);
                return other;
            }
        }
        double edge = Edge(middle, left * side, p.HalfWidth);
        return OnGround(middle + left * side * (float)Math.Max(edge - 1.5, 0));
    }

    /// The nearest sidewalk on one side of the road, or null.
    static Vector3? Pavement(Vector3 middle, Vector3 left, int side, double halfWidth)
    {
        var across = left * side;
        double edge = Edge(middle, across, halfWidth);
        var guess = OnGround(middle + across * (float)(edge + 2));
        if (!World.GetSafePositionForPed(guess, out var found, GetSafePositionFlags.OnlyPavement | GetSafePositionFlags.NotInterior | GetSafePositionFlags.NotWater)) return null;
        // It answers with the nearest one anywhere, so check that it belongs to this road.
        double beside = Vector3.Dot(found - middle, across);
        return found.DistanceTo2D(guess) < 9 && beside > halfWidth * 0.5 && Math.Abs(found.Z - middle.Z) < 4 ? found : null;
    }

    /// Metres from the middle of the road to its edge: the game's answer if it is believable, or an estimate.
    static double Edge(Vector3 middle, Vector3 across, double halfWidth)
    {
        if (across.Length() < 0.5f) return 0;
        using var result = new OutputArgument();
        if (!Function.Call<bool>(Hash.GET_ROAD_BOUNDARY_USING_HEADING, middle.X, middle.Y, middle.Z, across.ToHeading(), result)) return halfWidth;
        double edge = Vector3.Dot(result.GetResult<Vector3>() - middle, across);
        return edge > 1.5 && edge < halfWidth * 2 + 3 ? edge : halfWidth;
    }

    static Vector3 OnGround(Vector3 p) =>
        World.GetGroundHeight(p + new Vector3(0, 0, 3f), out float z, GetGroundHeightMode.Normal) && Math.Abs(z - p.Z) < 5 ? new Vector3(p.X, p.Y, z) : p;
}
