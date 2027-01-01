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
    readonly ModSettings settings;
    readonly RoadGuide guide = new();
    readonly Mover mover;
    readonly ProgressStore store = new(ModSettings.ProgressFile);
    readonly Random random = new();
    readonly LookCamera camera;
    readonly AutopilotLog log = new();
    readonly PathMap pathMap = new();
    readonly List<Prop> props = new();
    readonly Stopwatch sinceProgress = Stopwatch.StartNew();

    bool autopilot;
    CourseProgress? course;
    Destination? wander;
    bool wandering;
    Blip? blip;
    Vector3 blipAt;
    bool blipRouted;
    Vector3 progressFrom;
    int stuck;

    public Navigator(Mover mover, ModSettings settings)
    {
        (this.mover, this.settings) = (mover, settings);
        camera = new LookCamera(settings);
        guide.Log = log.Event;
    }

    public CourseLibrary Library { get; set; } = new();
    public bool Autopilot
    {
        get => autopilot;
        set
        {
            if (value != autopilot) guide.Reset();
            autopilot = value;
        }
    }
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
        StopWandering();
        var progress = new CourseProgress(chosen, index);
        var start = V(chosen.StartFor(progress.Index));
        camera.Stop();
        mover.Teleport(start, (V(progress.Next!) - start).ToHeading());
        course = progress;
        SpawnProps(chosen);
        ResetStuck();
        Notification.PostTicker($"{chosen.Name}: waypoint {progress.Index + 1} of {chosen.WayPointList.Count}.", true);
    }

    /// Only call this from Tick: it teleports. Ends any course, which can be resumed from the menu.
    public void JumpTo(Place place)
    {
        StopCourse();
        StopWandering();
        guide.Reset();
        camera.Stop();
        mover.Teleport(V(place.At), 0);
        ResetStuck();
        Notification.PostTicker(place.Name, true);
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

    public void Dispose()
    {
        camera.Stop();
        pathMap.Clear();
        StopCourse();
        guide.Reset();
    }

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
        camera.Tick();
        pathMap.Tick();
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
                Notification.PostTicker("No destinations found. Install the mod again to get the courses.", true);
            }
            else Notification.PostTicker("Next stop: " + wander.Name, true);
        }

        if (course?.Next is { } next)
        {
            SetBlip(V(next), next.Routed && !ShowsPath);
            Status = $"{course.Course.Name}   {course.Index + 1}/{course.Course.WayPointList.Count}";
            World.DrawMarker(MarkerType.Cylinder, V(next) - new Vector3(0, 0, 1f), Vector3.Zero, Vector3.Zero,
                new Vector3((float)next.Range, (float)next.Range, 2f), Color.FromArgb(110, 240, 200, 60),
                false, false, false, null, null, false);
        }
        else if (wander != null)
        {
            SetBlip(V(wander), !ShowsPath);
            Status = "To " + wander.Name;
        }
        else ClearBlip();
    }

    /// Our own line takes the place of the game's, which is meant for cars.
    bool ShowsPath => Autopilot && settings.ShowPath;

    /// Moves the character for this frame.
    public void Steer(PaceSelector pace)
    {
        Vector3? target = null;
        bool offRoad = false;
        if (Autopilot) target = Target(out offRoad);
        if (!Autopilot) // not else: arriving switches it off
        {
            ResetStuck();
            mover.Towards(GameplayCamera.Direction, pace);
            return;
        }

        var here = Me.Position;
        Vector3 aim;
        bool guided = false;
        if (target is { } straight && offRoad)
        {
            aim = straight;
            mover.Towards(aim - here, pace);
        }
        else if ((target == null || settings.WalkOn != WalkOn.Direct) && guide.TryGetPoint(here, target, settings.WalkOn, settings.UseCrosswalks, out aim))
        {
            mover.Along(aim, pace);
            guided = true;
            Status += $"   ({guide.Surface.ToString().ToLowerInvariant()})";
        }
        else if (target is { } end)
        {
            var ahead = end - here;
            ahead.Z = 0;
            if (end.Z == 0) end.Z = here.Z;
            aim = OnGround(ahead.Length() > 40f ? here + Vector3.Normalize(ahead) * 40f : end, ahead.Length() > 40f ? 50f : 5f);
            mover.Along(aim, pace);
            if (settings.WalkOn != WalkOn.Direct && guide.Problem != "") Status += $"   ({guide.Problem})";
        }
        else
        {
            Status = $"Autopilot: {guide.Problem}. Steer with the camera";
            ResetStuck();
            mover.Towards(GameplayCamera.Direction, pace);
            return;
        }
        Status = "Autopilot   " + Status;
        log.Sample(() => FormattableString.Invariant(
            $"at ({here.X:0.0}, {here.Y:0.0}, {here.Z:0.0}) facing {Me.Heading:0}, aim ({aim.X:0.0}, {aim.Y:0.0}, {aim.Z:0.0}) {here.DistanceTo2D(aim):0.0} m {guide.Surface}, {guide.State}, {mover.State}, rate {pace.Rate:0.00}, stuck {stuck}, {Status.Trim()}"));
        if (settings.ShowPath) pathMap.Show(() => PathFrom(here, guided ? guide.Path() : Enumerable.Empty<Spot>(), target));
        Unstick(here, aim, pace);
        camera.Update();
    }

    static IEnumerable<Spot> PathFrom(Vector3 here, IEnumerable<Spot> way, Vector3? target)
    {
        yield return new Spot(here.X, here.Y, here.Z);
        foreach (var spot in way) yield return spot;
        if (target is { } end) yield return new Spot(end.X, end.Y, end.Z == 0 ? here.Z : end.Z);
    }

    /// Where the autopilot should go, or null to just follow the road.
    Vector3? Target(out bool offRoad)
    {
        offRoad = false;
        if (course?.Next is { } next)
        {
            offRoad = !next.Routed;
            return V(next);
        }
        if (wander != null) return V(wander);
        if (!Game.IsWaypointActive)
        {
            Status = "Following the road";
            return null;
        }
        // The game does not know a waypoint's height until the ground there has loaded. 0 = unknown.
        var target = World.WaypointPosition;
        target.Z = 0;
        if (Me.Position.DistanceTo2D(target) < 15f)
        {
            World.RemoveWaypoint();
            Autopilot = false;
            Notification.PostTicker("You have arrived.", true);
            return null;
        }
        Status = "To your waypoint";
        return target;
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
        if (stuck > 0) log.Event($"not getting anywhere ({stuck} of 3)");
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
        guide.Replan();
        log.Event(FormattableString.Invariant($"hopped to ({hop.X:0.0}, {hop.Y:0.0}, {hop.Z:0.0})"));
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
