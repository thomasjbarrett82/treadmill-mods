using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using RDR2.Math;
using RDR2.Native;
using RedDeadRun2.Core;

namespace RedDeadRun2;

/// Where the autopilot walks.
public enum WalkOn { Roads, Direct }

/// The points of the game's roads and trails, read as they are needed.
sealed unsafe class GameRoads : IRoadPoints
{
    /// Includes the trails that wagons do not use, but not the rivers that boats do.
    const int RoadsAndTrails = 1;
    readonly Dictionary<int, RoadNode> known = new();

    public IEnumerable<RoadNode> Near(double x, double y, double? z)
    {
        var seen = new HashSet<int>();
        for (int nth = 1; nth <= 40; nth++)
        {
            // The number before the last is how much a metre of height counts. Without a height, nothing.
            int id = PATHFIND.GET_NTH_CLOSEST_VEHICLE_NODE_ID((float)x, (float)y, (float)(z ?? 0), nth, RoadsAndTrails, z == null ? 0f : 1f, 0f);
            if (id == 0 || !PATHFIND.IS_VEHICLE_NODE_ID_VALID(id)) yield break;
            if (seen.Add(id)) yield return Read(id);
        }
    }

    RoadNode Read(int id)
    {
        if (known.TryGetValue(id, out var road)) return road;
        Vector3 at = default;
        PATHFIND.GET_VEHICLE_NODE_POSITION(id, &at);
        // By number: the hook declares this one wrongly.
        long lanes = 0, heading = 0;
        Function.Call<int>(0x4114EAA8A7F7766D, at.X, at.Y, at.Z, 1, (float*)&heading, (int*)&lanes, RoadsAndTrails, 3f, 0f);
        return known[id] = new RoadNode(id, at.X, at.Y, at.Z, 1, Math.Max(1, Math.Min(3, (int)lanes)) * 1.6);
    }

    /// Asks the game for the roads of an area. Repeat it every frame until it returns true, and while they are needed.
    public static bool Request(float x1, float y1, float x2, float y2) => PATHFIND.REQUEST_PATH_NODES_IN_AREA_THIS_FRAME(x1, y1, x2, y2);
}

/// Turns a destination, or none, into points to walk to along the roads.
public sealed class RoadGuide
{
    const float Lookahead = 25f, Step = 10f;
    const double SearchMs = 3; // of each frame

    readonly GameRoads points = new();
    RoadGraph roads;
    RoadSearch? search;
    RoadRoute? route;
    RoadWanderer? wanderer;
    Vector3? goal;
    bool planned;
    bool partial; // the route ends before the destination
    bool searchPartial;
    Stopwatch? loading; // since when
    readonly Stopwatch sincePlan = Stopwatch.StartNew();

    double aimAt = double.MinValue;
    Vector3 aim;
    bool aiming;

    public RoadGuide() => roads = new RoadGraph(points);

    /// Called with a description of each decision.
    public Action<string>? Log { get; set; }

    /// The way ahead as far as it is known.
    public IEnumerable<Spot> Path()
    {
        if (route == null) yield break;
        yield return new Spot(aim.X, aim.Y, aim.Z);
        foreach (var node in route.After(route.Progress + Lookahead)) yield return new Spot(node.X, node.Y, node.Z);
    }

    /// For the log.
    public string State => route == null ? "no route" : FormattableString.Invariant(
        $"along {route.Progress:0.0} of {route.Progress + route.Remaining:0}{(partial ? " (part of the way)" : "")}, off {route.OffRoute:0.0}");

    /// What to show the user, or empty when all is well.
    public string Problem { get; private set; } = "";

    /// Finds the next point to walk to. destination null = follow the road. Returns false if there is none (yet).
    public bool TryGetPoint(Vector3 here, Vector3? destination, out Vector3 point)
    {
        point = aim;
        bool lost = route != null && route.OffRoute > 60 + route.Nodes[0].HalfWidth && sincePlan.Elapsed.TotalSeconds > 5;
        bool working = loading != null || search != null;
        bool retry = planned && route == null && !working && sincePlan.Elapsed.TotalSeconds > 10;
        bool extend = partial && !working && route is { Remaining: < 150 } && sincePlan.Elapsed.TotalSeconds > 5;
        if (!planned || !Same(goal, destination) || lost || retry) Begin(destination, keepRoute: false);
        else if (extend) Begin(destination, keepRoute: true);

        // Asked for in every frame, so that they stay loaded.
        bool loaded = RequestRoads(here, destination);
        if (loading != null)
        {
            if (loaded || loading.Elapsed.TotalSeconds > 5)
            {
                loading = null;
                Plan(here, destination);
            }
            else Problem = "loading the road map";
        }
        if (search != null)
        {
            var clock = Stopwatch.StartNew();
            while (!search.Done && clock.Elapsed.TotalMilliseconds < SearchMs) search.Run(1);
            if (search.Done) Finish(search.Result);
            else Problem = "finding the way";
        }
        if (route == null) return aiming && (loading != null || search != null) && Natives.Flat(here, aim) is > 3 and < 60; // carry on meanwhile

        route.Update(here.X, here.Y);
        if (wanderer != null && route.Remaining < 150)
        {
            wanderer.Extend(route.Nodes, 300, 0, 0);
            route.Measure();
        }
        // The last stretch leaves the road.
        if (destination is { } end && (route.Remaining < Lookahead || Natives.Flat(here, end) < Lookahead)) return false;

        double ahead = route.Progress + Lookahead;
        if (aimAt == double.MinValue || ahead - aimAt >= Step || ahead < aimAt - Lookahead)
        {
            aimAt = ahead;
            aim = RoadEdge(ahead);
            aiming = true;
        }
        point = aim;
        return true;
    }

