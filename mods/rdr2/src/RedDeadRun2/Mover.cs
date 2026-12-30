using System;
using System.Diagnostics;
using RDR2;
using RDR2.Math;
using RDR2.Native;
using RedDeadRun2.Core;

namespace RedDeadRun2;

/// Walks the player's character, and puts everything back afterwards.
public sealed class Mover
{
    // The game's numbers for our two movement tasks.
    const uint StraightTask = 0x7D8F4411, PathTask = 0x2A89B8A7;

    readonly ModSettings settings;
    int teleporting; // the character while frozen, with the screen faded out. 0 = none
    int carrying; // the character with our movement task and safety settings. 0 = none
    bool alongPath;
    readonly Stopwatch sinceTask = Stopwatch.StartNew(), sinceMoving = Stopwatch.StartNew();
    float taskHeading, taskBlend;
    Vector3 taskTarget, taskFrom;

    public Mover(ModSettings settings) => this.settings = settings;

    /// False whenever the game has something else for the character to do.
    public static bool CanMove
    {
        get
        {
            int me = Natives.Me;
            return !PED.IS_PED_DEAD_OR_DYING(me, true) && !OnSomething(me) && !Busy(me) && PLAYER.IS_PLAYER_CONTROL_ON(Natives.Player);
        }
    }

    /// On a horse, or in a wagon, boat or train.
    static bool OnSomething(int ped) => PED.IS_PED_ON_MOUNT(ped) || PED.IS_PED_IN_ANY_VEHICLE(ped, false);

    static bool Busy(int p) =>
        PED.IS_PED_GETTING_INTO_A_VEHICLE(p) || PED.IS_PED_RAGDOLL(p) || TASK.IS_PED_GETTING_UP(p) || PED.IS_PED_FALLING(p)
        || PED.IS_PED_CLIMBING(p) || PED.IS_PED_VAULTING(p) || PED.IS_PED_JUMPING(p) || PED.IS_PED_SWIMMING(p)
        || PED.IS_PED_HOGTIED(p) || PED.IS_PED_BEING_HOGTIED(p) || PED.IS_PED_LASSOED(p) || PED.IS_PED_INCAPACITATED(p)
        || PED.IS_PED_IN_COVER(p, false, false) || PED.IS_PED_USING_ANY_SCENARIO(p);

    /// 0 = about to start, 1 = running, 7 = not there, 8 = finished.
    int TaskStatus => TASK.GET_SCRIPT_TASK_STATUS(Natives.Me, alongPath ? PathTask : StraightTask, true);

    /// For the log.
    public string State => FormattableString.Invariant($"task {(alongPath ? "path" : "straight")} status {TaskStatus} {sinceTask.Elapsed.TotalSeconds:0.0} s, moving {Speed:0.0} m/s");

    static double Speed
    {
        get
        {
            var v = ENTITY.GET_ENTITY_VELOCITY(Natives.Me, 0);
            return Math.Sqrt(v.X * v.X + v.Y * v.Y);
        }
    }

    /// The story changes between characters.
    public bool SwitchedCharacter => carrying != 0 && carrying != Natives.Me;

    /// Straight ahead in a direction, over any ground.
    public void Towards(Vector3 direction, PaceSelector pace)
    {
        direction = Natives.Level(direction);
        if (direction.X == 0 && direction.Y == 0) return;
        int me = Natives.Me;
        var here = Natives.Position(me);
        float heading = Natives.Heading(direction);
        double turn = Math.Abs(Angle.Difference(heading, taskHeading));
        float left = Natives.Flat(here, taskTarget);
        if (NeedsTask(false, pace, turn >= 3 || left < 20 || left > 80))
        {
            taskHeading = heading;
            taskTarget = here + direction * 60f;
            // -1 = no time limit; 40000 = no particular final heading.
            TASK.TASK_GO_STRAIGHT_TO_COORD(me, taskTarget.X, taskTarget.Y, taskTarget.Z, pace.Blend, -1, 40000f, 0f, 0);
        }
        Apply(pace);
    }

    /// To a point some way ahead, walking around obstacles.
    public void Along(Vector3 point, PaceSelector pace)
    {
        int me = Natives.Me;
        var here = Natives.Position(me);
        // In GTA V the character sometimes went round in circles after 20 m of a long way, so ask again before that.
        bool stale = Natives.Flat(taskFrom, taskTarget) > 25 && Natives.Flat(here, taskFrom) > 14;
        if (NeedsTask(true, pace, Natives.Flat(point, taskTarget) > 1 || stale))
        {
            (taskTarget, taskFrom) = (point, here);
            const int NoStopping = 1; // keep walking while the game works out the path to the next point
            TASK.TASK_FOLLOW_NAV_MESH_TO_COORD(me, point.X, point.Y, point.Z, pace.Blend, -1, 1f, NoStopping, 40000f);
        }
        Apply(pace);
    }

    /// Restarting a task makes the animation stutter, so do it only for a reason: something changed, or the character
    /// stands still. That is waited for longer while the game says that the task is running.
    bool NeedsTask(bool path, PaceSelector pace, bool moved)
    {
        if (carrying != 0)
        {
            if (Speed > pace.GameMps * 0.25) sinceMoving.Restart();
            if (sinceTask.ElapsedMilliseconds < (path ? 700 : 200)) return false;
            int patience = TaskStatus is 0 or 1 ? 2000 : 700;
            bool stands = sinceMoving.ElapsedMilliseconds > patience && sinceTask.ElapsedMilliseconds > patience;
            if (!stands && !moved && path == alongPath && pace.Blend == taskBlend) return false;
        }
        else sinceMoving.Restart();
        carrying = Natives.Me;
        alongPath = path;
        sinceTask.Restart();
        taskBlend = pace.Blend;
        return true;
    }

