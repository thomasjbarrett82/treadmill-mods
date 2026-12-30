#pragma once

#include <functional>
#include <future>
#include <set>

#include "Core/WalkMap.h"

namespace WitcherRun
{
    enum class WalkOn { Roads, Direct };

    /// Leads the autopilot over the game's own roads. Reading the map and finding the way happen on another thread, so the
    /// game does not stutter. Everything else is for the game's thread only.
    class Guide
    {
    public:
        ~Guide() { if (loadCancel) *loadCancel = true; Reset(); }

        /// What is decided, for the log.
        std::function<void(const std::string&)> log = [](const std::string&) {};

        /// Reads the map, unless that has been done. Call when following. read: on another thread.
        void Prepare(std::function<std::shared_ptr<const WalkMap>(const std::atomic<bool>& cancel)> read);

        /// The map, once it has been read.
        std::shared_ptr<const WalkMap> Map();
        bool Unreadable() const { return noMap; }

        /// Where to walk to now, a few metres ahead, or none: then Problem says why.
        /// target: none to follow the road. heightKnown: whether the target's z means anything.
        std::optional<Vec3> Next(const Vec3& here, double heading, const std::optional<Vec3>& target, bool heightKnown, WalkOn walkOn, double metresPerSecond);

        const std::string& Problem() const { return problem; }
        /// The way ahead, for so many metres.
        std::vector<Vec3> Path(double metres) const { return route ? route->After(metres) : std::vector<Vec3>(); }
        /// How far it still is, in metres.
        std::optional<double> Remaining() const { return route ? std::optional(route->Remaining()) : std::nullopt; }
        /// Whether this is the end of the way to the target. The target itself may be indoors or on a roof.
        bool AtEnd() const { return route && goal && route->Remaining() < 3 && route->OffRoute() < 8; }
        /// How far the walker is from the way.
        double OffRoute() const { return route ? route->OffRoute() : 0; }
        /// Forgets the map too, as in another land.
        void Forget();
        /// Forgets the way, but not the map.
        void Reset();
        /// Finds the way again from wherever the walker is now.
        void Replan() { sinceSearch = Stopwatch(); again = true; }

        struct Plan
        {
            std::vector<Vec3> line;
            std::vector<int> way;
            std::string problem;
        };
        /// The way that Next follows. Also for the course builder, so that it shows the same one.
        static Plan Search(std::shared_ptr<const WalkMap> map, Vec3 here, double heading, std::optional<Vec3> target, bool heightKnown, bool roads, std::set<int> been, const std::atomic<bool>& cancel);

    private:
        void Begin(const Vec3& here, double heading);
        void CancelSearch();

        std::shared_ptr<const WalkMap> map;
        std::shared_ptr<std::atomic<bool>> loadCancel, searchCancel;
        std::future<std::shared_ptr<const WalkMap>> loading;
        std::vector<std::future<std::shared_ptr<const WalkMap>>> oldLoads; // as oldSearches
        std::future<Plan> searching;
        std::vector<std::future<Plan>> oldSearches; // being cancelled: waiting for them would freeze the game
        std::optional<Route> route;
        std::optional<Vec3> goal;
        bool goalHeight = true, noMap = false, asked = false, planned = false, again = false;
        WalkOn how = WalkOn::Roads;
        std::set<int> been;
        std::string problem;
        Stopwatch sinceSearch;
    };
}
