#pragma once

#include <memory>
#include <mutex>

#include "Core/DrawnMap.h"
#include "Core/Ground.h"
#include "Core/WalkMap.h"
#include "Png.h"

namespace WitcherRun
{
    using CourseBuilder::Image, CourseBuilder::Png;

    /// The ground of a land, for drawing it and for walking straight over it. In less detail than the game's files, which would need
    /// 2 GB for Velen.
    class Terrain
    {
    public:
        /// Null if cancelled or if the files are not there.
        static std::shared_ptr<const Terrain> Load(const std::filesystem::path& game, const std::string& world, const std::atomic<bool>& cancel);
        /// From the middle of the land to its edge, in metres.
        double Reach() const { return land.tiles * land.tile / 2; }
        float Height(const Vec3& at) const { return ground.Height(ground.Index(at.x), ground.Index(at.y)); }
        Ground::Square At(const Vec3& at) const { return ground.At(ground.Index(at.x), ground.Index(at.y)); }
        bool Clear(const Vec3& a, const Vec3& b) const { return ground.Clear(a, b); }
        /// The whole land with north at the top. map: draws the streets and bridges of its nets.
        Image Picture(const WalkMap* map) const;
        /// Puts the game's own drawing over such a picture, and makes the rest dark.
        void Draw(Image& picture, DrawnMap& drawn) const;

        explicit Terrain(const Land& land) : land(land), ground(land) {}
        const Land& land;
        Ground ground;
        static constexpr int LargestPicture = 4096;
        int PerTile() const { return std::min(256, LargestPicture / land.tiles); }
    };

    /// Parts of the land in all the detail that the game's files have, for a closer look. May be used from several threads.
    class Detail
    {
    public:
        /// map: for the streets and bridges. May be null.
        Detail(const std::filesystem::path& game, const Land& land, std::shared_ptr<const WalkMap> map);
        /// A PNG of one tile with north at the top, or empty if there is no such tile.
        std::string Tile(int x, int y);

    private:
        const Land& land;
        std::shared_ptr<const WalkMap> map;
        std::mutex lock; // for files
        LandTiles files;
        std::map<std::pair<int, int>, std::vector<std::pair<int, int>>> streets; // by tile
    };
}
