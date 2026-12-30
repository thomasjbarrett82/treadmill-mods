#pragma once

#include <mutex>

#include "Core/Ground.h"
#include "Png.h"

namespace WitcherRun
{
    using CourseBuilder::Image, CourseBuilder::Png;

    /// The game's own drawing of a land, which its small map shows: roads, bridges, houses and trees. From texture.cache, which is only
    /// read. Its tiles are those of the ground, but there are none far from where people live. May be used from several threads.
    class DrawnMap
    {
    public:
        /// Without any tiles if the file is not there or not as expected.
        DrawnMap(const std::filesystem::path& game, const Land& land);
        bool Any() const { return !entries.empty(); }
        std::vector<std::pair<int, int>> Tiles() const;
        /// None if there is no such tile. North is at the top.
        std::optional<Image> Tile(int x, int y);

        /// The packed pictures that graphics cards read: blocks of 4 x 4 points. alpha: with 8 more bytes before each, which are not used.
        static std::optional<Image> Unpack(const Bytes& data, int width, int height, bool alpha);

    private:
        struct Entry
        {
            std::uint32_t page, packed;
            int width, height;
            bool alpha;
        };
        std::mutex lock; // for stream
        std::ifstream stream;
        std::map<std::pair<int, int>, Entry> entries;
    };
}
