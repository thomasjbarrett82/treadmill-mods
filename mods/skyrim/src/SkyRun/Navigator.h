#pragma once

#include "AutopilotLog.h"
#include "Core/Course.h"
#include "LookCamera.h"
#include "Mover.h"
#include "Overlay.h"

namespace SkyRun
{
    /// Decides where to go: a course, a random walk or the map marker, steered by autopilot or by the camera.
    class Navigator
    {
    public:
        Navigator(Mover& mover, const ModSettings& settings, Overlay& overlay);

        std::vector<Course> courses;
        /// Called with the course name when one is finished.
        std::function<void(const std::string&)> courseFinished;

        bool Autopilot() const { return autopilot; }
        void SetAutopilot(bool on);
        const std::string& Status() const { return status; }
        int SavedProgress(const Course& c) const { return store.Get(c.name); }

        // Only call these from Tick: they teleport.
        void StartCourse(const Course& chosen, int index);
        /// Ends any course, which can be resumed from the menu.
        void JumpTo(const Place& place);

        void StopCourse() { course.reset(); }
        void Wander();
        void StopWandering() { wandering = false, wander = nullptr; }
        /// Forgets where it was going, as when another game is loaded.
        void Reset();
        void UserLooked() { camera.UserLooked(); }

        /// Every tick. Waypoints count only while following the treadmill on foot.
        void Update(bool counts);
        /// Moves the character for this frame.
        void Steer(const PaceSelector& pace, double elapsed);
        /// Shows the way ahead.
        void Show();

    private:
        struct Target
        {
            std::optional<Vec3> at; // none = follow the road
            bool heightKnown = true, straight = false;
        };
        Target Find();
        void ResetStuck();
        void Unstick(const Vec3& here, const Vec3& aim, const PaceSelector& pace);

        const ModSettings& settings;
        Mover& mover;
        Overlay& overlay;
        SkyRun::Guide guide;
        AutopilotLog log;
        LookCamera camera;
        ProgressStore store;
        std::mt19937 random{ std::random_device()() };
        std::optional<CourseProgress> course;
        const Place* wander = nullptr;
        std::optional<Vec3> arrivedAt; // the marker we have been to
        std::string status;
        bool autopilot = false, wandering = false, guided = false;
        Stopwatch sinceProgress;
        Vec3 progressFrom;
        int stuck = 0;
    };
}