    static bool Same(Vector3? a, Vector3? b) =>
        a is { } p && b is { } q ? p.X == q.X && p.Y == q.Y && p.Z == q.Z : a == null && b == null;

    /// Set while a spot to wander to is wanted: loads the roads further around.
    public bool LookingForSpot { get; set; }

    /// A point on a road some way off, to wander to, or null if none is loaded there. Try again a little later then.
    public Vector3? RandomSpot(Vector3 here, Random random)
    {
        double angle = random.NextDouble() * 2 * Math.PI, distance = 400 + random.NextDouble() * 1100;
        double x = here.X + Math.Cos(angle) * distance, y = here.Y + Math.Sin(angle) * distance;
        if (roads.Nearest(x, y, null) is not { } node) return null;
        var at = new Vector3(node.X, node.Y, node.Z);
        return Natives.Flat(at, new Vector3((float)x, (float)y, 0)) < 200 && Natives.Flat(at, here) > 300 ? at : null;
    }

    public void Reset()
    {
        (planned, partial, loading, route, search, wanderer, goal) = (false, false, null, null, null, null, null);
        (aim, aiming, aimAt, Problem) = (default, false, double.MinValue, "");
        roads = new RoadGraph(points);
    }

    /// The area between here and the destination, but no more of the map than a route can need at once.
    bool RequestRoads(Vector3 here, Vector3? destination)
    {
        const float Furthest = 2500;
        float around = LookingForSpot ? 1700 : 400;
        float x = here.X, y = here.Y;
        if (destination is { } end)
        {
            x += Math.Max(-Furthest, Math.Min(Furthest, end.X - here.X));
            y += Math.Max(-Furthest, Math.Min(Furthest, end.Y - here.Y));
        }
        return GameRoads.Request(Math.Min(here.X, x) - around, Math.Min(here.Y, y) - around, Math.Max(here.X, x) + around, Math.Max(here.Y, y) + around);
    }

    void Begin(Vector3? destination, bool keepRoute)
    {
        if (!keepRoute) (route, partial, wanderer, aimAt) = (null, false, null, double.MinValue);
        (planned, goal, search, loading) = (true, destination, null, Stopwatch.StartNew());
        roads = new RoadGraph(points); // links worked out while roads were missing can be wrong
        sincePlan.Restart();
    }

    void Plan(Vector3 here, Vector3? destination)
    {
        sincePlan.Restart();
        Log?.Invoke(destination is { } to ? FormattableString.Invariant($"planning a route to ({to.X:0}, {to.Y:0})") : "planning to follow the road");
        Problem = "no road here";
        if (roads.Nearest(here.X, here.Y, here.Z) is not { } start) { partial = false; return; }
        if (destination is { } end)
        {
            var found = roads.Goal(start, end.X, end.Y, end.Z == 0 ? null : end.Z);
            Problem = found == null ? "no road there: heading straight" : "";
            partial &= found != null;
            if (found is not { } target) return;
            searchPartial = target.Partial;
            if (target.Node.Id != start.Id) search = new RoadSearch(roads, start, target.Node);
            else partial = false;
            return;
        }
        var nodes = new List<RoadNode> { start };
        var facing = Natives.Direction(Natives.Facing(Natives.Me));
        wanderer = new RoadWanderer(roads);
        wanderer.Extend(nodes, 300, facing.X, facing.Y);
        if (nodes.Count < 2) return;
        route = new RoadRoute(nodes);
        Problem = "";
    }

    void Finish(List<RoadNode>? nodes)
    {
        search = null;
        if (nodes is { Count: > 1 }) (route, partial, aimAt, Problem) = (new RoadRoute(nodes), searchPartial, double.MinValue, "");
        else
        {
            partial = false; // an earlier part is walked to its end
            Problem = "no road there: heading straight";
        }
        Log?.Invoke(route == null || nodes == null ? "no way found" : FormattableString.Invariant($"route of {route.Remaining:0} m, {nodes.Count} points{(partial ? ", part of the way" : "")}"));
    }

    /// A spot just inside the road's left edge.
    Vector3 RoadEdge(double metres)
    {
        var p = route!.PointAt(metres);
        double across = Math.Max(p.HalfWidth - 1, 0);
        return Natives.OnGround(new Vector3((float)(p.X - p.DirY * across), (float)(p.Y + p.DirX * across), (float)p.Z), 3);
    }
}
