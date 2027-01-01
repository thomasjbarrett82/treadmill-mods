using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using RDR2.Math;
using RDR2.Native;
using RedDeadRun2.Core;

namespace RedDeadRun2;

/// Decides where to go: a course, a random walk or the map waypoint, steered by autopilot
/// or by the camera.
public sealed class Navigator
{
    const uint Cylinder = 0x94FDAE17;

    readonly ModSettings settings;
    readonly RoadGuide guide = new();
    readonly Mover mover;
    readonly ProgressStore store = new(ModSettings.ProgressFile);
    readonly Random random = new();
    readonly LookCamera camera;
    readonly AutopilotLog log = new();
    readonly PathMap pathMap = new();
    readonly Screen screen;
    readonly Stopwatch sinceProgress = Stopwatch.StartNew(), sinceSurface = Stopwatch.StartNew();

    bool autopilot;
    CourseProgress? course;
    Vector3? wander;
    bool wandering;
    readonly Stopwatch sinceWanderTry = Stopwatch.StartNew();
    int blip; // 0 = none
    Vector3 blipAt;
    Vector3 progressFrom;
    int stuck;

    public Navigator(Mover mover, ModSettings settings, Screen screen)
    {
        (this.mover, this.settings, this.screen) = (mover, settings, screen);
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

    static int Me => Natives.Me;
    static Vector3 V(Point p) => Natives.V(p);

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
        mover.Teleport(start, Natives.Heading(V(progress.Next!) - start));
        course = progress;
        ResetStuck();
        screen.Notice($"{chosen.Name}: waypoint {progress.Index + 1} of {chosen.WayPointList.Count}.");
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
        screen.Notice(place.Name);
    }

