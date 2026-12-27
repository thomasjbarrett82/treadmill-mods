// Throwaway test mod: can the player be moved on foot at a chosen speed? No treadmill involved.
//
//   Home            start / stop moving (runs where the camera looks)
//   PageUp/PageDown target speed +/- 0.5 mph
//   Backslash       switch between exact and lively speeds
//   Delete          automatic speed test on the Sandy Shores runway; results go to a CSV
//   End             stop everything
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Forms;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;

public class LocomotionSpike : Script
{
    const float MpsPerMph = 0.44704f;
    const float MinRate = 0.1f, MaxRate = 1.5f;

    // Measured at rate 1 (results-2026-12-26.csv). The game has only these three gaits, and
    // speed is the gait's own speed times the rate, so no feedback loop is needed.
    const float WalkMph = 3.89f, RunMph = 10.61f, SprintMph = 15.78f;

    // Position from GTBikeV's destination list. The heading is approximate.
    static readonly Vector3 Runway = new Vector3(1747f, 3273.7f, 41.1f);
    const float RunwayHeading = 105f;

    bool moving;
    float targetMph = 2f;
    bool lively;
    float taskHeading;
    int taskAt = int.MinValue;
    Vector3 taskTarget;
    readonly Queue<KeyValuePair<int, Vector3>> trail = new Queue<KeyValuePair<int, Vector3>>();

    public LocomotionSpike()
    {
        Tick += OnTick;
        KeyDown += OnKeyDown;
        Aborted += (s, e) => StopMoving();
        Notification.PostTicker("GTRunV speed test loaded. Home: move. Delete: automatic test.", true);
    }

    static Ped Me => Game.Player.Character;
    static bool OnFoot => Me.IsAlive && !Me.IsInVehicle();

