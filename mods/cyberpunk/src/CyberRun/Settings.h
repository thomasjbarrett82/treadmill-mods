#pragma once

#include <vector>

#include "Core/Guide.h"
#include "Core/Pace.h"
#include "Core/Input.h"

namespace CyberRun
{
    /// The mod's files, all in one folder in Documents.
    struct Folder
    {
        static const std::filesystem::path& Mod();
        /// For tests.
        static void Use(std::filesystem::path folder);
        static std::filesystem::path File(const char* name) { return Mod() / name; }
        static constexpr auto Settings = "CyberRunConfig.ini", Activities = "Activities", Errors = "errors.log", Autopilot = "autopilot.log",
            Bridge = "bridge.log", Progress = "course-progress.txt", Courses = "Courses";
        /// Notes an error for the user to find.
        static void Error(std::string_view what);
    };

    /// Everything the user can change, kept in CyberRunConfig.ini.
    struct ModSettings
    {
        std::uint32_t menuKey = Keys::F7, toggleKey = Keys::Home, autopilotKey = Keys::Delete, stopKey = Keys::End;
        /// The game's own keys, which the mod presses.
        std::uint32_t forwardKey = Keys::W, sprintKey = Keys::LeftShift;
        bool lively = true; // jog and sprint faster in the game than on the belt
        Units units = Units::Imperial;
        CyberRun::WalkOn walkOn = CyberRun::WalkOn::Pavements;
        bool showPath = true, showHud = true;
        bool smoothCamera = true, lookAround = false, lookAtSights = true;
        double lookEvery = 20, lookHold = 5, lookSideAngle = 45, lookUpAngle = 20;
        std::string bridgeFile;
        int bridgePort = 47800;
        bool bridgeAutoStart = true, bridgeSimulate = false, bridgeLog = false;
        bool peopleIgnoreMe = true, neverTired = true, cannotBeHurt = true; // the traffic does not stop for the autopilot
        bool inclineControl = false, inclineDryRun = false;
        double inclineScale = 1, inclineMin = 0, inclineMax = 6;
        std::string courseFolders;
        bool showAllCourses = false;
        bool recordActivities = true;
        double gpsLat = -19.10637, gpsLong = -169.87095; // where GTBikeV puts it: near Niue, in the Pacific

        /// What went wrong, for the player, or empty.
        std::string problem;

        void Load();
        void Save();
        /// Our courses, then the user's own.
        std::vector<std::filesystem::path> CourseFolders() const;

    private:
        bool readFailed = false; // then never overwrite the file with defaults
    };
}
