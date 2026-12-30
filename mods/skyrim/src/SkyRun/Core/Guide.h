#pragma once

#include <functional>
#include <future>
#include <set>

#include "Core/NavMap.h"

namespace SkyRun
{
    enum class WalkOn { Roads, Direct };

    /// Leads the autopilot over the game's own paths. Reading the map and finding the way happen on another thread, so the
    /// game does not stutter. Everything else is for the game's thread only.
    class Guide
    {
    public:
        ~Guide() { Reset(); }

        /// What is decided, for the log.
        std::function<void(const std::string&)> log = [](const std::string&) {};

        /// Call when following and the world may have changed. files: asked only when a map has to be read.
        void EnterWorld(const WorldId& world, const std::function<std::vector<std::filesystem::path>()>& files);

        /// Where to walk to now, a few metres ahead, or none: then Problem says why.
        /// target: none to follow the road. heightKnown: whether the target's z means anything.
        std::optional<Vec3> Next(const Vec3& here, double heading, const std::optional<Vec3>& target, bool heightKnown, WalkOn walkOn, double metresPerSecond);

        const std::string& Problem() const { return problem; }
        /// The way ahead, for so many metres.
        std::vector<Vec3> Path(double metres) const { return route ? route->After(metres * UnitsPerMetre) : std::vector<Vec3>(); }
        /// How far it still is, in metres.
        std::optional<double> Remaining() const { return route ? std::optional(route->Remaining() / UnitsPerMetre) : std::nullopt; }
        /// Forgets the way, but not the map.
        void Reset();
        /// Finds the way again from wherever the walker is now.
        void Replan() { sinceSearch = Stopwatch(); again = true; }

        /// line: empty if there is no way, and then why.
        struct Plan
        {
            std::vector<Vec3> line;
            std::vector<int> way;
            std::string problem;
        };
        /// Finds a way right now. The course builder uses this too.
        static Plan Search(std::shared_ptr<const NavMap> map, Vec3 here, double heading, std::optional<Vec3> target, bool heightKnown, bool roads, std::set<int> been, const std::atomic<bool>& cancel);

    private:
        void Begin(const Vec3& here, double heading);
        void CancelSearch();

        WorldId world;
        std::shared_ptr<const NavMap> map;
        std::shared_ptr<std::atomic<bool>> loadCancel, searchCancel;
        std::future<std::shared_ptr<const NavMap>> loading;
        std::future<Plan> searching;
        std::vector<std::future<std::shared_ptr<const NavMap>>> oldLoads; // being cancelled: waiting for them would freeze the game
        std::vector<std::future<Plan>> oldSearches;
        std::optional<Route> route;
        std::optional<Vec3> goal;
        bool goalHeight = true, noMap = false, planned = false, again = false;
        WalkOn how = WalkOn::Roads;
        std::set<int> been;
        std::string problem;
        Stopwatch sinceSearch;
    };
}
