#include "Settings.h"

#include "Core/IniFile.h"

namespace SkyRun
{
    const std::filesystem::path& Folder::Mod()
    {
        static const auto folder = [] {
            // SKSE knows where this edition of the game keeps its files: its logs are in "SKSE" there.
            auto logs = SKSE::log::log_directory();
            return (logs ? logs->parent_path() : std::filesystem::temp_directory_path()) / "SkyRun";
        }();
        return folder;
    }

    void Folder::Error(std::string_view what)
    {
        Files::Append(File(Errors), std::format("{} {}\r\n", Text::Now(), what));
        SKSE::log::error("{}", what);
    }

    void ModSettings::Load()
    {
        auto path = Folder::File(Folder::Settings);
        std::error_code error;
        if (!std::filesystem::exists(path, error)) { Save(); return; }
        auto text = Files::Read(path);
        if (!text)
        {
            readFailed = true;
            problem = "Could not read the settings.";
            return;
        }
        IniFile ini(*text);
        auto key = [&](const char* name, std::uint32_t& value) {
            auto named = ini.String(name, Keys::Name(value));
            if (auto found = Keys::Find(named)) value = found;
            else ini.Bad(name);
        };
        key("MAIN.MenuKey", menuKey);
        key("MAIN.ToggleKey", toggleKey);
        key("MAIN.AutopilotKey", autopilotKey);
        key("MAIN.StopKey", stopKey);
        units = SkyRun::Units(ini.Choice("MAIN.Units", int(units), { "Imperial", "Metric" }));
        walkOn = SkyRun::WalkOn(ini.Choice("MAIN.WalkOn", int(walkOn), { "Roads", "Direct" }));
        showPath = ini.Flag("MAIN.ShowPath", showPath);
        showHud = ini.Flag("MAIN.ShowHud", showHud);
        lookAround = ini.Flag("CAMERA.LookAround", lookAround);
        lookAtSights = ini.Flag("CAMERA.LookAtSights", lookAtSights);
        lookEvery = ini.Number("CAMERA.LookEvery", lookEvery, 10, 600);
        lookHold = ini.Number("CAMERA.LookHold", lookHold, 0, 60);
        lookSideAngle = ini.Number("CAMERA.LookSideAngle", lookSideAngle, 0, 120);
        lookUpAngle = ini.Number("CAMERA.LookUpAngle", lookUpAngle, 0, 45);
        bridgePort = ini.Whole("DEVICES.BridgePort", bridgePort, 1, 65535);
        bridgeFile = ini.String("DEVICES.BridgeFile", bridgeFile);
        bridgeAutoStart = ini.Flag("DEVICES.BridgeAutoStart", bridgeAutoStart);
        bridgeSimulate = ini.Flag("DEVICES.BridgeSimulate", bridgeSimulate);
        bridgeLog = ini.Flag("DEVICES.BridgeLog", bridgeLog);
        peopleIgnoreMe = ini.Flag("SAFETY.PeopleIgnoreMe", peopleIgnoreMe);
        neverTired = ini.Flag("SAFETY.NeverTired", neverTired);
        cannotBeHurt = ini.Flag("SAFETY.CannotBeHurt", cannotBeHurt);
        inclineControl = ini.Flag("INCLINE.Control", inclineControl);
        inclineDryRun = ini.Flag("INCLINE.DryRun", inclineDryRun);
        inclineScale = ini.Number("INCLINE.Scale", inclineScale, 0, 2);
        inclineMin = ini.Number("INCLINE.MinPct", inclineMin, 0, 15);
        inclineMax = std::max(inclineMin, ini.Number("INCLINE.MaxPct", inclineMax, inclineMin, 15));
        courseFolders = ini.String("COURSES.Folders", courseFolders);
        showAllCourses = ini.Flag("COURSES.ShowAll", showAllCourses);
        recordActivities = ini.Flag("ACTIVITY.Record", recordActivities);
        gpsLat = ini.Number("ACTIVITY.InitialGPSPointLat", gpsLat, -80, 80);
        gpsLong = ini.Number("ACTIVITY.InitialGPSPointLong", gpsLong, -179, 179);
        walkMph = ini.Number("SPEEDS.WalkMph", walkMph, 1, 10);
        jogMph = ini.Number("SPEEDS.JogMph", jogMph, 2, 25);
        sprintMph = ini.Number("SPEEDS.SprintMph", sprintMph, 3, 35);
        speedsMeasured = ini.Flag("SPEEDS.Measured", speedsMeasured);
        if (!ini.problems.empty())
        {
            problem = "Ignored bad settings:";
            for (auto& p : ini.problems) problem += " " + p;
        }
    }

