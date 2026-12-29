#pragma once

#include <array>
#include <atomic>
#include <cstdint>
#include <memory>
#include <set>
#include <unordered_map>
#include <vector>

#include "Core/Basics.h"

namespace SkyRun
{
    /// A game world, by the plugin it comes from and its number there.
    struct WorldId
    {
        std::string plugin;
        std::uint32_t number = 0;
        bool operator==(const WorldId&) const = default;
    };

    /// Where people can walk outdoors in one world, and which of that is road: the navigation meshes from the game's own
    /// plugin files, which are only read. A mesh in a later plugin replaces the same one in an earlier.
    ///
    /// The format: records of type NAVM in the world's groups, compressed or not. The subrecord NVNM has the version (12), a
    /// checksum, the world, the cell, then three counted lists: corners (3 floats), triangles (3 corners, 3 neighbours, flags
    /// and cover flags, all 16 bits) and links to other meshes (type, mesh, triangle). A neighbour is a triangle in the same
    /// mesh, or a link if flag 1, 2 or 4 is set for that side. Flag 0x40 is what the game calls a preferred path: a road.
    class NavMap
    {
    public:
        static constexpr std::uint16_t Road = 0x40, Water = 0x200;
        static constexpr int None = -1;

        /// plugins: in load order. Null if cancelled or if there is nothing for this world. Takes about a second.
        static std::shared_ptr<const NavMap> Load(const std::vector<std::filesystem::path>& plugins, const WorldId& world, const std::atomic<bool>& cancel);

        struct Triangle
        {
            std::array<std::uint32_t, 3> corners;
            std::array<int, 3> next; // over each side, from corner i to i + 1. None = an edge
            std::uint16_t flags;
        };

        int Count() const { return int(triangles.size()); }
        const Triangle& At(int triangle) const { return triangles[size_t(triangle)]; }
        const Vec3& Corner(int triangle, int i) const { return corners[At(triangle).corners[size_t(i)]]; }
        Vec3 Centre(int triangle) const;
        bool IsRoad(int triangle) const { return At(triangle).flags & Road; }
        /// Whether one can walk from one to the other.
        bool Connected(int a, int b) const { return island[size_t(a)] == island[size_t(b)]; }

        /// The nearest triangle within so many metres, or None. to: only those that can be walked to from this one.
        int Nearest(const Vec3& at, double metres, bool road, int to = None, bool heightKnown = true) const;

        /// The triangles to walk over, or none if there is no way. roads: prefer them, even with a detour.
        std::vector<int> Find(int from, int to, bool roads, const std::atomic<bool>& cancel) const;
        /// Along the road for so many metres, setting off in this direction if possible and avoiding where we have been.
        /// Shorter if the road ends.
        std::vector<int> Ahead(int from, double heading, double metres, const std::set<int>& been) const;

        /// The shortest line over these triangles, keeping a little away from their edges.
        std::vector<Vec3> Line(const std::vector<int>& way, const Vec3& from, const Vec3& to) const;

    private:
        void Index();
        std::vector<Vec3> corners;
        std::vector<Triangle> triangles;
        std::vector<int> island; // triangles that are connected have the same number
        std::vector<int> size;   // of each island
        std::unordered_map<std::uint64_t, std::vector<int>> grid;
    };

    /// Tracks how far along a line the walker is. Lengths are in the game's units, over the ground.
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
