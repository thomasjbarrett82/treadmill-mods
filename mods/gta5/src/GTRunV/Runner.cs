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
using Treadmill.Shared;

namespace GTRunV;

/// The script the game runs: moves the player on foot at the treadmill's pace.
public sealed class Runner : Script
{
    readonly ModSettings settings = ModSettings.Load();
    readonly BridgeClient bridge;
    readonly BridgeHost host;
    readonly int port;
    readonly ModMenu menu;
    readonly Mover mover;
    readonly Navigator navigator;
    readonly BridgeSession session;
    readonly MapSaver mapSaver;
    readonly PaceSelector pace = new();
    readonly HashSet<Keys> held = new();

    double metres, seconds; // of this walk, as the bridge last said
    bool active;

    public Runner()
    {
        port = settings.BridgePort;
        bridge = new BridgeClient(port);
        var config = new BridgeConfig(settings.BridgeFile == "" ? Path.Combine(ModSettings.GameFolder, "GTRunV", BridgeConfig.FileName) : BridgeConfig.PathFor(settings.BridgeFile));
        host = new BridgeHost(port, () => new BridgeLaunch
        {
            Program = settings.BridgeFile, Config = config.FilePath, Output = ModSettings.BridgeLogFile, Activities = ModSettings.ActivityFolder,
            Port = port, Simulate = settings.BridgeSimulate, Log = settings.BridgeLog,
        }, () => bridge.Connected);
        if (settings.BridgeAutoStart) host.Start();
        mover = new Mover(settings);
        session = new BridgeSession(bridge.Send, () => bridge.Connection);
        navigator = new Navigator(mover, settings) { Library = CourseLibrary.Load(settings.AllCourseFolders) };
        navigator.CourseFinished += OnCourseFinished;
        mapSaver = new MapSaver(() => navigator.Autopilot);
        menu = new ModMenu(settings, navigator, SetActive, session.Discard, () => active, mapSaver, config, host, () => BridgeStatus);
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

    void OnAborted(object sender, EventArgs e)
    {
        // Each step matters on its own, so one failing must not skip the rest.
        foreach (Action step in new Action[] { session.End, mover.Abort, navigator.Dispose, LeaveBridge, bridge.Dispose })
            try { step(); }
            catch (Exception) { }
    }

    /// Keeps it running, so that reloading the mod does not lose the treadmill. It stops by itself when the game closes.
    void LeaveBridge()
    {
        host.Dispose();
        if (settings.BridgePort != port) host.StopNow(); // the reloaded mod would not find it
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
        try { menu.Process(active); }
        catch (Exception error) when (error is not ThreadAbortException)
        {
            // A broken menu must not end the run.
            Log("Menu error", error);
            menu.Hide();
            Notification.PostTicker("GTRunV menu error. Details are in " + Path.GetFileName(ModSettings.LogFile), true);
        }
        while ((bridge.TakeNotice() ?? host.TakeNotice()) is { } notice) Notification.PostTicker("GTRunV: " + notice, true);
        session.Update(!settings.InclineControl ? InclineMode.Off : settings.InclineDryRun ? InclineMode.Practice : InclineMode.On,
            settings.InclineScale, settings.InclineMin, settings.InclineMax);
        if (mover.SwitchedCharacter) mover.Halt();
        bool canMove = Mover.CanMove;
        navigator.Update(active && canMove);
        mapSaver.Tick();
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
            var at = Game.Player.Character.Position;
            session.Move(at.X, at.Y, at.Z, pace.Gait != Gait.Stopped ? Slope.Ahead() : null);
        }
        if (settings.ShowHud) DrawHud(data, canMove);
    }

    void OnCourseFinished(string name)
    {
        session.EndLap();
        Notification.PostTicker($"{name} finished! {UnitText.Distance(metres, settings.Units)} in {UnitText.Duration(seconds)} so far.", true);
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

    void DrawHud(Telemetry? data, bool canMove)
    {
        string status =
            data == null ? BridgeStatus :
            !canMove ? "Waiting until you can walk" :
            pace.Gait == Gait.Stopped ? "Belt stopped" : pace.Gait.ToString();
        if (data != null && bridge.TreadmillStatus.StartsWith("simulated")) status += " (simulated)";
        double mps = data?.SpeedMps ?? 0;
        string text = $"{UnitText.Speed(mps, settings.Units)}   {UnitText.Pace(mps, settings.Units)}\n" +
                      $"{UnitText.Distance(metres, settings.Units)}   {UnitText.Duration(seconds)}\n" +
                      $"{status}   slope {data?.SlopePct ?? 0:0}%   {InclineStatus(data)}\n{navigator.Status}";
        new TextElement(text, new PointF(30, 30), 0.45f, Color.White, GTA.UI.Font.ChaletLondon, Alignment.Left, true, true).Draw();
    }
}
