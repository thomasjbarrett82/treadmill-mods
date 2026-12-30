#pragma once

#include <array>
#include <memory>

#include "Core/Archive.h"
#include "Core/WalkMap.h"
#include "Png.h"

namespace CyberRun
{
    /// Night City and the Badlands from above, drawn from the models of the game's own map: the ground, the water, the large roads and
    /// the buildings. The other streets and the pavements come from the autopilot's own map. What is missing is left out.
    class City
    {
    public:
        static constexpr double Reach = 8000; // metres from the middle to the edge
        static constexpr int Tiles = 64;      // a side

        /// Null if cancelled or if not even the ground is there.
        static std::shared_ptr<const City> Load(const Archives& archives, std::shared_ptr<const WalkMap> map, const std::atomic<bool>& cancel);
        /// One tile, counted from the west and the south, with north at the top.
        CourseBuilder::Image Tile(int x, int y, int pixels) const;
        /// The whole city, with so many pixels for each tile.
        CourseBuilder::Image Picture(int pixels) const;
        /// Of the ground, which is only roughly known. None where there is none.
        std::optional<float> Height(const Vec3& at) const;
        /// Whether a line at the height of someone's chest goes through a building.
        bool Blocked(const Vec3& a, const Vec3& b) const;

        /// A model: corners, and three of them for each side.
        struct Model
        {
            std::vector<Vec3> corners;
            std::vector<std::array<std::uint32_t, 3>> sides;
            /// From the parts of a .mesh file. Empty if it makes no sense.
            static Model Read(const std::vector<std::vector<std::uint8_t>>& file);
        };
        struct Box
        {
            Vec3 middle, half;
            std::array<Vec3, 3> axes; // each of length 1
            bool Has(const Vec3& at) const;
        };
        /// The game draws a district as thousands of boxes, whose places it takes from the colours of a picture.
        struct District
        {
            const char* name;
            Vec3 at, low, high; // where it is, and the corners of the space that the colours stand for
            float largest;      // box, in metres
            /// file: the parts of an .xbm file. Empty if it makes no sense.
            std::vector<Box> Read(const std::vector<std::vector<std::uint8_t>>& file) const;
            static std::span<const District> All();
        };

    private:
        enum class Kind : std::uint8_t { None, Ground, Water, Road, Building };
        struct Corner { Vec3 at; float light; };
        struct Side { std::array<std::uint32_t, 3> corners; Kind kind; };
        /// turned: half a turn round the middle of the city. at: moved by so much.
        void Add(Model model, Kind kind, bool turned = false, const Vec3& at = {});
        void Add(const Box& box);
        void Index();

        std::shared_ptr<const WalkMap> map;
        std::vector<Corner> corners;
        std::vector<Side> sides;
        std::vector<Box> boxes;
        // By tile: the sides, the boxes, and the points of the map whose steps are drawn.
        std::vector<std::vector<std::uint32_t>> sidesIn, boxesIn;
        std::vector<std::vector<std::pair<int, int>>> stepsIn, lanesIn; // to walk on, and to drive on
    };
}
