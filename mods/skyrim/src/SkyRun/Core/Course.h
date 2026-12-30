#pragma once

#include <map>
#include <vector>

#include "Core/Basics.h"

namespace SkyRun
{
    struct WayPoint
    {
        Vec3 at;
        /// False for a straight line to this waypoint, true to follow roads.
        bool routed = true;
        /// How close counts as reached, in metres.
        double range = 20;
    };

    /// A course file in the same format as the GTA mods', which is GTBikeV's, with positions in Skyrim's own units. All
    /// courses are outdoors in Skyrim itself.
    struct Course
    {
        std::string name, description;
        Vec3 start;
        std::vector<WayPoint> points;
        /// False only when the index says the course is not for running.
        bool forRunning = true;

        /// Where to stand when setting off for the given waypoint.
        Vec3 StartFor(int index) const { return index <= 0 ? start : points[size_t(index) - 1].at; }
        /// None if the text is not a usable course.
        static std::optional<Course> Parse(std::string_view text);
        /// The course as a file. old: what the file had, of which everything that is not ours is kept.
        std::string Write(std::string_view old = {}) const;
        /// Reads every course in the folders. The first of several with the same name wins. Other JSON files, unreadable
        /// files and missing folders are skipped.
        static std::vector<Course> Load(const std::vector<std::filesystem::path>& folders);
    };

    /// How far along a course the runner is.
    class CourseProgress
    {
    public:
        CourseProgress(Course course, int index);
        const Course& Of() const { return course; }
        int Index() const { return index; }
        bool Finished() const { return index >= int(course.points.size()); }
        const WayPoint* Next() const { return Finished() ? nullptr : &course.points[size_t(index)]; }
        /// Returns true when this position reaches the next waypoint.
        bool Update(const Vec3& here);

    private:
        Course course;
        int index;
    };

    /// Remembers the next waypoint of unfinished courses, one "index name" line each.
    class ProgressStore
    {
    public:
        explicit ProgressStore(std::filesystem::path path);
        int Get(const std::string& course) const;
        void Set(const std::string& course, int index);

    private:
        std::filesystem::path path;
        std::map<std::string, int> saved;
    };
}
