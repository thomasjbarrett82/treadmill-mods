using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using GTA;
using GTRunIV.Core;

namespace GTRunIV;

/// Where the autopilot walks.
public enum WalkOn { Roads, Sidewalks, Direct }

/// Turns a destination, or none, into points to walk to along the roads or their sidewalks.
public sealed class RoadGuide
{
    const float Lookahead = 25f, Step = 10f;

    static readonly string MapFile = System.IO.Path.Combine(Game.InstallFolder, @"pc\data\cdimages\paths.img");

    readonly Task<RoadFile> map = Task.Run(() => RoadFile.Load(MapFile));
    RoadFile roads = null!; // once loaded
    RoadSearch? search;
    RoadRoute? route;
    RoadWanderer? wanderer;
    Vector3? goal;
    WalkOn walkOn;
    bool planned;
    readonly Stopwatch sincePlan = Stopwatch.StartNew();

    double aimAt = double.MinValue;
    Vector3 aim;
    int side = 1; // 1 = left, facing the traffic
    int missed;
    bool told;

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
        if (map.Status != TaskStatus.RanToCompletion)
        {
            Problem = map.IsCompleted ? "cannot read the road map" : "loading the road map";
            if (map.IsFaulted && !told) Log?.Invoke($"{MapFile}: {map.Exception!.InnerException}");
            told = map.IsFaulted;
            return false;
        }
        roads = map.Result;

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
        (planned, route, search, wanderer, goal) = (false, null, null, null, null);
        (aim, aimAt, Problem, plan, streets) = (default, double.MinValue, "", null, null);
    }

    void Plan(Vector3 here, Vector3? destination)
    {
        (planned, goal, route, search, wanderer, aimAt, plan) = (true, destination, null, null, null, double.MinValue, null);
        sincePlan.Restart();
        Log?.Invoke(destination is { } to ? $"planning a route to {to}" : "planning to follow the road");
        Problem = "no road here";
        if (roads.Nearest(here.X, here.Y, here.Z) is not { } start) return;
        if (destination is { } end)
        {
            if (roads.Nearest(end.X, end.Y, end.Z == 0 ? null : end.Z) is { } last && last.Id != start.Id) search = new RoadSearch(roads, start, last);
            else Problem = "";
            return;
        }
        var nodes = new List<RoadNode> { start };
        var facing = Natives.Direction(Natives.Me.Heading);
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
            if (streets == null || streetsAt.DistanceTo2D(at) > 40) (streets, streetsAt) = (roads.Streets(at.X, at.Y, at.Z, 130), at);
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
        return OnGround(middle + across * (float)Math.Max(p.HalfWidth - 1.5, 0));
    }

    /// The nearest sidewalk on one side of the road, or null.
    static Vector3? Pavement(Vector3 middle, Vector3 left, int side, double halfWidth)
    {
        var across = left * side;
        var guess = OnGround(middle + across * (float)(halfWidth + 1.5));
        if (!Natives.SafePosition(guess, true, out var found)) return null;
        // It answers with the nearest one anywhere, so check that it belongs to this road.
        double beside = Vector3.Dot(found - middle, across);
        return found.DistanceTo2D(guess) < 9 && beside > halfWidth * 0.5 && Math.Abs(found.Z - middle.Z) < 4 ? found : null;
    }

    static Vector3 OnGround(Vector3 p) =>
        Natives.Ground(p, 3, out float z) && Math.Abs(z - p.Z) < 5 ? new Vector3(p.X, p.Y, z) : p;
}
