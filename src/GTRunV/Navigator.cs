using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using GTRunV.Core;

namespace GTRunV;

/// Decides where to go: a course, a random walk or the map waypoint, steered by autopilot
/// or by the camera.
public sealed class Navigator
{
    const float Lookahead = 25f;
    // GET_POS_ALONG_GPS_TYPE_ROUTE route kinds. The numbers are from memory, so every answer
    // is checked, and the display shows whether a route is being followed.
    const int WaypointRoute = 0, BlipRoute = 1;

    readonly Mover mover;
    readonly ProgressStore store = new(ModSettings.ProgressFile);
    readonly Random random = new();
    readonly List<Prop> props = new();
    readonly Stopwatch sinceProgress = Stopwatch.StartNew();

    CourseProgress? course;
    Destination? wander;
    bool wandering;
    Blip? blip;
    Vector3 blipAt;
    bool blipRouted;
    Vector3 progressFrom;
    int stuck;

    public Navigator(Mover mover) => this.mover = mover;

    public CourseLibrary Library { get; set; } = new();
    public bool Autopilot { get; set; }
    public string Status { get; private set; } = "";

    /// Called with the course name when one is finished.
    public event Action<string>? CourseFinished;

    static Ped Me => Game.Player.Character;
    static Vector3 V(GTRunV.Core.Point p) => new(p.X, p.Y, p.Z);

    public int SavedProgress(Course c) => store.Get(c.Name);

    // --- choosing where to go ------------------------------------------------------------

    /// Only call this from Tick: it teleports.
    public void StartCourse(Course chosen, int index)
    {
        StopCourse();
        wandering = false;
        var progress = new CourseProgress(chosen, index);
        var start = V(chosen.StartFor(progress.Index));
        mover.Teleport(start, (V(progress.Next!) - start).ToHeading());
        course = progress;
        SpawnProps(chosen);
        ResetStuck();
        Notification.PostTicker($"{chosen.Name}: waypoint {progress.Index + 1} of {chosen.WayPointList.Count}.", true);
    }

    public void StopCourse()
    {
        course = null;
        foreach (var prop in props.Where(p => p.Exists())) prop.Delete();
        props.Clear();
        ClearBlip();
    }

    public void Wander()
    {
        StopCourse();
        wander = null;
        wandering = true;
        Autopilot = true;
    }

    public void StopWandering()
    {
        wandering = false;
        wander = null;
        ClearBlip();
    }

    public void Dispose() => StopCourse();

    void SpawnProps(Course c)
    {
        foreach (var p in c.Props ?? new())
        {
            if (p?.Position == null) continue;
            var model = new Model(p.Name);
            if (!model.IsInCdImage || !model.Request(1000)) continue; // decoration only
            var turn = p.Rotation == null ? Vector3.Zero : V(p.Rotation);
            var prop = World.CreatePropNoOffset(model, V(p.Position), turn, false);
            model.MarkAsNoLongerNeeded();
            if (prop == null) continue;
            prop.IsPositionFrozen = true;
            props.Add(prop);
        }
    }

    // --- every tick ----------------------------------------------------------------------

    /// Draws the next checkpoint. Checkpoints count only while following the treadmill on foot.
    public void Update(bool counts)
    {
        Status = "";
        var here = Me.Position;

        if (counts && course != null && course.Update(here.X, here.Y))
        {
            ResetStuck();
            if (course.Finished)
            {
                string name = course.Course.Name;
                store.Set(name, 0);
                StopCourse();
                Autopilot = false;
                CourseFinished?.Invoke(name);
            }
            else store.Set(course.Course.Name, course.Index);
        }

        if (counts && wandering && (wander == null || wander.FlatDistanceTo(here.X, here.Y) < 15))
        {
            wander = Library.RandomDestination(here.X, here.Y, random);
            if (wander == null)
            {
                StopWandering();
                Notification.PostTicker("No destinations found. Run deploy.ps1 to install the courses.", true);
            }
            else Notification.PostTicker("Next stop: " + wander.Name, true);
        }

        if (course?.Next is { } next)
        {
            SetBlip(V(next), next.Routed);
            Status = $"{course.Course.Name}   {course.Index + 1}/{course.Course.WayPointList.Count}";
            World.DrawMarker(MarkerType.Cylinder, V(next) - new Vector3(0, 0, 1f), Vector3.Zero, Vector3.Zero,
                new Vector3((float)next.Range, (float)next.Range, 2f), Color.FromArgb(110, 240, 200, 60),
                false, false, false, null, null, false);
        }
        else if (wander != null)
        {
            SetBlip(V(wander), true);
            Status = "To " + wander.Name;
        }
        else ClearBlip();
    }

