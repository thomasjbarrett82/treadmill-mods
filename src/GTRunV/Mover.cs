using System;
using GTA;
using GTA.Math;
using GTA.Native;
using GTRunV.Core;

namespace GTRunV;

/// Walks the player's character, and puts everything back afterwards.
public sealed class Mover
{
    readonly ModSettings settings;
    Ped? teleporting; // frozen, with the screen faded out
    Ped? carrying; // the character with our movement task and safety settings
    bool alongPath;
    int taskAt;
    float taskHeading;
    float taskBlend;
    Vector3 taskTarget, taskFrom;

    public Mover(ModSettings settings) => this.settings = settings;

    static Ped Me => Game.Player.Character;

    /// False whenever the game has something else for the character to do.
    public static bool CanMove =>
        Me.IsAlive && !Me.IsInVehicle() && !Busy(Me) && Game.Player.CanControlCharacter && !Game.IsCutsceneActive;

    static bool Busy(Ped p) =>
        p.IsEnteringVehicle || p.IsJumpingOutOfVehicle || p.IsRagdoll || p.IsGettingUp || p.IsFalling
        || p.IsClimbing || p.IsClimbingLadder || p.IsVaulting || p.IsInParachuteFreeFall
        || p.ParachuteState > ParachuteState.None;

    /// For the log.
    public string State => FormattableString.Invariant($"task {Me.GetScriptTaskStatus(alongPath ? ScriptTaskNameHash.FollowNavMeshToCoord : ScriptTaskNameHash.GoStraightToCoord)} {(Game.GameTime - taskAt) / 1000.0:0.0} s");

    public bool SwitchedCharacter => carrying != null && carrying != Me;

    /// Straight ahead in a direction, over any ground.
    public void Towards(Vector3 direction, PaceSelector pace)
    {
        direction.Z = 0;
        if (direction.Length() < 0.01f) return;
        direction.Normalize();
        float heading = direction.ToHeading();
        float turn = Math.Abs(((heading - taskHeading) % 360 + 540) % 360 - 180);
        float left = Me.Position.DistanceTo2D(taskTarget);
        if (NeedsTask(false, pace, turn >= 3f || left < 20f || left > 80f))
        {
            taskHeading = heading;
            taskTarget = Me.Position + direction * 60f;
            // -1 = no time limit; 40000 = no particular final heading.
            Function.Call(Hash.TASK_GO_STRAIGHT_TO_COORD, Me, taskTarget.X, taskTarget.Y, taskTarget.Z, pace.Blend, -1, 40000f, 0f);
        }
        Apply(pace);
    }

    /// To a point some way ahead, walking around obstacles.
    public void Along(Vector3 point, PaceSelector pace)
    {
        // On a long way the character sometimes went round in circles after 20 m, so ask again before that.
        bool stale = taskFrom.DistanceTo2D(taskTarget) > 25f && Me.Position.DistanceTo2D(taskFrom) > 14f;
        if (NeedsTask(true, pace, point.DistanceTo2D(taskTarget) > 1f || stale))
        {
            (taskTarget, taskFrom) = (point, Me.Position);
            // NoStopping: keep walking while the game works out the path to the next point.
            // Not KeepToPavements: a character who is not on one yet turns round to the nearest.
            Function.Call(Hash.TASK_FOLLOW_NAV_MESH_TO_COORD, Me, point.X, point.Y, point.Z, pace.Blend, -1, 1f, (int)FollowNavMeshFlags.NoStopping, 40000f);
        }
        Apply(pace);
    }

    /// Restarting a task makes the animation stutter, so do it only for a reason: something
    /// changed, or the game dropped the task.
    bool NeedsTask(bool path, PaceSelector pace, bool moved)
    {
        if (carrying != null)
        {
            if (Game.GameTime - taskAt < (path ? 700 : 200)) return false;
            var status = Me.GetScriptTaskStatus(alongPath ? ScriptTaskNameHash.FollowNavMeshToCoord : ScriptTaskNameHash.GoStraightToCoord);
            bool running = status is not (ScriptTaskStatus.Vacant or ScriptTaskStatus.Finished);
            if (running && !moved && path == alongPath && pace.Blend == taskBlend) return false;
        }
        carrying = Me;
        alongPath = path;
        taskAt = Game.GameTime;
        taskBlend = pace.Blend;
        return true;
    }

    /// Everything that has to be repeated every frame.
    void Apply(PaceSelector pace)
    {
        Game.DisableControlThisFrame(Control.MoveLeftRight);
        Game.DisableControlThisFrame(Control.MoveUpDown);
        Game.DisableControlThisFrame(Control.Sprint);
        Game.DisableControlThisFrame(Control.Jump);
        Function.Call(Hash.RESTORE_PLAYER_STAMINA, Game.Player, 1f);

        Game.Player.Wanted.SetEveryoneIgnorePlayer(settings.PeopleIgnoreMe);
        Me.CanRagdoll = !settings.NoRagdoll;
        if (settings.NoWantedLevel) Function.Call(Hash.CLEAR_PLAYER_WANTED_LEVEL, Game.Player);

        Function.Call(Hash.SET_PED_DESIRED_MOVE_BLEND_RATIO, Me, pace.Blend);
        Function.Call(Hash.SET_PED_MOVE_RATE_OVERRIDE, Me, pace.Rate);
    }

    /// Stops our movement and puts the game's own behaviour back. While the character is falling,
    /// climbing or getting into a car this does nothing, so as not to interrupt: keep calling it.
    public void Halt(bool evenIfBusy = false)
    {
        if (carrying == null) return;
        if (carrying.Exists())
        {
            bool busy = carrying.IsAlive && Busy(carrying);
            if (busy && !evenIfBusy) return;
            if (!busy && carrying.IsAlive && !carrying.IsInVehicle()) carrying.Task.ClearAll();
            carrying.CanRagdoll = true;
        }
        Game.Player.Wanted.SetEveryoneIgnorePlayer(false);
        carrying = null;
    }

    /// Moves the character somewhere else on the map and waits for the ground to load.
    /// Only call this from Tick.
    public void Teleport(Vector3 to, float heading)
    {
        Halt();
        var ped = Me;
        teleporting = ped;
        try
        {
            GTA.UI.Screen.FadeOut(300);
            Script.Wait(350);
            ped.IsPositionFrozen = true;
            ped.Position = to;
            ped.Heading = heading;
            int start = Game.GameTime;
            while (Game.GameTime - start < 5000)
            {
                Function.Call(Hash.REQUEST_COLLISION_AT_COORD, to.X, to.Y, to.Z);
                if (Function.Call<bool>(Hash.HAS_COLLISION_LOADED_AROUND_ENTITY, ped)) break;
                Script.Wait(0);
            }
            if (World.GetGroundHeight(to + new Vector3(0, 0, 3f), out float ground, GetGroundHeightMode.Normal) && Math.Abs(ground - to.Z) < 10f)
                ped.Position = new Vector3(to.X, to.Y, ground);
            GameplayCamera.RelativeHeading = 0f;
        }
        finally
        {
            EndTeleport();
        }
    }

    void EndTeleport()
    {
        if (teleporting == null) return;
        if (teleporting.Exists()) teleporting.IsPositionFrozen = false;
        teleporting = null;
        GTA.UI.Screen.FadeIn(300);
    }

    /// The script is being unloaded, perhaps halfway through a teleport or a fall.
    public void Abort()
    {
        EndTeleport();
        Halt(evenIfBusy: true);
    }
}
