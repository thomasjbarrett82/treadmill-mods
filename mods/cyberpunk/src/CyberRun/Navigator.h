#pragma once

#include "AutopilotLog.h"
#include "Core/Course.h"
#include "Core/Places.h"
#include "LookCamera.h"
#include "Mover.h"

namespace CyberRun
{
    /// Decides where to go: a course, a random walk or the map marker, steered by autopilot or by the player.
    class Navigator
    {
    public:
        Navigator(Mover& mover, const ModSettings& settings, std::filesystem::path game, std::function<void(std::string)> notice);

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

        /// Every tick. Waypoints count only while following the treadmill on foot.
        void Update(bool counts);
        /// Moves the character for this frame.
        void Steer(const PaceSelector& pace, Orders& orders);
        /// Where to look in this frame. Call after Steer, also when that was not called.
        void Look(Orders& orders);
        void LookAhead() { camera.Stop(); }
        /// Shows the way ahead.
        void Show(Orders& orders) const;

    private:
        struct Target
        {
            std::optional<Vec3> at; // none = follow the street
            bool heightKnown = true, straight = false;
        };
        Target Find();
        /// The game's own way around what is in front of us, if we need one.
        std::optional<Vec3> Detour(const Vec3& here, const Vec3& aim, Orders& orders);
        void ResetStuck();
        void Unstick(const Vec3& here, const Vec3& aim, const PaceSelector& pace);

        const ModSettings& settings;
        Mover& mover;
        std::filesystem::path game;
        std::function<void(std::string)> notice;
        CyberRun::Guide guide;
        AutopilotLog log;
        LookCamera camera;
        ProgressStore store;
        std::mt19937 random{ std::random_device()() };
        std::optional<CourseProgress> course;
        const Place* wander = nullptr;
        std::optional<Vec3> arrivedAt; // the marker we have been to
        std::string status;
        bool autopilot = false, wandering = false, guided = false, toMarker = false, steered = false, clear = false;
        std::optional<Route> detour;
        Sidestep sidestep;
        std::string inWay; // what the script saw ahead
        int askedPath = 0, pathsAsked = 0; // the one we wait for, or 0
        double sinceAsked = 0, onDetour = 0;
        double sinceProgress = 0;
        Vec3 progressFrom;
        int stuck = 0;
        bool deaf = false; // the game does not listen
    };
}
