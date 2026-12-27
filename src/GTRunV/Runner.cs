using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using GTRunV.Core;

namespace GTRunV;

/// Moves the player on foot at the treadmill's pace.
public sealed class Runner : Script
{
    readonly ModSettings settings = ModSettings.Load();
    readonly BridgeClient bridge;
    readonly ModMenu menu;
    readonly PaceSelector pace = new();
    readonly HashSet<Keys> held = new();
    readonly Stopwatch frame = Stopwatch.StartNew(); // real time, like the treadmill's distance
    Trip trip = new();
    bool active;

    Ped? mover; // the character carrying our movement task and safety settings
    int taskAt;
    float taskHeading;
    Vector3 taskTarget;

    public Runner()
    {
        bridge = new BridgeClient(settings.BridgePort);
        menu = new ModMenu(settings, SetActive);
        Tick += OnTick;
        KeyDown += OnKeyDown;
        KeyUp += (_, e) => held.Remove(e.KeyCode);
        Aborted += (_, _) => { bridge.Dispose(); Halt(); };
        Notification.PostTicker($"GTRunV loaded. {settings.ToggleKey}: follow the treadmill. {settings.MenuKey}: menu.", true);
        if (settings.Problem != null) Notification.PostTicker("GTRunV: " + settings.Problem, true);
    }

    static Ped Me => Game.Player.Character;

    /// False whenever the game has something else for the character to do.
    static bool CanMove(Ped p) =>
        p.IsAlive && !p.IsInVehicle() && !Busy(p) && Game.Player.CanControlCharacter && !Game.IsCutsceneActive;

    static bool Busy(Ped p) =>
        p.IsEnteringVehicle || p.IsJumpingOutOfVehicle || p.IsRagdoll || p.IsGettingUp || p.IsFalling
        || p.IsClimbing || p.IsClimbingLadder || p.IsVaulting || p.IsInParachuteFreeFall
        || p.ParachuteState > ParachuteState.None;

    void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.KeyCode == settings.StopKey) { SetActive(false); return; }
        if (!held.Add(e.KeyCode)) return; // Windows repeats a held key
        if (e.KeyCode == settings.ToggleKey) SetActive(!active);
        else if (e.KeyCode == settings.MenuKey) menu.Toggle();
    }

    void SetActive(bool on)
    {
        if (on && !active) trip = new Trip();
        active = on;
        if (!on) Halt();
    }

    void OnTick(object sender, EventArgs e)
    {
        double elapsed = frame.Elapsed.TotalSeconds;
        frame.Restart();
        menu.Process(active);
        if (mover != null && mover != Me) Halt(); // switched to another character
        if (!active)
        {
            Halt(); // finishes a halt that had to wait
            return;
        }

        var data = bridge.Current;
        bool canMove = CanMove(Me);
        double mps = data?.SpeedMps ?? 0;
        pace.Update(canMove ? mps * PaceSelector.MphPerMps : 0);
        trip.Update(data?.DistanceM, mps > 0, elapsed);

        if (pace.Gait == Gait.Stopped) Halt(); // normal controls work while the belt is stopped
        else Move();
        if (settings.ShowHud) DrawHud(data, canMove);
    }

    void Move()
    {
        Game.DisableControlThisFrame(GTA.Control.MoveLeftRight);
        Game.DisableControlThisFrame(GTA.Control.MoveUpDown);
        Game.DisableControlThisFrame(GTA.Control.Sprint);
        Game.DisableControlThisFrame(GTA.Control.Jump);
        Function.Call(Hash.RESTORE_PLAYER_STAMINA, Game.Player, 1f);

        Game.Player.Wanted.SetEveryoneIgnorePlayer(settings.PeopleIgnoreMe);
        Me.CanRagdoll = !settings.NoRagdoll;
        if (settings.NoWantedLevel) Function.Call(Hash.CLEAR_PLAYER_WANTED_LEVEL, Game.Player);

        Steer(GameplayCamera.Direction);
        Function.Call(Hash.SET_PED_DESIRED_MOVE_BLEND_RATIO, Me, pace.Blend);
        Function.Call(Hash.SET_PED_MOVE_RATE_OVERRIDE, Me, pace.Rate);
    }

    /// Restarts the task only when the direction changes, the target gets close or the game
    /// has dropped it, because restarting it too often makes the animation stutter.
    void Steer(Vector3 direction)
    {
        direction.Z = 0;
        if (direction.Length() < 0.01f) return;
        direction.Normalize();
        float heading = direction.ToHeading();
        if (mover != null)
        {
            if (Game.GameTime - taskAt < 200) return;
            float turn = Math.Abs(((heading - taskHeading) % 360 + 540) % 360 - 180);
            float left = Me.Position.DistanceTo2D(taskTarget);
            bool running = Me.GetScriptTaskStatus(ScriptTaskNameHash.GoStraightToCoord)
                is not (ScriptTaskStatus.Vacant or ScriptTaskStatus.Finished);
            if (running && turn < 3f && left > 20f && left < 80f) return;
        }
        mover = Me;
        taskAt = Game.GameTime;
        taskHeading = heading;
        taskTarget = Me.Position + direction * 60f;
        // -1 = no time limit; 40000 = no particular final heading.
        Function.Call(Hash.TASK_GO_STRAIGHT_TO_COORD, Me, taskTarget.X, taskTarget.Y, taskTarget.Z,
            pace.Blend, -1, 40000f, 0f);
    }

    /// Stops our movement and puts the game's own behaviour back. While the character is falling,
    /// climbing or getting into a car this does nothing, so as not to interrupt; OnTick calls again.
    void Halt()
    {
        if (mover == null) return;
        if (mover.Exists() && mover.IsAlive)
        {
            if (Busy(mover)) return;
            if (!mover.IsInVehicle()) mover.Task.ClearAll();
            mover.CanRagdoll = true;
        }
        Game.Player.Wanted.SetEveryoneIgnorePlayer(false);
        mover = null;
    }

    void DrawHud(Telemetry? data, bool canMove)
    {
        string status =
            !bridge.Connected ? "Bridge not running" :
            data == null ? "No signal from treadmill" :
            !canMove ? "Waiting until you can walk" :
            pace.Gait == Gait.Stopped ? "Belt stopped" : pace.Gait.ToString();
        double mps = data?.SpeedMps ?? 0;
        string text = $"{UnitText.Speed(mps, settings.Units)}   {UnitText.Pace(mps, settings.Units)}\n" +
                      $"{UnitText.Distance(trip.Metres, settings.Units)}   {UnitText.Duration(trip.MovingSeconds)}\n{status}";
        new TextElement(text, new PointF(30, 30), 0.5f, Color.White, GTA.UI.Font.ChaletLondon, Alignment.Left, true, true).Draw();
    }
}
