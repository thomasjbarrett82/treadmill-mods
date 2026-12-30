using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using RedDeadRun2.Core;

namespace RedDeadRun2;

/// Everything the user can change, kept in RedDeadRun2Config.ini.
public sealed class ModSettings
{
    /// The only place that knows where the game keeps its user files.
    public static readonly string GameFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Rockstar Games", "Red Dead Redemption 2");
    static readonly string FilePath = Path.Combine(GameFolder, "RedDeadRun2", "RedDeadRun2Config.ini");
    public static readonly string ActivityFolder = Path.Combine(GameFolder, "RedDeadRun2", "Activities");
    public static readonly string LogFile = Path.Combine(GameFolder, "RedDeadRun2", "errors.log");
    public static readonly string AutopilotLogFile = Path.Combine(GameFolder, "RedDeadRun2", "autopilot.log");
    public static readonly string CameraLogFile = Path.Combine(GameFolder, "RedDeadRun2", "camera.log");
    public static readonly string BridgeLogFile = Path.Combine(GameFolder, "RedDeadRun2", "bridge.log");
    public static readonly string ProgressFile = Path.Combine(GameFolder, "RedDeadRun2", "course-progress.txt");
    public static readonly string RoadsFile = Path.Combine(GameFolder, "RedDeadRun2", RoadBook.FileName);

    public static readonly string SpeedFile = Path.Combine(GameFolder, "RedDeadRun2", "speeds.csv");

    /// Our courses, then the user's own.
    public IEnumerable<string> AllCourseFolders => new[] { Path.Combine(GameFolder, "RedDeadRun2", "Courses") }.Concat(CourseFolders.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Select(f => f.Trim()));

    public Keys MenuKey = Keys.F9, ToggleKey = Keys.Home, AutopilotKey = Keys.Delete, StopKey = Keys.End;
    public Units Units = Units.Imperial;
    public WalkOn WalkOn = WalkOn.Roads;
    public bool ShowPath = true;
    public bool LookAround = false, LookAtSights = true;
    public double LookEvery = 20, LookHold = 5, LookSideAngle = 45, LookUpAngle = 20;
    public bool ShowHud = true;
    public string BridgeFile = "";
    public int BridgePort = 47800;
    public bool BridgeAutoStart = true, BridgeSimulate = false, BridgeLog = false;
    public bool PeopleIgnoreMe = true, NoWantedLevel = true, NoRagdoll = false;
    public bool InclineControl = false, InclineDryRun = false;
    public double InclineScale = 1, InclineMin = 0, InclineMax = 6;
    public string CourseFolders = "";
    public bool ShowAllCourses = false;
    public bool RecordActivities = true;
    public double GpsLat = -19.10637, GpsLong = -169.87095; // where GTBikeV puts it: near Niue, in the Pacific

    /// What the speed test measured, in mph. Until then, guesses.
    public double WalkMph = 3.4, JogMph = 7.8, SprintMph = 12.5;
    public bool SpeedsMeasured = false;

    public string? Problem { get; private set; }
    bool readFailed; // then never overwrite the file with defaults

