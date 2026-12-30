#pragma once

#include "AutopilotLog.h"
#include "Core/Course.h"
#include "Core/Tours.h"
#include "LookCamera.h"
#include "Mover.h"

namespace WitcherRun
{
    /// Decides where to go: a course, a random walk or the map marker, steered by autopilot or by the player.
    class Navigator
    {
    public:
        ~Navigator() { ForgetTours(); }
        Navigator(Mover& mover, const ModSettings& settings, std::filesystem::path game, std::function<void(std::string)> notice);

        /// The land we are in. Places, courses and roads belong to one.
        const std::string& World() const { return world; }
        void Enter(const std::string& land);
        /// Every frame in a game: asks for the places of this land, and takes the answer.
        void Learn(const GameState& state, Orders& orders);
        const std::vector<Place>& Places() const { return places; }
        /// Reads the map of this land, unless that has been done.
        void PrepareMap();
        /// The courses made for this land, or none while they are not ready.
        const std::optional<std::vector<Course>>& Tours();

        /// From files.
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
            std::optional<Vec3> at; // none = follow the road
            bool heightKnown = true, straight = false;
        };
        Target Find();
        /// A way around what is in front of us, if we need one.
        std::optional<Vec3> Detour(const Vec3& here, const Vec3& aim, Orders& orders);
        void ResetStuck();
        void ForgetTours();
        void Unstick(const Vec3& here, const Vec3& aim, const PaceSelector& pace);

        const ModSettings& settings;
        Mover& mover;
        std::filesystem::path game;
        std::string world;
        std::function<void(std::string)> notice;
        WitcherRun::Guide guide;
        AutopilotLog log;
        LookCamera camera;
        ProgressStore store;
        std::mt19937 random{ std::random_device()() };
        std::optional<CourseProgress> course;
        std::vector<Place> places;
        bool placesKnown = false;
        std::optional<std::vector<Course>> tours;
        std::future<std::vector<Course>> making;
        std::vector<std::future<std::vector<Course>>> oldMaking; // being cancelled
        std::shared_ptr<std::atomic<bool>> stopMaking;
        const Place* wander = nullptr;
        std::optional<Vec3> arrivedAt; // the marker we have been to
        std::string status;
        bool autopilot = false, wandering = false, guided = false, toMarker = false, steered = false;
        Sidestep sidestep;
        std::optional<Route> detour;
        int askedPath = 0, pathsAsked = 0; // the one we wait for, or 0
        double sinceAsked = 0, onDetour = 0;
        double sinceProgress = 0;
        Vec3 progressFrom;
        int stuck = 0;
    };
}