    /// Moves the character for this frame.
    public void Steer(PaceSelector pace)
    {
        if (!Autopilot || !TryGetTarget(out var target, out bool routed, out int routeKind))
        {
            ResetStuck();
            mover.Towards(GameplayCamera.Direction, pace);
            return;
        }

        var here = Me.Position;
        var ahead = target - here;
        ahead.Z = 0;
        Vector3 aim = target;
        if (!routed) mover.Towards(ahead, pace);
        else
        {
            bool onRoute = TryGetRoutePoint(routeKind, here, out aim);
            if (!onRoute) aim = ahead.Length() > 40f ? OnGround(here + Vector3.Normalize(ahead) * 40f, 50f) : target;
            mover.Along(aim, pace);
            Status += onRoute ? "" : "   (no road route: heading straight there)";
        }
        Status = "Autopilot   " + Status;
        Unstick(here, aim, pace);
    }

    bool TryGetTarget(out Vector3 target, out bool routed, out int routeKind)
    {
        routed = true;
        routeKind = BlipRoute;
        target = default;
        if (course?.Next is { } next)
        {
            target = V(next);
            routed = next.Routed;
            return true;
        }
        if (wander != null)
        {
            target = V(wander);
            return true;
        }
        if (!Game.IsWaypointActive)
        {
            Status = "No destination: set a waypoint on the map, or steer with the camera";
            return false;
        }
        target = World.WaypointPosition;
        routeKind = WaypointRoute;
        if (Me.Position.DistanceTo2D(target) < 15f)
        {
            World.RemoveWaypoint();
            Autopilot = false;
            Notification.PostTicker("You have arrived.", true);
            return false;
        }
        Status = "To your waypoint";
        return true;
    }

    static bool TryGetRoutePoint(int kind, Vector3 here, out Vector3 point)
    {
        using var result = new OutputArgument();
        point = default;
        if (!Function.Call<bool>(Hash.GET_POS_ALONG_GPS_TYPE_ROUTE, result, true, Lookahead, kind)) return false;
        point = result.GetResult<Vector3>();
        float distance = point.DistanceTo2D(here);
        return point != Vector3.Zero && distance > 3f && distance < 80f;
    }

    /// Looks for ground from the given height above the point down.
    static Vector3 OnGround(Vector3 p, float from) =>
        World.GetGroundHeight(p + new Vector3(0, 0, from), out float z, GetGroundHeightMode.Normal) ? new Vector3(p.X, p.Y, z) : p;

    // --- getting unstuck -----------------------------------------------------------------

    void ResetStuck()
    {
        stuck = 0;
        sinceProgress.Restart();
        progressFrom = Me.Position;
    }

    /// Autopilot only: after about 12 s without getting anywhere, hop a few metres ahead.
    void Unstick(Vector3 here, Vector3 aim, PaceSelector pace)
    {
        if (sinceProgress.Elapsed.TotalSeconds < 4) return;
        // The slowest belt speed covers less than a metre in 4 s, so judge by the pace.
        float expected = 4f * 1.7f * pace.Rate;
        bool moved = here.DistanceTo2D(progressFrom) > expected * 0.3f;
        sinceProgress.Restart();
        progressFrom = here;
        stuck = moved ? 0 : stuck + 1;
        if (stuck < 3) return;
        stuck = 0;
        var direction = aim - here;
        direction.Z = 0;
        if (direction.Length() < 0.5f) return;
        var hop = here + Vector3.Normalize(direction) * 6f;
        if (World.GetSafePositionForPed(hop, out var safe, GetSafePositionFlags.Default) && safe.DistanceTo2D(here) < 20f) hop = safe;
        else hop = OnGround(hop, 3f); // not from higher, or a tunnel's roof would count
        mover.Halt();
        Me.Position = hop;
        progressFrom = hop;
    }

    // --- the map -------------------------------------------------------------------------

    void SetBlip(Vector3 at, bool routed)
    {
        if (blip != null && blip.Exists() && blipAt == at && blipRouted == routed) return;
        ClearBlip();
        blip = World.CreateBlip(at);
        if (blip == null) return;
        blip.Color = BlipColor.Yellow;
        blip.Name = "GTRunV";
        blip.ShowRoute = routed;
        (blipAt, blipRouted) = (at, routed);
    }

    void ClearBlip()
    {
        if (blip != null && blip.Exists()) blip.Delete();
        blip = null;
    }
}
