using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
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
        // SHVDN 3.9.0.6 reports every road as a highway, so read the flag itself.
        bool highway = (Marshal.ReadByte(node.MemoryAddress, 36) & 0x40) != 0;
        double cost = highway ? 4 : (flags & VehiclePathNodePropertyFlags.TunnelOrInterior) != 0 ? 2 : 1;
        int lanes = 1;
        foreach (var link in node.GetAllPathNodeLinks() ?? Array.Empty<PathNodeLink>())
            lanes = Math.Max(lanes, link.ForwardLaneCount + link.BackwardLaneCount);
        var at = node.Position;
        var road = new RoadNode(node.Handle, at.X, at.Y, at.Z, cost, Math.Min(lanes, 6) * 2.7); // lanes are 5.4 m wide
        known[node.Handle] = (node, road);
        return road;
    }

    /// The streets and crosswalks around a point.
    public StreetMap Streets(Vector3 at, float radius)
    {
        var map = new StreetMap();
        // Alleys and driveways are switched off for traffic. People just walk across those.
        foreach (var node in PathFind.GetNearbyVehicleNodes(at, radius, Usable).Where(n => !n.IsSwitchedOff))
            foreach (var link in node.GetAllPathNodeLinks())
                if (link.TargetPathNode is { IsLoaded: true, IsSwitchedOff: false } target && Math.Abs(node.Position.Z - at.Z) < 8)
                    map.AddStreet(ToSpot(node.Position), ToSpot(target.Position));

        foreach (int area in Areas(at, radius))
            foreach (var (id, a, other, b) in Crosswalks(area))
                if (a.DistanceTo2D(at) < radius && Math.Abs(a.Z - at.Z) < 8) map.AddCrosswalk(id, ToSpot(a), other, ToSpot(b));
        return map;
    }

    static Spot ToSpot(Vector3 v) => new(v.X, v.Y, v.Z);

    /// The map is divided into squares of 512 m, numbered in rows of 32.
    static IEnumerable<int> Areas(Vector3 at, float radius)
    {
        static int Index(float v) => Math.Max(0, Math.Min(31, (int)((v + 8192) / 512)));
        for (int y = Index(at.Y - radius); y <= Index(at.Y + radius); y++)
            for (int x = Index(at.X - radius); x <= Index(at.X + radius); x++)
                yield return y * 32 + x;
    }

    readonly Dictionary<int, List<(int, Vector3, int, Vector3)>> crosswalks = new();
    PathNode? reader;

    /// Crosswalks are road nodes too, but of a kind that SHVDN does not list, so look through them all.
    List<(int Id, Vector3 At, int Other, Vector3 OtherAt)> Crosswalks(int area)
    {
        if (crosswalks.TryGetValue(area, out var found)) return found;
        found = new();
        reader ??= PathFind.GetClosestVehicleNode(Game.Player.Character.Position, 1000f); // any node will do
        if (reader == null) return found;
        for (int i = 0; i < 65536; i++)
        {
            int id = (i << 16) + area + 1;
            if (!IsCrosswalk(id)) { if (reader.IsLoaded) continue; else break; }
            var at = reader.Position;
            foreach (var link in reader.GetAllPathNodeLinks())
            {
                if (link.TargetPathNode is not { } target) continue;
                int other = target.Handle;
                if (IsCrosswalk(other)) found.Add((id, at, other, reader.Position));
                Select(id);
            }
        }
        if (found.Count > 0) crosswalks[area] = found;
        return found;
    }

    void Select(int handle) => reader!.NativeValue = unchecked((ulong)handle);

    bool IsCrosswalk(int handle)
    {
        Select(handle);
        var address = reader!.MemoryAddress;
        if (address == IntPtr.Zero) return false;
        // The kind of node, in the top 5 bits: 10 = crosswalk, 18 = crosswalk without waiting.
        return ((ushort)Marshal.ReadInt16(address, 32) >> 11) is 10 or 18;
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

    SidewalkPlan? plan;
    double laid, lastPavement; // metres along the route
    Spot last;
    StreetMap? streets;
    Vector3 streetsAt;

    /// Called with a description of each decision.
    public Action<string>? Log { get; set; }

    /// The way ahead as far as it is known: the planned spots, then the middle of the road.
    public IEnumerable<Spot> Path()
    {
        if (route == null) yield break;
        double from = route.Progress + Lookahead;
        if (plan is { Empty: false })
        {
            foreach (var spot in plan.Ahead) yield return spot;
            from = Math.Max(laid, route.Progress);
        }
        else yield return new Spot(aim.X, aim.Y, aim.Z);
        foreach (var node in route.After(from)) yield return new Spot(node.X, node.Y, node.Z);
    }

    /// For the log.
    public string State => route == null ? "no route" : FormattableString.Invariant(
        $"along {route.Progress:0.0} of {route.Progress + route.Remaining:0}, off {route.OffRoute:0.0}, planned to {laid:0}, spots {plan?.Count ?? 0}, side {side}");

    /// The character was moved: plan the sidewalk again from there, rather than walk back.
    public void Replan() => plan = null;

    /// What the way to the current point leads over.
    public Surface Surface { get; private set; }

    /// What to show the user, or empty when all is well.
    public string Problem { get; private set; } = "";

    /// Finds the next point to walk to. destination null = follow the road. Returns false if there is none (yet).
    public bool TryGetPoint(Vector3 here, Vector3? destination, WalkOn on, bool useCrosswalks, out Vector3 point)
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
        if (on != walkOn) (walkOn, aimAt, plan) = (on, double.MinValue, null);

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

        if (on == WalkOn.Sidewalks)
        {
            LaySidewalk(here, useCrosswalks);
            for (int i = 0; i < 5 && plan!.Empty; i++) LaySidewalk(here, useCrosswalks); // just started
            if (plan!.Next(here.X, here.Y, route.Progress, 20, sincePlan.Elapsed.TotalSeconds) is { } next)
            {
                Surface = next.Surface;
                point = aim = new Vector3((float)next.X, (float)next.Y, (float)next.Z);
                return true;
            }
        }

        Surface = Surface.Road;
        double ahead = route.Progress + Lookahead;
        if (aimAt == double.MinValue || ahead - aimAt >= Step || ahead < aimAt - Lookahead)
        {
            aimAt = ahead;
            aim = RoadEdge(ahead);
        }
        point = aim;
        return true;
    }

    public void Reset()
    {
        if (loading != null) Function.Call<bool>(Hash.LOAD_ALL_PATH_NODES, false);
        (planned, loaded, loading, route, search, wanderer, goal) = (false, false, null, null, null, null, null);
        (aim, aimAt, Problem, plan, streets) = (default, double.MinValue, "", null, null);
        roads = new GameRoads();
    }

    void Plan(Vector3 here, Vector3? destination)
    {
        (planned, goal, route, search, wanderer, aimAt, plan) = (true, destination, null, null, null, double.MinValue, null);
        sincePlan.Restart();
        Log?.Invoke(destination is { } to ? $"planning a route to {to}" : "planning to follow the road");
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

    /// Plans the sidewalk about 60 m ahead, one step a frame.
    void LaySidewalk(Vector3 here, bool useCrosswalks)
    {
        if (plan == null)
        {
            plan = new SidewalkPlan { Log = Log };
            laid = lastPavement = route!.Progress;
            last = new Spot(here.X, here.Y, here.Z);
            missed = 0;
            // Start on the side the walker is already on.
            var near = route.PointAt(laid);
            side = (here.X - near.X) * -near.DirY + (here.Y - near.Y) * near.DirX >= 0 ? 1 : -1;
            Log?.Invoke($"planning the sidewalk, side {side}");
        }
        if (laid >= Math.Min(route!.Progress + 60, route.Progress + route.Remaining)) return;
        laid += Step;
        var found = Pavement(laid, side);
        bool changing = false;
        if (found != null) missed = 0;
        // Change sides only if this one has had none for a while and has none soon, and the other one
        // goes on: each change means crossing the street.
        else if (++missed >= 3 && Pavement(laid, -side) is { } other && Pavement(laid + Step, -side) != null
            && !Enumerable.Range(1, 3).Any(i => Pavement(laid + i * Step, side) != null)) (found, changing) = (other, true);

        bool added = false;
        if (found is { } at)
        {
            var next = new Spot(at.X, at.Y, at.Z);
            if (streets == null || streetsAt.DistanceTo2D(at) > 40) (streets, streetsAt) = (roads.Streets(at, 130f), at);
            added = true;
            // Do not turn round to change sides. There may be a crosswalk further on.
            if (useCrosswalks) added = plan.AddAcross(streets, new Spot(here.X, here.Y, here.Z), last, next, laid, onlyAhead: changing);
            else plan.Add(next, laid, false);
            if (added) (last, lastPavement) = (next, laid);
            if (changing) Log?.Invoke(added ? $"changing to side {-side} at {laid:0} m" : $"not changing sides at {laid:0} m: the crosswalk is behind");
            if (changing && added) (side, missed) = (-side, 0);
        }
        if (!added && laid - lastPavement >= 40) // a junction has short gaps; this is a road without sidewalks
        {
            var edge = RoadEdge(laid);
            last = new Spot(edge.X, edge.Y, edge.Z, Surface.Road);
            plan.Add(last, laid, false);
            Log?.Invoke($"no sidewalk at {laid:0} m: using the road's edge");
        }
    }

    /// The sidewalk this many metres along the route, or null.
    Vector3? Pavement(double metres, int side)
    {
        var p = route!.PointAt(metres);
        return Pavement(new Vector3((float)p.X, (float)p.Y, (float)p.Z), new Vector3((float)-p.DirY, (float)p.DirX, 0), side, p.HalfWidth);
    }

    /// A spot just inside the road's edge.
    Vector3 RoadEdge(double metres)
    {
        var p = route!.PointAt(metres);
        var middle = new Vector3((float)p.X, (float)p.Y, (float)p.Z);
        var across = new Vector3((float)-p.DirY, (float)p.DirX, 0) * (walkOn == WalkOn.Sidewalks ? side : 1);
        return OnGround(middle + across * (float)Math.Max(Edge(middle, across, p.HalfWidth) - 1.5, 0));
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