    public static ModSettings Load()
    {
        var s = new ModSettings();
        try
        {
            if (!File.Exists(FilePath)) { s.Save(); return s; }
            var ini = IniFile.Parse(File.ReadAllText(FilePath));
            s.MenuKey = ini.Choice("MAIN.MenuKey", s.MenuKey);
            s.ToggleKey = ini.Choice("MAIN.ToggleKey", s.ToggleKey);
            s.AutopilotKey = ini.Choice("MAIN.AutopilotKey", s.AutopilotKey);
            s.StopKey = ini.Choice("MAIN.StopKey", s.StopKey);
            s.Units = ini.Choice("MAIN.Units", s.Units);
            s.WalkOn = ini.Choice("MAIN.WalkOn", s.WalkOn);
            s.ShowPath = ini.Flag("MAIN.ShowPath", s.ShowPath);
            s.LookAround = ini.Flag("CAMERA.LookAround", s.LookAround);
            s.LookAtSights = ini.Flag("CAMERA.LookAtSights", s.LookAtSights);
            s.LookEvery = ini.Number("CAMERA.LookEvery", s.LookEvery, 10, 600);
            s.LookHold = ini.Number("CAMERA.LookHold", s.LookHold, 0, 60);
            s.LookSideAngle = ini.Number("CAMERA.LookSideAngle", s.LookSideAngle, 0, 120);
            s.LookUpAngle = ini.Number("CAMERA.LookUpAngle", s.LookUpAngle, 0, 45);
            s.ShowHud = ini.Flag("MAIN.ShowHud", s.ShowHud);
            s.BridgePort = ini.Whole("DEVICES.BridgePort", s.BridgePort, 1, 65535);
            s.BridgeFile = ini.Text("DEVICES.BridgeFile", s.BridgeFile);
            s.BridgeAutoStart = ini.Flag("DEVICES.BridgeAutoStart", s.BridgeAutoStart);
            s.BridgeSimulate = ini.Flag("DEVICES.BridgeSimulate", s.BridgeSimulate);
            s.BridgeLog = ini.Flag("DEVICES.BridgeLog", s.BridgeLog);
            s.PeopleIgnoreMe = ini.Flag("SAFETY.PeopleIgnoreMe", s.PeopleIgnoreMe);
            s.NoWantedLevel = ini.Flag("SAFETY.NoWantedLevel", s.NoWantedLevel);
            s.NoRagdoll = ini.Flag("SAFETY.NoRagdoll", s.NoRagdoll);
            s.InclineControl = ini.Flag("INCLINE.Control", s.InclineControl);
            s.InclineDryRun = ini.Flag("INCLINE.DryRun", s.InclineDryRun);
            s.InclineScale = ini.Number("INCLINE.Scale", s.InclineScale, 0, 2);
            s.InclineMin = ini.Number("INCLINE.MinPct", s.InclineMin, 0, 15);
            s.InclineMax = ini.Number("INCLINE.MaxPct", s.InclineMax, s.InclineMin, 15);
            s.CourseFolders = ini.Text("COURSES.Folders", s.CourseFolders);
            s.ShowAllCourses = ini.Flag("COURSES.ShowAll", s.ShowAllCourses);
            s.RecordActivities = ini.Flag("ACTIVITY.Record", s.RecordActivities);
            s.GpsLat = ini.Number("ACTIVITY.InitialGPSPointLat", s.GpsLat, -80, 80);
            s.GpsLong = ini.Number("ACTIVITY.InitialGPSPointLong", s.GpsLong, -179, 179);
            s.WalkMph = ini.Number("SPEEDS.WalkMph", s.WalkMph, 1, 10);
            s.JogMph = ini.Number("SPEEDS.JogMph", s.JogMph, 2, 20);
            s.SprintMph = ini.Number("SPEEDS.SprintMph", s.SprintMph, 3, 30);
            s.SpeedsMeasured = ini.Flag("SPEEDS.Measured", s.SpeedsMeasured);
            if (s.InclineMax < s.InclineMin) s.InclineMax = s.InclineMin;
            if (ini.Problems.Count > 0) s.Problem = "Ignored bad settings: " + string.Join(", ", ini.Problems);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            s.readFailed = true;
            s.Problem = "Could not read the settings: " + e.Message;
        }
        return s;
    }

    public void Save()
    {
        if (readFailed) return;
        string text = FormattableString.Invariant($"""
            ; Red Dead Run 2 settings. Close the game before editing.
            ; Key names: https://learn.microsoft.com/dotnet/api/system.windows.forms.keys

            [MAIN]
            MenuKey={MenuKey}
            ToggleKey={ToggleKey}
            AutopilotKey={AutopilotKey}
            StopKey={StopKey}
            ; Imperial or Metric
            Units={Units}
            ShowHud={ShowHud}
            ; Where the autopilot walks: Roads or Direct
            WalkOn={WalkOn}
            ; Show the autopilot's path as a line on the minimap
            ShowPath={ShowPath}

            [CAMERA]
            ; Look around while the autopilot walks: every so many seconds, for so many seconds, this many degrees
            LookAround={LookAround}
            ; Often look at famous buildings and sights nearby
            LookAtSights={LookAtSights}
            LookEvery={LookEvery}
            LookHold={LookHold}
            LookSideAngle={LookSideAngle}
            LookUpAngle={LookUpAngle}

            [DEVICES]
            ; The bridge program. deploy.ps1 sets this. Its own settings are in the config.local.toml near it.
            BridgeFile={BridgeFile}
            ; Start it with the game, and when you follow the treadmill
            BridgeAutoStart={BridgeAutoStart}
            ; If you start the bridge yourself, this must match "port" in its config.local.toml
            BridgePort={BridgePort}
            ; Pretend speeds, without the treadmill
            BridgeSimulate={BridgeSimulate}
            ; Record speed and mode changes in the bridge's logs folder
            BridgeLog={BridgeLog}

            [SAFETY]
            ; These apply only while the treadmill is moving you.
            PeopleIgnoreMe={PeopleIgnoreMe}
            NoWantedLevel={NoWantedLevel}
            NoRagdoll={NoRagdoll}

            [INCLINE]
            ; Tilts the real treadmill to match the road. The bridge must allow it too.
            Control={InclineControl}
            ; Show the changes on screen without sending them
            DryRun={InclineDryRun}
            Scale={InclineScale}
            MinPct={InclineMin}
            MaxPct={InclineMax}

            [COURSES]
            ; More folders to search, separated by semicolons
            Folders={CourseFolders}
            ; Include courses not marked as suitable for running
            ShowAll={ShowAllCourses}

            [ACTIVITY]
            Record={RecordActivities}
            ; Where on Earth the middle of the game map goes in activity files
            InitialGPSPointLat={GpsLat}
            InitialGPSPointLong={GpsLong}

            [SPEEDS]
            ; How fast the character moves by itself. "Measure the speeds" in the menu fills these in.
            Measured={SpeedsMeasured}
            WalkMph={WalkMph}
            JogMph={JogMph}
            SprintMph={SprintMph}

            """);
        try { IniFile.Write(FilePath, text); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Problem = "Could not save the settings: " + e.Message; }
    }
}
