#pragma once

#include <atomic>
#include <functional>
#include <optional>
#include <string>
#include <vector>

namespace WitcherRun
{
    /// Three bytes for each point, line by line from the top.
    struct DrawnTile
    {
        int width = 0, height = 0;
        std::string rgb;
    };

    /// Where the game's drawing of a land has roads. They are flat strips, lighter than what is around them and with sharp edges, of about
    /// the same width for a long way. Pale cliffs fade, and the gaps between trees keep no width.
    class DrawnRoads
    {
    public:
        /// The tile at x, y, or none. Called from several threads.
        using Source = std::function<std::optional<DrawnTile>(int x, int y)>;

        /// Without any roads.
        DrawnRoads() = default;
        /// across: tiles in each direction. tile: metres. Takes some seconds for a whole land.
        DrawnRoads(const std::vector<std::pair<int, int>>& tiles, const Source& source, int across, double tile, const std::atomic<bool>& cancel);

        /// Whether there is a road. East and north, as parts of the whole land from 0 to 1.
        bool Road(double x, double y) const { return cells && roads[Cell(x, y)]; }
        /// Whether there is a drawing at all.
        bool Drawn(double x, double y) const { return cells && drawn[size_t(int(y * across)) * across + int(x * across)]; }

    private:
        size_t Cell(double x, double y) const { return size_t(int(y * cells)) * cells + int(x * cells); }
        void OnlyLong(double metres, const std::atomic<bool>& cancel);

        std::vector<bool> roads, drawn;
        int cells = 0, across = 0; // in each direction
    };
}
