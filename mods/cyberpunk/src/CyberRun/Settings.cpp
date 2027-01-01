#include "Settings.h"

#include <Windows.h>
#include <ShlObj.h>

#include "Core/IniFile.h"

namespace CyberRun
{
    static std::filesystem::path& Chosen()
    {
        static std::filesystem::path folder;
        return folder;
    }

    void Folder::Use(std::filesystem::path folder) { Chosen() = std::move(folder); }

    const std::filesystem::path& Folder::Mod()
    {
        auto& folder = Chosen();
        if (!folder.empty()) return folder;
        PWSTR documents = nullptr;
        folder = (SUCCEEDED(SHGetKnownFolderPath(FOLDERID_Documents, 0, nullptr, &documents)) ? std::filesystem::path(documents) : std::filesystem::temp_directory_path()) / "CyberRun";
        CoTaskMemFree(documents);
        return folder;
    }

    void Folder::Error(std::string_view what) { Files::Append(File(Errors), std::format("{} {}\r\n", Text::Now(), what)); }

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
        key("GAME.ForwardKey", forwardKey);
        key("GAME.SprintKey", sprintKey);
        lively = ini.Choice("MAIN.Speeds", lively ? 0 : 1, { "Lively", "True" }) == 0;
        units = CyberRun::Units(ini.Choice("MAIN.Units", int(units), { "Imperial", "Metric" }));
        walkOn = CyberRun::WalkOn(ini.Choice("MAIN.WalkOn", int(walkOn), { "Pavements", "Direct" }));
        showPath = ini.Flag("MAIN.ShowPath", showPath);
        showHud = ini.Flag("MAIN.ShowHud", showHud);
        smoothCamera = ini.Flag("CAMERA.SmoothCamera", smoothCamera);
        lookAround = ini.Flag("CAMERA.LookAround", lookAround);
        lookAtSights = ini.Flag("CAMERA.LookAtSights", lookAtSights);
        lookEvery = ini.Number("CAMERA.LookEvery", lookEvery, 10, 600);
        lookHold = ini.Number("CAMERA.LookHold", lookHold, 0, 60);
        lookSideAngle = ini.Number("CAMERA.LookSideAngle", lookSideAngle, 0, 70);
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
        if (!ini.problems.empty())
        {
            problem = "Ignored bad settings:";
            for (auto& p : ini.problems) problem += " " + p;
        }
    }

    void ModSettings::Save()
    {
        if (readFailed) return;
        std::string text = "; CyberRun settings. Close the game before editing.\n";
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
        note("Lively: jog and sprint faster in the game than on the belt. True: the same speed");
        word("Speeds", lively ? "Lively" : "True");
        note("Where the autopilot walks: Pavements or Direct");
        word("WalkOn", walkOn == CyberRun::WalkOn::Pavements ? "Pavements" : "Direct");
        note("Show the autopilot's path as dots on the ground");
        flag("ShowPath", showPath);

        section("CAMERA");
        note("On autopilot the view follows V's turns gently, instead of at once");
        flag("SmoothCamera", smoothCamera);
        note("Look around while the autopilot walks: every so many seconds, for so many seconds, this many degrees");
        flag("LookAround", lookAround);
        note("Often look at famous buildings and sights nearby");
        flag("LookAtSights", lookAtSights);
        number("LookEvery", lookEvery);
        number("LookHold", lookHold);
        number("LookSideAngle", lookSideAngle);
        number("LookUpAngle", lookUpAngle);

        section("GAME");
        note("The keys that the game itself uses, which the mod presses for you. Change these if you have changed them in the game.");
        word("ForwardKey", Keys::Name(forwardKey));
        word("SprintKey", Keys::Name(sprintKey));

        section("DEVICES");
        note("The bridge program. The installer sets this. Its own settings are in the config.local.toml near it.");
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
        note("Enemies do not see you while you follow the treadmill");
        flag("PeopleIgnoreMe", peopleIgnoreMe);
        note("Stamina stays full while the treadmill is moving you");
        flag("NeverTired", neverTired);
        note("Nothing can hurt you while you follow the treadmill, traffic included");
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
