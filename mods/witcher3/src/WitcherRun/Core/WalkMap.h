#pragma once

#include <atomic>
#include <cstdint>
#include <memory>
#include <optional>
#include <set>
#include <span>
#include <unordered_map>
#include <vector>

#include "Core/Basics.h"

namespace WitcherRun
{
    /// Where one can walk in a land of The Witcher 3. Read from the game's own files, which are not changed.
    ///
    /// Four kinds of files say it. For each tile of the land: where the ground is free, and what it is painted with. The game's drawing
    /// of the land. From these two we know the roads. For villages, cities, castles and bridges: a net of points with the ways between them.
    class WalkMap
    {
    public:
        /// Town: any part of a village or a city, or a bridge. Painted: the ground has the paint of a road, but the game's drawing shows
        /// none, so it may be a bare field. Only for steps. Ground: fields, woods and beaches.
        enum class Kind : std::uint8_t { Road, Town, Painted, Ground };
        static constexpr int None = -1;

        struct Edge { int a, b; Kind kind; };

        /// Null if cancelled or if the files are not there or make no sense. Takes some seconds.
        static std::shared_ptr<const WalkMap> Load(const std::filesystem::path& game, const std::string& world, const std::atomic<bool>& cancel);
        /// For Load, and for tests.
        static std::shared_ptr<const WalkMap> Build(std::vector<Vec3> points, std::vector<Kind> kinds, const std::vector<Edge>& edges);

        struct Step { int to; float length; Kind kind; };
        int Count() const { return int(points.size()); }
        const Vec3& At(int point) const { return points[size_t(point)]; }
        Kind KindAt(int point) const { return kinds[size_t(point)]; }
        std::span<const Step> From(int point) const { return { steps.data() + first[size_t(point)], steps.data() + first[size_t(point) + 1] }; }
        /// Whether one can walk from one to the other.
        bool Connected(int a, int b) const { return island[size_t(a)] == island[size_t(b)]; }
        /// How many points hang together with this one.
        int Island(int point) const { return size[size_t(island[size_t(point)])]; }

        /// The nearest point within so many metres, or None. Rather a road than a field, and never a tiny island. to: only
        /// those that can be walked to from this one.
        int Nearest(const Vec3& at, double metres, int to = None, bool heightKnown = true) const;
        /// The points to walk over, or none if there is no way. roads: keep to them, even with a detour.
        std::vector<int> Find(int from, int to, bool roads, const std::atomic<bool>& cancel) const;
        /// Along the road for so many metres, setting off in this direction if possible and avoiding where we have been.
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
