using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using GTA;
using GTRunIV.Core;
using Treadmill.Shared;
using KeyEventArgs = GTA.KeyEventArgs;

namespace GTRunIV;

/// The script the game runs: moves the player on foot at the treadmill's pace.
public sealed class Runner : Script
{
    /// Where the next start of the mod finds what this one was doing: an environment variable lasts as long as the game.
    const string ResumeVariable = "GTRUNIV_RESUME";

    readonly ModSettings settings = ModSettings.Load();
    readonly Screen screen = new();
    readonly BridgeClient bridge;
    readonly BridgeHost host;
    readonly int port;
    readonly ModMenu menu;
    readonly Mover mover;
    readonly Navigator navigator;
    readonly BridgeSession session;
    readonly PaceSelector pace = new();
    readonly HashSet<Keys> held = new();

    double metres, seconds; // of this walk, as the bridge last said
    bool active, begun, drawingFailed;
    SpeedTest? speedTest;
    float speedTestHeading;

    public Runner()
    {
        port = settings.BridgePort;
        bridge = new BridgeClient(port);
        var config = new BridgeConfig(settings.BridgeFile == "" ? Path.Combine(ModSettings.GameFolder, "GTRunIV", BridgeConfig.FileName) : BridgeConfig.PathFor(settings.BridgeFile));
        host = new BridgeHost(port, () => new BridgeLaunch
        {
            Program = settings.BridgeFile, Config = config.FilePath, Output = ModSettings.BridgeLogFile, Activities = ModSettings.ActivityFolder,
            Port = port, Simulate = settings.BridgeSimulate, Log = settings.BridgeLog,
        }, () => bridge.Connected);
        if (settings.BridgeAutoStart) host.Start();
        mover = new Mover(settings);
        session = new BridgeSession(bridge.Send, () => bridge.Connection);
        navigator = new Navigator(mover, settings, screen, Wait) { Library = CourseLibrary.Load(settings.AllCourseFolders) };
        navigator.CourseFinished += OnCourseFinished;
        menu = new ModMenu(settings, navigator, screen, SetActive, session.Discard, () => active, StartSpeedTest, config, host, () => BridgeStatus);
        UseSpeeds();
        Interval = 0; // every frame
        Tick += OnTick;
        KeyDown += (_, e) => Guard(() => OnKeyDown(e));
        KeyUp += (_, e) => { held.Remove(e.Key); menu.ReleaseKey(e.Key); };
        PerFrameDrawing += OnDraw;
        // ScriptHookDotNet does not tell a script that it ends. By now the game can no longer be called: see Mover.CleanUp.
        AppDomain.CurrentDomain.DomainUnload += (_, _) =>
        {
            Environment.SetEnvironmentVariable(ResumeVariable, !active ? null : navigator.Autopilot ? "autopilot" : "follow");
            LeaveBridge();
        };
        screen.Notice($"GTRunIV loaded. {settings.ToggleKey}: follow the treadmill. {settings.MenuKey}: menu.");
        if (settings.Problem != null) screen.Notice(settings.Problem);
    }

    /// For the menu, which must not end the run if it is broken.
    void Guard(Action action)
    {
        try { action(); }
        catch (Exception error) when (error is not ThreadAbortException)
        {
            Log("Menu error", error);
            menu.Hide();
            screen.Notice("Menu error. Details are in " + Path.GetFileName(ModSettings.LogFile));
        }
    }