    void ModSettings::Save()
    {
        if (readFailed) return;
        std::string text = "; SkyRun settings. Close the game before editing.\n";
        auto section = [&](const char* name) { text += std::format("\n[{}]\n", name); };
        auto note = [&](const char* line) { text += std::format("; {}\n", line); };
        auto word = [&](const char* name, std::string_view value) { text += std::format("{}={}\n", name, value); };
        auto flag = [&](const char* name, bool value) { word(name, value ? "True" : "False"); };
        auto number = [&](const char* name, double value) { word(name, Text::Show(value, 5)); };

        section("MAIN");
        note("Keys: letters, digits, F1 to F12, Home, End, Insert, Delete, PageUp, PageDown, NumPad7 and so on");
        word("MenuKey", Keys::Name(menuKey));
        word("ToggleKey", Keys::Name(toggleKey));
        word("AutopilotKey", Keys::Name(autopilotKey));
        word("StopKey", Keys::Name(stopKey));
        note("Imperial or Metric");
        word("Units", units == Units::Imperial ? "Imperial" : "Metric");
        flag("ShowHud", showHud);
        note("Where the autopilot walks: Roads or Direct");
        word("WalkOn", walkOn == SkyRun::WalkOn::Roads ? "Roads" : "Direct");
        note("Show the autopilot's path as dots on the ground");
        flag("ShowPath", showPath);

        section("CAMERA");
        note("Look around while the autopilot walks: every so many seconds, for so many seconds, this many degrees. Third person only.");
        flag("LookAround", lookAround);
        note("Often look at famous buildings and sights nearby");
        flag("LookAtSights", lookAtSights);
        number("LookEvery", lookEvery);
        number("LookHold", lookHold);
        number("LookSideAngle", lookSideAngle);
        number("LookUpAngle", lookUpAngle);

        section("DEVICES");
        note("The bridge program. deploy.ps1 sets this. Its own settings are in the config.local.toml near it.");
        word("BridgeFile", bridgeFile);
        note("Start it with the game, and when you follow the treadmill");
        flag("BridgeAutoStart", bridgeAutoStart);
        note("If you start the bridge yourself, this must match \"port\" in its config.local.toml");
        number("BridgePort", bridgePort);
        note("Pretend speeds, without the treadmill");
        flag("BridgeSimulate", bridgeSimulate);
        note("Record speed and mode changes in the bridge's logs folder");
        flag("BridgeLog", bridgeLog);

        section("SAFETY");
        note("Enemies, animals and everyone else ignore you while you follow the treadmill");
        flag("PeopleIgnoreMe", peopleIgnoreMe);
        note("Stamina stays full while the treadmill is moving you");
        flag("NeverTired", neverTired);
        note("The game's own god mode while you follow the treadmill");
        flag("CannotBeHurt", cannotBeHurt);

        section("INCLINE");
        note("Tilts the real treadmill to match the ground. The bridge must allow it too.");
        flag("Control", inclineControl);
        note("Show the changes on screen without sending them");
        flag("DryRun", inclineDryRun);
        number("Scale", inclineScale);
        number("MinPct", inclineMin);
        number("MaxPct", inclineMax);

        section("COURSES");
        note("More folders to search, separated by semicolons");
        word("Folders", courseFolders);
        note("Include courses not marked as suitable for running");
        flag("ShowAll", showAllCourses);

        section("ACTIVITY");
        flag("Record", recordActivities);
        note("Where on Earth the middle of the game map goes in activity files");
        number("InitialGPSPointLat", gpsLat);
        number("InitialGPSPointLong", gpsLong);

        section("SPEEDS");
        note("How fast the character moves by itself. \"Measure the speeds\" in the menu fills these in.");
        flag("Measured", speedsMeasured);
        number("WalkMph", walkMph);
        number("JogMph", jogMph);
        number("SprintMph", sprintMph);
        if (!Files::Write(Folder::File(Folder::Settings), text)) problem = "Could not save the settings.";
    }

    std::vector<std::filesystem::path> ModSettings::CourseFolders() const
    {
        std::vector<std::filesystem::path> folders{ Folder::File(Folder::Courses) };
        for (size_t from = 0; from < courseFolders.size();)
        {
            size_t end = std::min(courseFolders.find(';', from), courseFolders.size());
            if (auto folder = Text::Trim(courseFolders.substr(from, end - from)); !folder.empty()) folders.emplace_back(Text::Wide(folder));
            from = end + 1;
        }
        return folders;
    }
}