    void OnKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.KeyCode)
        {
            case Keys.Home:
                if (moving) StopMoving();
                else if (OnFoot) { trail.Clear(); moving = true; }
                break;
            case Keys.PageUp: targetMph = Math.Min(targetMph + 0.5f, 12f); break;
            case Keys.PageDown: targetMph = Math.Max(targetMph - 0.5f, 0.5f); break;
            case Keys.End: StopMoving(); break;
            case Keys.OemPipe: lively = !lively; break;
            case Keys.Delete:
                if (OnFoot) sweepRequested = true;
                break;
        }
    }

    bool sweepRequested;

    void OnTick(object sender, EventArgs e)
    {
        if (sweepRequested)
        {
            sweepRequested = false;
            StopMoving();
            try { Sweep(); }
            finally { StopMoving(); }
            return;
        }
        if (!moving) return;
        if (!OnFoot) { StopMoving(); return; }

        float blend = targetMph <= 4.05f ? 1f : targetMph < 7.95f ? 2f : 3f;
        float natural = blend == 1f ? WalkMph : blend == 2f ? RunMph : SprintMph;
        float gameMph = lively ? LivelyMph(targetMph) : targetMph;
        float rate = Math.Max(MinRate, Math.Min(MaxRate, gameMph / natural));
        float measured = MeasureSpeed();

        PrepareFrame();
        SteerTowards(GameplayCamera.Direction, blend);
        ApplyTaskSpeed(blend, rate);
        Show($"{(lively ? "LIVELY" : "EXACT")}   treadmill {targetMph:0.0} mph   in game {measured / MpsPerMph:0.0} mph\n" +
             $"{Pace()}   blend {blend:0.0}   rate {rate:0.00}");
    }

    /// Walking is exact. Jogging and sprinting run faster in the game than on the belt,
    /// which keeps the animation at 70% to 100% of its normal speed.
    static float LivelyMph(float belt)
    {
        if (belt <= 4.05f) return belt;
        return belt < 7.95f
            ? 7.4f + (belt - 4.1f) * (9.5f - 7.4f) / (7.9f - 4.1f)
            : 12.7f + (belt - 8f) * (15.8f - 12.7f) / (12f - 8f);
    }

    // --- moving the player ---------------------------------------------------------------

    static void PrepareFrame()
    {
        foreach (var c in new[] { GTA.Control.MoveLeftRight, GTA.Control.MoveUpDown, GTA.Control.Sprint, GTA.Control.Jump })
            Game.DisableControlThisFrame(c);
        Function.Call(Hash.RESTORE_PLAYER_STAMINA, Game.Player, 1f);
    }

    /// Re-issue the walking task only when the direction changes or the target gets close,
    /// because restarting it too often makes the animation stutter.
    void SteerTowards(Vector3 direction, float blend)
    {
        direction.Z = 0;
        if (direction.Length() < 0.01f) return;
        direction.Normalize();
        float heading = direction.ToHeading();
        float turn = Math.Abs(((heading - taskHeading) % 360 + 540) % 360 - 180);
        bool never = taskAt == int.MinValue;
        if (!never && Game.GameTime - taskAt < 200) return;
        if (!never && turn < 3f && Me.Position.DistanceTo2D(taskTarget) > 20f && Game.GameTime - taskAt < 10000) return;

        taskAt = Game.GameTime;
        taskHeading = heading;
        taskTarget = Me.Position + direction * 60f;
        // 40000 = no particular final heading.
        Function.Call(Hash.TASK_GO_STRAIGHT_TO_COORD, Me, taskTarget.X, taskTarget.Y, taskTarget.Z, blend, -1, 40000f, 0f);
    }

    static void ApplyTaskSpeed(float blend, float rate)
    {
        Function.Call(Hash.SET_PED_DESIRED_MOVE_BLEND_RATIO, Me, blend);
        Function.Call(Hash.SET_PED_MOVE_RATE_OVERRIDE, Me, rate);
    }

    void StopMoving()
    {
        if (!moving && taskAt == int.MinValue) return;
        moving = false;
        taskAt = int.MinValue;
        Function.Call(Hash.RESET_PLAYER_INPUT_GAIT, Game.Player);
        Me.Task.ClearAll();
    }

    // --- measuring -----------------------------------------------------------------------

    /// Horizontal speed over the last half second.
    float MeasureSpeed()
    {
        int now = Game.GameTime;
        trail.Enqueue(new KeyValuePair<int, Vector3>(now, Me.Position));
        while (trail.Count > 2 && now - trail.Peek().Key > 500) trail.Dequeue();
        var oldest = trail.Peek();
        int ms = now - oldest.Key;
        return ms < 50 ? 0f : Me.Position.DistanceTo2D(oldest.Value) / (ms / 1000f);
    }

    static string Pace() =>
        Function.Call<bool>(Hash.IS_PED_SPRINTING, Me) ? "sprint"
        : Function.Call<bool>(Hash.IS_PED_RUNNING, Me) ? "run"
        : Function.Call<bool>(Hash.IS_PED_WALKING, Me) ? "walk" : "still";

    static void Show(string text) =>
        new TextElement(text, new PointF(30, 30), 0.5f, Color.White, GTA.UI.Font.ChaletLondon, Alignment.Left, true, true).Draw();

    // --- the automatic test --------------------------------------------------------------

    void Sweep()
    {
        // Two ways to move the player. Each step is a blend ratio and an animation rate.
        var steps = new List<(string method, float blend, float rate)>();
        for (float b = 0.25f; b <= 3.01f; b += 0.25f) steps.Add(("task", b, 1f));
        foreach (float r in new[] { 0.3f, 0.5f, 0.7f, 1.2f, 1.5f }) steps.Add(("task", 1f, r));
        foreach (float r in new[] { 0.7f, 0.85f, 1.2f, 1.5f }) steps.Add(("task", 2f, r));
        foreach (float r in new[] { 0.8f, 1.2f }) steps.Add(("task", 3f, r));
        for (float b = 0.5f; b <= 3.01f; b += 0.5f) steps.Add(("gait", b, 1f));

        string path = Path.Combine(BaseDirectory, "GTRunV-speed-test.csv");
        var lines = new List<string> { "method,blend,rate,mps,mph,pace,moved_m,note" };
        string lastMethod = null;
        bool cancelled = false;
        var direction = HeadingToDirection(RunwayHeading);

        for (int i = 0; i < steps.Count && !cancelled; i++)
        {
            var s = steps[i];
            // Go back to the start for each group, so no run leaves the runway.
            if (s.method != lastMethod || (s.rate != 1f && steps[i - 1].rate == 1f)) cancelled = !GoToRunway();
            lastMethod = s.method;
            if (cancelled) break;

            int start = Game.GameTime;
            Vector3 from = Me.Position;
            int fromAt = 0;
            while (Game.GameTime - start < 4500)
            {
                if (Game.IsKeyPressed(Keys.End) || !OnFoot) { cancelled = true; break; }
                PrepareFrame();
                if (s.method == "task")
                {
                    SteerTowards(direction, s.blend);
                    ApplyTaskSpeed(s.blend, s.rate);
                }
                else
                {
                    taskAt = start; // so that StopMoving cleans up
                    Function.Call(Hash.SIMULATE_PLAYER_INPUT_GAIT, Game.Player, s.blend, 500, 0f, true, false);
                }
                if (fromAt == 0 && Game.GameTime - start >= 2000) { from = Me.Position; fromAt = Game.GameTime; }
                Show($"Speed test {i + 1} of {steps.Count}   (End stops)\n{s.method}   blend {s.blend:0.00}   rate {s.rate:0.00}   {Pace()}");
                Wait(0);
            }
            if (cancelled || fromAt == 0) break;

            float metres = Me.Position.DistanceTo2D(from);
            float mps = metres / ((Game.GameTime - fromAt) / 1000f);
            lines.Add(string.Format(CultureInfo.InvariantCulture, "{0},{1:0.00},{2:0.00},{3:0.000},{4:0.00},{5},{6:0.00},{7}",
                s.method, s.blend, s.rate, mps, mps / MpsPerMph, Pace(), metres, Me.IsRagdoll ? "ragdoll" : ""));
            File.WriteAllLines(path, lines); // after every step, so a crash loses nothing
        }
        Notification.PostTicker(cancelled ? "Speed test stopped early." : "Speed test finished.", true);
    }

    /// Returns false if End was pressed.
    bool GoToRunway()
    {
        StopMoving();
        Function.Call(Hash.REQUEST_COLLISION_AT_COORD, Runway.X, Runway.Y, Runway.Z);
        Me.Position = Runway;
        Me.Heading = RunwayHeading;
        GameplayCamera.RelativeHeading = 0f;
        int start = Game.GameTime;
        while (Game.GameTime - start < 4000)
        {
            if (Game.IsKeyPressed(Keys.End)) return false;
            PrepareFrame();
            Show("Getting ready on the runway...   (End stops)");
            Wait(0);
        }
        return true;
    }

    static Vector3 HeadingToDirection(float heading)
    {
        double rad = heading * Math.PI / 180;
        return new Vector3((float)-Math.Sin(rad), (float)Math.Cos(rad), 0f);
    }
}
