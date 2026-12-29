using System;
using System.Diagnostics;
using System.Threading;
using GTA;
using GTA.Native;
using GTRunIV.Core;

namespace GTRunIV;

/// Walks the player's character, and puts everything back afterwards.
public sealed class Mover
{
    readonly ModSettings settings;
    Ped? teleporting; // frozen, with the screen faded out
    Ped? carrying; // the character with our movement task and safety settings
    bool alongPath;
    readonly Stopwatch sinceTask = Stopwatch.StartNew(), sinceMoving = Stopwatch.StartNew();
    float taskHeading;
    int taskState;
    Vector3 taskTarget, taskFrom;

    public Mover(ModSettings settings) => this.settings = settings;

    static Ped Me => Natives.Me;

    /// False whenever the game has something else for the character to do, including while it loads.
    public static bool CanMove =>
        Natives.Player.isPlaying && Me is { } me && me.isAlive && !me.isInVehicle() && !Busy(me) && Natives.Player.CanControlCharacter;

    static bool Busy(Ped p) =>
        p.isGettingIntoAVehicle || p.isRagdoll || p.isGettingUp || p.isInAir || Function.Call<bool>("IS_PLAYER_CLIMBING", Natives.Player.Index);

    /// For the log.
    public string State => FormattableString.Invariant($"task {(alongPath ? "path" : "straight")} {sinceTask.Elapsed.TotalSeconds:0.0} s, moving {Speed:0.0} m/s");

    static double Speed
    {
        get
        {
            var v = Me.Velocity;
            return Math.Sqrt(v.X * v.X + v.Y * v.Y);
        }
    }

    public bool SwitchedCharacter => carrying != null && carrying != Me;

    /// Straight ahead in a direction, over any ground.
    public void Towards(Vector3 direction, PaceSelector pace)
    {
        direction.Z = 0;
        if (direction.Length() < 0.01f) return;
        direction.Normalize();
        float heading = Natives.Heading(direction);
        double turn = Math.Abs(Angle.Difference(heading, taskHeading));
        float left = Natives.Flat(Me.Position, taskTarget);
        if (NeedsTask(false, pace, turn >= 3 || left < 20 || left > 80))
        {
            taskHeading = heading;
            taskTarget = Me.Position + direction * 60f;
            Function.Call("TASK_GO_STRAIGHT_TO_COORD", Me, taskTarget.X, taskTarget.Y, taskTarget.Z, pace.MoveState, -1); // -1 = no time limit
        }
        Apply(pace);
    }

    /// To a point some way ahead, walking around obstacles.
    public void Along(Vector3 point, PaceSelector pace)
    {
        // In GTA V the character sometimes went round in circles after 20 m of a long way, so ask again before that.
        bool stale = Natives.Flat(taskFrom, taskTarget) > 25 && Natives.Flat(Me.Position, taskFrom) > 14;
        if (NeedsTask(true, pace, Natives.Flat(point, taskTarget) > 1 || stale))
        {
            (taskTarget, taskFrom) = (point, Me.Position);
            // No stop: keep walking while the game works out the path to the next point.
            Function.Call("TASK_FOLLOW_NAV_MESH_TO_COORD_NO_STOP", Me, point.X, point.Y, point.Z, pace.MoveState, -1, 1f);
        }
        Apply(pace);
    }

    /// Restarting a task makes the animation stutter, so do it only for a reason: something
    /// changed, or the character stands still, as when the game has dropped the task.
    bool NeedsTask(bool path, PaceSelector pace, bool moved)
    {
        if (carrying != null)
        {
            if (Speed > pace.GameMps * 0.25) sinceMoving.Restart();
            if (sinceTask.ElapsedMilliseconds < (path ? 700 : 200)) return false;
            bool stands = sinceMoving.ElapsedMilliseconds > 1500 && sinceTask.ElapsedMilliseconds > 1500;
            if (!stands && !moved && path == alongPath && pace.MoveState == taskState) return false;
        }
        else sinceMoving.Restart();
        carrying = Me;
        alongPath = path;
        sinceTask.Restart();
        taskState = pace.MoveState;
        return true;
    }

    /// Everything that has to be repeated every frame.
    void Apply(PaceSelector pace)
    {
        var player = Natives.Player;
        player.NeverGetsTired = true;
        player.IgnoredByEveryone = settings.PeopleIgnoreMe;
        Me.PreventRagdoll = settings.NoRagdoll;
        if (settings.NoWantedLevel && player.WantedLevel > 0) player.WantedLevel = 0;
        SetRate(Me, pace.Rate);
    }

    static void SetRate(Ped ped, float rate) => Function.Call("SET_CHAR_MOVE_ANIM_SPEED_MULTIPLIER", ped, rate);

    /// Stops our movement and puts the game's own behaviour back. While the character is falling,
    /// climbing or getting into a car this does nothing, so as not to interrupt: keep calling it.
    public void Halt(bool evenIfBusy = false)
    {
        if (carrying == null) return;
        if (carrying.Exists())
        {
            bool busy = carrying.isAlive && Busy(carrying);
            if (busy && !evenIfBusy) return;
            if (!busy && carrying.isAlive && !carrying.isInVehicle()) carrying.Task.ClearAll();
            PutBack(carrying);
        }
        carrying = null;
    }

    static void PutBack(Ped ped)
    {
        SetRate(ped, 1);
        ped.PreventRagdoll = false;
        Natives.Player.IgnoredByEveryone = false;
        Natives.Player.NeverGetsTired = false;
    }

    /// Undoes what this mod left behind if it was reloaded in the middle of a walk or a teleport. ScriptHookDotNet
    /// ends a script without telling it, so that is done by the next one, in its first Tick.
    public static void CleanUp()
    {
        PutBack(Me);
        Me.FreezePosition = false;
        if (Function.Call<bool>("IS_SCREEN_FADED_OUT")) Game.FadeScreenIn(300);
    }

    /// Moves the character to the nearest place to stand and waits for the ground to load.
    /// Only call this from Tick. wait: the script's Wait.
    public void Teleport(Vector3 to, float heading, Action<int> wait)
    {
        Halt(evenIfBusy: true);
        var ped = Me;
        teleporting = ped;
        try
        {
            Game.FadeScreenOut(300);
            wait(350);
            ped.FreezePosition = true;
            ped.Position = to;
            ped.Heading = heading;
            World.LoadEnvironmentNow(to);
            var clock = Stopwatch.StartNew();
            float ground;
            while (!(Natives.Ground(to, 4, out ground) && Math.Abs(ground - to.Z) < 10) && clock.ElapsedMilliseconds < 5000)
            {
                Function.Call("REQUEST_COLLISION_AT_POSN", to.X, to.Y, to.Z);
                wait(0);
            }
            if (Math.Abs(ground - to.Z) < 10) to.Z = ground;
            // The places are in the middle of a road.
            if (Natives.SafePosition(to, true, out var safe) && Natives.Flat(safe, to) < 25 && Math.Abs(safe.Z - to.Z) < 5) to = Natives.OnGround(safe, 2);
            ped.Position = to;
            ped.Heading = heading;
            Function.Call("SET_CAM_BEHIND_PED", ped);
        }
        catch (ThreadAbortException) { throw; } // being unloaded: the game can no longer be called
        catch (Exception) { EndTeleport(); throw; }
        EndTeleport();
    }

    void EndTeleport()
    {
        if (teleporting == null) return;
        if (teleporting.Exists()) teleporting.FreezePosition = false;
        teleporting = null;
        Game.FadeScreenIn(300);
    }
}