    /// Everything that has to be repeated every frame.
    void Apply(PaceSelector pace)
    {
        int me = Natives.Me, player = Natives.Player;
        // Any of these would end the task.
        Natives.Disable(eInputType.MoveLR);
        Natives.Disable(eInputType.MoveUD);
        Natives.Disable(eInputType.Sprint);
        Natives.Disable(eInputType.Jump);
        PLAYER.RESTORE_PLAYER_STAMINA(player, 1f);
        PLAYER.SET_EVERYONE_IGNORE_PLAYER(player, settings.PeopleIgnoreMe);
        PLAYER._SET_DISABLE_PLAYER_WANTED_LEVEL(player, settings.NoWantedLevel);
        PED.SET_PED_CAN_RAGDOLL(me, !settings.NoRagdoll);
        // The game slows people down in camps and buildings, so set the limits as well.
        PED.SET_PED_MIN_MOVE_BLEND_RATIO(me, pace.Blend);
        PED.SET_PED_MAX_MOVE_BLEND_RATIO(me, pace.Blend);
        TASK.SET_PED_DESIRED_MOVE_BLEND_RATIO(me, pace.Blend);
        PED.SET_PED_MOVE_RATE_OVERRIDE(me, pace.Rate);
    }

    /// Stops our movement and puts the game's own behaviour back. While the character is falling,
    /// climbing or mounting a horse this does nothing, so as not to interrupt: keep calling it.
    public void Halt(bool evenIfBusy = false)
    {
        if (carrying == 0) return;
        if (ENTITY.DOES_ENTITY_EXIST(carrying))
        {
            bool alive = !PED.IS_PED_DEAD_OR_DYING(carrying, true), busy = alive && Busy(carrying);
            if (busy && !evenIfBusy) return;
            if (alive && !busy && !OnSomething(carrying)) TASK.CLEAR_PED_TASKS(carrying, true, true);
            PED.SET_PED_CAN_RAGDOLL(carrying, true);
            PED.SET_PED_MIN_MOVE_BLEND_RATIO(carrying, 0);
            PED.SET_PED_MAX_MOVE_BLEND_RATIO(carrying, 3);
            PED.SET_PED_MOVE_RATE_OVERRIDE(carrying, 1);
        }
        PLAYER.SET_EVERYONE_IGNORE_PLAYER(Natives.Player, false);
        PLAYER._SET_DISABLE_PLAYER_WANTED_LEVEL(Natives.Player, false);
        carrying = 0;
    }

    /// Moves the character to the road nearest to a place and waits for the ground to load.
    /// Only call this from Tick.
    public void Teleport(Vector3 to, float heading)
    {
        Halt(evenIfBusy: true);
        teleporting = Natives.Me;
        try
        {
            CAM.DO_SCREEN_FADE_OUT(300);
            Script.Wait(350);
            ENTITY.FREEZE_ENTITY_POSITION(teleporting, true);
            Put(to, heading);
            // The place is a building. The roads around it load after the character is there.
            var clock = Stopwatch.StartNew();
            var roads = new GameRoads();
            RoadNode? road = null;
            while (road == null && clock.ElapsedMilliseconds < 3000)
            {
                Script.Wait(0);
                bool loaded = GameRoads.Request(to.X - 100, to.Y - 100, to.X + 100, to.Y + 100);
                road = System.Linq.Enumerable.FirstOrDefault(roads.Near(to.X, to.Y, null));
                if (road != null && Natives.Flat(new Vector3(road.X, road.Y, 0), to) > 150) road = null; // that of the place left behind
                if (loaded && road == null && clock.ElapsedMilliseconds > 1000) break;
            }
            if (road != null)
            {
                to = new Vector3(road.X, road.Y, road.Z);
                Put(to, heading);
            }
            clock.Restart();
            float ground;
            while (!(Natives.Ground(to, 4, out ground) && Math.Abs(ground - to.Z) < 10 && ENTITY.HAS_COLLISION_LOADED_AROUND_ENTITY(teleporting)) && clock.ElapsedMilliseconds < 5000)
            {
                STREAMING.REQUEST_COLLISION_AT_COORD(to.X, to.Y, to.Z);
                Script.Wait(0);
            }
            if (Math.Abs(ground - to.Z) < 10) to.Z = ground;
            Put(to, heading);
            CAM.SET_GAMEPLAY_CAM_RELATIVE_HEADING(0, 1);
        }
        finally { EndTeleport(); }
    }

    /// The game places a character by its middle, a metre above the ground.
    void Put(Vector3 feet, float heading)
    {
        ENTITY.SET_ENTITY_COORDS_NO_OFFSET(teleporting, feet.X, feet.Y, feet.Z + 1, false, false, false);
        ENTITY.SET_ENTITY_HEADING(teleporting, heading);
    }

    void EndTeleport()
    {
        if (teleporting == 0) return;
        if (ENTITY.DOES_ENTITY_EXIST(teleporting)) ENTITY.FREEZE_ENTITY_POSITION(teleporting, false);
        teleporting = 0;
        CAM.DO_SCREEN_FADE_IN(300);
    }

    /// The script is being unloaded, perhaps halfway through a teleport or a fall.
    public void Abort()
    {
        EndTeleport();
        Halt(evenIfBusy: true);
    }
}
