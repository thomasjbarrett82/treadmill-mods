using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using GTA;
using GTA.UI;
using GTRunV.Core;

namespace GTRunV;

/// The script the game runs: moves the player on foot at the treadmill's pace.
public sealed class Runner : Script
{
    const double MinActivitySeconds = 60, AutosaveSeconds = 60;

    readonly ModSettings settings = ModSettings.Load();
    readonly BridgeClient bridge;
    readonly ModMenu menu;
    readonly Mover mover;
    readonly Navigator navigator;
    readonly InclineControl incline;
    readonly PaceSelector pace = new();
    readonly HashSet<Keys> held = new();
    readonly Stopwatch frame = Stopwatch.StartNew(); // real time, like the treadmill's distance

    Trip trip = new();
    ActivityRecorder? recorder;
    string activityPath = "";
    double savedAt;
    bool active;

    public Runner()
    {
        bridge = new BridgeClient(settings.BridgePort);
        mover = new Mover(settings);
        incline = new InclineControl(settings, bridge);
        navigator = new Navigator(mover, settings) { Library = CourseLibrary.Load(settings.AllCourseFolders) };
        navigator.CourseFinished += OnCourseFinished;
        menu = new ModMenu(settings, navigator, SetActive, DiscardActivity, () => active);
        PurgeActivities();
        Tick += OnTick;
        KeyDown += OnKeyDown;
        KeyUp += (_, e) => held.Remove(e.KeyCode);
        Aborted += OnAborted;
        Notification.PostTicker($"GTRunV loaded. {settings.ToggleKey}: follow the treadmill. {settings.MenuKey}: menu.", true);
        if (settings.Problem != null) Notification.PostTicker("GTRunV: " + settings.Problem, true);
    }

