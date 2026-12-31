#pragma once

#include <atomic>
#include <cstdint>
#include <memory>
#include <set>
#include <unordered_map>
#include <vector>

#include "Core/Archive.h"

namespace CyberRun
{
    /// Where people and cars go in Night City and the Badlands: the lanes that the game's own crowds and traffic follow. Read
    /// from the game's archives, which are not changed.
    ///
    /// Three files say it, with the same number for a lane in each: its kind, its line, and which lanes it leads to and where.
    /// Pavements, crossings and footpaths are for walking. Roads are used only where there is no other way.
    class WalkMap
    {
    public:
        /// Path: also ways that the crowds do not use, where something may be shut. Verge: the same beside a road, where there
        /// is often no pavement at all, but only the edge of the road.
        enum class Kind : std::uint8_t { Pavement, Crossing, Path, Verge, Road, Highway };
        static constexpr int None = -1;

        struct Link
        {
            int lane;                // leads to this one
            float leaves, joins;     // how far along each, in metres
        };
        struct Lane
        {
            std::uint16_t flags = 0;
            std::vector<Vec3> line;
            std::vector<Link> links;
        };
        /// The game's flags for a lane.
        static constexpr std::uint16_t Beside = 1, Pavement = 8, Road = 16, Closed = 128, Crossing = 256, GpsOnly = 512, Highway = 16384;
        static Kind KindOf(std::uint16_t flags);

        /// Null if cancelled or if the files are not there or make no sense. Takes a second or two.
        static std::shared_ptr<const WalkMap> Load(const Archives& archives, const std::atomic<bool>& cancel);
        /// For Load, and for tests.
        static std::shared_ptr<const WalkMap> Build(const std::vector<Lane>& lanes);
        static std::vector<Lane> ReadLanes(const Archives& archives);

        struct Step { int to; float length; Kind kind; };
        int Count() const { return int(points.size()); }
        const Vec3& At(int point) const { return points[size_t(point)]; }
        Kind KindAt(int point) const { return kinds[size_t(point)]; }
        std::span<const Step> From(int point) const { return { steps.data() + first[size_t(point)], steps.data() + first[size_t(point) + 1] }; }
        /// Whether one can walk from one to the other.
        bool Connected(int a, int b) const { return island[size_t(a)] == island[size_t(b)]; }
        /// How many points hang together with this one.
        int Island(int point) const { return size[size_t(island[size_t(point)])]; }

        /// The nearest point within so many metres, or None. Rather a pavement than a road, and never a tiny island. to: only
        /// those that can be walked to from this one.
        int Nearest(const Vec3& at, double metres, int to = None, bool heightKnown = true) const;
        /// The points to walk over, or none if there is no way. pavements: prefer them, even with a detour.
        std::vector<int> Find(int from, int to, bool pavements, const std::atomic<bool>& cancel) const;
        /// Along the street for so many metres, setting off in this direction if possible and avoiding where we have been.
        /// Shorter if it ends.
        std::vector<int> Ahead(int from, double heading, double metres, const std::set<int>& been) const;

    private:
        void Index();
        std::vector<Vec3> points;
        std::vector<Kind> kinds;
        std::vector<Step> steps;
        std::vector<std::uint32_t> first; // where each point's steps begin, and the end
        std::vector<int> island, size;
        std::unordered_map<std::uint64_t, std::vector<int>> grid;
    };

    /// Tracks how far along a line the walker is, in metres over the ground.
    class Route
    {
    public:
        explicit Route(std::vector<Vec3> points);
        /// Finds the nearest point of the route. Never goes back, and looks only a little way ahead, so that a route that
        /// passes the same place twice is followed in order.
        void Update(const Vec3& here);
        double Progress() const { return progress; }
        double Remaining() const { return at.back() - progress; }
        /// From the walker to the nearest point of the route.
        double OffRoute() const { return offRoute; }
        Vec3 PointAt(double distance) const;
        /// From where the walker is, for so far.
        std::vector<Vec3> After(double distance) const;

    private:
        std::vector<Vec3> points;
        std::vector<double> at; // from the start to each point
        double progress = 0, offRoute = 0;
        bool started = false;
    };
}
