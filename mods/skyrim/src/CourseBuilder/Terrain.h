#pragma once

#include <atomic>
#include <cstdint>
#include <memory>
#include <vector>

#include "Core/NavMap.h"
#include "Png.h"

namespace CourseBuilder
{
    /// The ground of Skyrim itself, and pictures of it. Heights come from the game's own plugin files, which are only read, as in NavMap.
    ///
    /// The format: in the world's groups, a record CELL says which square of 4096 units it is (XCLC: x, y), whether it has water (DATA, bit 2)
    /// and how high (XCLW, a float; nonsense means as usual). The record LAND after it has the heights (VHGT): a float to begin with, then 33 by
    /// 33 steps of a signed byte, each from the point to the west, or for the first of a row from the row to the south. All times 8.
    class Terrain
    {
    public:
        static constexpr int Cells = 64;           // from the middle to the edge
        static constexpr int Side = Cells * 64 + 1; // points a side, 128 units apart
        static constexpr double Reach = Cells * 4096 / SkyRun::UnitsPerMetre; // metres
        static constexpr int Tiles = 32;

        /// plugins: in load order. Null if cancelled or if there is no ground.
        static std::shared_ptr<const Terrain> Load(const std::vector<std::filesystem::path>& plugins, std::shared_ptr<const SkyRun::NavMap> map, const std::atomic<bool>& cancel);

        /// In metres. None where there is no ground.
        std::optional<float> Height(double x, double y) const;
        /// Of the whole world, one pixel for each point.
        Image Picture() const;
        /// x, y: from the west and from the south.
        Image Tile(int x, int y, int pixels) const;

    private:
        class Reader;
        struct Colour { float r, g, b; };
        /// x, y: in points, from the south-west.
        float At(int x, int y) const { return heights[size_t(y) * Side + size_t(x)]; }
        Colour Ground(double x, double y) const;
        Image Draw(double west, double south, double step, int pixels, const std::vector<int>& roads) const;
        void Index();

        std::shared_ptr<const SkyRun::NavMap> map;
        std::vector<float> heights;       // in units
        std::vector<float> water;         // of each cell
        std::vector<std::uint8_t> walked; // of each point: whether one can walk there
        std::vector<int> roads;           // triangles
        std::vector<std::vector<int>> roadsIn; // the same by tile
    };
}