    void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (menu.TakeKey(e.KeyCode)) { held.Add(e.KeyCode); return; }
        if (e.KeyCode == settings.StopKey) { SetActive(false); return; }
        if (!held.Add(e.KeyCode)) return; // Windows repeats a held key
        if (e.KeyCode == settings.ToggleKey) SetActive(!active);
        else if (e.KeyCode == settings.AutopilotKey) navigator.Autopilot = !navigator.Autopilot;
        else if (e.KeyCode == settings.MenuKey) menu.Toggle();
    }

    void SetActive(bool on)
    {
        if (on == active) return;
        active = on;
        if (on)
        {
            trip = new Trip();
            savedAt = 0;
            recorder = settings.RecordActivities ? new ActivityRecorder(DateTime.UtcNow, new GeoMap(settings.GpsLat, settings.GpsLong)) : null;
            activityPath = Path.Combine(ModSettings.ActivityFolder, ActivityFiles.Name(DateTime.Now) + ".fit");
        }
        else
        {
            mover.Halt();
            incline.Release();
            if (SaveActivity()) Notification.PostTicker("Activity saved: " + Path.GetFileNameWithoutExtension(activityPath), true);
            recorder = null;
        }
    }

    void OnAborted(object sender, EventArgs e)
    {
        // Each step matters on its own, so one failing must not skip the rest.
        foreach (Action step in new Action[] { incline.Release, mover.Abort, () => SaveActivity(), navigator.Dispose, bridge.Dispose })
            try { step(); }
            catch (Exception) { }
    }

    void OnTick(object sender, EventArgs e)
    {
        try { Step(); }
        catch (Exception error)
        {
            // Includes being stopped by SHVDN for taking too long. It then ends the script.
            Log("Stopped by an error", error);
            throw;
        }
    }

    static void Log(string what, Exception error)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ModSettings.LogFile)!);
            File.AppendAllText(ModSettings.LogFile, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {what}: {error}\r\n\r\n");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    void Step()
    {
        double elapsed = frame.Elapsed.TotalSeconds;
        frame.Restart();
        try { menu.Process(active); }
        catch (Exception error) when (error is not ThreadAbortException)
        {
            // A broken menu must not end the run.
            Log("Menu error", error);
            menu.Hide();
            Notification.PostTicker("GTRunV menu error. Details are in " + Path.GetFileName(ModSettings.LogFile), true);
        }
        if (mover.SwitchedCharacter) mover.Halt();
        bool canMove = Mover.CanMove;
        navigator.Update(active && canMove);
        if (!active)
        {
            mover.Halt(); // finishes a halt that had to wait
            incline.Release();
            return;
        }

        var data = bridge.Current;
        double mps = data?.SpeedMps ?? 0;
        pace.Update(canMove ? mps * PaceSelector.MphPerMps : 0);
        trip.Update(data?.DistanceM, mps > 0, elapsed);

        if (pace.Gait == Gait.Stopped) mover.Halt(); // normal controls work while the belt is stopped
        else navigator.Steer(pace);
        incline.Update(data, pace.Gait != Gait.Stopped);

        var at = Game.Player.Character.Position;
        recorder?.Update(DateTime.UtcNow, elapsed, mps > 0, trip.Metres, mps, at.X, at.Y, at.Z, incline.GradePct);
        if (recorder != null && recorder.MovingSeconds - savedAt >= AutosaveSeconds)
        {
            savedAt = recorder.MovingSeconds;
            SaveActivity();
        }
        if (settings.ShowHud) DrawHud(data, canMove);
    }

    // --- activities ----------------------------------------------------------------------

    /// Returns false if there was too little to keep, or it could not be written.
    bool SaveActivity()
    {
        if (recorder == null || recorder.MovingSeconds < MinActivitySeconds) return false;
        // Not &&: one failing must not skip the other.
        return WriteActivity(activityPath, recorder.ToFit()) & WriteActivity(TcxPath, recorder.ToTcx());
    }

    static void PurgeActivities()
    {
        try
        {
            int deleted = ActivityFiles.Purge(ModSettings.ActivityFolder, DateTime.Now);
            if (deleted > 0) Notification.PostTicker($"GTRunV deleted {deleted} activity files older than {ActivityFiles.KeepDays} days.", true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // next time
    }

    string TcxPath => Path.ChangeExtension(activityPath, ".tcx");

    static bool WriteActivity(string path, byte[] content)
    {
        try
        {
            Directory.CreateDirectory(ModSettings.ActivityFolder);
            string temp = path + ".tmp";
            File.WriteAllBytes(temp, content);
            File.Copy(temp, path, true);
            File.Delete(temp);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Notification.PostTicker("GTRunV could not save the activity: " + e.Message, true);
            return false;
        }
    }

    void DiscardActivity()
    {
        if (recorder == null) return;
        recorder = null;
        try { File.Delete(activityPath); File.Delete(TcxPath); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        Notification.PostTicker("Activity discarded.", true);
    }

    void OnCourseFinished(string name)
    {
        recorder?.EndLap();
        Notification.PostTicker($"{name} finished! {UnitText.Distance(trip.Metres, settings.Units)} in {UnitText.Duration(trip.MovingSeconds)} so far.", true);
    }

    // --- display -------------------------------------------------------------------------

    void DrawHud(Telemetry? data, bool canMove)
    {
        string status =
            !bridge.Connected ? "Bridge not running" :
            data == null ? "No signal from treadmill" :
            !canMove ? "Waiting until you can walk" :
            pace.Gait == Gait.Stopped ? "Belt stopped" : pace.Gait.ToString();
        double mps = data?.SpeedMps ?? 0;
        string text = $"{UnitText.Speed(mps, settings.Units)}   {UnitText.Pace(mps, settings.Units)}\n" +
                      $"{UnitText.Distance(trip.Metres, settings.Units)}   {UnitText.Duration(trip.MovingSeconds)}\n" +
                      $"{status}   slope {incline.GradePct:0}%   {incline.Status}\n{navigator.Status}";
        new TextElement(text, new PointF(30, 30), 0.45f, Color.White, GTA.UI.Font.ChaletLondon, Alignment.Left, true, true).Draw();
    }
}