    public void StopCourse()
    {
        course = null;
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

    // --- every tick ----------------------------------------------------------------------

    /// Draws the next checkpoint. Checkpoints count only while following the treadmill on foot.
    public void Update(bool counts)
    {
        Status = "";
        camera.Tick();
        pathMap.Tick();
        var here = Natives.Position(Me);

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

        if (counts && wandering) FindWander(here);
        guide.LookingForSpot = wandering && wander == null;

        if (course?.Next is { } next)
        {
            SetBlip(V(next));
            Status = $"{course.Course.Name}   {course.Index + 1}/{course.Course.WayPointList.Count}";
            float size = (float)next.Range / 2;
            // _DRAW_MARKER, by number: the hook wants texts for the texture, and there is none.
            Function.Call(0x2A32FAA57B937173, Cylinder, next.X, next.Y, next.Z - 1, 0f, 0f, 0f, 0f, 0f, 0f, size, size, 1.5f, 240, 200, 60, 90, false, false, 2, false, 0, 0, false);
        }
        else if (wander is { } to)
        {
            SetBlip(to);
            Status = $"Wandering, {UnitText.Distance(Natives.Flat(here, to), settings.Units)} to go";
        }
        else ClearBlip();
    }

    /// Until a road is found, the autopilot follows the one it is on.
    void FindWander(Vector3 here)
    {
        if (wander is { } to && Natives.Flat(here, to) >= 20) return;
        wander = null;
        if (sinceWanderTry.ElapsedMilliseconds < 500) return;
        sinceWanderTry.Restart();
        wander = guide.RandomSpot(here, random);
    }

    /// Moves the character for this frame.
    public void Steer(PaceSelector pace)
    {
        Vector3? target = null;
        bool offRoad = false;
        if (Autopilot) target = Target(out offRoad);
        if (!Autopilot) // not else: arriving switches it off
        {
            ResetStuck();
            mover.Towards(Natives.Direction(LookCamera.GameHeading), pace);
            return;
        }

        var here = Natives.Position(Me);
        Vector3 aim;
        bool guided = false;
        if (target is { } straight && offRoad)
        {
            aim = straight;
            mover.Towards(aim - here, pace);
        }
        else if ((target == null || settings.WalkOn != WalkOn.Direct) && guide.TryGetPoint(here, target, pace.GameMps, out aim))
        {
            mover.Along(aim, pace);
            guided = true;
        }
        else if (target is { } end)
        {
            if (end.Z == 0) end.Z = here.Z;
            bool far = Natives.Flat(here, end) > 40;
            aim = Natives.OnGround(far ? here + Natives.Level(end - here) * 40f : end, far ? 50 : 5);
            mover.Along(aim, pace);
            if (settings.WalkOn != WalkOn.Direct && guide.Problem != "") Status += $"   ({guide.Problem})";
        }
        else
        {
            Status = $"Autopilot: {guide.Problem}. Steer with the camera";
            ResetStuck();
            mover.Towards(Natives.Direction(LookCamera.GameHeading), pace);
            return;
        }
        Status = "Autopilot   " + Status;
        log.Sample(() => FormattableString.Invariant(
            $"at ({here.X:0.0}, {here.Y:0.0}, {here.Z:0.0}) facing {Natives.Facing(Me):0}, aim ({aim.X:0.0}, {aim.Y:0.0}, {aim.Z:0.0}) {Natives.Flat(here, aim):0.0} m, {guide.State}, {mover.State}, blend {pace.Blend:0.00} for {pace.GameMps:0.0} m/s, stuck {stuck}, {Status.Trim()}"));
        if (guided && sinceSurface.ElapsedMilliseconds >= 3000)
        {
            sinceSurface.Restart();
            log.Event(guide.Surface());
        }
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
        if (wander != null) return wander;
        if (wandering || !MAP.IS_WAYPOINT_ACTIVE())
        {
            Status = wandering ? "Looking for somewhere to go" : "Following the road";
            return null;
        }
        // A waypoint has no height. 0 = unknown.
        var target = MAP._GET_WAYPOINT_COORDS();
        target.Z = 0;
        if (Natives.Flat(Natives.Position(Me), target) < 15)
        {
            MAP.SET_WAYPOINT_OFF();
            Autopilot = false;
            screen.Notice("You have arrived.");
            return null;
        }
        Status = "To your waypoint";
        return target;
    }

    // --- getting unstuck -----------------------------------------------------------------

    void ResetStuck()
    {
        stuck = 0;
        sinceProgress.Restart();
        progressFrom = Natives.Position(Me);
    }

    /// Autopilot only: after about 12 s without getting anywhere, hop a few metres ahead.
    void Unstick(Vector3 here, Vector3 aim, PaceSelector pace)
    {
        if (sinceProgress.Elapsed.TotalSeconds < 4) return;
        // The slowest belt speed covers less than a metre in 4 s, so judge by the pace.
        double expected = 4 * pace.GameMps;
        bool moved = Natives.Flat(here, progressFrom) > expected * 0.25;
        sinceProgress.Restart();
        progressFrom = here;
        stuck = moved ? 0 : stuck + 1;
        if (stuck > 0) log.Event($"not getting anywhere ({stuck} of 3)");
        if (stuck < 3) return;
        stuck = 0;
        if (Natives.Flat(aim, here) < 0.5f) return;
        var hop = here + Natives.Level(aim - here) * 6f;
        if (Natives.SafePosition(hop, out var safe) && Natives.Flat(safe, here) < 20) hop = safe;
        else hop = Natives.OnGround(hop, 3); // not from higher, or a tunnel's roof would count
        mover.Halt();
        ENTITY.SET_ENTITY_COORDS_NO_OFFSET(Me, hop.X, hop.Y, hop.Z + 1, false, false, false); // its middle, a metre up
        log.Event(FormattableString.Invariant($"hopped to ({hop.X:0.0}, {hop.Y:0.0}, {hop.Z:0.0})"));
        progressFrom = hop;
    }

    // --- the map -------------------------------------------------------------------------

    void SetBlip(Vector3 at)
    {
        if (blip != 0 && MAP.DOES_BLIP_EXIST(blip) && Natives.Flat(blipAt, at) < 0.1f) return;
        ClearBlip();
        blip = MAP.BLIP_ADD_FOR_COORDS(Natives.Hash("BLIP_STYLE_CHECKPOINT_CHALLENGE"), at.X, at.Y, at.Z);
        blipAt = at;
    }

    unsafe void ClearBlip()
    {
        if (blip == 0) return;
        long gone = blip;
        if (MAP.DOES_BLIP_EXIST(blip)) MAP.REMOVE_BLIP((int*)&gone);
        blip = 0;
    }
}