    void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == settings.StopKey) { SetActive(false); speedTest = null; } // whatever else is going on
        if (menu.TakeKey(e.Key, e.Shift, e.Control, e.Alt)) { held.Add(e.Key); return; }
        if (!held.Add(e.Key)) return;
        if (e.Key == settings.ToggleKey) SetActive(!active);
        else if (e.Key == settings.AutopilotKey) navigator.Autopilot = !navigator.Autopilot;
        else if (e.Key == settings.MenuKey) menu.Toggle();
    }

    void SetActive(bool on)
    {
        if (on == active) return;
        active = on;
        speedTest = null;
        if (on)
        {
            if (!settings.SpeedsMeasured) screen.Notice("Your character's speed is not exact yet. Choose \"Measure the speeds\" in the menu, under Options.");
            if (settings.BridgeAutoStart) host.Start(); // End may have stopped it
            metres = seconds = 0;
            session.Begin(settings.RecordActivities, settings.GpsLat, settings.GpsLong);
        }
        else
        {
            mover.Halt();
            session.End();
        }
    }

    /// ScriptHookDotNet ends the mod and starts it afresh when a saved game is loaded. Carries on following, but not with a
    /// course or a random walk, as the character is somewhere else now.
    void Resume()
    {
        string? was = Environment.GetEnvironmentVariable(ResumeVariable);
        Environment.SetEnvironmentVariable(ResumeVariable, null);
        if (string.IsNullOrEmpty(was)) return;
        navigator.Autopilot = was == "autopilot";
        SetActive(true);
        screen.Notice($"Still following the treadmill. {settings.ToggleKey} stops it.");
    }

    /// Ends the walk but keeps the bridge running, so that reloading the mod does not lose the treadmill. It stops by itself
    /// when the game closes.
    void LeaveBridge()
    {
        // Each step matters on its own, so one failing must not skip the rest.
        foreach (Action step in new Action[] { session.End, host.Dispose, () => { if (settings.BridgePort != port) host.StopNow(); }, bridge.Dispose })
            try { step(); }
            catch (Exception) { }
    }

    void OnTick(object sender, EventArgs e)
    {
        try { Step(); }
        catch (Exception error) when (error is not ThreadAbortException)
        {
            // ScriptHookDotNet then ends the script.
            Log("Stopped by an error", error);
            active = false; // so that the next start does not resume it
            foreach (Action step in new Action[] { () => mover.Halt(evenIfBusy: true), navigator.Dispose, menu.Hide, LeaveBridge })
                try { step(); }
                catch (Exception) { }
            throw;
        }
    }

    void OnDraw(object sender, GraphicsEventArgs e)
    {
        if (drawingFailed) return;
        try { screen.Draw(e.Graphics); }
        catch (Exception error) when (error is not ThreadAbortException)
        {
            // The walk goes on without it.
            drawingFailed = true;
            Log("Drawing error", error);
            Game.DisplayText("GTRunIV cannot draw. Details are in " + Path.GetFileName(ModSettings.LogFile), 8000);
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
        while ((bridge.TakeNotice() ?? host.TakeNotice()) is { } notice) screen.Notice(notice);
        session.Update(!settings.InclineControl ? InclineMode.Off : settings.InclineDryRun ? InclineMode.Practice : InclineMode.On,
            settings.InclineScale, settings.InclineMin, settings.InclineMax);
        screen.Hud("");
        if (Natives.Player is not { } player || player.Character == null) return; // still loading
        if (!begun)
        {
            begun = true;
            Mover.CleanUp();
            Resume();
        }

        Guard(menu.Process);
        if (mover.SwitchedCharacter) mover.Halt(evenIfBusy: true);
        bool canMove = Mover.CanMove;
        navigator.Update(active && canMove);
        if (speedTest != null)
        {
            MeasureSpeeds(speedTest, canMove);
            return;
        }
        if (!active)
        {
            mover.Halt(); // finishes a halt that had to wait
            return;
        }

        var data = bridge.Current;
        double mps = data?.SpeedMps ?? 0;
        pace.Update(canMove ? mps * PaceSelector.MphPerMps : 0);
        if (bridge.Latest is { SessionM: { } m, SessionS: { } s }) (metres, seconds) = (m, s);

        if (pace.Gait == Gait.Stopped) mover.Halt(); // normal controls work while the belt is stopped
        else navigator.Steer(pace);

        if (session.WantsMove)
        {
            var at = Natives.Me.Position;
            session.Move(at.X, at.Y, at.Z, pace.Gait != Gait.Stopped ? Slope.Ahead() : null);
        }
        if (settings.ShowHud) ShowHud(data, canMove);
    }

    void OnCourseFinished(string name)
    {
        session.EndLap();
        screen.Notice($"{name} finished! {UnitText.Distance(metres, settings.Units)} in {UnitText.Duration(seconds)} so far.");
    }

    // --- the speed test ------------------------------------------------------------------

    void UseSpeeds() => (pace.WalkMph, pace.JogMph, pace.SprintMph) = (settings.WalkMph, settings.JogMph, settings.SprintMph);

    void StartSpeedTest()
    {
        SetActive(false);
        speedTest = new SpeedTest();
        speedTestHeading = Natives.Me.Heading;
    }

    void MeasureSpeeds(SpeedTest test, bool canMove)
    {
        if (!canMove)
        {
            speedTest = null;
            mover.Halt();
            screen.Notice("Speed test stopped.");
            return;
        }
        var at = Natives.Me.Position;
        test.Update(Game.LastFrameTime, at.X, at.Y);
        if (!test.Done)
        {
            pace.Hold(test.Gait, test.Rate);
            mover.Towards(Natives.Direction(speedTestHeading), pace);
            screen.Hud($"Measuring the speeds: {test.Progress} ({test.Gait}). {settings.StopKey} stops it.");
            return;
        }
        speedTest = null;
        mover.Halt();
        try { IniFile.Write(ModSettings.SpeedFile, test.Csv); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        if (test.Problem is { } problem)
        {
            screen.Notice($"The speeds make no sense: {problem}. Try again elsewhere.");
            return;
        }
        (settings.WalkMph, settings.JogMph, settings.SprintMph, settings.SpeedsMeasured) = (test.Walk, test.Jog, test.Sprint, true);
        settings.Save();
        UseSpeeds();
        screen.Notice(FormattableString.Invariant($"Measured: walk {test.Walk:0.0}, jog {test.Jog:0.0}, sprint {test.Sprint:0.0} mph."));
        if (!test.Proportional) screen.Notice("But the character does not slow down as much as it should, so other speeds will be off. See " + Path.GetFileName(ModSettings.SpeedFile));
    }

    // --- display -------------------------------------------------------------------------

    string BridgeStatus =>
        !bridge.Connected ? host.Status :
        bridge.TreadmillStatus switch
        {
            "starting" or "connecting" => "Connecting to the treadmill",
            "reconnecting" => "Treadmill not found, trying again",
            "crashed" => "Bridge problem: restart it from the menu",
            var s when s.StartsWith("simulated") => "Simulated treadmill",
            _ => bridge.Current == null ? "No signal from treadmill" : "Connected",
        };

    string InclineStatus(Telemetry? data) =>
        !settings.InclineControl || data == null ? "" :
        settings.InclineDryRun ? $"incline {data.PracticePct ?? 0:0.0}% (practice)" :
        !data.CanIncline ? "incline control is off in the bridge" : $"incline {data.InclinePct ?? 0:0.0}%";

    void ShowHud(Telemetry? data, bool canMove)
    {
        string status =
            data == null ? BridgeStatus :
            !canMove ? "Waiting until you can walk" :
            pace.Gait == Gait.Stopped ? "Belt stopped" : pace.Gait.ToString();
        if (data != null && bridge.TreadmillStatus.StartsWith("simulated")) status += " (simulated)";
        double mps = data?.SpeedMps ?? 0;
        screen.Hud($"{UnitText.Speed(mps, settings.Units)}   {UnitText.Pace(mps, settings.Units)}\n" +
                   $"{UnitText.Distance(metres, settings.Units)}   {UnitText.Duration(seconds)}\n" +
                   $"{status}   slope {data?.SlopePct ?? 0:0}%   {InclineStatus(data)}\n{navigator.Status}");
    }
}
