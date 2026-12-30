#pragma once

#include <vector>

#include "Core/Guide.h"
#include "Core/Pace.h"
#include "Keys.h"

namespace SkyRun
{
    /// The mod's files, all in one folder next to the game's own settings and saves.
    struct Folder
    {
        static const std::filesystem::path& Mod();
        /// Another folder than that. Only the course builder has this.
        static void Use(std::filesystem::path folder);
        static std::filesystem::path File(const char* name) { return Mod() / name; }
        static constexpr auto Settings = "SkyRunConfig.ini", Activities = "Activities", Errors = "errors.log", Autopilot = "autopilot.log", Camera = "camera.log",
            Bridge = "bridge.log", Progress = "course-progress.txt", Speeds = "speeds.csv", Courses = "Courses";
        /// Notes an error for the user to find.
        static void Error(std::string_view what);
    };

    /// Everything the user can change, kept in SkyRunConfig.ini.
    struct ModSettings
    {
        std::uint32_t menuKey = Keys::F7, toggleKey = Keys::Home, autopilotKey = Keys::Delete, stopKey = Keys::End;
        Units units = Units::Imperial;
        SkyRun::WalkOn walkOn = SkyRun::WalkOn::Roads;
        bool showPath = true, showHud = true;
        bool lookAround = false, lookAtSights = true;
        double lookEvery = 20, lookHold = 5, lookSideAngle = 45, lookUpAngle = 20;
        std::string bridgeFile;
        int bridgePort = 47800;
        bool bridgeAutoStart = true, bridgeSimulate = false, bridgeLog = false;
        bool peopleIgnoreMe = true, neverTired = true, cannotBeHurt = false;
        bool inclineControl = false, inclineDryRun = false;
        double inclineScale = 1, inclineMin = 0, inclineMax = 6;
        std::string courseFolders;
        bool showAllCourses = false;
        bool recordActivities = true;
        double gpsLat = -19.10637, gpsLong = -169.87095; // where GTBikeV puts it: near Niue, in the Pacific
        /// In mph. From the game's files until the speed test has measured them.
        double walkMph = PaceSelector::DefaultWalk, jogMph = PaceSelector::DefaultJog, sprintMph = PaceSelector::DefaultSprint;
        bool speedsMeasured = false;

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
