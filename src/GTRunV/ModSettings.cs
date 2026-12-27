using System;
using System.IO;
using System.Windows.Forms;
using GTRunV.Core;

namespace GTRunV;

/// Everything the user can change, kept in GTRunVConfig.ini.
public sealed class ModSettings
{
    /// The only place that knows where Enhanced keeps its user files.
    public static readonly string GameFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Rockstar Games", "GTAV Enhanced");
    static readonly string FilePath = Path.Combine(GameFolder, "ModSettings", "GTRunVConfig.ini");

    public Keys MenuKey = Keys.F9, ToggleKey = Keys.Home, StopKey = Keys.End;
    public Units Units = Units.Imperial;
    public bool ShowHud = true;
    public int BridgePort = 47800;
    public bool PeopleIgnoreMe = true, NoWantedLevel = true, NoRagdoll = false;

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
            s.StopKey = ini.Choice("MAIN.StopKey", s.StopKey);
            s.Units = ini.Choice("MAIN.Units", s.Units);
            s.ShowHud = ini.Flag("MAIN.ShowHud", s.ShowHud);
            s.BridgePort = ini.Whole("DEVICES.BridgePort", s.BridgePort, 1, 65535);
            s.PeopleIgnoreMe = ini.Flag("SAFETY.PeopleIgnoreMe", s.PeopleIgnoreMe);
            s.NoWantedLevel = ini.Flag("SAFETY.NoWantedLevel", s.NoWantedLevel);
            s.NoRagdoll = ini.Flag("SAFETY.NoRagdoll", s.NoRagdoll);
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
        string text = $"""
            ; GTRunV settings. Press Insert in the game to reload after editing.
            ; Key names: https://learn.microsoft.com/dotnet/api/system.windows.forms.keys

            [MAIN]
            MenuKey={MenuKey}
            ToggleKey={ToggleKey}
            StopKey={StopKey}
            ; Imperial or Metric
            Units={Units}
            ShowHud={ShowHud}

            [DEVICES]
            ; Must match "port" in the bridge's config.local.toml
            BridgePort={BridgePort}

            [SAFETY]
            ; These apply only while the treadmill is moving you.
            PeopleIgnoreMe={PeopleIgnoreMe}
            NoWantedLevel={NoWantedLevel}
            NoRagdoll={NoRagdoll}

            """;
        try { IniFile.Write(FilePath, text); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Problem = "Could not save the settings: " + e.Message; }
    }
}
